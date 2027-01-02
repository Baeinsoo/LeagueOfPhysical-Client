using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 지금 떠 있는 과녁을 그린다. <b>통신으로 받는 것이 아니라</b> 서버와 같은 커널에 같은 씨앗을
    /// 넣어 각자 계산한다 — 그래서 핑과 무관하게 모두가 같은 순간에 같은 과녁을 본다.
    /// 과녁은 엔티티가 아니라서 뷰가 직접 생성 커널을 부른다(<see cref="ArcheryArrowView"/>와 같은 짝).
    /// <para><b>함정은 색으로만 갈린다</b> — 크기가 성한 과녁과 겹치게 데이터를 넣었기 때문에,
    /// 색을 못 보면 구분할 방법이 없다.</para>
    /// </summary>
    public class ArcheryTargetView : ILateTickable, System.IDisposable
    {
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.IWorld world;
        private readonly ArcheryCourse course;
        private readonly ArcheryConsumed consumed;
        private readonly IUserDataStore userDataStore;
        private readonly LOP.MasterData.LOPMasterData md;
        private readonly ArcheryFestivalKit kit;
        private readonly ArcheryPlankBoard board;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly ArcheryTargetWobble wobble;
        private readonly ArcheryTargetClock targetClock;
        private readonly ArcheryFeelSettings feel;

        private readonly List<ArcheryTarget> targets = new List<ArcheryTarget>();
        private readonly Dictionary<(int wave, int slot), GameObject> drawn
            = new Dictionary<(int, int), GameObject>();
        private readonly List<(int, int)> stale = new List<(int, int)>();
        private readonly HashSet<(int, int)> alive = new HashSet<(int, int)>();

        private Material _targetMaterial;
        private Material _trapMaterial;
        private Mesh _rimMesh;
        private Material _rimMaterial;

        //  절벽 양궁 — 나무 통에 그림을 붙인 과녁과, 움직이는 과녁이 타는 받침 나무.
        private const string DrumName = "drum-face";
        private Material _legMaterial;
        private Mesh _drumMesh, _legMesh, _faceMesh, _railMesh;
        private Material[] _drumMaterials;
        private Material _faceMaterial;
        private readonly List<GameObject> _rails = new List<GameObject>();
        private Material _railMaterial;
        private readonly Dictionary<Color, Material> _rimColors = new Dictionary<Color, Material>();
        private readonly IPlayerContext playerContext;

        //  색깔당 한 장. 흐린 판(남의 것)은 같은 색을 어둡게 만든 별도 한 장이다 —
        //  불투명 재질에 알파만 낮추면 아무 변화가 없어서(투명 모드가 아니다) 명도로 가른다.
        private readonly Dictionary<(Color color, bool dimmed), Material> _bandMaterials
            = new Dictionary<(Color, bool), Material>();

        //  양궁 과녁면의 색차례(가운데 금색 → 빨강 → 파랑 → 검정 → 흰색). 띠가 더 많으면 돌려 쓴다.

        public ArcheryTargetView(GameFramework.Runner.IRunner runner,
                                 GameFramework.World.IWorld world,
                                 ArcheryCourse course,
                                 ArcheryConsumed consumed,
                                 IUserDataStore userDataStore,
                                 LOP.MasterData.LOPMasterData md,
                                 ArcheryFestivalKit kit,
                                 ArcheryPlankBoard board,
                                 ArcheryShootOffCameraRig cameraRig,
                                 ArcheryTargetWobble wobble, ArcheryTargetClock targetClock, ArcheryFeelSettings feel,
                                 IPlayerContext playerContext)
        {
            this.playerContext = playerContext;
            this.targetClock = targetClock;
            this.wobble = wobble;
            this.feel = feel;
            this.cameraRig = cameraRig;
            this.board = board;
            this.runner = runner;
            this.world = world;
            this.course = course;
            this.consumed = consumed;
            this.userDataStore = userDataStore;
            this.md = md;
            this.kit = kit;
        }

        /// <summary>
        /// 지금 그릴 단계. 절벽 양궁은 결과 화면이 닫히면 다음 과녁을 미리 세워 둔다 — 지난 과녁이 남아 있으면
        /// 거기에 맞춰 겨누다가 라운드가 열리는 순간 과녁이 바뀐다. 세트 맵은 결과 화면에서도 과녁이 보이므로,
        /// 넓은 화면(<paramref name="onStage"/>)에서 물러나는 중에 바꿔 티가 안 나게 한다.
        /// </summary>
        public static int DrawnStep(ArcheryCourse course, long tick, long start, bool onStage)
        {
            int step = course.IndexAt(tick, start);
            if (course.IsSetLanes && onStage) { return step; }
            return course.IsShootOff && step >= 0 ? Mathf.Max(step, course.SeatRoundAt(tick, start)) : step;
        }

        public void LateTick()
        {
            if (runner?.tickUpdater == null)
            {
                return;   // 씬 진입 초기거나 언로드 도중
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }

            //  과녁이 이제 솟았다 떨어지므로 소수 틱이 필요하다 — 정수 틱으로 물으면 20ms 계단으로
            //  튄다. (예전에는 "과녁은 가만히 있다"가 근거였는데 그 전제가 깨졌다.)
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;

            //  어느 단계인지는 틱 단위 사실이라 여기는 정수로 묻는다.
            int step = DrawnStep(course, (long)System.Math.Floor(renderTick), world.GameplayStartTick, cameraRig.OnStage);

            targets.Clear();
            if (step >= 0 && (course.StepCount == 0 || step < course.StepCount) && board.HidesTarget(step) == false)
            {
                course.Fill(targets, step, world.GameplayStartTick);
            }
            if (course.IsSetLanes) { targets.RemoveAll(IsOwnerless); }

            alive.Clear();
            for (int i = 0; i < targets.Count; i++)
            {
                var key = (targets[i].WaveIndex, targets[i].SlotIndex);
                if (consumed.IsTargetGone(key.Item1, key.Item2))
                {
                    continue;   // 누군가 먹었다
                }
                bool early = course.IsShootOff && renderTick < targets[i].SpawnTick;   // 미리 세워 둔 다음 과녁
                if (early == false && ArcheryTargetMotion.IsAlive(targets[i], renderTick, (float)interval) == false)
                {
                    continue;   // 아직 안 솟았거나 이미 떨어졌다
                }
                if (ArcheryCatapultLooks.IsAppleMan(CodeOf(targets[i])))
                {
                    continue;
                }
                alive.Add(key);

                //  공만 있던 시절엔 이 변수가 늘 구(sphere)였다 — 이제 판도 그리므로 모양을
                //  가리지 않는 이름을 쓴다(sphere라는 이름의 변수가 판을 들고 있으면 헷갈린다).
                if (drawn.TryGetValue(key, out var visual) == false || visual == null)
                {
                    string code = CodeOf(targets[i]);
                    if (code != null && ArcheryCatapultLooks.IsFestival(code))
                    {
                        if (kit.TryBuild(code, out var modeled))
                        {
                            visual = modeled;
                        }
                        else
                        {
                            visual = ArcheryCatapultLooks.BuildPlaceholder(code, targets[i].Radius);
                        }
                    }
                    else if (targets[i].Shape == ArcheryTargetShape.Face)
                    {
                        visual = course.IsShootOff && feel.targetFace != null ? BuildDrum(targets[i].Radius, legs: targets[i].BobAmplitude <= 0f) : BuildFace(targets[i]);
                    }
                    else
                    {
                        visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        Object.Destroy(visual.GetComponent<Collider>());   // 그림일 뿐이다 — 판정은 서버가 한다
                    }
                    if (targets[i].PointsMultiplier > 1 && visual.name != DrumName)
                    {
                        AddGoldenRim(visual, targets[i].Radius);
                    }
                    drawn[key] = visual;
                }

                //  투석기 그림은 색·크기를 스스로 정했다 — 자리와 방향만 준다.
                bool festival = visual.name.StartsWith("catapult-");
                if (festival)
                {
                    var target = targets[i];
                    visual.transform.position = ArcheryTargetMotion.PositionAt(target, renderTick, (float)interval);
                    //  접시는 판정과 같은 각으로 돌고 종·피냐타는 흔들린다 — 조합은 한 곳(RotationAt)에만 둔다.
                    visual.transform.rotation = ArcheryCatapultLooks.RotationAt(target, CodeOf(target), renderTick, (float)interval);
                    continue;
                }

                if (visual.name == DrumName)
                {
                    if (course.IsSetLanes) { PaintRim(visual, targets[i].SlotIndex); }
                    visual.transform.SetPositionAndRotation(
                        ArcheryTargetMotion.PositionAt(targets[i], targetClock.At(targets[i].WaveIndex, renderTick), (float)interval),
                        wobble.RotationOf(targets[i].WaveIndex, targets[i].SlotIndex, targets[i].Facing, feel.wobbleYaw, feel.wobbleRoll)
                        * Quaternion.LookRotation(targets[i].Facing));
                    continue;
                }

                if (targets[i].Shape == ArcheryTargetShape.Face)
                {
                    //  띠 색은 여기서 매 프레임 정한다(내 것/남의 것이 바뀔 수 있어서) — 캐시라 싸다.
                    SetBandMaterials(visual, targets[i]);
                }
                else
                {
                    var renderer = visual.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        renderer.sharedMaterial = targets[i].IsTrap ? TrapMaterial() : TargetMaterial();
                    }
                }

                visual.transform.position = ArcheryTargetMotion.PositionAt(targets[i], targetClock.At(targets[i].WaveIndex, renderTick), (float)interval);

                if (targets[i].Shape == ArcheryTargetShape.Face)
                {
                    //  실린더의 축(y)을 과녁이 보는 쪽에 맞춘다 — 그래야 원판의 앞면이 사수를 향한다.
                    //  판정이 쓰는 Facing을 그대로 쓴다(그림용 각도를 따로 두면 어긋난다).
                    visual.transform.rotation = wobble.RotationOf(targets[i].WaveIndex, targets[i].SlotIndex, targets[i].Facing, feel.wobbleYaw, feel.wobbleRoll)
                                                * Quaternion.FromToRotation(Vector3.up, targets[i].Facing);
                }
                else
                {
                    //  공은 예전 그대로 — 보이는 크기가 곧 맞는 크기다.
                    visual.transform.localScale = Vector3.one * (targets[i].Radius * 2f);
                }
            }

            stale.Clear();
            foreach (var pair in drawn)
            {
                if (alive.Contains(pair.Key) == false)
                {
                    stale.Add(pair.Key);
                }
            }
            for (int i = 0; i < stale.Count; i++)
            {
                DestroyDrawn(drawn[stale[i]]);
                drawn.Remove(stale[i]);
            }
            bool shown = cameraRig.HidesTarget == false;
            foreach (var visual in drawn.Values)
            {
                if (visual.activeSelf != shown) { visual.SetActive(shown); }
            }
            PlaceRails(shown && alive.Count > 0);
        }

        //  세트 맵: 떨어졌거나 아직 안 선 사람의 과녁은 세우지 않는다 — 쏠 사람이 없다.
        private bool IsOwnerless(ArcheryTarget target)
        {
            string owner = ArcheryLanes.OwnerOf(world.EntityRegistry, board.Ids, target.SlotIndex);
            return owner == null || (board.IsOut(owner) && board.KeepsTarget(owner, target.WaveIndex) == false);
        }

        //  세트 맵: 과녁 테두리가 주인 색이다.
        private void PaintRim(GameObject drum, int slot)
        {
            Color color = ArcheryPlankColors.Of(board.Ids, ArcheryLanes.OwnerOf(world.EntityRegistry, board.Ids, slot), playerContext.entityId);
            if (_rimColors.TryGetValue(color, out var material) == false)
            {
                _rimColors[color] = material = LOPToonMaterials.Create(color);
            }
            var renderer = drum.GetComponent<MeshRenderer>();
            if (renderer.sharedMaterial == material) { return; }   // sharedMaterials는 부를 때마다 배열을 새로 만든다
            var used = renderer.sharedMaterials;
            used[0] = material;
            renderer.sharedMaterials = used;
        }

        //  반지름 1로 만들어 두고 과녁 크기만큼 키운다. 사수 쪽이 +Z다.
        private GameObject BuildDrum(float radius, bool legs)
        {
            if (_drumMesh == null)
            {
                var builder = new ArcheryShapeBuilder()
                    .Lined(ArcheryShape.Drum, ArcheryShapeBuilder.Hex("#D9B36A"), new Vector3(0f, 0f, -0.2f), new Vector3(1.08f, 0.34f, 1.08f), 0.03f,
                           Quaternion.Euler(90f, 0f, 0f));
                var stand = new ArcheryShapeBuilder();
                foreach (float side in new[] { -1f, 1f })
                {
                    stand.Add(ArcheryShape.Box, WoodBrown, new Vector3(side * 0.55f, -1.05f, -0.3f), new Vector3(0.1f, 1.7f, 0.1f),
                                Quaternion.Euler(0f, 0f, side * 0.22f * Mathf.Rad2Deg));
                }
                _drumMesh = builder.Bake("ArcheryDrum");
                _legMesh = stand.Bake("ArcheryDrumLegs");
                _legMaterial = LOPToonMaterials.Create(WoodBrown);
                _drumMaterials = new Material[builder.Colors.Count];
                for (int i = 0; i < _drumMaterials.Length; i++) { _drumMaterials[i] = LOPToonMaterials.Create(builder.Colors[i]); }
                _faceMesh = ArcheryShapeBuilder.Disc(64);
                _faceMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = feel.targetFace };
            }
            var root = ArcheryShapeBuilder.Place(DrumName, null, _drumMesh, _drumMaterials);
            ArcheryShapeBuilder.Place("face", root.transform, _faceMesh, _faceMaterial).transform.localPosition = Vector3.forward * 0.01f;
            //  오르내리는 과녁은 기둥을 탄다 — 다리가 있으면 공중에 매달려 보인다.
            if (legs) { ArcheryShapeBuilder.Place("legs", root.transform, _legMesh, _legMaterial); }
            root.transform.localScale = Vector3.one * radius;
            return root;
        }

        private void PlaceRails(bool shown)
        {
            int used = 0;
            if (shown && course.IsShootOff && course.SharedLane.HasValue)
            {
                float ground = course.SharedLane.Value.ShooterPosition.y;
                foreach (var target in targets)
                {
                    if (target.LateralSpan > 0f || target.BobAmplitude > 0f) { PlaceRail(RailAt(used++), target, ground); }
                }
            }
            for (int i = 0; i < _rails.Count; i++)
            {
                if (_rails[i].activeSelf != i < used) { _rails[i].SetActive(i < used); }
            }
        }

        private Transform RailAt(int index)
        {
            if (index == _rails.Count)
            {
                if (_railMesh == null)
                {
                    _railMesh = new ArcheryShapeBuilder().Add(ArcheryShape.Box, WoodBrown, Vector3.zero, Vector3.one).Bake("ArcheryRail");
                    _railMaterial = LOPToonMaterials.Create(WoodBrown);
                }
                _rails.Add(ArcheryShapeBuilder.Place("ArcheryRail", null, _railMesh, _railMaterial));
            }
            return _rails[index].transform;
        }

        private static void PlaceRail(Transform rail, in ArcheryTarget target, float ground)
        {
            Vector3 at = target.Origin - target.Facing * 0.3f;
            if (target.BobAmplitude > 0f)
            {
                //  오르내리는 과녁은 뒤에 세운 기둥을 탄다.
                float top = at.y + target.BobAmplitude + target.Radius + 0.5f;
                at.y = (ground + top) * 0.5f;
                rail.SetPositionAndRotation(at, Quaternion.LookRotation(target.Facing));
                rail.localScale = new Vector3(0.34f, top - ground, 0.24f);
                return;
            }
            at.y = ground + 0.12f;
            rail.SetPositionAndRotation(at, Quaternion.LookRotation(target.Facing));
            rail.localScale = new Vector3(target.LateralSpan + 3f, 0.16f, 0.5f);
        }

        private static readonly Color WoodBrown = ArcheryShapeBuilder.Hex("#8A5A34");

        //  표적 종류 id → 데이터 code. 투석기가 아니면 null(웨이브·사거리·한 발 승부 과녁은 생김새가 없다).
        private string CodeOf(in ArcheryTarget target)
            => course.IsCatapult ? md.Tables.TbArcheryTarget.GetOrDefault(target.KindId)?.Code : null;

        //  황금 타임 과녁의 금빛 테두리. 사수를 보는 고리 하나다.
        private void AddGoldenRim(GameObject visual, float radius)
        {
            if (_rimMesh == null)
            {
                const int points = 33;
                var ring = new Vector3[points];
                var thick = new float[points];
                for (int i = 0; i < points; i++)
                {
                    float angle = i * 2f * Mathf.PI / (points - 1);
                    ring[i] = new Vector3(0f, Mathf.Sin(angle), Mathf.Cos(angle));
                    thick[i] = 0.07f;
                }
                var tube = new ArcheryTubeMesh("ArcheryGoldenRim", points);
                tube.Set(ring, thick);
                _rimMesh = tube.Mesh;
                _rimMaterial = LOPToonMaterials.Create(new Color(1f, 0.78f, 0.1f));
            }
            var rim = new GameObject("golden-rim");
            rim.transform.SetParent(visual.transform, false);
            rim.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            rim.transform.localScale = Vector3.one * (radius * 1.15f);
            rim.AddComponent<MeshFilter>().sharedMesh = _rimMesh;
            rim.AddComponent<MeshRenderer>().sharedMaterial = _rimMaterial;
        }

        //  재질을 스스로 만든 그림을 지울 때 여럿이 같이 쓰는 테두리 재질까지 지우지 않게 먼저 뗀다.
        private static void DestroyDrawn(GameObject visual)
        {
            if (visual != null && visual.name == DrumName)
            {
                Object.Destroy(visual);
                return;
            }
            var rim = visual != null ? visual.transform.Find("golden-rim") : null;
            if (rim != null)
            {
                rim.SetParent(null, false);
                Object.Destroy(rim.gameObject);
            }
            ArcheryCatapultLooks.DestroyVisual(visual);
        }

        //  판은 띠마다 원판을 하나씩 겹쳐 그린다. 가장 바깥이 뒤, 가운데가 앞이다.
        //  유니티 실린더는 y축으로 2만큼 길고 반지름이 0.5라, 지름 배율은 (반경 x 2)이고
        //  y 배율이 곧 두께의 절반이다.
        private GameObject BuildFace(in ArcheryTarget target)
        {
            var root = new GameObject("archery-face");
            var bands = target.Bands;
            int count = bands == null || bands.Count == 0 ? 1 : bands.Count;

            for (int i = count - 1; i >= 0; i--)
            {
                float ratio = bands == null || bands.Count == 0 ? 1f : bands[i].OuterRatio;
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(disc.GetComponent<Collider>());   // 그림일 뿐이다 — 판정은 서버가 한다
                disc.transform.SetParent(root.transform, worldPositionStays: false);

                //  안쪽 띠일수록 사수 쪽으로 살짝 당겨 앞에 오게 한다(z-파이팅 방지).
                disc.transform.localPosition = new Vector3(0f, 0.01f * (count - i), 0f);
                float diameter = target.Radius * 2f * ratio;
                disc.transform.localScale = new Vector3(diameter, 0.02f, diameter);

                //  띠 색은 아래 SetBandMaterials가 매 프레임 정한다(내 것/남의 것이 바뀔 수 있어서).
                disc.name = "band" + i;
            }

            return root;
        }

        //  남의 레인도 보이지만 쏠 이유가 없다는 것이 한눈에 읽혀야 한다.
        //  주인이 없으면(원형 맵) 전부 내 것처럼 밝게 — 예전 그대로다.
        private void SetBandMaterials(GameObject face, in ArcheryTarget target)
        {
            bool mine = string.IsNullOrEmpty(target.OwnerUserId)
                     || target.OwnerUserId == userDataStore.user.id;

            for (int i = 0; i < face.transform.childCount; i++)
            {
                var renderer = face.transform.GetChild(i).GetComponent<Renderer>();
                if (renderer == null)
                {
                    continue;
                }
                //  자식 이름이 "band{i}"라 그 번호가 곧 띠 번호다(BuildFace가 그렇게 붙인다).
                int band = int.Parse(renderer.name.Substring("band".Length));

                //  색은 **번호가 아니라 비율**로 고른다 — 번호로 고르면 띠 개수가 바뀔 때
                //  되감겨 어긋난다(규정 10링에서 6번째가 다시 금색이 됐다).
                float ratio = target.Bands != null && band < target.Bands.Count
                    ? target.Bands[band].OuterRatio
                    : 1f;
                renderer.sharedMaterial = BandMaterial(ratio, dimmed: mine == false);
            }
        }

        private Material BandMaterial(float outerRatio, bool dimmed)
        {
            var key = (ArcheryFaceColors.Of(outerRatio), dimmed);
            if (_bandMaterials.TryGetValue(key, out var material) == false || material == null)
            {
                Color color = key.Item1;
                material = LOPToonMaterials.Create(dimmed ? color * 0.35f : color);
                _bandMaterials[key] = material;
            }
            return material;
        }

        //  과녁마다 material을 새로 만들면 재질 인스턴스가 계속 쌓인다 — 한 장을 돌려 쓴다.
        private Material TargetMaterial()
        {
            if (_targetMaterial == null)
            {
                //  임시 그림이라 실물보다 눈에 띄는 것이 우선이다. 붉은 화살과 갈리게 노랑.
                _targetMaterial = LOPToonMaterials.Create(new Color(1f, 0.85f, 0.1f));
            }
            return _targetMaterial;
        }

        //  함정은 성한 과녁과 크기가 겹치게 뒀다 — 색이 유일한 단서다. 노랑(성한 것)과
        //  가장 멀고, 붉은 화살과도 갈리는 쪽으로 고른다.
        private Material TrapMaterial()
        {
            if (_trapMaterial == null)
            {
                _trapMaterial = LOPToonMaterials.Create(new Color(0.15f, 0.2f, 0.9f));
            }
            return _trapMaterial;
        }

        public void Dispose()
        {
            foreach (var pair in drawn)
            {
                DestroyDrawn(pair.Value);
            }
            drawn.Clear();

            if (_targetMaterial != null)
            {
                Object.Destroy(_targetMaterial);
                _targetMaterial = null;
            }

            if (_trapMaterial != null)
            {
                Object.Destroy(_trapMaterial);
                _trapMaterial = null;
            }

            if (_rimMesh != null)
            {
                Object.Destroy(_rimMesh);
                Object.Destroy(_rimMaterial);
                _rimMesh = null;
                _rimMaterial = null;
            }

            if (_drumMesh != null)
            {
                Object.Destroy(_drumMesh);
                Object.Destroy(_legMesh);
                Object.Destroy(_legMaterial);
                Object.Destroy(_faceMesh);
                Object.Destroy(_faceMaterial);
                foreach (var material in _drumMaterials) { Object.Destroy(material); }
                _drumMesh = null;
            }
            foreach (var rail in _rails) { Object.Destroy(rail); }
            _rails.Clear();
            if (_railMesh != null)
            {
                Object.Destroy(_railMesh);
                Object.Destroy(_railMaterial);
                _railMesh = null;
            }
            foreach (var material in _rimColors.Values) { Object.Destroy(material); }
            _rimColors.Clear();

            foreach (var pair in _bandMaterials)
            {
                Object.Destroy(pair.Value);
            }
            _bandMaterials.Clear();
        }
    }
}
