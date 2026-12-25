using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 맵 장식을 코드로 짓는 도구. 에셋 파일 없이 기본 도형과 몇 가지 메시(원뿔대·도넛·고리·평면)로 만든다.
    /// 재질은 색마다 하나씩 만들어 돌려 쓰고, <see cref="Dispose"/>에서 한꺼번에 지운다.
    /// </summary>
    public sealed class KnockbackShapes : System.IDisposable
    {
        private readonly Dictionary<(int kind, Color32 color), Material> materials = new Dictionary<(int, Color32), Material>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();

        private const int LitKind = 0, UnlitKind = 1, ClearKind = 2, OutlineKind = 3;

        /// <summary>빛을 받는 불투명 재질.</summary>
        public Material Lit(Color c) => Get(LitKind, c);
        /// <summary>빛과 상관없이 그 색 그대로(불꽃·네온·빛줄).</summary>
        public Material Unlit(Color c) => Get(UnlitKind, c);
        /// <summary>반투명(알파는 색의 a).</summary>
        public Material Clear(Color c) => Get(ClearKind, c);

        /// <summary>겉테두리 — 조금 더 큰 도형의 안쪽 면만 그려, 앞에 놓인 도형 둘레로만 보인다.</summary>
        public Material Outline(Color c) => Get(OutlineKind, c);

        /// <summary>색을 따로 바꿀 재질(빛 무시). 돌려 쓰지 않고, Dispose 때 같이 지운다.</summary>
        public Material Fresh(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = c };
            owned.Add(m);
            return m;
        }

        /// <summary>알파를 따로 바꿀 반투명 재질. 돌려 쓰지 않는다.</summary>
        public Material FreshClear(Color c)
        {
            var m = KnockbackAimIndicatorView.CreateTransparentMaterial();
            m.color = c;
            owned.Add(m);
            return m;
        }

        private readonly List<Material> owned = new List<Material>();

        private Material Get(int kind, Color c)
        {
            var key = (kind, (Color32)c);
            if (materials.TryGetValue(key, out var m)) return m;
            m = kind == LitKind ? new Material(Shader.Find("Universal Render Pipeline/Lit"))
                : kind == UnlitKind || kind == OutlineKind ? new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                : KnockbackAimIndicatorView.CreateTransparentMaterial();
            m.color = c;
            if (kind == LitKind) m.SetFloat("_Smoothness", 0.25f);
            if (kind == OutlineKind) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Front);
            materials[key] = m;
            return m;
        }

        /// <summary>기본 도형 하나를 부모 아래에 둔다(콜라이더 없음, 그림자 없음).</summary>
        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material material,
                                      Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(type);
            // 바로 지운다 — 지연 삭제면 이번 프레임 틱의 충돌 질의(이동 sweep·범위 질의)가 장식에 걸릴 수 있다.
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>메시 하나를 부모 아래에 둔다.</summary>
        public static GameObject Piece(Mesh mesh, Transform parent, Vector3 localPos, Vector3 scale, Material material,
                                       Quaternion? rotation = null, string name = "Piece")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>원뿔대(아래 반지름 rBottom, 위 rTop, 높이 1, 바닥이 y=0). rTop 0이면 원뿔. 옆면 바깥을 본다.</summary>
        public Mesh Frustum(float rBottom, float rTop, int segments, bool insideOut = false)
        {
            string key = $"f{rBottom}:{rTop}:{segments}:{insideOut}";
            if (meshCache.TryGetValue(key, out var cached)) return cached;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * rBottom);
                v.Add(dir * rTop + Vector3.up);
            }
            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                if (insideOut) t.AddRange(new[] { b0, t0, b1, b1, t0, t1 });
                else t.AddRange(new[] { b0, b1, t0, b1, t1, t0 });
            }
            if (!insideOut)
            {
                int top = v.Count;
                v.Add(Vector3.up);
                int bottom = v.Count;
                v.Add(Vector3.zero);
                for (int i = 0; i < segments; i++)
                {
                    if (rTop > 0f) t.AddRange(new[] { top, i * 2 + 3, i * 2 + 1 });
                    t.AddRange(new[] { bottom, i * 2, i * 2 + 2 });
                }
            }
            return Keep(key, v, t);
        }

        /// <summary>눕힌 도넛(xz 평면, 큰 반지름 1). tube = 굵기 반지름(큰 반지름 대비).</summary>
        public Mesh Torus(float tube, int segments = 32, int sides = 8)
        {
            string key = $"t{tube}:{segments}:{sides}";
            if (meshCache.TryGetValue(key, out var cached)) return cached;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int j = 0; j <= sides; j++)
                {
                    float b = j * Mathf.PI * 2f / sides;
                    v.Add(dir * (1f + Mathf.Cos(b) * tube) + Vector3.up * (Mathf.Sin(b) * tube));
                }
            }
            int row = sides + 1;
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < sides; j++)
            {
                int a0 = i * row + j, a1 = a0 + 1, b0 = a0 + row, b1 = b0 + 1;
                t.AddRange(new[] { a0, a1, b0, b0, a1, b1 });
            }
            return Keep(key, v, t);
        }

        /// <summary>바닥에 까는 납작한 고리(+y를 본다). inner는 바깥 반지름 1 대비 안쪽 반지름.</summary>
        public Mesh FlatRing(float inner, int segments = 96)
        {
            string key = $"r{inner}:{segments}";
            if (meshCache.TryGetValue(key, out var cached)) return cached;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * inner);
                v.Add(dir);
            }
            for (int i = 0; i < segments; i++)
            {
                int i0 = i * 2, o0 = i0 + 1, i1 = i0 + 2, o1 = i0 + 3;
                t.AddRange(new[] { i0, i1, o0, o0, i1, o1 });
            }
            return Keep(key, v, t);
        }

        /// <summary>위쪽 반구(반지름 1, 평평한 면이 y=0, 바닥 뚜껑 포함). 아래 반구는 x축으로 180° 돌려 쓴다.</summary>
        public Mesh Dome(int segments = 24, int rings = 8)
        {
            string key = $"d{segments}:{rings}";
            if (meshCache.TryGetValue(key, out var cached)) return cached;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float phi = r * Mathf.PI * 0.5f / rings;   // 0 = 적도, 90° = 꼭대기
                for (int i = 0; i <= segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments;
                    v.Add(new Vector3(Mathf.Cos(a) * Mathf.Cos(phi), Mathf.Sin(phi), Mathf.Sin(a) * Mathf.Cos(phi)));
                }
            }
            int row = segments + 1;
            for (int r = 0; r < rings; r++)
            for (int i = 0; i < segments; i++)
            {
                int a0 = r * row + i, a1 = a0 + 1, b0 = a0 + row, b1 = b0 + 1;
                t.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
            int center = v.Count;
            v.Add(Vector3.zero);
            for (int i = 0; i < segments; i++) t.AddRange(new[] { center, i, i + 1 });
            return Keep(key, v, t);
        }

        /// <summary>별 모양 판(꼭짓점 5, 두께 1, 바닥 y=0).</summary>
        public Mesh Star(float innerRatio = 0.45f)
        {
            string key = $"s{innerRatio}";
            if (meshCache.TryGetValue(key, out var cached)) return cached;
            var v = new List<Vector3>();
            var t = new List<int>();
            const int points = 10;
            for (int layer = 0; layer < 2; layer++)
            {
                v.Add(new Vector3(0f, layer, 0f));
                for (int i = 0; i < points; i++)
                {
                    float a = Mathf.PI * 0.5f + i * Mathf.PI * 2f / points;
                    float r = (i & 1) == 0 ? 1f : innerRatio;
                    v.Add(new Vector3(Mathf.Cos(a) * r, layer, Mathf.Sin(a) * r));
                }
            }
            int n = points + 1;
            for (int i = 0; i < points; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % points;
                t.AddRange(new[] { 0, a, b });                 // 아래
                t.AddRange(new[] { n, n + b, n + a });         // 위
                t.AddRange(new[] { a, n + a, b, b, n + a, n + b });   // 옆
            }
            return Keep(key, v, t);
        }

        private Mesh Keep(string key, List<Vector3> v, List<int> t)
        {
            var mesh = new Mesh { name = key };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            meshCache[key] = mesh;
            return mesh;
        }

        public void Dispose()
        {
            foreach (var m in materials.Values) Kill(m);
            foreach (var m in meshes) Kill(m);
            foreach (var m in owned) Kill(m);
            owned.Clear();
            materials.Clear();
            meshes.Clear();
            meshCache.Clear();
        }

        //  편집 모드(EditMode 시험)에선 Destroy가 오류를 낸다.
        private static void Kill(Object o)
        {
            if (o == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
