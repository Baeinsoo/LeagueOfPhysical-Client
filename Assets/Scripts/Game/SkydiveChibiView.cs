using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 스카이다이브 치비 — 얼굴 판·저지를 입히고, 공중이면 떨어지는 동작(Falling), 표정(다이브 집중 · 레이저 맞음 놀람)을 준다.
    /// 몸 기울기는 <see cref="PostureTiltView"/>가 따로 한다. 치비가 아닌 몸은 건드리지 않는다.
    /// </summary>
    public class SkydiveChibiView : IStartable, ILateTickable, System.IDisposable
    {
        private const string FaceMaterialKey = "Assets/Characters/Chibi/Materials/ChibiFace.mat";

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly CosmeticCatalog catalog;
        private readonly AppearanceCatalog appearanceCatalog;
        private readonly Dictionary<string, GameObject> dressed = new Dictionary<string, GameObject>();
        //  옛 원격 에셋의 치비엔 Falling·자세 파라미터가 없다 — 없는 파라미터를 매 프레임 부르면 경고가 쌓인다. 몸마다 한 번 확인.
        private readonly Dictionary<GameObject, HashSet<string>> parameterNames = new Dictionary<GameObject, HashSet<string>>();
        private readonly Dictionary<string, float> lastY = new Dictionary<string, float>();
        private readonly Dictionary<string, float> hitAt = new Dictionary<string, float>();
        private Material faceMaterial;

        public SkydiveChibiView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry, CosmeticCatalog catalog,
                                AppearanceCatalog appearanceCatalog)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.catalog = catalog;
            this.appearanceCatalog = appearanceCatalog;
        }

        public void Start()
        {
            UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<Material>(FaceMaterialKey).Completed += h =>
            {
                faceMaterial = h.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded ? h.Result : null;
                if (faceMaterial == null)
                {
                    Debug.LogWarning("[SkydiveChibiView] 얼굴 재질을 못 받았다 — 표정 없이 간다: " + FaceMaterialKey);
                }
                dressed.Clear();   // 재질보다 몸이 먼저 떴으면 얼굴 없이 입었다 — 다시 입힌다
            };
        }

        public void LateTick()
        {
            float now = Time.time;
            foreach (var entity in entityRegistry.All)
            {
                var motion = entity.Get<MotionState>();
                if (motion == null || actorRegistry.TryGet(entity.Id, out var actor) == false || actor == null || actor.visualGameObject == null)
                {
                    continue;
                }
                var visual = actor.visualGameObject;
                if (ChibiDresser.IsChibi(visual) == false)
                {
                    continue;
                }
                if (dressed.TryGetValue(entity.Id, out var last) == false || last != visual)
                {
                    ChibiDresser.Dress(visual, faceMaterial, entity.Get<PlayerLook>(), catalog, appearanceCatalog);
                    dressed[entity.Id] = visual;
                }

                var animator = ChibiRig.AnimatorOf(visual);
                if (parameterNames.TryGetValue(visual, out var names) == false)
                {
                    names = new HashSet<string>();
                    var parameters = animator.parameters;
                    foreach (var p in parameters)
                    {
                        names.Add(p.name);
                    }
                    if (parameters.Length > 0)
                    {
                        parameterNames[visual] = names;   // 아직 초기화 전(빈 목록)이면 다음 프레임에 다시 본다
                    }
                }
                if (names.Contains("Falling"))
                {
                    animator.SetBool("Falling", motion.Value != SkydiveMotionState.Walking);
                }
                var pose = entity.Get<Posture>();
                ApplyPose(animator, names, SkydiveGliderRules.For(motion.Value, pose?.Gliding ?? false, pose?.Axis ?? 0f), Time.deltaTime);

                float y = GameFramework.World.EntityMotionExtensions.GetPosition(entity).y;
                if (lastY.TryGetValue(entity.Id, out float prevY) && SkydiveLookRules.Teleported(prevY, y))
                {
                    hitAt[entity.Id] = now;   // 레이저에 맞아 체크포인트로 올라갔다
                }
                lastY[entity.Id] = y;

                var posture = pose;
                bool hitRecently = hitAt.TryGetValue(entity.Id, out float at) && now - at < SkydiveLookRules.SurpriseSeconds;
                var face = visual.GetComponent<ChibiFace>();
                if (face != null)
                {
                    face.SetReaction(SkydiveLookRules.ChibiFace(motion.Value, posture?.Axis ?? 0f, posture?.Gliding ?? false, hitRecently,
                        downed: entity.Get<SkydiveDowned>() != null));
                }
            }
        }

        /// <summary>자세 값을 애니메이터에 넣는다. 그 치비에 없는 파라미터는 건너뛴다.</summary>
        internal static void ApplyPose(Animator animator, ISet<string> available, SkydiveGliderRules.PoseParams pose, float deltaTime)
        {
            if (available.Contains(SkydiveGliderRules.SkydivingParam))
            {
                animator.SetBool(SkydiveGliderRules.SkydivingParam, pose.Skydiving);
            }
            if (available.Contains(SkydiveGliderRules.GlidingParam))
            {
                animator.SetBool(SkydiveGliderRules.GlidingParam, pose.Gliding);
            }
            if (available.Contains(SkydiveGliderRules.DiveAxisParam))
            {
                //  슬라이더가 튀어도 몸이 덜덜거리지 않게 0.1초에 걸쳐 따라간다.
                animator.SetFloat(SkydiveGliderRules.DiveAxisParam, pose.DiveAxis, 0.1f, deltaTime);
            }
        }

        public void Dispose()
        {
            dressed.Clear();
            parameterNames.Clear();
            lastY.Clear();
            hitAt.Clear();
        }
    }
}
