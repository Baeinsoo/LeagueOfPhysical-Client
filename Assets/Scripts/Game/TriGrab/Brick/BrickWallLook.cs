using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 벽 허물기의 모양 — 코드로 만드는 메시·텍스처·재질(웹 시안 v5를 유니티 크기로 옮긴 것). 에셋 파일을 늘리지 않으려고 전부 실행 중에 만든다.
    /// 시안은 유니티보다 두 배 크다(벽돌 2.4 m). 그래서 시안 수치는 대부분 반으로 옮겼다.
    /// 만든 것은 부른 쪽이 갖고 지운다(<see cref="Kill"/>).
    /// </summary>
    public static class BrickWallLook
    {
        public static readonly Color Stone = Hex("#e2cba8");
        public static readonly Color Crate = Hex("#b07a45");
        public static readonly Color PedestalBase = Hex("#2e2647");
        public static readonly Color PedestalColumn = Hex("#4a3f6e");
        public static readonly Color PedestalTop = Hex("#5a4d85");
        public static readonly Color HandleWood = Hex("#b07840");
        public static readonly Color HammerIron = Hex("#9aa6bd");
        public static readonly Color HammerCap = Hex("#e3e9f5");

        /// <summary>벽돌 모서리를 둥글린 반지름(m). 시안 0.07 + 0.07의 반.</summary>
        public const float BrickCorner = 0.06f;

        public enum Plate { Stone, Crate, CrateCracked }

        // ---------------------------------------------------------------- 메시

        /// <summary>
        /// 모서리를 둥글린 상자. 경계 상자가 정확히 <paramref name="size"/>다(평평한 면 가운데가 끝까지 닿는다).
        /// 면마다 격자를 깔고 각 점을 안쪽 상자 쪽으로 당긴 뒤 반지름만큼 밀어낸다(둥근 정육면체 만드는 흔한 방법).
        /// </summary>
        public static Mesh RoundedBoxMesh(Vector3 size, float radius, int bevelSteps = 3)
        {
            var half = size * 0.5f;
            radius = Mathf.Clamp(radius, 0.001f, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) - 0.001f);
            var inner = half - Vector3.one * radius;
            float[] xs = Nodes(half.x, radius, bevelSteps), ys = Nodes(half.y, radius, bevelSteps), zs = Nodes(half.z, radius, bevelSteps);
            var b = new Builder();
            //  면마다 (법선 축, 격자 축 u, 격자 축 v)
            AddRoundedFace(b, 0, 1, 2, xs, ys, zs, half, inner, radius);
            AddRoundedFace(b, 1, 2, 0, xs, ys, zs, half, inner, radius);
            AddRoundedFace(b, 2, 0, 1, xs, ys, zs, half, inner, radius);
            return b.Build("BrickWall_RoundedBox");
        }

        //  한 축의 격자 점: 가운데 평평한 곳 한 칸 + 양 끝 둥근 곳은 0~45도를 같은 각도로 나눈다(45도에서 옆면과 만난다).
        private static float[] Nodes(float h, float r, int steps)
        {
            var list = new List<float>();
            for (int k = steps; k >= 0; k--) list.Add(-(h - r + r * Mathf.Tan(k * Mathf.PI * 0.25f / steps)));
            for (int k = 0; k <= steps; k++) list.Add(h - r + r * Mathf.Tan(k * Mathf.PI * 0.25f / steps));
            //  45도의 tan은 1이지만 부동소수 끝자리 때문에 끝값을 정확히 맞춘다.
            list[0] = -h;
            list[list.Count - 1] = h;
            return list.ToArray();
        }

        private static void AddRoundedFace(Builder b, int axis, int ua, int va, float[] xs, float[] ys, float[] zs, Vector3 half, Vector3 inner, float r)
        {
            float[][] nodes = { xs, ys, zs };
            float[] us = nodes[ua], vs = nodes[va];
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var normal = Vector3.zero;
                normal[axis] = sign;
                int start = b.Count;
                for (int j = 0; j < vs.Length; j++)
                {
                    for (int i = 0; i < us.Length; i++)
                    {
                        var v = Vector3.zero;
                        v[axis] = sign * half[axis];
                        v[ua] = us[i];
                        v[va] = vs[j];
                        var c = new Vector3(Mathf.Clamp(v.x, -inner.x, inner.x), Mathf.Clamp(v.y, -inner.y, inner.y), Mathf.Clamp(v.z, -inner.z, inner.z));
                        var n = (v - c).normalized;
                        b.Vertex(c + n * r, n, new Vector2(v[ua], v[va]) / 0.9f);
                    }
                }
                for (int j = 0; j < vs.Length - 1; j++)
                {
                    for (int i = 0; i < us.Length - 1; i++)
                    {
                        int a = start + j * us.Length + i;
                        b.Quad(a, a + 1, a + 1 + us.Length, a + us.Length, normal);
                    }
                }
            }
        }

        /// <summary>+z 쪽에서 보이는 판(가운데 원점). 바깥에서 볼 때 텍스처가 뒤집히지 않게 UV를 맞췄다(유니티 좌표에선 화면 오른쪽이 -x).</summary>
        public static Mesh PlateMesh(float width, float height)
        {
            float x = width * 0.5f, y = height * 0.5f;
            var b = new Builder();
            //  바깥에서 보면 +x가 화면 왼쪽이라 u=0을 +x에 둔다.
            int a = b.Vertex(new Vector3(x, -y, 0f), Vector3.forward, new Vector2(0f, 0f));
            b.Vertex(new Vector3(-x, -y, 0f), Vector3.forward, new Vector2(1f, 0f));
            b.Vertex(new Vector3(-x, y, 0f), Vector3.forward, new Vector2(1f, 1f));
            b.Vertex(new Vector3(x, y, 0f), Vector3.forward, new Vector2(0f, 1f));
            b.Quad(a, a + 1, a + 2, a + 3, Vector3.forward);
            return b.Build("BrickWall_Plate");
        }

        /// <summary>y축 원기둥(위아래 반지름이 다를 수 있다). 가운데가 원점, 높이 <paramref name="height"/>.</summary>
        public static Mesh CylinderMesh(float radiusTop, float radiusBottom, float height, int segments = 12)
        {
            var b = new Builder();
            AddCylinder(b, Matrix4x4.identity, radiusTop, radiusBottom, height, segments);
            return b.Build("BrickWall_Cylinder");
        }

        private static void AddCylinder(Builder b, Matrix4x4 m, float rt, float rb, float h, int seg)
        {
            float y0 = -h * 0.5f, y1 = h * 0.5f;
            float slope = (rb - rt) / h;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                var d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                var n0 = (d0 + Vector3.up * slope).normalized;
                var n1 = (d1 + Vector3.up * slope).normalized;
                var nm = ((n0 + n1) * 0.5f).normalized;
                int s = b.Vertex(m.MultiplyPoint3x4(d0 * rb + Vector3.up * y0), m.MultiplyVector(n0).normalized, new Vector2(i / (float)seg, 0f));
                b.Vertex(m.MultiplyPoint3x4(d1 * rb + Vector3.up * y0), m.MultiplyVector(n1).normalized, new Vector2((i + 1) / (float)seg, 0f));
                b.Vertex(m.MultiplyPoint3x4(d1 * rt + Vector3.up * y1), m.MultiplyVector(n1).normalized, new Vector2((i + 1) / (float)seg, 1f));
                b.Vertex(m.MultiplyPoint3x4(d0 * rt + Vector3.up * y1), m.MultiplyVector(n0).normalized, new Vector2(i / (float)seg, 1f));
                b.Quad(s, s + 1, s + 2, s + 3, m.MultiplyVector(nm));
                //  뚜껑 둘
                var up = m.MultiplyVector(Vector3.up).normalized;
                int t = b.Vertex(m.MultiplyPoint3x4(Vector3.up * y1), up, new Vector2(0.5f, 0.5f));
                b.Vertex(m.MultiplyPoint3x4(d0 * rt + Vector3.up * y1), up, new Vector2(0.5f, 0.5f) + new Vector2(d0.x, d0.z) * 0.5f);
                b.Vertex(m.MultiplyPoint3x4(d1 * rt + Vector3.up * y1), up, new Vector2(0.5f, 0.5f) + new Vector2(d1.x, d1.z) * 0.5f);
                b.Tri(t, t + 1, t + 2, up);
                int u = b.Vertex(m.MultiplyPoint3x4(Vector3.up * y0), -up, new Vector2(0.5f, 0.5f));
                b.Vertex(m.MultiplyPoint3x4(d0 * rb + Vector3.up * y0), -up, new Vector2(0.5f, 0.5f) + new Vector2(d0.x, d0.z) * 0.5f);
                b.Vertex(m.MultiplyPoint3x4(d1 * rb + Vector3.up * y0), -up, new Vector2(0.5f, 0.5f) + new Vector2(d1.x, d1.z) * 0.5f);
                b.Tri(u, u + 1, u + 2, -up);
            }
        }

        /// <summary>낮은 다각형 공(관중 머리 같은 먼 것).</summary>
        private static void AddSphere(Builder b, Matrix4x4 m, float r, int lon, int lat)
        {
            int start = b.Count;
            for (int j = 0; j <= lat; j++)
            {
                float t = j * Mathf.PI / lat;
                for (int i = 0; i <= lon; i++)
                {
                    float p = i * Mathf.PI * 2f / lon;
                    var n = new Vector3(Mathf.Sin(t) * Mathf.Sin(p), Mathf.Cos(t), Mathf.Sin(t) * Mathf.Cos(p));
                    b.Vertex(m.MultiplyPoint3x4(n * r), m.MultiplyVector(n).normalized, new Vector2(i / (float)lon, 1f - j / (float)lat));
                }
            }
            for (int j = 0; j < lat; j++)
            {
                for (int i = 0; i < lon; i++)
                {
                    int a = start + j * (lon + 1) + i;
                    int c = a + lon + 1;
                    var mid = (b.Position(a) + b.Position(a + 1) + b.Position(c) + b.Position(c + 1)) * 0.25f - m.MultiplyPoint3x4(Vector3.zero);
                    if (j > 0) b.Tri(a, a + 1, c + 1, mid);
                    if (j < lat - 1) b.Tri(a, c + 1, c, mid);
                }
            }
        }

        /// <summary>위를 보는 납작한 고리(XZ 평면).</summary>
        public static Mesh RingMesh(float inner, float outer, int segments = 48)
        {
            var b = new Builder();
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                var d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                int s = b.Vertex(d0 * inner, Vector3.up, Vector2.zero);
                b.Vertex(d1 * inner, Vector3.up, Vector2.zero);
                b.Vertex(d1 * outer, Vector3.up, Vector2.one);
                b.Vertex(d0 * outer, Vector3.up, Vector2.one);
                b.Quad(s, s + 1, s + 2, s + 3, Vector3.up);
            }
            return b.Build("BrickWall_Ring");
        }

        /// <summary>위를 보는 원판(XZ 평면). UV는 지름에 텍스처 한 장.</summary>
        public static Mesh DiscMesh(float radius, int segments = 72)
        {
            var b = new Builder();
            int c = b.Vertex(Vector3.zero, Vector3.up, new Vector2(0.5f, 0.5f));
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                b.Vertex(d * radius, Vector3.up, new Vector2(0.5f + d.x * 0.5f, 0.5f + d.z * 0.5f));
            }
            for (int i = 0; i < segments; i++) b.Tri(c, c + 1 + i, c + 2 + i, Vector3.up);
            return b.Build("BrickWall_Disc");
        }

        /// <summary>
        /// (반지름, 높이) 단면을 y축으로 돌린 메시 — 계단식 관중석. 면은 단면 진행 방향의 왼쪽(안쪽·위)을 본다.
        /// 계단이 또렷하게 보이게 칸마다 정점을 따로 둔다.
        /// </summary>
        public static Mesh LatheMesh(Vector2[] profile, int segments = 72)
        {
            var b = new Builder();
            for (int k = 0; k < profile.Length - 1; k++)
            {
                var p0 = profile[k];
                var p1 = profile[k + 1];
                var d = (p1 - p0).normalized;
                var n2 = new Vector2(-d.y, d.x);
                for (int i = 0; i < segments; i++)
                {
                    float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                    var r0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                    var r1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                    var rm = ((r0 + r1) * 0.5f).normalized;
                    var n = (rm * n2.x + Vector3.up * n2.y).normalized;
                    int s = b.Vertex(r0 * p0.x + Vector3.up * p0.y, n, Vector2.zero);
                    b.Vertex(r1 * p0.x + Vector3.up * p0.y, n, Vector2.right);
                    b.Vertex(r1 * p1.x + Vector3.up * p1.y, n, Vector2.one);
                    b.Vertex(r0 * p1.x + Vector3.up * p1.y, n, Vector2.up);
                    b.Quad(s, s + 1, s + 2, s + 3, n);
                }
            }
            return b.Build("BrickWall_Lathe");
        }

        /// <summary>관중 한 명(몸통 원기둥 + 머리 공)을 <paramref name="at"/>에 크기 <paramref name="scale"/>로 쌓는다. 몸·머리 색이 달라 따로 받는다.</summary>
        public static void AddSpectator(Builder body, Builder head, Vector3 at, float scale)
        {
            AddCylinder(body, Matrix4x4.TRS(at + Vector3.up * (0.155f * scale), Quaternion.identity, Vector3.one * scale), 0.11f, 0.15f, 0.31f, 8);
            AddSphere(head, Matrix4x4.TRS(at + Vector3.up * (0.39f * scale), Quaternion.identity, Vector3.one * scale), 0.11f, 8, 5);
        }

        /// <summary>깃발 줄의 삼각 깃발 하나(꼭대기 줄 위 점에서 아래로). 양면이 보이게 뒷면도 넣는다.</summary>
        public static void AddPennant(Builder b, Vector3 at, Vector3 along, float width = 0.22f, float height = 0.25f)
        {
            along = along.normalized;
            var face = Vector3.Cross(along, Vector3.up).normalized;
            int s = b.Vertex(at - along * width * 0.5f, face, Vector2.zero);
            b.Vertex(at + along * width * 0.5f, face, Vector2.right);
            b.Vertex(at + Vector3.down * height, face, Vector2.up);
            b.Tri(s, s + 1, s + 2, face);
            int t = b.Vertex(at - along * width * 0.5f, -face, Vector2.zero);
            b.Vertex(at + along * width * 0.5f, -face, Vector2.right);
            b.Vertex(at + Vector3.down * height, -face, Vector2.up);
            b.Tri(t, t + 1, t + 2, -face);
        }

        // ---------------------------------------------------------------- 망치

        /// <summary>망치 한 자루의 부분들. 뒤 태스크(휘두름·납작)가 쓰게 나눠 둔다.</summary>
        public struct HammerParts
        {
            /// <summary>손잡이 뿌리(손) — 회전의 중심. 자루는 +y로 뻗는다.</summary>
            public Transform Root;
            /// <summary>늘이고 납작하게 할 때 이것의 크기를 바꾼다.</summary>
            public Transform Scale;
            /// <summary>쇠머리 가운데(자루 끝). 머리의 긴 축은 이것의 x축이다.</summary>
            public Transform Head;
            /// <summary>쇠머리 통 — 열기(빠르게 칠수록 달아오름)를 이 렌더러에만 칠한다.</summary>
            public Renderer Barrel;
        }

        /// <summary>
        /// 나무 자루 + 통 모양 쇠머리 망치(시안 비율의 반, 자루는 <see cref="BrickWallHammerPose.HandleLength"/>).
        /// 손잡이 감개·머리 띠는 <paramref name="seat"/> 색. <paramref name="kit"/>(재질·메시)는 부른 쪽이 갖는다.
        /// </summary>
        public static HammerParts BuildHammer(Transform parent, HammerKit kit, Color seat, MaterialPropertyBlock block)
        {
            float len = BrickWallHammerPose.HandleLength;
            var root = CardRushDraw.Node("Hammer", parent).transform;
            var scale = CardRushDraw.Node("Scale", root).transform;
            MeshObject("Handle", scale, kit.Handle, kit.Wood, new Vector3(0f, len * 0.5f, 0f), Quaternion.identity, Vector3.one);
            foreach (float y in new[] { 0.06f, 0.16f })
            {
                var wrap = MeshObject("Grip", scale, kit.Cylinder, kit.Tinted, new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(0.1f, 0.05f, 0.1f));
                CardRushDraw.Tint(wrap.GetComponent<Renderer>(), block, seat, 1f);
            }
            var head = CardRushDraw.Node("Head", scale).transform;
            head.localPosition = new Vector3(0f, len, 0f);
            var sideways = Quaternion.Euler(0f, 0f, 90f);
            var barrel = MeshObject("Barrel", head, kit.Cylinder, kit.Iron, Vector3.zero, sideways, new Vector3(0.29f, 0.46f, 0.29f));
            foreach (float x in new[] { -0.23f, 0.23f })
            {
                MeshObject("Cap", head, kit.Cylinder, kit.Cap, new Vector3(x, 0f, 0f), sideways, new Vector3(0.33f, 0.05f, 0.33f));
            }
            var band = MeshObject("Band", head, kit.Cylinder, kit.Tinted, Vector3.zero, sideways, new Vector3(0.305f, 0.08f, 0.305f));
            CardRushDraw.Tint(band.GetComponent<Renderer>(), block, seat, 1f);
            var shine = CardRushDraw.Primitive(PrimitiveType.Sphere, "Shine", head, kit.Shine);
            shine.transform.localPosition = new Vector3(-0.09f, 0.09f, 0.08f);
            shine.transform.localScale = new Vector3(0.19f, 0.042f, 0.06f);
            return new HammerParts { Root = root, Scale = scale, Head = head, Barrel = barrel.GetComponent<Renderer>() };
        }

        /// <summary>망치들이 같이 쓰는 재질·메시. 내 색 부분(감개·띠)은 <see cref="Tinted"/>를 몸마다 칠한다.</summary>
        public sealed class HammerKit
        {
            public Material Wood, Iron, Cap, Tinted, Shine;
            /// <summary>지름 1, 높이 1 원기둥 — 크기로 늘려 쓴다.</summary>
            public Mesh Cylinder;
            public Mesh Handle;

            public static HammerKit Create() => new HammerKit
            {
                Wood = CardRushDraw.Opaque("BrickWall_Handle", HandleWood),
                Iron = CardRushDraw.Opaque("BrickWall_HammerIron", HammerIron),
                Cap = CardRushDraw.Opaque("BrickWall_HammerCap", HammerCap),
                Tinted = CardRushDraw.Opaque("BrickWall_HammerTint", Color.white),
                Shine = Unlit("BrickWall_HammerShine", Color.white),
                Cylinder = CylinderMesh(0.5f, 0.5f, 1f, 16),
                Handle = CylinderMesh(0.035f, 0.0425f, BrickWallHammerPose.HandleLength, 10),
            };

            public void Destroy()
            {
                foreach (Object o in new Object[] { Wood, Iron, Cap, Tinted, Shine, Cylinder, Handle }) Kill(o);
            }
        }

        // ---------------------------------------------------------------- 텍스처

        /// <summary>얼룩 점 텍스처(흰 바탕 — 재질 색과 곱해진다). 같은 <paramref name="seed"/>면 같은 그림.</summary>
        public static Texture2D SpeckleTexture(Color[] dots, int seed, int size = 128)
        {
            var px = Canvas(size, size, Color.white);
            var rng = new Rng(seed);
            for (int i = 0; i < 260; i++)
            {
                var c = dots[i % dots.Length];
                c.a = 0.25f + rng.Next() * 0.35f;
                Disc(px, size, size, rng.Next() * size, rng.Next() * size, 0.8f + rng.Next() * 2.2f, c, true);
            }
            var tex = Texture(px, size, size, "BrickWall_Speckle", TextureWrapMode.Repeat);
            return tex;
        }

        public static Texture2D StoneSpeckle() => SpeckleTexture(new[] { Hex("#9c8466"), Hex("#7a6650"), Hex("#fff7e8") }, 11);
        public static Texture2D CrateSpeckle() => SpeckleTexture(new[] { Hex("#5a3a1a"), Hex("#3d2510"), Hex("#e8c79a") }, 23);

        /// <summary>
        /// 벽돌 앞면 판. 돌 = 얼룩 돌 테 + 깨진 모서리 + 안쪽 어두운 둥근 판(위 벽돌들의 빈 얼굴, 맨 아래는 글자 패널이 덮는다).
        /// 상자 = 판자 줄 + 굵은 테, 첫 방을 맞은 상자는 금이 간다. 글자·그림은 여기 없다(월드 UI가 그린다).
        /// </summary>
        public static Texture2D PlateTexture(Plate kind)
        {
            const int w = 256, h = 96;
            var rng = new Rng(kind == Plate.Stone ? 5 : 7);
            Color[] px;
            if (kind == Plate.Stone)
            {
                px = Canvas(w, h, Hex("#ddc6a3"));
                for (int i = 0; i < 120; i++)
                {
                    var c = i % 3 != 0 ? new Color(120 / 255f, 96 / 255f, 70 / 255f, 0.25f) : new Color(1f, 248 / 255f, 230 / 255f, 0.35f);
                    Disc(px, w, h, rng.Next() * w, rng.Next() * h, 0.7f + rng.Next() * 1.7f, c, true);
                }
                StrokeRect(px, w, h, 0, 0, w, h, 4, Hex("#9c8466"));
                ChipCorners(px, w, h, Hex("#8a7358"));
                RoundRect(px, w, h, 9, 8, w - 18, h - 16, 9, Hex("#33294a"));
                RoundRect(px, w, h, 13, 12, w - 26, h - 24, 6, Hex("#4a4063"));
                RoundRect(px, w, h, 16, 14, w - 32, 12, 5, new Color(1f, 1f, 1f, 0.06f), true);
            }
            else
            {
                px = Canvas(w, h, Hex("#a8743f"));
                for (int y = 24; y < h; y += 24) Line(px, w, h, 0, y, w, y, 1.2f, Hex("#7a4f26"));
                StrokeRect(px, w, h, 0, 0, w, h, 7, Hex("#3b2412"));
                if (kind == Plate.CrateCracked)
                {
                    var crack = new[]
                    {
                        new Vector2(0.47f, 0f), new Vector2(0.52f, 0.3f), new Vector2(0.45f, 0.5f), new Vector2(0.55f, 0.72f), new Vector2(0.5f, 1f),
                    };
                    var dark = Hex("#1a0c02");
                    var light = new Color(1f, 230 / 255f, 190 / 255f, 0.6f);
                    foreach (var thick in new[] { (2.2f, dark), (0.8f, light) })
                    {
                        for (int i = 0; i < crack.Length - 1; i++) Line(px, w, h, crack[i].x * w, crack[i].y * h, crack[i + 1].x * w, crack[i + 1].y * h, thick.Item1, thick.Item2);
                        Line(px, w, h, 0.45f * w, 0.5f * h, 0.3f * w, 0.62f * h, thick.Item1, thick.Item2);
                        Line(px, w, h, 0.52f * w, 0.3f * h, 0.68f * w, 0.18f * h, thick.Item1, thick.Item2);
                    }
                }
            }
            return Texture(px, w, h, "BrickWall_Plate_" + kind, TextureWrapMode.Clamp);
        }

        /// <summary>나무 코트 바닥: 세로 판자 + 이음 자국, 흰 원 둘, 가운데 주황 원(시안 그대로, 가운데 '벽' 글자는 뺐다).</summary>
        public static Texture2D CourtTexture(int size = 512)
        {
            var px = Canvas(size, size, Color.white);
            int plank = size / 21;
            for (int x = 0; x < size; x += plank)
            {
                var c = (x / plank) % 2 == 1 ? Hex("#7c5a44") : Hex("#866250");
                FillRect(px, size, size, x, 0, plank, size, c);
                for (int y = (x * 37) % (size * 300 / 1024); y < size; y += size * 300 / 1024) FillRect(px, size, size, x, y, plank, 2, new Color(0f, 0f, 0f, 0.18f));
            }
            FillRect(px, size, size, 0, 0, size, size, new Color(30 / 255f, 20 / 255f, 40 / 255f, 0.25f));
            float cx = size * 0.5f;
            foreach (float r in new[] { 470f / 1024f, 300f / 1024f })
            {
                Annulus(px, size, size, cx, cx, r * size - 2.5f, r * size + 2.5f, new Color(1f, 240 / 255f, 220 / 255f, 0.55f));
            }
            Disc(px, size, size, cx, cx, 150f / 1024f * size, new Color(1f, 159 / 255f, 28 / 255f, 0.35f), true);
            return Texture(px, size, size, "BrickWall_Court", TextureWrapMode.Clamp);
        }

        // ---------------------------------------------------------------- 재질·도우미

        /// <summary>툰 재질 + 텍스처(곱해진다).</summary>
        public static Material Toon(string name, Color color, Texture2D map = null)
        {
            var m = CardRushDraw.Opaque(name, color);
            if (map != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", map);
            if (map != null) m.mainTexture = map;
            return m;
        }

        /// <summary>빛을 받지 않는 단색(깃발·반짝이) — 시안의 MeshBasicMaterial.</summary>
        public static Material Unlit(string name, Color color, Texture2D map = null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");   //  엔진 리소스라 폰 빌드에도 있다
            var m = new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
            CardRushDraw.SetColor(m, color);
            if (map != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", map);
            if (map != null) m.mainTexture = map;
            return m;
        }

        /// <summary>메시 하나를 그리는 물체(콜라이더·그림자 없음). 메시·재질은 부른 쪽이 갖는다.</summary>
        public static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material, Vector3 at, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        //  재생 중이 아니면(시험) Destroy가 먹지 않아 바로 지운다.
        public static void Kill(Object o)
        {
            if (o == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        /// <summary>정점·삼각형을 모아 메시로. 삼각형은 준 법선 쪽이 앞면이 되게 감는 순서를 스스로 맞춘다.</summary>
        public sealed class Builder
        {
            private readonly List<Vector3> v = new List<Vector3>();
            private readonly List<Vector3> n = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> t = new List<int>();

            public int Count => v.Count;

            public Vector3 Position(int i) => v[i];

            public int Vertex(Vector3 position, Vector3 normal, Vector2 texcoord)
            {
                v.Add(position);
                n.Add(normal);
                uv.Add(texcoord);
                return v.Count - 1;
            }

            public void Tri(int a, int b, int c, Vector3 facing)
            {
                if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), facing) < 0f) (b, c) = (c, b);
                t.Add(a);
                t.Add(b);
                t.Add(c);
            }

            public void Quad(int a, int b, int c, int d, Vector3 facing)
            {
                Tri(a, b, c, facing);
                Tri(a, c, d, facing);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // ---------------------------------------------------------------- 픽셀 그리기 (y는 아래가 0 — 텍스처 그대로)

        private struct Rng
        {
            private uint s;
            public Rng(int seed) { s = (uint)seed * 2654435761u + 1u; }
            public float Next()
            {
                s = s * 1664525u + 1013904223u;
                return ((s >> 8) & 0xFFFF) / 65536f;
            }
        }

        private static Color[] Canvas(int w, int h, Color c)
        {
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            return px;
        }

        private static Texture2D Texture(Color[] px, int w, int h, string name, TextureWrapMode wrap)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = wrap, hideFlags = HideFlags.DontSave, anisoLevel = 4 };
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }

        private static void Blend(Color[] px, int w, int h, int x, int y, Color c)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            int i = y * w + x;
            var d = px[i];
            float a = c.a;
            px[i] = new Color(d.r + (c.r - d.r) * a, d.g + (c.g - d.g) * a, d.b + (c.b - d.b) * a, 1f);
        }

        private static void FillRect(Color[] px, int w, int h, int x, int y, int rw, int rh, Color c)
        {
            for (int j = y; j < y + rh; j++)
                for (int i = x; i < x + rw; i++) Blend(px, w, h, i, j, c);
        }

        private static void StrokeRect(Color[] px, int w, int h, int x, int y, int rw, int rh, int width, Color c)
        {
            FillRect(px, w, h, x, y, rw, width, c);
            FillRect(px, w, h, x, y + rh - width, rw, width, c);
            FillRect(px, w, h, x, y + width, width, rh - 2 * width, c);
            FillRect(px, w, h, x + rw - width, y + width, width, rh - 2 * width, c);
        }

        private static void RoundRect(Color[] px, int w, int h, int x, int y, int rw, int rh, float r, Color c, bool blend = false)
        {
            for (int j = y; j < y + rh; j++)
            {
                for (int i = x; i < x + rw; i++)
                {
                    float qx = Mathf.Max(Mathf.Max(x + r - (i + 0.5f), (i + 0.5f) - (x + rw - r)), 0f);
                    float qy = Mathf.Max(Mathf.Max(y + r - (j + 0.5f), (j + 0.5f) - (y + rh - r)), 0f);
                    if (qx * qx + qy * qy > r * r) continue;
                    if (blend) Blend(px, w, h, i, j, c);
                    else if (i >= 0 && j >= 0 && i < w && j < h) px[j * w + i] = c;
                }
            }
        }

        private static void Disc(Color[] px, int w, int h, float cx, float cy, float r, Color c, bool blend)
        {
            for (int j = Mathf.FloorToInt(cy - r); j <= Mathf.CeilToInt(cy + r); j++)
            {
                for (int i = Mathf.FloorToInt(cx - r); i <= Mathf.CeilToInt(cx + r); i++)
                {
                    float dx = i + 0.5f - cx, dy = j + 0.5f - cy;
                    if (dx * dx + dy * dy > r * r) continue;
                    if (blend) Blend(px, w, h, i, j, c);
                    else if (i >= 0 && j >= 0 && i < w && j < h) px[j * w + i] = c;
                }
            }
        }

        private static void Annulus(Color[] px, int w, int h, float cx, float cy, float r0, float r1, Color c)
        {
            for (int j = Mathf.FloorToInt(cy - r1); j <= Mathf.CeilToInt(cy + r1); j++)
            {
                for (int i = Mathf.FloorToInt(cx - r1); i <= Mathf.CeilToInt(cx + r1); i++)
                {
                    float dx = i + 0.5f - cx, dy = j + 0.5f - cy, d2 = dx * dx + dy * dy;
                    if (d2 >= r0 * r0 && d2 <= r1 * r1) Blend(px, w, h, i, j, c);
                }
            }
        }

        //  굵은 선 = 선분까지 거리가 반지름 안인 점. 한 번만 칠해 겹친 곳이 진해지지 않게 한다.
        private static void Line(Color[] px, int w, int h, float x0, float y0, float x1, float y1, float r, Color c)
        {
            var a = new Vector2(x0, y0);
            var ab = new Vector2(x1, y1) - a;
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int j = Mathf.FloorToInt(Mathf.Min(y0, y1) - r); j <= Mathf.CeilToInt(Mathf.Max(y0, y1) + r); j++)
            {
                for (int i = Mathf.FloorToInt(Mathf.Min(x0, x1) - r); i <= Mathf.CeilToInt(Mathf.Max(x0, x1) + r); i++)
                {
                    var p = new Vector2(i + 0.5f, j + 0.5f);
                    float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    if ((a + ab * k - p).sqrMagnitude <= r * r) Blend(px, w, h, i, j, c);
                }
            }
        }

        private static void ChipCorners(Color[] px, int w, int h, Color c)
        {
            int[,] corners = { { 0, 0, 1, 1 }, { w, 0, -1, 1 }, { 0, h, 1, -1 }, { w, h, -1, -1 } };
            for (int k = 0; k < 4; k++)
            {
                int x = corners[k, 0], y = corners[k, 1], sx = corners[k, 2], sy = corners[k, 3];
                float a = (10 + (k * 7) % 9) * 0.66f, b = (8 + (k * 5) % 11) * 0.66f;
                //  모서리에서 떨어져 나간 작은 삼각형
                for (int j = 0; j < b; j++)
                {
                    float span = a * (1f - j / b);
                    for (int i = 0; i < span; i++) Blend(px, w, h, sx > 0 ? x + i : x - 1 - i, sy > 0 ? y + j : y - 1 - j, c);
                }
            }
        }
    }
}
