using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 표정 칸을 고른다. 몸 재질이 얼굴 그림(<c>_FaceMap</c>)까지 그리면(선수 몸) 그 재질의 칸만 바꾸고,
    /// 없으면(PolyOne 치비 등) 머리 앞에 곡면 얼굴 판을 붙이고 모델의 원래 눈 메시는 끈다.
    /// 판의 반지름·중심·방향은 머리 뼈 로컬 좌표 — 기본값은 <see cref="ChibiHeadFrame"/>(PolyOne 치비 관례)다.
    /// </summary>
    [ExecuteAlways]
    public class ChibiFace : MonoBehaviour
    {
        public ChibiExpression expression;

        /// <summary>반응할 일이 없을 때 짓는 표정. 룩의 얼굴 품목이 정한다(<see cref="ChibiDresser"/>).</summary>
        [System.NonSerialized] public ChibiExpression restExpression = ChibiExpression.Normal;

        public Material faceMaterial;
        public float radius = ChibiHeadFrame.Radius;
        public Vector3 center = ChibiHeadFrame.Center;
        public Vector3 facing = ChibiHeadFrame.Facing;
        public Vector3 up = ChibiHeadFrame.Up;
        [Range(20f, 170f)] public float yawSpan = 100f;
        [Range(20f, 140f)] public float pitchSpan = 80f;
        public string hiddenEyeMesh = "SM_Chibi_Eye";

        private const string FaceMapST = "_FaceMap_ST";
        private const string FaceEyesST = "_FaceEyes_ST";

        private GameObject plate;
        private Mesh mesh;
        private Material instance;
        private SkinnedMeshRenderer modelFace;
        private MaterialPropertyBlock block;
        private bool eyesClosed;

        private void OnEnable()
        {
            Build();
        }

        //  OnValidate 안에서 오브젝트를 만들거나 부모를 바꾸면 유니티가 경고를 쏟는다 — 다음 틱으로 미룬다.
        private void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled)
                {
                    Build();
                }
            };
#endif
        }

        private void Update()
        {
            if (UnityEngine.Application.isPlaying && modelFace != null) SetEyesClosed(ChibiBlink.EyesClosed(Time.time, GetInstanceID()));
        }

        /// <summary>깜박임 — 입은 두고 눈 칸만 감은 눈으로 바꾼다. 깜박이지 않는 표정(<see cref="ChibiBlink.CanBlink"/>)이면 그림은 그대로다.</summary>
        public void SetEyesClosed(bool closed)
        {
            if (eyesClosed == closed) return;
            eyesClosed = closed;
            if (modelFace != null && ChibiBlink.CanBlink(expression)) ApplyModelFace();
        }

        //  끌 때는 숨기기만 한다(비활성화 도중 지우면 유니티가 거절한다). 정리는 OnDestroy에서.
        private void OnDisable()
        {
            if (plate != null)
            {
                plate.GetComponent<MeshRenderer>().enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (plate != null) { DestroyImmediate(plate); }
            if (mesh != null) { DestroyImmediate(mesh); }
            if (instance != null) { DestroyImmediate(instance); }
        }

        /// <summary>
        /// 몸 메시 중 얼굴 그림(<c>_FaceMap</c>)을 그리는 렌더러. 없으면 null — 그때는 얼굴 판을 붙인다.
        /// 캐릭터 둘의 몸이 함께 들어 있으면 켜진 쪽이 먼저다(머리카락도 같은 셰이더라 <c>_UseFace</c>가 켜진 재질만 본다).
        /// </summary>
        public static SkinnedMeshRenderer ModelFaceRenderer(GameObject body)
        {
            if (body == null) return null;
            SkinnedMeshRenderer hidden = null;
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_FaceMap") || m.HasProperty("_UseFace") && m.GetFloat("_UseFace") < 0.5f) continue;
                    if (r.gameObject.activeSelf) return r;
                    hidden = hidden != null ? hidden : r;
                }
            }
            return hidden;
        }

        public void Build()
        {
            //  얼굴 판은 몸 뿌리에 붙고 애니메이터는 그 아래 Model에 있다(옛 몸은 뿌리에).
            var animator = GetComponentInParent<Animator>() ?? ChibiRig.AnimatorOf(gameObject);
            modelFace = ModelFaceRenderer(animator != null ? animator.gameObject : gameObject) ?? ModelFaceRenderer(gameObject);
            if (modelFace != null)
            {
                if (plate != null) { plate.GetComponent<MeshRenderer>().enabled = false; }
                ApplyModelFace();
                return;
            }
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null || faceMaterial == null)
            {
                return;
            }
            foreach (var r in animator.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == hiddenEyeMesh) { r.enabled = false; }
            }
            if (plate == null)
            {
                var existing = head.Find("FacePlate");
                plate = existing != null ? existing.gameObject : new GameObject("FacePlate") { hideFlags = HideFlags.DontSave };
                if (plate.GetComponent<MeshFilter>() == null) { plate.AddComponent<MeshFilter>(); }
                if (plate.GetComponent<MeshRenderer>() == null) { plate.AddComponent<MeshRenderer>(); }
            }
            plate.transform.SetParent(head, false);
            plate.transform.localPosition = center;
            plate.transform.localRotation = Quaternion.LookRotation(facing.normalized, up.normalized);
            plate.transform.localScale = Vector3.one;
            if (mesh == null)
            {
                mesh = new Mesh { name = "FacePlate", hideFlags = HideFlags.DontSave };
            }
            FillPatch(mesh, radius, yawSpan * Mathf.Deg2Rad, pitchSpan * Mathf.Deg2Rad, 24, 18);
            plate.GetComponent<MeshFilter>().sharedMesh = mesh;
            if (instance == null) { instance = new Material(faceMaterial) { hideFlags = HideFlags.DontSave }; }
            Vector4 st = ChibiFaceAtlas.CellST(expression);
            instance.SetTextureScale("_FaceMap", new Vector2(st.x, st.y));
            instance.SetTextureOffset("_FaceMap", new Vector2(st.z, st.w));
            var renderer = plate.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = instance;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.enabled = true;
        }

        /// <summary>판을 다시 만들지 않고 표정 칸만 바꾼다 — 리액션이 매 프레임 불러도 싸다.</summary>
        public void SetExpression(ChibiExpression next)
        {
            if (expression == next && (instance != null || modelFace != null))
            {
                return;
            }
            expression = next;
            if (modelFace != null)
            {
                ApplyModelFace();
                return;
            }
            if (instance == null)
            {
                Build();
                return;
            }
            Vector4 st = ChibiFaceAtlas.CellST(expression);
            instance.SetTextureScale("_FaceMap", new Vector2(st.x, st.y));
            instance.SetTextureOffset("_FaceMap", new Vector2(st.z, st.w));
        }

        //  재질은 여러 몸이 같이 쓰는 에셋이라 고치지 않는다 — 렌더러 블록에 칸만 넣는다(옷 색 값은 그대로 둔다).
        //  약속: 몸 렌더러의 블록은 얼굴 칸·옷 색(ChibiOutfit)·위험도 빛(KnockbackDamageLabel)·회색(LobbyPlayer)이 함께 쓴다.
        //  누구든 GetPropertyBlock → 값 하나 → SetPropertyBlock으로만 고친다. 새 블록으로 덮거나 null을 넣으면 칸이 지워지는데,
        //  같은 표정 요청은 다시 쓰지 않으므로(SetExpression의 빠른 귀환) 얼굴이 기본 칸(보통)으로 굳는다.
        private void ApplyModelFace()
        {
            block ??= new MaterialPropertyBlock();
            modelFace.GetPropertyBlock(block);
            var eyes = eyesClosed && ChibiBlink.CanBlink(expression) ? ChibiExpression.Blink : expression;
            //  감은 눈 칸에는 보통 입이 함께 그려져 있다 — 보통 얼굴은 칸을 통째로 바꿔야 눈 아래 끝이 입 칸에서 비치지 않는다.
            var mouth = expression == ChibiExpression.Normal ? eyes : expression;
            block.SetVector(FaceMapST, ChibiFaceAtlas.CellST(mouth));
            block.SetVector(FaceEyesST, ChibiFaceAtlas.CellST(eyes));
            modelFace.SetPropertyBlock(block);
        }

        /// <summary>
        /// 게임 리액션용. 리액션 규칙은 "평소"를 Normal로 돌려주는데, 그대로 쓰면 룩의 표정이 첫 틱에 지워진다 —
        /// Normal이면 쉴 때 표정으로 바꿔 보인다.
        /// </summary>
        public void SetReaction(ChibiExpression reaction)
        {
            SetExpression(reaction == ChibiExpression.Normal ? restExpression : reaction);
        }

        //  구의 앞(+Z) 조각. UV는 조각 전체에 0~1로 편다.
        private static void FillPatch(Mesh mesh, float r, float yaw, float pitch, int nx, int ny)
        {
            var verts = new Vector3[(nx + 1) * (ny + 1)];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            for (int y = 0; y <= ny; y++)
            {
                for (int x = 0; x <= nx; x++)
                {
                    float u = x / (float)nx;
                    float v = y / (float)ny;
                    float a = (u - 0.5f) * yaw;
                    float b = (v - 0.5f) * pitch;
                    var n = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Cos(a) * Mathf.Cos(b));
                    int i = y * (nx + 1) + x;
                    verts[i] = n * r;
                    normals[i] = n;
                    uvs[i] = new Vector2(u, v);
                }
            }
            var tris = new int[nx * ny * 6];
            int t = 0;
            for (int y = 0; y < ny; y++)
            {
                for (int x = 0; x < nx; x++)
                {
                    int i = y * (nx + 1) + x;
                    tris[t++] = i; tris[t++] = i + 1; tris[t++] = i + nx + 1;
                    tris[t++] = i + 1; tris[t++] = i + nx + 2; tris[t++] = i + nx + 1;
                }
            }
            mesh.Clear();
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
        }
    }
}
