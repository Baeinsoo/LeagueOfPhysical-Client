using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 내 새 표시 = 머리 위 노란 화살표(짙은 테두리, 위아래로 흔들림) 하나. 몸 뒤 흰 원판은 12-10 사용자 선택으로 뺐다
    /// (업계 관례 — 브롤할라 "나만 보이는 화살표").
    /// </summary>
    public class FlappyMyBirdMarkerTests
    {
        private sealed class FakeGameDataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private const float R = 0.45f;
        private ActorRegistry actors;
        private FlappyMyBirdMarker marker;
        private GameObject actorGo;
        private Transform visual;

        private static FlappyConfig Config()
            => new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10.125f, gravity: 33.75f, maxFallSpeed: 11.25f,
                                bodyRadius: R, bodyHeight: 0.9f, restitution: 0.35f, stunTime: 1.2f, invulnTime: 0.6f,
                                dashMult: 2.2f, dashDuration: 0.48f, dashChargeBase: 0f, dashChargeDive: 1.3f);

        [SetUp]
        public void SetUp()
        {
            actors = new ActorRegistry();
            marker = new FlappyMyBirdMarker(actors, new FakeGameDataStore { userEntityId = "me" }, Config());
        }

        [TearDown]
        public void TearDown()
        {
            marker.Dispose();
            if (actorGo != null) { Object.DestroyImmediate(actorGo); }
        }

        private void MyBird(Vector3 at)
        {
            actorGo = new GameObject("Actor_me");
            var view = actorGo.AddComponent<LOPEntityView>();
            var actor = actorGo.AddComponent<LOPActor>();
            actor.SetEntityId("me");
            actor.SetView(view);
            var v = new GameObject("Visual_me");
            v.transform.SetParent(actorGo.transform, false);
            v.transform.position = at;
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(view, v);
            actors.Add(actor);
            visual = v.transform;
        }

        [Test]
        public void 몸_둘레_원판은_없고_화살표_하나뿐()
        {
            MyBird(new Vector3(10f, 2f, 0f));

            marker.LateTick(0f);

            Assert.IsTrue(marker.Visible);
            var renderers = visual.GetComponentsInChildren<SpriteRenderer>();
            Assert.AreEqual(1, renderers.Length, "흰 원판을 뺐다 — 화살표만 남는다");
            Assert.AreSame(marker.Arrow, renderers[0].transform);
        }

        [Test]
        public void 화살표는_가운데_노랗고_가장자리는_짙다()
        {
            //  하늘·나무 벽 어느 배경에서도 읽히게 짙은 테두리를 두른다(12-10 사용자 선택 B).
            MyBird(Vector3.zero);
            marker.LateTick(0f);

            var r = marker.Arrow.GetComponent<SpriteRenderer>();
            Color Seen(float u, float v)
            {
                var tex = r.sprite.texture;
                return tex.GetPixelBilinear(u, v) * r.color;
            }

            Color center = Seen(0.5f, 0.6f);
            Assert.Greater(center.r, 0.9f);
            Assert.Greater(center.g, 0.7f);
            Assert.Less(center.b, 0.5f, "가운데는 노랑");

            Color topEdge = Seen(0.5f, 0.97f);   // 위 변(넓은 쪽) 바로 안쪽 띠
            Assert.Greater(topEdge.a, 0.9f);
            Assert.Less(topEdge.r + topEdge.g + topEdge.b, 0.8f, "가장자리는 짙은 테두리");
        }

        [Test]
        public void 화살표는_머리_위에_있다()
        {
            MyBird(new Vector3(10f, 2f, 0f));

            marker.LateTick(0f);

            Vector3 a = marker.Arrow.position;
            Assert.AreEqual(10f, a.x, 1e-4f);
            float bottom = a.y - FlappyMyBirdMarker.ArrowHeight * 0.5f;
            Assert.AreEqual(2f + 2f * R + FlappyMyBirdMarker.ArrowGap, bottom, FlappyMyBirdMarker.BobAmplitude + 1e-4f);
        }

        [Test]
        public void 보간기가_뒤에_옮겨도_따라간다()
        {
            //  LateTick은 보간기 LateUpdate보다 먼저 돈다 — 표시가 그림의 자식이어야 같은 프레임에 같이 움직인다.
            MyBird(new Vector3(10f, 2f, 0f));
            marker.LateTick(0f);

            visual.position = new Vector3(20f, 3f, 0f);   // 보간기가 하는 일

            Assert.AreEqual(20f, marker.Arrow.position.x, 1e-4f);
        }

        [Test]
        public void 화살표는_2px만큼만_흔들린다()
        {
            MyBird(Vector3.zero);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 120; i++)
            {
                marker.LateTick(1f / 60f);
                float y = marker.Arrow.position.y;
                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
            }

            Assert.AreEqual(2f * FlappyMyBirdMarker.BobAmplitude, max - min, 0.01f);
        }

        [Test]
        public void 내_새가_없으면_숨긴다()
        {
            marker.LateTick(0f);
            Assert.IsFalse(marker.Visible);

            MyBird(Vector3.zero);
            marker.LateTick(0f);
            Assert.IsTrue(marker.Visible);

            actors.Remove("me");
            marker.LateTick(0f);
            Assert.IsFalse(marker.Visible);
        }

        [Test]
        public void 내_id가_비어_있어도_예외_없이_숨긴다()
        {
            //  앱을 켠 뒤 첫 판은 GameInfoToC가 오기 전까지 id가 null — 사전에 null 키를 넣으면 ArgumentNullException(10-26 콘솔 12번).
            var empty = new FlappyMyBirdMarker(actors, new FakeGameDataStore { userEntityId = null }, Config());
            try
            {
                Assert.DoesNotThrow(() => empty.LateTick(0.016f));
                Assert.IsFalse(empty.Visible);
            }
            finally
            {
                empty.Dispose();
            }
        }

        //  화살표는 기절 별(기수 머리 둘레)보다 위 — 출렁여 가장 내려와도 별과 겹치지 않는다.
        [Test]
        public void 화살표는_기절_별보다_위에_있다()
        {
            float starTop = FlappyStunStars.Lift * R + FlappyStunStars.OrbitY * R;
            float arrowLowest = R + FlappyMyBirdMarker.ArrowGap - FlappyMyBirdMarker.BobAmplitude;
            Assert.Greater(arrowLowest, starTop + FlappyStunStars.StarSize * 0.5f);
        }

        //  새가 작아졌으니 화살표도 붙어 있어야 한다 — 별 꼭대기와 0.15 m 넘게 벌어지면 위 새를 가리키는 것처럼 보인다.
        [Test]
        public void 화살표는_기절_별_바로_위에_붙어_있다()
        {
            float starTop = FlappyStunStars.Lift * R + FlappyStunStars.OrbitY * R + FlappyStunStars.StarSize * 0.5f;
            float arrowLowest = R + FlappyMyBirdMarker.ArrowGap - FlappyMyBirdMarker.BobAmplitude;
            Assert.LessOrEqual(arrowLowest - starTop, 0.15f);
        }

        //  걸터앉은 기수(대체 새)는 머리가 높다 — 화살표도 별과 같이 그만큼 올라간다.
        [Test]
        public void 걸터앉은_기수면_화살표도_그만큼_높다()
        {
            MyBird(new Vector3(10f, 2f, 0f));
            var mount = new GameObject("WingMount");
            mount.transform.SetParent(visual, false);
            mount.AddComponent<FlappyMountHead>().TopAboveBall = FlappyWingMountView.HeadTopAboveBall + 0.6f;

            marker.LateTick(0f);

            float bottom = marker.Arrow.position.y - FlappyMyBirdMarker.ArrowHeight * 0.5f;
            Assert.AreEqual(2f + 2f * R + FlappyMyBirdMarker.ArrowGap + 0.6f, bottom, FlappyMyBirdMarker.BobAmplitude + 1e-4f);
        }
    }
}
