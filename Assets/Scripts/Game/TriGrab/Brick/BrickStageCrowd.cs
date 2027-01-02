using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 장독 와장창 관중 — 도깨비 마을 주민 열 종. 앞줄은 가장 매끈한 모델, 둘째 줄은 중간, 그 뒤는 단순한 모델로 앉힌다.
    /// 부채꼴마다 두 패로 합쳐 한 번에 그리고 패마다 들썩 박자가 다르다. 저승사자는 앞줄에만 띄엄띄엄 앉아, 뛰지 않고 그 자리에서 손뼉만 친다.
    /// </summary>
    public sealed class BrickStageCrowd : IDisposable
    {
        public const string Folder = "TriGrab/Crowd/";

        public enum Kind { Reaper, Imp, Brute, Fox, Maiden, Egg, Tiger, Haetae, Sage, Toad }
        public const int Kinds = 10;

        /// <summary>한 사람 자리. 각도는 뿌리 안(내 자리 쪽이 0), 줄은 앞에서부터.</summary>
        public readonly struct Seat
        {
            public readonly Kind Kind;
            public readonly int Row;
            public readonly float Angle, Radius, Scale, Turn;
            public readonly bool Cheering;

            public Seat(Kind kind, int row, float angle, float radius, float scale, float turn, bool cheering)
            {
                Kind = kind; Row = row; Angle = angle; Radius = radius; Scale = scale; Turn = turn; Cheering = cheering;
            }
        }

        /// <summary>둘레를 나눈 부채꼴 수. 파도(폭 약 0.24 라디안)가 묶음 하나보다 넓게.</summary>
        private const int Groups = 30;
        private const int ReaperArcs = 6;
        private const float Spacing = 0.8f, CameraGap = BrickStagePlace.CameraGap + 0.06f;
        /// <summary>돌문이 맨 앞줄에서 차지하는 반폭(m, 사람 반폭까지). 둘째 줄부터는 문 뒤로 앉는다.</summary>
        private const float GateHalfWidth = 1.9f;
        private const int ReaperEvery = 7;
        /// <summary>환호가 이보다 크면 저승사자가 손뼉을 친다.</summary>
        private const float ClapFrom = 0.08f;
        private const float ClapsPerSecond = 3.2f;

        private sealed class Group
        {
            public Transform Node;
            public float Angle;
            public readonly List<(Transform node, float phase)> Beats = new List<(Transform, float)>();
        }

        private readonly List<Group> groups = new List<Group>();
        private readonly List<GameObject[]> reapers = new List<GameObject[]>();
        private readonly List<Mesh> merged = new List<Mesh>();
        private readonly Dictionary<string, Mesh> models = new Dictionary<string, Mesh>();
        private Material material;
        private int detail;

        public int Count { get; private set; }
        public int GroupCount => groups.Count;
        public float GroupAngle(int g) => groups[g].Angle;

        /// <summary>누가 어디에 앉는지. 같은 경기장이면 언제나 같다.</summary>
        public static List<Seat> Plan(float standRadius)
        {
            var seats = new List<Seat>();
            var below = new List<Seat>();
            uint seed = 977u;
            for (int row = 0; row < BrickStagePlace.StandRows; row++)
            {
                float r = standRadius + (row + 0.5f) * BrickStagePlace.StandStep;
                int around = Mathf.FloorToInt(Mathf.PI * 2f * r / Spacing);
                var line = new List<Seat>();
                int sinceReaper = ReaperEvery / 2;
                for (int i = 0; i < around; i++)
                {
                    float a = Wrap((i + (row % 2) * 0.5f) / around * Mathf.PI * 2f);
                    if (Mathf.Abs(a) < CameraGap || (row == 0 && Mathf.Abs(Wrap(a - BrickStagePlace.GateAngle)) * r < GateHalfWidth)) continue;
                    Kind kind;
                    if (row == 0 && ++sinceReaper >= ReaperEvery) { kind = Kind.Reaper; sinceReaper = 0; }
                    else kind = Pick(ref seed, a, line, below);
                    float scale = 0.9f + Rand(ref seed) * 0.16f, turn = (Rand(ref seed) - 0.5f) * 30f;
                    line.Add(new Seat(kind, row, a, r, scale, turn, Rand(ref seed) < 0.6f));
                }
                seats.AddRange(line);
                below = line;
            }
            return seats;
        }

        //  옆 사람과 바로 앞줄 사람과는 다른 종으로.
        private static Kind Pick(ref uint seed, float angle, List<Seat> line, List<Seat> below)
        {
            for (int tries = 0; ; tries++)
            {
                var k = (Kind)Mathf.Min(Kinds - 1, Mathf.FloorToInt(Rand(ref seed) * Kinds));
                if (k == Kind.Reaper) continue;
                if (line.Count > 0 && line[line.Count - 1].Kind == k) continue;
                if (tries < 20 && line.Count > 1 && line[line.Count - 2].Kind == k) continue;
                if (tries < 20 && below.Exists(s => s.Kind == k && Mathf.Abs(Wrap(s.Angle - angle)) * s.Radius < Spacing)) continue;
                return k;
            }
        }

        /// <param name="rich">끄면 앞줄만 중간 모델, 나머지는 단순한 모델로 앉힌다(설정의 효과 끄기).</param>
        public void Build(Transform parent, float standRadius, bool rich = true)
        {
            Clear();
            if (material == null)
            {
                material = BrickStagePlace.Calm("BrickStage_Crowd", Resources.Load<Texture2D>(Folder + "Crowd"), new Color(1f, 1.03f, 1.14f));
                //  명암은 그림에 이미 그려져 있어 게임 빛은 옅게만 더한다.
                if (material.HasProperty("_ShadowColor")) material.SetColor("_ShadowColor", BrickWallLook.Hex("#d3d4f0"));
                if (material.HasProperty("_Softness")) material.SetFloat("_Softness", 0.2f);
                if (material.HasProperty("_Gloss")) material.SetFloat("_Gloss", 0f);
                if (material.HasProperty("_RimStrength")) material.SetFloat("_RimStrength", 0.12f);
                foreach (var m in Resources.LoadAll<Mesh>(Folder + "Crowd")) models[m.name] = m;
            }
            detail = rich ? 0 : 1;
            var seats = Plan(standRadius);
            Count = seats.Count;
            var people = new List<CombineInstance>[Groups * 2];
            var clappers = new List<Seat>[ReaperArcs];
            for (int i = 0; i < seats.Count; i++)
            {
                var s = seats[i];
                if (s.Kind == Kind.Reaper)
                {
                    int arc = Slice(s.Angle, ReaperArcs);
                    (clappers[arc] ??= new List<Seat>()).Add(s);
                    continue;
                }
                int at = Slice(s.Angle, Groups) * 2 + i % 2;
                (people[at] ??= new List<CombineInstance>()).Add(Place(s, ModelOf(s, s.Cheering ? "Up" : "Rest")));
            }

            uint seed = 4211u;
            for (int g = 0; g < Groups; g++)
            {
                if (people[g * 2] == null && people[g * 2 + 1] == null) continue;
                var group = new Group { Node = CardRushDraw.Node("Crowd" + g, parent).transform, Angle = -Mathf.PI + (g + 0.5f) * 2f * Mathf.PI / Groups };
                for (int h = 0; h < 2; h++)
                {
                    if (people[g * 2 + h] == null) continue;
                    var beat = CardRushDraw.Node("Beat" + h, group.Node).transform;
                    group.Beats.Add((beat, Rand(ref seed) * Mathf.PI * 2f + h * 2.2f));
                    Show("People", beat, people[g * 2 + h]);
                }
                groups.Add(group);
            }

            foreach (var list in clappers)
            {
                if (list == null) continue;
                var poses = new GameObject[3];
                for (int p = 0; p < 3; p++)
                {
                    var parts = new List<CombineInstance>();
                    //  평소엔 막대를 든 채로, 손뼉은 벌린 모양과 모은 모양을 번갈아.
                    foreach (var s in list) parts.Add(Place(s, ModelOf(s, p == 0 ? "Up" : p == 1 ? "Rest" : "Clap")));
                    poses[p] = Show("Reapers" + p, parent, parts);
                }
                reapers.Add(poses);
            }
            Animate(0f, 0f, 0f, _ => 0f);
        }

        /// <param name="excite">환호 0~1.</param>
        /// <param name="clap">막판 박수 높이(m).</param>
        /// <param name="liftOf">부채꼴 각도마다의 파도 높이(m). 박수는 따로 더한다.</param>
        public void Animate(float now, float excite, float clap, Func<float, float> liftOf)
        {
            foreach (var g in groups)
            {
                //  박수·파도는 부채꼴째, 쉼 들썩·환호는 패마다 다른 박자로.
                g.Node.localPosition = new Vector3(0f, clap + liftOf(g.Angle), 0f);
                foreach (var (node, phase) in g.Beats)
                {
                    float rate = 1f + 0.18f * Mathf.Sin(phase * 3.1f);
                    node.localPosition = new Vector3(0f, 0.02f * (1f + Mathf.Sin(now * 3f * rate + phase)) + excite * 0.15f * Mathf.Abs(Mathf.Sin(now * 11f * rate + phase)), 0f);
                }
            }
            bool clapping = excite > ClapFrom || clap > 0f;
            for (int i = 0; i < reapers.Count; i++)
            {
                int pose = !clapping ? 0 : Mathf.Repeat(now * ClapsPerSecond + i * 0.17f, 1f) < 0.5f ? 1 : 2;
                for (int p = 0; p < 3; p++) if (reapers[i][p].activeSelf != (p == pose)) reapers[i][p].SetActive(p == pose);
            }
        }

        /// <summary>지금 저승사자들의 모양(0 막대, 1 손 벌림, 2 손 모음. 시험용).</summary>
        public int ReaperPose(int arc) => Array.FindIndex(reapers[arc], g => g.activeSelf);

        public static string ModelName(Kind kind, int row, string pose) => row == 0 ? $"{kind}_{pose}_Near" : row == 1 ? $"{kind}_{pose}_Mid" : $"{kind}_Up_Far";

        private Mesh ModelOf(Seat s, string pose) => models.TryGetValue(ModelName(s.Kind, s.Kind == Kind.Reaper ? s.Row : s.Row + detail, pose), out var m) ? m : null;

        private static CombineInstance Place(Seat s, Mesh mesh)
        {
            var at = new Vector3(Mathf.Sin(s.Angle) * s.Radius, BrickStagePlace.RowHeight(s.Row), Mathf.Cos(s.Angle) * s.Radius);
            var face = Quaternion.Euler(0f, s.Angle * Mathf.Rad2Deg + 180f + s.Turn, 0f);
            return new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(at, face, Vector3.one * s.Scale) };
        }

        private GameObject Show(string name, Transform parent, List<CombineInstance> parts)
        {
            parts.RemoveAll(p => p.mesh == null);
            var mesh = new Mesh { name = "BrickStage_Crowd", hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true, false);
            mesh.UploadMeshData(UnityEngine.Application.isPlaying);
            merged.Add(mesh);
            return BrickWallLook.MeshObject(name, parent, mesh, material, Vector3.zero, Quaternion.identity, Vector3.one);
        }

        //  뿌리 안 각도(-π~π) → 부채꼴 번호.
        private static int Slice(float a, int slices) => Mathf.Clamp(Mathf.FloorToInt((a + Mathf.PI) / (2f * Mathf.PI) * slices), 0, slices - 1);
        private static float Wrap(float a) => Mathf.Atan2(Mathf.Sin(a), Mathf.Cos(a));

        private static float Rand(ref uint s)
        {
            s = s * 1664525u + 1013904223u;
            return ((s >> 8) & 0xFFFF) / 65536f;
        }

        /// <summary>지은 것을 지운다. 그림 뿌리의 자식은 주인이 지운다.</summary>
        public void Clear()
        {
            foreach (var m in merged) BrickWallLook.Kill(m);
            merged.Clear();
            groups.Clear();
            reapers.Clear();
            Count = 0;
        }

        public void Dispose()
        {
            Clear();
            BrickWallLook.Kill(material);
            material = null;
            models.Clear();
        }
    }
}
