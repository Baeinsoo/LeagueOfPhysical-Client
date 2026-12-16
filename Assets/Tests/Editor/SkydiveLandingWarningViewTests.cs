using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>내 몸이 떨어지는 동안 몸 둘레 고리 — 이대로 닿으면 반죽(빨강)/엉덩방아(노랑). 남·서 있는 몸엔 없다.</summary>
    public class SkydiveLandingWarningViewTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static SkydiveConfig Config() => new SkydiveConfig(
            spreadFallSpeed: 60f, diveFallSpeed: 90f, glideFallSpeed: 6f,
            spreadMoveSpeed: 12f, diveMoveSpeed: 9f, glideMoveSpeed: 14f,
            spreadTurnAccel: 22f, diveTurnAccel: 6f, glideTurnAccel: 18f,
            fallApproach: 29f, postureRate: 4f,
            bodyRadius: 0.4f, bodyHeight: 1.8f, groundY: 0f,
            staminaMax: 150f, glideDrain: 20f, groundRecover: 40f,
            groundMoveSpeed: 4f, groundAccel: 100f, jumpPower: 11f, poseClearance: 5f, fallBrake: 150f,
            glideWindLag: 0.2f, spreadWindLag: 2.06f, diveWindLag: 3.1f,
            landingLethalSpeed: 30f, restitution: 0f, downedSeconds: 1f,
            landingStumbleSpeed: 18f, stumbleSeconds: 0.5f);

        private ActorRegistry actors;
        private GameFramework.World.EntityRegistry entities;
        private SkydiveLandingWarningView view;
        private readonly List<GameObject> spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            actors = new ActorRegistry();
            entities = new GameFramework.World.EntityRegistry();
            view = new SkydiveLandingWarningView(entities, actors, new Store(), Config());
        }

        [TearDown]
        public void TearDown()
        {
            view.Dispose();
            foreach (var go in spawned) if (go != null) Object.DestroyImmediate(go);
            spawned.Clear();
        }

        private GameFramework.World.Entity Diver(string id, float downward, bool grounded = false)
        {
            var e = new GameFramework.World.Entity(id);
            e.Add(new GameFramework.World.Transform());
            e.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(0f, -downward, 0f) });
            e.Add(new GameFramework.World.GroundState { IsGrounded = grounded });
            entities.Add(e);
            var go = new GameObject("Actor_" + id);
            spawned.Add(go);
            var ev = go.AddComponent<LOPEntityView>();
            var actor = go.AddComponent<LOPActor>();
            actor.SetEntityId(id);
            actor.SetView(ev);
            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            typeof(LOPEntityView).GetField("_visualGameObject", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(ev, visual);
            actors.Add(actor);
            return e;
        }

        private Transform Ring()
        {
            actors.TryGet("me", out var actor);
            return actor.visualGameObject.transform.Find(SkydiveLandingWarningView.RingName);
        }

        private void AssertRing(Color expected)
        {
            var c = Ring().GetComponentInChildren<Renderer>().sharedMaterial.color;
            Assert.Less(Vector4.Distance(expected, c), 0.01f, $"{expected} vs {c}");
        }

        [Test]
        public void 반죽_속도로_떨어지면_빨간_고리()
        {
            Diver("me", 45f);
            view.LateTick();
            Assert.IsTrue(Ring().gameObject.activeSelf);
            AssertRing(SkydiveLandingWarningView.LethalColor);
        }

        [Test]
        public void 감속해_엉덩방아_칸이면_노랑_더_줄면_사라진다()
        {
            var me = Diver("me", 45f);
            view.LateTick();
            me.Get<GameFramework.World.Velocity>().Linear = new System.Numerics.Vector3(0f, -22f, 0f);
            view.LateTick();
            AssertRing(SkydiveLandingWarningView.StumbleColor);
            me.Get<GameFramework.World.Velocity>().Linear = new System.Numerics.Vector3(0f, -6f, 0f);
            view.LateTick();
            Assert.IsFalse(Ring().gameObject.activeSelf);
        }

        [Test]
        public void 남의_몸과_서_있는_몸엔_없다()
        {
            var other = Diver("other", 45f);
            view.LateTick();
            actors.TryGet("other", out var actor);
            Assert.IsNull(actor.visualGameObject.transform.Find(SkydiveLandingWarningView.RingName));

            var me = Diver("me", 45f, grounded: true);
            view.LateTick();
            var ring = Ring();
            Assert.IsTrue(ring == null || ring.gameObject.activeSelf == false);
        }

        [Test]
        public void 쓰러져_있으면_없다()
        {
            var me = Diver("me", 45f);
            view.LateTick();
            me.Add(new SkydiveDowned { StartTick = 1, EndTick = 50, Cause = SkydiveRespawnCause.Landing });
            view.LateTick();
            Assert.IsFalse(Ring().gameObject.activeSelf);
        }
    }
}
