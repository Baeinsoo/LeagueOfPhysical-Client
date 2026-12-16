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

        private static Color TopColor(Renderer r)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.HasColor("_TopColor") ? block.GetColor("_TopColor") : new Color(-1, -1, -1, -1);
        }

        private void ScorchRoundTrip(Color? original, Color expectedAfter)
        {
            var me = Diver("me");
            var r = ModelOf("me").GetComponentInChildren<SkinnedMeshRenderer>(true);
            var b = new MaterialPropertyBlock();
            if (original.HasValue) b.SetColor("_TopColor", original.Value);
            r.SetPropertyBlock(original.HasValue ? b : null);
            Down(me, SkydiveRespawnCause.Laser);

            Frame("me", 150f, 0f);
            Assert.Less(Mathf.Abs(TopColor(r).r - SkydiveDownedLook.ScorchColor.r), 1e-3f, "검게");

            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.1f);
            Assert.Less(Mathf.Abs(TopColor(r).r - expectedAfter.r), 1e-3f);
            Assert.AreEqual(expectedAfter.r < 0f, TopColor(r).r < 0f);
        }

        [Test]
        public void 그을림은_원래_칠로_되돌아간다() => ScorchRoundTrip(new Color(0.9f, 0.1f, 0.1f), new Color(0.9f, 0.1f, 0.1f));

        [Test]
        public void 원래_없던_칸은_그을림_뒤_검게_남지_않는다()
        {
            var me = Diver("me");
            var r = ModelOf("me").GetComponentInChildren<SkinnedMeshRenderer>(true);
            r.SetPropertyBlock(null);
            Down(me, SkydiveRespawnCause.Laser);
            Frame("me", 150f, 0f);
            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.1f);
            var expected = r.sharedMaterial.GetColor("_TopColor");
            Assert.Less(Mathf.Abs(TopColor(r).r - expected.r), 1e-3f);
            Assert.Greater(Mathf.Abs(TopColor(r).r - SkydiveDownedLook.ScorchColor.r) + Mathf.Abs(expected.r - SkydiveDownedLook.ScorchColor.r), 1e-3f, "재질 기본색이 검정이면 이 시험은 의미가 없다");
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
        public void 내가_쓰러지면_쾅_순간에만_카메라가_흔들리고_풀리면_0()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);
            view.Tick(102f, 0f);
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
            var flying = fx.Find("FlyingHat");
            Assert.IsNotNull(flying, "벗겨진 모자가 따로 날아간다");
            Assert.Greater(new Vector2(flying.localPosition.x, flying.localPosition.z).magnitude, 0.9f);

            me.Remove<SkydiveDowned>();
            Frame("me", 151f, 0.2f);
            Assert.IsTrue(hatRenderer.enabled);
        }
    }
}
