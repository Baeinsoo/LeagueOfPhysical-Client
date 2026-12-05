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
        public static Mesh RoundedBoxMesh(Vector3 size, float radius, int bevelSteps = 3) => RoundedBoxMesh(size, radius, bevelSteps, 0);

        /// <summary>
        /// 모서리 깨진 둥근 상자. <paramref name="chipSeed"/>가 0이 아니면 평평한 면을 잘게 나누고(깨진 자리가 면 전체를 기울이지 않게)
        /// 꼭짓점 몇 곳을 비스듬히 잘라 내고, 모서리 몇 곳에 V자 홈을 판다. 잘린 면은 그 면의 법선을 가져 툰 음영이 따로 진다.
        /// 같은 씨앗이면 같은 모양. 깎기만 하므로 경계 상자는 그대로다.
        /// </summary>
        public static Mesh RoundedBoxMesh(Vector3 size, float radius, int bevelSteps, int chipSeed)
        {
            var half = size * 0.5f;
            radius = Mathf.Clamp(radius, 0.001f, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) - 0.001f);
            var inner = half - Vector3.one * radius;
            float cell = chipSeed != 0 ? ChipCell : 0f;
            float[] xs = Nodes(half.x, radius, bevelSteps, cell), ys = Nodes(half.y, radius, bevelSteps, cell), zs = Nodes(half.z, radius, bevelSteps, cell);
            var chips = chipSeed != 0 ? Chips(inner, radius, chipSeed) : null;
            var b = new Builder();
            //  면마다 (법선 축, 격자 축 u, 격자 축 v)
            AddRoundedFace(b, 0, 1, 2, xs, ys, zs, half, inner, radius, chips);
            AddRoundedFace(b, 1, 2, 0, xs, ys, zs, half, inner, radius, chips);
            AddRoundedFace(b, 2, 0, 1, xs, ys, zs, half, inner, radius, chips);
            return b.Build(chipSeed != 0 ? "BrickWall_ChippedBox" : "BrickWall_RoundedBox");
        }

        /// <summary>깨진 벽돌의 평평한 면을 나누는 칸 크기(m) — 깨진 자리보다 작게.</summary>
        public const float ChipCell = 0.06f;

        //  깎는 자리 하나 = 반공간 하나(꼭짓점) 또는 둘(모서리 V자 홈). 모두 안에 든 점만 깎는다.
        private struct Chip
        {
            public Vector3 P, N1, N2;
            public bool Notch;
        }

        private static List<Chip> Chips(Vector3 inner, float r, int seed)
        {
            var rng = new Rng(seed);
            var list = new List<Chip>();
            //  꼭짓점 여덟 중 다섯 곳 정도를 비스듬히 잘라 낸다.
            for (int c = 0; c < 8; c++)
            {
                if (rng.Next() < 0.38f) continue;
                var s = new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f);
                var n = Vector3.Scale(s, new Vector3(0.6f + rng.Next() * 0.8f, 0.6f + rng.Next() * 0.8f, 0.6f + rng.Next() * 0.8f)).normalized;
                float depth = 0.03f + rng.Next() * 0.03f;
                list.Add(new Chip { P = Vector3.Scale(inner, s) + n * (r - depth), N1 = n });
            }
            //  모서리 열둘 중 세 곳에 작은 V자 홈.
            for (int k = 0; k < 3; k++)
            {
                int axis = Mathf.Min(2, (int)(rng.Next() * 3f));
                var s = new Vector3(rng.Next() < 0.5f ? -1f : 1f, rng.Next() < 0.5f ? -1f : 1f, rng.Next() < 0.5f ? -1f : 1f);
                s[axis] = 0f;
                var d = s.normalized;
                var e = Vector3.zero;
                e[axis] = 1f;
                var at = Vector3.Scale(inner, s);
                at[axis] = (rng.Next() - 0.5f) * 1.4f * inner[axis];
                float depth = 0.025f + rng.Next() * 0.02f, tilt = 0.5f + rng.Next() * 0.4f;
                list.Add(new Chip { P = at + d * (r - depth), N1 = (d + e * tilt).normalized, N2 = (d - e * tilt).normalized, Notch = true });
            }
            return list;
        }

        //  깎을 자리에 든 점은 가장 덜 움직이는 깎인 면 위로 옮기고, 법선은 그 면의 것.
        private static void ApplyChips(List<Chip> chips, ref Vector3 p, ref Vector3 n)
        {
            if (chips == null) return;
            foreach (var c in chips)
            {
                float d1 = Vector3.Dot(p - c.P, c.N1);
                if (d1 <= 0f) continue;
                if (!c.Notch)
                {
                    p -= c.N1 * d1;
                    n = c.N1;
                    continue;
                }
                float d2 = Vector3.Dot(p - c.P, c.N2);
                if (d2 <= 0f) continue;
                if (d1 < d2)
                {
                    p -= c.N1 * d1;
                    n = c.N1;
                }
                else
                {
                    p -= c.N2 * d2;
                    n = c.N2;
                }
            }
        }

        //  한 축의 격자 점: 가운데 평평한 곳(<paramref name="cell"/>이 0보다 크면 그 크기로 나눔) + 양 끝 둥근 곳은 0~45도를 같은 각도로 나눈다(45도에서 옆면과 만난다).
        private static float[] Nodes(float h, float r, int steps, float cell = 0f)
        {
            var list = new List<float>();
            for (int k = steps; k >= 0; k--) list.Add(-(h - r + r * Mathf.Tan(k * Mathf.PI * 0.25f / steps)));
            int cells = cell > 0f ? Mathf.Max(1, Mathf.CeilToInt(2f * (h - r) / cell)) : 1;
            for (int k = 1; k < cells; k++) list.Add(-(h - r) + 2f * (h - r) * k / cells);
            for (int k = 0; k <= steps; k++) list.Add(h - r + r * Mathf.Tan(k * Mathf.PI * 0.25f / steps));
            //  45도의 tan은 1이지만 부동소수 끝자리 때문에 끝값을 정확히 맞춘다.
            list[0] = -h;
            list[list.Count - 1] = h;
            return list.ToArray();
        }

        private static void AddRoundedFace(Builder b, int axis, int ua, int va, float[] xs, float[] ys, float[] zs, Vector3 half, Vector3 inner, float r, List<Chip> chips)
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
                        var p = c + n * r;
                        ApplyChips(chips, ref p, ref n);
                        b.Vertex(p, n, new Vector2(v[ua], v[va]) / 0.9f);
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

        /// <summary>낮은 다각형 공(관중 머리 같은 먼 것). <paramref name="paint"/>를 주면 (공 안 법선마다) 정점 색을 고른다.</summary>
        private static void AddSphere(Builder b, Matrix4x4 m, float r, int lon, int lat, System.Func<Vector3, Color> paint = null)
        {
            int start = b.Count;
            var keep = b.Paint;
            for (int j = 0; j <= lat; j++)
            {
                float t = j * Mathf.PI / lat;
                for (int i = 0; i <= lon; i++)
                {
                    float p = i * Mathf.PI * 2f / lon;
                    var n = new Vector3(Mathf.Sin(t) * Mathf.Sin(p), Mathf.Cos(t), Mathf.Sin(t) * Mathf.Cos(p));
                    if (paint != null) b.Paint = paint(n);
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
            if (paint != null) b.Paint = keep;
        }

        /// <summary>
        /// 무대 조명 빛기둥: 꼭대기(원점, 반지름 <paramref name="top"/>)에서 아래(y = -1, 반지름 1)로 벌어지는 열린 원뿔. 크기로 길이·폭을 맞춘다.
        /// UV v는 꼭대기 1 → 바닥 0(<see cref="BeamTexture"/>가 아래로 갈수록 옅게).
        /// </summary>
        public static Mesh BeamMesh(float top, int segments = 24)
        {
            var b = new Builder();
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                var d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                int s = b.Vertex(d0 * top, d0, new Vector2(i / (float)segments, 1f));
                b.Vertex(d1 * top, d1, new Vector2((i + 1) / (float)segments, 1f));
                b.Vertex(d1 + Vector3.down, d1, new Vector2((i + 1) / (float)segments, 0f));
                b.Vertex(d0 + Vector3.down, d0, new Vector2(i / (float)segments, 0f));
                b.Quad(s, s + 1, s + 2, s + 3, (d0 + d1) * 0.5f);
            }
            return b.Build("BrickWall_Beam");
        }

        /// <summary>빛기둥 무늬: 꼭대기(v=1)가 가장 진하고 아래로 갈수록 옅어지다 바닥 끝에서 사라진다. 흰색 — 재질 색·알파와 곱해진다.</summary>
        public static Texture2D BeamTexture()
        {
            const int w = 4, h = 64;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (h - 1f);
                float a = (0.45f + 0.55f * v) * Mathf.Clamp01(v * 7f);
                for (int x = 0; x < w; x++) px[y * w + x] = new Color(1f, 1f, 1f, a);
            }
            return Texture(px, w, h, "BrickWall_BeamFade", TextureWrapMode.Clamp);
        }

        /// <summary>바닥 빛 웅덩이: 가운데가 진하고 가장자리로 부드럽게 사라지는 원(원판 UV에 맞춤).</summary>
        public static Texture2D PoolTexture()
        {
            const int size = 64;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                    float a = Mathf.Clamp01(1f - r);
                    px[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            return Texture(px, size, size, "BrickWall_PoolFade", TextureWrapMode.Clamp);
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

        /// <summary>툰 재질 영역(정점 색 빨강 = 번호/5) — 관중 한 메시를 몇 가지 색으로 칠할 때. 셰이더의 LookDevRegions 규칙 그대로.</summary>
        public enum Region { Skin = 0, Top = 1, Sleeve = 2, Bottom = 3, Shoe = 4, Hair = 5 }

        public static Color RegionPaint(Region r) => new Color((int)r / 5f, 0f, 0f, 1f);

        /// <summary>관중 자세: 팔 내림 / 두 팔 V자로 듦 / 한 팔 흔듦.</summary>
        public enum CheerPose { ArmsDown, ArmsUp, OneUp }

        /// <summary>관중이 든 것: 없음 / 응원봉 / 작은 플래카드(두 팔로 머리 위에).</summary>
        public enum CheerProp { None, Stick, Placard }

        /// <summary>
        /// 관중 한 명의 실루엣(몸통·머리·머리카락·두 팔, 들면 응원봉·플래카드)을 <paramref name="at"/>에 크기 <paramref name="scale"/>로 쌓는다.
        /// <paramref name="inward"/>는 경기장 가운데 쪽. 색은 영역 번호로 칠하고 재질(영역 색)이 고른다 — 사람 하나가 한 메시라 묶음째 그린다.
        /// </summary>
        public static void AddSpectator(Builder b, Vector3 at, Vector3 inward, float scale, CheerPose pose, CheerProp prop)
        {
            inward.y = 0f;
            inward = inward.sqrMagnitude > 1e-6f ? inward.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, inward).normalized;
            var face = Quaternion.LookRotation(inward, Vector3.up);
            Matrix4x4 M(Vector3 local, Quaternion rot) => Matrix4x4.TRS(at + local * scale, rot, Vector3.one * scale);

            b.Paint = RegionPaint(Region.Top);
            AddCylinder(b, M(Vector3.up * 0.15f, face), 0.095f, 0.13f, 0.3f, 6);
            //  머리: 위·뒤쪽은 머리카락 색.
            AddSphere(b, M(Vector3.up * 0.4f, face), 0.1f, 7, 5,
                n => RegionPaint(n.y > 0.35f || (n.y > -0.15f && n.z < -0.45f) ? Region.Hair : Region.Skin));

            var shoulderY = Vector3.up * 0.27f;
            for (int s = -1; s <= 1; s += 2)
            {
                bool up = pose == CheerPose.ArmsUp || (pose == CheerPose.OneUp && s > 0);
                float spread = prop == CheerProp.Placard ? 0.18f : 0.5f;
                var dir = up ? (Vector3.up * Mathf.Cos(spread) + side * (s * Mathf.Sin(spread))).normalized
                             : (Vector3.down * Mathf.Cos(0.3f) + side * (s * Mathf.Sin(0.3f))).normalized;
                var shoulder = shoulderY + side * (s * 0.11f);
                const float arm = 0.2f;
                b.Paint = RegionPaint(Region.Sleeve);
                AddCylinder(b, M(shoulder + dir * (arm * 0.5f), Quaternion.FromToRotation(Vector3.up, dir)), 0.026f, 0.03f, arm, 4);
                if (up && prop == CheerProp.Stick && (pose == CheerPose.OneUp || s > 0))
                {
                    b.Paint = RegionPaint(Region.Shoe);
                    AddCylinder(b, M(shoulder + dir * (arm + 0.09f), Quaternion.FromToRotation(Vector3.up, dir)), 0.018f, 0.018f, 0.18f, 4);
                }
            }
            if (prop == CheerProp.Placard && pose == CheerPose.ArmsUp)
            {
                b.Paint = RegionPaint(Region.Bottom);
                AddBox(b, M(Vector3.up * 0.56f, face), new Vector3(0.3f, 0.17f, 0.014f));
            }
            b.Paint = Color.white;
        }

        private static void AddBox(Builder b, Matrix4x4 m, Vector3 size)
        {
            var h = size * 0.5f;
            for (int axis = 0; axis < 3; axis++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var n = Vector3.zero;
                    n[axis] = sign;
                    int ua = (axis + 1) % 3, va = (axis + 2) % 3;
                    int s = b.Count;
                    foreach (var (u, v) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                    {
                        var p = Vector3.zero;
                        p[axis] = sign * h[axis];
                        p[ua] = u * h[ua];
                        p[va] = v * h[va];
                        b.Vertex(m.MultiplyPoint3x4(p), m.MultiplyVector(n).normalized, new Vector2(u * 0.5f + 0.5f, v * 0.5f + 0.5f));
                    }
                    b.Quad(s, s + 1, s + 2, s + 3, m.MultiplyVector(n));
                }
            }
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
            /// <summary>쇠머리 통 — 열기(빠르게 칠수록 달아오름)를 이 렌더러에만 칠한다. 재질도 다른 부분과 따로다.</summary>
            public Renderer Barrel;
        }

        /// <summary>쇠머리 통의 반지름·반길이, 양끝 테의 반지름·두께(m). 망치 자세 식의 머리 크기(<see cref="BrickWallHammerPose.HeadRadius"/>) 안에 든다.</summary>
        public const float BarrelRadius = 0.145f, BarrelHalf = 0.215f, CapRadius = 0.163f, CapThick = 0.05f;

        /// <summary>
        /// 만화 망치(시안 비율의 반, 자루는 <see cref="BrickWallHammerPose.HandleLength"/>): 나무 결 자루 + 끝 손잡이 혹,
        /// 내 색 손잡이 감김 띠, 자루가 머리에 박히는 쇠고리, 모서리를 둥글린 통 모양 쇠머리(가운데가 살짝 부푼다), 양끝 밝은 테, 내 색 띠, 금속 하이라이트.
        /// 외곽선은 툰 재질이 그린다. 감김 띠·머리 띠는 <paramref name="seat"/> 색. <paramref name="kit"/>(재질·메시)는 부른 쪽이 갖는다.
        /// </summary>
        public static HammerParts BuildHammer(Transform parent, HammerKit kit, Color seat, MaterialPropertyBlock block)
        {
            float len = BrickWallHammerPose.HandleLength;
            var root = CardRushDraw.Node("Hammer", parent).transform;
            var scale = CardRushDraw.Node("Scale", root).transform;
            MeshObject("Handle", scale, kit.Handle, kit.Wood, new Vector3(0f, len * 0.5f, 0f), Quaternion.identity, Vector3.one);
            MeshObject("Knob", scale, kit.Knob, kit.Wood, new Vector3(0f, -0.01f, 0f), Quaternion.identity, Vector3.one);
            var grip = MeshObject("Grip", scale, kit.Grip, kit.Tinted, Vector3.zero, Quaternion.identity, Vector3.one);
            CardRushDraw.Tint(grip.GetComponent<Renderer>(), block, seat, 1f);
            MeshObject("Collar", scale, kit.Collar, kit.Cap, new Vector3(0f, len - BarrelRadius - 0.012f, 0f), Quaternion.identity, Vector3.one);
            var head = CardRushDraw.Node("Head", scale).transform;
            head.localPosition = new Vector3(0f, len, 0f);
            var sideways = Quaternion.Euler(0f, 0f, 90f);
            var barrel = MeshObject("Barrel", head, kit.Barrel, kit.Iron, Vector3.zero, sideways, Vector3.one);
            foreach (float x in new[] { -1f, 1f })
            {
                MeshObject("Cap", head, kit.Cap_, kit.Cap, new Vector3(x * (BarrelHalf + CapThick * 0.5f - 0.025f), 0f, 0f), sideways, Vector3.one);
            }
            var band = MeshObject("Band", head, kit.Band, kit.Tinted, Vector3.zero, sideways, Vector3.one);
            CardRushDraw.Tint(band.GetComponent<Renderer>(), block, seat, 1f);
            //  금속 하이라이트: 위쪽 앞으로 길게 한 줄 + 짧은 점 하나(빛을 받지 않는 흰색).
            var shine = MeshObject("Shine", head, kit.ShineMesh, kit.Shine, new Vector3(-0.03f, 0.105f, 0.098f), Quaternion.Euler(43f, 0f, 0f), new Vector3(0.24f, 0.018f, 0.04f));
            MeshObject("Shine2", head, kit.ShineMesh, kit.Shine, new Vector3(0.12f, 0.11f, 0.094f), Quaternion.Euler(43f, 0f, 0f), new Vector3(0.035f, 0.016f, 0.03f));
            ShadowsOn(root.gameObject, true, false);
            shine.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new HammerParts { Root = root, Scale = scale, Head = head, Barrel = barrel.GetComponent<Renderer>() };
        }

        /// <summary>망치들이 같이 쓰는 재질·메시. 내 색 부분(감개·띠)은 <see cref="Tinted"/>를 몸마다 칠한다. 쇠머리(<see cref="Iron"/>)는 열기를 칠하는 따로 재질.</summary>
        public sealed class HammerKit
        {
            public Material Wood, Iron, Cap, Tinted, Shine;
            public Mesh Handle, Knob, Grip, Collar, Barrel, Cap_, Band, ShineMesh;
            public Texture2D WoodTex, IronTex;

            public static HammerKit Create()
            {
                var k = new HammerKit
                {
                    WoodTex = WoodGrainTexture(),
                    IronTex = BrushedIronTexture(),
                    Handle = CylinderMesh(0.035f, 0.0425f, BrickWallHammerPose.HandleLength, 12),
                    Knob = RevolveMesh(new[] { V(0f, -0.04f), V(0.03f, -0.037f), V(0.05f, -0.022f), V(0.055f, 0f), V(0.05f, 0.02f), V(0.04f, 0.03f) }, 14, "BrickWall_HammerKnob"),
                    Grip = GripMesh(),
                    Collar = RevolveMesh(RoundedBand(0.034f, 0.052f, 0.06f, 0.012f), 16, "BrickWall_HammerCollar"),
                    Barrel = RevolveMesh(BarrelProfile(), 24, "BrickWall_HammerBarrel"),
                    Cap_ = RevolveMesh(RoundedDisc(CapRadius, CapThick, 0.018f), 24, "BrickWall_HammerCap"),
                    Band = RevolveMesh(RoundedBand(BarrelRadius - 0.01f, BarrelRadius + 0.009f, 0.075f, 0.012f), 24, "BrickWall_HammerBand"),
                    ShineMesh = SphereMesh(0.5f, 10, 6),
                };
                k.Wood = Toon("BrickWall_Handle", HandleWood, k.WoodTex);
                k.Iron = Toon("BrickWall_HammerIron", HammerIron, k.IronTex);
                Rim(k.Iron, new Color(0.9f, 0.95f, 1f), 0.55f, 2.2f);
                k.Cap = CardRushDraw.Opaque("BrickWall_HammerCap", HammerCap);
                Rim(k.Cap, Color.white, 0.4f, 2.5f);
                k.Tinted = CardRushDraw.Opaque("BrickWall_HammerTint", Color.white);
                k.Shine = Unlit("BrickWall_HammerShine", Color.white);
                return k;
            }

            public void Destroy()
            {
                foreach (Object o in new Object[] { Wood, Iron, Cap, Tinted, Shine, Handle, Knob, Grip, Collar, Barrel, Cap_, Band, ShineMesh, WoodTex, IronTex }) Kill(o);
            }
        }

        private static Vector2 V(float r, float y) => new Vector2(r, y);

        //  통: 가운데가 살짝 부푼 원통, 양끝 모서리를 둥글리고 끝면은 닫는다(축은 y, 단면은 (반지름, 높이)).
        private static Vector2[] BarrelProfile()
        {
            const float round = 0.04f, bulge = 0.006f;
            var pts = new List<Vector2> { V(0f, -BarrelHalf) };
            for (int k = 0; k <= 4; k++)
            {
                float a = k * Mathf.PI * 0.5f / 4f;
                pts.Add(V(BarrelRadius - round + Mathf.Sin(a) * round, -BarrelHalf + round - Mathf.Cos(a) * round));
            }
            for (int k = 1; k < 6; k++)
            {
                float y = -BarrelHalf + round + (2f * (BarrelHalf - round)) * k / 6f;
                pts.Add(V(BarrelRadius + bulge * Mathf.Cos(y / BarrelHalf * Mathf.PI * 0.5f), y));
            }
            for (int k = 0; k <= 4; k++)
            {
                float a = k * Mathf.PI * 0.5f / 4f;
                pts.Add(V(BarrelRadius - round + Mathf.Cos(a) * round, BarrelHalf - round + Mathf.Sin(a) * round));
            }
            pts.Add(V(0f, BarrelHalf));
            return pts.ToArray();
        }

        //  닫힌 원판(두께 <paramref name="thick"/>), 둘레 모서리를 둥글린다.
        private static Vector2[] RoundedDisc(float radius, float thick, float round)
        {
            float h = thick * 0.5f;
            var pts = new List<Vector2> { V(0f, -h) };
            for (int k = 0; k <= 3; k++)
            {
                float a = k * Mathf.PI * 0.5f / 3f;
                pts.Add(V(radius - round + Mathf.Sin(a) * round, -h + round - Mathf.Cos(a) * round));
            }
            for (int k = 0; k <= 3; k++)
            {
                float a = k * Mathf.PI * 0.5f / 3f;
                pts.Add(V(radius - round + Mathf.Cos(a) * round, h - round + Mathf.Sin(a) * round));
            }
            pts.Add(V(0f, h));
            return pts.ToArray();
        }

        //  가운데가 빈 고리 띠(안 반지름 → 바깥 반지름, 높이 <paramref name="height"/>), 바깥 모서리를 둥글린다.
        private static Vector2[] RoundedBand(float inner, float outer, float height, float round)
        {
            float h = height * 0.5f;
            var pts = new List<Vector2> { V(inner, -h) };
            for (int k = 0; k <= 3; k++)
            {
                float a = k * Mathf.PI * 0.5f / 3f;
                pts.Add(V(outer - round + Mathf.Sin(a) * round, -h + round - Mathf.Cos(a) * round));
            }
            for (int k = 0; k <= 3; k++)
            {
                float a = k * Mathf.PI * 0.5f / 3f;
                pts.Add(V(outer - round + Mathf.Cos(a) * round, h - round + Mathf.Sin(a) * round));
            }
            pts.Add(V(inner, h));
            return pts.ToArray();
        }

        //  손잡이 감김 띠: 자루 아래쪽에 살짝 기울인 고리 다섯을 엇갈려 감는다(한 메시 — 몸마다 색 하나로 칠한다).
        private static Mesh GripMesh()
        {
            var b = new Builder();
            var prof = RoundedBand(0.03f, 0.05f, 0.048f, 0.014f);
            for (int i = 0; i < 5; i++)
            {
                float y = 0.04f + i * 0.044f;
                var m = Matrix4x4.TRS(new Vector3(0f, y, 0f), Quaternion.Euler(i % 2 == 0 ? 9f : -9f, i * 37f, 0f), Vector3.one);
                AddRevolve(b, m, prof, 14);
            }
            return b.Build("BrickWall_HammerGrip");
        }

        /// <summary>(반지름, 높이) 단면을 y축으로 돌린 매끈한 메시(법선은 단면 이웃 둘의 평균). 끝이 반지름 0이면 닫힌다.</summary>
        public static Mesh RevolveMesh(Vector2[] profile, int segments, string name)
        {
            var b = new Builder();
            AddRevolve(b, Matrix4x4.identity, profile, segments);
            return b.Build(name);
        }

        private static void AddRevolve(Builder b, Matrix4x4 m, Vector2[] prof, int seg)
        {
            int count = prof.Length;
            var n2 = new Vector2[count];
            var along = new float[count];
            for (int k = 0; k < count; k++)
            {
                var acc = Vector2.zero;
                if (k > 0) acc += Outward(prof[k] - prof[k - 1]);
                if (k < count - 1) acc += Outward(prof[k + 1] - prof[k]);
                n2[k] = acc.normalized;
                along[k] = k == 0 ? 0f : along[k - 1] + Vector2.Distance(prof[k], prof[k - 1]);
            }
            float total = Mathf.Max(1e-5f, along[count - 1]);
            int start = b.Count;
            for (int k = 0; k < count; k++)
            {
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    var p = dir * prof[k].x + Vector3.up * prof[k].y;
                    var n = dir * n2[k].x + Vector3.up * n2[k].y;
                    b.Vertex(m.MultiplyPoint3x4(p), m.MultiplyVector(n).normalized, new Vector2(i / (float)seg, along[k] / total));
                }
            }
            for (int k = 0; k < count - 1; k++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a0 = start + k * (seg + 1) + i, a1 = a0 + seg + 1;
                    var facing = (b.Normal(a0) + b.Normal(a0 + 1) + b.Normal(a1) + b.Normal(a1 + 1));
                    if (prof[k].x > 1e-5f) b.Tri(a0, a0 + 1, a1 + 1, facing);
                    if (prof[k + 1].x > 1e-5f) b.Tri(a0, a1 + 1, a1, facing);
                }
            }
        }

        //  단면을 따라 위로 갈 때 바깥(반지름이 느는 쪽)을 보는 법선.
        private static Vector2 Outward(Vector2 d) => new Vector2(d.y, -d.x).normalized;

        /// <summary>매끈한 공(지름 <paramref name="radius"/>×2).</summary>
        public static Mesh SphereMesh(float radius, int lon, int lat)
        {
            var b = new Builder();
            AddSphere(b, Matrix4x4.identity, radius, lon, lat);
            return b.Build("BrickWall_Sphere");
        }

        // ---------------------------------------------------------------- 파편

        /// <summary>깎인 다면체 종류 수.</summary>
        public const int ChunkVariants = 4, ShardVariants = 3;

        /// <summary>
        /// 깨진 돌 조각(반지름 1 안): 조금 울퉁불퉁한 공을 평면 몇 장으로 잘라 내고 면마다 꺾어 칠한다(각진 돌).
        /// <paramref name="variant"/>마다 모양이 다르고, 같은 번호면 같은 모양.
        /// </summary>
        public static Mesh ChunkMesh(int variant)
        {
            var rng = new Rng(101 + variant * 17);
            var verts = new List<Vector3>();
            var tris = new List<int>();
            Icosphere(verts, tris);
            for (int i = 0; i < verts.Count; i++) verts[i] *= 0.86f + rng.Next() * 0.14f;
            int cuts = 4 + variant % 3;
            for (int c = 0; c < cuts; c++)
            {
                var n = new Vector3(rng.Next() - 0.5f, rng.Next() - 0.5f, rng.Next() - 0.5f);
                if (n.sqrMagnitude < 1e-4f) n = Vector3.up;
                n.Normalize();
                float d = 0.42f + rng.Next() * 0.3f;
                for (int i = 0; i < verts.Count; i++)
                {
                    float o = Vector3.Dot(verts[i], n) - d;
                    if (o > 0f) verts[i] -= n * o;
                }
            }
            var b = new Builder();
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 a = verts[tris[t]], c = verts[tris[t + 1]], e = verts[tris[t + 2]];
                var fn = Vector3.Cross(c - a, e - a);
                if (fn.sqrMagnitude < 1e-10f) continue;
                fn.Normalize();
                if (Vector3.Dot(fn, a + c + e) < 0f) fn = -fn;
                b.Tri(b.Vertex(a, fn, Vector2.zero), b.Vertex(c, fn, Vector2.right), b.Vertex(e, fn, Vector2.up), fn);
            }
            return b.Build("BrickWall_Chunk" + variant);
        }

        //  한 번 나눈 정이십면체(정점 42, 삼각형 80), 반지름 1.
        private static void Icosphere(List<Vector3> v, List<int> t)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var basePts = new[]
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            foreach (var p in basePts) v.Add(p.normalized);
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var mids = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mids.TryGetValue(key, out int m)) return m;
                v.Add(((v[a] + v[b]) * 0.5f).normalized);
                mids[key] = v.Count - 1;
                return v.Count - 1;
            }
            for (int i = 0; i < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                t.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
        }

        /// <summary>
        /// 얼굴판 조각: 들쭉날쭉한 다각형 판(가로세로 1 안, 두께 1 — 크기로 얇게 쓴다). 위아래 판은 평평, 옆은 꺾어 칠한다.
        /// </summary>
        public static Mesh ShardMesh(int variant)
        {
            var rng = new Rng(301 + variant * 29);
            int sides = 5 + variant % 2;
            var ring = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i + (rng.Next() - 0.5f) * 0.5f) / sides * Mathf.PI * 2f;
                float r = 0.32f + rng.Next() * 0.18f;
                ring[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }
            var b = new Builder();
            foreach (float z in new[] { -0.5f, 0.5f })
            {
                var n = new Vector3(0f, 0f, z);
                int c = b.Vertex(new Vector3(0f, 0f, z), n.normalized, new Vector2(0.5f, 0.5f));
                for (int i = 0; i < sides; i++)
                {
                    var p0 = ring[i];
                    var p1 = ring[(i + 1) % sides];
                    int s0 = b.Vertex(new Vector3(p0.x, p0.y, z), n.normalized, p0 + Vector2.one * 0.5f);
                    int s1 = b.Vertex(new Vector3(p1.x, p1.y, z), n.normalized, p1 + Vector2.one * 0.5f);
                    b.Tri(c, s0, s1, n);
                }
            }
            for (int i = 0; i < sides; i++)
            {
                var p0 = ring[i];
                var p1 = ring[(i + 1) % sides];
                var e = p1 - p0;
                var n = new Vector3(e.y, -e.x, 0f).normalized;
                if (Vector2.Dot(new Vector2(n.x, n.y), p0 + p1) < 0f) n = -n;
                int s = b.Vertex(new Vector3(p0.x, p0.y, -0.5f), n, Vector2.zero);
                b.Vertex(new Vector3(p1.x, p1.y, -0.5f), n, Vector2.right);
                b.Vertex(new Vector3(p1.x, p1.y, 0.5f), n, Vector2.one);
                b.Vertex(new Vector3(p0.x, p0.y, 0.5f), n, Vector2.up);
                b.Quad(s, s + 1, s + 2, s + 3, n);
            }
            return b.Build("BrickWall_Shard" + variant);
        }

        // ---------------------------------------------------------------- 텍스처

        /// <summary>얼룩 점 텍스처(흰 바탕 — 재질 색과 곱해진다). 같은 <paramref name="seed"/>면 같은 그림.</summary>
        public static Texture2D SpeckleTexture(Color[] dots, int seed, int size = 128)
            => Texture(SpecklePixels(dots, seed, size), size, size, "BrickWall_Speckle", TextureWrapMode.Repeat);

        private static Color[] SpecklePixels(Color[] dots, int seed, int size)
        {
            var px = Canvas(size, size, Color.white);
            var rng = new Rng(seed);
            for (int i = 0; i < 260; i++)
            {
                var c = dots[i % dots.Length];
                c.a = 0.25f + rng.Next() * 0.35f;
                Disc(px, size, size, rng.Next() * size, rng.Next() * size, 0.8f + rng.Next() * 2.2f, c, true);
            }
            return px;
        }

        /// <summary>
        /// 벽돌 돌 무늬: 얼룩 점에 울퉁불퉁한 음영(<see cref="StoneNormalMap"/>의 법선으로 왼쪽 위 빛을 받은 밝기)과 패인 곳 어둠을 구워 넣는다.
        /// 툰 셰이더가 노멀맵을 읽지 않아서 음영을 텍스처에 굽는다 — 셰이더가 노멀맵을 받으면 <see cref="Toon"/>이 그 자리에도 넣는다.
        /// </summary>
        public static Texture2D StoneSpeckle()
        {
            const int size = 128;
            var px = SpecklePixels(new[] { Hex("#9c8466"), Hex("#7a6650"), Hex("#fff7e8") }, 11, size);
            var height = StoneHeight(size, 11);
            var normals = NormalsFromHeight(height, size, StoneBump);
            var light = new Vector3(-0.45f, 0.55f, 0.7f).normalized;
            float flat = light.z;
            for (int i = 0; i < px.Length; i++)
            {
                float shade = Mathf.Clamp(1f + (Vector3.Dot(normals[i], light) - flat) * 0.9f, 0.78f, 1.12f);
                shade *= Mathf.Lerp(0.9f, 1f, Mathf.Clamp01(height[i] * 1.6f));
                var c = px[i];
                px[i] = new Color(Mathf.Clamp01(c.r * shade), Mathf.Clamp01(c.g * shade), Mathf.Clamp01(c.b * shade), 1f);
            }
            return Texture(px, size, size, "BrickWall_StoneBumped", TextureWrapMode.Repeat);
        }

        /// <summary>돌 노멀맵의 울퉁불퉁 세기.</summary>
        public const float StoneBump = 3.2f;

        /// <summary>
        /// 돌 표면 노멀맵(탄젠트 공간, 0~1로 담은 법선 — 선형 텍스처). 이음매 없이 반복된다. 같은 높이 지도에서 <see cref="StoneSpeckle"/>의 음영을 굽는다.
        /// </summary>
        public static Texture2D StoneNormalMap(int size = 128)
        {
            var normals = NormalsFromHeight(StoneHeight(size, 11), size, StoneBump);
            var px = new Color[normals.Length];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(normals[i].x * 0.5f + 0.5f, normals[i].y * 0.5f + 0.5f, normals[i].z * 0.5f + 0.5f, 1f);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "BrickWall_StoneNormal", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }

        //  돌 높이(0~1): 반복되는 값 잡음 세 겹 + 작게 패인 자국. 가장자리가 반대편과 이어진다(반복 텍스처).
        private static float[] StoneHeight(int size, int seed)
        {
            var h = new float[size * size];
            var rng = new Rng(seed * 7 + 3);
            foreach (var (cells, amp) in new[] { (4, 0.5f), (9, 0.3f), (22, 0.2f) })
            {
                var grid = new float[cells * cells];
                for (int i = 0; i < grid.Length; i++) grid[i] = rng.Next();
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float fx = x / (float)size * cells, fy = y / (float)size * cells;
                        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                        float tx = Smooth(fx - x0), ty = Smooth(fy - y0);
                        float a = grid[(y0 % cells) * cells + x0 % cells], b = grid[(y0 % cells) * cells + (x0 + 1) % cells];
                        float c = grid[((y0 + 1) % cells) * cells + x0 % cells], d = grid[((y0 + 1) % cells) * cells + (x0 + 1) % cells];
                        h[y * size + x] += amp * Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
                    }
                }
            }
            for (int k = 0; k < 26; k++)
            {
                float cx = rng.Next() * size, cy = rng.Next() * size, r = 1.5f + rng.Next() * 3.5f;
                for (int y = Mathf.FloorToInt(cy - r); y <= Mathf.CeilToInt(cy + r); y++)
                {
                    for (int x = Mathf.FloorToInt(cx - r); x <= Mathf.CeilToInt(cx + r); x++)
                    {
                        float dd = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / r;
                        if (dd >= 1f) continue;
                        int i = ((y % size + size) % size) * size + (x % size + size) % size;
                        h[i] -= 0.25f * (1f - dd * dd);
                    }
                }
            }
            return h;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        //  높이의 기울기로 법선(이웃은 반대편으로 감아 읽는다).
        private static Vector3[] NormalsFromHeight(float[] h, int size, float strength)
        {
            var n = new Vector3[h.Length];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float l = h[y * size + (x + size - 1) % size], r = h[y * size + (x + 1) % size];
                    float d = h[((y + size - 1) % size) * size + x], u = h[((y + 1) % size) * size + x];
                    n[y * size + x] = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                }
            }
            return n;
        }

        /// <summary>나무 결: 자루를 따라 흐르는 결(텍스처 세로) + 옹이 하나. 흰 바탕이 아니라 나무 밝기 차이만 — 재질 색과 곱해진다.</summary>
        public static Texture2D WoodGrainTexture()
        {
            const int w = 64, h = 128;
            var px = Canvas(w, h, Color.white);
            var rng = new Rng(41);
            for (int k = 0; k < 14; k++)
            {
                float x0 = rng.Next() * w, amp = 1f + rng.Next() * 2.5f, freq = 1f + rng.Next() * 2f, width = 0.6f + rng.Next() * 1.1f;
                var c = new Color(0.55f, 0.36f, 0.2f, 0.25f + rng.Next() * 0.25f);
                for (int y = 0; y < h; y++)
                {
                    float x = x0 + Mathf.Sin(y / (float)h * Mathf.PI * 2f * freq) * amp;
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        float px0 = Mathf.Floor(x) + dx;
                        float dist = Mathf.Abs(px0 + 0.5f - x);
                        if (dist > width) continue;
                        var cc = c;
                        cc.a *= 1f - dist / width;
                        Blend(px, w, h, ((int)px0 % w + w) % w, y, cc);
                    }
                }
            }
            Disc(px, w, h, w * 0.3f, h * 0.62f, 3.2f, new Color(0.45f, 0.28f, 0.14f, 0.5f), true);
            Annulus(px, w, h, w * 0.3f, h * 0.62f, 3.8f, 5f, new Color(0.55f, 0.36f, 0.2f, 0.3f));
            return Texture(px, w, h, "BrickWall_WoodGrain", TextureWrapMode.Repeat);
        }

        /// <summary>쇠머리 결: 통의 길이 방향으로 가늘게 긁힌 밝기 차이(재질 색과 곱해진다).</summary>
        public static Texture2D BrushedIronTexture()
        {
            const int w = 128, h = 32;
            var px = Canvas(w, h, Color.white);
            var rng = new Rng(57);
            for (int x = 0; x < w; x++)
            {
                float v = 0.88f + rng.Next() * 0.12f;
                for (int y = 0; y < h; y++) px[y * w + x] = new Color(v, v, v, 1f);
            }
            return Texture(px, w, h, "BrickWall_BrushedIron", TextureWrapMode.Repeat);
        }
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
        public static Material Toon(string name, Color color, Texture2D map = null, Texture2D normalMap = null)
        {
            var m = CardRushDraw.Opaque(name, color);
            if (map != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", map);
            if (map != null) m.mainTexture = map;
            //  툰 셰이더엔 노멀맵 자리가 없다(음영은 텍스처에 구웠다). 툰이 없어 Lit으로 떨어졌을 때만 쓰인다.
            if (normalMap != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normalMap);
                m.EnableKeyword("_NORMALMAP");
            }
            return m;
        }

        /// <summary>툰 재질의 테두리 빛(뒤에서 비추는 듯한 가장자리 밝음). 빛 받는 쪽에만 생긴다.</summary>
        public static void Rim(Material m, Color color, float strength, float power = 3f)
        {
            if (m == null) return;
            if (m.HasProperty("_RimColor")) m.SetColor("_RimColor", color);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", strength);
            if (m.HasProperty("_RimPower")) m.SetFloat("_RimPower", power);
        }

        /// <summary>뒤쪽 테두리 빛(벽돌·받침대·망치) — 은은한 보랏빛.</summary>
        public static readonly Color RimLight = new Color(0.86f, 0.82f, 1f);

        /// <summary>
        /// <paramref name="root"/> 아래 렌더러들의 그림자 드리우기·받기. 실제로 그림자가 생기는지는 해(주 조명)가 정한다
        /// — 이 판 조명(<see cref="BrickWallStageLighting"/>)이 끄면 아무것도 안 생긴다.
        /// </summary>
        public static void ShadowsOn(GameObject root, bool cast, bool receive)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = cast ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = receive;
            }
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
            private readonly List<Color> col = new List<Color>();
            private bool painted;

            public int Count => v.Count;

            public Vector3 Position(int i) => v[i];

            public Vector3 Normal(int i) => n[i];

            /// <summary>이제부터 넣는 정점의 색. 툰 재질의 영역 색(<see cref="Region"/>)을 고를 때 쓴다.</summary>
            public Color Paint
            {
                get => paint;
                set
                {
                    paint = value;
                    painted = true;
                }
            }

            private Color paint = Color.white;

            public int Vertex(Vector3 position, Vector3 normal, Vector2 texcoord)
            {
                v.Add(position);
                n.Add(normal);
                uv.Add(texcoord);
                col.Add(paint);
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
                if (painted) mesh.SetColors(col);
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
