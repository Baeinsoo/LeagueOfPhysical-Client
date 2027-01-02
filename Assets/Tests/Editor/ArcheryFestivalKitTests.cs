using NUnit.Framework;
using UnityEditor;

namespace LOP.Tests
{
    public class ArcheryFestivalKitTests
    {
        const string KitPath = "Assets/Archery/Festival/ArcheryFestivalKit.asset";

        [Test]
        public void 연출_재질이_다_있고_새_셰이더를_쓴다()
        {
            var kit = AssetDatabase.LoadAssetAtPath<ArcheryFestivalKit>(KitPath);
            Assert.IsNotNull(kit);
            Assert.IsTrue(kit.HasFx);
            Assert.AreEqual(2f, kit.fxRing.GetFloat("_Shape"), "고리 모양");
            foreach (var m in new[] { kit.fxSolid, kit.fxRing })
            {
                Assert.AreEqual("LOP/FxParticle", m.shader.name, m.name);
                Assert.AreEqual(1f, m.GetFloat("_UseVertexColor"), m.name + ": 파티클은 정점 색을 곱한다");
            }
        }

        [Test]
        public void 게임_씬_스코프가_키트를_잡고_있다()
        {
            //  씬이 잡고 있어야 빌드에 따라간다(어드레서블이 아니다) — 연출 재질의 셰이더도 이 길로 빌드에 들어간다.
            var text = System.IO.File.ReadAllText("Assets/Scenes/Archery.unity");
            string guid = AssetDatabase.AssetPathToGUID(KitPath);
            Assert.IsNotEmpty(guid, "키트 에셋이 없다");
            StringAssert.Contains("festivalKit: {fileID: 11400000, guid: " + guid + ",", text);
        }

        [Test]
        public void 키트에_지운_과녁_칸이_남아_있지_않다()
        {
            //  옛 칸이 에셋 YAML에 남으면 지운 모델·재질을 계속 가리킨다(끊긴 참조).
            string yaml = System.IO.File.ReadAllText(KitPath);
            Assert.IsFalse(yaml.Contains("targets:"));
            Assert.IsFalse(yaml.Contains("forbid:"));
        }
    }
}
