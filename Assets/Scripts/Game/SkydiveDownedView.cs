using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 쓰러진 몸(<see cref="SkydiveDowned"/>)의 만화 장면을 치비 Model 자식에 그린다 — 납작·종잇장·그을림, 별·먼지·연기, 마지막 "펑" 뒤 숨김.
    /// 뿌리는 보간기가 덮고 이름표·HUD가 읽으므로 Model만 만진다. 기울기(<see cref="PostureTiltView"/>, 3050)가 Model 위치를 쓴 뒤에 얹는다.
    /// 월드는 쓰러진 몸을 얼려 두고, 부활은 서버가 컴포넌트를 떼는 순간이라 여기서는 시간표만 그린다.
    /// </summary>
    public sealed class SkydiveDownedView : ILateTickable, System.IDisposable
    {
        private const float HearingRange = 14f;
        private const float StartSoundMaxProgress = 0.5f;
        private static readonly string[] ScorchProps = { "_TopColor", "_SleeveColor", "_BottomColor", "_ShoeColor", "_SkinColor", "_HairColor" };

        private sealed class Body
        {
            public GameObject Visual;
            public Transform Model;
            public Vector3 RestScale;
            public Vector3 LastWrittenPosition;
            public Vector3 LastBase;
            public bool Applied;
            public long StartTick = -1;
            public bool PoofPlayed;
            public bool Scorched;
            public Renderer[] Renderers;
            public MaterialPropertyBlock[] Saved;
            public bool RenderersOff;
            public GameObject Fx;
            public GameObject Stars;
            public Transform Dust;
            public Transform Spikes;
            public Transform Smoke;
            public Transform Puff;
        }

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly IFlappyAudio audio;
        private readonly IGameDataStore gameDataStore;
        private readonly Dictionary<string, Body> bodies = new Dictionary<string, Body>();
        private readonly List<string> gone = new List<string>();
        private Material starMat, dustMat, spikeMat, smokeMat;

        public SkydiveDownedView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry,
                                 GameFramework.Runner.IRunner runner, IFlappyAudio audio, IGameDataStore gameDataStore)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.runner = runner;
            this.audio = audio;
            this.gameDataStore = gameDataStore;
        }

        public void LateTick()
        {
            var updater = runner?.tickUpdater;
            if (updater == null || updater.interval <= 0d)
            {
                return;
            }
            Tick((float)((updater.elapsedTime - updater.interval) / updater.interval), Time.time);
        }

        internal void Tick(float renderTick, float now)
        {
            gone.Clear();
            foreach (var pair in bodies)
            {
                if (entityRegistry.Contains(pair.Key) == false)
                {
                    gone.Add(pair.Key);
                }
            }
            foreach (var id in gone)
            {
                Forget(bodies[id]);
                bodies.Remove(id);
            }

            foreach (var entity in entityRegistry.All)
            {
                var downed = entity.Get<SkydiveDowned>();
                bodies.TryGetValue(entity.Id, out var body);
                if (downed == null && (body == null || body.Applied == false))
                {
                    continue;
                }
                if (actorRegistry.TryGet(entity.Id, out var actor) == false || actor == null)
                {
                    continue;
                }
                var visual = actor.visualGameObject;
                if (visual == null || ChibiDresser.IsChibi(visual) == false)
                {
                    continue;
                }
                var model = visual.transform.Find(ChibiRig.ModelChildName);
                if (model == null)
                {
                    continue;
                }

                if (body == null || body.Visual != visual || body.Model != model)
                {
                    if (body != null) Forget(body);
                    body = Capture(visual, model);
                    bodies[entity.Id] = body;
                }

                if (downed == null)
                {
                    Release(body);
                    continue;
                }
                Show(entity, downed, body, renderTick, now);
            }
        }

        private static Body Capture(GameObject visual, Transform model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            return new Body { Visual = visual, Model = model, RestScale = model.localScale, Renderers = renderers };
        }

        private void Show(GameFramework.World.Entity entity, SkydiveDowned downed, Body b, float renderTick, float now)
        {
            float t = SkydiveDownedLook.Progress(renderTick, downed.StartTick, downed.EndTick);

            if (b.StartTick != downed.StartTick)
            {
                bool late = t > StartSoundMaxProgress;
                b.StartTick = downed.StartTick;
                b.PoofPlayed = t >= SkydiveDownedLook.PoofAt && late;
                if (late == false && Audible(entity))
                {
                    audio.Play(downed.Cause == SkydiveRespawnCause.Landing ? FlappySfx.Splat
                        : downed.Cause == SkydiveRespawnCause.Laser ? FlappySfx.Zap : FlappySfx.Flutter);
                }
            }
            if (b.PoofPlayed == false && t >= SkydiveDownedLook.PoofAt)
            {
                b.PoofPlayed = true;
                if (Audible(entity))
                {
                    audio.Play(FlappySfx.Poof);
                }
            }

            //  기울기 뷰가 이번 프레임 쓴 위치가 있으면 그 위에, 아무도 안 썼으면 내가 지난번 얹기 전 값 위에 얹는다.
            Vector3 basePosition = b.Applied && b.Model.localPosition == b.LastWrittenPosition ? b.LastBase : b.Model.localPosition;
            Vector3 position = basePosition + SkydiveDownedLook.ModelOffset(downed.Cause, t);
            b.Model.localPosition = position;
            b.LastBase = basePosition;
            b.LastWrittenPosition = b.Model.localPosition;
            b.Model.localScale = Vector3.Scale(b.RestScale, SkydiveDownedLook.ModelScale(downed.Cause, t));
            b.Applied = true;

            bool hidden = SkydiveDownedLook.Hidden(t);
            SetRenderers(b, hidden == false);

            bool scorch = downed.Cause == SkydiveRespawnCause.Laser && hidden == false;
            SetScorch(b, scorch);

            UpdateFx(b, downed.Cause, t, now, hidden);
        }

        private bool Audible(GameFramework.World.Entity entity)
        {
            string mine = gameDataStore?.userEntityId;
            if (string.IsNullOrEmpty(mine) || mine == entity.Id)
            {
                return true;
            }
            var me = entityRegistry.Get(mine)?.Get<GameFramework.World.Transform>();
            var other = entity.Get<GameFramework.World.Transform>();
            if (me == null || other == null)
            {
                return true;
            }
            return (me.Position - other.Position).Length() <= HearingRange;
        }

        private void Release(Body b)
        {
            b.Model.localScale = b.RestScale;
            if (b.Model.localPosition == b.LastWrittenPosition)
            {
                b.Model.localPosition = b.LastBase;
            }
            b.Applied = false;
            b.StartTick = -1;
            b.PoofPlayed = false;
            SetRenderers(b, true);
            SetScorch(b, false);
            DestroyFx(b);
        }

        private static void SetRenderers(Body b, bool on)
        {
            if (b.RenderersOff == !on)
            {
                return;
            }
            b.RenderersOff = !on;
            foreach (var r in b.Renderers)
            {
                if (r != null) r.enabled = on;
            }
        }

        private static void SetScorch(Body b, bool on)
        {
            if (b.Scorched == on)
            {
                return;
            }
            b.Scorched = on;
            var block = new MaterialPropertyBlock();
            if (on)
            {
                b.Saved = new MaterialPropertyBlock[b.Renderers.Length];
                for (int i = 0; i < b.Renderers.Length; i++)
                {
                    var r = b.Renderers[i] as SkinnedMeshRenderer;
                    if (r == null) continue;
                    b.Saved[i] = new MaterialPropertyBlock();
                    r.GetPropertyBlock(b.Saved[i]);
                    r.GetPropertyBlock(block);
                    foreach (var prop in ScorchProps) block.SetColor(prop, SkydiveDownedLook.ScorchColor);
                    r.SetPropertyBlock(block);
                }
                return;
            }
            if (b.Saved == null)
            {
                return;
            }
            //  블록째 되돌리면 그사이 바뀐 얼굴 칸이 지워진다 — 칠한 색 칸만 원래 값으로.
            for (int i = 0; i < b.Renderers.Length; i++)
            {
                var r = b.Renderers[i] as SkinnedMeshRenderer;
                if (r == null || b.Saved[i] == null) continue;
                r.GetPropertyBlock(block);
                foreach (var prop in ScorchProps)
                {
                    if (b.Saved[i].HasColor(prop)) block.SetColor(prop, b.Saved[i].GetColor(prop));
                }
                r.SetPropertyBlock(block);
            }
            b.Saved = null;
        }

        // ---------------- 효과 ----------------

        private void EnsureMaterials()
        {
            if (starMat != null) return;
            starMat = CardRushDraw.Opaque("Downed_Star", new Color(1f, 0.88f, 0.3f));
            dustMat = CardRushDraw.Opaque("Downed_Dust", new Color(0.72f, 0.6f, 0.45f));
            spikeMat = CardRushDraw.Opaque("Downed_Spike", new Color(0.12f, 0.12f, 0.12f));
            smokeMat = CardRushDraw.Opaque("Downed_Smoke", new Color(0.55f, 0.55f, 0.58f));
        }

        private void UpdateFx(Body b, SkydiveRespawnCause cause, float t, float now, bool hidden)
        {
            EnsureMaterials();
            if (b.Fx == null)
            {
                b.Fx = CardRushDraw.Node("DownedFx", b.Visual.transform);
                if (cause == SkydiveRespawnCause.Landing)
                {
                    var dust = CardRushDraw.Primitive(PrimitiveType.Cylinder, "Dust", b.Fx.transform, dustMat);
                    b.Dust = dust.transform;
                    b.Stars = SkydiveStarsDraw.Make(b.Fx.transform, starMat);
                    b.Stars.transform.localPosition = new Vector3(0f, 2.4f, 0f);
                }
                else if (cause == SkydiveRespawnCause.Laser)
                {
                    b.Spikes = CardRushDraw.Node("Spikes", b.Fx.transform).transform;
                    b.Spikes.localPosition = new Vector3(0f, 1.7f, 0f);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * 90f;
                        var spike = CardRushDraw.Primitive(PrimitiveType.Capsule, "Spike", b.Spikes, spikeMat);
                        spike.transform.localRotation = Quaternion.Euler(0f, a, 25f);
                        spike.transform.localPosition = Quaternion.Euler(0f, a, 0f) * new Vector3(0.15f, 0.2f, 0f);
                        spike.transform.localScale = new Vector3(0.1f, 0.3f, 0.1f);
                    }
                    b.Smoke = CardRushDraw.Node("Smoke", b.Fx.transform).transform;
                    for (int i = 0; i < 3; i++)
                    {
                        var puff = CardRushDraw.Primitive(PrimitiveType.Sphere, "Puff", b.Smoke, smokeMat);
                        puff.transform.localScale = Vector3.one * 0.3f;
                    }
                }
                b.Puff = CardRushDraw.Primitive(PrimitiveType.Sphere, "Poof", b.Fx.transform, smokeMat).transform;
                b.Puff.gameObject.SetActive(false);
            }

            b.Fx.SetActive(hidden == false || b.Puff != null);

            if (b.Dust != null)
            {
                float k = Mathf.Clamp01(t / 0.3f);
                b.Dust.gameObject.SetActive(t < 0.4f);
                b.Dust.localScale = new Vector3(Mathf.Lerp(0.8f, 3.5f, k), 0.03f, Mathf.Lerp(0.8f, 3.5f, k));
                b.Dust.localPosition = new Vector3(0f, 0.05f, 0f);
            }
            if (b.Stars != null)
            {
                b.Stars.SetActive(t < SkydiveDownedLook.PoofAt);
                b.Stars.transform.localRotation = Quaternion.Euler(0f, now * 300f, 0f);
            }
            if (b.Spikes != null)
            {
                b.Spikes.gameObject.SetActive(t < SkydiveDownedLook.PoofAt);
            }
            if (b.Smoke != null)
            {
                b.Smoke.gameObject.SetActive(t < SkydiveDownedLook.PoofAt);
                for (int i = 0; i < b.Smoke.childCount; i++)
                {
                    float rise = Mathf.Repeat(now * 0.8f + i * 0.33f, 1f);
                    b.Smoke.GetChild(i).localPosition = new Vector3(Mathf.Sin(i * 2f + rise * 3f) * 0.15f, 1.2f + rise * 1.2f, 0f);
                    b.Smoke.GetChild(i).localScale = Vector3.one * Mathf.Lerp(0.25f, 0.5f, rise);
                }
            }
            if (b.Puff != null)
            {
                float k = Mathf.Clamp01((t - SkydiveDownedLook.PoofAt) / (1f - SkydiveDownedLook.PoofAt));
                bool on = t >= SkydiveDownedLook.PoofAt && t < 1f;
                b.Puff.gameObject.SetActive(on);
                b.Puff.localPosition = new Vector3(0f, 0.8f, 0f);
                b.Puff.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.4f, k);
            }
        }

        private static void DestroyFx(Body b)
        {
            if (b.Fx != null) DestroyAny(b.Fx);
            b.Fx = null;
            b.Stars = null;
            b.Dust = b.Spikes = b.Smoke = b.Puff = null;
        }

        private static void Forget(Body b)
        {
            if (b.Model != null)
            {
                SetRenderers(b, true);
                SetScorch(b, false);
            }
            DestroyFx(b);
        }

        private static void DestroyAny(Object o)
        {
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        public void Dispose()
        {
            foreach (var b in bodies.Values) Forget(b);
            bodies.Clear();
            foreach (var m in new[] { starMat, dustMat, spikeMat, smokeMat })
            {
                if (m != null) DestroyAny(m);
            }
            starMat = dustMat = spikeMat = smokeMat = null;
        }
    }
}
