using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 장독 와장창 경기장의 모양 — 코드로 만드는 메시·텍스처·재질(웹 시안 v5를 유니티 크기로 옮긴 것). 에셋 파일을 늘리지 않으려고 전부 실행 중에 만든다.
    /// 시안은 유니티보다 두 배 크다. 그래서 시안 수치는 대부분 반으로 옮겼다.
    /// 만든 것은 부른 쪽이 갖고 지운다(<see cref="Kill"/>).
    /// </summary>
    public static class BrickWallLook
    {
        // ---------------------------------------------------------------- 메시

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

        // ---------------------------------------------------------------- 텍스처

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

        /// <summary>뒤쪽 테두리 빛(받침대·관중석) — 은은한 보랏빛.</summary>
        public static readonly Color RimLight = new Color(0.86f, 0.82f, 1f);

        /// <summary>
        /// <paramref name="root"/> 아래 렌더러들의 그림자 드리우기·받기. 실제로 그림자가 생기는지는 해(주 조명)가 정한다
        /// — 이 판 조명(<see cref="BrickWallStageLighting"/>)은 연출 켬일 때 해의 그림자를 켠다.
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

        /// <summary>메시의 서브메시마다 같은 재질을 건다(FBX 메시는 서브메시가 여럿이라 재질 하나만 걸면 첫 면만 보인다).</summary>
        public static void SetMaterial(Renderer r, Mesh mesh, Material material)
        {
            int n = mesh != null ? mesh.subMeshCount : 1;
            if (n <= 1)
            {
                r.sharedMaterial = material;
                return;
            }
            var all = new Material[n];
            for (int i = 0; i < n; i++) all[i] = material;
            r.sharedMaterials = all;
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
    }
}
