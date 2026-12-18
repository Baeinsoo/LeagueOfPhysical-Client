using System;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 새 표시(spec §2): 머리 위 노란 아래 화살표 하나(짙은 테두리, 위아래로 2 px 흔들림). 여러 새 사이에서
    /// 내 새를 한눈에 찾게 한다(intent 성공 판정 2).
    /// <para>몸 뒤 흰 원판은 12-10에 뺐다 — 기수를 태운 뒤 모양이 원이 아니라 어색했고, 업계도 "나만 보이는 머리 위
    /// 화살표"(브롤할라)로 푼다. 짙은 테두리는 하늘·나무 벽 어느 배경에서도 화살표가 읽히게 한다.</para>
    /// <para>표시를 내 새 그림의 <b>자식</b>으로 단다. 이 진입점(LateTick)은 보간기 LateUpdate보다 먼저 돌아서, 월드 좌표만
    /// 찍으면 그 프레임에 보간기가 새를 옮긴 만큼(11 m/s면 ~7 cm) 표시가 뒤처진다. 자식이면 같이 움직인다.</para>
    /// <para>수치는 시제품(30 px/m)의 픽셀 값을 m로 옮긴 것: 화살표 14×10 px → 0.47×0.33 m,
    /// 몸 위 8 px → 0.27 m, 흔들림 2 px → 0.067 m, 각속도 6.</para>
    /// </summary>
    public class FlappyMyBirdMarker : ILateTickable, IDisposable
    {
        //  기수 머리 둘레를 도는 기절 별 바로 위(별 꼭대기에서 약 0.1 m — 별 꼭대기는 공 중심 + 약 0.85 m).
        internal const float ArrowGap = 0.57f;
        internal const float ArrowWidth = 0.47f;
        internal const float ArrowHeight = 0.33f;
        internal const float BobAmplitude = 0.067f;
        internal const float BobSpeed = 6f;
        //  화살표는 몸보다 카메라 쪽으로 살짝 — 날개 끝에 가려지지 않게.
        private const float ArrowFrontZ = -0.1f;

        private static readonly Color32 ArrowColor = new Color32(0xff, 0xd2, 0x57, 0xff);
        private static readonly Color32 ArrowEdgeColor = new Color32(0x2a, 0x21, 0x18, 0xff);

        private readonly ActorRegistry actorRegistry;
        private readonly IGameDataStore gameDataStore;
        private readonly FlappyConfig config;

        private GameObject root;
        private SpriteRenderer arrow;
        private Sprite triangle;
        private float time;

        internal Transform Arrow => arrow != null ? arrow.transform : null;
        internal bool Visible => root != null && root.activeSelf;

        public FlappyMyBirdMarker(ActorRegistry actorRegistry, IGameDataStore gameDataStore, FlappyConfig config)
        {
            this.actorRegistry = actorRegistry;
            this.gameDataStore = gameDataStore;
            this.config = config;
        }

        public void LateTick() => LateTick(Time.deltaTime);

        internal void LateTick(float deltaTime)
        {
            time += deltaTime;
            //  판 시작 직후엔 내 id가 비어 있다 — 사전에 null 키를 넣으면 터진다.
            string id = gameDataStore.userEntityId;
            var visual = string.IsNullOrEmpty(id) ? null : actorRegistry.Get(id)?.visualGameObject;
            if (visual == null)
            {
                //  잡혔거나 아직 그림이 안 붙었다. 그림의 자식이었다면 그림과 함께 이미 사라졌다(root == null).
                if (root != null)
                {
                    root.SetActive(false);
                }
                return;
            }

            EnsureRoot();
            if (root.transform.parent != visual.transform)
            {
                root.transform.SetParent(visual.transform, false);
            }
            root.SetActive(true);

            //  월드 기준으로 찍는다(그림이 돌아도 화살표는 아래를 가리키게).
            //  찍은 뒤 보간기가 그림을 옮기면 자식이라 같이 옮겨진다.
            Vector3 center = visual.transform.position + Vector3.up * config.BodyRadius;
            root.transform.SetPositionAndRotation(center, Quaternion.identity);
            float bob = Mathf.Sin(time * BobSpeed) * BobAmplitude;
            //  별과 같이, 걸터앉은 기수(대체 새)면 머리가 높은 만큼 올린다.
            float headExtra = FlappyMountHead.TopAboveBallOf(visual.transform) - FlappyWingMountView.HeadTopAboveBall;
            arrow.transform.position = center + new Vector3(0f, config.BodyRadius + ArrowGap + headExtra + ArrowHeight * 0.5f + bob, ArrowFrontZ);
            //  그림 뿌리 크기가 1이 아니어도 월드 크기가 같게.
            Vector3 parentScale = visual.transform.lossyScale;
            arrow.transform.localScale = Divide(new Vector3(ArrowWidth, ArrowHeight, 1f), parentScale);
        }

        private static Vector3 Divide(Vector3 size, Vector3 scale)
            => new Vector3(size.x / Mathf.Max(1e-4f, scale.x), size.y / Mathf.Max(1e-4f, scale.y), size.z / Mathf.Max(1e-4f, scale.z));

        private void EnsureRoot()
        {
            if (root != null)
            {
                return;
            }
            triangle = triangle != null ? triangle : MakeDownTriangle();
            root = new GameObject("FlappyMyBirdMarker");
            //  그림의 자식이라 StunAppearance의 GetComponentsInChildren에도 걸린다 — 머티리얼 주인이 아니니 빼 달라는 표시.
            root.AddComponent<StunAppearanceIgnore>();
            arrow = MakeSprite("MyBirdArrow", triangle, Color.white);
        }

        private SpriteRenderer MakeSprite(string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.color = color;
            return r;
        }

        //  아래를 가리키는 세모(위 변이 넓다). 색을 텍스처에 굽는다 — 안은 노랑, 가장자리 띠는 짙은 테두리.
        private static Sprite MakeDownTriangle()
        {
            const int size = 128;
            const float edge = 8f;   // 테두리 두께(px) — 화살표 폭의 약 6%
            var a = new Vector2(0f, size - 1);
            var b = new Vector2(size - 1, size - 1);
            var c = new Vector2((size - 1) * 0.5f, 0f);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x, y);
                    //  세 변까지의 안쪽 거리 중 가장 짧은 것. 음수면 바깥.
                    float d = Mathf.Min(InsideDistance(p, a, b, c), Mathf.Min(InsideDistance(p, b, c, a), InsideDistance(p, c, a, b)));
                    Color32 col = d < edge ? ArrowEdgeColor : ArrowColor;
                    col.a = (byte)(255 * Mathf.Clamp01(d + 0.5f));   // 바깥 1 px만 부드럽게
                    pixels[y * size + x] = col;
                }
            }
            return SpriteFrom(pixels, size, size, "FlappyMyBirdArrow");
        }

        //  선분 from→to를 지나는 직선에서 p까지의 거리. 세모의 나머지 꼭짓점(opposite) 쪽이면 양수.
        private static float InsideDistance(Vector2 p, Vector2 from, Vector2 to, Vector2 opposite)
        {
            Vector2 dir = (to - from).normalized;
            Vector2 normal = new Vector2(-dir.y, dir.x);
            if (Vector2.Dot(opposite - from, normal) < 0f)
            {
                normal = -normal;
            }
            return Vector2.Dot(p - from, normal);
        }

        private static Sprite SpriteFrom(Color32[] pixels, int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = name };
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Mathf.Max(w, h));
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null)
            {
                return;
            }
            if (UnityEngine.Application.isPlaying) { UnityEngine.Object.Destroy(obj); }
            else { UnityEngine.Object.DestroyImmediate(obj); }
        }

        public void Dispose()
        {
            DestroyObject(root);
            root = null;
            if (triangle != null)
            {
                var tex = triangle.texture;
                DestroyObject(triangle);
                DestroyObject(tex);
            }
            triangle = null;
        }
    }
}
