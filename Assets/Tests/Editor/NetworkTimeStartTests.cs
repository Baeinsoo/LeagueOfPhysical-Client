using System.Reflection;
using Mirror;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>새 방에 접속했을 때 서버와의 시간 차이를 깨끗하게 다시 재는가(Mirror 로컬 수정 — Mirror 업데이트 때 지워지면 여기서 걸린다).</summary>
    public class NetworkTimeStartTests
    {
        private static readonly MethodInfo onClientPong =
            typeof(NetworkTime).GetMethod("OnClientPong", BindingFlags.Static | BindingFlags.NonPublic);

        [SetUp]
        public void SetUp() => NetworkTime.ResetStatics();

        [TearDown]
        public void TearDown() => NetworkTime.ResetStatics();

        private static void Pong(double rttSeconds, double timeDifference) =>
            onClientPong.Invoke(null, new object[]
            {
                new NetworkPongMessage(NetworkTime.localTime - rttSeconds, timeDifference, 0),
            });

        [Test]
        public void NewConnection_DoesNotStartFromPreviousServersTime()
        {
            for (int i = 0; i < 30; i++) Pong(0.03, -30);
            Assert.AreEqual(-30, NetworkTime.predictionErrorUnadjusted, 0.001);

            NetworkTime.ResetStatics();   // 새 방 접속(NetworkClient.OnTransportConnected)
            Pong(0.03, -867);

            Assert.AreEqual(-867, NetworkTime.predictionErrorUnadjusted, 0.001);
        }

        [Test]
        public void SlowFirstPong_IsDroppedWhenFasterOneArrives()
        {
            Pong(1.05, -866.0);
            Pong(0.03, -867.0);

            Assert.AreEqual(-867.0, NetworkTime.predictionErrorUnadjusted, 0.001);
            Assert.AreEqual(0.03, NetworkTime.rtt, 0.005);
        }

        [Test]
        public void GraduallyFasterPongs_StillEndOnTheFastOnes()
        {
            foreach (double rtt in new[] { 1.0, 0.6, 0.35, 0.2, 0.11, 0.06, 0.03 }) Pong(rtt, -867 + rtt);
            for (int i = 0; i < 20; i++) Pong(0.03, -866.97);

            Assert.AreEqual(-866.97, NetworkTime.predictionErrorUnadjusted, 0.02);
        }

        [Test]
        public void OneSlowPongWhileLoading_IsIgnored()
        {
            for (int i = 0; i < 5; i++) Pong(0.14, -867);
            Pong(0.82, -866.3);

            Assert.AreEqual(-867, NetworkTime.predictionErrorUnadjusted, 0.001);
        }

        //  흔들리는 연결(VPN)에서 유난히 빠른 값 하나 — 이게 시계를 가져가면 0.1초 뒤처진 채 시작해 입력이 늦는다.
        [Test]
        public void OneFastPongOnJitteryLink_DoesNotTakeOverClock()
        {
            for (int i = 0; i < 5; i++) Pong(0.2, -866.85);
            Pong(0.09, -866.96);

            Assert.AreEqual(-866.85, NetworkTime.predictionErrorUnadjusted, 0.02);
        }

        //  값을 버리는 동안 평균이 멈춘 것은 "안정"이 아니다.
        [Test]
        public void DroppedPong_RestartsSteadyCount()
        {
            for (int i = 0; i < 5; i++) Pong(0.14, -867);
            Assert.AreEqual(5, NetworkTime.steadyPongs);

            Pong(0.82, -866.3);
            Assert.AreEqual(0, NetworkTime.steadyPongs);

            Pong(0.14, -867);
            Assert.AreEqual(1, NetworkTime.steadyPongs);
        }

        [Test]
        public void AfterStartup_OnePongNeverMovesClockMuch()
        {
            for (int i = 0; i < 6; i++) Pong(1.2, -866);
            NetworkTime.EndStartup();   // 시계 대기가 끝나고 판이 시작됐다
            Pong(0.1, -867.1);

            Assert.AreEqual(-866.1, NetworkTime.predictionErrorUnadjusted, 0.02);
        }

        [Test]
        public void ConnectionThatReallyGotSlower_IsFollowed()
        {
            for (int i = 0; i < 5; i++) Pong(0.03, -867);
            for (int i = 0; i < 40; i++) Pong(0.3, -866.7);

            Assert.AreEqual(-866.7, NetworkTime.predictionErrorUnadjusted, 0.01);
        }

        [Test]
        public void SlowPongLongAfterConnecting_StillCounts()
        {
            for (int i = 0; i < 100; i++) Pong(0.03, -867);
            Pong(0.5, -866);

            Assert.Greater(NetworkTime.predictionErrorUnadjusted, -866.95);
        }

        [Test]
        public void FastPongLongAfterConnecting_DoesNotRestartAverage()
        {
            for (int i = 0; i < 100; i++) Pong(0.1, -867);
            Pong(0.03, -900);

            Assert.AreEqual(-870.1, NetworkTime.predictionErrorUnadjusted, 0.1, "판 중에는 값 하나로 시계가 튀면 안 된다");
        }
    }
}
