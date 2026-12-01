using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 태풍의 눈(맵 12)의 바람을 화살표 대신 나뭇잎·종이·나뭇조각으로 그린다. 그림만 바꾼다 — 바람 물리는 그대로.
    /// 조각은 바람 볼륨 안에서 바람 방향으로 흐르다 끝에서 되감기고, 상승 기류는 축 둘레를 돌며 솟는다.
    /// </summary>
    public class SkydiveStormWindBits : IDisposable
    {
        private const int MinBits = 40;
        private const int MaxBits = 80;
        // 조각이 볼륨 가장자리에 걸치지 않게 안쪽만 쓴다.
        private const float Margin = 0.92f;
        // 축과 거의 나란한 바람만 소용돌이로 돈다.
        private const float SwirlAxisY = 0.8f;

        private class Bit
        {
            public Transform T;
            public float BaseAlong;
            public Vector3 BasePerp;
            public float Extent;
            public float Spin;
            public Vector3 SpinAxis;
        }

        private class Group
        {
            public Vector3 Axis;
            public float Speed;
            public bool Swirl;
            public readonly List<Bit> Bits = new List<Bit>();
            public readonly List<Transform> Transforms = new List<Transform>();
        }

        private static readonly List<Transform> NoBits = new List<Transform>();

        private readonly int mapId;
        private readonly Dictionary<int, Group> groups = new Dictionary<int, Group>();
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private Material[] materials;

        public SkydiveStormWindBits(int mapId)
        {
            this.mapId = mapId;
        }

        /// <summary>태풍의 눈일 때만 그린다 — 다른 맵에선 볼륨을 찾지도 않게 뷰가 먼저 묻는다.</summary>
        public bool Active => mapId == StormHazardLayout.TyphoonEyeMapId;

        public int BitCount
        {
            get
            {
                int n = 0;
                foreach (var g in groups.Values) n += g.Bits.Count;
                return n;
            }
        }

        public IReadOnlyList<Transform> BitsOf(WindVolumeVisualizer vis)
        {
            return groups.TryGetValue(vis.GetInstanceID(), out var g) ? g.Transforms : NoBits;
        }

        /// <summary>볼륨마다 처음 보일 때 한 번 짓고, 이후 <paramref name="seconds"/>(렌더 시각)로 자리를 놓는다.</summary>
        public void Update(IEnumerable<WindVolumeVisualizer> visualizers, double seconds)
        {
            if (!Active) return;

            foreach (var vis in visualizers)
            {
                if (vis == null) continue;
                int id = vis.GetInstanceID();
                if (!groups.TryGetValue(id, out var group))
                {
                    group = Build(vis);
                    groups[id] = group;
                }
                Place(group, (float)seconds);
            }
        }

        private Group Build(WindVolumeVisualizer vis)
        {
            if (vis.ArrowsRoot != null) vis.ArrowsRoot.gameObject.SetActive(false);
            vis.ShowBounds = false;

            var group = new Group();
            var volume = vis.GetComponent<WindVolume>();
            group.Speed = volume.Wind.magnitude;
            if (group.Speed <= 0.001f) return group;
            group.Axis = volume.Wind / group.Speed;
            group.Swirl = Mathf.Abs(group.Axis.y) > SwirlAxisY;

            EnsureMaterials();
            var root = new GameObject("StormWindBits");
            root.transform.SetParent(vis.transform, false);
            root.AddComponent<SkydiveStormDecor>();
            owned.Add(root);

            float radius = volume.Radius * Margin;
            float halfHeight = volume.Height * 0.5f * Margin;
            // 볼륨이 클수록 조금 더 많이 — 같은 개수면 넓은 횡풍이 휑하다.
            int count = Mathf.Clamp(Mathf.RoundToInt(volume.Radius * 3f + 30f), MinBits, MaxBits);
            var rng = new System.Random(vis.GetInstanceID() ^ 0x5eed);

            for (int i = 0; i < count; i++)
            {
                float a = (float)(rng.NextDouble() * Math.PI * 2.0);
                float r = radius * Mathf.Sqrt((float)rng.NextDouble());
                var p = new Vector3(Mathf.Cos(a) * r, ((float)rng.NextDouble() * 2f - 1f) * halfHeight, Mathf.Sin(a) * r);

                float size = Mathf.Lerp(0.3f, 1.2f, (float)rng.NextDouble());
                var go = CardRushDraw.Box("Bit", root.transform, p,
                    new Vector3(size, size * 0.05f, size * 0.6f), materials[i % materials.Length]);
                var col = go.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);
                go.AddComponent<SkydiveStormDecor>();

                float along = Vector3.Dot(p, group.Axis);
                var spinAxis = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f);
                var bit = new Bit
                {
                    T = go.transform,
                    BaseAlong = along,
                    BasePerp = p - group.Axis * along,
                    Extent = WindVolumeVisualizer.FlowExtent(p, group.Axis, radius, halfHeight * 2f),
                    Spin = Mathf.Lerp(40f, 240f, (float)rng.NextDouble()),
                    SpinAxis = spinAxis.sqrMagnitude < 0.0001f ? Vector3.up : spinAxis.normalized,
                };
                group.Bits.Add(bit);
                group.Transforms.Add(bit.T);
            }
            return group;
        }

        private static void Place(Group group, float seconds)
        {
            if (group.Bits.Count == 0) return;
            float offset = group.Speed * seconds;
            // 상승 기류는 축 둘레를 돌며 솟는다 — 바람이 셀수록 빨리 돈다.
            float swirlDegrees = group.Swirl ? group.Speed * 12f * seconds : 0f;
            Quaternion swirl = Quaternion.AngleAxis(swirlDegrees, group.Axis);

            foreach (var bit in group.Bits)
            {
                float along = WindVolumeVisualizer.WrapAlong(bit.BaseAlong, offset, bit.Extent);
                bit.T.localPosition = swirl * bit.BasePerp + group.Axis * along;
                bit.T.localRotation = Quaternion.AngleAxis(bit.Spin * seconds, bit.SpinAxis);
            }
        }

        private void EnsureMaterials()
        {
            if (materials != null) return;
            var colors = new[]
            {
                new Color(0.36f, 0.62f, 0.25f), new Color(0.52f, 0.74f, 0.30f), new Color(0.24f, 0.46f, 0.22f),
                new Color(0.96f, 0.96f, 0.92f), new Color(0.46f, 0.32f, 0.20f),
            };
            materials = new Material[colors.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                materials[i] = CardRushDraw.Opaque("StormWind_" + i, colors[i]);
                owned.Add(materials[i]);
            }
        }

        public void Dispose()
        {
            foreach (var o in owned)
            {
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            }
            owned.Clear();
            groups.Clear();
            materials = null;
        }
    }
}
