using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 사대 한 줄 코스(한 발 승부·투석기)에서 보이는 몸이 치비면 얼굴 판·저지를 입히고, 리액션 신호에 맞춰 애니·표정을 바꾼다.
    /// 치비가 아닌 몸(기사)은 건드리지 않는다. 몸 튕김은 <see cref="ArcheryShootOffReactionView"/>가 따로 얹는다.
    /// </summary>
    public class ArcheryChibiView : IStartable, ILateTickable, System.IDisposable
    {
        private const string FaceMaterialKey = "Assets/Characters/Chibi/Materials/ChibiFace.mat";

        private readonly ArcheryCourse course;
        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly ArcheryShootOffResultTracker resultTracker;
        private readonly ArcheryComicFxView comicFx;
        private readonly ArcheryPlankCast cast;
        private readonly CosmeticCatalog catalog;
        private readonly AppearanceCatalog appearanceCatalog;

        private readonly Dictionary<string, (GameObject visual, ArcheryReactionCue cue)> dressed =
            new Dictionary<string, (GameObject, ArcheryReactionCue)>();
        private Material faceMaterial;

        public ArcheryChibiView(ArcheryCourse course, ActorRegistry actorRegistry,
                                GameFramework.World.EntityRegistry entityRegistry,
                                ArcheryShootOffResultTracker resultTracker, ArcheryPlankCast cast,
                                ArcheryComicFxView comicFx, CosmeticCatalog catalog,
                                AppearanceCatalog appearanceCatalog)
        {
            this.comicFx = comicFx;
            this.course = course;
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.resultTracker = resultTracker;
            this.cast = cast;
            this.catalog = catalog;
            this.appearanceCatalog = appearanceCatalog;
        }

        public void Start()
        {
            if (course.UsesSharedLane == false)
            {
                return;
            }
            //  얼굴 재질은 프리팹과 같은 원격 그룹 — 한 번만 받아 둔다.
            UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<Material>(FaceMaterialKey).Completed += h =>
            {
                faceMaterial = h.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded ? h.Result : null;
                if (faceMaterial == null)
                {
                    Debug.LogWarning("[ArcheryChibiView] 얼굴 재질을 못 받았다 — 표정 없이 간다: " + FaceMaterialKey);
                }
                dressed.Clear();   // 재질보다 몸이 먼저 떴으면 얼굴 없이 입었다 — 다음 프레임에 다시 입힌다
            };
        }

        public void LateTick()
        {
            if (course.UsesSharedLane == false)
            {
                return;
            }
            float now = Time.time;
            if (course.IsShootOff)
            {
                cast.Refresh(now);
            }
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Has<ArcheryScore>() == false
                    || actorRegistry.TryGet(entity.Id, out var actor) == false || actor == null || actor.visualGameObject == null)
                {
                    continue;
                }
                var visual = actor.visualGameObject;
                if (ChibiDresser.IsChibi(visual) == false)
                {
                    continue;
                }
                if (dressed.TryGetValue(entity.Id, out var last) == false || last.visual != visual)
                {
                    ChibiDresser.Dress(visual, faceMaterial, entity.Get<PlayerLook>(), catalog, appearanceCatalog);
                    last = (visual, ArcheryReactionCue.None);
                }
                bool drawing = entity.Get<ArcheryAim>()?.Drawing ?? false;
                var face = visual.GetComponent<ChibiFace>();
                if (course.IsShootOff && cast.TryGet(entity.Id, out var pose))
                {
                    //  팔다리는 발판 뷰가 직접 움직인다 — 애니까지 틀면 서로 다툰다. 여기서는 표정만.
                    if (face != null)
                    {
                        face.SetReaction(drawing && pose.Face == ChibiExpression.Normal ? ChibiExpression.Focus : pose.Face);
                    }
                    dressed[entity.Id] = last;
                    continue;
                }
                var cue = ArcheryReaction.CueAt(now, resultTracker.BullAtOf(entity.Id));
                bool surprised = comicFx.IsSurprised(entity.Id, now);
                string trigger = ChibiReaction.TriggerOnChange(last.cue, cue);
                if (trigger != null)
                {
                    ChibiRig.AnimatorOf(visual).SetTrigger(trigger);
                }
                if (face != null)
                {
                    face.SetReaction(ChibiReaction.Of(cue, drawing, surprised).Expression);
                }
                dressed[entity.Id] = (visual, cue);
            }
        }

        public void Dispose()
        {
            dressed.Clear();
        }
    }
}
