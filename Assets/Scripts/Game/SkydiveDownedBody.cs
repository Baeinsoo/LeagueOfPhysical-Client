using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 쓰러진 몸에 직접 하는 일을 한 곳에 모은다 — 칠, 부착물 벗기기, 몸 크기, 팔다리 자세.
    /// 옷·외형이 바뀌어도 깨지지 않게 특정 옷 칸·뼈 이름·키에 기대지 않는다:
    /// 칠은 <c>LOP/Toon</c>의 덮어씌우는 색 칸(<c>_FxTint</c>), 부착물은 이름 약속(<see cref="ChibiLookApplier.AttachmentPrefix"/>),
    /// 크기는 그 자리에서 잰 렌더러 경계, 팔다리는 휴머노이드 뼈로 찾는다.
    /// </summary>
    internal sealed class SkydiveDownedBody
    {
        /// <summary>효과 크기를 맞춘 기준 키(m) — 지금 치비.</summary>
        public const float ReferenceHeight = 1.8f;

        private static readonly int FxTintId = Shader.PropertyToID("_FxTint");
        private const string FaceMapProperty = "_FaceMap";
        private static Material tintFallback;

        public readonly struct Attachment
        {
            public readonly Transform Copy;
            public readonly Vector3 Start;
            public readonly Quaternion StartRotation;
            /// <summary>날아가는 방향(몸 뿌리 공간, 수평 단위 벡터).</summary>
            public readonly Vector3 Direction;

            public Attachment(Transform copy, Vector3 start, Quaternion startRotation, Vector3 direction)
            {
                Copy = copy;
                Start = start;
                StartRotation = startRotation;
                Direction = direction;
            }
        }

        private struct Segment
        {
            public Transform Bone;
            public Transform End;
            public bool Left;
            public int Part;   // 0 위팔 · 1 아래팔 · 2 허벅지 · 3 종아리
        }

        private readonly Transform visual;
        private readonly Transform model;
        private readonly Animator animator;
        private readonly Renderer[] renderers;
        private readonly List<Attachment> flying = new List<Attachment>();
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly Dictionary<Renderer, Material[]> swapped = new Dictionary<Renderer, Material[]>();
        private readonly List<Segment> segments = new List<Segment>();
        private readonly List<(Transform bone, Quaternion rest, Vector3 scale)> restPose = new List<(Transform, Quaternion, Vector3)>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private Color? tint;
        private bool posed;
        private bool animatorWasEnabled;

        /// <summary>쉬는 자세의 키(m) — 발밑(몸 뿌리)에서 머리 꼭대기까지. 부착물은 넣지 않는다.</summary>
        public float Height { get; }

        /// <summary>효과 크기 배율 — 기준 키에 대한 이 몸의 키.</summary>
        public float Size => Height / ReferenceHeight;

        public IReadOnlyList<Attachment> Flying => flying;

        private SkydiveDownedBody(Transform visual, Transform model, Vector3 appliedScale)
        {
            this.visual = visual;
            this.model = model;
            animator = ChibiRig.AnimatorOf(visual.gameObject);
            var all = model.GetComponentsInChildren<Renderer>(true);
            var own = new List<Renderer>();
            foreach (var r in all)
            {
                if (UnderAttachment(r.transform) == false) own.Add(r);
            }
            renderers = own.ToArray();
            //  거의 0인 배율(숨김 구간 등)은 믿지 않는다 — 나누면 효과가 수천 배가 된다.
            Height = Measure() / (appliedScale.y >= 0.05f ? appliedScale.y : 1f);
            FindSegments();
        }

        /// <param name="appliedScale">지금 Model에 걸려 있는 연출 배율(엉덩방아 납작함 등). 재는 키에서 걷어 낸다.</param>
        /// <param name="restPose">Model의 쉬는 자세. 주면 그 자세로 재고(기울기·배율 모두 걷힘) <paramref name="appliedScale"/>은 쓰지 않는다.</param>
        public static SkydiveDownedBody Capture(Transform visual, Transform model, Vector3? appliedScale = null,
            (Vector3 position, Quaternion rotation, Vector3 scale)? restPose = null)
        {
            if (restPose == null)
            {
                return new SkydiveDownedBody(visual, model, appliedScale ?? Vector3.one);
            }
            //  기운 채(서버 반죽을 기다리며 엎드린 남의 몸 등) 재면 누운 높이가 키가 된다 — 쉬는 자세로 잠깐 돌려 재고 되돌린다.
            model.GetLocalPositionAndRotation(out var position, out var rotation);
            Vector3 scale = model.localScale;
            var rest = restPose.Value;
            model.SetLocalPositionAndRotation(rest.position, rest.rotation);
            model.localScale = rest.scale;
            try
            {
                return new SkydiveDownedBody(visual, model, Vector3.one);
            }
            finally
            {
                model.SetLocalPositionAndRotation(position, rotation);
                model.localScale = scale;
            }
        }

        private bool UnderAttachment(Transform t)
        {
            for (var p = t; p != null && p != model; p = p.parent)
            {
                if (ChibiLookApplier.IsAttachment(p)) return true;
            }
            return false;
        }

        private float Measure()
        {
            bool any = false;
            float top = 0f;
            foreach (var r in renderers)
            {
                if (r.enabled == false || r.gameObject.activeInHierarchy == false) continue;
                float y = TopOf(r);
                top = any ? Mathf.Max(top, y) : y;
                any = true;
            }
            if (any == false) return ReferenceHeight;
            float height = (top - visual.position.y) / Mathf.Max(1e-4f, visual.lossyScale.y);
            return height > 0.1f ? height : ReferenceHeight;
        }

        //  스킨 메시의 renderer.bounds는 어떤 자세도 벗어나지 않게 넉넉히 잡은 화면 판정 상자라 키보다 크다 — 메시 크기로 잰다.
        private static float TopOf(Renderer r)
        {
            var mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : null;
            if (mesh == null) return r.bounds.max.y;
            var box = mesh.bounds;
            var toWorld = r.transform.localToWorldMatrix;
            var half = new Vector3(Mathf.Abs(toWorld.m10) * box.extents.x, Mathf.Abs(toWorld.m11) * box.extents.y, Mathf.Abs(toWorld.m12) * box.extents.z);
            return toWorld.MultiplyPoint3x4(box.center).y + half.x + half.y + half.z;
        }

        // ---------------- 칠 ----------------

        /// <summary>
        /// 몸 전체를 한 색으로 덮는다(null이면 벗긴다). 얼굴 그림 재질은 칸이 없어 그대로 남는다 — 숯이 된 몸 위로 표정이 보인다.
        /// 칸이 없는 재질(기본 도형 장신구 등)은 덮는 동안만 툰 재질로 바꿔 낀다.
        /// </summary>
        public void SetTint(Color? next)
        {
            if (tint == next) return;
            if (next.HasValue && tint.HasValue == false)
            {
                SwapUnsupported();
            }
            tint = next;
            var value = next.HasValue ? new Color(next.Value.r, next.Value.g, next.Value.b, 1f) : Color.clear;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                //  다른 곳(얼굴 칸·옷 색)이 쓴 값을 지우지 않게 읽고 → 한 칸만 → 쓴다.
                r.GetPropertyBlock(block);
                block.SetColor(FxTintId, value);
                r.SetPropertyBlock(block);
            }
            if (next.HasValue == false)
            {
                foreach (var pair in swapped)
                {
                    if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
                }
                swapped.Clear();
            }
        }

        private void SwapUnsupported()
        {
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var materials = r.sharedMaterials;
                Material[] replaced = null;
                for (int i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (m != null && (m.HasProperty(FxTintId) || m.HasProperty(FaceMapProperty))) continue;
                    replaced ??= (Material[])materials.Clone();
                    replaced[i] = TintFallback();
                }
                if (replaced == null) continue;
                swapped[r] = materials;
                r.sharedMaterials = replaced;
            }
        }

        private static Material TintFallback()
        {
            if (tintFallback == null)
            {
                tintFallback = CardRushDraw.Opaque("Downed_TintFallback", Color.white);
                tintFallback.hideFlags = HideFlags.DontSave;
            }
            return tintFallback;
        }

        // ---------------- 부착물 ----------------

        /// <summary>
        /// 옷 칸이 붙인 부착물(이름이 <see cref="ChibiLookApplier.AttachmentPrefix"/>로 시작)을 전부 벗겨 효과 뿌리 밑으로 옮긴다.
        /// 몸에 붙은 채 납작해지면 몸을 덮는 큰 판이 된다. 원래 것은 숨겨 두었다가 <see cref="Restore"/>에서 되살린다.
        /// </summary>
        public void DetachAttachments(Transform fxRoot)
        {
            var found = new List<Transform>();
            Collect(model, found);
            for (int i = 0; i < found.Count; i++)
            {
                var original = found[i];
                var copy = Object.Instantiate(original.gameObject, fxRoot, true);
                copy.name = "Flying_" + original.name;
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
                //  모자는 지금까지처럼 오른쪽 앞으로, 다음 것부터는 황금각만큼 돌려 겹치지 않게.
                float angle = 14f + i * 137.5f;
                var direction = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), 0f, Mathf.Sin(angle * Mathf.Deg2Rad));
                flying.Add(new Attachment(copy.transform, copy.transform.localPosition, copy.transform.localRotation, direction));
                foreach (var r in original.GetComponentsInChildren<Renderer>())
                {
                    if (r.enabled == false) continue;
                    r.enabled = false;
                    hidden.Add(r);
                }
            }
        }

        private static void Collect(Transform parent, List<Transform> found)
        {
            foreach (Transform child in parent)
            {
                if (ChibiLookApplier.IsAttachment(child))
                {
                    if (child.gameObject.activeInHierarchy) found.Add(child);
                    continue;
                }
                Collect(child, found);
            }
        }

        // ---------------- 팔다리 ----------------

        private void FindSegments()
        {
            if (animator == null || animator.isHuman == false) return;
            Add(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, false, 0);
            Add(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, false, 1);
            Add(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, true, 0);
            Add(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, true, 1);
            Add(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, false, 2);
            Add(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, false, 3);
            Add(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, true, 2);
            Add(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, true, 3);
        }

        private void Add(HumanBodyBones bone, HumanBodyBones end, bool left, int part)
        {
            var b = animator.GetBoneTransform(bone);
            var e = animator.GetBoneTransform(end);
            if (b == null || e == null) return;
            segments.Add(new Segment { Bone = b, End = e, Left = left, Part = part });
        }

        /// <summary>
        /// 팔다리를 그 방향으로 돌린다(몸 공간 — 납작해진 크기와 상관없이). 매 프레임 쓰러지기 직전 자세에서 다시 계산하므로 쌓이지 않는다.
        /// 애니메이터는 멈춘다 — 켜 두면 다음 프레임에 덮어쓴다. 휴머노이드가 아니면 아무것도 안 한다.
        /// </summary>
        public void PoseLimbs(SkydiveDownedLook.Limbs limbs)
        {
            if (segments.Count == 0) return;
            if (posed == false)
            {
                posed = true;
                animatorWasEnabled = animator.enabled;
                animator.enabled = false;
                restPose.Clear();
                foreach (var s in segments) restPose.Add((s.Bone, s.Bone.localRotation, s.Bone.localScale));
            }
            foreach (var (bone, rest, scale) in restPose)
            {
                bone.localRotation = rest;
                bone.localScale = scale;
            }
            if (limbs.Weight <= 0f) return;

            //  위팔·허벅지를 뼈가 뻗은 축으로만 늘인다 — 아래 마디는 같은 축으로 따라 늘어나 국수 같은 팔다리가 된다.
            foreach (var s in segments)
            {
                if (s.Part != 0 && s.Part != 2) continue;
                s.Bone.localScale = Vector3.Scale(s.Bone.localScale, AlongAxis(s.End.localPosition, limbs.Stretch));
            }

            var modelRotation = model.rotation;
            foreach (var s in segments)
            {
                var target = Direction(limbs, s.Part);
                if (s.Left) target.x = -target.x;
                var current = model.InverseTransformPoint(s.End.position) - model.InverseTransformPoint(s.Bone.position);
                if (current.sqrMagnitude < 1e-10f) continue;
                var turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(current, target), limbs.Weight);
                var inModel = Quaternion.Inverse(modelRotation) * s.Bone.rotation;
                s.Bone.rotation = modelRotation * (turn * inModel);
            }
        }

        private static Vector3 AlongAxis(Vector3 toChild, float stretch)
        {
            var a = new Vector3(Mathf.Abs(toChild.x), Mathf.Abs(toChild.y), Mathf.Abs(toChild.z));
            if (a.x >= a.y && a.x >= a.z) return new Vector3(stretch, 1f, 1f);
            if (a.y >= a.z) return new Vector3(1f, stretch, 1f);
            return new Vector3(1f, 1f, stretch);
        }

        private static Vector3 Direction(SkydiveDownedLook.Limbs limbs, int part)
        {
            switch (part)
            {
                case 0: return limbs.UpperArm;
                case 1: return limbs.LowerArm;
                case 2: return limbs.UpperLeg;
                default: return limbs.LowerLeg;
            }
        }

        // ---------------- 되돌리기 ----------------

        /// <summary>칠·부착물·팔다리·애니메이터를 쓰러지기 전으로.</summary>
        public void Restore()
        {
            RestoreLooks();
            if (posed)
            {
                foreach (var (bone, rest, scale) in restPose)
                {
                    if (bone == null) continue;
                    bone.localRotation = rest;
                    bone.localScale = scale;
                }
                restPose.Clear();
                if (animator != null) animator.enabled = animatorWasEnabled;
                posed = false;
            }
        }

        /// <summary>칠·부착물(모자 등)만 쓰러지기 전으로 — 팔다리는 그대로 둔다(예측 취소 때 팔다리는 녹여 되돌린다).</summary>
        public void RestoreLooks()
        {
            SetTint(null);
            foreach (var r in hidden)
            {
                if (r != null) r.enabled = true;
            }
            hidden.Clear();
            foreach (var f in flying)
            {
                if (f.Copy != null) DestroyAny(f.Copy.gameObject);
            }
            flying.Clear();
        }

        private static void DestroyAny(Object o)
        {
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
