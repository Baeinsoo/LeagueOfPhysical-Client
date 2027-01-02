using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁 — 모두 쏘고 나면 남의 화살을 못 쏜 순서로 하나씩 보여 준다. 활에서 날아와 꽂히고 "이름 점수"가 뜬다.
    /// 세트 맵은 남의 화살이 바로 보이므로(<see cref="ArcheryArrowView"/>) 여기서는 몇 발 쐈는지만 센다.
    /// 언제 꽂히는지는 서버와 같은 시간표(<see cref="ArcheryResultShow"/>)를 따른다. 점수는 이미 정해져 있고 그림만 그린다.
    /// </summary>
    public sealed class ArcheryRevealView : ILateTickable, System.IDisposable
    {
        private sealed class Shown
        {
            public ArcheryRoundPlacement Placement;
            public int Wave;
            public float LandAt;
            public bool Shot, Landed;
            public Vector3 From;
            public Vector2 Offset;
            public GameObject Arrow;
            public Quaternion Rotation;
        }

        private readonly ArcheryCourse course;
        private readonly ArcheryWorld world;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryShootOffResultTracker tracker;
        private readonly ArcheryPlankBoard board;
        private readonly ArcheryShootOffReactionView reactionView;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly ArcheryTargetWobble wobble;
        private readonly ArcheryTargetClock targetClock;
        private readonly ArcheryFeelSettings feel;
        private readonly IPlayerContext playerContext;
        private readonly IArcherySound sound;

        private readonly List<Shown> arrows = new List<Shown>();
        private readonly Queue<ArcheryScorePop> pops = new Queue<ArcheryScorePop>();
        private readonly Dictionary<Color, Material[]> materials = new Dictionary<Color, Material[]>();
        private readonly List<ArcheryTarget> targets = new List<ArcheryTarget>();
        private readonly HashSet<(string shooter, long fireTick)> seen = new HashSet<(string, long)>();
        private readonly Dictionary<(string shooter, int round), int> shots = new Dictionary<(string, int), int>();
        private Mesh mesh;
        private int seenVersion;

        public ArcheryRevealView(ArcheryCourse course, ArcheryWorld world, GameFramework.Runner.IRunner runner,
                                 ArcheryShootOffResultTracker tracker, ArcheryPlankBoard board,
                                 ArcheryShootOffReactionView reactionView, ArcheryShootOffCameraRig cameraRig,
                                 ArcheryTargetWobble wobble, ArcheryTargetClock targetClock, ArcheryFeelSettings feel,
                                 IPlayerContext playerContext, IArcherySound sound)
        {
            this.targetClock = targetClock;
            this.course = course; this.world = world; this.runner = runner; this.tracker = tracker; this.board = board;
            this.reactionView = reactionView; this.cameraRig = cameraRig; this.wobble = wobble; this.feel = feel;
            this.playerContext = playerContext; this.sound = sound;
        }

        /// <summary>남의 화살이 꽂히거나 빗나간 자리에 띄울 이름과 점수 하나를 꺼낸다.</summary>
        public bool TryTakePop(out ArcheryScorePop pop) => pops.TryDequeue(out pop);

        /// <summary>그 라운드에 화살을 쐈나.</summary>
        public bool HasShot(string id, int round) => ShotCount(id, round) > 0;

        /// <summary>그 라운드에 몇 발을 쐈나.</summary>
        public int ShotCount(string id, int round) => shots.TryGetValue((id, round), out int count) ? count : 0;

        public void LateTick()
        {
            if (course.IsShootOff == false || runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            long start = world.GameplayStartTick;
            foreach (var shot in world.Shots)
            {
                if (seen.Add((shot.ShooterId, shot.FireTick)))
                {
                    int round = course.IndexAt(shot.FireTick, start);
                    shots[(shot.ShooterId, round)] = Mathf.Min(course.ArrowsPerStand, ShotCount(shot.ShooterId, round) + 1);
                }
            }
            if (course.IsSetLanes)
            {
                return;
            }
            if (tracker.Version != seenVersion)
            {
                seenVersion = tracker.Version;
                Clear();
                Plan();
            }
            if (arrows.Count == 0)
            {
                return;
            }
            int wave = arrows[0].Wave;
            course.Fill(targets, wave, start);
            if (targets.Count == 0)
            {
                return;
            }
            bool visible = cameraRig.HidesTarget == false
                && wave >= ArcheryTargetView.DrawnStep(course, (long)System.Math.Floor(renderTick), start, cameraRig.OnStage);
            Vector3 center = ArcheryTargetMotion.PositionAt(targets[0], targetClock.At(wave, renderTick), (float)interval);
            bool late = tracker.IsShowing(renderTick) == false;   // 다음 라운드가 섰다 — 못 보여 준 화살은 소리도 점수도 내지 않는다
            foreach (var a in arrows)
            {
                if (late && a.Landed == false)
                {
                    a.Landed = true;
                    if (a.Arrow != null) { Object.Destroy(a.Arrow); a.Arrow = null; }
                }
                Step(a, targets[0], center, visible);
            }
        }

        //  못 쏜 사람부터 잘 쏜 사람 순서로.
        private void Plan()
        {
            var byRank = tracker.ByRank;
            for (int i = byRank.Count - 1; i >= 0; i--)
            {
                if (byRank[i].ShooterId == playerContext.entityId)
                {
                    continue;
                }
                int wave = tracker.Current.roundIndex;
                arrows.Add(new Shown
                {
                    Placement = byRank[i], Wave = wave, Offset = byRank[i].FaceOffset,
                    Shot = byRank[i].Hit || HasShot(byRank[i].ShooterId, wave),
                });
            }
            for (int i = 0; i < arrows.Count; i++)
            {
                var a = arrows[i];
                a.LandAt = tracker.OpenedAt + ArcheryResultShow.RevealAt(i, arrows.Count);
                if (a.Placement.Hit == false)
                {
                    //  빗나간 자리는 따로 안 온다 — 과녁 바로 옆을 스쳐 보낸다.
                    float angle = i * 2.4f + a.Wave;
                    a.Offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (course.FaceRadiusAt(a.Wave) * 1.25f);
                }
            }
        }

        private void Step(Shown a, in ArcheryTarget target, Vector3 center, bool visible)
        {
            float k = 1f - (a.LandAt - Time.time) / ArcheryResultShow.FlightSeconds;
            if (k <= 0f || (a.Landed && a.Arrow == null))
            {
                return;
            }
            Vector3 right = ArcheryTargetMotion.ShooterRightAxis(target.Facing);
            Vector3 offset = right * a.Offset.x + Vector3.up * a.Offset.y;
            if (a.Arrow == null && a.Shot)
            {
                a.From = reactionView.TryGetSeat(a.Placement.ShooterId, out var seat)
                    ? seat + Vector3.up * 1.1f - target.Facing * 0.6f : center + target.Facing * course.StandDistanceAt(a.Wave);
                a.Rotation = Quaternion.LookRotation(center + offset - a.From);
                a.Arrow = ArcheryShapeBuilder.Place("RevealedArrow", null, mesh != null ? mesh : mesh = ArcheryArrowMesh.BuildToy(),
                                                    MaterialsOf(ArcheryPlankColors.Of(board.Ids, a.Placement.ShooterId, playerContext.entityId)));
            }
            if (a.Landed == false && k >= 1f)
            {
                Land(a, center + offset, target.Facing);
                if (a.Arrow == null) { return; }
            }
            if (a.Arrow == null)
            {
                return;
            }
            if (a.Arrow.activeSelf != visible) { a.Arrow.SetActive(visible); }
            if (a.Landed)
            {
                Quaternion swing = wobble.RotationOf(a.Wave, target.SlotIndex, target.Facing, feel.wobbleYaw, feel.wobbleRoll);
                a.Arrow.transform.SetPositionAndRotation(center + swing * offset, swing * a.Rotation);
                return;
            }
            Vector3 to = center + offset;
            float lift = (to - a.From).magnitude * 0.012f;
            Vector3 along = to - a.From + Vector3.up * (Mathf.Cos(k * Mathf.PI) * Mathf.PI * lift);
            a.Arrow.transform.SetPositionAndRotation(Vector3.Lerp(a.From, to, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * lift),
                                                     Quaternion.LookRotation(along));
        }

        private void Land(Shown a, Vector3 at, Vector3 facing)
        {
            a.Landed = true;
            pops.Enqueue(new ArcheryScorePop(a.Placement.ShooterId, a.Placement.Hit ? a.Placement.Points : 0,
                                             at + facing * 0.2f + Vector3.up * 0.25f));
            if (a.Placement.Hit)
            {
                wobble.Kick(a.Wave, 0, (a.Offset.x > 0f ? -1f : 1f) * feel.wobbleOtherKick);
                sound.Play(ArcherySfx.CliffThunk, 0.33f);
            }
            else if (a.Arrow != null)
            {
                Object.Destroy(a.Arrow);
                a.Arrow = null;
            }
        }

        private Material[] MaterialsOf(Color fletch)
        {
            if (materials.TryGetValue(fletch, out var set) == false)
            {
                materials[fletch] = set = ArcheryArrowMesh.BuildToyMaterials(fletch);
            }
            return set;
        }

        private void Clear()
        {
            foreach (var a in arrows)
            {
                if (a.Arrow != null) { Object.Destroy(a.Arrow); }
            }
            arrows.Clear();
        }

        public void Dispose()
        {
            Clear();
            foreach (var set in materials.Values)
            {
                foreach (var material in set) { Object.Destroy(material); }
            }
            materials.Clear();
            if (mesh != null) { Object.Destroy(mesh); mesh = null; }
        }
    }
}
