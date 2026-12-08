using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 그림이 붙은 뒤 늦게 자식이 생기는 경우(날개 탈것 새가 비동기로 붙는다) — 다시 모으라고 알리면
    /// 새 렌더러도 기절색을 받고, 풀리면 원본으로 돌아온다.
    /// </summary>
    public class StunAppearanceInvalidateTests
    {
        private static readonly Color StunColor = new Color(0.6f, 0.6f, 0.7f);

        private GameObject actorGo;
        private StunAppearance appearance;
        private Material body, mount;
        private MeshRenderer bodyRenderer;
        private GameObject visual;

        [SetUp]
        public void SetUp()
        {
            actorGo = new GameObject("Actor_a");
            var view = actorGo.AddComponent<LOPEntityView>();
            var actor = actorGo.AddComponent<LOPActor>();
            actor.SetEntityId("a");
            actor.SetView(view);
            appearance = actorGo.AddComponent<StunAppearance>();
            appearance.SetEntity(actor);

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            body = new Material(shader) { name = "Chibi", color = Color.white };
            mount = new Material(shader) { name = "Bird", color = Color.yellow };
            visual = new GameObject("Visual");
            visual.transform.SetParent(actorGo.transform, false);
            var b = new GameObject("Body"); b.transform.SetParent(visual.transform, false);
            bodyRenderer = b.AddComponent<MeshRenderer>(); bodyRenderer.sharedMaterial = body;
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, visual);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(actorGo);
            Object.DestroyImmediate(body);
            Object.DestroyImmediate(mount);
        }

        private MeshRenderer AddMount()
        {
            var go = new GameObject("WingMount");
            go.transform.SetParent(visual.transform, false);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mount;
            return r;
        }

        private static void AreClose(Color expected, Color actual)
        {
            Assert.AreEqual(expected.r, actual.r, 1e-3f);
            Assert.AreEqual(expected.g, actual.g, 1e-3f);
            Assert.AreEqual(expected.b, actual.b, 1e-3f);
        }

        [Test]
        public void 기절_중에_붙은_탈것도_다시_모으면_기절색이_된다()
        {
            appearance.SetState(StunVisual.Stunned);
            var mountRenderer = AddMount();

            appearance.InvalidateRenderers();

            AreClose(StunColor, mountRenderer.sharedMaterial.color);
            AreClose(StunColor, bodyRenderer.sharedMaterial.color);
        }

        [Test]
        public void 다시_모은_뒤_기절이_풀리면_둘_다_원본으로()
        {
            appearance.SetState(StunVisual.Stunned);
            var mountRenderer = AddMount();
            appearance.InvalidateRenderers();

            appearance.SetState(StunVisual.None);

            Assert.AreSame(body, bodyRenderer.sharedMaterial);
            Assert.AreSame(mount, mountRenderer.sharedMaterial);
        }

        [Test]
        public void 평소에_붙은_탈것은_다시_모아도_원본_그대로()
        {
            appearance.SetState(StunVisual.None);
            var mountRenderer = AddMount();

            appearance.InvalidateRenderers();

            Assert.AreSame(mount, mountRenderer.sharedMaterial);
            Assert.AreSame(body, bodyRenderer.sharedMaterial);

            //  다시 모았으므로 이후 기절에 탈것도 같이 칠해진다(다시 모으기가 아무 일도 안 하면 여기서 깨진다).
            appearance.SetState(StunVisual.Stunned);
            AreClose(StunColor, mountRenderer.sharedMaterial.color);
        }

        //  치비 몸 렌더러는 재질이 여럿이다(몸·얼굴 피부·얼굴 그림). 기절색은 칸 전부에, 풀리면 칸 전부 원본으로.
        [Test]
        public void 재질이_여럿인_렌더러는_칸_전부가_기절색이_되고_풀리면_원본으로()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var a = new Material(shader) { name = "A", color = Color.red };
            var b = new Material(shader) { name = "B", color = Color.green };
            var c = new Material(shader) { name = "C", color = Color.blue };
            try
            {
                var go = new GameObject("Multi");
                go.transform.SetParent(visual.transform, false);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { a, b, c };

                appearance.SetState(StunVisual.Stunned);
                foreach (var m in r.sharedMaterials) AreClose(StunColor, m.color);
                Assert.AreEqual(3, r.sharedMaterials.Length);

                appearance.SetState(StunVisual.None);
                CollectionAssert.AreEqual(new[] { a, b, c }, r.sharedMaterials);
            }
            finally
            {
                Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(c);
            }
        }
    }
}
