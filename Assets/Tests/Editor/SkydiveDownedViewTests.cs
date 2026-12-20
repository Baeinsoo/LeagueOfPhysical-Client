using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>쓰러진 몸의 만화 장면 — Model 변형·숨김·소리.</summary>
    public class SkydiveDownedViewTests
    {
        private sealed class FakeAudio : IFlappyAudio
        {
            public readonly List<FlappySfx> Played = new List<FlappySfx>();
            public void Play(FlappySfx sfx) => Played.Add(sfx);
            public void StartMusic() { }
            public void StopMusic() { }
            public void SetFinalStretch(bool on) { }
            public void DuckMusic() { }
        }

        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private ActorRegistry actors;
        private GameFramework.World.EntityRegistry entities;
        private FakeAudio audio;
        private SkydiveDownedView view;
        private readonly List<Vector3> shakes = new List<Vector3>();
        private readonly List<GameObject> spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            actors = new ActorRegistry();
            entities = new GameFramework.World.EntityRegistry();
            audio = new FakeAudio();
            view = new SkydiveDownedView(actors, entities, null, audio, new Store(), null, null);
            shakes.Clear();
            view.applyShake = v => shakes.Add(v);
        }

        [TearDown]
        public void TearDown()
        {
            view.Dispose();
            foreach (var go in spawned) if (go != null) Object.DestroyImmediate(go);
            spawned.Clear();
        }

        private GameFramework.World.Entity Diver(string id)
        {
            var entity = new GameFramework.World.Entity(id);
            entity.Add(new GameFramework.World.Transform());
            entity.Add(new GameFramework.World.Velocity());
            entity.Add(new Posture());
            entity.Add(new MotionState { Value = SkydiveMotionState.Walking });
            entities.Add(entity);

            var actorGo = new GameObject("Actor_" + id);
            spawned.Add(actorGo);
            var entityView = actorGo.AddComponent<LOPEntityView>();
            var actor = actorGo.AddComponent<LOPActor>();
            actor.SetEntityId(id);
            actor.SetView(entityView);
            var chibi = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"), actorGo.transform, false);
            spawned.Add(chibi);
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(entityView, chibi);
            var tilt = actorGo.AddComponent<PostureTiltView>();
            typeof(PostureTiltView).GetField("entityRegistry", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(tilt, entities);
            tilt.SetEntityId(id);
            actors.Add(actor);
            return entity;
        }

        private static void Down(GameFramework.World.Entity e, SkydiveRespawnCause cause, long start = 100, long end = 200)
            => e.Add(new SkydiveDowned { StartTick = start, EndTick = end, Cause = cause });

        private Transform ModelOf(string id)
        {
            actors.TryGet(id, out var actor);
            return actor.GetComponent<LOPEntityView>().visualGameObject.transform.Find(ChibiRig.ModelChildName);
        }

        //  실제 프레임 순서(VContainer 뷰 → MonoBehaviour LateUpdate)를 그대로 흉내 낸다.
        private void RunTilt(string id)
        {
            actors.TryGet(id, out var actor);
            typeof(PostureTiltView).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(actor.GetComponent<PostureTiltView>(), null);
        }

        private void Frame(string id, float renderTick, float now)
        {
            view.Tick(renderTick, now);
            RunTilt(id);
        }

        [Test]
        public void 쓰러지면_Model이_장면_시간표대로_변한다()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            Down(me, SkydiveRespawnCause.Landing);

            Frame("me", 150f, 0f);

            var expected = Vector3.Scale(rest, SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Landing, 0.5f, 0f, 0f).Scale);
            Assert.AreEqual(expected.y, ModelOf("me").localScale.y, 0.01f);
            Assert.AreEqual(expected.x, ModelOf("me").localScale.x, 0.01f);
            Assert.Greater(ModelOf("me").localScale.x, rest.x * 1.5f);
        }

        private PostureTiltView TiltOf(string id)
        {
            actors.TryGet(id, out var actor);
            return actor.GetComponent<PostureTiltView>();
        }

        [Test]
        public void 문에_맞은_멈춘_컷은_몸도_같이_멈춘다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;   // 다이브 자세로 문에 맞았다
            Down(me, SkydiveRespawnCause.Door);

            Frame("me", 100f, 0f);   // 맞은 순간부터 본다 — 처음 본 프레임이 늦으면 쾅부터 다시 튼다
            //  진행률 0.045~0.105가 멈춘 컷이다(장면 시간이 0.045에 머문다). 그 안의 두 프레임.
            Frame("me", 104.6f, 0.046f);
            var rotation = ModelOf("me").localRotation;
            var scale = ModelOf("me").localScale;
            float atCut = TiltOf("me").CurrentPitch;
            Assert.Less(atCut, 160f, "멈춘 컷까지 장면 시간만큼 돌아 왔다");
            Frame("me", 110f, 0.1f);

            Assert.AreEqual(atCut, TiltOf("me").CurrentPitch, 1e-3f, "멈춘 동안 돌지 않는다");
            Assert.AreEqual(0f, Quaternion.Angle(rotation, ModelOf("me").localRotation), 1e-3f);
            Assert.AreEqual(scale, ModelOf("me").localScale, "멈춘 동안 눌림도 그대로");
        }

        [Test]
        public void 서버가_착지_틱을_늦춰도_선_몸이_다시_기울지_않는다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;
            Down(me, SkydiveRespawnCause.Landing);
            for (float tick = 100f; tick <= 115f; tick += 1f)
            {
                Frame("me", tick, (tick - 100f) * 0.01f);
            }
            Assert.AreEqual(0f, TiltOf("me").CurrentPitch, 1e-3f, "전제: 이미 똑바로 섰다");

            me.Get<SkydiveDowned>().StartTick = 110;   // 서버 보정이 같은 장면의 시작 틱만 덮는다(장면 시간이 0.1 뒤로)
            Frame("me", 116f, 0.16f);

            Assert.AreEqual(0f, TiltOf("me").CurrentPitch, 1e-3f, "장면 시간이 뒤로 가도 몸은 되감기지 않는다");
        }

        [Test]
        public void 서버가_원인을_바꿔도_선_몸이_닿은_자세로_돌아가지_않는다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;
            Down(me, SkydiveRespawnCause.Landing);
            for (float tick = 100f; tick <= 115f; tick += 1f)
            {
                Frame("me", tick, (tick - 100f) * 0.01f);
            }
            Assert.AreEqual(0f, TiltOf("me").CurrentPitch, 1e-3f, "전제: 이미 똑바로 섰다");

            me.Get<SkydiveDowned>().Cause = SkydiveRespawnCause.Door;   // 장면이 처음부터 다시 튼다
            Frame("me", 116f, 0.16f);

            Assert.AreEqual(0f, TiltOf("me").CurrentPitch, 1e-3f);
        }

        [Test]
        public void 다이브로_셔터에_끼면_멈춘_컷_뒤_천천히_일어나_종잇장이_된다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;
            Down(me, SkydiveRespawnCause.Door);

            float last = 165f, biggestDrop = 0f, uprightAt = -1f;
            for (int i = 0; i <= 30; i++)   // 60프레임/초로 0.5초
            {
                float progress = i / 60f;
                Frame("me", 100f + progress * 100f, progress);
                float pitch = TiltOf("me").CurrentPitch;
                if (progress > SkydiveDownedLook.HitStopAt(SkydiveRespawnCause.Door) + SkydiveDownedLook.HitStop)
                {
                    biggestDrop = Mathf.Max(biggestDrop, last - pitch);
                }
                if (pitch <= 0f && uprightAt < 0f) uprightAt = progress;
                last = pitch;
            }

            Assert.Less(biggestDrop, 15f, "멈춘 컷 뒤엔 한 프레임에 15도 넘게 벌떡 서지 않는다");
            Assert.That(uprightAt, Is.InRange(0f, 0.27f), "종잇장이 넘어가기(0.27) 전엔 다 선다");
        }

        [Test]
        public void 다이브로_레이저에_맞으면_감전_연출_전에_선다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;
            Down(me, SkydiveRespawnCause.Laser);
            for (int i = 0; i <= 8; i++)   // 60프레임/초로 0.133초 — 멈춘 컷(0.02~0.08) 뒤 그림 시간이 오그라듦 끝(0.085)에 닿는 때
            {
                float progress = i / 60f;
                Frame("me", 100f + progress * 100f, progress);
            }
            Assert.AreEqual(0f, TiltOf("me").CurrentPitch, 1e-3f, "감전에 늘고 오그라드는 모습이 선 몸으로 보여야 한다");
        }

        [Test]
        public void 셔터_멈춘_컷을_한_프레임에_건너뛰어도_컷_전만큼은_빠르게_돈다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;
            Down(me, SkydiveRespawnCause.Door);
            Frame("me", 100f, 0f);
            Frame("me", 112f, 0.12f);   // 끊김 — 컷(0.045)과 멈춤을 한 번에 넘었다

            Assert.Less(TiltOf("me").CurrentPitch, 80f, "컷 전 0.045는 빠르게(90도) 돈다");
        }

        [Test]
        public void 숨김_구간에서_처음_본_장면은_몸을_보이지_않는다()
        {
            var other = Diver("other");
            RunTilt("other");
            TiltOf("other").CurrentPitch = 165f;
            Down(other, SkydiveRespawnCause.Landing);

            Frame("other", 190f, 0f);   // 재접속 등으로 진행률 0.9에 처음 봤다

            Assert.AreEqual(Vector3.zero, ModelOf("other").localScale, "펑 연기 뒤에는 몸이 없다");
        }

        [Test]
        public void 착지_직후엔_아직_닿은_자세에서_돌고_있다()
        {
            var me = Diver("me");
            RunTilt("me");
            TiltOf("me").CurrentPitch = 165f;
            Down(me, SkydiveRespawnCause.Landing);

            Frame("me", 100f, 0f);
            Assert.AreEqual(165f, TiltOf("me").CurrentPitch, 1e-3f, "닿은 순간은 닿은 자세 그대로");
            Frame("me", 102f, 0.02f);

            Assert.That(TiltOf("me").CurrentPitch, Is.InRange(1f, 164f), "한 번에 서지 않고 닿은 자세에서 돈다");
        }

        private float MeasuredHeight(string id)
        {
            var bodies = (System.Collections.IDictionary)typeof(SkydiveDownedView).GetField("bodies", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);
            var body = bodies[id];
            var parts = (SkydiveDownedBody)body.GetType().GetField("Parts").GetValue(body);
            return parts.Height;
        }

        [Test]
        public void 엉덩방아로_납작한_채_쓰러져도_원래_키로_잰다()
        {
            var me = Diver("me");
            actors.TryGet("me", out var actor);
            var tilt = actor.GetComponent<PostureTiltView>();
            RunTilt("me");
            //  몸은 그림마다 처음 쓰러질 때 한 번만 잰다 — 그 처음이 납작한 채일 때를 본다.
            float rest = SkydiveDownedBody.Capture(actor.visualGameObject.transform, ModelOf("me")).Height;

            //  엉덩방아 납작함이 걸린 프레임 — 다음 프레임에 쓰러진다.
            tilt.DownedScale = new Vector3(1.4f, 0.5f, 1.4f);
            RunTilt("me");
            Assert.AreEqual(0.5f, tilt.AppliedDownedScale.y, 1e-4f, "자세 기울기가 건 배율을 기록한다");
            Down(me, SkydiveRespawnCause.Landing, start: 200, end: 300);
            Frame("me", 201f, 0.2f);

            Assert.AreEqual(rest, MeasuredHeight("me"), rest * 0.05f);
        }

        [Test]
        public void 풀리면_Model이_원래대로()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            var restPos = ModelOf("me").localPosition;
            var restRot = ModelOf("me").localRotation;
            Down(me, SkydiveRespawnCause.Door);
            Frame("me", 175f, 0f);
            Assert.Greater(Quaternion.Angle(restRot, ModelOf("me").localRotation), 80f, "문 장면의 넘어짐이 틸트 뒤에도 남는다");

            me.Remove<SkydiveDowned>();
            Frame("me", 176f, 0.1f);
            Assert.AreNotEqual(rest, ModelOf("me").localScale, "장면 도중에 풀리면(예측 취소) 한 번에 튀지 않고 녹아 돌아온다");
            Frame("me", 186f, 0.1f + SkydiveDownedLook.CancelBlendSeconds);

            Assert.AreEqual(rest, ModelOf("me").localScale);
            Assert.AreEqual(restPos, ModelOf("me").localPosition);
            Assert.AreEqual(0f, Quaternion.Angle(restRot, ModelOf("me").localRotation), 0.01f);
        }

        [Test]
        public void 틸트가_처음_보기_전에_쓰러져도_쉬는_자세를_기억한다()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            var restPos = ModelOf("me").localPosition;
            Down(me, SkydiveRespawnCause.Landing);
            view.Tick(150f, 0f);
            Assert.AreEqual(rest, ModelOf("me").localScale, "뷰는 Model을 직접 쓰지 않는다");
            RunTilt("me");

            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.1f);
            Frame("me", 161f, 0.1f + SkydiveDownedLook.CancelBlendSeconds);

            Assert.AreEqual(rest, ModelOf("me").localScale);
            Assert.AreEqual(restPos, ModelOf("me").localPosition);
        }

        [Test]
        public void 끝난_뒤_부활_전엔_숨긴다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Laser);

            Frame("me", 210f, 0f);

            Assert.AreEqual(Vector3.zero, ModelOf("me").localScale);
        }

        [Test]
        public void 몸이_사라지면_크기를_돌려놓는다()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 150f, 0f);
            actors.TryGet("me", out var actor);
            var tilt = actor.GetComponent<PostureTiltView>();

            entities.Remove("me");
            view.Tick(151f, 0.1f);

            Assert.AreEqual(Vector3.one, tilt.DownedScale);
            Assert.AreEqual(Vector3.zero, tilt.DownedOffset);
            Assert.AreEqual(Quaternion.identity, tilt.DownedRotation);
        }

        private static Color Block(Renderer r, string name)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.HasColor(name) ? block.GetColor(name) : new Color(-1, -1, -1, -1);
        }

        private SkinnedMeshRenderer BodyRenderer(string id) =>
            ModelOf(id).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_FxTint")));

        [Test]
        public void 레이저는_몸을_숯색으로_덮었다가_풀리면_벗긴다()
        {
            var me = Diver("me");
            var r = BodyRenderer("me");
            var b = new MaterialPropertyBlock();
            r.GetPropertyBlock(b);
            b.SetColor("_TopColor", new Color(0.9f, 0.1f, 0.1f));
            r.SetPropertyBlock(b);
            Down(me, SkydiveRespawnCause.Laser);

            Frame("me", 150f, 0f);
            var tint = Block(r, "_FxTint");
            Assert.AreEqual(1f, tint.a, 1e-4f, "덮는다");
            Assert.AreEqual(SkydiveDownedLook.ScorchColor.b, tint.b, 1e-3f);

            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.1f);
            Assert.AreEqual(0f, Block(r, "_FxTint").a, 1e-4f, "벗긴다");
            Assert.AreEqual(0.9f, Block(r, "_TopColor").r, 1e-4f, "옷 색은 그대로");
        }

        [Test]
        public void 땅과_문은_칠하지_않는다()
        {
            var me = Diver("me");
            var r = BodyRenderer("me");
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 150f, 0f);
            Assert.LessOrEqual(Block(r, "_FxTint").a, 0f);
        }

        [Test]
        public void 그을림_뒤에도_그사이_다른_칸_쓰기는_남는다()
        {
            var me = Diver("me");
            var r = ModelOf("me").GetComponentInChildren<SkinnedMeshRenderer>(true);
            Down(me, SkydiveRespawnCause.Laser);
            Frame("me", 150f, 0f);
            var live = new MaterialPropertyBlock();
            r.GetPropertyBlock(live);
            live.SetVector("_FaceMap_ST", new Vector4(0.25f, 0.5f, 0.75f, 0.1f));
            r.SetPropertyBlock(live);

            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.1f);

            var after = new MaterialPropertyBlock();
            r.GetPropertyBlock(after);
            Assert.AreEqual(0.75f, after.GetVector("_FaceMap_ST").z, 1e-4f);
        }

        [Test]
        public void 쓰러짐이_시작되면_소리_한_번()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);

            view.Tick(100f, 0f);
            view.Tick(120f, 0.1f);
            view.Tick(140f, 0.2f);
            Assert.AreEqual(new[] { FlappySfx.Splat }, audio.Played.ToArray());

            view.Tick(190f, 0.3f);
            view.Tick(195f, 0.4f);
            Assert.AreEqual(new[] { FlappySfx.Splat, FlappySfx.Tap, FlappySfx.Poof }, audio.Played.ToArray());
        }

        [Test]
        public void 원인별_시작_소리()
        {
            var a = Diver("a");
            Down(a, SkydiveRespawnCause.Laser);
            var b = Diver("b");
            Down(b, SkydiveRespawnCause.Door);
            view.Tick(100f, 0f);
            CollectionAssert.AreEquivalent(new[] { FlappySfx.Zap, FlappySfx.Clack }, audio.Played);
        }

        [Test]
        public void 늦게_합류하면_지난_소리는_없다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);

            view.Tick(160f, 0f);

            Assert.IsEmpty(audio.Played);
        }

        [Test]
        public void 조금_늦게_알면_쾅_소리부터_난다()
        {
            //  서버 확정이 왕복 시간만큼 늦게 와도(남의 몸·예측 못 한 경우) 쾅을 놓치지 않는다.
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);

            view.Tick(120f, 0f);   //  0.2만큼 늦게 처음 본다 — 따라잡기 없이는 쾅(0)을 건너뛴다

            Assert.AreEqual(new[] { FlappySfx.Splat }, audio.Played.ToArray());
        }

        [Test]
        public void 끝까지_간_장면이_풀리면_바로_원래대로()
        {
            //  부활(펑 뒤)은 녹이지 않는다 — 몸은 이미 연기에 가려 있다.
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 195f, 0f);

            me.Remove<SkydiveDowned>();
            Frame("me", 201f, 0.02f);

            Assert.AreEqual(rest, ModelOf("me").localScale);
        }

        [Test]
        public void 녹아_돌아오는_중에_다시_쓰러지면_새_장면을_그린다()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 110f, 0f);
            me.Remove<SkydiveDowned>();
            Frame("me", 111f, 0.02f);

            Down(me, SkydiveRespawnCause.Landing, start: 112, end: 212);
            Frame("me", 122f, 0.04f);
            Frame("me", 140f, 0.5f);

            Assert.Greater(ModelOf("me").localScale.x, rest.x * 1.5f, "새 장면의 납작한 몸");
        }

        [Test]
        public void 확정_시작_틱이_한두_틱_달라져도_쾅이_두_번_나지_않는다()
        {
            //  내 예측은 틱 100, 서버 확정은 101 — 되감기가 시작 틱을 바꿔도 장면을 처음부터 다시 틀지 않는다.
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing, start: 100, end: 200);
            view.Tick(100f, 0f);
            view.Tick(110f, 0.2f);
            Assert.AreEqual(new[] { FlappySfx.Splat }, audio.Played.ToArray(), "대조: 쾅은 한 번 났다");

            var d = me.Get<SkydiveDowned>();
            d.StartTick = 101; d.EndTick = 201;
            view.Tick(112f, 0.24f);
            view.Tick(120f, 0.4f);

            Assert.AreEqual(new[] { FlappySfx.Splat }, audio.Played.ToArray());
        }

        [Test]
        public void 같은_틱에_원인만_바뀌면_새_원인의_장면을_처음부터_그린다()
        {
            //  예측은 착지였는데 서버는 같은 틱에 문이 눌렀다.
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing, start: 100, end: 200);
            view.Tick(100f, 0f);
            me.Get<SkydiveDowned>().Cause = SkydiveRespawnCause.Door;
            view.Tick(105f, 0.1f);

            Assert.AreEqual(new[] { FlappySfx.Splat, FlappySfx.Clack }, audio.Played.ToArray(), "문 장면의 시작 소리");
        }

        [Test]
        public void 몸을_새로_잡은_직후_풀려도_크기가_0이_되지_않는다()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 110f, 0f);
            //  몸 그림을 다시 만든 것처럼 — 같은 액터에 새 틸트 컴포넌트를 단다.
            actors.TryGet("me", out var actor);
            Object.DestroyImmediate(actor.GetComponent<PostureTiltView>());
            var tilt = actor.gameObject.AddComponent<PostureTiltView>();
            typeof(PostureTiltView).GetField("entityRegistry", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(tilt, entities);
            tilt.SetEntityId("me");
            me.Remove<SkydiveDowned>();
            Frame("me", 111f, 0.02f);

            Assert.AreEqual(rest, ModelOf("me").localScale);
        }

        [Test]
        public void 머리_위_별은_없다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 150f, 0f);
            actors.TryGet("me", out var actor);
            var visual = actor.GetComponent<LOPEntityView>().visualGameObject.transform;
            Assert.IsNotNull(visual.Find("DownedFx"), "효과는 그려진다");
            Assert.IsTrue(visual.GetComponentsInChildren<Transform>(true).All(x => x.name != "StunStars"));
        }

        [Test]
        public void 쾅_순간_충격_별이_떴다가_지고_먼지는_구름_그림이다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);
            Frame("me", 101f, 0f);
            actors.TryGet("me", out var actor);
            var fx = actor.GetComponent<LOPEntityView>().visualGameObject.transform.Find("DownedFx");
            var burst = fx.Find("Burst");
            Assert.IsTrue(burst.gameObject.activeSelf, "쾅 순간 별");
            Assert.AreSame(SkydiveComicSprites.BurstTexture, burst.GetComponent<Renderer>().sharedMaterial.mainTexture);
            var dust = fx.Find("Dust");
            Assert.AreSame(SkydiveComicSprites.PuffTexture, dust.GetComponent<Renderer>().sharedMaterial.mainTexture);

            Frame("me", 130f, 0.3f);
            Assert.IsFalse(burst.gameObject.activeSelf, "별은 잠깐만");
        }

        [Test]
        public void 레이저엔_충격_별이_없다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Laser);
            Frame("me", 101f, 0f);
            actors.TryGet("me", out var actor);
            var fx = actor.GetComponent<LOPEntityView>().visualGameObject.transform.Find("DownedFx");
            Assert.IsNull(fx.Find("Burst"), "레이저는 전기 선이 쾅을 맡는다");
        }

        [Test]
        public void 내가_쓰러지면_쾅_순간에만_카메라가_흔들리고_풀리면_0()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);
            view.Tick(100f, 0f);   //  쓰러진 틱부터 본다 — 늦게 처음 보면 장면이 쾅(0)부터 감겨 첫 프레임은 아직 흔들림 전이다
            view.Tick(102f, 0.04f);
            Assert.Greater(shakes.Last().magnitude, 0.01f);
            Assert.AreEqual(0f, shakes.Last().z, 1e-5f, "다가가지 않는다");

            view.Tick(150f, 0.1f);
            Assert.AreEqual(Vector3.zero, shakes.Last());

            int count = shakes.Count;
            me.Remove<SkydiveDowned>();
            view.Tick(151f, 0.2f);
            view.Tick(152f, 0.3f);
            Assert.LessOrEqual(shakes.Count, count + 1, "풀린 뒤엔 계속 쓰지 않는다");
            Assert.AreEqual(Vector3.zero, shakes.Last());
        }

        [Test]
        public void 남이_쓰러지면_카메라는_가만히()
        {
            var other = Diver("other");
            Down(other, SkydiveRespawnCause.Landing);
            view.Tick(102f, 0f);
            Assert.IsTrue(shakes.All(v => v == Vector3.zero));
        }

        [Test]
        public void 모자는_벗겨져_날아가고_풀리면_다시_머리에()
        {
            var me = Diver("me");
            var hat = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hat.name = "Look_hat";
            hat.transform.SetParent(ModelOf("me"), false);
            hat.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            var hatRenderer = hat.GetComponent<Renderer>();
            Down(me, SkydiveRespawnCause.Landing);

            Frame("me", 102f, 0f);
            Frame("me", 150f, 0.1f);

            Assert.IsFalse(hatRenderer.enabled, "머리 위 모자는 숨긴다");
            actors.TryGet("me", out var actor);
            var fx = actor.GetComponent<LOPEntityView>().visualGameObject.transform.Find("DownedFx");
            var flying = fx.Find("Flying_Look_hat");
            Assert.IsNotNull(flying, "벗겨진 모자가 따로 날아간다");
            Assert.Greater(new Vector2(flying.localPosition.x, flying.localPosition.z).magnitude, 0.9f);

            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.2f);
            Assert.IsTrue(hatRenderer.enabled);
        }
    }
}
