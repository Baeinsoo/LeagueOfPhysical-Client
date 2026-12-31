using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace LOP
{
    /// <summary>
    /// 열차 꼬리 바람을 <b>타고 있다</b>는 표시(클라 전용). 바람을 받는 새마다 등 뒤로 하늘빛 바람 꼬리 세 줄이 붙고 — 남이 타는 것도 읽힌다 —
    /// 내 새면 옅은 속도선이 흐르고 탈 때 "슈욱" 소리가 난다. 빨라지는 정도는 시뮬이 정한다. 여기는 그림과 소리뿐이다.
    /// </summary>
    public class FlappyTailWindFx : ITickable, IDisposable
    {
        //  켜는 문턱과 끄는 문턱을 떨어뜨린다 — 가장자리에서 오르내릴 때 깜박이지 않게.
        private const float On = 0.3f, Off = 0.12f, SoundGap = 0.8f;
        private static readonly (float y, float width)[] Streams = { (0.05f, 0.16f), (0.45f, 0.30f), (0.95f, 0.16f) };

        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly FlappyPathMoverField field;
        private readonly FlappyConfig config;
        private readonly FlappyDashFx dashFx;
        private readonly IFlappyAudio audio;

        private sealed class Rider { public UnityEngine.Transform View; public GameObject Root; public TrailRenderer[] Trails; public bool Riding; }
        private readonly Dictionary<string, Rider> riders = new Dictionary<string, Rider>();
        private Material material;
        private float clock, lastSoundAt = -10f, nextLookupAt;

        internal Func<string, UnityEngine.Transform> viewLookup = FlappyDashFx.DefaultViewLookup;
        internal bool IsRiding(string entityId) => riders.TryGetValue(entityId, out var r) && r.Riding;

        public FlappyTailWindFx(IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry, FlappyPathMoverField field,
                                FlappyConfig config, FlappyDashFx dashFx, IFlappyAudio audio)
        {
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.field = field;
            this.config = config;
            this.dashFx = dashFx;
            this.audio = audio;
        }

        public void Tick() => Tick(Time.deltaTime);

        internal void Tick(float deltaTime)
        {
            if (field.Count == 0) { return; }
            clock += deltaTime;
            bool mayLookup = clock >= nextLookupAt;
            if (mayLookup) { nextLookupAt = clock + 0.5f; }
            float mine = 0f;
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Get<EntityKind>()?.Kind != EntityType.Character) { continue; }
                if (riders.TryGetValue(entity.Id, out Rider rider) == false) { riders[entity.Id] = rider = new Rider(); }
                if (rider.View == null)
                {
                    //  씬을 뒤지는 일이라 매 프레임 하지 않는다.
                    rider.View = mayLookup ? viewLookup(entity.Id) : null;
                    if (rider.View == null) { rider.Riding = false; continue; }
                }
                Vector3 at = rider.View.position;
                bool still = (entity.Get<FlappyStun>()?.StunRemaining ?? 0f) > 0f || (entity.Get<FinishState>()?.Finished ?? false);
                float strength = still ? 0f : field.StrengthSeenAt(at.x, at.y + config.BodyRadius);
                bool riding = strength >= (rider.Riding ? Off : On);
                bool isMine = entity.Id == playerContext.entityId;
                if (isMine)
                {
                    mine = riding ? strength : 0f;
                    if (riding && rider.Riding == false && clock - lastSoundAt >= SoundGap)
                    {
                        lastSoundAt = clock;
                        audio.Play(FlappySfx.Whoosh);
                    }
                }
                rider.Riding = riding;
                if (riding && rider.Root == null) { Attach(rider); }
                if (rider.Root == null) { continue; }
                rider.Root.transform.SetPositionAndRotation(at, Quaternion.identity);
                for (int i = 0; i < rider.Trails.Length; i++)
                {
                    rider.Trails[i].emitting = riding;
                    rider.Trails[i].widthMultiplier = Streams[i].width * (0.5f + 0.5f * strength);
                }
            }
            dashFx?.SetWind(mine);
        }

        private void Attach(Rider rider)
        {
            if (material == null)
            {
                material = new Material(Shader.Find("Sprites/Default")) { name = "FlappyTailWind", hideFlags = HideFlags.HideAndDontSave };
            }
            rider.Root = new GameObject("FlappyTailWindTrail");
            rider.Root.transform.position = rider.View.position;
            rider.Trails = new TrailRenderer[Streams.Length];
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.55f, 0.88f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            for (int i = 0; i < Streams.Length; i++)
            {
                var go = new GameObject("Stream" + i);
                go.transform.SetParent(rider.Root.transform, false);
                go.transform.localPosition = new Vector3(-0.35f, Streams[i].y, 0.25f);   // 몸 뒤로 깔아 새를 가리지 않는다
                var trail = go.AddComponent<TrailRenderer>();
                trail.time = 0.5f;
                trail.minVertexDistance = 0.08f;
                trail.sharedMaterial = material;
                trail.colorGradient = gradient;
                trail.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f);
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.emitting = false;
                rider.Trails[i] = trail;
            }
        }

        public void Dispose()
        {
            dashFx?.SetWind(0f);
            foreach (Rider rider in riders.Values) { Kill(rider.Root); }
            riders.Clear();
            Kill(material);
            material = null;
        }

        private static void Kill(Object obj)
        {
            if (obj == null) { return; }
            if (UnityEngine.Application.isPlaying) { Object.Destroy(obj); }
            else { Object.DestroyImmediate(obj); }
        }
    }
}
