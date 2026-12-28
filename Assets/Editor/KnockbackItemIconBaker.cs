using System.IO;
using UnityEditor;
using UnityEngine;

namespace LOP.EditorTools
{
    /// <summary>
    /// 넉백 바닥 아이템 프리팹들(+ 발사 버튼용 장갑)를 같은 각도·조명으로 찍어 HUD 아이콘(투명 배경 256 px)으로 굽는다.
    /// 찍은 그림은 여백을 잘라 키우고 흰 스티커 테두리와 그림자를 두른다(<see cref="Sticker"/>).
    /// 맵에서 멀리 떨어진 빈 자리(5 km 아래)에 모델 하나를 두고 찍는다 — URP는 미리보기 씬을 그리지 않고, 남는 레이어는 렌더러가 걸러 낸다.
    /// </summary>
    public static class KnockbackItemIconBaker
    {
        private const int Size = 256;
        private const float PitchDegrees = 25f;
        private const float FieldOfView = 30f;
        private const float Margin = 1.15f;
        private static readonly Vector3 Away = new Vector3(0f, -5000f, 0f);
        //  아이콘이 화면에서 약 84 ref px로 보인다 — 256 px 그림의 10 px ≈ 화면 3.3 px 테두리.
        private const int OutlinePx = 10;
        private const int ShadowPx = 10;

        /// <summary>발사 버튼 가운데에 놓는 빨간 장갑 그림. 주먹이 오른쪽을 보게 옆에서 찍는다.</summary>
        public const string FireGloveIconPath = "Assets/UI/KnockbackPad/Icons/KB_FireGlove.png";
        private const string GlovePrefabPath = "Assets/Art/Items/KnockbackShot/KB_Glove.prefab";

        //  산탄 아이콘은 바닥 모델 대신 게임의 실제 탄 연출(장갑 + 빛 띠 + 속도선)을 세 발 부채꼴로 찍는다.
        //  연출 그대로 길면 선이 아이콘에서 2 px로 사라져 꼬리를 줄여 확대해 찍는다. 게임 카메라처럼 위에서 비스듬히.
        private const float SpreadDegrees = 34f;
        private const float SpreadHeadDistance = 1.55f;
        private const float SpreadTrailLength = 1.9f;
        private const float SpreadPitchDegrees = 62f;

        private static readonly KnockbackItemKind[] Kinds =
        {
            KnockbackItemKind.Speed, KnockbackItemKind.Range, KnockbackItemKind.Ammo,
            KnockbackItemKind.Bomb, KnockbackItemKind.Spread, KnockbackItemKind.Shield,
            KnockbackItemKind.Glove, KnockbackItemKind.Rapid,
        };

        [MenuItem("LOP/Knockback/Bake Item Icons")]
        public static void Bake()
        {
            Directory.CreateDirectory(UI.KnockbackItemIcon.IconFolder);
            GameObject lightGo = null, camGo = null;
            //  다중 표본(MSAA)을 켜면 ReadPixels가 빈 그림을 읽는다 — 끈다.
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            try
            {
                lightGo = new GameObject("IconBakeLight");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                light.shadows = LightShadows.None;
                lightGo.transform.rotation = Quaternion.Euler(45f, -30f, 0f);

                //  숨김 플래그를 달면 URP가 이 카메라를 그리지 않는다 — 대신 끝나면 바로 지운다.
                camGo = new GameObject("IconBakeCamera");
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.fieldOfView = FieldOfView;
                cam.targetTexture = rt;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 100f;

                var jobs = new System.Collections.Generic.List<(string prefab, string path, Quaternion rotation)>();
                foreach (var kind in Kinds)
                {
                    if (kind == KnockbackItemKind.Spread) continue;
                    jobs.Add((KnockbackItemModelLibrary.AddressOf(kind), UI.KnockbackItemIcon.IconPathOf(kind), Quaternion.identity));
                }
                //  장갑 뿌리 +Z가 날아가는 방향 — Y로 70° 돌려 주먹이 오른쪽 앞을 본다.
                jobs.Add((GlovePrefabPath, FireGloveIconPath, Quaternion.Euler(0f, 70f, 0f)));
                BakeSpreadShots(cam, rt);
                Directory.CreateDirectory(Path.GetDirectoryName(FireGloveIconPath));

                foreach (var job in jobs)
                {
                    string path = job.path;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(job.prefab);
                    if (prefab == null)
                    {
                        Debug.LogError($"[KnockbackItemIconBaker] 프리팹 없음: {job.prefab}");
                        continue;
                    }
                    var model = Object.Instantiate(prefab, Away, job.rotation);
                    Material plusMaterial = null;
                    if (path == UI.KnockbackItemIcon.IconPathOf(KnockbackItemKind.Ammo)) plusMaterial = AddPlus(model);
                    Shoot(cam, rt, model, PitchDegrees, path);
                    Object.DestroyImmediate(model);
                    if (plusMaterial != null) Object.DestroyImmediate(plusMaterial);
                }
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                if (lightGo != null) Object.DestroyImmediate(lightGo);
                if (camGo != null) Object.DestroyImmediate(camGo);
            }
            AssetDatabase.Refresh();
            var paths = new System.Collections.Generic.List<string> { FireGloveIconPath };
            foreach (var kind in Kinds) paths.Add(UI.KnockbackItemIcon.IconPathOf(kind));
            foreach (var iconPath in paths)
            {
                if (AssetImporter.GetAtPath(iconPath) is TextureImporter importer)
                {
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.SaveAndReimport();
                }
            }
        }

        // 탄 +1 아이콘에만 초록 '+'를 오른쪽 위에 얹는다 — 바닥 모델엔 기호를 두지 않는다(다른 아이템과 맞춤).
        private static Material AddPlus(GameObject model)
        {
            var bounds = BoundsOf(model);
            var material = new Material(Shader.Find("LOP/Toon"));
            material.SetColor("_BaseColor", new Color(0.3f, 0.85f, 0.32f));
            var plus = new GameObject("Plus");
            plus.transform.SetParent(model.transform, true);
            plus.transform.position = new Vector3(bounds.max.x, bounds.max.y, bounds.min.z);
            plus.transform.rotation = Quaternion.Euler(PitchDegrees, 0f, 0f);
            float size = bounds.size.y * 0.42f;
            foreach (var scale in new[] { new Vector3(size, size * 0.3f, size * 0.3f), new Vector3(size * 0.3f, size, size * 0.3f) })
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.transform.SetParent(plus.transform, false);
                bar.transform.localScale = scale;
                bar.GetComponent<Renderer>().sharedMaterial = material;
            }
            return material;
        }

        // 모델 둘레를 감싸게 카메라를 두고 찍어 스티커로 만든 뒤 PNG로 쓴다.
        private static void Shoot(Camera cam, RenderTexture rt, GameObject model, float pitch, string path)
        {
            var bounds = BoundsOf(model);
            float radius = bounds.extents.magnitude * Margin;
            float distance = radius / Mathf.Sin(FieldOfView * 0.5f * Mathf.Deg2Rad);
            var dir = Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward;
            cam.transform.position = bounds.center - dir * distance;
            cam.transform.rotation = Quaternion.LookRotation(dir);
            cam.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.SetPixels32(Sticker(tex.GetPixels32(), Size, Size, Size, OutlinePx, ShadowPx));
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log($"[KnockbackItemIconBaker] {path}");
        }

        // 산탄 아이콘: 게임과 같은 장갑·꼬리 코드(KnockbackShotView·KnockbackShotTrail)로 세 발을 부채꼴로 놓고 찍는다.
        private static void BakeSpreadShots(Camera cam, RenderTexture rt)
        {
            var glovePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GlovePrefabPath);
            if (glovePrefab == null)
            {
                Debug.LogError($"[KnockbackItemIconBaker] 프리팹 없음: {GlovePrefabPath}");
                return;
            }
            var root = new GameObject("SpreadIconShots");
            var material = KnockbackShotView.NewTrailMaterial();
            try
            {
                // 설정 탄 반지름(0.28 m) 기준 지름 — 비율만 맞으면 되므로 고정값으로 찍는다.
                float diameter = KnockbackShotView.DiameterOf(false, 0.28f);
                foreach (var (head, tail) in KnockbackShotView.SpreadIconShots(SpreadDegrees, SpreadHeadDistance, SpreadTrailLength))
                {
                    var trail = new KnockbackShotTrail(root.transform, material);
                    trail.Draw(KnockbackShotTrail.Shape(head, tail, diameter), diameter, KnockbackShotView.GloveGlowGradient);

                    // 게임의 장갑 탄과 같은 모양: 지름 크기의 껍데기를 날아가는 쪽으로 돌리고 그 안에 장갑.
                    var shell = new GameObject("Shot");
                    shell.transform.SetParent(root.transform, false);
                    var flight = new Vector3(head.x - tail.x, 0f, head.y - tail.y);
                    shell.transform.SetPositionAndRotation(new Vector3(head.x, 1f, head.y), Quaternion.LookRotation(flight));
                    shell.transform.localScale = Vector3.one * diameter;
                    var glove = Object.Instantiate(glovePrefab, shell.transform);
                    glove.transform.localScale = Vector3.one * KnockbackShotView.GloveOverHit;
                }
                // 꼬리 선은 월드 좌표로 그려진다 — 다른 물체가 없는 먼 자리로 통째로 옮긴다.
                foreach (var line in root.GetComponentsInChildren<LineRenderer>(true))
                {
                    var points = new Vector3[line.positionCount];
                    line.GetPositions(points);
                    for (int i = 0; i < points.Length; i++) points[i] += Away;
                    line.SetPositions(points);
                }
                foreach (Transform child in root.transform)
                {
                    if (child.GetComponent<LineRenderer>() == null && child.GetComponentInChildren<LineRenderer>() == null) child.position += Away;
                }
                Shoot(cam, rt, root, SpreadPitchDegrees, UI.KnockbackItemIcon.IconPathOf(KnockbackItemKind.Spread));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(material.mainTexture);
                Object.DestroyImmediate(material);
            }
        }

        /// <summary>
        /// 찍은 그림을 스티커처럼: 투명 여백을 잘라 칸을 채우게 키우고, 흰 테두리와 아래로 비치는 어두운 그림자를 두른다.
        /// 작은 폰 화면에서 색이 화려한 바닥 위에 올려도 아이콘이 바탕에서 떨어져 보이게 하려는 것이다.
        /// 픽셀은 아래 줄부터(텍스처 순서) — 그림자는 y가 작아지는 쪽으로 비친다.
        /// </summary>
        public static Color32[] Sticker(Color32[] src, int width, int height, int outSize, int outline, int shadow)
        {
            var result = new Color32[outSize * outSize];
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (src[y * width + x].a > 8)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
            if (maxX < 0) return result;

            // 테두리·그림자 자리만 남기고 그림을 키운다. 그림자는 아래로만 비치니 아래 여백만 더 둔다.
            int pad = outline + 1;
            float boxW = outSize - pad * 2, boxH = outSize - pad * 2 - shadow;
            float bw = maxX - minX + 1, bh = maxY - minY + 1;
            float scale = Mathf.Min(boxW / bw, boxH / bh);
            float offX = pad + (boxW - bw * scale) * 0.5f;
            float offY = pad + shadow + (boxH - bh * scale) * 0.5f;

            var art = new Color32[outSize * outSize];
            for (int y = 0; y < outSize; y++)
                for (int x = 0; x < outSize; x++)
                {
                    float sx = minX + (x + 0.5f - offX) / scale - 0.5f;
                    float sy = minY + (y + 0.5f - offY) / scale - 0.5f;
                    art[y * outSize + x] = Bilinear(src, width, height, sx, sy);
                }

            // 테두리 = 그림 알파를 반지름 outline만큼 넓힌 것.
            var ring = new byte[outSize * outSize];
            int r2 = outline * outline;
            for (int y = 0; y < outSize; y++)
                for (int x = 0; x < outSize; x++)
                {
                    byte best = 0;
                    for (int dy = -outline; dy <= outline && best < 255; dy++)
                    {
                        int yy = y + dy;
                        if (yy < 0 || yy >= outSize) continue;
                        for (int dx = -outline; dx <= outline; dx++)
                        {
                            if (dx * dx + dy * dy > r2) continue;
                            int xx = x + dx;
                            if (xx < 0 || xx >= outSize) continue;
                            byte a = art[yy * outSize + xx].a;
                            if (a > best) best = a;
                        }
                    }
                    // 그림 가장자리의 옅은 알파까지 넓히면 테두리 바깥이 흐려진다 — 두 배로 올려 단단하게.
                    ring[y * outSize + x] = (byte)Mathf.Min(255, best * 2);
                }

            var shadowColor = new Color(17f / 255f, 18f / 255f, 37f / 255f);
            for (int y = 0; y < outSize; y++)
                for (int x = 0; x < outSize; x++)
                {
                    int i = y * outSize + x;
                    int above = y + shadow;
                    float shadowA = above < outSize ? ring[above * outSize + x] / 255f * 0.75f : 0f;
                    var c = Over(new Color(1f, 1f, 1f, ring[i] / 255f), new Color(shadowColor.r, shadowColor.g, shadowColor.b, shadowA));
                    c = Over(art[i], c);
                    result[i] = c;
                }
            return result;
        }

        private static Color Over(Color top, Color bottom)
        {
            float a = top.a + bottom.a * (1f - top.a);
            if (a <= 0f) return new Color(0f, 0f, 0f, 0f);
            var rgb = (new Color(top.r, top.g, top.b) * top.a + new Color(bottom.r, bottom.g, bottom.b) * bottom.a * (1f - top.a)) / a;
            return new Color(rgb.r, rgb.g, rgb.b, a);
        }

        private static Color Bilinear(Color32[] src, int width, int height, float x, float y)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            Color Px(int px, int py) => px < 0 || py < 0 || px >= width || py >= height ? new Color(0f, 0f, 0f, 0f) : (Color)src[py * width + px];
            // 알파를 곱한 채로 섞어야 투명한 이웃의 검은색이 테두리에 번지지 않는다.
            Color Pm(Color c) => new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            var c00 = Pm(Px(x0, y0)); var c10 = Pm(Px(x0 + 1, y0));
            var c01 = Pm(Px(x0, y0 + 1)); var c11 = Pm(Px(x0 + 1, y0 + 1));
            var c = Color.Lerp(Color.Lerp(c00, c10, fx), Color.Lerp(c01, c11, fx), fy);
            return c.a > 0f ? new Color(c.r / c.a, c.g / c.a, c.b / c.a, c.a) : new Color(0f, 0f, 0f, 0f);
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
