using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 보이는 몸이 치비면 얼굴 판·저지를 입힌다 — 활쏘기·스카이다이브가 같이 쓴다.
    /// 치비인가 = 휴머노이드 + 컨트롤러에 Happy 클립(멈춘 애니메이터는 parameters가 비어 클립으로 본다). 기사 등은 건드리지 않는다.
    /// </summary>
    public static class ChibiDresser
    {
        public static bool IsChibi(GameObject visual)
        {
            var animator = ChibiRig.AnimatorOf(visual);
            if (animator == null || animator.isHuman == false || animator.runtimeAnimatorController == null)
            {
                return false;
            }
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip != null && clip.name == "Happy")
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>고른 얼굴형·눈코입·머리 모양·몸·고글을 보인다. 옷을 입히지 않는 모드도 이것은 부른다.</summary>
        public static void ShowBody(GameObject visual, ChibiParts parts)
        {
            ChibiBodyStyles.Apply(visual, parts);
            ChibiShoulders.AttachTo(visual);
            ChibiHeadFit.Apply(visual, parts.Shape);   // 얼굴형이 그대로여도 켜진 머리카락·고글이 바뀌었을 수 있다
        }

        /// <summary>
        /// 얼굴(판 또는 몸의 얼굴 그림)·옷 색을 입힌다. 이미 얼굴이 있으면 새로 붙이지 않는다. <paramref name="look"/>이 있으면
        /// 색·표정·모자·장식에 룩을 반영한다 — 없으면 전부 기본값.
        /// </summary>
        public static void Dress(GameObject visual, Material faceMaterial,
            PlayerLook look, CosmeticCatalog catalog, AppearanceCatalog appearanceCatalog)
        {
            ShowBody(visual, ChibiLookApplier.PartsFor(look, catalog, appearanceCatalog));
            ChibiOutfit.Apply(visual, ChibiLookApplier.ColorsFor(look, catalog, appearanceCatalog));

            //  선수 몸처럼 얼굴 그림이 몸에 들어 있으면 판 재질 없이도 표정을 고를 수 있다.
            bool canShowFace = faceMaterial != null || ChibiFace.ModelFaceRenderer(visual) != null;
            if (canShowFace && visual.GetComponent<ChibiFace>() == null)
            {
                var face = visual.AddComponent<ChibiFace>();
                face.faceMaterial = faceMaterial;
                face.Build();
            }

            var existingFace = visual.GetComponent<ChibiFace>();
            if (existingFace != null)
            {
                existingFace.restExpression = ChibiLookApplier.ExpressionFor(look, catalog);
                existingFace.expression = existingFace.restExpression;
                existingFace.Build();   // 캐릭터를 바꿔 입으면 얼굴을 그리는 렌더러도 바뀐다
            }

            ChibiHairSway.AttachTo(visual);
            ChibiLookApplier.ApplyPrimitives(visual, look, catalog);
        }
    }
}
