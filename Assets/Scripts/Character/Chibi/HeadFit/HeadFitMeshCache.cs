using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>얼굴형에 맞춘 메시를 나눠 쓴다. 같은 (원본, 머리카락, 얼굴형)은 메시 하나이고, 마지막으로 쓰던 사람이 놓으면 지운다.</summary>
    public sealed class HeadFitMeshCache
    {
        public static readonly HeadFitMeshCache Shared = new HeadFitMeshCache();

        /// <param name="Hair">머리카락 위에 쓰는 물건이면 그 머리카락, 아니면 null.</param>
        public readonly struct Key : IEquatable<Key>
        {
            public readonly Mesh Source;
            public readonly string Hair;
            public readonly HeadShape Shape;
            private readonly int hash;   // 원본이 먼저 내려가도 놓을 때 같은 항목을 찾게 만들 때 정해 둔다

            public Key(Mesh source, string hair, HeadShape shape)
            {
                Source = source;
                Hair = hair;
                Shape = shape;
                hash = HashCode.Combine(source.GetInstanceID(), hair, shape);
            }

            public bool Equals(Key other) => ReferenceEquals(Source, other.Source) && Hair == other.Hair && Shape == other.Shape;
            public override bool Equals(object obj) => obj is Key other && Equals(other);
            public override int GetHashCode() => hash;
        }

        private sealed class Entry
        {
            public Mesh Mesh;
            public int Users;
        }

        private readonly Dictionary<Key, Entry> entries = new Dictionary<Key, Entry>();

        public int Count => entries.Count;

        public Mesh Acquire(Key key, Func<Mesh> build)
        {
            if (!entries.TryGetValue(key, out var entry) || entry.Mesh == null)
            {
                entry = new Entry { Mesh = build() };
                entries[key] = entry;
            }
            entry.Users++;
            return entry.Mesh;
        }

        public void Release(Key key)
        {
            if (!entries.TryGetValue(key, out var entry) || --entry.Users > 0) return;
            entries.Remove(key);
            if (entry.Mesh == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(entry.Mesh);
            else UnityEngine.Object.DestroyImmediate(entry.Mesh);
        }
    }
}
