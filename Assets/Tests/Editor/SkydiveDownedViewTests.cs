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

        private ActorRegistry actors;
        private GameFramework.World.EntityRegistry entities;
        private FakeAudio audio;
        private SkydiveDownedView view;
        private readonly List<GameObject> spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            actors = new ActorRegistry();
            entities = new GameFramework.World.EntityRegistry();
            audio = new FakeAudio();
            view = new SkydiveDownedView(actors, entities, null, audio, null);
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

        [Test]
        public void 쓰러지면_Model이_납작해진다()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            Down(me, SkydiveRespawnCause.Landing);

            view.Tick(150f, 0f);

            Assert.AreEqual(rest.y * 0.15f, ModelOf("me").localScale.y, 0.01f);
            Assert.AreEqual(rest.x * 1.4f, ModelOf("me").localScale.x, 0.01f);
        }

        [Test]
        public void 풀리면_Model이_원래대로()
        {
            var me = Diver("me");
            var rest = ModelOf("me").localScale;
            var restPos = ModelOf("me").localPosition;
            Down(me, SkydiveRespawnCause.Door);
            view.Tick(150f, 0f);
            Assert.AreNotEqual(restPos, ModelOf("me").localPosition);

            me.Remove<SkydiveDowned>();
            view.Tick(151f, 0.1f);

            Assert.AreEqual(rest, ModelOf("me").localScale);
            Assert.AreEqual(restPos, ModelOf("me").localPosition);
            Assert.IsTrue(ModelOf("me").GetComponentsInChildren<Renderer>(true).All(r => r.enabled));
        }

        [Test]
        public void 끝난_뒤_부활_전엔_숨긴다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Laser);

            view.Tick(210f, 0f);

            var renderers = ModelOf("me").GetComponentsInChildren<Renderer>(true);
            Assert.Greater(renderers.Length, 0);
            Assert.IsTrue(renderers.All(r => r.enabled == false));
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
            Assert.AreEqual(new[] { FlappySfx.Splat, FlappySfx.Poof }, audio.Played.ToArray());
        }

        [Test]
        public void 원인별_시작_소리()
        {
            var a = Diver("a");
            Down(a, SkydiveRespawnCause.Laser);
            var b = Diver("b");
            Down(b, SkydiveRespawnCause.Door);
            view.Tick(100f, 0f);
            CollectionAssert.AreEquivalent(new[] { FlappySfx.Zap, FlappySfx.Flutter }, audio.Played);
        }

        [Test]
        public void 늦게_합류하면_시작_소리는_없다()
        {
            var me = Diver("me");
            Down(me, SkydiveRespawnCause.Landing);

            view.Tick(160f, 0f);

            Assert.IsEmpty(audio.Played);
        }
    }
}
