using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace LOP
{
    /// <summary>
    /// 몸 하나의 머리·머리카락·고글·머리 위 자리를 얼굴형에 맞춘다. 늘 원본에서 다시 맞추므로 여러 번 바꿔도 어긋나지 않는다.
    /// 기본 얼굴형이면 원본 메시를 그대로 쓴다. 캐릭터를 갈아입힌 뒤에는 다시 부른다(켜진 부위만 맞춘다).
    /// </summary>
    public sealed class ChibiHeadFit : MonoBehaviour
    {
        //  몸을 통째로 복제하는 연출이 있다(KnockbackLimitOutView) — 복제본이 원본 메시를 알고 제 몫을 다시 챙기도록 직렬화한다.
        [Serializable]
        private struct Part
        {
            public SkinnedMeshRenderer renderer;
            public Mesh source;
        }

        [SerializeField, HideInInspector] private List<Part> parts = new List<Part>();
        [SerializeField, HideInInspector] private HeadFitSet set;
        [SerializeField, HideInInspector] private int[] shapeValues = Array.Empty<int>();

        private readonly List<HeadFitMeshCache.Key> held = new List<HeadFitMeshCache.Key>();
        private AsyncOperationHandle<HeadFitSet> loading;

        public HeadShape Shape { get; private set; }

        /// <summary>자료를 불러와 맞춘다. 불러오는 동안은 원본 모습이다.</summary>
        public static void Apply(GameObject visual, HeadShape shape)
        {
            ChibiFacePlacement.Apply(visual, shape);
            var fit = visual.GetComponent<ChibiHeadFit>();
            if (fit == null)
            {
                if (!NeedsFit(visual, shape)) return;
                fit = visual.AddComponent<ChibiHeadFit>();
            }
            fit.Remember(shape);
            if (fit.set != null) fit.Refresh();
            else fit.LoadThenRefresh();
        }

        /// <summary>만든 그대로 보여도 되는 몸이면 false — 자료를 불러올 필요도 없다.</summary>
        public static bool NeedsFit(GameObject visual, HeadShape shape)
        {
            if (!shape.CageOnly.IsDefault) return true;
            bool overHair = false, otherHair = false;
            foreach (var r in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.gameObject.activeSelf) continue;
                overHair |= r.name.StartsWith(HeadFitSet.OverHairPrefix, StringComparison.Ordinal);
                otherHair |= r.name.StartsWith(HeadFitSet.HairPrefix, StringComparison.Ordinal) && r.name != HeadFitSet.ReferenceHair;
            }
            return overHair && otherHair;
        }

        private void LoadThenRefresh()
        {
            if (loading.IsValid()) return;   // 불러온 뒤 마지막 얼굴형으로 맞춘다
            loading = Addressables.LoadAssetAsync<HeadFitSet>(HeadFitSet.Address);
            loading.Completed += h =>
            {
                if (this == null) return;
                if (h.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogWarning("[HeadFit] 얼굴형 자료를 못 받았다 — 다음에 입힐 때 다시 받는다: " + HeadFitSet.Address);
                    loading = default;
                    Addressables.Release(h);
                    return;
                }
                set = h.Result;
                Refresh();
            };
        }

        /// <summary>이미 가진 자료로 바로 맞춘다.</summary>
        public static ChibiHeadFit Apply(GameObject visual, HeadShape shape, HeadFitSet set)
        {
            var fit = visual.GetComponent<ChibiHeadFit>();
            if (fit == null) fit = visual.AddComponent<ChibiHeadFit>();
            ChibiFacePlacement.Apply(visual, shape);
            fit.set = set;
            fit.Remember(shape);
            fit.Refresh();
            return fit;
        }

        //  복제본만 적힌 얼굴형을 들고 깨어난다.
        private void Awake()
        {
            if (shapeValues.Length == 0) return;
            var shape = default(HeadShape);
            for (int i = 0; i < shapeValues.Length; i++) shape = shape.With((HeadShapeItem)i, shapeValues[i]);
            Apply(gameObject, shape);
        }

        private void OnDestroy()
        {
            Release(held);
            if (loading.IsValid()) Addressables.Release(loading);
        }

        private void Remember(HeadShape shape)
        {
            Shape = shape;
            shapeValues = new int[HeadShape.ItemCount];
            for (int i = 0; i < shapeValues.Length; i++) shapeValues[i] = shape[(HeadShapeItem)i];
        }

        private void Refresh()
        {
            //  새것을 잡은 뒤에 놓는다 — 먼저 놓으면 그대로 쓸 메시까지 지웠다 다시 만든다.
            var old = new List<HeadFitMeshCache.Key>(held);
            held.Clear();
            var renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            try
            {
                Wear(renderers);
                MoveSpots(renderers, Shape);
            }
            catch (InvalidOperationException e)
            {
                //  묶은 자료와 몸이 어긋났다. 일부만 맞추면 머리카락이 어긋나 보이니 통째로 기본 얼굴로 둔다.
                Debug.LogError(e.Message);
                foreach (var r in renderers) if (set.BindingOf(r.name) != null) r.sharedMesh = SourceOf(r);
                MoveSpots(renderers, default);
                Release(held);
            }
            Release(old);
        }

        private void Wear(SkinnedMeshRenderer[] renderers)
        {
            string hair = Array.Find(renderers, r => r.gameObject.activeSelf && set.HairCageOf(r.name) != null)?.name;
            var cageShape = Shape.CageOnly;
            foreach (var r in renderers)
            {
                var binding = set.BindingOf(r.name);
                if (binding == null) continue;
                var source = SourceOf(r);
                string under = binding.overHair ? hair : null;
                bool same = cageShape.IsDefault && (under == null || under == set.referenceHair);
                if (same || !r.gameObject.activeSelf)
                {
                    r.sharedMesh = source;
                    continue;
                }
                var key = new HeadFitMeshCache.Key(source, under, cageShape);
                r.sharedMesh = HeadFitMeshCache.Shared.Acquire(key, () => BuildMesh(source, r.bones, under));
                held.Add(key);
            }
        }

        private Mesh BuildMesh(Mesh source, Transform[] bones, string hair)
        {
            var mesh = HeadFitMeshBuilder.Build(source, bones, set, hair, Shape);
            if (UnityEngine.Application.isPlaying) mesh.UploadMeshData(true);   // 그리기만 한다 — 읽는 사본을 놓아 메모리를 반으로 줄인다
            return mesh;
        }

        private Mesh SourceOf(SkinnedMeshRenderer r)
        {
            foreach (var p in parts) if (p.renderer == r) return p.source;
            parts.Add(new Part { renderer = r, source = r.sharedMesh });
            return r.sharedMesh;
        }

        private void MoveSpots(SkinnedMeshRenderer[] renderers, HeadShape shape)
        {
            foreach (var r in renderers)
            {
                if (set.BindingOf(r.name) == null) continue;
                int bone = Array.FindIndex(r.bones, b => b.name == "Head");
                if (bone < 0) continue;
                var head = r.bones[bone];
                var toHead = SourceOf(r).bindposes[bone];
                var moved = HeadFitMeshBuilder.MoveSpots(set, shape);
                for (int i = 0; i < moved.Length; i++)
                {
                    var spot = head.Find(set.spots[i].name);
                    if (spot == null) continue;
                    var to = toHead.MultiplyPoint3x4(moved[i]);
                    //  모자는 얹을 때 정수리 자리를 한 번 베껴 간다(ChibiLookApplier) — 이미 얹혀 있으면 같이 옮긴다.
                    var hat = spot.name == ChibiHeadSpots.HatAnchorName ? head.Find(ChibiLookApplier.HatChildName) : null;
                    if (hat != null) hat.localPosition += to - spot.localPosition;
                    spot.localPosition = to;
                }
                return;
            }
        }

        private static void Release(List<HeadFitMeshCache.Key> keys)
        {
            foreach (var key in keys) HeadFitMeshCache.Shared.Release(key);
            keys.Clear();
        }
    }
}
