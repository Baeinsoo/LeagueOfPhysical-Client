// NetworkTime now uses NetworkClient's snapshot interpolated timeline.
// this gives ideal results & ensures everything is on the same timeline.
// previously, NetworkTransforms were on separate timelines.
//
// however, some of the old NetworkTime code remains for ping time (rtt).
// some users may still be using that.
using System;
using System.Runtime.CompilerServices;
using UnityEngine;
#if !UNITY_2020_3_OR_NEWER
using Stopwatch = System.Diagnostics.Stopwatch;
#endif

namespace Mirror
{
    /// <summary>Synchronizes server time to clients.</summary>
    public static class NetworkTime
    {
        /// <summary>Ping message interval, used to calculate latency / RTT and predicted time.</summary>
        // 2s was enough to get a good average RTT.
        // for prediction, we want to react to latency changes more rapidly.
        const float DefaultPingInterval = 0.1f; // for resets
        public static float PingInterval = DefaultPingInterval;

        /// <summary>Average out the last few results from Ping</summary>
        // const because it's used immediately in _rtt constructor.
        public const int PingWindowSize = 50; // average over 50 * 100ms = 5s

        static double lastPingTime;

        static ExponentialMovingAverage _rtt = new ExponentialMovingAverage(PingWindowSize);

        /// <summary>Returns double precision clock time _in this system_, unaffected by the network.</summary>
#if UNITY_2020_3_OR_NEWER
        public static double localTime
        {
            // NetworkTime uses unscaled time and ignores Time.timeScale.
            // fixes Time.timeScale getting server & client time out of sync:
            // https://github.com/MirrorNetworking/Mirror/issues/3409
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Time.unscaledTimeAsDouble;
        }
#else
        // need stopwatch for older Unity versions, but it's quite slow.
        // CAREFUL: unlike Time.time, the stopwatch time is not a FRAME time.
        //          it changes during the frame, so we have an extra step to "cache" it in EarlyUpdate.
        static readonly Stopwatch stopwatch = new Stopwatch();
        static NetworkTime() => stopwatch.Start();
        static double localFrameTime;
        public static double localTime => localFrameTime;
#endif

        /// <summary>The time in seconds since the server started.</summary>
        // via global NetworkClient snapshot interpolated timeline (if client).
        // on server, this is simply Time.timeAsDouble.
        //
        // I measured the accuracy of float and I got this:
        // for the same day,  accuracy is better than 1 ms
        // after 1 day,  accuracy goes down to 7 ms
        // after 10 days, accuracy is 61 ms
        // after 30 days , accuracy is 238 ms
        // after 60 days, accuracy is 454 ms
        // in other words,  if the server is running for 2 months,
        // and you cast down to float,  then the time will jump in 0.4s intervals.
        public static double time
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => NetworkServer.active
                ? localTime
                : NetworkClient.localTimeline;
        }

        // prediction //////////////////////////////////////////////////////////
        // NetworkTime.time is server time, behind by bufferTime.
        // for prediction, we want server time, ahead by latency.
        // so that client inputs at predictedTime=2 arrive on server at time=2.
        // the more accurate this is, the more closesly will corrections be
        // be applied and the less jitter we will see.
        //
        // we'll use a two step process to calculate predicted time:
        // 1. move snapshot interpolated time to server time, without being behind by bufferTime
        // 2. constantly send this time to server (included in ping message)
        //    server replies with how far off it was.
        //    client averages that offset and applies it to predictedTime to get ever closer.
        //
        // this is also very easy to test & verify:
        // - add LatencySimulation with 50ms latency
        // - log predictionError on server in OnServerPing, see if it gets closer to 0
        //
        // credits: FakeByte, imer, NinjaKickja, mischa
        // const because it's used immediately in _predictionError constructor.

        static int PredictionErrorWindowSize = 20; // average over 20 * 100ms = 2s
        static ExponentialMovingAverage _predictionErrorUnadjusted = new ExponentialMovingAverage(PredictionErrorWindowSize);
        public static double predictionErrorUnadjusted => _predictionErrorUnadjusted.Value;
        public static double predictionErrorAdjusted { get; private set; } // for debugging

        /// <summary>Predicted timeline in order for client inputs to be timestamped with the exact time when they will most likely arrive on the server. This is the basis for all prediction like PredictedRigidbody.</summary>
        // on client, this is based on localTime (aka Time.time) instead of the snapshot interpolated timeline.
        // this gives much better and immediately accurate results.
        // -> snapshot interpolation timeline tries to emulate a server timeline without hard offset corrections.
        // -> predictedTime does have hard offset corrections, so might as well use Time.time directly for this.
        //
        // note that predictedTime over unreliable is enough!
        // even with reliable components, it gives better results than if we were
        // to implemented predictedTime over reliable channel.
        public static double predictedTime
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => NetworkServer.active
                ? localTime // server always uses it's own timeline
                : localTime + predictionErrorUnadjusted; // add the offset that the server told us we are off by
        }
        ////////////////////////////////////////////////////////////////////////

        /// <summary>Clock difference in seconds between the client and the server. Always 0 on server.</summary>
        // original implementation used 'client - server' time. keep it this way.
        // TODO obsolete later. people shouldn't worry about this.
        public static double offset => localTime - time;

        /// <summary>Round trip time (in seconds) that it takes a message to go client->server->client.</summary>
        public static double rtt => _rtt.Value;

        /// <Summary>Round trip time variance aka jitter, in seconds.</Summary>
        // "rttVariance" instead of "rttVar" for consistency with older versions.
        public static double rttVariance => _rtt.Variance;

        // LOP 로컬 수정 — 순간 핑(평균에 섞기 전 값)을 밖으로 낸다(네트워크 상태 표시, 2026-12-19). Mirror 업데이트 때 다시 단다.
        public static event Action<double> OnRttSample;

        // LOP 로컬 수정 — 접속 직후 이만큼(약 5초)의 퐁 동안만 부푼 값을 버린다.
        const int StartupPongs = 50;
        const double StartupSpikeSeconds = 0.05;
        // 첫 값이 이만큼은 부풀어 있어야 버린다 — 흔들리는 연결의 유난히 빠른 값 하나에 시계를 맡기지 않게.
        const double StartupInflatedSeconds = 0.2;
        // 이만큼 이어서 느리면 튄 게 아니라 정말 느려진 연결이다.
        const int StartupMaxDroppedInRow = 3;
        static int pongsSinceReset;
        static int droppedInRow;

        /// <summary>새로 재기 시작했거나 값을 버린 뒤로 평균에 이어서 들어간 퐁 수. 버리는 동안 평균이 멈춘 것을 "안정"으로 보지 않으려고 본다.</summary>
        public static int steadyPongs { get; private set; }

        /// <summary>시계를 기다리는 일이 끝났다 — 판이 도는 동안은 값 하나로 시계가 튀지 않게 원래 평균만 쓴다.</summary>
        public static void EndStartup() => pongsSinceReset = StartupPongs;

        // RuntimeInitializeOnLoadMethod -> fast playmode without domain reload
        [RuntimeInitializeOnLoadMethod]
        public static void ResetStatics()
        {
            PingInterval = DefaultPingInterval;
            lastPingTime = 0;
            _rtt = new ExponentialMovingAverage(PingWindowSize);
            // LOP 로컬 수정 — 새 방은 서버 시계가 다르다. 안 비우면 앞 방의 시간 차이(수백 초)에서 출발해 7초 넘게 안 맞는다.
            _predictionErrorUnadjusted = new ExponentialMovingAverage(PredictionErrorWindowSize);
            pongsSinceReset = 0;
            droppedInRow = 0;
            steadyPongs = 0;
#if !UNITY_2020_3_OR_NEWER
            stopwatch.Restart();
#endif
        }

        // LOP 로컬 수정 — 도메인 리로드를 끈 재생에서 옛 구독이 남지 않게. ResetStatics에 두면 접속할 때마다(OnTransportConnected) 구독이 지워진다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearRttSubscribers() => OnRttSample = null;

        internal static void UpdateClient()
        {
            // localTime (double) instead of Time.time for accuracy over days
            if (localTime >= lastPingTime + PingInterval)
                SendPing();
        }

        // Separate method so we can call it from NetworkClient directly.
        internal static void SendPing()
        {
            // send raw predicted time without the offset applied yet.
            // we then apply the offset to it after.
            NetworkPingMessage pingMessage = new NetworkPingMessage
            (
                localTime,
                predictedTime
            );
            NetworkClient.Send(pingMessage, Channels.Unreliable);
            lastPingTime = localTime;
        }

        // client rtt calculation //////////////////////////////////////////////
        // executed at the server when we receive a ping message
        // reply with a pong containing the time from the client
        // and time from the server
        internal static void OnServerPing(NetworkConnectionToClient conn, NetworkPingMessage message)
        {
            // calculate the prediction offset that the client needs to apply to unadjusted time to reach server time.
            // this will be sent back to client for corrections.
            double unadjustedError = localTime - message.localTime;

            // to see how well the client's final prediction worked, compare with adjusted time.
            // this is purely for debugging.
            // >0 means: server is ... seconds ahead of client's prediction (good if small)
            // <0 means: server is ... seconds behind client's prediction.
            //           in other words, client is predicting too far ahead (not good)
            double adjustedError = localTime - message.predictedTimeAdjusted;
            // Debug.Log($"[Server] unadjustedError:{(unadjustedError*1000):F1}ms adjustedError:{(adjustedError*1000):F1}ms");

            // Debug.Log($"OnServerPing conn:{conn}");
            NetworkPongMessage pongMessage = new NetworkPongMessage
            (
                message.localTime,
                unadjustedError,
                adjustedError
            );
            conn.Send(pongMessage, Channels.Unreliable);
        }

        // Executed at the client when we receive a Pong message
        // find out how long it took since we sent the Ping
        // and update time offset & prediction offset.
        internal static void OnClientPong(NetworkPongMessage message)
        {
            // prevent attackers from sending timestamps which are in the future
            if (message.localTime > localTime) return;

            // how long did this message take to come back
            double newRtt = localTime - message.localTime;

            // LOP 로컬 수정 — 접속 순간은 바빠서 첫 퐁이 1초 넘게 걸리기도 하고, 평균은 그 값을 그대로 물어 6초쯤 끌려다닌다.
            // 훨씬 빠른 퐁이 오면 그 전 값들은 혼잡 탓이므로 버리고 새로 잰다.
            if (pongsSinceReset < StartupPongs)
            {
                pongsSinceReset++;
                // 로딩으로 프레임이 멈춘 사이의 퐁도 부푼다 — 뚜렷이 튄 값은 평균에 넣지 않는다.
                bool spike = _rtt.Value > 0 && newRtt > _rtt.Value * 2 && newRtt > _rtt.Value + StartupSpikeSeconds;
                if (spike && droppedInRow < StartupMaxDroppedInRow)
                {
                    droppedInRow++;
                    steadyPongs = 0;
                    OnRttSample?.Invoke(newRtt);
                    return;
                }
                droppedInRow = spike ? droppedInRow : 0;
                if (newRtt < _rtt.Value * 0.5 && _rtt.Value - newRtt > StartupInflatedSeconds)
                {
                    steadyPongs = 0;
                    _rtt.Reset();
                    _predictionErrorUnadjusted.Reset();
                }
            }

            steadyPongs++;
            _rtt.Add(newRtt);
            OnRttSample?.Invoke(newRtt);   // LOP 로컬 수정 — 위 OnRttSample 참고

            // feed unadjusted prediction error into our exponential moving average
            // store adjusted prediction error for debug / GUI purposes
            _predictionErrorUnadjusted.Add(message.predictionErrorUnadjusted);
            predictionErrorAdjusted = message.predictionErrorAdjusted;
            // Debug.Log($"[Client] predictionError avg={(_predictionErrorUnadjusted.Value*1000):F1} ms");
        }

        // server rtt calculation //////////////////////////////////////////////
        // Executed at the client when we receive a ping message from the server.
        // in other words, this is for server sided ping + rtt calculation.
        // reply with a pong containing the time from the server
        internal static void OnClientPing(NetworkPingMessage message)
        {
            // Debug.Log($"OnClientPing conn:{conn}");
            NetworkPongMessage pongMessage = new NetworkPongMessage
            (
                message.localTime,
                0, 0 // server doesn't predict
            );
            NetworkClient.Send(pongMessage, Channels.Unreliable);
        }

        // Executed at the server when we receive a Pong message back.
        // find out how long it took since we sent the Ping
        // and update time offset
        internal static void OnServerPong(NetworkConnectionToClient conn, NetworkPongMessage message)
        {
            // prevent attackers from sending timestamps which are in the future
            if (message.localTime > localTime) return;

            // how long did this message take to come back
            double newRtt = localTime - message.localTime;
            conn._rtt.Add(newRtt);
        }

        internal static void EarlyUpdate()
        {
#if !UNITY_2020_3_OR_NEWER
            localFrameTime = stopwatch.Elapsed.TotalSeconds;
#endif
        }
    }
}
