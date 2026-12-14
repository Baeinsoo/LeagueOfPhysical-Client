using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>몸마다 붙는 패러세일 글라이더 — 펼침·접힘·옆 기울기, 몸이 바뀌거나 사라질 때.</summary>
    public class SkydiveGliderViewTests
    {
        private ActorRegistry actors;
        private GameFramework.World.EntityRegistry entities;
        private SkydiveGliderView view;
        private readonly List<GameObject> spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            actors = new ActorRegistry();
            entities = new GameFramework.World.EntityRegistry();
            var model = new SkydiveGliderModel { Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SkydiveGliderLook.Address) };
            view = new SkydiveGliderView(actors, entities, model);
        }

        [TearDown]
        public void TearDown()
        {
            view.Dispose();
            foreach (var go in spawned) if (go != null) Object.DestroyImmediate(go);
            spawned.Clear();
        }

        private GameFramework.World.Entity Diver(string id, bool gliding)
        {
            var entity = new GameFramework.World.Entity(id);
            entity.Add(new GameFramework.World.Transform());
            entity.Add(new GameFramework.World.Velocity());
            entity.Add(new Posture { Gliding = gliding });
            entity.Add(new MotionState { Value = SkydiveMotionState.Skydiving });
            entities.Add(entity);

            var actorGo = new GameObject("Actor_" + id);
            spawned.Add(actorGo);
            var entityView = actorGo.AddComponent<LOPEntityView>();
            var actor = actorGo.AddComponent<LOPActor>();
            actor.SetEntityId(id);
            actor.SetView(entityView);
            SetVisual(entityView, NewChibi(actorGo.transform));
            actors.Add(actor);
            return entity;
        }

        private GameObject NewChibi(Transform parent)
        {
            var chibi = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"), parent, false);
            spawned.Add(chibi);
            return chibi;
        }

        private static void SetVisual(LOPEntityView entityView, GameObject visual)
            => typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(entityView, visual);

        private Transform Glider(string id)
        {
            Assert.IsTrue(view.TryGetGlider(id, out var glider), id);
            return glider;
        }

        [Test]
        public void 패러세일이면_0점2초_뒤_크기_1()
        {
            Diver("me", gliding: true);

            view.Tick(0f);
            Assert.IsTrue(Glider("me").gameObject.activeSelf);
            Assert.AreEqual(0f, Glider("me").localScale.x, 0.01f);

            view.Tick(0.2f);
            Assert.AreEqual(1f, Glider("me").localScale.x, 0.01f);
        }

        [Test]
        public void 그만두면_0점12초_뒤_꺼진다()
        {
            var me = Diver("me", gliding: true);
            view.Tick(0f);
            view.Tick(0.2f);

            me.Get<Posture>().Gliding = false;
            view.Tick(0.3f);
            Assert.IsTrue(Glider("me").gameObject.activeSelf, "접히는 중엔 아직 보인다");
            view.Tick(0.42f);

            Assert.IsFalse(Glider("me").gameObject.activeSelf);
        }

        [Test]
        public void 남의_몸에도_붙는다()
        {
            Diver("me", gliding: true);
            Diver("other", gliding: true);

            view.Tick(0f);

            Assert.IsTrue(view.TryGetGlider("me", out _));
            Assert.IsTrue(view.TryGetGlider("other", out _));
        }

        [Test]
        public void 몸이_바뀌면_새_몸으로_옮긴다()
        {
            Diver("me", gliding: true);
            view.Tick(0f);
            var old = Glider("me");

            actors.TryGet("me", out var actor);
            var fresh = NewChibi(actor.transform);
            SetVisual(actor.GetComponent<LOPEntityView>(), fresh);
            view.Tick(0.1f);

            Assert.AreSame(fresh.transform, Glider("me").parent);
            Assert.IsTrue(old == null, "옛 글라이더는 파괴");
        }

        [Test]
        public void 엔티티가_사라지면_치운다()
        {
            Diver("me", gliding: true);
            view.Tick(0f);

            entities.Remove("me");
            view.Tick(0.1f);

            Assert.IsFalse(view.TryGetGlider("me", out _));
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.AreNotEqual(SkydiveGliderView.RootName, t.name);
            }
        }

        [Test]
        public void 오른쪽으로_움직이면_오른쪽으로_기운다()
        {
            var me = Diver("me", gliding: true);
            me.Get<GameFramework.World.Velocity>().Linear = new System.Numerics.Vector3(6f, 0f, 0f);

            for (int i = 0; i <= 30; i++) view.Tick(i * 0.05f);

            Assert.AreEqual(-12f, Mathf.DeltaAngle(0f, Glider("me").localEulerAngles.z), 0.5f);
        }

        //  몸은 Model 자식만 기울이므로(PostureTiltView) 뿌리 자식인 글라이더는 같은 각·같은 축으로 따로 따라가야 손에 붙는다.
        [Test]
        public void 몸이_기운_만큼_같이_기운다()
        {
            Diver("me", gliding: true);
            actors.TryGet("me", out var actor);
            actor.gameObject.AddComponent<PostureTiltView>().CurrentPitch = -15f;

            view.Tick(0f);

            Assert.Less((Glider("me").localPosition - SkydivePoseTilt.TiltPoint(-15f, SkydiveGliderLook.GliderGrip)).magnitude, 1e-4f);
            Assert.AreEqual(-15f, Mathf.DeltaAngle(0f, Glider("me").localEulerAngles.x), 0.1f);
        }

        [Test]
        public void 손잡이와_줄이_있다()
        {
            Diver("me", gliding: true);
            view.Tick(0f);

            int handles = 0;
            foreach (var mf in Glider("me").GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("Capsule")) handles++;
            }
            Assert.AreEqual(1, handles);
            var lines = Glider("me").GetComponentsInChildren<LineRenderer>(true);
            Assert.AreEqual(1, lines.Length);
            Assert.AreEqual(16, lines[0].positionCount);
        }
    }
}
