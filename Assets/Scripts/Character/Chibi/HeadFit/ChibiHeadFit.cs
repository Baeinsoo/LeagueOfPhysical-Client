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
            var fit = visual.GetComponent<ChibiHeadFit>();
            if (fit == null)
            {
                if (shape.IsDefault) return;
                fit = visual.AddComponent<ChibiHeadFit>();
            }
            fit.Shape = shape;
            if (fit.set != null)
            {
                fit.Refresh();
                return;
            }
            if (fit.loading.IsValid()) return;   // 불러온 뒤 마지막 얼굴형으로 맞춘다
            fit.loading = Addressables.LoadAssetAsync<HeadFitSet>(HeadFitSet.Address);
            fit.loading.Completed += h =>
            {
                if (fit == null) return;
                if (h.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogWarning("[HeadFit] 얼굴형 자료를 못 받았다 — 기본 얼굴로 둔다: " + HeadFitSet.Address);
                    return;
                }
                fit.set = h.Result;
                fit.Refresh();
            };
        }

        /// <summary>이미 가진 자료로 바로 맞춘다.</summary>
        public static ChibiHeadFit Apply(GameObject visual, HeadShape shape, HeadFitSet set)
        {
            var fit = visual.GetComponent<ChibiHeadFit>();
            if (fit == null) fit = visual.AddComponent<ChibiHeadFit>();
            fit.set = set;
            fit.Shape = shape;
            fit.Refresh();
            return fit;
        }

        private void Awake()
        {
            if (shapeValues.Length == 0 || set == null) return;
            var shape = default(HeadShape);
            for (int i = 0; i < shapeValues.Length; i++) shape = shape.With((HeadShapeItem)i, shapeValues[i]);
            Shape = shape;
            Refresh();
        }

        private void OnDestroy()
        {
            Release(held);
            if (loading.IsValid()) Addressables.Release(loading);
        }

        private void Refresh()
        {
            shapeValues = new int[HeadShape.ItemCount];
            for (int i = 0; i < shapeValues.Length; i++) shapeValues[i] = Shape[(HeadShapeItem)i];

            //  새것을 잡은 뒤에 놓는다 — 먼저 놓으면 그대로 쓸 메시까지 지웠다 다시 만든다.
            var old = new List<HeadFitMeshCache.Key>(held);
            held.Clear();

            var renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            string hair = Array.Find(renderers, r => r.gameObject.activeSelf && set.HairCageOf(r.name) != null)?.name;
            foreach (var r in renderers)
            {
                var binding = set.BindingOf(r.name);
                if (binding == null) continue;
                var source = SourceOf(r);
                string under = binding.overHair ? hair : null;
                bool same = Shape.IsDefault && (under == null || under == set.referenceHair);
                if (same || !r.gameObject.activeSelf)
                {
                    r.sharedMesh = source;
                    continue;
                }
                var key = new HeadFitMeshCache.Key(source, under, Shape);
                r.sharedMesh = HeadFitMeshCache.Shared.Acquire(key, () => BuildMesh(source, r.bones, under));
                held.Add(key);
            }
            MoveSpots(renderers);
            Release(old);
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

        private void MoveSpots(SkinnedMeshRenderer[] renderers)
        {
            foreach (var r in renderers)
            {
                if (set.BindingOf(r.name) == null) continue;
                int bone = Array.FindIndex(r.bones, b => b.name == "Head");
                if (bone < 0) continue;
                var toHead = SourceOf(r).bindposes[bone];
                var moved = HeadFitMeshBuilder.MoveSpots(set, Shape);
                for (int i = 0; i < moved.Length; i++)
                {
                    var spot = r.bones[bone].Find(set.spots[i].name);
                    if (spot != null) spot.localPosition = toHead.MultiplyPoint3x4(moved[i]);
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
