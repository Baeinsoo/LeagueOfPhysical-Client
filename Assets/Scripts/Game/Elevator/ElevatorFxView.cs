using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using E = LOP.Elevator;

namespace LOP
{
    /// <summary>
    /// 연출. 칸의 닫힌 틱(LastCloseTick)이나 사람의 득점 틱(LastGainTick)이 바뀌면 한 번씩 터뜨린다.
    /// 정원 초과면 "삐— 정원 초과!"와 카메라 흔들림·삑 소리, 득점이면 머리 위 "+N", 틀린 층 짐을 들고 탄 사람은 "N층 짐인데…".
    /// 글은 미리 만든 몇 개를 돌려 쓴다(사건마다 새로 만들지 않는다). 첫 상태는 바탕으로만 삼아 접속 직후 옛 사건을 되풀이하지 않는다.
    /// </summary>
    public sealed class ElevatorFxView : ITickable, IDisposable
    {
        public const int PopCount = 8;
        public const float PopSeconds = 1.4f;
        public const float ShakeSeconds = 0.4f;
        public const float ShakeAmplitude = 0.25f;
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

        private readonly ElevatorClientState state;
        private readonly ElevatorCameraFit cameraFit;
        private readonly ElevatorBodyLookup bodies = new ElevatorBodyLookup();
        private readonly Pop[] pops = new Pop[PopCount];
        private readonly long[] lastClose = { long.MinValue, long.MinValue };
        private readonly Dictionary<string, long> lastGain = new Dictionary<string, long>();
        private int seenVersion = -2;
        private bool baselined;
        private float shakeStart = -10f;
        private int nextPop;
        private GameObject root;
        private AudioSource audio;
        private AudioClip beep, ding;
        private KnockbackLateUpdateDriver driver;

        public ElevatorFxView(ElevatorClientState state, ElevatorCameraFit cameraFit)
        {
            this.state = state;
            this.cameraFit = cameraFit;
        }

        public void Tick()
        {
            if (driver == null)
            {
                root = new GameObject("ElevatorFx");
                audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 0f;
                for (int i = 0; i < pops.Length; i++)
                    pops[i] = new Pop { Face = ElevatorSignFace.Create("Pop" + i, root.transform, true) };
                driver = KnockbackLateUpdateDriver.Create("ElevatorFxDriver", Place);
            }
            ApplyShake();
        }

        private void ApplyShake()
        {
            float age = Time.unscaledTime - shakeStart;
            if (age >= ShakeSeconds)
            {
                if (cameraFit.Shake != Vector3.zero) cameraFit.Shake = Vector3.zero;
                return;
            }
            float k = 1f - age / ShakeSeconds;
            cameraFit.Shake = new Vector3(Mathf.Sin(age * 70f), Mathf.Cos(age * 83f) * 0.6f, 0f) * (ShakeAmplitude * k);
        }

        private void Place()
        {
            if (root == null) return;
            Detect();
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
                float k = age / PopSeconds;
                pop.Face?.ShowPop(pop.At + Vector3.up * (age * 0.9f), ElevatorCameraFit.View, pop.Scale, pop.Text, pop.Color, 1f - k * k);
            }
        }

        private void Detect()
        {
            var s = state.State;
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
                lastGain.TryGetValue(p.EntityId, out long seen);
                if (!lastGain.ContainsKey(p.EntityId)) seen = long.MinValue;
                if (p.LastGainTick == seen) continue;
                lastGain[p.EntityId] = p.LastGainTick;
                if (p.LastGain <= 0) continue;
                var body = bodies.Find(p.EntityId);
                if (body == null) continue;
                Spawn(body.position + Vector3.up * (ElevatorBoxView.CarryHeight + 0.9f), "+" + p.LastGain, GainColor, 0.8f);
                Tone(ding ??= ElevatorTones.Ding());
            }
        }

        private void OnClosed(int index, E.ElevatorCar car, E.ElevatorMatchState s)
        {
            var rect = E.ElevatorLayout.Car(index);
            if (car.LastResult == E.ElevatorCloseResult.Overload)
            {
                Spawn(new Vector3(rect.CenterX, 1.8f, 5.2f), "삐— 정원 초과!", ElevatorSignFace.OverColor, 1f);
                shakeStart = Time.unscaledTime;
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
                Spawn(body.position + Vector3.up * (ElevatorBoxView.CarryHeight + 0.9f), box.Floor + "층 짐인데…", MissColor, 0.7f);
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
