using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 날아가는 화살을 그린다. <b>시뮬과 같은 식에 같은 시각을 넣으므로</b> 그림과 계산이 어긋나지 않는다.
    /// 화살은 엔티티가 아니라서 뷰가 직접 월드의 발사 목록을 읽는다.
    /// </summary>
    public class ArcheryArrowView : ILateTickable, System.IDisposable
    {
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryWorld world;
        private readonly ArcheryConsumed consumed;
        private readonly ArcheryArrowStickSystem stickSystem;
        private readonly ArcheryCourse course;
        private const float NearCameraMeters = 2f;
        private readonly ArcheryArrowLandings landings;
        private readonly ArcheryTargetWobble wobble;
        private readonly ArcheryTargetClock targetClock;
        private readonly ArcheryFeelSettings feel;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryPlankBoard board;

        //  로빈 후드로 쪼개진 화살 — 한 화살은 한 번만 쪼개진다.
        private readonly HashSet<(string, long)> split = new HashSet<(string, long)>();
        private readonly List<(string, long)> splitKeys = new List<(string, long)>();
        private readonly List<Vector3> splitOffsets = new List<Vector3>();
        private readonly List<bool> splitDone = new List<bool>();

        //  화살을 처음 본 순간 이미 흘러 있던 시간(초). 남의 화살은 소식이 늦어 0이 아니다.
        private readonly Dictionary<(string shooterId, long fireTick), float> firstSeenSeconds =
            new Dictionary<(string, long), float>();
        private readonly HashSet<(string, long)> seenKeys = new HashSet<(string, long)>();

        //  꼬리선. 빠른 화살(20m에 0.2초)은 몇 프레임만 그려져 눈에 안 걸린다 — 지나온 길을 선으로
        //  남겨 궤적이 보이게 한다(총알의 예광탄과 같은 역할).
        private const float TrailSeconds = 0.18f;
        private const int TrailPoints = 12;
        private readonly Dictionary<(string shooterId, long fireTick), LineRenderer> trails =
            new Dictionary<(string, long), LineRenderer>();
        private readonly HashSet<(string, long)> trailLive = new HashSet<(string, long)>();
        private Material _trailMaterial;
        private Material _cupMaterial;

        //  안 사라지는 과녁(사거리·한 발 승부)에 꽂힌 화살. 월드의 발사 목록은 3초 뒤 화살을 지우지만
        //  과녁은 그보다 오래 서 있다 — 여러 발이 한 과녁에 꽂혀 있는 것 자체가 보여 줄 내용이라,
        //  과녁이 내려갈 때까지 뷰가 따로 들고 있는다.
        private readonly Dictionary<(string shooterId, long fireTick), StuckArrow> stuck =
            new Dictionary<(string, long), StuckArrow>();
        private readonly List<(string, long)> unstuck = new List<(string, long)>();

        private readonly struct StuckArrow
        {
            public readonly GameObject Arrow;
            public readonly ArcheryTarget Target;
            public readonly int Wave;
            public readonly int Slot;
            public readonly Vector3 OffsetFromTarget;
            public readonly Quaternion Rotation;

            public StuckArrow(GameObject arrow, ArcheryTarget target, int wave, int slot, Vector3 offsetFromTarget)
            {
                Arrow = arrow;
                Rotation = arrow.transform.rotation;
                Target = target;
                Wave = wave;
                Slot = slot;
                OffsetFromTarget = offsetFromTarget;
            }
        }

        // 목록의 자리(index)로 화살을 알아보면 안 된다 — 수명이 다한 화살이 빠지면 뒤 화살들의
        // 자리가 앞으로 당겨져서, 남아 있는 화살이 남의 궤적으로 순간이동한다.
        // 쏜 사람과 쏜 틱은 절대 안 바뀌므로 그 둘을 이름으로 쓴다.
        private readonly Dictionary<(string shooterId, long fireTick), GameObject> drawn =
            new Dictionary<(string, long), GameObject>();
        private readonly List<(string, long)> stale = new List<(string, long)>();

        //  빗나가 땅·벽에 꽂힌 화살. 이 목록은 world.Shots의 수명(3초)과 **따로 논다** —
        //  조준선이 없어진 뒤로 "내 화살이 어디 떨어졌나"가 거리별 낙차를 익히는 유일한 단서라,
        //  화살이 사라지기 전에 눈으로 확인할 시간이 있어야 한다.
        private readonly Dictionary<(string shooterId, long fireTick), LandedArrow> landed =
            new Dictionary<(string, long), LandedArrow>();
        private readonly List<(string, long)> expired = new List<(string, long)>();

        //  꽂힌 자리에 이만큼 남는다(초). 90m 과녁이 화면에서 작으므로 넉넉히 준다.
        private const float LandedSeconds = 6f;

        //  Character는 뺀다 — 화살이 사수 눈높이에서 나가므로 넣으면 제 몸에 바로 꽂히고,
        //  옆 레인 사수 몸에도 걸린다. 과녁은 콜라이더가 없어 여기 안 걸린다(판정은 시뮬이 한다).
        private readonly int worldLayerMask = LayerMask.GetMask("Default");

        private readonly struct LandedArrow
        {
            public readonly GameObject Arrow;
            public readonly float RemoveAtTime;

            public LandedArrow(GameObject arrow, float removeAtTime)
            {
                Arrow = arrow;
                RemoveAtTime = removeAtTime;
            }
        }


        public ArcheryArrowView(GameFramework.Runner.IRunner runner, ArcheryWorld world,
                                ArcheryConsumed consumed, ArcheryArrowStickSystem stickSystem,
                                ArcheryCourse course, ArcheryArrowLandings landings,
                                ArcheryShootOffCameraRig cameraRig, ArcheryTargetWobble wobble, ArcheryTargetClock targetClock,
                                ArcheryFeelSettings feel, IPlayerContext playerContext, ArcheryPlankBoard board)
        {
            this.board = board;
            this.targetClock = targetClock;
            this.playerContext = playerContext;
            this.wobble = wobble;
            this.feel = feel;
            this.cameraRig = cameraRig;
            this.runner = runner;
            this.world = world;
            this.consumed = consumed;
            this.stickSystem = stickSystem;
            this.course = course;
            this.landings = landings;
            landings.Withdrawn += Withdraw;
        }


        //  화살마다 메시·재질을 새로 만들면 계속 쌓인다 — 한 벌을 돌려 쓴다.
        private Mesh _arrowMesh;
        private Material[] _arrowMaterials;

        private Mesh ArrowMesh()
        {
            if (_arrowMesh == null)
            {
                _arrowMesh = course.IsShootOff ? ArcheryArrowMesh.BuildToy() : ArcheryArrowMesh.Build();
            }
            return _arrowMesh;
        }

        //  순서는 ArcheryArrowMesh의 부분 번호(대·촉·깃)와 같다.
        private Material[] ArrowMaterials()
        {
            if (_arrowMaterials == null)
            {
                _arrowMaterials = course.IsShootOff ? ArcheryArrowMesh.BuildToyMaterials(ArcheryPlankColors.Mine) : ArcheryArrowMesh.BuildMaterials();
            }
            return _arrowMaterials;
        }

        //  세트 맵은 모두의 화살이 나란한 레인에 바로 보인다. 누구 것인지는 깃과 꽁무니 공의 색으로 안다.
        private readonly Dictionary<Color, Material[]> _ownerMaterials = new Dictionary<Color, Material[]>();
        private Mesh _tailMesh;

        private void DressByOwner(GameObject arrow, MeshRenderer renderer, string shooterId)
        {
            Color color = ArcheryPlankColors.Of(board.Ids, shooterId, playerContext.entityId);
            if (_ownerMaterials.TryGetValue(color, out var materials) == false)
            {
                _ownerMaterials[color] = materials = ArcheryArrowMesh.BuildToyMaterials(color);
            }
            renderer.sharedMaterials = materials;
            _tailMesh = _tailMesh != null ? _tailMesh : ArcheryArrowMesh.BuildToyTail();
            ArcheryShapeBuilder.Place("tail", arrow.transform, _tailMesh, materials[materials.Length - 1]);
        }

        public void LateTick()
        {
            if (runner?.tickUpdater == null)
            {
                return;   // 씬 진입 초기거나 언로드 도중 — 러너가 아직/더 이상 안 물려 있다
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;

            //  목록에서 사라진 화살의 "박혔다" 기록을 계속 들고 있을 이유가 없다.
            consumed.ForgetArrowsBefore(
                (long)renderTick - (long)(ArcheryTrajectory.LifetimeSeconds / interval) - 1);

            RemoveExpiredLandedArrows();
            UpdateStuckArrows(renderTick, (float)interval);
            int drawnStep = ArcheryTargetView.DrawnStep(course, (long)System.Math.Floor(renderTick), world.GameplayStartTick);
            foreach (var s in stuck.Values)
            {
                //  과녁과 같이 치운다 — 지난 라운드 과녁이 내려가면 거기 꽂힌 화살도.
                bool stuckShown = cameraRig.HidesTarget == false && (course.IsShootOff == false || s.Wave >= drawnStep);
                if (s.Arrow != null && s.Arrow.activeSelf != stuckShown) { s.Arrow.SetActive(stuckShown); }
            }

            var shots = world.Shots;
            var alive = new HashSet<(string, long)>();
            trailLive.Clear();
            seenKeys.Clear();

            for (int i = 0; i < shots.Count; i++)
            {
                var key = (shots[i].ShooterId, shots[i].FireTick);
                seenKeys.Add(key);
                bool mine = shots[i].ShooterId == playerContext.entityId;
                if (course.IsShootOff && course.IsSetLanes == false && mine == false)
                {
                    continue;   // 한 발 맵: 남의 화살은 모두 쏜 뒤에 하나씩 보여 준다(ArcheryRevealView)
                }

                float seconds = (float)((renderTick - shots[i].FireTick) * interval);
                if (seconds < 0f)
                {
                    seconds = 0f;   // 아직 떠나기 전 프레임 — 출발점에 둔다
                }
                float firstSeen = FirstSeenSecondsOf(key, seconds);

                //  꽂혔는지는 틱 시스템이 정한다 — 뷰는 그 결과를 읽어 과녁에 붙여 그릴 뿐이다.
                bool hasImpact = stickSystem.TryGetImpact(shots[i].ShooterId, shots[i].FireTick, out var impact);
                ArcheryTarget target = default;
                bool hasTarget = hasImpact && stickSystem.TryGetTarget(impact.Wave, impact.Slot, out target);
                bool consumedOnHit = hasTarget == false || ArcheryHitRules.ConsumedOnHit(target);
                if (ArcheryArrowDisplay.HideConfirmedHit(
                        consumed.IsArrowGone(shots[i].ShooterId, shots[i].FireTick), hasImpact, consumedOnHit))
                {
                    continue;   // 과녁과 함께 사라졌다 — 계속 날아가는 그림은 거짓말이다
                }

                if (landed.ContainsKey(key))
                {
                    continue;   // 이미 땅·벽에 꽂혔다 — 그 그림은 landed가 따로 들고 있다
                }

                //  꼬리선: 꽂힌 뒤에도 꼬리가 과녁까지 빨려 들어갈 때까지 그린다.
                //  절벽 양궁은 꼬리 없이 화살만 날아간다.
                if (course.IsShootOff == false)
                {
                    UpdateTrail(key, shots[i], seconds, hasImpact ? impact.Seconds : seconds, firstSeen);
                }

                if (stuck.ContainsKey(key))
                {
                    continue;   // 안 사라지는 과녁에 꽂혔다 — 그 그림은 stuck이 따로 들고 있다
                }
                alive.Add(key);

                if (drawn.TryGetValue(key, out var arrow) == false || arrow == null)
                {
                    //  그림일 뿐이다 — 콜라이더가 없다(판정은 시뮬이 한다).
                    arrow = new GameObject("Arrow");
                    arrow.AddComponent<MeshFilter>().sharedMesh = ArrowMesh();
                    var renderer = arrow.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = ArrowMaterials();
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (course.IsSetLanes) { DressByOwner(arrow, renderer, shots[i].ShooterId); }
                    drawn[key] = arrow;
                }

                if (hasImpact)
                {
                    if (arrow.activeSelf == false) { arrow.SetActive(true); }
                    //  꽂힌 과녁이 사라지면(내가 아니라 남이 먹었어도) 화살도 같이 치운다 —
                    //  안 그러면 아무것도 없는 허공에 박힌 채로 남는다.
                    if (consumed.IsTargetGone(impact.Wave, impact.Slot) || hasTarget == false
                        //  수명이 끝난 과녁은 땅 아래로 내려간 것이다 — 따라가면 화살이 바닥을 뚫고 들어간다.
                        || ArcheryTargetMotion.IsAlive(target, renderTick, (float)interval) == false)
                    {
                        alive.Remove(key);
                        continue;
                    }

                    //  과녁이 움직여도 꽂힌 자리(오프셋)는 그대로다 — 과녁을 따라 화살도 같이 움직인다.
                    arrow.transform.position =
                        ArcheryTargetMotion.PositionAt(target, targetClock.At(impact.Wave, renderTick), (float)interval) + impact.OffsetFromTarget;

                    //  회전은 꽂힌 순간의 방향으로 고정한다 — 과녁을 따라 움직인다고 화살이 돌지는 않는다.
                    var stuckVelocity = ArcheryTrajectory.VelocityAt(shots[i], impact.Seconds);
                    if (stuckVelocity.sqrMagnitude > 1e-6f)
                    {
                        arrow.transform.rotation = Quaternion.LookRotation(stuckVelocity);
                    }

                    if (consumedOnHit == false)
                    {
                        alive.Remove(key);
                        drawn.Remove(key);
                        if (target.StaysOnHit)
                        {
                            AddSuctionCup(arrow);
                        }
                        //  몸에 나란히 붙은 두 발은 벌점이다 — 화살 쪼개기로 치면 관중이 환호한다.
                        bool didSplit = target.StaysOnHit == false && (course.IsSetLanes == false || mine) && TrySplitEarlier(impact.Wave, impact.Slot, impact.OffsetFromTarget);
                        stuck[key] = new StuckArrow(arrow, target, impact.Wave, impact.Slot, impact.OffsetFromTarget);
                        landings.Publish(new ArcheryArrowLanding(shots[i].ShooterId, shots[i].FireTick, ArcheryLandingKind.Target,
                                                                 arrow.transform.position, didSplit));
                    }
                    continue;
                }

                Vector3 position = ArcheryTrajectory.PositionAt(shots[i], seconds);
                var velocity = ArcheryTrajectory.VelocityAt(shots[i], seconds);

                //  이번 프레임에 지나온 구간이 땅·벽을 통과했으면 거기서 멈춰 꽂는다. 예전엔
                //  그냥 지나쳐 땅 밑으로 들어갔다 사라져서 **어디에 빗나갔는지 볼 수가 없었다.**
                float previousSeconds = Mathf.Max(0f, seconds - Time.deltaTime);
                Vector3 previous = ArcheryTrajectory.PositionAt(shots[i], previousSeconds);
                if (previousSeconds < seconds
                    && Physics.Linecast(previous, position, out RaycastHit ground,
                                        worldLayerMask, QueryTriggerInteraction.Ignore))
                {
                    if (arrow.activeSelf == false) { arrow.SetActive(true); }
                    //  촉이 표면에 닿고 몸통은 밖에 남게 살짝 앞으로 밀어 넣는다.
                    Vector3 heading = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.down;
                    arrow.transform.position = ground.point + heading * 0.1f;
                    arrow.transform.rotation = Quaternion.LookRotation(heading);

                    alive.Remove(key);
                    drawn.Remove(key);
                    var kind = landings.IsCrowd(ground.collider) ? ArcheryLandingKind.Crowd : ArcheryLandingKind.Ground;
                    if (kind == ArcheryLandingKind.Crowd)
                    {
                        //  관중석에 꽂힌 화살은 관객 머리 화살이 대신한다 — 허공에 떠 보이지 않게 바로 치운다.
                        //  기록은 남긴다(그림 없이) — 안 남기면 다음 프레임에 다시 날아와 또 꽂힌다.
                        Object.Destroy(arrow);
                        landed[key] = new LandedArrow(null, Time.time + LandedSeconds);
                    }
                    else
                    {
                        landed[key] = new LandedArrow(arrow, Time.time + LandedSeconds);
                    }
                    landings.Publish(new ArcheryArrowLanding(shots[i].ShooterId, shots[i].FireTick, kind, ground.point, false));
                    RemoveTrail(key);
                    continue;
                }

                arrow.transform.position = ArcheryTrajectory.PositionAt(shots[i], seconds);
                if (velocity.sqrMagnitude > 1e-6f)
                {
                    arrow.transform.rotation = Quaternion.LookRotation(velocity);
                }
                //  내 화살은 눈에서 떠난다 — 막 떠난 한두 프레임은 꽁무니가 화면을 통째로 가리니 안 그린다.
                var camera = Camera.main;
                bool blocksView = camera != null && (position - camera.transform.position).sqrMagnitude < NearCameraMeters * NearCameraMeters;
                if (arrow.activeSelf == blocksView) { arrow.SetActive(blocksView == false); }
            }

            stale.Clear();
            foreach (var pair in drawn)
            {
                if (alive.Contains(pair.Key) == false)
                {
                    stale.Add(pair.Key);
                }
            }
            foreach (var key in stale)
            {
                Object.Destroy(drawn[key]);
                drawn.Remove(key);
            }

            stale.Clear();
            foreach (var key in trails.Keys)
            {
                if (trailLive.Contains(key) == false)
                {
                    stale.Add(key);
                }
            }
            foreach (var key in stale)
            {
                RemoveTrail(key);
            }

            stale.Clear();
            foreach (var key in firstSeenSeconds.Keys)
            {
                if (seenKeys.Contains(key) == false)
                {
                    stale.Add(key);
                }
            }
            foreach (var key in stale)
            {
                firstSeenSeconds.Remove(key);
            }
        }

        //  남의 화살은 발사 소식이 늦게 와서 비행 중간에 처음 보인다. 그때 이미 흘러 있던 시간을
        //  적어 두고, 꼬리선이 그 순간 활부터 지나온 길을 그리게 한다(순간이동처럼 안 보이게).
        private float FirstSeenSecondsOf((string, long) key, float seconds)
        {
            if (firstSeenSeconds.TryGetValue(key, out float first))
            {
                return first;
            }
            firstSeenSeconds[key] = seconds;
            return seconds;
        }

        //  꼬리는 화살이 지나온 실제 궤적 위의 점들이다 — 머리(지금 또는 꽂힌 순간)부터
        //  꼬리 끝(TrailTailSeconds)까지. 꼬리 끝이 머리를 따라잡으면 선을 치운다.
        private void UpdateTrail((string, long) key, in ArcheryShot shot, float seconds, float headSeconds,
                                 float firstSeen)
        {
            float tail = ArcheryArrowDisplay.TrailTailSeconds(seconds, firstSeen, TrailSeconds);
            if (tail >= headSeconds - 1e-4f)
            {
                return;   // 다 빨려 들어갔다 — 이번 프레임 목록에 안 넣으면 끝에서 치운다
            }
            trailLive.Add(key);

            if (trails.TryGetValue(key, out var line) == false || line == null)
            {
                var go = new GameObject("ArrowTrail");
                line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = TrailMaterial();
                line.positionCount = TrailPoints;
                line.useWorldSpace = true;
                line.startWidth = 0.02f;   // 꼬리 끝은 가늘게
                line.endWidth = 0.09f;     // 화살 쪽은 굵게
                line.colorGradient = TrailGradient();
                line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trails[key] = line;
            }

            for (int j = 0; j < TrailPoints; j++)
            {
                float t = Mathf.Lerp(tail, headSeconds, j / (float)(TrailPoints - 1));
                line.SetPosition(j, ArcheryTrajectory.PositionAt(shot, t));
            }
        }

        private void RemoveTrail((string, long) key)
        {
            if (trails.TryGetValue(key, out var line))
            {
                if (line != null)
                {
                    Object.Destroy(line.gameObject);
                }
                trails.Remove(key);
            }
        }

        //  선의 점 색(알파 포함)을 그대로 쓰는 셰이더라야 꼬리가 흐려진다 — Lit은 알파를 무시한다.
        private Material TrailMaterial()
        {
            if (_trailMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                _trailMaterial = new Material(shader);
            }
            return _trailMaterial;
        }

        //  활 쪽(꼬리 끝)은 거의 안 보이게, 화살 쪽으로 갈수록 진하게. 늦게 본 화살은 활부터
        //  선을 긋는데, 그 긴 선이 활 쪽까지 진하면 레이저처럼 튄다.
        private static Gradient TrailGradient()
        {
            var color = new Color(1f, 0.6f, 0.35f);
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.35f, 0.6f), new GradientAlphaKey(0.9f, 1f) });
            return gradient;
        }

        //  사과맨에게 붙는 화살은 끝이 분홍 고무 흡착판이다 — 꽂힌 게 아니라 "뽁" 붙은 것으로 보여야 웃긴다.
        private void AddSuctionCup(GameObject arrow)
        {
            var cup = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cup.name = "SuctionCup";
            var collider = cup.GetComponent<Collider>();
            collider.enabled = false;   // Destroy는 프레임 끝까지 남는다 — 그 사이 다른 화살이 걸리지 않게
            Object.Destroy(collider);
            cup.transform.SetParent(arrow.transform, false);
            cup.transform.localScale = new Vector3(0.2f, 0.2f, 0.09f);
            if (_cupMaterial == null) { _cupMaterial = LOPToonMaterials.Create(new Color(1f, 0.45f, 0.6f)); }
            cup.GetComponent<MeshRenderer>().sharedMaterial = _cupMaterial;
        }

        //  같은 과녁에 먼저 꽂힌 화살과 거의 겹치면 그 화살을 두 쪽으로 가른다(로빈 후드) — 원래 화살을 숨기고
        //  반쪽 굵기 둘을 좌우로 벌려 세운다. 판정과는 상관없다.
        private bool TrySplitEarlier(int wave, int slot, Vector3 offset)
        {
            splitKeys.Clear();
            splitOffsets.Clear();
            splitDone.Clear();
            foreach (var pair in stuck)
            {
                if (pair.Value.Wave == wave && pair.Value.Slot == slot && pair.Value.Arrow != null)
                {
                    splitKeys.Add(pair.Key);
                    splitOffsets.Add(pair.Value.OffsetFromTarget);
                    splitDone.Add(split.Contains(pair.Key));
                }
            }
            int at = ArcheryRobinHood.Splits(offset, splitOffsets, splitDone);
            if (at < 0)
            {
                return false;
            }
            var key = splitKeys[at];
            split.Add(key);
            var old = stuck[key].Arrow;
            old.GetComponent<MeshRenderer>().enabled = false;
            foreach (float side in new[] { -1f, 1f })
            {
                var half = new GameObject("SplitHalf");
                half.transform.SetParent(old.transform, false);
                half.transform.localPosition = new Vector3(side * ArcheryArrowMesh.ShaftRadius, 0f, 0f);
                half.transform.localRotation = Quaternion.AngleAxis(side * 8f, Vector3.up);
                half.transform.localScale = new Vector3(0.5f, 1f, 1f);
                half.AddComponent<MeshFilter>().sharedMesh = ArrowMesh();
                var renderer = half.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = ArrowMaterials();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return true;
        }

        //  꽂힌 채 과녁을 따라 움직이다가, 과녁이 내려가거나 치워지면 같이 치운다.
        private void UpdateStuckArrows(double renderTick, float interval)
        {
            if (stuck.Count == 0)
            {
                return;
            }

            unstuck.Clear();
            foreach (var pair in stuck)
            {
                var s = pair.Value;
                if (s.Arrow == null || consumed.IsTargetGone(s.Wave, s.Slot)
                    || ArcheryTargetMotion.IsAlive(s.Target, renderTick, interval) == false)
                {
                    unstuck.Add(pair.Key);
                    continue;
                }
                //  과녁이 휘청이면 꽂힌 화살도 같이 휘청인다.
                Quaternion swing = wobble.RotationOf(s.Wave, s.Slot, s.Target.Facing, feel.wobbleYaw, feel.wobbleRoll);
                s.Arrow.transform.SetPositionAndRotation(
                    ArcheryTargetMotion.PositionAt(s.Target, targetClock.At(s.Wave, renderTick), interval) + swing * s.OffsetFromTarget, swing * s.Rotation);
            }
            foreach (var key in unstuck)
            {
                if (stuck[key].Arrow != null)
                {
                    Object.Destroy(stuck[key].Arrow);
                }
                split.Remove(key);
                stuck.Remove(key);
            }
        }

        private void Withdraw(string shooterId, long fireTick)
        {
            var key = (shooterId, fireTick);
            if (stuck.TryGetValue(key, out var s))
            {
                Object.Destroy(s.Arrow);
                stuck.Remove(key);
                split.Remove(key);
            }
        }

        private void RemoveExpiredLandedArrows()
        {
            if (landed.Count == 0)
            {
                return;
            }

            expired.Clear();
            foreach (var pair in landed)
            {
                if (Time.time >= pair.Value.RemoveAtTime)
                {
                    expired.Add(pair.Key);
                }
            }
            foreach (var key in expired)
            {
                if (landed[key].Arrow != null)
                {
                    Object.Destroy(landed[key].Arrow);
                }
                landed.Remove(key);
            }
        }

        // 판이 끝나면 그리던 화살과 재질을 같이 치운다 — 재질은 우리가 만든 것이라
        // 아무도 대신 지워 주지 않는다.
        public void Dispose()
        {
            landings.Withdrawn -= Withdraw;
            foreach (var pair in drawn)
            {
                Object.Destroy(pair.Value);
            }
            drawn.Clear();

            foreach (var pair in landed)
            {
                if (pair.Value.Arrow != null)
                {
                    Object.Destroy(pair.Value.Arrow);
                }
            }
            landed.Clear();

            foreach (var pair in stuck)
            {
                Object.Destroy(pair.Value.Arrow);
            }
            stuck.Clear();
            split.Clear();

            foreach (var pair in trails)
            {
                if (pair.Value != null)
                {
                    Object.Destroy(pair.Value.gameObject);
                }
            }
            trails.Clear();

            if (_trailMaterial != null)
            {
                Object.Destroy(_trailMaterial);
                _trailMaterial = null;
            }

            if (_cupMaterial != null)
            {
                Object.Destroy(_cupMaterial);
                _cupMaterial = null;
            }

            foreach (var set in _ownerMaterials.Values)
            {
                foreach (var material in set) { Object.Destroy(material); }
            }
            _ownerMaterials.Clear();
            if (_tailMesh != null) { Object.Destroy(_tailMesh); _tailMesh = null; }

            if (_arrowMaterials != null)
            {
                foreach (var material in _arrowMaterials)
                {
                    Object.Destroy(material);
                }
                _arrowMaterials = null;
            }

            if (_arrowMesh != null)
            {
                Object.Destroy(_arrowMesh);
                _arrowMesh = null;
            }
        }
    }
}
