using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LOP.Tests
{
    /// <summary>
    /// 어두운 그림에 밝은 색을 골랐을 때 하이라이트가 흰 종이보다 밝게 타지 않는다(타면 빛 번짐이 붙는다).
    /// 셰이더로 판 한 장을 실제로 그려서, 같은 빛을 받는 흰 판과 비교한다.
    /// </summary>
    public class ToonRecolorTests
    {
        private GameObject plate;
        private Camera camera;
        private Material material;
        private Texture2D basePixel;
        private RenderTexture target;
        private bool asyncBefore;

        //  빌드 맥은 그림 장치 없이(-nographics) 시험을 돌려 그려진 색을 읽을 수 없다. 에디터에서만 잰다.
        [OneTimeSetUp]
        public void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그림 장치가 없어 색을 잴 수 없다");
        }

        [SetUp]
        public void SetUp()
        {
            //  셰이더가 준비되기 전의 임시 하늘색으로 그려진 것을 재지 않게 한다.
            asyncBefore = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            plate = GameObject.CreatePrimitive(PrimitiveType.Quad);
            plate.transform.position = new Vector3(0f, 5000f, 0f);
            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/LOP/LOPToonCharacter.shader"));
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_Gloss", 0f);
            material.SetFloat("_RimStrength", 0f);
            plate.GetComponent<Renderer>().sharedMaterial = material;
            basePixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            material.SetTexture("_BaseMap", basePixel);
            camera = new GameObject("camera").AddComponent<Camera>();
            camera.transform.position = plate.transform.position + Vector3.back * 0.4f;
            camera.nearClipPlane = 0.01f;
            camera.allowHDR = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.enabled = false;
            target = new RenderTexture(16, 16, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            camera.targetTexture = target;
            camera.Render();   // 셰이더를 막 불러온 첫 장은 조명 값이 덜 차 있다 — 버린다
        }

        [TearDown]
        public void TearDown()
        {
            ShaderUtil.allowAsyncCompilation = asyncBefore;
            camera.targetTexture = null;
            foreach (var o in new Object[] { plate, camera.gameObject, material, basePixel, target }) Object.DestroyImmediate(o);
        }

        private Color Draw(Color painted, Texture mask, Color own, Color want)
        {
            basePixel.SetPixel(0, 0, painted);
            basePixel.Apply();
            material.SetTexture("_RegionMask", mask);
            material.SetFloat("_HairInGreen", 1f);
            material.SetColor("_OwnHairColor", own);
            material.SetColor("_HairColor", want);
            camera.Render();
            var before = RenderTexture.active;
            RenderTexture.active = target;
            var read = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            read.ReadPixels(new Rect(8, 8, 1, 1), 0, 0);
            RenderTexture.active = before;
            var c = read.GetPixel(0, 0);
            Object.DestroyImmediate(read);
            return c;
        }

        private static Color Hex(string html) { ColorUtility.TryParseHtmlString(html, out var c); return c; }

        [TestCase("#D9A441")]
        [TestCase("#DAA520")]
        [TestCase("#FFFFFF")]
        public void 밝은_색을_골라도_흰_판보다_밝지_않다(string want)
        {
            var green = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            green.SetPixel(0, 0, new Color(0f, 1f, 0f, 0f));
            green.Apply();
            var boyHair = ChibiBodyStyles.DefaultColors(ChibiBodyStyle.Boy).Hair;
            var white = Draw(Color.white, Texture2D.blackTexture, boyHair, boyHair);
            Assert.Greater(white.g, 0.1f, "판이 그려졌다");
            var highlight = Draw(Hex("#8C90F0"), green, boyHair, Hex(want));
            var body = Draw(boyHair, green, boyHair, Hex(want));
            Object.DestroyImmediate(green);

            Assert.LessOrEqual(highlight.r, white.r * 1.02f);
            Assert.LessOrEqual(highlight.g, white.g * 1.02f);
            Assert.LessOrEqual(highlight.b, white.b * 1.02f);
            Assert.GreaterOrEqual(highlight.g, body.g * 0.98f, "하이라이트가 바탕보다 어두워지지 않는다");
        }
    }
}
