using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    public readonly struct ArcheryCrowdSeat
    {
        public readonly Vector3 Position;
        public readonly int Shirt;
        public readonly int Skin;
        public readonly float Phase;
        public readonly Quaternion Facing;

        public ArcheryCrowdSeat(Vector3 position, int shirt, int skin, float phase, Quaternion facing)
        {
            Position = position;
            Shirt = shirt;
            Skin = skin;
            Phase = phase;
            Facing = facing;
        }
    }

    public readonly struct ArcheryCrowdBox
    {
        public readonly Vector3 Center;
        public readonly Vector3 Size;
        public readonly Quaternion Rotation;

        public ArcheryCrowdBox(Vector3 center, Vector3 size, Quaternion rotation)
        {
            Center = center;
            Size = size;
            Rotation = rotation;
        }
    }

    /// <summary>
    /// 절벽 양궁의 관중석. 배치는 고정 씨앗으로 뽑는다 — 어느 클라에서나 같은 관중석이 보인다.
    /// </summary>
    public sealed class ArcheryCrowdLayout
    {
        private const int Seed = 20260928;

        public static readonly Color BooGray = Hex(0x6B6470);

        private readonly List<ArcheryCrowdSeat> seats = new List<ArcheryCrowdSeat>();
        private readonly List<ArcheryCrowdBox> steps = new List<ArcheryCrowdBox>();
        private readonly List<ArcheryCrowdBox> volumes = new List<ArcheryCrowdBox>();

        public IReadOnlyList<ArcheryCrowdSeat> Seats => seats;
        public IReadOnlyList<ArcheryCrowdBox> Steps => steps;
        public IReadOnlyList<ArcheryCrowdBox> Volumes => volumes;
        public Vector3 Right { get; private set; }

        /// <summary>
        /// 멀찍이 앞쪽 양옆에 네 줄. 겨누는 동안 과녁 옆으로 보인다.
        /// </summary>
        public static ArcheryCrowdLayout BuildFestival(Vector3 shooterPosition, Vector3 forward)
        {
            const int rows = 4, perRow = 13;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            var layout = new ArcheryCrowdLayout { Right = ArcheryTargetMotion.ShooterRightAxis(-forward) };
            var boxRotation = Quaternion.LookRotation(forward);
            var random = new System.Random(Seed);
            foreach (int side in new[] { -1, 1 })
            {
                var facing = Quaternion.LookRotation(-layout.Right * side);
                for (int row = 0; row < rows; row++)
                {
                    float top = 0.7f + row * 0.95f;
                    Vector3 rowCenter = shooterPosition + layout.Right * (side * (20f + row * 1.7f)) + forward * 39.4f;
                    layout.steps.Add(new ArcheryCrowdBox(rowCenter + Vector3.up * (top * 0.5f), new Vector3(1.7f, top, 28f), boxRotation));
                    layout.volumes.Add(new ArcheryCrowdBox(rowCenter + Vector3.up * (top + 1.1f), new Vector3(1.7f, 2.2f, 28f), boxRotation));
                    for (int i = 0; i < perRow; i++)
                    {
                        Vector3 feet = shooterPosition + layout.Right * (side * (19.5f + row * 1.7f + i * 0.1f))
                                       + forward * (27.4f + i * 1.95f + row % 2 * 0.9f) + Vector3.up * top;
                        layout.seats.Add(new ArcheryCrowdSeat(feet, random.Next(FestivalShirts.Length), random.Next(FestivalSkins.Length),
                                                              (float)random.NextDouble() * Mathf.PI * 2f, facing));
                    }
                }
            }
            return layout;
        }

        public static readonly Color[] FestivalShirts = { Hex(0x4F8FC9), Hex(0xE0705A), Hex(0xF0C04A), Hex(0x6BB06A), Hex(0xA879C4), Hex(0xFFF3DC) };
        public static readonly Color[] FestivalSkins = { Hex(0xFFD9B5), Hex(0xF0BD92), Hex(0xC98D62) };
        public static readonly Color[] FestivalHats = { Hex(0x5A3A22), Hex(0x2F2A35), Hex(0xC98A3A), Hex(0x3F8A52), Hex(0xD9583F) };

        /// <summary>아직 화살을 안 맞은 사람 중 <paramref name="at"/>에 가장 가까운 사람. 없으면 −1.</summary>
        public static int NearestFree(IReadOnlyList<Vector3> points, System.Func<int, bool> taken, Vector3 at)
        {
            int best = -1;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                if (taken(i))
                {
                    continue;
                }
                float sqr = (points[i] - at).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }
            return best;
        }

        private static Color Hex(int rgb)
            => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
