using System.Collections.Generic;
using GameFramework;
using UnityEngine;

namespace LOP
{
    /// <summary>새가 지금 어떤 상태인지 화면에 보여 줄 때 쓰는 세 단계.</summary>
    public enum StunVisual
    {
        /// <summary>평소.</summary>
        None,

        /// <summary>부딪혀서 멈춰 있는 중(페널티).</summary>
        Stunned,

        /// <summary>멈춤이 풀린 뒤, 잠시 다시 안 걸리는 중.</summary>
        Invulnerable,
    }

    /// <summary>
    /// 스턴(맵에 부딪혀 멈춘) 상태와 그 뒤의 짧은 무적을 눈에 띄게 보여 준다. 남이 이유 없이 멈춘 것처럼
    /// 보이지 않게 하는 최소한의 연출이라, 상태 판단은 하지 않고 받은 값을 그대로 그린다.
    /// </summary>
    public class StunAppearance : MonoBehaviour, ICleanup
    {
        // 원래는 반투명(알파)을 노렸다. 하지만 URP + 새(bird) FBX에 딸려 온 머티리얼은 기본값이
        // Surface Type = Opaque라, 그 상태에서는 알파 값이 통째로 무시돼 색만 있는 그대로 불투명하게
        // 그려진다. 진짜 투명을 내려면 _Surface/_SrcBlend/_DstBlend/_ZWrite/renderQueue와 키워드까지
        // 갈아야 하는데, 이건 아트가 소유한 머티리얼 에셋을 건드리는 일이라 이번 슬라이스에서는 하지
        // 않기로 했다. 대신 알파 없이도 "지금 이 새는 경기에서 빠진 상태"임이 확실히 읽히는 색을 쓴다.
        //
        // 채도 낮은 청회색을 쓴다 — "색이 빠진(drained)" 느낌이라 업계 관용의 "비활성/스턴" 표시와
        // 맞고, 이 코스의 초록·갈색 배경과도 확실히 구분된다. 채도 높은 원색(특히 마젠타 계열)은
        // 쓰지 않는다 — Unity에서 마젠타는 "머티리얼/셰이더 유실" 에러 색으로 굳어 있어서, 새가 그
        // 색으로 번쩍이면 "경기에서 빠졌다"가 아니라 "이 에셋이 고장났다"로 읽힌다(서버 에디터가
        // 아트 파이프라인이 없어 씬 전체를 이 마젠타로 그리는 게 실제 사례).
        private static readonly Color StunColor = new Color(0.6f, 0.6f, 0.7f);

        // 무적은 "멈춤"과 반대로 *움직일 수 있는* 상태라, 정지색이 아니라 깜빡임으로 보여 준다 —
        // 피격 후 무적을 깜빡임으로 알리는 건 오래된 관용이라(마리오·소닉 등) 설명 없이 읽힌다.
        // 밝은 쪽 색은 원본을 살짝 띄운 따뜻한 흰색이다.
        private static readonly Color InvulnFlashColor = new Color(1f, 1f, 0.85f);

        // 켜짐/꺼짐 한 번에 이만큼. 무적이 0.6초라 세 번쯤 깜빡인다 — 더 빠르면 정신없고,
        // 더 느리면 "깜빡인다"로 안 읽히고 그냥 색이 변한 것처럼 보인다.
        private const float FlashInterval = 0.1f;

        private LOPActor actor;

        // 지금 renderers/originalMaterials를 뽑아 온 모델. actor.visualGameObject가 이 값과
        // 달라지면(비주얼이 새로 로드됐거나 통째로 교체됐다는 뜻) 다시 뽑아야 한다 — 안 그러면
        // 사라진 옛 모델의 렌더러 배열을 계속 붙잡고 아무것도 안 그려진다.
        private GameObject capturedVisual;

        private Renderer[] renderers;

        // 원본 = 공유 에셋 그대로(복제 아님). sharedMaterial은 읽어도 인스턴스를 만들지 않으므로,
        // 한 번도 스턴이 안 되는 캐릭터(FlapWang 등)는 이 컴포넌트를 달고 있어도 머티리얼 복제가
        // 전혀 안 생긴다.
        private Material[] originalMaterials;

        //  originalMaterials 등 배열의 칸 → 렌더러: 렌더러 i의 칸은 slotStart[i]부터 다음 렌더러의 시작(마지막은 slotEnd) 전까지.
        private int[] slotStart;
        private int slotEnd;

        // 상태 전용 복제본. 그 상태가 실제로 처음 필요할 때만 만들고 그 뒤로는 재사용한다 —
        // 새는 레이스에서 여러 번 부딪히므로 매번 새로 만들면 계속 새는(leak) 셈이 된다.
        private Material[] stunMaterials;
        private Material[] flashMaterials;

        //  평소 모습의 칠. 지금은 아무도 안 부른다(사용자 결정 10-25 — 게임이 선수에게 색을 배정하지 않는다) — 장차
        //  코스튬(옷) 색을 입힐 자리로 남겨 둔다. null이면 원본 그대로.
        //  칠을 이 클래스가 같이 쥐는 이유: 새 머티리얼을 갈아 끼우는 주인이 둘이면, 기절이 풀릴 때 이 클래스가
        //  "원본"으로 되돌리면서 칠을 지운다. 주인이 하나여야 기절·깜빡임 뒤에도 칠이 남는다.
        private Color? baseTint;
        private System.Predicate<Material> baseTintTarget;

        //  칠한 칸만 복제, 나머지 칸은 원본 레퍼런스 그대로(부리·눈은 안 건드린다).
        private Material[] tintedMaterials;

        private StunVisual state = StunVisual.None;

        // 지금 렌더러에 물려 있는 배열. 무적 깜빡임이 매 프레임 이 값을 오가므로,
        // 상태 하나로는 "지금 밝은 쪽인가"를 알 수 없어 따로 들고 있는다.
        private Material[] shown;

        private float flashTimer;

        /// <summary>
        /// 지금 그리고 있는 상태. 그림이 아직 안 붙었으면 None. 남의 새 기절을 읽는 유일한 창구다 — 남의 새는 스냅이
        /// FlappyStun을 채우지 않고, 스냅의 기절 끝 틱은 보간기가 여기로만 넘긴다(<see cref="FlappyBirdLooks"/>가 읽는다).
        /// </summary>
        public StunVisual State => state;

        /// <summary>기절해도 원래 색 그대로 둔다 — 기절을 몸짓으로 보여 주는 그림용. 무적 깜빡임은 그대로다.</summary>
        public bool KeepColorsWhileStunned { get; set; }

        public void SetEntity(LOPActor actor)
        {
            this.actor = actor;
        }

        /// <summary>
        /// 평소 모습을 이 색으로 칠한다(target이 참인 머티리얼만). 기절색·무적 밝은색은 여전히 그 위를 덮고,
        /// 풀리면 원본이 아니라 이 칠로 돌아온다. 그림이 아직 안 붙었으면 붙는 순간 칠한다.
        /// </summary>
        public void SetBaseTint(Color tint, System.Predicate<Material> target)
        {
            baseTint = tint;
            baseTintTarget = target;
            if (renderers != null && shown == tintedMaterials)
            {
                Show(originalMaterials);   // 지금 보이는 칠을 지우기 전에 원본으로 돌려 둔다
            }
            ReleaseTinted();

            if (TryResolveRenderers() && state == StunVisual.None)
            {
                Show(BaseMaterials());
            }
        }

        // 렌더러는 모델이 실제로 붙은 뒤에야(pull) 뽑는다 — SetEntity가 불리는 시점엔 앵커
        // GameObject만 있고, 눈에 보이는 메시는 LOPEntityView.Start()가 Addressables로 비동기
        // 로드한 뒤에야 자식으로 붙는다(LOPEntityView.UpdateRunAnimation과 같은 pull 패턴). 여기서
        // SetEntity 시점에 바로 GetComponentsInChildren을 부르면 길이 0 배열만 붙잡고 끝난다.
        private bool TryResolveRenderers()
        {
            GameObject visual = actor != null ? actor.visualGameObject : null;
            if (visual == capturedVisual)
            {
                return renderers != null && renderers.Length > 0;
            }

            // 모델이 바뀌었다(처음 로드됐거나, visualId가 바뀌어 통째로 교체됐거나) — 옛 렌더러가
            // 가리키던 머티리얼은 더 이상 화면에 없으므로 복제본부터 정리하고 새 모델 기준으로
            // 다시 뽑는다.
            ReleaseDerivedMaterials();
            capturedVisual = visual;
            state = StunVisual.None;
            shown = null;

            if (visual == null)
            {
                renderers = null;
                originalMaterials = null;
                return false;
            }

            //  내 새 표시(FlappyMyBirdMarker) 같은 장식은 그림의 자식이라 여기 같이 걸린다 — 머티리얼 주인이
            //  다르므로(StunAppearanceIgnore) 걸러낸다. 안 걸러내면 기절색·칠이 장식에도 묻고, 장식이 먼저
            //  사라지면(Destroy) Cleanup이 죽은 렌더러에 쓰려다 죽는다.
            renderers = FilterIgnored(visual.GetComponentsInChildren<Renderer>(true));
            //  렌더러 하나에 재질이 여럿일 수 있다(치비 몸 = 몸·얼굴 피부·얼굴 그림). 칸마다 하나씩 펼쳐 둔다 —
            //  첫 칸(sharedMaterial)만 다루면 나머지 칸은 기절해도 원래 색 그대로다.
            slotStart = new int[renderers.Length];
            var flat = new List<Material>();
            for (int i = 0; i < renderers.Length; i++)
            {
                slotStart[i] = flat.Count;
                flat.AddRange(renderers[i].sharedMaterials);
            }
            slotEnd = flat.Count;
            originalMaterials = flat.ToArray();

            //  새 모델은 원본 머티리얼을 달고 온다. 칠이 있으면 여기서 바로 입힌다 — 상태는 방금 None으로 돌렸으므로
            //  보간기가 SetState(None)을 불러도 "같은 상태"라 아무것도 안 한다.
            if (renderers.Length > 0 && baseTint != null)
            {
                Show(BaseMaterials());
            }
            return renderers.Length > 0;
        }

        //  StunAppearanceIgnore가 붙은(또는 그 자식인) 렌더러는 뺀다 — 장식용이라 머티리얼 주인이 StunAppearance가 아니다.
        private static Renderer[] FilterIgnored(Renderer[] all)
        {
            var kept = new List<Renderer>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].GetComponentInParent<StunAppearanceIgnore>(true) == null)
                {
                    kept.Add(all[i]);
                }
            }
            return kept.ToArray();
        }

        /// <summary>
        /// 그림이 붙은 뒤 자식 렌더러가 늘었을 때(날개 탈것 새처럼 늦게 붙는 것) 부른다. 옛 렌더러를 원본으로 돌려 둔 뒤
        /// 다시 모으고, 지금 상태(기절·깜빡임)를 새 목록 전체에 다시 칠한다.
        /// </summary>
        public void InvalidateRenderers()
        {
            StunVisual keep = state;
            if (renderers != null && originalMaterials != null && shown != originalMaterials)
            {
                Show(originalMaterials);
            }
            capturedVisual = null;
            if (TryResolveRenderers() && keep != StunVisual.None)
            {
                SetState(keep);
            }
        }

        /// <summary>지금 그릴 상태. 같은 값을 매 틱 다시 넣어도 된다.</summary>
        public void SetState(StunVisual next)
        {
            if (TryResolveRenderers() == false || next == state)
            {
                return;
            }
            state = next;

            switch (state)
            {
                case StunVisual.Stunned:
                    Show(KeepColorsWhileStunned ? BaseMaterials() : StunMaterials());
                    break;

                case StunVisual.Invulnerable:
                    // 항상 밝은 쪽부터 — 멈춤이 풀린 순간이 눈에 확 띄어야 한다.
                    flashTimer = 0f;
                    Show(FlashMaterials());
                    break;

                default:
                    Show(BaseMaterials());
                    break;
            }
        }

        private void Update()
        {
            if (state != StunVisual.Invulnerable)
            {
                return;
            }

            flashTimer += Time.deltaTime;
            if (flashTimer < FlashInterval)
            {
                return;
            }
            flashTimer -= FlashInterval;
            Show(shown == BaseMaterials() ? FlashMaterials() : BaseMaterials());
        }

        private Material[] StunMaterials()
        {
            stunMaterials = stunMaterials ?? Tinted(StunColor);
            return stunMaterials;
        }

        private Material[] FlashMaterials()
        {
            flashMaterials = flashMaterials ?? Tinted(InvulnFlashColor);
            return flashMaterials;
        }

        //  평소에 보여 줄 배열. 칠이 없으면 원본 그 자체(복제 0개 — 내 새·다른 모드는 지금과 똑같다).
        private Material[] BaseMaterials()
        {
            if (baseTint == null)
            {
                return originalMaterials;
            }
            if (tintedMaterials == null)
            {
                tintedMaterials = new Material[originalMaterials.Length];
                for (int i = 0; i < originalMaterials.Length; i++)
                {
                    Material original = originalMaterials[i];
                    tintedMaterials[i] = original != null && baseTintTarget(original)
                        ? new Material(original) { color = baseTint.Value }
                        : original;
                }
            }
            return tintedMaterials;
        }

        //  같은 원본을 쓰는 칸은 복제 하나를 나눠 쓴다 — 탈것 새의 표정 묶음처럼 같은 재질 부품이 수십 개라도 복제는 원본 수만큼.
        //  나눠 쓴 복제는 Release가 여러 번 지우려 하지만 DestroyMaterial이 이미 지운 것(null)은 건너뛴다.
        private Material[] Tinted(Color color)
        {
            var tinted = new Material[originalMaterials.Length];
            var clones = new Dictionary<Material, Material>();
            for (int i = 0; i < originalMaterials.Length; i++)
            {
                var source = originalMaterials[i];
                if (source == null)
                {
                    continue;
                }
                if (clones.TryGetValue(source, out var clone) == false)
                {
                    clones[source] = clone = new Material(source) { color = color };
                }
                tinted[i] = clone;
            }
            return tinted;
        }

        private void Show(Material[] materials)
        {
            shown = materials;
            for (int i = 0; i < renderers.Length; i++)
            {
                //  이 배열에 걸린 렌더러가 StunAppearance 바깥에서 먼저 파괴됐을 수 있다(예: 장식이 StunAppearanceIgnore로
                //  걸러지지 않은 채 Destroy됐거나, 모델이 안전하지 않은 순서로 바뀐 경우) — 파괴된 레퍼런스에 쓰면 죽는다.
                if (renderers[i] == null)
                {
                    continue;
                }
                // sharedMaterial "쓰기"는 그 렌더러가 참조할 에셋을 바꿀 뿐 복제를 유발하지 않는다
                // (복제는 오직 .material을 "읽을" 때만 일어난다) — 원래대로 되돌릴 때도 복사본이
                // 아니라 진짜 원본 레퍼런스로 되돌아간다.
                int start = slotStart[i];
                int end = i + 1 < renderers.Length ? slotStart[i + 1] : slotEnd;
                var slots = new Material[end - start];
                System.Array.Copy(materials, start, slots, 0, slots.Length);
                renderers[i].sharedMaterials = slots;
            }
        }

        private void ReleaseDerivedMaterials()
        {
            Release(ref stunMaterials);
            Release(ref flashMaterials);
            ReleaseTinted();
        }

        //  칠한 배열엔 원본 레퍼런스가 섞여 있다 — 복제한 칸만 지운다(원본 에셋을 지우면 모든 새가 분홍이 된다).
        //  originalMaterials가 아직 옛 모델 것일 때 불러야 한다(TryResolveRenderers가 그 순서로 부른다).
        private void ReleaseTinted()
        {
            if (tintedMaterials == null)
            {
                return;
            }
            for (int i = 0; i < tintedMaterials.Length; i++)
            {
                bool cloned = originalMaterials == null || i >= originalMaterials.Length
                    || tintedMaterials[i] != originalMaterials[i];
                if (cloned)
                {
                    DestroyMaterial(tintedMaterials[i]);
                }
            }
            tintedMaterials = null;
        }

        private void Release(ref Material[] materials)
        {
            if (materials == null)
            {
                return;
            }
            for (int i = 0; i < materials.Length; i++)
            {
                DestroyMaterial(materials[i]);
            }
            materials = null;
        }

        //  에디터 시험(재생 아님)에선 Destroy가 에러를 낸다 — FlappyDiveFx.DestroyObject와 같은 갈래.
        private static void DestroyMaterial(Material material)
        {
            if (material == null)
            {
                return;
            }
            if (UnityEngine.Application.isPlaying)   // LOP 네임스페이스의 Application 싱글톤과 이름이 겹친다(FlappyDiveFx.DestroyObject와 같다)
            {
                Destroy(material);
            }
            else
            {
                DestroyImmediate(material);
            }
        }

        public void Cleanup()
        {
            //  칠한 복제본을 지우기 전에 원본으로 돌려 둔다 — 지워진 머티리얼을 단 렌더러는 분홍으로 그려진다.
            if (renderers != null && originalMaterials != null)
            {
                Show(originalMaterials);
            }
            state = StunVisual.None;
            ReleaseDerivedMaterials();
        }
    }
}
