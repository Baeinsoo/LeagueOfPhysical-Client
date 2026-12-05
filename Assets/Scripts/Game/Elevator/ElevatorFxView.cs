using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using E = LOP.Elevator;

namespace LOP
{
    /// <summary>
    /// 연출. 칸의 닫힌 틱(LastCloseTick)이나 사람의 득점 틱(LastGainTick)이 바뀌면 한 번씩 터뜨린다.
    /// 정원 초과면 칸 위 "삐— 정원 초과!"와 그 칸 흔들림·삑 소리, 그 칸에 내가 타고 있었으면 내 화면도 작게 흔든다.
    /// 득점이면 득점한 사람 머리 위 "+N", 틀린 층 짐을 들고 탄 사람은 "N층 짐인데…".
    /// 글은 미리 만든 몇 개를 돌려 쓴다. 첫 상태는 바탕으로만 삼아 접속 직후 옛 사건을 되풀이하지 않는다.
    /// 몸을 아직 못 찾은 사람의 글은 잠깐(1.5초) 두었다가 찾으면 띄운다.
    /// </summary>
    public sealed class ElevatorFxView : ITickable, IDisposable
    {
        public const int PopCount = 8;
        public const float PopSeconds = 1.4f;
        public const float ShakeSeconds = 0.4f;
        /// <summary>내가 튕겨 나갈 때 카메라 흔들림(m) — 작게.</summary>
        public const float MyShakeAmplitude = 0.1f;
        private const float PendingSeconds = 1.5f;
        private static readonly Color GainColor = new Color(1f, 0.86f, 0.3f);
        private static readonly Color MissColor = new Color(0.72f, 0.74f, 0.78f);

        private sealed class Pop
        {
            public ElevatorSignFace Face;
            public bool Active;
            public float Born;
            public Vector3 At;
            public string Text;
            public Color Color;
            public float Scale;
        }

        private struct Pending
        {
            public string EntityId;
            public string Text;
            public Color Color;
            public float Scale;
            public float Expire;
        }

        private readonly ElevatorClientState state;
        private readonly ElevatorCameraFit cameraFit;
        private readonly ElevatorHallView hall;
        private readonly ElevatorBodyLookup bodies;
        private readonly IPlayerContext playerContext;
        private readonly Pop[] pops = new Pop[PopCount];
        private readonly List<Pending> pending = new List<Pending>();
        private readonly long[] lastClose = { long.MinValue, long.MinValue };
        private readonly bool[] myWasInCar = new bool[2];
        private readonly Dictionary<string, long> lastGain = new Dictionary<string, long>();
        private int seenVersion = -2;
        private bool baselined;
        private float shakeStart = -10f;
        private float shakeAmplitude;
        private int nextPop;
        private GameObject root;
        private AudioSource audio;
        private AudioClip beep, ding;
        private KnockbackLateUpdateDriver driver;

        public ElevatorFxView(ElevatorClientState state, ElevatorCameraFit cameraFit, ElevatorHallView hall,
                              ElevatorBodyLookup bodies, IPlayerContext playerContext)
        {
            this.state = state;
            this.cameraFit = cameraFit;
            this.hall = hall;
            this.bodies = bodies;
            this.playerContext = playerContext;
            for (int i = 0; i < pops.Length; i++) pops[i] = new Pop();
        }

        /// <summary>내 카메라 흔들림 크기(0이면 안 흔든다). 시험용으로 읽는다.</summary>
        public float MyShake => shakeAmplitude;

        public List<string> ActivePopTexts()
        {
            var list = new List<string>();
            foreach (var p in pops) if (p.Active) list.Add(p.Text);
            foreach (var p in pending) list.Add(p.Text);
            return list;
        }

        public void Tick()
        {
            if (driver == null)
            {
                root = new GameObject("ElevatorFx");
                audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 0f;
                driver = KnockbackLateUpdateDriver.Create("ElevatorFxDriver", Place);
            }
            ApplyShake();
        }

        private void ApplyShake()
        {
            float age = Time.unscaledTime - shakeStart;
            if (age >= ShakeSeconds || shakeAmplitude <= 0f)
            {
                if (cameraFit.Shake != Vector3.zero) cameraFit.Shake = Vector3.zero;
                return;
            }
            float k = 1f - age / ShakeSeconds;
            cameraFit.Shake = new Vector3(Mathf.Sin(age * 70f), Mathf.Cos(age * 83f) * 0.6f, 0f) * (shakeAmplitude * k);
        }

        private void Place()
        {
            if (root == null) return;
            //  Observe가 먼저 — 닫힘 사건이 "닫히기 전 내가 칸에 있었나"를 읽은 뒤에야 지금 자리로 덮어쓴다.
            Observe(state.State);
            TrackMe();
            FlushPending();
            float now = Time.unscaledTime;
            foreach (var pop in pops)
            {
                if (!pop.Active) continue;
                float age = now - pop.Born;
                if (age >= PopSeconds)
                {
                    pop.Active = false;
                    pop.Face?.Hide();
                    continue;
                }
                if (pop.Face == null) pop.Face = ElevatorSignFace.Create("Pop", root.transform, true);
                float k = age / PopSeconds;
                pop.Face?.ShowPop(pop.At + Vector3.up * (age * 0.9f), ElevatorCameraFit.View, pop.Scale, pop.Text, pop.Color, 1f - k * k);
            }
        }

        // 칸이 닫히는 순간엔 이미 튕겨 나갔을 수 있어, 닫히기 전 프레임에 내가 어느 칸에 있었는지를 늘 기억해 둔다.
        private void TrackMe()
        {
            var body = bodies.Find(playerContext.entityId);
            if (body == null) return;
            NoteMyPosition(new System.Numerics.Vector2(body.position.x, body.position.z));
        }

        public void NoteMyPosition(System.Numerics.Vector2 pos)
        {
            for (int i = 0; i < myWasInCar.Length; i++) myWasInCar[i] = E.ElevatorLayout.InCar(i, pos);
        }

        /// <summary>새 상태를 보고 바뀐 사건만 터뜨린다(판본이 오를 때만 본다).</summary>
        public void Observe(E.ElevatorMatchState s)
        {
            if (s.Version < 0 || s.Version == seenVersion) return;
            seenVersion = s.Version;

            if (!baselined)
            {
                baselined = true;
                for (int i = 0; i < lastClose.Length; i++) lastClose[i] = s.Cars[i].LastCloseTick;
                foreach (var p in s.Players.Values) lastGain[p.EntityId] = p.LastGainTick;
                return;
            }

            for (int i = 0; i < lastClose.Length; i++)
            {
                var car = s.Cars[i];
                if (car.LastCloseTick == lastClose[i]) continue;
                lastClose[i] = car.LastCloseTick;
                OnClosed(i, car, s);
            }

            foreach (var p in s.Players.Values)
            {
                long seen = lastGain.TryGetValue(p.EntityId, out long v) ? v : long.MinValue;
                if (p.LastGainTick == seen) continue;
                lastGain[p.EntityId] = p.LastGainTick;
                if (p.LastGain <= 0) continue;
                SpawnAbove(p.EntityId, "+" + p.LastGain, GainColor, 0.9f);
                Tone(ding ??= ElevatorTones.Ding());
            }
        }

        private void OnClosed(int index, E.ElevatorCar car, E.ElevatorMatchState s)
        {
            var rect = E.ElevatorLayout.Car(index);
            if (car.LastResult == E.ElevatorCloseResult.Overload)
            {
                Spawn(new Vector3(rect.CenterX, 1.8f, 5.2f), "삐— 정원 초과!", ElevatorSignFace.OverColor, 1.2f);
                hall.ShakeCar(index, Time.unscaledTime);
                if (myWasInCar[index])
                {
                    shakeStart = Time.unscaledTime;
                    shakeAmplitude = MyShakeAmplitude;
                }
                Tone(beep ??= ElevatorTones.Beep());
                return;
            }
            if (car.LastResult != E.ElevatorCloseResult.Departed) return;
            foreach (var p in s.Players.Values)
            {
                if (p.CarriedBoxId < 0) continue;
                var box = s.Box(p.CarriedBoxId);
                if (box == null || box.Floor == car.Floor) continue;
                var body = bodies.Find(p.EntityId);
                if (body == null) continue;
                var pos = new System.Numerics.Vector2(body.position.x, body.position.z);
                if (!E.ElevatorLayout.InCar(index, pos)) continue;
                Spawn(Above(body), box.Floor + "층 짐인데…", MissColor, 0.85f);
            }
        }

        private static Vector3 Above(Transform body) => body.position + Vector3.up * (ElevatorBoxView.CarryHeight + 0.9f);

        private void SpawnAbove(string entityId, string text, Color color, float scale)
        {
            var body = bodies.Find(entityId);
            if (body != null) { Spawn(Above(body), text, color, scale); return; }
            pending.Add(new Pending { EntityId = entityId, Text = text, Color = color, Scale = scale, Expire = Time.unscaledTime + PendingSeconds });
        }

        private void FlushPending()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i];
                var body = bodies.Find(p.EntityId);
                if (body != null) Spawn(Above(body), p.Text, p.Color, p.Scale);
                if (body != null || Time.unscaledTime > p.Expire) pending.RemoveAt(i);
            }
        }

        private void Spawn(Vector3 at, string text, Color color, float scale)
        {
            var pop = pops[nextPop];
            nextPop = (nextPop + 1) % pops.Length;
            pop.Active = true;
            pop.Born = Time.unscaledTime;
            pop.At = at;
            pop.Text = text;
            pop.Color = color;
            pop.Scale = scale;
        }

        private void Tone(AudioClip clip)
        {
            if (audio != null && clip != null) audio.PlayOneShot(clip);
        }

        public void Dispose()
        {
            cameraFit.Shake = Vector3.zero;
            if (driver != null) ElevatorDestroy.Kill(driver.gameObject);
            if (root != null) ElevatorDestroy.Kill(root);
            if (beep != null) ElevatorDestroy.Kill(beep);
            if (ding != null) ElevatorDestroy.Kill(ding);
        }
    }

    /// <summary>파일 없이 만든 짧은 소리 — 삑(정원 초과)과 띵(득점).</summary>
    public static class ElevatorTones
    {
        private const int Rate = 22050;

        public static AudioClip Beep()
        {
            // 880 Hz 네모파 0.5초. 소리가 너무 거칠지 않게 작게.
            int n = Rate / 2;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float phase = i * 880f / Rate;
                data[i] = (phase - Mathf.Floor(phase) < 0.5f ? 1f : -1f) * 0.12f * Mathf.Min(1f, (n - i) / (Rate * 0.05f));
            }
            return Make("ElevatorBeep", data);
        }

        public static AudioClip Ding()
        {
            // 600→1200 Hz로 올라가는 사인파 0.25초.
            int n = Rate / 4;
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float f = Mathf.Lerp(600f, 1200f, i / (float)n);
                phase += f / Rate;
                data[i] = Mathf.Sin(phase * Mathf.PI * 2f) * 0.2f * (1f - i / (float)n);
            }
            return Make("ElevatorDing", data);
        }

        private static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
