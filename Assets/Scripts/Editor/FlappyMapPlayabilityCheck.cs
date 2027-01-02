using System.Collections.Generic;
using System.IO;
using System.Text;
using FlappyRace;
using UnityEditor;
using UnityEngine;

namespace LOP.EditorTools
{
    /// <summary>
    /// 열려 있는 맵이 <b>플레이 가능한가</b>를 세 가지로 검사한다(구 <c>FlappyMapTrapScanner</c> —
    /// 낌 스캔만 하던 것이 세 검사로 넓어졌다).
    ///
    /// <para>① <b>클린런</b> — 스폰 자리마다 한 번도 안 부딪히고 결승선까지 가는 경로가 있는가
    /// (<see cref="LOP.MapTools.CleanRunSearch"/>). 자리마다 따로 본다 — 스폰 넷의 높이가
    /// 벌어져 있어 한 자리라도 통과하면 됐다고 뭉치면 공정성 문제가 안 보인다.</para>
    ///
    /// <para>② <b>낌 지점</b> — 새가 끼어 못 빠져나오는 자리를 찾는다.
    /// 앞·위·아래가 모두 몇 cm 안에서 막힌 V자 틈에 들어가면, 전진 속도가 상수라 계속
    /// 밀어붙이고 미끄러짐이 0으로 수렴해 판이 끝날 때까지 그 자리에 멈춘다(라이브에서 두 번
    /// 재현). 파묻힌 게 아니라 닿아 있기만 한 상태라 밀어내기도 할 일이 없다.
    /// 정지 상태 검사로는 못 잡는다 — 주머니가 격자보다 작고, 새는 여러 틱에 걸쳐 미끄러져
    /// 들어간다. 그래서 <b>게임의 실제 이동 커널로 굴려 보고</b> 앞으로 못 나가면 낌으로 본다.
    /// 두 단계로 거른다. <b>1단계</b>는 아무 입력 없이 굴려 못 나가는 자리를 싸게 추린다.
    /// <b>2단계</b>는 그 자리마다 <b>날갯짓을 넣어</b> 다시 굴린다 — 벽에 막힌 것은 눌러서
    /// 넘으면 그만이라 낌이 아니고, <b>어떻게 눌러도 못 나가는 자리만</b> 진짜 낌이다.
    /// (2단계가 없으면 기둥 앞 바닥처럼 정상적인 벽이 전부 낌으로 잡힌다 — 실제로 그랬다.)</para>
    ///
    /// <para>③ <b>스턴 예산</b> — 추격자에게 잡히기 전까지 몇 번이나 스턴을 먹어도 되는가
    /// (<see cref="LOP.MapTools.StunBudget"/>). 산수라 시뮬레이션이 필요 없다.</para>
    /// </summary>
    //  partial인 이유: 측정 전용 진단(FlappyBranchSignalProbe.cs)이 이 검사기의 <b>비공개
    //  내부</b>(FlyBot·BotWorld·Step·FreeSpaceGrid…)를 그대로 써야 한다. 안 그러면 진단이
    //  제 시뮬레이터를 갖게 되는데, 그게 이 파일이 곳곳에서 막고 있는 바로 그 사고다.
    public static partial class FlappyMapPlayabilityCheck
    {
        //  훑는 격자. 촘촘할수록 작은 틈까지 잡지만 오래 걸린다(0.2m에서 코스 전체 약 3초).
        private const float GridStep = 0.2f;
        //  굴려 보는 시간. 정상이면 이 사이에 13m를 간다.
        private const int SimulationTicks = 60;
        private const float TickSeconds = 0.02f;
        //  이만큼도 못 가면 낀 것. 벽에 정면으로 붙었다가 미끄러져 나오는 경우는 이보다 훨씬 간다.
        private const float EscapeDistance = 1f;
        //  이 거리 안의 낌 지점은 같은 틈으로 묶는다.
        private const float ClusterDistance = 3f;
        //  지형에 닿지 않는 자리는 굴려 볼 것도 없다.
        private const float ContactDistance = 0.3f;

        //  2단계(날갯짓 포함) — 여기서 못 나가야 진짜 낌이다.
        private const int FlapSearchTicks = 150;
        //  1단계보다 멀리 잡는다. 주머니 안에서 조금 흔들린 것을 탈출로 세지 않기 위해서다.
        private const float FlapEscapeDistance = 3f;
        //  탐색이 이만큼 퍼지면 주머니가 아니다 — 좁은 틈은 상태가 몇십 개로 닫힌다.
        private const int MaxSearchStates = 4000;
        //  탐색에서 같은 상태로 볼 눈금. 너무 촘촘하면 안 닫히고, 너무 굵으면 다른 상태를 뭉갠다.
        private const float StateGrid = 0.02f;
        private const float StateSpeedGrid = 0.25f;

        //  ①의 세그먼트 샘플링(CleanRunOptions.HeightGrid)과 자유공간 캐시(FreeSpaceGrid) 칸 크기가
        //  같은 상수 하나여야 한다 — 따로 두면 한쪽만 촘촘히 줄여도 실제 해상도는 굵은 쪽에 묶인다.
        //  (예: PlayabilityReport가 "눈금을 0.05로 줄여 보라"고 하면, 여기 하나만 고치면 된다.)
        private const float HeightGrid = 0.1f;

        //  ①의 탐색과 봇 비행이 같이 보는 y대역. bounds에서 한 번만 구해 여기 올려 둔다 —
        //  둘이 서로 다른 대역을 보면 "같은 질문에 답했다"고 할 수 없다. Check()가 bounds를
        //  읽은 직후에 대입한다.
        private static float SearchMinY;
        private static float SearchMaxY;

        //  씬의 풍차 전부. 게임이 매 틱 하는 것과 똑같이(FlappyWorld.Mutation 맨 앞) 이 검사기도
        //  한 틱을 굴리기 전에 날개를 그 틱 자세로 세운다 — 안 그러면 도는 장애물을 "저장된 각도로
        //  굳은 벽"으로 보고 진단이 조용히 틀려진다. 세우는 자리는 둘이다 — <b>굴리기 전</b>(Step)과
        //  <b>재기 전</b>(BotWorld.Decide). 굴리기만 맞추면 봇이 한 눈으로만 난다: 움직임은 이
        //  틱 각도를 따르는데 앞을 본 값은 다른 틱 각도의 것이 된다.
        private static LOP.FlappyWindmillField Windmills;

        //  광산 움직이는 장애물(10-13: 진자 광차·승강기·낙석). 풍차와 같은 자리에서 같은 틱으로 세운다 — 안 세우면 봇이 굳은 벽을 본다.
        private static FlappySceneMovers MineMovers;

        //  문지기(spec 2026-10-03). 기존 검사(① 봇·전수 탐색·② 스캔)는 문지기를 <b>끈 채</b> 돈다 — 봇의 틱별
        //  빈 공간 캐시가 셔터를 모른다. 켜는 곳은 "갈림길 없이" 재생과 🚪 절 둘뿐이다.
        private sealed class GuardInstance
        {
            public LOP.MapTools.GuardSpot Spot;
            public GameObject Root;
            public Transform Door;
            public Vector3 DoorRest;
        }
        private static readonly List<GuardInstance> Guards = new List<GuardInstance>();
        private static LOP.FlappyShutterField GuardShutters;

        //  움직이는 장애물 콜라이더가 지금 켜져 있을 수 있나. 꺼져 있으면 Step이 틱마다 OverlapCapsule을 안 부른다 —
        //  기존 검사는 문지기를 끈 채 돌고 지금 맵엔 보통 풍차가 없어서, 이걸 안 가리면 클린런이 세 배 넘게 느려졌다.
        private static bool moversLive;

        private static void SetGuardsActive(bool active)
        {
            foreach (GuardInstance g in Guards) { g.Root.SetActive(active); }
            moversLive = (active && Guards.Count > 0) || (Windmills != null && Windmills.Count > 0)
                         || (MineMovers != null && MineMovers.Count > 0);
            Physics.SyncTransforms();
            posedTick = long.MinValue;   // 켜고 끈 뒤엔 자세를 다시 세운다
        }

        //  마지막으로 세운 틱. 자세는 틱만의 함수라 같은 틱을 다시 세워도 결과가 같은데,
        //  PoseForTick은 Physics.SyncTransforms까지 부르므로 공짜가 아니다 — 굴려 보기가
        //  같은 틱을 여러 번 지나가므로 이 한 줄이 그 값을 절반으로 줄인다.
        private static long posedTick = long.MinValue;

        //  봇이 쓰는 자유공간 캐시. 풍차 자세와 <b>같은 틱에 묶여야</b> 하므로 Windmills와 같은
        //  자리에 둔다 — 둘을 따로 넘기면 한쪽만 갱신한 채 재는 길이 생긴다(그게 이번에 고친
        //  버그였다: 아치 훑기는 그 틱을 보는데 바닥 규칙은 옛 각도를 봤다).
        private static FreeSpaceGrid BotGrid;

        //  이 틱을 재기 전에 세계를 그 틱 모습으로 맞춘다: 날개를 그 틱 각도로 세우고, 봇의
        //  자유공간 캐시도 그 틱 칸으로 바꾼다. <b>봇이 한 틱에 묻는 값은 전부 이 한 줄 뒤에서
        //  나와야 한다.</b>
        private static void BeginBotTick(long tick)
        {
            PoseWindmills(tick);
            BotGrid?.SetTick(tick);
        }

        //  전수 탐색이 보는 "굳은 벽"의 자세. 재현 가능한 기준이어야 하므로 못박아 둔다 —
        //  ②의 낌 스캔(RestWindmills)도 같은 틱 0을 기준으로 삼는다.
        private const long SearchPoseTick = 0;

        private static void PoseWindmills(long tick)
        {
            if ((Windmills == null && Guards.Count == 0 && MineMovers == null) || posedTick == tick)
            {
                return;
            }
            Windmills?.PoseForTick(tick, TickSeconds);
            GuardShutters?.PoseForTick(tick, TickSeconds);
            MineMovers?.PoseForTick(tick, TickSeconds);
            posedTick = tick;
        }

        //  사람이 이 검사를 보고 있나. 대화상자를 띄워도 되는지가 여기서 갈린다 — 자세한 이유는
        //  <see cref="LOP.MapTools.CheckBailout"/> 참고(사람 없을 때 띄우면 잡이 멎는다).
        //  <b>InternalEditorUtility.isHumanControllingUs로는 못 가른다</b>: 이 검사를 돌리는
        //  백그라운드 잡(unity cmd script eval --file … --detach)도 <i>정상 실행된 에디터</i> 안에서 도는
        //  것이라 그 값이 참이다. 그래서 "부르는 쪽이 사람 없음을 밝히는" 플래그로 가른다 —
        //  메뉴로 들어오면 사람이 있는 것이고, RunHeadless로 들어오면 없는 것이다.
        private static bool humanWatching = true;

        //  더 못 하겠을 때 알리는 유일한 자리. 부른 쪽은 곧바로 돌아가야 한다.
        private static void Bail(string message)
        {
            LOP.MapTools.CheckBailout.Report(humanWatching, "Flappy 맵 검사", message,
                (title, body) => EditorUtility.DisplayDialog(title, body, "확인"),
                body => Debug.LogError($"[맵 검사] {body}"));
        }

        //  빠름 모드가 무엇을 안 돌렸는지 <b>리포트가 스스로 밝히는</b> 문구. 여기 한 군데서만
        //  쓴다 — 머리말과 빈 절이 다른 말을 하면 읽는 사람이 무엇을 못 본 건지 모른다.
        private const string PhaseSweepSkipNote =
            "① 위상 훑기를 건너뛰었다(검사 시간의 대부분이라 정적 지형을 고치는 동안은 끈다).";

        [MenuItem("LOP/Debug/Flappy 맵 검사")]
        public static void Check() => Run(humanWatching: true, skipPhaseSweep: false);

        /// <summary>정적 지형을 고쳐 가며 볼 때 쓰는 모드 — 위상 훑기(검사 시간의 대부분)를
        /// 건너뛴다. 도는 장애물의 위상별 통과 여부는 <b>답하지 않는다</b>.</summary>
        [MenuItem("LOP/Debug/Flappy 맵 검사 (빠름 — 위상 훑기 건너뜀)")]
        public static void CheckFast() => Run(humanWatching: true, skipPhaseSweep: true);

        /// <summary>사람 없이 도는 백그라운드 잡(<c>unity cmd script eval --file … --detach</c>)에서 부른다 —
        /// 막혔을 때 대화상자로 멎지 않고 에러 로그를 남기고 끝난다.</summary>
        public static void RunHeadless() => Run(humanWatching: false, skipPhaseSweep: false);

        /// <summary><see cref="RunHeadless"/>의 빠름 모드 — 백그라운드 잡에서도 메뉴 없이 켤 수 있게.</summary>
        public static void RunHeadlessFast() => Run(humanWatching: false, skipPhaseSweep: true);

        public static void Run(bool humanWatching, bool skipPhaseSweep = false)
        {
            FlappyMapPlayabilityCheck.humanWatching = humanWatching;
            var totalWatch = System.Diagnostics.Stopwatch.StartNew();
            //  되돌리기가 검사 전체를 얼마나 무겁게 하는지는 재서 알아야 한다 — 되돌리는 틱 수
            //  (CounterfactualTicks)를 줄일지 말지가 이 숫자로 갈린다. 리포트에는 안 넣는다:
            //  리포트를 돌릴 때마다 달라지는 문자열로 만들지 않는다.
            var counterfactualWatch = new System.Diagnostics.Stopwatch();
            resumeShortcutVerified = false;
            int mapMask = CheckMapMask();
            if (TryReadBounds(mapMask, out Bounds bounds) == false)
            {
                Bail("맵 층(Default·Hologram)에 콜라이더가 없다 — 맵 씬을 먼저 열어라.\n"
                   + "예: Assets/Art/Scenes/FlappyRaceMap.unity");
                return;
            }
            SearchMinY = bounds.min.y;
            SearchMaxY = bounds.max.y;
            //  ①③이 같은 행(TbFlappyConfig)에서 몸/이동 값과 추격자 값을 모두 쓰므로 한 번만
            //  읽는다 — 예전엔 FlappyShape용·추격자용으로 같은 .bytes를 두 번 읽고 파싱했다.
            if (TryReadFullConfig(out LOP.FlappyConfig config) == false)
            {
                Bail("MasterData에서 FlappyConfig를 못 읽었다 — 패키지 StreamingAssets를 확인하라.");
                return;
            }
            string unsupported = LOP.MapTools.CheckBailout.UnsupportedBody(config.BodyRadius, config.BodyLength);
            if (unsupported != null)
            {
                Bail(unsupported);
                return;
            }
            var shape = ShapeFrom(config);
            ScanAirflows();
            var spawns = ReadSpawns();
            if (spawns.Count == 0)
            {
                Bail("맵에 SpawnPoint 마커가 없다 — 게임과 같은 마커를 읽는다.");
                return;
            }
            if (TryReadFinishX(out float finishX, out int finishMarkerCount) == false)
            {
                Bail($"맵에 FinishLine 마커가 정확히 하나 있어야 한다 (발견: {finishMarkerCount}개)."
                   + "\n서버 룰(FlappyRaceRuleSystem)이 이 조건이면 매치 시작 시 죽는다.");
                return;
            }
            //  결승선이 스폰보다 앞이거나 같으면 코스가 거꾸로거나 길이 0이다 — CleanRunSearch가
            //  이런 코스를 스스로 거부하긴 하지만(순수 계층의 방어), 그 전에 여기서 잡아야
            //  "검사해 보니 통과"가 아니라 "이 맵은 애초에 검사할 수 없다"고 바로 알린다.
            var backwardSpawns = new List<string>();
            foreach (var spawn in spawns)
            {
                if (spawn.Position.x >= finishX)
                {
                    backwardSpawns.Add($"{spawn.Name}(x={spawn.Position.x:F1})");
                }
            }
            if (backwardSpawns.Count > 0)
            {
                Bail($"결승선(x={finishX:F1})이 스폰보다 앞이거나 같다 — 코스가 거꾸로거나 길이가 0이다.\n"
                   + $"문제 스폰: {string.Join(", ", backwardSpawns)}");
                return;
            }

            //  풍차를 모은다. 게임에서는 맵 로드가 마커의 [Inject]로 채우지만, 이 검사기는 DI 없이
            //  에디터에서 도는 도구라 씬에서 직접 긁는다.
            //  <b>끝나면 원래 자세로 되돌린다</b>(아래 finally) — 이 도구가 씬을 더럽히면 안 된다.
            //  맵 씬은 커밋하지 않는 로컬 픽스처라, 자세가 남으면 진단이 diff로 새어 나간다.
            Windmills = CollectWindmills(out var windmillPoses, out var windmillSpecs,
                                         out var windmillInstances);
            MineMovers = FlappySceneMovers.Collect();
            if (MineMovers.Count > 0)
            {
                Debug.Log($"[맵 검사] 움직이는 장애물 {MineMovers.Count}개 — 틱마다 자세를 다시 세운다.");
                //  관문이 장애물에 걸치는지 가를 x 범위 — 한 주기를 세워 보고 구운 자세로 되돌린다(아래 posedTick 초기화가 캐시를 비운다).
                MineMovers.MeasureXExtents(TickSeconds);
            }
            //  리포트는 아래 finally가 MineMovers를 비운 뒤에 쓰므로 거기서 쓸 값은 지금 적어 둔다.
            int mineMoverCount = MineMovers.Count;
            int minePhaseTicks = MineMovers.Count > 0 ? MineMovers.PhaseSpaceTicks(TickSeconds) : 0;
            CollectGuards();
            SetGuardsActive(false);
            posedTick = long.MinValue;
            //  이 도구는 씬을 읽기만 한다 — 그래도 자세를 세우느라 컴포넌트를 건드리므로,
            //  들어올 때 깨끗했으면 나갈 때도 깨끗한지 끝에서 확인해 남긴다(맵 씬은 커밋하지
            //  않는 로컬 픽스처라, 더티가 남으면 진단이 diff로 새어 나간다).
            var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool sceneWasDirty = activeScene.isDirty;

            //  게임과 같은 두 원(몸통 + 기수 머리) 판정 — 이 질의를 쓰는 쓸기·이동이 전부 머리까지 본다.
            var unityQuery = new GameFramework.Physics.UnityCollisionQuery();
            var query = new LOP.FlappyTwoCircleQuery().Reset(unityQuery, shape.Head);
            //  머리는 새의 기울기만큼 돈다(spec 2026-12-10 §1.1) — 모든 비행이 이 질의 하나를 물려받으므로, 틱마다 AimHead로
            //  그 상태의 기울기에 머리를 세운다.
            headQuery = query;
            headInner = unityQuery;
            //  전수 탐색이 쓰는 캐시 — <b>틱을 안 가린다</b>(tickWindow: 0). 탐색은 격자 위의
            //  도달 가능성을 세는 것이라 "언제 그 자리에 닿느냐"를 들고 있지 않아, 물어볼 틱
            //  자체가 없다. 그래서 도는 장애물은 저장된 각도의 정적 벽으로 보인다 — 그 한계는
            //  리포트 머리말이 그대로 말한다(아래 windmillSpecs 주의).
            var grid = new FreeSpaceGrid(shape, mapMask, tickWindow: 0);
            //  전수 탐색의 "한 틱 나아가면 닿나" — <b>게임의 진짜 이동 커널 그 자체</b>다
            //  (FlappyTickSweep이 KinematicMover를 그대로 부른다). 예전엔 도착점 하나를 눈금에
            //  붙여 정지 캡슐로 찍었는데, 커널은 캡슐을 한 틱 쓸고 벽에서 0.02m를 띄우므로
            //  탐색이 커널보다 관대했고 찾은 경로가 재생에서 벽에 걸렸다.
            //  캐시는 안 붙인다 — 질의가 (x, y, 세로속도) 연속값이라 같은 질문이 두 번 오지
            //  않는다(탐색은 상태마다 딱 한 번 묻는다). 캐시를 붙이려면 다시 눈금에 붙여야
            //  하고, 그러면 이 과제가 없앤 관대함이 그대로 돌아온다.
            //  전수 탐색의 상태는 (x, y, 세로 속도)뿐이라 기울기를 세로 속도의 목표 각도로 둔다 — 시뮬은 몇 틱에 걸쳐 따라가므로
            //  날갯짓 직후 몇 틱은 탐색이 머리를 더 돌려 본다(근사, 내 결정). 봇·재생은 게임처럼 따라간다(BirdState.Tilt).
            var rawSearchSweep = SearchTickSweep(shape, mapMask, query);
            FlappyShape tiltShape = shape;
            LOP.MapTools.TickSweepProbe searchSweep = (x, y, vy) =>
            {
                AimHead(tiltShape, LOP.FlappyTilt.Target(vy, tiltShape.FlapImpulse, tiltShape.MaxFallSpeed));
                return rawSearchSweep(x, y, vy);
            };
            //  ①의 탐색은 <b>갈림길을 전부 막고</b> 돈다 — 그래야 탐색으로 얻은 ✅가 "안전한 길이 있다"는 뜻이 된다.
            //  (봇은 지름길을 모르고 날아서 봇 ✅는 이 약속 밖이다 — 그래서 🔀 절이 따로 증명한다.)
            var branches = ReadBranches();
            var branchRects = branches.ConvertAll(b => b.Rect);
            LOP.MapTools.TickSweepProbe mainSweep = branches.Count == 0
                ? searchSweep
                : (x, y, vy) => LOP.MapTools.ShortcutRule.ForbidsShortcut(branchRects, x, y) == false
                                && searchSweep(x, y, vy);
            //  봇이 쓰는 캐시는 <b>틱을 가린다</b> — 봇은 매 틱 자기가 몇 틱째인지 알고 날기
            //  때문에(BirdState.Tick) 그 틱의 자세에서 잰 답만 쓸 수 있다. 그래서 탐색 캐시와
            //  합칠 수 없다: 같은 칸에 대해 둘이 서로 다른 질문("아무 때나 뚫렸나" vs "이 틱에
            //  뚫렸나")을 한다.
            //  창은 굴려 보기 지평 + 2다. 굴려 보기는 한 틱에서 앞으로 RolloutHorizon틱을 두
            //  갈래로 굴리므로 한 번에 살아 있는 틱이 [T, T+59]이고, 다음 틱엔 [T+1, T+60]이라
            //  둘을 합쳐 61틱이 겹친다. 하나 더 얹어 그 겹침이 스스로를 밀어내지 않게 한다.
            var botGrid = new FreeSpaceGrid(shape, mapMask, tickWindow: RolloutHorizon + 2);
            BotGrid = botGrid;
            var cleanRuns = new List<LOP.MapTools.SpawnCleanRun>();
            string shortcutSection = null;
            string trapSection;
            //  null/빈 리스트면 취소 안 됨. 취소되면 "몇 개 중 몇 개만" 문구를 담아 report 맨
            //  앞에 붙인다 — 콘솔 경고는 화면을 떠나면 안 남지만 report 문자열은 붙여넣기로
            //  돌아다니기 때문이다.
            string cleanRunCancelNote = null;
            string heightSweepCancelNote = null;
            string phaseSweepCancelNote = null;
            string pinchSweepCancelNote = null;
            var heightSweep = new List<LOP.MapTools.HeightSweepRow>();
            var phaseSweep = new List<LOP.MapTools.PhaseSweepRow>();
            var placements = new List<LOP.MapTools.ObstaclePlacement>();
            //  null이면 "안 훑었다"는 뜻이다 — 빈 리스트("훑었는데 좁은 데가 없다")와 다르다.
            List<LOP.MapTools.StaticPinch> pinches = null;
            List<LOP.MapTools.Gate> gates = null;
            //  ②-c가 덧붙일 <b>갈림</b>. pinches와 같은 이유로 null이 "안 훑었다"다.
            List<LOP.MapTools.StaticSplit> splits = null;
            //  ① 진단 — 관문 통과가 쓸 궤적. 스폰 넷과 높이 훑기 18줄이 <b>이미 나는 비행</b>이라
            //  여기 담는 것은 기록뿐이다(다시 날리지 않는다).
            var gateFlights = new List<GateFlight>();
            string gateSection = null;
            //  ① 진단 — 관문 앞 판단. 관문 절과 같은 재료(이미 난 비행)로 만든다.
            string approachSection = null;
            //  ②-c 갈림에서 <b>별개 공간</b>으로 걸러낸 개수. 0이면 거른 것이 없다.
            int separateSpaces = 0;
            //  밴드가 이만큼은 돼야 어떤 위상에서도 통과가 보장된다 — 날갯짓 아치 + 몸 높이.
            //  숫자를 박지 않고 실제 물리값에서 유도한다.
            float requiredBand = LOP.MapTools.ObstaclePlacementRule.RequiredBand(
                shape.FlapImpulse, shape.Gravity, TickSeconds, shape.Top);
            List<string> trapCancelNotes = new List<string>();
            //  이 두 덩이는 <b>재지 않고 있었다</b> — 다른 절은 전부 제 시간을 콘솔에 찍는데
            //  여기만 빈칸이라, 검사가 느려졌을 때 "전체 몇 분" 말고는 볼 수가 없었다(실제로
            //  한 번 엉뚱한 데를 의심하는 데 썼다). 리포트에는 안 넣는다 — 리포트를 돌릴 때마다
            //  달라지는 문자열로 만들지 않는다는 이 파일의 규칙 그대로다.
            var cleanRunWatch = new System.Diagnostics.Stopwatch();
            var searchWatch = new System.Diagnostics.Stopwatch();
            try
            {
                //  ① 자리마다 따로 — 넷 중 하나라도 되면 통과로 뭉치면 공정성 문제가 안 보인다.
                //  자리마다 봇을 먼저 날린다: 통과하면 진짜 물리로 끝까지 간 궤적이 있으므로
                //  그 자리는 증명된 것이다 — 가장 오래 걸리는 단계(자리당 약 2억 회 내부
                //  반복)인 전수 탐색을 아예 안 돌려도 된다. 실패한 자리에만 탐색을 돌려
                //  "맵이 불가능"인지 "봇이 못 간 것"인지 가른다. 정상적인 맵에서는 탐색이
                //  아예 안 돌아 검사가 몇 분에서 몇 초가 된다.
                //
                //  ②-b 배치 검사를 <b>클린런보다 먼저</b> 돌린다 — 산술이라 금방 끝나고(진행률이
                //  필요 없다), 여기서 나온 원반(허브 자리 + 팔 길이)을 자리마다 바로 써서
                //  "이 통과가 날개 각도와 무관한가"를 같은 줄에 적기 때문이다. 원반 반지름은
                //  회전 중심에서 잰 거리라 날개가 어느 각도에 서 있든 같은 값이다 — 그래서
                //  클린런 앞에 두든 뒤에 두든 숫자가 달라지지 않는다.
                placements = MeasurePlacements(windmillInstances, mapMask, requiredBand,
                                               SearchMinY, SearchMaxY);
                cleanRunWatch.Start();
                for (int i = 0; i < spawns.Count; i++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Flappy 맵 검사 (1/3 클린런)",
                            $"{spawns[i].Name} — 봇 비행", i / (float)spawns.Count))
                    {
                        Debug.LogWarning("[맵 검사] 취소됨 — 결과가 불완전하다.");
                        //  콘솔 경고만으로는 부족하다 — 리포트 문자열 자체가 나중에 화면을 떠나
                        //  붙여넣기로 돌아다니므로, "빠진 스폰"과 "애초에 없는 스폰"을 구분할 표시를
                        //  그 문자열 안에 남긴다(아래 report 조립부의 취소 배너).
                        cleanRunCancelNote = $"클린런 — 스폰 {i}/{spawns.Count}개만 검사됨";
                        break;
                    }

                    //  봇이 통과하면 진짜 물리로 끝까지 간 궤적이 있으므로 증명이다 — 탐색을
                    //  안 돌린다. SearchMinY/SearchMaxY를 그대로 넘겨 탐색과 같은 대역을 보게
                    //  한다(다른 대역을 보면 "같은 질문에 답했다"고 할 수 없다).
                    var trace = new List<FlightStep>();
                    BotFlight flight = FlyBot(spawns[i].Position, finishX, shape, mapMask, query,
                                              SearchMinY, SearchMaxY, botGrid.IsFree, botGrid.IsFreeExact,
                                              trace: trace);
                    RecordGateFlight(gateFlights, spawns[i].Name, trace, flight);
                    //  되돌리기 — 봇이 못 간 자리에서만 묻는다. 통과한 자리엔 되돌릴 죽음이 없고,
                    //  파묻힌 자리는 애초에 날지도 못했다.
                    var counterfactual = default(LOP.MapTools.Counterfactual);
                    if (flight.Reached == false && flight.SpawnBlocked == false)
                    {
                        EditorUtility.DisplayProgressBar("Flappy 맵 검사 (1/3 클린런)",
                            $"{spawns[i].Name} — 되돌리기", i / (float)spawns.Count);
                        counterfactualWatch.Start();
                        counterfactual = ProbeCounterfactual(
                            spawns[i].Position, finishX, shape, mapMask, query,
                            SearchMinY, SearchMaxY, botGrid.IsFree, botGrid.IsFreeExact, flight, trace);
                        counterfactualWatch.Stop();
                    }
                    //  진단은 봇이 통과했든 실패했든 같은 값을 담아 둔다 — 리포트는 BotReached가
                    //  참이면 이 값을 아예 안 읽는다("증명된 자리는 부검하지 않는다"), 그래서
                    //  여기서 성공/실패로 갈라 만들 이유가 없다.
                    var botDiagnostics = new LOP.MapTools.BotDiagnostics(
                        flight.EndX, flight.EndY, flight.Touched, flight.Ticks, flight.BlindTicks,
                        flight.FarthestX, flight.TickLimit,
                        flight.HitColliderPath, flight.HitVerticalSpeed,
                        flight.VetoedTicks, flight.UnwillingTicks, counterfactual,
                        flight.RolloutDeviations);
                    //  스폰이 지형에 파묻혀 있다. 봇도 탐색도 이 자리엔 답할 것이 없으므로
                    //  ✅/🟡/❌ 어디에도 섞지 않고 제 판정으로 낸다 — 특히 "봇이 통과했으니
                    //  탐색 생략"이라는 단축평가에 걸리면 안 된다(그게 이 자리를 ✅로 만들던
                    //  바로 그 경로다). 탐색도 돌리지 않는다: 출발점이 막혔다는 같은 사실을
                    //  다시 확인해 ❌를 찍으면 "맵이 불가능"으로 읽혀 고칠 곳을 잘못 짚는다.
                    if (flight.SpawnBlocked)
                    {
                        cleanRuns.Add(new LOP.MapTools.SpawnCleanRun(
                            spawns[i].Name, spawns[i].Position.y,
                            new LOP.MapTools.CleanRunResult(false, System.Array.Empty<bool>(), 0f, 0f, 0, 0f),
                            verifiedByReplay: false, botReached: false, botFlaps: 0,
                            bot: botDiagnostics, spawnInsideTerrain: true));
                        continue;
                    }
                    if (flight.Reached)
                    {
                        cleanRuns.Add(new LOP.MapTools.SpawnCleanRun(
                            spawns[i].Name, spawns[i].Position.y,
                            //  탐색을 안 돌렸으므로 채울 값이 없다 — 빈 CleanRunResult. 최협
                            //  회랑 세 자리가 0인 것은 이미 "측정 안 됨"의 신호이고(R11),
                            //  리포트는 BotReached가 참이면 이 필드를 아예 안 본다.
                            new LOP.MapTools.CleanRunResult(true, System.Array.Empty<bool>(), 0f, 0f, 0, 0f),
                            verifiedByReplay: true, botReached: true, botFlaps: flight.FlapCount,
                            bot: botDiagnostics,
                            //  봇이 실제로 난 궤적을 원반과 견준다 — 탐색을 안 돌렸으니
                            //  이 자리에서 "그 통과"라고 할 경로는 이것뿐이다.
                            discs: JudgeDiscs(BotPathOf(trace, flight, shape), shape, placements)));
                        continue;
                    }

                    //  봇이 못 갔다. 맵이 불가능한 건지 봇이 못 한 건지는 전수 탐색만 가른다.
                    EditorUtility.DisplayProgressBar("Flappy 맵 검사 (1/3 클린런)",
                        $"{spawns[i].Name} — 봇 실패, 전수 탐색", i / (float)spawns.Count);
                    var options = new LOP.MapTools.CleanRunOptions(
                        startX: spawns[i].Position.x, startY: spawns[i].Position.y, finishX: finishX,
                        minY: SearchMinY, maxY: SearchMaxY,
                        forwardSpeed: shape.ForwardSpeed, flapImpulse: shape.FlapImpulse,
                        gravity: shape.Gravity, maxFallSpeed: shape.MaxFallSpeed,
                        tickSeconds: TickSeconds, heightGrid: HeightGrid,
                        upAccel: shape.AirflowUpAccel, riseCap: shape.AirflowRiseCap,
                        shaftGravityMult: shape.ShaftGravityMult);
                    searchWatch.Start();
                    var result = LOP.MapTools.CleanRunSearch.Run(options, grid.IsFreeExact, mainSweep, SampleAirflow);
                    var replay = default(LOP.MapTools.ReplayMismatch);
                    //  탐색이 그 경로의 틱마다 "새가 여기 있다"고 믿었던 높이. 탐색은 경로만
                    //  돌려주고 높이는 안 들고 있으므로, 같은 산술로 날갯짓 순서를 다시 굴려
                    //  얻는다(CleanRunSearch.PathHeights). 탐색이 높이를 눈금에 반올림하지
                    //  않으므로 이 값은 아래 재생과 같아야 한다 — 갈리면 그 차이가 곧 결함이다.
                    float[] searchHeights = result.Reachable
                        ? LOP.MapTools.CleanRunSearch.PathHeights(options, result.Flaps, SampleAirflow)
                        : System.Array.Empty<float>();
                    //  재생이 지나간 자리를 그대로 받아 둔다 — 이 경로가 곧 ✅의 근거이므로,
                    //  "그 ✅가 날개 각도와 무관한가"도 <b>같은 경로</b>로 재야 한다.
                    var replayPath = new List<Vector3>();
                    bool verified = result.Reachable
                        && VerifyByReplay(spawns[i].Position, result.Flaps, shape, mapMask, query,
                                          searchHeights, out replay, replayPath);
                    searchWatch.Stop();
                    cleanRuns.Add(new LOP.MapTools.SpawnCleanRun(
                        spawns[i].Name, spawns[i].Position.y, result, verified,
                        botReached: false, botFlaps: flight.FlapCount, bot: botDiagnostics,
                        replay: replay,
                        //  증명 못 한 자리(🟡/❌)에는 리포트가 이 값을 안 찍는다 — 그래도 채워
                        //  두는 편이 "증명된 자리만 골라 재는" 분기를 여기 또 두는 것보다 단순하다.
                        discs: verified ? JudgeDiscs(replayPath, shape, placements) : default));
                }
                //  🔀 갈림길 — 스폰 1에서 안전한 길 + 갈림길마다 한 번씩 날린다. 갈림길이 없거나
                //  클린런을 중간에 취소했으면 건너뛴다 — 취소한 사람을 전수 탐색 여러 번 더 기다리게
                //  하지 않는다.
                if (branches.Count > 0 && cleanRunCancelNote == null)
                {
                    shortcutSection = ProveShortcuts(spawns[0].Position, finishX, shape, mapMask, query,
                                                     grid, searchSweep, mainSweep, branches,
                                                     out var branchFlaps, out var safePath, out bool safeVerified);
                    //  🚪만 검사(FlappyMapGuardOnlyCheck)가 이 지형 증명을 다시 쓴다.
                    SaveGuardCache(spawns[0].Position, branchFlaps, safePath, safeVerified);
                    if (Guards.Count > 0)
                    {
                        shortcutSection += "\n\n" + GuardSection(spawns[0].Position, shape, mapMask, query,
                                                                  branches, branchFlaps, safePath, safeVerified);
                    }
                }
                cleanRunWatch.Stop();
                //  둘로 갈라 찍는다 — 봇 비행과 전수 탐색은 비용의 성질이 아주 달라서다(비행은
                //  틱마다 캡슐 검사, 탐색은 격자 위 너비우선). 뭉쳐 찍으면 어느 쪽이 커졌는지
                //  못 본다. 되돌리기는 아래에서 따로 찍으므로 여기서는 비행 쪽에 섞여 있다.
                Debug.Log($"[맵 검사] 클린런 {spawns.Count}자리 — {cleanRunWatch.ElapsedMilliseconds}ms"
                        + $" (봇 비행+되돌리기 {cleanRunWatch.ElapsedMilliseconds - searchWatch.ElapsedMilliseconds}ms"
                        + $" · 전수 탐색+재생 {searchWatch.ElapsedMilliseconds}ms)");

                //  ① 진단 — 위상 훑기. 판정이 아니다(위 cleanRuns는 여전히 틱 0 한 위상만 본다).
                //  스폰 넷만 훑는다 — 높이 훑기 18줄까지 훑으면 비용이 그대로 18배가 된다.
                if (cleanRunCancelNote == null && skipPhaseSweep == false)
                {
                    var phaseWatch = System.Diagnostics.Stopwatch.StartNew();
                    phaseSweep = SweepPhases(spawns, finishX, shape, mapMask, query, botGrid,
                                             PhaseSpaceOf(windmillSpecs, minePhaseTicks), PhaseSweepStride,
                                             out phaseSweepCancelNote);
                    phaseWatch.Stop();
                    Debug.Log($"[맵 검사] 위상 훑기 {phaseSweep.Count}자리 — {phaseWatch.ElapsedMilliseconds}ms");
                }

                //  ① 진단 — 시작 높이 훑기. 판정이 아니다(위 cleanRuns에 안 들어간다).
                //  스폰 넷이 서로 15m 벌어져 있는데도 봇이 같은 자리에서 멈추면, 그게 지형
                //  때문인지 봇이 시작 높이를 흘려버리는 탓인지 스폰만 봐서는 못 가른다.
                //  스폰이 아닌 높이에서도 날려 결과가 연속으로 변하는지 본다.
                //  ①을 취소했으면 진단도 안 돌린다 — 그만하라는 뜻이지 "판정만 그만"이 아니다.
                if (cleanRunCancelNote == null)
                {
                    //  이 진단이 검사 전체를 얼마나 무겁게 하는지는 재서 알아야 한다 — 리포트에
                    //  넣지 않는 것은 리포트를 시간에 따라 달라지는 문자열로 만들지 않기 위해서다.
                    var sweepWatch = System.Diagnostics.Stopwatch.StartNew();
                    heightSweep = SweepStartHeights(spawns, finishX, shape, mapMask, query,
                                                    botGrid, counterfactualWatch, gateFlights,
                                                    out heightSweepCancelNote);
                    sweepWatch.Stop();
                    Debug.Log($"[맵 검사] 진단 높이 훑기 {heightSweep.Count}줄 — {sweepWatch.ElapsedMilliseconds}ms");
                }

                //  ② 기존 낌 스캔 — 본문은 그대로다.
                var trapWatch = System.Diagnostics.Stopwatch.StartNew();
                trapSection = ScanTraps(shape, bounds, mapMask, query, out var trapScanCancelNotes);
                trapCancelNotes = trapScanCancelNotes;
                trapWatch.Stop();
                Debug.Log($"[맵 검사] ② 낌 스캔 — {trapWatch.ElapsedMilliseconds}ms");

                //  ②-c 정적 좁힘 — 코스 전체를 세로로 훑으므로 여기는 진행률이 필요하다.
                var pinchWatch = System.Diagnostics.Stopwatch.StartNew();
                var pinchColumns = SweepStaticPinches(spawns[0].Position.x, finishX, mapMask,
                                                      windmillInstances, MineMovers?.Colliders,
                                                      out pinchSweepCancelNote,
                                                      out var enclosedPerColumn);
                pinches = LOP.MapTools.StaticPinchRule.Segments(pinchColumns, requiredBand, PinchSampleStep);
                //  ②-d 관문 박자 — 같은 훑기 결과를 다시 쓴다(새로 훑지 않는다).
                gates = LOP.MapTools.GateRhythmRule.Find(
                    pinchColumns,
                    LOP.MapTools.GateRhythmRule.TargetWindow(
                        shape.FlapImpulse, shape.Gravity, TickSeconds, shape.Top));
                //  접기 <b>전</b>의 창으로 갈림을 센다 — PinchColumn은 이미 "가장 넓은 창 하나"로
                //  접힌 값이라 거기서는 칸막이가 보이지 않는다(그게 이 절의 맹점이었다).
                //  칸막이가 아치+몸보다 두꺼운 것은 갈림이 아니라 <b>별개 공간</b>이다 — 그만큼
                //  두꺼우면 한쪽 창에서 다른 창으로 옮겨 갈 일이 없으므로, 같은 회랑의 두 길이
                //  아니라 서로 다른 공간이다(실측에서 28.1m / 22.8m / 11.0m짜리가 잡음이었다).
                splits = LOP.MapTools.StaticPinchRule.WithoutSeparateSpaces(
                    LOP.MapTools.StaticPinchRule.Splits(
                        GateColumnsOf(enclosedPerColumn, spawns[0].Position.x), shape.Top,
                        PinchSampleStep, SplitMinLength),
                    requiredBand, out separateSpaces);
                pinchWatch.Stop();

                //  ① 진단 — 관문 통과. 판정이 아니다(cleanRuns에 안 들어간다). 위 훑기가 낸
                //  "접기 전 창"과 이미 난 비행의 궤적만 쓰므로 새로 날리는 비행이 없다.
                var gateWatch = System.Diagnostics.Stopwatch.StartNew();
                gateSection = BuildGateSection(gateFlights, spawns[0].Position.x, enclosedPerColumn,
                                               shape, requiredBand, windmillInstances, MineMovers,
                                               out approachSection);
                gateWatch.Stop();
                Debug.Log($"[맵 검사] 관문 통과 진단 — {gateWatch.ElapsedMilliseconds}ms");
                //  비용은 콘솔에만 남긴다 — 리포트를 돌릴 때마다 달라지는 문자열로 만들지 않는다.
                Debug.Log($"[맵 검사] 정적 좁힘 훑기 {pinchColumns.Count}칸 — {pinchWatch.ElapsedMilliseconds}ms");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                RestoreWindmills(windmillPoses);
                MineMovers?.Restore();
                MineMovers = null;
                RestoreGuards();
                Windmills = null;
                moversLive = false;
                BotGrid = null;
                posedTick = long.MinValue;
                Debug.Log($"[맵 검사] 씬 더티: 들어올 때 {sceneWasDirty} → 나갈 때 {activeScene.isDirty}");
            }

            //  ③ 산수라 진행률이 필요 없다. spawns[0] 하나만 놓고 계산한다 — 이 맵은 넷 다
            //  x=−2로 같아 무해하지만, 스폰이 x축으로 어긋난 맵에서는 이 예산이 "그 자리 하나의
            //  것"이지 전원 것이 아니다. 아래에서 그 전제가 깨졌는지 확인해 경고를 붙인다.
            var budget = LOP.MapTools.StunBudget.Curve(config, spawns[0].Position.x, finishX, stepSeconds: 10f);
            var earliest = LOP.MapTools.StunBudget.FindEarliestCatch(config, spawns[0].Position.x, finishX);

            string entrance = BuildingEntranceSection();
            if (entrance != null)
            {
                shortcutSection = string.IsNullOrEmpty(shortcutSection) ? entrance : shortcutSection + "\n\n" + entrance;
            }

            string report = LOP.MapTools.PlayabilityReport.Build(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                spawns[0].Position.x, finishX, config, cleanRuns, trapSection, budget, earliest,
                HeightGrid, SearchMinY, SearchMaxY, heightSweep, phaseSweep, placements, requiredBand,
                pinches, PinchSampleStep, gateSection, splits, separateSpaces, approachSection,
                skipPhaseSweep ? PhaseSweepSkipNote : null,
                //  빠름 모드에서도 찍는다 — 콜라이더를 한 번 순회하는 것뿐이라 싸다.
                ScanBlockDepths(mapMask, config.BodyRadius),
                gates,
                LOP.MapTools.GateRhythmRule.TargetWindow(shape.FlapImpulse, shape.Gravity,
                                                         TickSeconds, shape.Top),
                LOP.MapTools.GateRhythmRule.TargetSpacing(config.ForwardSpeed),
                LOP.MapTools.LayerContract.Section(
                    ScanLayerBlocks(mapMask, config.BodyRadius), GameplayMaterials),
                LOP.MapTools.BoostPadRule.Section(
                    ScanBoostPads(mapMask, shape, config.DashDuration, config.DashMult), config.ForwardSpeed, config.DashMult,
                    //  충돌 한 번의 손실 — 스턴 시간 동안 아예 안 나아간 거리다.
                    config.StunTime * config.ForwardSpeed),
                shortcutSection);

            //  스폰 x가 서로 다르면 ③이 spawns[0] 하나로 낸 예산을 전원 것처럼 읽으면 안 된다.
            bool spawnXMismatch = false;
            for (int i = 1; i < spawns.Count; i++)
            {
                if (Mathf.Approximately(spawns[i].Position.x, spawns[0].Position.x) == false)
                {
                    spawnXMismatch = true;
                    break;
                }
            }
            if (spawnXMismatch)
            {
                report = "⚠️ 스폰들의 x가 서로 다르다 — ③ 스턴 예산은 "
                    + $"{spawns[0].Name}(x={spawns[0].Position.x:F1}) 하나로만 계산됐다."
                    + " 다른 자리의 예산은 다를 수 있다.\n\n" + report;
            }
            //  취소됐으면 report 맨 앞에 못 보고 지나칠 수 없게 배너를 붙인다 — ②는 이미 자기
            //  절 안에 취소 문구를 갖고 있지만(BuildTrapSection), ①은 PlayabilityReport의 절이라
            //  거기 손대지 않고 여기서 요약해 알린다.
            if (cleanRunCancelNote != null || heightSweepCancelNote != null
                || phaseSweepCancelNote != null || pinchSweepCancelNote != null
                || trapCancelNotes.Count > 0)
            {
                var banner = new StringBuilder();
                banner.AppendLine("⚠️⚠️⚠️ 이 검사는 도중에 취소됐다 — 아래 결과는 불완전하다 ⚠️⚠️⚠️");
                if (cleanRunCancelNote != null)
                {
                    banner.AppendLine($"  ① {cleanRunCancelNote}");
                }
                if (phaseSweepCancelNote != null)
                {
                    banner.AppendLine($"  ① {phaseSweepCancelNote}");
                }
                if (heightSweepCancelNote != null)
                {
                    banner.AppendLine($"  ① {heightSweepCancelNote}");
                }
                foreach (var note in trapCancelNotes)
                {
                    banner.AppendLine($"  ② {note}");
                }
                if (pinchSweepCancelNote != null)
                {
                    banner.AppendLine($"  ②-c {pinchSweepCancelNote}");
                }
                banner.AppendLine();
                report = banner.ToString() + report;
            }
            //  도는 장애물이 있으면 이 리포트의 두 답이 서로 다른 정확도를 갖는다 — 그 사실을
            //  리포트 안에 적어 둔다. 화면을 떠나 붙여넣기로 돌아다니는 문자열이 스스로
            //  "어디까지 믿을 수 있는지"를 말해야 한다.
            if (windmillSpecs.Count > 0 || mineMoverCount > 0)
            {
                var note = new StringBuilder();
                string movers = windmillSpecs.Count > 0
                    ? $"풍차 {windmillSpecs.Count}개 ({DescribeWindmillSpeeds(windmillSpecs)})" : "풍차 없음";
                if (mineMoverCount > 0)
                {
                    movers += $" · 진자·승강기·낙석 {mineMoverCount}개";
                }
                note.AppendLine($"회전 장애물: {movers}. "
                              + "이 검사는 틱 0을 스폰으로 잡은 한 위상만 본다 —");
                note.AppendLine($"             \"가능한 한 판\"이지 \"실제 그 판\"이 아니다"
                              + $"(실제 판의 틱 0은 GameplayStartTick이라 각도가 다르다). {DescribePhaseSpace(windmillSpecs, minePhaseTicks)}");
                note.AppendLine(skipPhaseSweep
                    ? "             ⛔ 나머지 위상은 이 리포트가 안 본다 — 빠름 모드라 \"① 위상 훑기\"를 안 돌렸다."
                    : "             나머지 위상은 아래 \"① 위상 훑기\" 절이 보여 준다 — 판정(✅/🟡/❌)은 여전히 틱 0 하나다.");
                note.AppendLine("ℹ️ 도는 장애물이 있으므로 이 리포트의 두 답은 정확도가 다르다.");
                note.AppendLine("  · 봇 비행(①의 첫째 답 — ✅ '봇 통과')은 회전을 매 틱 반영한다: 겨냥에 쓰는 근거리 열도,");
                note.AppendLine("    천장 아치 훑기도, 이동 커널도 전부 그 틱 각도로 세운 날개를 보고 잰다(게임과 같다).");
                note.AppendLine("    되돌리기·재생도 같은 자리를 지난다. 그래서 ✅ 봇 통과는 회전을 반영한 진짜 증명이다.");
                note.AppendLine("  · 전수 탐색(①의 둘째 답)은 아니다 — 자유공간 캐시(FreeSpaceGrid)가 칸마다 답을 한 번");
                note.AppendLine("    재고 재사용해서, 탐색은 도는 장애물을 '틱 0 자세로 굳은 벽'으로 본다(그 자세로 고정해 둔다).");
                note.AppendLine("    탐색은 '몇 틱째에 그 자리에 닿는가'를 들고 있지 않아 물어볼 틱 자체가 없다.");
                note.AppendLine("    ⚠️ 따라서 🟡·❌는 회전을 반영하지 않은 판정이다 — 실제로는 열려 있을 수 있다.");
                note.AppendLine("  · ②의 낌 스캔도 각 씨앗을 틱 0부터 굴린다 — 실제 판의 위상과는 다르다.");
                note.AppendLine("  · ②-c 정적 좁힘·②-d 관문 박자는 움직이는 장애물(풍차·진자·승강기·낙석)을 빼고 잰다.");
                note.AppendLine("    ① 관문 통과 절은 그것이 걸친 관문에 ⚠️를 달고, 그 창·깔때기는 장애물을 뺀 정적 지형의 그림이다.");
                note.AppendLine();
                report = note.ToString() + report;
            }
            Debug.Log(report);
            EditorGUIUtility.systemCopyBuffer = report;

            //  파일로도 남긴다. 콘솔은 도메인 리로드에 지워지고, 클립보드는 이 검사를 백그라운드
            //  잡으로 돌리면 아예 안 채워진다(실측 — 30분 넘는 검사는 그렇게 돌려야 에디터가 안 멎는다).
            //  그러면 30분을 돌리고도 결과를 못 읽는다.
            //  Logs/에 두는 이유: git이 무시하면서 유니티가 안 비운다. Temp/는 안 된다 —
            //  유니티가 도메인 리로드 때 통째로 지운다(리포트를 거기 뒀다가 실제로 잃었다).
            try
            {
                string path = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(UnityEngine.Application.dataPath), "Logs", "FlappyMapCheck.txt");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllText(path, report);
                Debug.Log($"[맵 검사] 리포트를 파일로도 남겼다: {path}");
            }
            catch (System.Exception e)
            {
                //  파일을 못 써도 검사 자체는 끝났다 — 콘솔·클립보드가 남아 있으니 실패로 만들지 않는다.
                Debug.LogWarning($"[맵 검사] 리포트를 파일로 남기지 못했다: {e.Message}");
            }
            totalWatch.Stop();
            Debug.Log($"[맵 검사] 되돌리기 {counterfactualWatch.ElapsedMilliseconds}ms"
                    + $" (전체의 {(totalWatch.ElapsedMilliseconds > 0 ? counterfactualWatch.ElapsedMilliseconds * 100f / totalWatch.ElapsedMilliseconds : 0f):F0}%)");
            Debug.Log($"[맵 검사] 전체 {totalWatch.ElapsedMilliseconds}ms");
        }

        //  빌더가 남긴 갈림길 표시(Transform만 있는 빈 GameObject)를 되살린다. 위치 = 가운데, 크기 = (길이, 세로 폭),
        //  이름 = 막을 쪽·종류(Branch.MarkerName).
        private static List<LOP.MapTools.Branch> ReadBranches()
        {
            var branches = new List<LOP.MapTools.Branch>();
            var composed = GameObject.Find("ComposedMap");
            if (composed == null) { return branches; }
            foreach (Transform t in composed.transform)
            {
                Vector3 c = t.position, s = t.localScale;
                if (LOP.MapTools.Branch.TryParse(t.name, c.x, c.y, s.x, s.y, out var branch)) { branches.Add(branch); }
            }
            branches.Sort((a, b) => a.Rect.X0.CompareTo(b.Rect.X0));
            return branches;
        }

        private static string ProveShortcuts(Vector3 start, float finishX, in FlappyShape shape, int mapMask,
                                             GameFramework.Physics.ICollisionQuery query, FreeSpaceGrid grid,
                                             LOP.MapTools.TickSweepProbe searchSweep,
                                             LOP.MapTools.TickSweepProbe noShortcutSweep,
                                             List<LOP.MapTools.Branch> branches,
                                             out Dictionary<int, IReadOnlyList<bool>> branchFlaps,
                                             out List<Vector3> safePath,
                                             out bool safeVerified)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            //  out 매개변수도 로컬 함수가 잡을 수 없다 — 로컬에 모았다가 끝에 넘긴다.
            var flapsByBranch = new Dictionary<int, IReadOnlyList<bool>>();
            var safeCenters = new List<Vector3>();
            //  in 매개변수는 로컬 함수·람다가 잡을 수 없다(CS1628) — 복사본을 잡는다.
            FlappyShape body = shape;
            var options = new LOP.MapTools.CleanRunOptions(
                startX: start.x, startY: start.y, finishX: finishX,
                minY: SearchMinY, maxY: SearchMaxY,
                forwardSpeed: body.ForwardSpeed, flapImpulse: body.FlapImpulse,
                gravity: body.Gravity, maxFallSpeed: body.MaxFallSpeed,
                tickSeconds: TickSeconds, heightGrid: HeightGrid,
                upAccel: body.AirflowUpAccel, riseCap: body.AirflowRiseCap,
                shaftGravityMult: body.ShaftGravityMult);

            //  "갈림길 없이"만 문지기를 켠 채 재생한다 — 기본 길은 어느 위상에서도 안 막혀야 하므로.
            //  갈림길 증명은 지형만의 증명이라 끈 채로 둔다(문지기는 🚪 절이 따로 증명한다).
            LOP.MapTools.ShortcutProof Prove(string label, float x0, float x1, LOP.MapTools.TickSweepProbe probe,
                                             bool guardsOn, List<Vector3> path)
            {
                var result = LOP.MapTools.CleanRunSearch.Run(options, grid.IsFreeExact, probe, SampleAirflow);
                if (result.Reachable == false)
                {
                    return new LOP.MapTools.ShortcutProof(label, x0, x1, false, false, result.BlockedX);
                }
                float[] heights = LOP.MapTools.CleanRunSearch.PathHeights(options, result.Flaps, SampleAirflow);
                bool verified;
                if (guardsOn)
                {
                    SetGuardsActive(true);
                    try { verified = VerifyByReplay(start, result.Flaps, body, mapMask, query, heights, out _, path); }
                    finally { SetGuardsActive(false); }
                }
                else
                {
                    verified = VerifyByReplay(start, result.Flaps, body, mapMask, query, heights, out _, path);
                }
                //  🚪는 이 날갯짓으로 기준점을 잡는다 — 재생이 어긋난 경로면 기준점이 갈림길에 없을 수 있다.
                if (guardsOn == false && verified)
                {
                    flapsByBranch[Mathf.RoundToInt(x0)] = result.Flaps;
                }
                return new LOP.MapTools.ShortcutProof(label, x0, x1, true, verified, 0f);
            }

            //  약속은 "어느 위상에도 문지기를 안 만나는 기본 길이 있다"다 — 아무 길이나 찾으면 입구 앞 문지기 범위를
            //  지나는 길을 골라 🌀가 ❌로 나온다. 그래서 탐색부터 셔터가 오르내리는 사각형을 막는다(캡슐 아래·가운데·위 구, 발밑 y 기준).
            var sweeps = new List<LOP.MapTools.Box2>();
            foreach (GuardInstance g in Guards) { sweeps.Add(g.Spot.SweepRect); }
            float clear = body.Radius + GuardSafeMargin;
            float[] sphereRises = { body.Radius, body.Height * 0.5f, body.Height - body.Radius };
            LOP.MapTools.TickSweepProbe safeSweep = sweeps.Count == 0
                ? noShortcutSweep
                : (x, y, vy) =>
                {
                    foreach (LOP.MapTools.Box2 r in sweeps)
                    {
                        foreach (float rise in sphereRises)
                        {
                            if (LOP.MapTools.GuardRule.RectDistance(new Vector2(x, y + rise), r) <= clear) { return false; }
                        }
                    }
                    return noShortcutSweep(x, y, vy);
                };
            var safe = Prove("갈림길 없이", 0f, 0f, safeSweep, guardsOn: true, path: safeCenters);
            var proofs = new List<LOP.MapTools.ShortcutProof>();
            foreach (LOP.MapTools.Branch b in branches)
            {
                LOP.MapTools.Branch only = b;
                proofs.Add(Prove(b.Label, b.Rect.X0, b.Rect.X1,
                    (x, y, vy) => LOP.MapTools.ShortcutRule.ForbidsOther(only, x, y) == false && searchSweep(x, y, vy),
                    guardsOn: false, path: null));
            }
            branchFlaps = flapsByBranch;
            safePath = safeCenters;
            safeVerified = safe.Verified;
            Debug.Log($"[맵 검사] 갈림길 증명 {proofs.Count + 1}번 — {watch.ElapsedMilliseconds}ms");
            return LOP.MapTools.ShortcutRule.Section(safe, proofs);
        }

        //  🚪 문지기(spec 2026-10-03 §3). 기준점 = 그 갈림길 증명 경로에서 문지기 띠 50틱 전.
        //  위상 0…124마다 그 틱에 기준점에서 출발해 게임과 같은 Step으로 날갯짓/안 함을 펼친다.
        private const int GuardPhaseTicks = 125;
        //  "갈림길 없이" 탐색이 문지기 범위에서 띄우는 여유 — 🌀 거리가 0이 아니라 확실히 양수로 나오게.
        private const float GuardSafeMargin = 0.05f;
        private const int GuardLeadTicks = 25;
        //  지평 = 기준점에서 출구까지 곧장 가는 틱 + 여유. 고정 틱이면 먼 문지기는 출구에 못 닿는다.
        private const int GuardHorizonSlackTicks = 25;
        //  위상 하나에 펼칠 상태 수 상한 — 넘으면 "못 지났다"로 센다(관대한 쪽으로 틀리지 않게).
        private const int GuardMaxStates = 60000;
        //  🚪 탐색의 합치기 눈금 — 전수 탐색 눈금(HeightGrid)보다 굵게. 25틱 앞에서 출발하는 짧은 탐색이라 이 정도로 충분하다.
        private const float GuardHeightCell = 0.25f;
        private const float GuardVerticalSpeedCell = 1.0f;
        //  칸 바깥으로 이만큼 넘게 벗어난 상태는 버린다 — 어차피 칸 안에서 끝나야 한다.
        private const float GuardBandSlack = 1.5f;
        private const float GuardStartStep = 0.1f;
        private const float GuardExitPast = 2f;

        private static string GuardSection(Vector3 start, in FlappyShape shape, int mapMask,
                                           GameFramework.Physics.ICollisionQuery query,
                                           List<LOP.MapTools.Branch> branches,
                                           Dictionary<int, IReadOnlyList<bool>> branchFlaps, List<Vector3> safePath,
                                           bool safeVerified)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var rows = new List<LOP.MapTools.GuardWindow>();
            foreach (GuardInstance g in Guards)
            {
                LOP.MapTools.GuardSpot spot = g.Spot;
                float gap = LOP.MapTools.GuardRule.Gap(safePath, shape.Radius, shape.Top, spot.SweepRect);
                //  잘린 경로(재생이 중간에 닿음)로 잰 거리는 뒤쪽을 못 본다 — 재생이 끝까지 간 때만 잰 것으로 친다.
                bool gapMeasured = safeVerified && safePath != null && safePath.Count > 0;
                int branchIndex = branches.FindIndex(b => Mathf.RoundToInt(b.Rect.X0) == Mathf.RoundToInt(spot.BranchX0));
                if (branchIndex < 0)
                {
                    rows.Add(new LOP.MapTools.GuardWindow(spot.Label, spot.DoorX, 0, 0, false,
                        "이 문지기의 갈림길 표시가 없다", gap, gapMeasured));
                    continue;
                }
                LOP.MapTools.Branch branch = branches[branchIndex];
                if (branchFlaps == null || branchFlaps.TryGetValue(Mathf.RoundToInt(spot.BranchX0), out var flaps) == false)
                {
                    rows.Add(new LOP.MapTools.GuardWindow(spot.Label, spot.DoorX, 0, 0, false,
                        "이 갈림길의 지형 증명이 없다(🔀 줄 참고)", gap, gapMeasured));
                    continue;
                }
                //  1) 끈 채로 갈림길 경로를 다시 날려 기준점을 잡는다.
                SetGuardsActive(false);
                var watcher = new HitWatcher(query);
                var trail = new List<BirdState>();
                var state = new BirdState { Position = new Vector3(start.x, start.y, 0f) };
                for (int i = 0; i < flaps.Count; i++)
                {
                    trail.Add(state);
                    if (state.Position.x + shape.Radius >= spot.BandX0) { break; }
                    state = Step(state, flaps[i], shape, mapMask, watcher);
                }
                if (trail.Count == 0)
                {
                    rows.Add(new LOP.MapTools.GuardWindow(spot.Label, spot.DoorX, 0, 0, false,
                        "갈림길 경로가 비었다", gap, gapMeasured));
                    continue;
                }
                BirdState reference = trail[Mathf.Max(0, trail.Count - 1 - GuardLeadTicks)];
                float exitX = spot.BandX1 + GuardExitPast;
                int horizon = Mathf.CeilToInt((exitX - reference.Position.x) / (shape.ForwardSpeed * TickSeconds))
                            + GuardHorizonSlackTicks;

                //  2) 켜고 위상마다.
                SetGuardsActive(true);
                int passed = 0, capped = 0;
                try
                {
                    for (int phase = 0; phase < GuardPhaseTicks; phase++)
                    {
                        if (PassesGuard(reference.Position.x, phase, exitX, horizon, branch, shape, mapMask, watcher, out bool hitCap)) { passed++; }
                        if (hitCap) { capped++; }
                    }
                }
                finally
                {
                    SetGuardsActive(false);
                }
                rows.Add(new LOP.MapTools.GuardWindow(spot.Label, spot.DoorX, passed, GuardPhaseTicks, true,
                    capped > 0 ? $"상한 걸림 {capped}" : null, gap, gapMeasured));
                Debug.Log($"[맵 검사] 🚪 {spot.MarkerName} 열린 창 {passed}/{GuardPhaseTicks}, 상한 걸림 {capped}");
            }
            Debug.Log($"[맵 검사] 🚪 문지기 {Guards.Count}개 — {watch.ElapsedMilliseconds}ms");
            return LOP.MapTools.GuardRule.Section(rows);
        }

        //  기다릴 수 없다(전진 속도 고정) — 펼칠 것은 날갯짓뿐이다. 같은 틱에 (높이 칸, 세로 속도 칸)이 같으면 하나로 합친다.
        //  지름길 안에서만 편다 — 안 그러면 기본 길로 내려가 출구 x에 닿고 "지났다"가 된다.
        //  좌표는 🔀 증명의 프로브와 같은 발밑(Position.y)이다. 성공 = 출구 x를 넘었고 몸 전체(발밑 ~ 발밑+키)가 칸의 y 범위 안.
        //  출발은 기준 x에서 칸 높이 전체(0.1m 간격, 세로 속도 0) — 실제 새는 아무 높이로나 온다. 한 높이에서만 출발하면
        //  그 높이가 운 나쁘게 막힌 위상에서 창이 0으로 나왔다. 상태 상한은 출발점 전부를 합친 한 위상 기준이다.
        private static bool PassesGuard(float startX, int phase, float exitX, int horizon, LOP.MapTools.Branch branch,
                                        in FlappyShape shape, int mapMask, HitWatcher query, out bool hitCap)
        {
            hitCap = false;
            var frontier = new List<BirdState>();
            //  이 위상의 자세로 세운 뒤 벽(문지기 포함) 속 출발점은 뺀다.
            PoseWindmills(phase);
            int starts = Mathf.FloorToInt((branch.Rect.Y1 - shape.Top - branch.Rect.Y0) / GuardStartStep + 1e-3f);
            for (int i = 0; i <= starts; i++)
            {
                var p = new Vector3(startX, branch.Rect.Y0 + i * GuardStartStep, 0f);
                if (Physics.CheckCapsule(p + Vector3.up * shape.Radius, p + Vector3.up * (shape.Top - shape.Radius),
                                         shape.Radius, mapMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }
                frontier.Add(new BirdState { Position = p, Tick = phase });
            }
            var next = new List<BirdState>();
            var seen = new HashSet<long>();
            int expanded = 0;
            float minY = branch.Rect.Y0 - GuardBandSlack;
            float maxY = branch.Rect.Y1 + GuardBandSlack;
            for (int t = 0; t < horizon && frontier.Count > 0; t++)
            {
                next.Clear();
                seen.Clear();
                foreach (BirdState s in frontier)
                {
                    if (++expanded > GuardMaxStates)
                    {
                        hitCap = true;
                        return false;
                    }
                    for (int f = 0; f < 2; f++)
                    {
                        BirdState n = Step(s, f == 1, shape, mapMask, query);
                        if (n.Stun > 0f) { continue; }
                        float x = n.Position.x, y = n.Position.y;
                        if (LOP.MapTools.ShortcutRule.ForbidsOther(branch, x, y)) { continue; }
                        if (x >= exitX)
                        {
                            if (y >= branch.Rect.Y0 && y + shape.Top <= branch.Rect.Y1) { return true; }
                            continue;
                        }
                        if (y < minY || y > maxY) { continue; }
                        long key = ((long)Mathf.RoundToInt(y / GuardHeightCell) << 32)
                                 ^ (uint)Mathf.RoundToInt(n.VerticalSpeed / GuardVerticalSpeedCell);
                        if (seen.Add(key)) { next.Add(n); }
                    }
                }
                var swap = frontier; frontier = next; next = swap;
            }
            return false;
        }

        //  빌딩 앞벽이 통로를 가리는가(spec 2026-09-28 §3). 앞벽은 렌더 전용이라 다른 검사가 안 본다 —
        //  그래서 "입구가 늘 보인다"는 약속은 여기서만 지킨다.
        private static string BuildingEntranceSection()
        {
            var facades = new List<LOP.MapTools.Box2>();
            foreach (var marker in Object.FindObjectsByType<LOP.FlappyBuildingFacade>(FindObjectsSortMode.None))
            {
                foreach (var renderer in marker.GetComponentsInChildren<Renderer>())
                {
                    Bounds b = renderer.bounds;
                    facades.Add(new LOP.MapTools.Box2(b.min.x, b.min.y, b.max.x, b.max.y));
                }
            }
            var lanes = new List<LOP.MapTools.Box2>();
            var composed = GameObject.Find("ComposedMap");
            if (composed != null)
            {
                foreach (Transform t in composed.transform)
                {
                    if (t.name.StartsWith("BuildingLane_", System.StringComparison.Ordinal) == false) { continue; }
                    Vector3 c = t.position, s = t.localScale;
                    lanes.Add(new LOP.MapTools.Box2(c.x - s.x * 0.5f, c.y - s.y * 0.5f, c.x + s.x * 0.5f, c.y + s.y * 0.5f));
                }
            }
            return LOP.MapTools.BuildingLayout.EntranceSection(facades, lanes);
        }

        //  출발점과 결승선은 맵이 정한다 — 서버 룰(FlappyRaceRuleSystem)이 읽는 것과 같은 마커를
        //  같은 방법으로 읽는다. 비활성 마커까지 찾는 것도 같다: 마커는 보일 필요가 없어 꺼 둘 수 있다.
        //  순서도 게임(SpawnPlacement.Arrange)과 같게 맞춘다 — Order 오름차순, 같으면 이름순.
        //  Arrange는 좌표만 돌려주고 여기는 리포트에 쓸 이름도 필요해서, 같은 규칙을 그대로 베꼈다.
        private static List<(string Name, Vector3 Position)> ReadSpawns()
        {
            var points = Object.FindObjectsByType<LOP.SpawnPoint>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            var ordered = new List<LOP.SpawnPoint>();
            foreach (var point in points)
            {
                if (point != null)
                {
                    ordered.Add(point);
                }
            }
            ordered.Sort((left, right) =>
            {
                int byOrder = left.Order.CompareTo(right.Order);
                return byOrder != 0 ? byOrder : string.CompareOrdinal(left.name, right.name);
            });

            var list = new List<(string, Vector3)>();
            foreach (var point in ordered)
            {
                list.Add((point.name, point.transform.position));
            }
            return list;
        }

        //  서버 룰(FlappyRaceRuleSystem.RequireFinishLineMarker)은 마커가 정확히 하나가 아니면
        //  매치 시작 시 그대로 죽는다. 여기서 하나가 아닌 걸 통과시키면 "플레이 가능"이라고 찍어
        //  놓고 실제로는 서버가 못 뜨는 맵이 나온다 — 그리고 둘 이상이면 FindObjectsSortMode.None이라
        //  markers[0]이 매번 다른 것일 수도 있다.
        private static bool TryReadFinishX(out float finishX, out int markerCount)
        {
            finishX = 0f;
            var markers = Object.FindObjectsByType<LOP.FinishLine>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            markerCount = markers.Length;
            if (markerCount != 1)
            {
                return false;
            }
            //  형상이 있으면 그 자리, 없으면 트랜스폼 — 이 바운드 조회 규칙만 FinishLine이 스스로
            //  등록할 때와 같다. **통과 판정 자체는 다르다**: 실제 게임은 몸의 선두 끝이 결승선의
            //  가까운 끝을 넘는 순간 골인이고, 이 도구는 발 위치(x)가 마커 중심에 닿아야 클린런이
            //  끝난 걸로 본다 — 몸 반지름만큼(약 1m) 더 엄격하다. 의도적으로 보수적으로 둔 것이다
            //  — ③(스턴 예산)이 스펙의 손계산과 자릿수까지 일치하는 건 지금 코스 길이를 그대로
            //  쓰기 때문이라, 여기 숫자를 게임 판정과 맞추려 건드리면 그 일치가 깨진다.
            var renderer = markers[0].GetComponentInChildren<Renderer>();
            finishX = renderer != null ? renderer.bounds.center.x : markers[0].transform.position.x;
            return true;
        }

        /// <summary>새의 몸과 움직임 — 코드에 굳히지 않고 MasterData에서 읽는다.</summary>
        //  씬에 있는 풍차를 모아 필드 하나로 만든다. 순서는 결과를 바꾸지 않는다 — 풍차는 각자
        //  자기 자세만 대입하므로 서로 섞이지 않는다(FlappyWindmillField 주석 참고).
        private static LOP.FlappyWindmillField CollectWindmills(
            out List<(Transform Transform, Quaternion Rotation)> originalPoses,
            out List<(float RotSpeed, int Arms)> specs,
            out List<LOP.FlappyWindmill> instances)
        {
            var field = new LOP.FlappyWindmillField();
            originalPoses = new List<(Transform, Quaternion)>();
            specs = new List<(float, int)>();
            //  ②-b(배치 검사)가 같은 목록을 봐야 한다 — 거기서 따로 찾으면 찾는 조건이
            //  갈라져 "8개 중 3개"의 8이 이 절과 달라질 수 있다.
            instances = new List<LOP.FlappyWindmill>();
            var windmills = Object.FindObjectsByType<LOP.FlappyWindmill>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < windmills.Length; i++)
            {
                //  문지기(Guard_)는 기존 풍차 진단에 섞지 않는다 — 🚪 절이 따로 본다.
                if (windmills[i].name.StartsWith(LOP.MapTools.GuardLayout.MarkerPrefix, System.StringComparison.Ordinal)) { continue; }
                originalPoses.Add((windmills[i].transform, windmills[i].transform.localRotation));
                //  날개 수는 자식 수로 센다 — 리포트의 "위상 공간"이 이 수에서 나오므로
                //  상수로 박지 않는다(십자면 4개라 90°마다 같은 모양이 된다).
                specs.Add((windmills[i].RotSpeed, windmills[i].transform.childCount));
                instances.Add(windmills[i]);
                field.Add(windmills[i]);
            }
            if (field.Count > 0)
            {
                Debug.Log($"[맵 검사] 풍차 {field.Count}개 — 틱마다 자세를 다시 세운다.");
            }
            return field;
        }

        private static void CollectGuards()
        {
            Guards.Clear();
            GuardShutters = new LOP.FlappyShutterField();
            var composed = GameObject.Find("ComposedMap");
            if (composed == null) { return; }
            foreach (LOP.MapTools.GuardSpot spot in LOP.MapTools.GuardLayout.ForCourse(ReadBranches()))
            {
                Transform root = composed.transform.Find(spot.MarkerName);
                if (root == null) { continue; }
                var shutter = root.GetComponent<LOP.FlappyShutter>();
                if (shutter == null || shutter.Door == null)
                {
                    Debug.LogWarning($"[맵 검사] {spot.MarkerName}에 셔터(문)가 없다 — 옛 굽기면 맵을 다시 구울 것.");
                    continue;
                }
                //  빌더가 숨을 자리 따라 문을 안쪽으로 밀었을 수 있다 — 자리는 씬에서 읽는다.
                Guards.Add(new GuardInstance
                {
                    Spot = spot.AtDoorX(root.position.x), Root = root.gameObject,
                    Door = shutter.Door, DoorRest = shutter.Door.localPosition,
                });
                GuardShutters.Add(shutter);
            }
            if (Guards.Count > 0) { Debug.Log($"[맵 검사] 문지기 {Guards.Count}개 — 기존 검사 동안 끈다."); }
        }

        private static void RestoreGuards()
        {
            foreach (GuardInstance g in Guards)
            {
                if (g.Root == null) { continue; }
                g.Root.SetActive(true);
                if (g.Door != null) { g.Door.localPosition = g.DoorRest; }   // 구운 자리(닫힘)로
            }
            Physics.SyncTransforms();
            Guards.Clear();
            GuardShutters = null;
        }

        //  ── ②-b 장애물 배치 ────────────────────────────────────────────────
        //  "돌아가는 장애물이 어떤 위상에서도 통과 가능한가"를 <b>시뮬레이션 없이</b> 잰다.
        //  규칙 자체(무엇이 충분한가)는 순수 계층(LOP.MapTools.ObstaclePlacementRule)에 있고,
        //  여기서는 씬에서 숫자만 읽어 넘긴다.

        //  원판의 x 구간을 이 간격으로 훑는다. 봇이 보는 표와 같은 눈금이라 "봇이 볼 수 있는
        //  정도"의 해상도로 잰다.
        private const float PlacementSampleStep = HeightGrid;
        //  밴드를 위/아래로 더듬는 간격. 처음 막히는 자리를 찾은 뒤 이분해서 좁히므로,
        //  이 값은 답의 정밀도가 아니라 "얼마나 얇은 판까지 놓치지 않나"를 정한다.
        private const float PlacementProbeStep = 0.05f;
        //  이분 횟수. 0.05m를 2^12로 나누면 0.01mm라 리포트의 소수 둘째 자리를 충분히 넘는다.
        private const int PlacementBisectSteps = 12;
        //  점 탐침의 반지름. 0으로 두면 물리 질의가 불안정해서 아주 작은 값을 쓴다.
        private const float PlacementProbeRadius = 0.01f;

        private static string NameOf(Transform target)
        {
            Transform parent = target.parent;
            return parent != null ? parent.name + "/" + target.name : target.name;
        }

        //  회전축 방향 성분을 뺀 거리 — 즉 <b>도는 평면 안에서</b> 중심으로부터 얼마나 먼가.
        //  풍차는 자기 z축으로만 돌므로(FlappyWindmillField.PoseForTick이 Euler(0,0,angle)를
        //  대입한다) 깊이(z) 성분은 돌아도 제자리다. 그걸 거리에 넣으면 원판이 실제보다
        //  커져서 밴드가 있는데 없다고 말하게 된다.
        private static float RadialDistance(Vector3 point, Vector3 center, Vector3 axis)
        {
            Vector3 offset = point - center;
            return Vector3.ProjectOnPlane(offset, axis).magnitude;
        }

        //  회전 중심에서 가장 먼 콜라이더 점까지의 거리(회전 평면 안). 팔이 한 바퀴 도는 동안
        //  쓸고 가는 원판의 반지름이다 — 중심을 축으로 통째로 도는 강체라 이 거리는 <b>지금
        //  각도와 무관</b>하다(그래서 RotSpeed·StartAngle이 답을 못 바꾼다).
        private static float FarthestColliderDistance(Collider collider, Vector3 center, Vector3 axis)
        {
            Transform t = collider.transform;
            if (collider is BoxCollider box)
            {
                Vector3 half = box.size * 0.5f;
                float farthest = 0f;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 local = box.center + new Vector3(sx * half.x, sy * half.y, sz * half.z);
                            farthest = Mathf.Max(farthest, RadialDistance(t.TransformPoint(local), center, axis));
                        }
                    }
                }
                return farthest;
            }
            if (collider is SphereCollider sphere)
            {
                Vector3 scale = t.lossyScale;
                float worst = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                return RadialDistance(t.TransformPoint(sphere.center), center, axis) + sphere.radius * worst;
            }
            //  로컬 형상을 정확히 모르는 콜라이더(메시·캡슐)는 지금 자세의 AABB 모서리로
            //  대신한다. AABB는 형상보다 크고 그 크기가 각도에 따라 조금 달라지므로, 이
            //  경우에만 답이 현재 각도에 살짝 흔들린다(이 맵의 날개는 전부 BoxCollider다).
            Bounds bounds = collider.bounds;
            float fallback = 0f;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        var corner = new Vector3(sx > 0 ? bounds.max.x : bounds.min.x,
                                                 sy > 0 ? bounds.max.y : bounds.min.y,
                                                 sz > 0 ? bounds.max.z : bounds.min.z);
                        fallback = Mathf.Max(fallback, RadialDistance(corner, center, axis));
                    }
                }
            }
            return fallback;
        }

        //  겹침 질의가 쓰는 버퍼. 한 자리에 겹치는 콜라이더가 이보다 많을 일은 없다 —
        //  넘치면 아래에서 "막힘"으로 보수적으로 답한다.
        private static readonly Collider[] PlacementOverlap = new Collider[32];

        //  다른 판정 지점과 같이 z=0에서 잰다 — FlappyWorld가 매 틱 새를 z=0에 붙인다.
        //  (맵이 z=0을 가운데 두고 옆으로 펼쳐진 2D 코스라 점 하나로 물어도 된다.)
        //
        //  <paramref name="ignore"/>에 든 콜라이더는 없는 셈 친다 — <b>재는 장애물 자신</b>이다.
        //  밴드는 정적 지형이 만드는 것이지 팔이 만드는 게 아니다. 콜라이더를 껐다 켜는 대신
        //  질의 결과에서 걸러 내는 이유는 그래야 <b>씬을 전혀 건드리지 않기</b> 때문이다
        //  (컴포넌트를 끄면 유니티가 씬을 고친 것으로 표시한다 — 맵 씬은 커밋하지 않는
        //  로컬 픽스처라 그 표시가 남으면 안 된다).
        private static bool PlacementBlocked(float x, float y, int mapMask, HashSet<Collider> ignore)
        {
            int count = Physics.OverlapSphereNonAlloc(
                new Vector3(x, y, 0f), PlacementProbeRadius, PlacementOverlap,
                mapMask, QueryTriggerInteraction.Ignore);
            if (count >= PlacementOverlap.Length)
            {
                //  버퍼가 찼다 — 뭘 놓쳤는지 알 수 없으니 뚫렸다고 말하지 않는다.
                return true;
            }
            for (int i = 0; i < count; i++)
            {
                if (ignore.Contains(PlacementOverlap[i]) == false)
                {
                    return true;
                }
            }
            return false;
        }

        //  <paramref name="startY"/>에서 <paramref name="direction"/> 쪽으로 이어지는 빈 높이.
        //  <b>출발점이 이미 지형 안이면 음수</b>다 — "원판을 반대쪽으로 이만큼 밀어야 이 끝이
        //  지형 밖으로 나온다"는 깊이. 0으로 뭉개면 위·아래를 더한 값이 실제보다 커져서 "회랑을
        //  얼마나 넓혀야 하나"에 모자란 답을 준다(x=350의 BoostHole에서 실제로 그랬다 —
        //  0.42m라고 했지만 실제로 필요한 것은 2.48m였다).
        private static float FreeExtent(float x, float startY, float direction, float limit,
                                        int mapMask, HashSet<Collider> ignore)
        {
            if (limit <= 0f)
            {
                return 0f;
            }
            if (PlacementBlocked(x, startY, mapMask, ignore))
            {
                return -EscapeDepth(x, startY, -direction, limit, mapMask, ignore);
            }
            float lastFree = 0f;
            float distance = 0f;
            while (distance < limit)
            {
                distance = Mathf.Min(distance + PlacementProbeStep, limit);
                if (PlacementBlocked(x, startY + direction * distance, mapMask, ignore))
                {
                    //  마지막으로 뚫린 자리와 처음 막힌 자리 사이를 이분해 경계를 좁힌다 —
                    //  더듬는 간격을 그대로 답으로 쓰면 밴드가 눈금만큼 부풀거나 준다.
                    float low = lastFree;
                    float high = distance;
                    for (int i = 0; i < PlacementBisectSteps; i++)
                    {
                        float mid = (low + high) * 0.5f;
                        if (PlacementBlocked(x, startY + direction * mid, mapMask, ignore))
                        {
                            high = mid;
                        }
                        else
                        {
                            low = mid;
                        }
                    }
                    return low;
                }
                lastFree = distance;
            }
            return limit;
        }

        //  지형에 묻힌 점에서 <paramref name="direction"/> 쪽으로 몇 m를 가야 밖으로 나오는가.
        //  한계까지 가도 못 나오면 그 한계를 답으로 준다(그 이상은 이 검사가 볼 이유가 없다).
        private static float EscapeDepth(float x, float startY, float direction, float limit,
                                         int mapMask, HashSet<Collider> ignore)
        {
            float lastBlocked = 0f;
            float distance = 0f;
            while (distance < limit)
            {
                distance = Mathf.Min(distance + PlacementProbeStep, limit);
                if (PlacementBlocked(x, startY + direction * distance, mapMask, ignore) == false)
                {
                    float low = lastBlocked;
                    float high = distance;
                    for (int i = 0; i < PlacementBisectSteps; i++)
                    {
                        float mid = (low + high) * 0.5f;
                        if (PlacementBlocked(x, startY + direction * mid, mapMask, ignore))
                        {
                            low = mid;
                        }
                        else
                        {
                            high = mid;
                        }
                    }
                    return high;
                }
                lastBlocked = distance;
            }
            return limit;
        }

        //  풍차마다 원판 반지름과 원판 바깥 두 밴드를 잰다.
        //  <b>재는 동안 그 풍차 자신은 없는 셈 친다</b> — 밴드는 정적 지형이 만드는 것이지 팔이
        //  만드는 게 아니다. 다른 풍차는 그대로 두고 잰다(옆 장애물이 막으면 그것도 사실이다).
        private static List<LOP.MapTools.ObstaclePlacement> MeasurePlacements(
            List<LOP.FlappyWindmill> windmills, int mapMask, float requiredBand,
            float searchMinY, float searchMaxY)
        {
            var placements = new List<LOP.MapTools.ObstaclePlacement>();
            if (windmills == null || windmills.Count == 0)
            {
                return placements;
            }
            //  다른 풍차의 자세는 전수 탐색과 같은 틱 0으로 고정한다 — 안 고정하면 바로 앞에
            //  어떤 비행이 돌았느냐에 따라 이 숫자가 달라진다.
            PoseWindmills(SearchPoseTick);

            for (int i = 0; i < windmills.Count; i++)
            {
                LOP.FlappyWindmill windmill = windmills[i];
                if (windmill == null)
                {
                    continue;
                }
                Vector3 center = windmill.transform.position;
                //  풍차가 도는 축. 이 축으로만 돌므로 축 방향 성분은 원판 반지름에 안 들어간다.
                Vector3 axis = windmill.transform.forward;
                string name = NameOf(windmill.transform);
                var colliders = windmill.GetComponentsInChildren<Collider>(includeInactive: true);
                float radius = 0f;
                for (int c = 0; c < colliders.Length; c++)
                {
                    radius = Mathf.Max(radius, FarthestColliderDistance(colliders[c], center, axis));
                }
                if (radius <= 0f)
                {
                    placements.Add(new LOP.MapTools.ObstaclePlacement(
                        name, center.x, center.y, 0f, 0f, 0f, measured: false));
                    continue;
                }

                //  재는 동안 이 풍차 자신은 없는 셈 친다. 다른 풍차는 그대로 둔다 —
                //  옆 장애물이 막으면 그것도 사실이다.
                var ignore = new HashSet<Collider>(colliders);
                var samples = new List<LOP.MapTools.BandSample>();
                float aboveStart = center.y + radius;
                float belowStart = center.y - radius;
                //  얼마나 멀리까지 더듬을 것인가. 맵 콜라이더의 대역 끝까지 보되, 적어도
                //  기준의 두 배는 본다 — 상한이 기준보다 짧으면 "충분한데 상한에 잘려
                //  미달로 찍히는" 일이 생긴다. 상한까지 안 막히면 그 값이 답이 되므로,
                //  찍히는 숫자는 실제 밴드의 <b>하한</b>이다(✅ 판정에는 무해).
                float aboveLimit = Mathf.Max(searchMaxY - aboveStart, requiredBand * 2f);
                float belowLimit = Mathf.Max(belowStart - searchMinY, requiredBand * 2f);

                int steps = Mathf.Max(1, Mathf.CeilToInt(2f * radius / PlacementSampleStep));
                for (int s = 0; s <= steps; s++)
                {
                    float x = center.x - radius + 2f * radius * s / steps;
                    samples.Add(new LOP.MapTools.BandSample(
                        FreeExtent(x, aboveStart, 1f, aboveLimit, mapMask, ignore),
                        FreeExtent(x, belowStart, -1f, belowLimit, mapMask, ignore)));
                }
                placements.Add(LOP.MapTools.ObstaclePlacement.Measure(
                    name, center.x, center.y, radius, samples));
            }
            //  코스 순서로 읽히게 x 오름차순 — 디자이너가 앞에서부터 고친다.
            placements.Sort((left, right) => left.CenterX.CompareTo(right.CenterX));
            return placements;
        }

        //  증명된 경로가 날개가 쓸고 가는 원반 밖으로만 지났나 — 그렇다면 그 증명은 날개가
        //  어느 각도에 서 있어도 그대로 성립한다(탐색이 "틱 0 자세로 굳은 벽"을 본다는 한계가
        //  이 경로에는 무해하다). 판정 산술은 순수 계층(LOP.MapTools.SweptDiscRule)에 있다.
        private static LOP.MapTools.SweptDiscVerdict JudgeDiscs(
            IReadOnlyList<Vector3> path, in FlappyShape shape,
            IReadOnlyList<LOP.MapTools.ObstaclePlacement> placements)
            => LOP.MapTools.SweptDiscRule.Judge(
                LOP.MapTools.SweptDiscRule.MeasureAll(path, shape.Radius, shape.Top, placements));

        //  봇 궤적을 <b>몸 가운데</b> 자리 목록으로. trace는 틱을 굴리기 전 상태만 담으므로
        //  마지막에 멈춘 자리를 따로 얹는다(RecordGateFlight가 같은 이유로 하는 것과 같다).
        private static List<Vector3> BotPathOf(List<FlightStep> trace, in BotFlight flight,
                                               in FlappyShape shape)
        {
            var path = new List<Vector3>();
            if (trace == null)
            {
                return path;
            }
            float halfHeight = shape.Height * 0.5f;
            for (int i = 0; i < trace.Count; i++)
            {
                Vector3 feet = trace[i].State.Position;
                path.Add(new Vector3(feet.x, feet.y + halfHeight, 0f));
            }
            path.Add(new Vector3(flight.EndX, flight.EndY + halfHeight, 0f));
            return path;
        }

        //  ── ②-c 정적 좁힘 ──────────────────────────────────────────────────
        //  "돌지 않는 지형이 코스를 얼마나 좁히는가"를 코스 전체에 걸쳐 잰다. ②-b와 <b>같은 자</b>를
        //  쓴다 — 밴드 재기는 위의 FreeExtent/EscapeDepth 그대로고, 여기서는 그걸 세로로 죽 훑어
        //  "이 x에 빈 띠가 어디어디 있나"로 엮을 뿐이다. 판정(무엇이 충분한가)은 순수 계층
        //  (LOP.MapTools.StaticPinchRule)에 있다.

        //  코스를 이 간격으로 훑는다. 이보다 짧은 좁힘은 표본 사이로 빠져나갈 수 있다 —
        //  리포트 머리말이 그 한계를 그대로 말한다.
        private const float PinchSampleStep = 0.5f;
        //  띠 하나를 재고 다음 띠로 넘어갈 때 경계를 확실히 넘기 위한 최소 이동. 이분이 경계를
        //  0.01mm까지 좁히므로 이만큼만 밀면 반드시 지형 안쪽에 떨어진다.
        private const float PinchBandGap = 0.02f;

        //  띠를 막고 있는 것의 이름을 읽을 때 경계에서 이만큼 안쪽을 찌른다.
        private const float PinchNameProbe = 0.02f;

        //  갈림이 이보다 짧게 이어지면 세지 않는다 — 표본 한 칸(0.5m)만 갈린 것은 창이 붙는
        //  경계를 스친 것이지 회랑을 가로막은 칸막이가 아니다. 두 칸(1m)부터 센다.
        private const float SplitMinLength = 1f;

        //  접기 전의 창 목록을 x가 붙은 열로 바꾼다 — 관문 절과 ②-c의 갈림이 <b>같은 재료</b>를
        //  보게 하려는 것이다(둘이 따로 훑으면 서로 다른 그림을 말하게 된다).
        private static List<LOP.MapTools.GateColumn> GateColumnsOf(
            List<List<LOP.MapTools.GateWindow>> enclosedPerColumn, float startX)
        {
            var columns = new List<LOP.MapTools.GateColumn>(enclosedPerColumn.Count);
            for (int i = 0; i < enclosedPerColumn.Count; i++)
            {
                columns.Add(new LOP.MapTools.GateColumn(startX + i * PinchSampleStep, enclosedPerColumn[i]));
            }
            return columns;
        }

        //  ── 🌬 기류 ─────────────────────────────────────────────────────────
        //  씬의 기류 전부. 게임에서는 마커의 [Inject]가 채우지만 이 검사기는 DI 없이 도므로
        //  씬에서 직접 긁는다. 탐색·재생·봇이 같은 한 벌을 본다(Step과 CleanRunSearch).
        private static LOP.FlappyAirflowField Airflow = new LOP.FlappyAirflowField();

        private static LOP.FlappyAirflowKind SampleAirflow(float x, float y) => Airflow.Sample(x, y);

        //  검사기가 "벽"으로 보는 층. 홀로그램은 대시 중에만 뚫리는데, 검사기는 대시를 안 쓰고
        //  길을 증명하므로 홀로그램도 벽이어야 그 증명이 대시 없이 성립한다.
        private static int CheckMapMask() => LayerMask.GetMask("Default", LOP.FlappyHologram.LayerName);

        //  마커의 Construct가 만드는 것과 같은 사각형을 여기서 만든다(중심 ± 폭·높이 절반).
        //  매번 새로 채운다 — 앞선 검사의 씬 값이 남으면 지금 씬과 다른 기류로 증명하게 된다.
        private static void ScanAirflows()
        {
            Airflow = new LOP.FlappyAirflowField();
            LOP.FlappyAirflow[] markers = Object.FindObjectsByType<LOP.FlappyAirflow>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (markers == null)
            {
                return;
            }
            foreach (LOP.FlappyAirflow marker in markers)
            {
                Vector3 c = marker.transform.position;
                Airflow.Add(new LOP.FlappyAirflowRect(c.x - marker.Width * 0.5f, c.x + marker.Width * 0.5f,
                                                      c.y - marker.Height * 0.5f, c.y + marker.Height * 0.5f,
                                                      marker.Kind));
            }
        }

        //  ── ⚡ 부스트 패드 ──────────────────────────────────────────────────
        //  패드는 <b>콜라이더가 없다</b> — 판정을 FlappyBoostPadField가 산술로 하기 때문이다.
        //  그래서 벽 속에 놓여도 물리가 아무 말을 안 한다. 여기서 재 주지 않으면 아무도 모른다.
        //  판정면(z=0)에서만 본다 — 콜라이더는 z[-1.25~+1.25]에 걸쳐 있어 얇게 찍어도 다 닿는다.
        private const float PadProbeDepth = 0.05f;

        private static List<LOP.MapTools.BoostPadMeasure> ScanBoostPads(int mapMask,
                                                                        in FlappyShape shape,
                                                                        float dashDuration, float dashMult)
        {
            var measures = new List<LOP.MapTools.BoostPadMeasure>();
            LOP.FlappyBoostPad[] pads = Object.FindObjectsByType<LOP.FlappyBoostPad>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (pads == null || pads.Length == 0)
            {
                return measures;
            }

            var ignore = new HashSet<Collider>();
            //  x가 작은 것부터 — 리포트가 코스 순서로 읽혀야 한다.
            System.Array.Sort(pads, (l, r) => l.transform.position.x.CompareTo(r.transform.position.x));

            foreach (LOP.FlappyBoostPad pad in pads)
            {
                Vector3 center = pad.transform.position;
                float half = pad.Height * 0.5f;
                float y0 = center.y - half;
                float y1 = center.y + half;

                //  <b>사각형 통째로</b> 본다. 세로 중심선만 찍으면 폭 방향으로 벽에 물린 것을
                //  놓친다 — 실제로 그렇게 6개 중 2개만 잡히고 나머지 3개가 빠졌다.
                string overlap = null;
                int count = Physics.OverlapBoxNonAlloc(
                    new Vector3(center.x, center.y, 0f),
                    new Vector3(pad.Width * 0.5f, half, PadProbeDepth), PlacementOverlap,
                    Quaternion.identity, mapMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < Mathf.Min(count, PlacementOverlap.Length); i++)
                {
                    if (ignore.Contains(PlacementOverlap[i]) == false)
                    {
                        overlap = NameOf(PlacementOverlap[i].transform);
                        break;
                    }
                }

                //  회랑의 안쪽 바닥·천장 — 패드 가운데에서 위아래로 더듬는다. 가운데가 이미
                //  막혀 있으면 FreeExtent가 음수를 돌려주므로 그대로 두어 "밖"으로 찍히게 한다.
                float limit = pad.Height * 4f;
                float up = FreeExtent(center.x, center.y, +1f, limit, mapMask, ignore);
                float down = FreeExtent(center.x, center.y, -1f, limit, mapMask, ignore);

                //  <b>부스트가 데려가는 동안 앞이 뚫렸나.</b> 대시는 중력도 날갯짓도 없는 수평
                //  직선이라 그 동안 높이를 못 바꾼다 — 패드 자리가 비었어도 앞이 막혔으면 상이
                //  아니라 벌이다(이 검사가 없어서 6개 전부 함정인 채로 배포됐다).
                //  <b>패드의 오른쪽 끝</b>에서 잰다: 패드 위에 있는 동안 매 틱 다시 밟히므로
                //  부스트는 사실상 그 자리에서 시작한다.
                float span = LOP.FlappyDashCurve.Distance(shape.ForwardSpeed, pad.Duration, dashDuration, dashMult,
                                                          TickSeconds);
                float startX = center.x + pad.Width * 0.5f;
                string blockedAhead = null;
                if (Physics.CapsuleCast(
                        new Vector3(startX, center.y - shape.Height * 0.5f, 0f),
                        new Vector3(startX, center.y + shape.Height * 0.5f, 0f),
                        shape.Radius, Vector3.right, out RaycastHit ahead, span, mapMask,
                        QueryTriggerInteraction.Ignore))
                {
                    blockedAhead = NameOf(ahead.collider.transform);
                }

                measures.Add(new LOP.MapTools.BoostPadMeasure(
                    pad.name, center.x, y0, y1, pad.Duration,
                    center.y - down, center.y + up, overlap, blockedAhead, span));
            }
            return measures;
        }

        private static string ColliderNameAt(float x, float y, int mapMask, HashSet<Collider> ignore)
        {
            int count = Physics.OverlapSphereNonAlloc(
                new Vector3(x, y, 0f), PlacementProbeRadius, PlacementOverlap,
                mapMask, QueryTriggerInteraction.Ignore);
            int limit = Mathf.Min(count, PlacementOverlap.Length);
            for (int i = 0; i < limit; i++)
            {
                if (ignore.Contains(PlacementOverlap[i]) == false)
                {
                    return NameOf(PlacementOverlap[i].transform);
                }
            }
            return null;
        }

        //  한 x를 아래에서 위로 훑어 빈 띠를 전부 모은다.
        //  <b>지형 안에 들어간 자리를 0m 띠로 세지 않는다</b> — ②-b가 배운 바로 그 함정이다.
        //  묻힌 자리에서는 FreeExtent가 <b>음수</b>(밖으로 나가려면 몇 m 가야 하나)를 돌려주므로,
        //  그 깊이만큼 건너뛰고 다음 띠부터 잰다.
        private static void CollectFreeBands(float x, int mapMask, HashSet<Collider> ignore,
                                             List<LOP.MapTools.FreeBand> into)
        {
            into.Clear();
            float y = SearchMinY;
            //  무한 루프 방지 — 최소 이동이 PinchBandGap이므로 이보다 많이 돌 수 없다.
            int guard = Mathf.CeilToInt((SearchMaxY - SearchMinY) / PinchBandGap) + 8;
            while (y < SearchMaxY && guard-- > 0)
            {
                if (PlacementBlocked(x, y, mapMask, ignore))
                {
                    //  ②-b와 같은 자에 묻힌 깊이를 묻는다: 아래로 재려 했는데 출발점이 이미
                    //  지형 안이면 "위로 이만큼 가야 밖"이 음수로 돌아온다.
                    float buried = -FreeExtent(x, y, -1f, SearchMaxY - y, mapMask, ignore);
                    y += Mathf.Max(buried, 0f) + PinchBandGap;
                    continue;
                }
                float down = FreeExtent(x, y, -1f, y - SearchMinY, mapMask, ignore);
                float up = FreeExtent(x, y, 1f, SearchMaxY - y, mapMask, ignore);
                float bottom = y - Mathf.Max(down, 0f);
                float top = y + Mathf.Max(up, 0f);
                //  탐색 대역 끝에 닿았으면 그쪽은 막은 것이 없다 — 하늘이거나 맵 밑 허공이다.
                bool openBelow = bottom <= SearchMinY + PinchNameProbe;
                bool openAbove = top >= SearchMaxY - PinchNameProbe;
                into.Add(new LOP.MapTools.FreeBand(
                    bottom, top,
                    openBelow ? null : ColliderNameAt(x, bottom - PinchNameProbe, mapMask, ignore),
                    openAbove ? null : ColliderNameAt(x, top + PinchNameProbe, mapMask, ignore),
                    openBelow, openAbove));
                y = top + PinchBandGap;
            }
        }

        //  코스 x 전체를 훑어 x마다 "가장 넓은 갇힌 띠"를 낸다. 풍차는 없는 셈 친다 —
        //  이 절이 답하는 것은 <b>정적</b> 지형이고, 돌아가는 것은 ②-b가 본다.
        //  광산 장애물(진자·승강기·낙석, <paramref name="moverColliders"/>)도 같은 규칙으로 뺀다 — 틱 0 자세로
        //  재면 흔들리는 광차가 "정적 칸막이"로 찍혀 처방이 엉뚱한 곳을 가리킨다(10-13 실측: ②-c 9곳 전부가 그랬다).
        //  <paramref name="enclosedPerColumn"/>은 x마다의 <b>갇힌 창 전부</b>다. PinchColumn이
        //  "가장 넓은 것 하나"로 접기 <i>전</i>의 값이라, 회랑을 가로로 가르는 칸막이가 여기엔
        //  남아 있다 — 관문 절(GateFunnelRule)이 그것을 본다. 같은 훑기에서 공짜로 나온다.
        private static List<LOP.MapTools.PinchColumn> SweepStaticPinches(
            float startX, float finishX, int mapMask, List<LOP.FlappyWindmill> windmills,
            IReadOnlyCollection<Collider> moverColliders,
            out string cancelNote, out List<List<LOP.MapTools.GateWindow>> enclosedPerColumn)
        {
            cancelNote = null;
            enclosedPerColumn = new List<List<LOP.MapTools.GateWindow>>();
            var ignore = new HashSet<Collider>();
            if (moverColliders != null)
            {
                ignore.UnionWith(moverColliders);
            }
            for (int i = 0; windmills != null && i < windmills.Count; i++)
            {
                if (windmills[i] == null)
                {
                    continue;
                }
                var colliders = windmills[i].GetComponentsInChildren<Collider>(includeInactive: true);
                for (int c = 0; c < colliders.Length; c++)
                {
                    ignore.Add(colliders[c]);
                }
            }

            var columns = new List<LOP.MapTools.PinchColumn>();
            var bands = new List<LOP.MapTools.FreeBand>();
            int steps = Mathf.Max(1, Mathf.CeilToInt((finishX - startX) / PinchSampleStep));
            for (int i = 0; i <= steps; i++)
            {
                float x = startX + i * PinchSampleStep;
                //  취소 확인은 32칸마다 — 칸마다 물으면 진행률 갱신이 훑기보다 비싸진다.
                if ((i & 31) == 0 && EditorUtility.DisplayCancelableProgressBar(
                        "Flappy 맵 검사 (2/3 정적 좁힘)",
                        $"x={x:F0} / {finishX:F0}", i / (float)steps))
                {
                    Debug.LogWarning("[맵 검사] 취소됨 — 정적 좁힘 결과가 불완전하다.");
                    cancelNote = $"정적 좁힘 — x {x:F0}까지만 훑음 (코스 끝은 {finishX:F0})";
                    break;
                }
                CollectFreeBands(x, mapMask, ignore, bands);
                columns.Add(LOP.MapTools.StaticPinchRule.Column(x, bands));
                var enclosed = new List<LOP.MapTools.GateWindow>();
                for (int b = 0; b < bands.Count; b++)
                {
                    if (bands[b].Enclosed == false)
                    {
                        continue;
                    }
                    enclosed.Add(new LOP.MapTools.GateWindow(
                        bands[b].Bottom, bands[b].Top, bands[b].Floor, bands[b].Ceiling));
                }
                enclosedPerColumn.Add(enclosed);
            }
            return columns;
        }

        //  ── ① 진단 — 관문 통과 ──────────────────────────────────────────────

        //  이미 난 비행 하나의 기록. 새로 날리지 않는다 — trace는 클린런·높이 훑기가 되돌리기용으로
        //  <b>이미</b> 모으고 있던 것이고, 여기서는 그것을 한 번 더 읽을 뿐이다.
        private struct GateFlight
        {
            public string Name;
            public bool Reached;
            public float StopX;
            public List<LOP.MapTools.FlightSample> Path;
            /// <summary>같은 비행의 틱별 <b>판단</b> 기록. Path와 같은 순서·같은 길이의 앞부분이다
            /// (Path만 마지막에 멈춘 자리를 한 칸 더 달고 있다 — 그 칸엔 내릴 판단이 없다).</summary>
            public List<LOP.MapTools.ApproachSample> Decisions;
        }

        private static void RecordGateFlight(List<GateFlight> into, string name,
                                             List<FlightStep> trace, in BotFlight flight)
        {
            //  출발점이 지형 안이면 날려 보지도 못했다 — 없는 궤적을 "관문에 못 왔다"로 세면
            //  관문마다 유령 한 줄이 붙는다.
            if (flight.SpawnBlocked || trace == null || trace.Count == 0)
            {
                return;
            }
            var path = new List<LOP.MapTools.FlightSample>(trace.Count + 1);
            var decisions = new List<LOP.MapTools.ApproachSample>(trace.Count);
            for (int i = 0; i < trace.Count; i++)
            {
                path.Add(new LOP.MapTools.FlightSample(
                    trace[i].State.Position.x, trace[i].State.Position.y, trace[i].State.VerticalSpeed));
                LOP.MapTools.RolloutBranches branches = trace[i].Branches;
                decisions.Add(new LOP.MapTools.ApproachSample(
                    i, trace[i].State.Position.x, trace[i].State.Position.y,
                    trace[i].State.VerticalSpeed,
                    trace[i].Decision.WantsFlap, trace[i].Decision.CeilingSafe, branches.Rolled,
                    branches.Flapped.AliveTicks, branches.Flapped.ReachX,
                    branches.Coasted.AliveTicks, branches.Coasted.ReachX,
                    trace[i].Flap));
            }
            //  trace는 틱을 굴리기 <b>전</b> 상태만 담는다 — 마지막에 멈춘 자리를 따로 얹지
            //  않으면 "어디서 죽었나"가 한 틱 앞의 자리로 찍힌다. 세로 속도도 부딪히기 직전
            //  값(HitVerticalSpeed)을 쓴다: 이동 뒤 값은 벽에 지워져 부호가 없다.
            path.Add(new LOP.MapTools.FlightSample(flight.EndX, flight.EndY, flight.HitVerticalSpeed));
            into.Add(new GateFlight
            {
                Name = name,
                Reached = flight.Reached,
                StopX = flight.EndX,
                Path = path,
                Decisions = decisions,
            });
        }

        //  관문을 몇 개까지 찍을 것인가. 관문 하나가 스폰 넷 + 훑기 18줄을 달고 나오므로
        //  셋이면 리포트 한 화면을 넘지 않는다.
        private const int GateSectionMax = 3;
        //  이보다 멀리 떨어져 멈췄으면 다른 관문이다.
        private const float GateClusterGap = 3f;
        //  멈춘 자리 앞뒤로 이만큼 넓혀 본다 — 입구 상태를 재려면 아직 막히지 <b>않은</b> 자리가
        //  필요하다. 멈춘 x에서 바로 재면 "이미 부딪히는 중"의 값만 나온다.
        private const float GateClusterPad = 1f;
        //  깔때기 격자. 세로속도는 종단낙하(−30)~날갯짓(+23) 전부를 이 간격으로 훑는다.
        private const float GateFunnelYStep = 0.25f;
        private const float GateFunnelSpeedStep = 2f;

        //  관문 앞 판단 표를 몇 비행까지 찍을 것인가. 열두 비행의 30틱을 다 찍으면 리포트가
        //  표로 뒤덮인다 — 표는 대표 둘만 찍고 나머지는 요약 한 줄씩 받는다.
        private const int GateApproachTableFlights = 2;
        //  요약 줄까지 포함해 몇 비행을 볼 것인가. 스폰 넷 + 훑기 두엇이면 대표로 충분하다.
        private const int GateApproachFlights = 6;

        private static string BuildGateSection(List<GateFlight> flights, float sweepStartX,
                                               List<List<LOP.MapTools.GateWindow>> enclosedPerColumn,
                                               in FlappyShape shape, float requiredBand,
                                               List<LOP.FlappyWindmill> windmills,
                                               FlappySceneMovers movers,
                                               out string approachSection)
        {
            approachSection = null;
            if (flights == null || flights.Count == 0 || enclosedPerColumn == null
                || enclosedPerColumn.Count == 0)
            {
                return null;
            }
            var stopXs = new List<float>();
            for (int i = 0; i < flights.Count; i++)
            {
                if (flights[i].Reached == false)
                {
                    stopXs.Add(flights[i].StopX);
                }
            }
            var clusters = LOP.MapTools.GateFunnelRule.Cluster(
                stopXs, GateClusterGap, GateClusterPad, PinchSampleStep);
            if (clusters.Count == 0)
            {
                return null;
            }
            var kernel = new LOP.MapTools.FlightKernel(shape.ForwardSpeed, shape.Gravity,
                                                       shape.MaxFallSpeed, shape.FlapImpulse,
                                                       TickSeconds, shape.Top);
            var reports = new List<LOP.MapTools.GateReport>();
            for (int g = 0; g < clusters.Count && reports.Count < GateSectionMax; g++)
            {
                var columns = new List<LOP.MapTools.GateColumn>();
                int first = Mathf.RoundToInt((clusters[g].StartX - sweepStartX) / PinchSampleStep);
                int last = Mathf.RoundToInt((clusters[g].EndX - sweepStartX) / PinchSampleStep);
                first = Mathf.Clamp(first, 0, enclosedPerColumn.Count - 1);
                last = Mathf.Clamp(last, first, enclosedPerColumn.Count - 1);
                for (int i = first; i <= last; i++)
                {
                    columns.Add(new LOP.MapTools.GateColumn(
                        sweepStartX + i * PinchSampleStep, enclosedPerColumn[i]));
                }
                if (columns.Count < 2)
                {
                    continue;
                }
                //  관문 <b>뒤</b>의 열들. 관문 안에서 누른 날갯짓은 정점까지 아치를 확정하므로,
                //  그 아치가 끝나는 데까지를 함께 봐야 "관문은 지나고 뒤에서 박는" 궤적을 통과로
                //  세지 않는다. 거리는 커널에서 나온다 — 상수로 박으면 중력·임펄스를 바꾼 날
                //  조용히 짧아진다. 코스 끝에서는 있는 데까지만 본다(리포트가 그 사실을 적는다).
                var runout = new List<LOP.MapTools.GateColumn>();
                int runoutLast = Mathf.Min(
                    last + Mathf.CeilToInt(kernel.ArcDistance / PinchSampleStep),
                    enclosedPerColumn.Count - 1);
                for (int i = last + 1; i <= runoutLast; i++)
                {
                    runout.Add(new LOP.MapTools.GateColumn(
                        sweepStartX + i * PinchSampleStep, enclosedPerColumn[i]));
                }
                var report = new LOP.MapTools.GateReport
                {
                    StartX = columns[0].X,
                    EndX = columns[columns.Count - 1].X,
                    StopCount = clusters[g].StopCount,
                    Columns = columns,
                    Runout = runout,
                    //  광산 장애물도 "도는 지형"과 같은 취급 — 정적 훑기가 빼고 쟀으니 창 그림이 그것을 뺀 값이라고 밝혀야 한다.
                    Rotating = WindmillsOverlap(windmills, columns[0].X, columns[columns.Count - 1].X)
                               || (movers != null && movers.OverlapsX(columns[0].X, columns[columns.Count - 1].X)),
                };
                report.FaceIndex = LOP.MapTools.GateFunnelRule.FaceColumn(columns, shape.Top);
                for (int i = 0; i < flights.Count; i++)
                {
                    report.Crossings.Add(LOP.MapTools.GateFunnelRule.Cross(
                        flights[i].Name, report.StartX, report.EndX, columns, flights[i].Path,
                        shape.Top));
                }
                report.Funnel = LOP.MapTools.GateFunnelRule.Funnel(
                    columns, runout, kernel, GateFunnelYStep, GateFunnelSpeedStep);
                reports.Add(report);
            }
            if (reports.Count == 0)
            {
                return null;
            }
            //  관문 앞 판단은 <b>맨 앞 관문 하나만</b> 본다 — 가장 많은 비행을 막는 자리이고,
            //  관문마다 표를 달면 절이 리포트를 삼킨다.
            approachSection = BuildApproachSection(reports[0], flights, kernel, shape);
            return LOP.MapTools.GateFunnelRule.Section(reports, kernel, requiredBand, GateFunnelSpeedStep);
        }

        //  ── ① 진단 — 관문 앞 판단 ────────────────────────────────────────
        //  새로 날리지 않는다 — 위 관문 절이 쓰는 그 궤적에 <b>이미 붙어 있던</b> 틱별 판단을
        //  읽을 뿐이다(굴려 보기가 계산해 버리던 두 갈래 점수를 FlyBot이 받아 적어 둔다).
        private static string BuildApproachSection(LOP.MapTools.GateReport gate, List<GateFlight> flights,
                                                   in LOP.MapTools.FlightKernel kernel,
                                                   in FlappyShape shape)
        {
            if (gate.Columns == null || gate.Columns.Count == 0)
            {
                return null;
            }
            float faceX = gate.FaceIndex >= 0 && gate.FaceIndex < gate.Columns.Count
                ? gate.Columns[gate.FaceIndex].X
                : gate.StartX;
            //  굴려 보기가 "사실상 같은 거리"로 보는 폭과 <b>같은 값</b>이어야 한다 — 다른 값을
            //  쓰면 봇이 동률로 본 것을 진단은 우열로 세어, 표가 봇의 판단과 어긋난다.
            float sameReach = CounterfactualGain(shape);
            var approaches = new List<LOP.MapTools.GateApproach>();
            for (int i = 0; i < flights.Count && i < gate.Crossings.Count
                            && approaches.Count < GateApproachFlights; i++)
            {
                LOP.MapTools.GateCrossing crossing = gate.Crossings[i];
                if (crossing.Outcome != LOP.MapTools.GateOutcome.Stopped)
                {
                    continue;
                }
                var window = LOP.MapTools.GateApproachRule.Window(
                    flights[i].Decisions, gate.StartX, LOP.MapTools.GateApproachRule.WindowTicks);
                if (window.Count == 0)
                {
                    continue;
                }
                approaches.Add(new LOP.MapTools.GateApproach
                {
                    Name = flights[i].Name,
                    EntryY = crossing.EntryY,
                    EntryVerticalSpeed = crossing.EntryVerticalSpeed,
                    //  관문 통과 절이 쓰는 것과 <b>같은 함수</b>로 묻는다 — 표를 다시 읽으면
                    //  0.25m 격자로 반올림된 답이 나와 그 비행의 답이 아니게 된다.
                    InFunnel = LOP.MapTools.GateFunnelRule.Rolls(
                        crossing.EntryY, crossing.EntryVerticalSpeed, gate.Columns, gate.Runout, kernel),
                    TicksAfterEntry = TicksAfterEntry(flights[i].Path, gate.StartX),
                    Samples = window,
                });
            }
            return approaches.Count == 0
                ? null
                : LOP.MapTools.GateApproachRule.Section(gate.StartX, gate.EndX, faceX, approaches,
                                                        sameReach, GateApproachTableFlights);
        }

        //  관문에 들어선 뒤 멈출 때까지 몇 틱이었나. 궤적 마지막 칸이 멈춘 자리라 거기까지 센다.
        private static int TicksAfterEntry(List<LOP.MapTools.FlightSample> path, float startX)
        {
            for (int i = 0; path != null && i < path.Count; i++)
            {
                if (path[i].X >= startX)
                {
                    return path.Count - 1 - i;
                }
            }
            return 0;
        }

        //  이 x구간에 도는 지형이 걸쳐 있나. 정적 훑기는 풍차를 빼고 재므로, 걸쳐 있으면 그
        //  관문의 창 그림은 <b>풍차가 없는 셈 친 값</b>이라고 리포트가 스스로 밝혀야 한다.
        private static bool WindmillsOverlap(List<LOP.FlappyWindmill> windmills, float startX, float endX)
        {
            for (int i = 0; windmills != null && i < windmills.Count; i++)
            {
                if (windmills[i] == null)
                {
                    continue;
                }
                var colliders = windmills[i].GetComponentsInChildren<Collider>(includeInactive: true);
                for (int c = 0; c < colliders.Length; c++)
                {
                    Bounds bounds = colliders[c].bounds;
                    if (bounds.max.x >= startX && bounds.min.x <= endX)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void RestoreWindmills(List<(Transform Transform, Quaternion Rotation)> poses)
        {
            if (poses == null)
            {
                return;
            }
            for (int i = 0; i < poses.Count; i++)
            {
                if (poses[i].Transform != null)
                {
                    poses[i].Transform.localRotation = poses[i].Rotation;
                }
            }
            if (poses.Count > 0)
            {
                Physics.SyncTransforms();
            }
        }

        //  리포트 머리말의 숫자는 전부 씬에서 읽은 것이다 — 상수로 박으면 씬을 고친 날부터
        //  조용히 거짓말을 한다. 풍차가 서로 다른 값을 가질 수 있으므로 "다 같은가"를 먼저 본다.
        private static string DescribeWindmillSpeeds(List<(float RotSpeed, int Arms)> specs)
        {
            float min = specs[0].RotSpeed;
            float max = specs[0].RotSpeed;
            for (int i = 1; i < specs.Count; i++)
            {
                min = Mathf.Min(min, specs[i].RotSpeed);
                max = Mathf.Max(max, specs[i].RotSpeed);
            }
            return Mathf.Approximately(min, max) ? $"{min:0.##}°/s" : $"{min:0.##}~{max:0.##}°/s";
        }

        //  훑어야 할 위상의 수. 씬에서 계산한다 — 숫자를 손으로 적으면 풍차 속도를 바꾼 날
        //  훑기가 조용히 일부만 보게 된다. 속도·날개가 섞이면 <b>가장 긴</b> 것을 쓴다:
        //  그보다 짧게 훑으면 다른 풍차의 못 본 각도가 남는다.
        //  minePhaseTicks: 광산 장애물의 가장 긴 주기(틱, 없으면 0). 광산 장애물도 같은 규칙 — 섞인 주기의
        //  최소공배수(84초면 완주 4200회)가 아니라 가장 긴 주기. 장애물끼리의 위상 조합 전수는 구간 통과 검사가 구간마다 본다.
        private static int PhaseSpaceOf(List<(float RotSpeed, int Arms)> specs, int minePhaseTicks)
        {
            int longest = Mathf.Max(1, minePhaseTicks);
            for (int i = 0; i < specs.Count; i++)
            {
                longest = Mathf.Max(longest, LOP.MapTools.WindmillPhase.SpaceTicks(
                    specs[i].RotSpeed, specs[i].Arms, TickSeconds));
            }
            return longest;
        }

        //  minePhaseTicks: 광산 장애물의 가장 긴 주기(틱, 없으면 0). 리포트는 MineMovers를 비운 뒤에 쓰므로 값으로 받는다.
        private static string DescribePhaseSpace(List<(float RotSpeed, int Arms)> specs, int minePhaseTicks)
        {
            string prefix = minePhaseTicks > 0
                ? $"움직이는 장애물 가장 긴 주기 {minePhaseTicks * TickSeconds:F1}초 · " : "";
            if (specs.Count == 0)
            {
                return prefix + $"위상 공간은 {minePhaseTicks}틱(섞인 주기의 최소공배수가 아니라 가장 긴 것 — 조합 전수는 구간 통과 검사가 본다).";
            }
            return prefix + DescribeWindmillPhaseSpace(specs, minePhaseTicks);
        }

        private static string DescribeWindmillPhaseSpace(List<(float RotSpeed, int Arms)> specs, int minePhaseTicks)
        {
            int longest = PhaseSpaceOf(specs, minePhaseTicks);
            bool uniform = true;
            for (int i = 0; i < specs.Count; i++)
            {
                if (Mathf.Approximately(specs[i].RotSpeed, specs[0].RotSpeed) == false
                    || specs[i].Arms != specs[0].Arms)
                {
                    uniform = false;
                }
            }
            if (uniform == false)
            {
                //  속도·날개 수가 섞이면 전체가 같은 모양으로 돌아오는 주기는 각자의 최소공배수라
                //  한 수로 안 떨어진다. 지어내지 않고 "적어도 이만큼"만 말한다.
                return $"풍차마다 속도·날개가 달라 위상 공간이 한 수로 안 떨어진다 — 가장 긴 것이 {longest}틱.";
            }
            int arms = specs[0].Arms;
            if (arms < 1)
            {
                return $"위상 공간은 {longest}틱(한 바퀴 — 날개를 못 세어 대칭을 못 쓴다).";
            }
            return $"날개 {arms}개라 {360f / arms:0.##}°마다 같으므로 위상 공간은 {longest}틱.";
        }

        private readonly struct FlappyShape
        {
            public readonly float Radius;
            public readonly float Height;
            public readonly float ForwardSpeed;
            public readonly float Gravity;
            public readonly float MaxFallSpeed;
            public readonly float FlapImpulse;
            public readonly float StunTime;
            public readonly float InvulnTime;
            public readonly float AirflowUpAccel;
            public readonly float AirflowRiseCap;
            public readonly float ShaftGravityMult;
            /// <summary>기수 머리 원(없으면 None). 이동·겹침이 몸통과 함께 본다.</summary>
            public readonly LOP.FlappyHead Head;
            /// <summary>발 → 판정 꼭대기(머리 있으면 머리 꼭대기). "틈에 들어가나"는 이 키로 잰다.</summary>
            public readonly float Top;

            public FlappyShape(float radius, float height, float forwardSpeed, float gravity, float maxFallSpeed,
                               float flapImpulse, float stunTime, float invulnTime,
                               float airflowUpAccel, float airflowRiseCap, float shaftGravityMult,
                               LOP.FlappyHead head, float top)
            {
                Head = head;
                Top = top;
                AirflowUpAccel = airflowUpAccel;
                AirflowRiseCap = airflowRiseCap;
                ShaftGravityMult = shaftGravityMult;
                Radius = radius;
                Height = height;
                ForwardSpeed = forwardSpeed;
                Gravity = gravity;
                MaxFallSpeed = maxFallSpeed;
                FlapImpulse = flapImpulse;
                StunTime = stunTime;
                InvulnTime = invulnTime;
            }

            //  커널(KinematicMover.Cast)과 같은 규약 — 위치는 발밑이고 몸은 그 위로 선다.
            public Vector3 Lower(Vector3 position) => position + Vector3.up * Radius;
            public Vector3 Upper(Vector3 position) => position + Vector3.up * (Height - Radius);

            /// <summary>발밑 <paramref name="position"/>에 선 몸통 또는 머리가 지형에 겹치나. 쓸기는 출발 자리에서 이미
            /// 겹친 콜라이더를 못 보므로, 출발·씨앗 자리는 머리까지 이걸로 걸러야 한다.</summary>
            public bool OverlapsAt(Vector3 position, int mask)
            {
                if (Physics.CheckCapsule(Lower(position), Upper(position), Radius, mask, QueryTriggerInteraction.Ignore))
                {
                    return true;
                }
                if (Head.Exists == false)
                {
                    return false;
                }
                Vector3 head = Head.CenterFrom(position + Vector3.up * (Height * 0.5f));
                return Physics.CheckSphere(head, Head.Radius, mask, QueryTriggerInteraction.Ignore);
            }
        }

        //  ①②가 쓰는 몸/이동 모양은 ③이 읽는 LOP.FlappyConfig 안에 이미 다 있다 — 예전엔 같은
        //  .bytes를 FlappyShape용으로 한 번 더 읽고 파싱했는데(TryReadFlappyConfig), 그 값들이
        //  전부 FlappyConfig의 필드이므로 다시 읽지 않고 여기서 골라 담기만 한다.
        private static FlappyShape ShapeFrom(in LOP.FlappyConfig config)
            => new FlappyShape(config.BodyRadius, config.BodyHeight, config.ForwardSpeed, config.Gravity,
                               config.MaxFallSpeed, config.FlapImpulse, config.StunTime, config.InvulnTime,
                               config.AirflowUpAccel, config.AirflowRiseCap, config.ShaftGravityMult,
                               LOP.FlappyBodyShape.HeadFor(config), LOP.FlappyBodyShape.TopHeight(config));

        //  이 TbFlappyConfig→FlappyConfig 매핑의 정본은 Assets/Scripts/Game/FlappyConfigProvider.cs다.
        //  거긴 재사용하지 않았다 — LOPMasterData.LoadAsync()가 UnityWebRequest로 테이블 16개를
        //  전부 비동기로 읽어야만 Provider를 쓸 수 있는데, 에디터 메뉴 한 번을 위해 그걸 두르는
        //  비용이 이 18줄 복사보다 크다. 대신 이 사실을 여기 남긴다: MasterData에 열이 하나 추가되면
        //  Provider와 이 함수를 **같이** 고쳐야 한다 — 하나만 고치면 다른 쪽이 조용히 기본값에 멈춘다.
        private static bool TryReadFullConfig(out LOP.FlappyConfig config)
        {
            config = default;
            string path = Path.GetFullPath(
                "Packages/com.baegames.lop.masterdata.client/Runtime.Generated/StreamingAssets/MasterData/tbflappyconfig.bytes");
            if (File.Exists(path) == false)
            {
                return false;
            }
            var row = new LOP.MasterData.TbFlappyConfig(new Luban.ByteBuf(File.ReadAllBytes(path))).GetOrDefault(1);
            if (row == null)
            {
                return false;
            }
            config = new LOP.FlappyConfig(
                row.ForwardSpeed, row.FlapImpulse, row.Gravity, row.MaxFallSpeed,
                row.BodyRadius, row.BodyHeight, row.Restitution,
                row.StunTime, row.InvulnTime,
                row.DashMult, row.DashDuration, row.DashChargeBase, row.DashChargeDive,
                row.ChaserStartX, row.ChaserInitialSpeed, row.ChaserAcceleration, row.ChaserMaxSpeed,
                row.FinishBrake, row.DashChargeMinFall,
                row.AirflowUpAccel, row.AirflowRiseCap, row.ShaftGravityMult,
                bodyLength: row.BodyLength,
                headRadius: row.HeadRadius, headUp: row.HeadUp, headBack: row.HeadBack);
            return true;
        }

        /// <summary>
        /// 판정면보다 뒤로 그려지는 면의 두께를 씬에서 잰다. <b>무엇을 볼지·두께를 어떻게 셀지는
        /// 여기서 정하지 않는다</b> — 그 규칙은 <see cref="LOP.MapTools.BlockDepthScan"/>에 한 벌만
        /// 두고, 재는 쪽(여기)과 고치는 쪽(판정면 정렬)이 같은 것을 부른다.
        ///
        /// <para><b>콜라이더가 아니라 렌더러를 센다.</b> 화면에서 틈을 좁아 보이게 만드는 것은
        /// 판정 모서리보다 <i>뒤에 그려지는 면</i>이지, 콜라이더의 z두께가 아니다 — 콜라이더는
        /// 눈에 안 보이니 아무리 두꺼워도 화면이 안 바뀐다.</para>
        ///
        /// <para>다만 <b>면의 종류</b>(<see cref="LOP.MapTools.FaceKind"/>)는 같이 적어 둔다 —
        /// 판정은 벽만 보고, 나머지는 참고 줄로 따로 알린다. <b>그 분류 규칙을 여기서 손으로
        /// 쓰지 않는다</b>: <see cref="LOP.MapTools.BlockDepthScan.Classify"/> 한 벌만 부른다.
        /// 예전엔 여기와 정렬 도구가 각자 규칙을 적어 두었는데, 그러면 규칙이 갈라져도 테스트가
        /// 아무것도 못 잡는다(규칙이 코드에만 있고 아무 테스트도 안 붙기 때문).</para>
        /// </summary>
        //  게임 평면이 쓸 수 있는 재질. 구간 셋 + 아직 안 갈아 끼운 그레이박스 재질 + 대시로만
        //  뚫리는 홀로그램 벽(맵 층이 Default·Hologram 둘이라 홀로그램도 게임 평면에 선다).
        //  배경 재질은 목록으로 강제하지 않는다 — 규약은 "닿는 것"에만 건다.
        private static readonly string[] GameplayMaterials =
            { "CityIntact", "CityExposed", "CityCharred", "FloorNeutral", "Hologram" };

        /// <summary>
        /// 층 규약 검사에 넘길 블록을 씬에서 모은다. <see cref="ScanBlockDepths"/>와 같은 순회지만
        /// <b>게임 평면이 아닌 것도 담는다</b> — 배경에 콜라이더가 남았는지가 이 검사의 절반이다.
        ///
        /// <para>맵 층(Default·Hologram)만 본다. 다른 레이어의 콜라이더는 새의 sweep이 아예 안 보므로
        /// 부딪힐 수 없고, 규약이 막으려는 사고가 아니다.</para>
        /// </summary>
        private static List<LOP.MapTools.LayerBlock> ScanLayerBlocks(int mapMask, float bodyRadius)
        {
            var result = new List<LOP.MapTools.LayerBlock>();
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if ((mapMask & (1 << renderer.gameObject.layer)) == 0 || renderer.enabled == false)
                {
                    continue;
                }
                Bounds bounds = renderer.bounds;
                var collider = renderer.GetComponent<Collider>();
                //  에디터라 sharedMaterial이 맞다 — material을 읽으면 복제본이 생겨 씬이 더러워지고
                //  이름도 "Foo (Instance)"가 되어 허용 목록과 안 맞는다.
                string material = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : null;
                result.Add(new LOP.MapTools.LayerBlock(
                    renderer.name, bounds.center.x,
                    LOP.MapTools.BlockDepthScan.IsGameplayBlock(bounds, bodyRadius),
                    collider != null && collider.enabled, material));
            }
            return result;
        }

        private static List<LOP.MapTools.BlockDepth> ScanBlockDepths(int mapMask, float bodyRadius)
        {
            var result = new List<LOP.MapTools.BlockDepth>();
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if ((mapMask & (1 << renderer.gameObject.layer)) == 0)
                {
                    continue;
                }
                //  안 그려지는 면은 화면을 못 바꾼다. FindObjectsByType가 거르는 것은 <꺼진
                //  오브젝트>뿐이고, 켜진 오브젝트에 달린 꺼진 컴포넌트는 그대로 돌려준다.
                if (renderer.enabled == false)
                {
                    continue;
                }
                Bounds bounds = renderer.bounds;
                if (LOP.MapTools.BlockDepthScan.IsGameplayBlock(bounds, bodyRadius) == false)
                {
                    continue;
                }
                result.Add(new LOP.MapTools.BlockDepth(
                    renderer.name, bounds.center.x,
                    LOP.MapTools.BlockDepthScan.BackDepth(bounds),
                    LOP.MapTools.BlockDepthScan.Classify(renderer.gameObject)));
            }
            return result;
        }

        private static bool TryReadBounds(int mapMask, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var collider in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if ((mapMask & (1 << collider.gameObject.layer)) == 0)
                {
                    continue;
                }
                if (any == false)
                {
                    bounds = collider.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }
            return any;
        }

        //  전수 탐색이 쓰는 한 틱 쓸기. 재기 전에 풍차를 <b>탐색이 쓰는 한 위상</b>으로 세운다 —
        //  점 검사(FreeSpaceGrid.Measure)가 같은 이유로 하던 것과 같다. 안 세우면 그 답이 "바로
        //  앞에 어떤 비행이 돌았나"에 좌우돼 스폰 순서가 판정에 스며든다.
        private static LOP.MapTools.TickSweepProbe SearchTickSweep(
            in FlappyShape shape, int mapMask, GameFramework.Physics.ICollisionQuery query)
        {
            var sweep = new LOP.MapTools.FlappyTickSweep(
                query, shape.ForwardSpeed, shape.Radius, shape.Height, TickSeconds, mapMask);
            return (x, y, verticalSpeed) =>
            {
                PoseWindmills(SearchPoseTick);
                return sweep.IsFree(x, y, verticalSpeed);
            };
        }

        //  "이 자리에 몸이 들어가나"를 매번 물리엔진에 묻지 않고 격자에 캐시한다.
        //  전체를 미리 채우면 코스 전체가 570만 칸이라, 탐색이 실제로 밟는 칸만 채운다.
        private sealed class FreeSpaceGrid
        {
            //  칸 → 뚫렸나. <b>틱을 가리는 캐시면</b> 이 사전이 "지금 틱" 것 하나이고, 틱마다
            //  따로 있는 사전들은 아래 ring에 들어 있다.
            private Dictionary<long, bool> cache;
            //  <b>왜 틱을 가려야 하나.</b> 풍차가 돌기 시작하면서 같은 칸이 틱마다 다른 답을
            //  갖게 됐다. 한 번 재서 영원히 재사용하면 봇이 <b>옛 각도로 굳은 벽</b>을 본다.
            //
            //  <b>왜 "틱이 바뀌면 비우기"가 아니라 고리(ring)인가 — 비우기는 캐시를 없애는 것과
            //  같아서다.</b> 굴려 보기가 한 틱마다 앞으로 60틱을 두 갈래로 굴리느라 틱이 쉴 새
            //  없이 오르내린다. 바뀔 때마다 통째로 비우면 바로 다음 질의가 또 새 틱이라, 틱당
            //  약 1,150번인 캡슐 검사가 121배(약 14만 번)로 는다. 고리는 최근 몇 틱의 답을
            //  나란히 들고 있어 그 재사용을 그대로 살린다 — 굴려 보기의 두 갈래가 같은 틱을
            //  묻고, 다음 틱의 굴려 보기가 앞 틱이 이미 본 자리를 다시 묻기 때문이다.
            //  한 바퀴 돌아 같은 칸에 다른 틱이 오면 그 자리는 <b>쓰이기 전에</b> 비워진다
            //  (아래 SetTick이 틱을 대조한다) — 그래서 앞 틱 값이 절대 새어 나오지 않는다.
            //  null이면 정적 전제(칸만의 함수)로 쓰는 캐시다 — 전수 탐색이 그쪽이다.
            private readonly Dictionary<long, bool>[] ring;
            private readonly long[] ringTick;
            private readonly FlappyShape shape;
            private readonly int mapMask;

            //  두 프로브를 <b>메서드가 아니라 델리게이트 필드</b>로 낸다. 메서드로 내면
            //  호출부가 넘기는 것이 메서드 그룹이라 어느 델리게이트 타입으로든 변환되어,
            //  둘을 뒤바꿔 넘겨도 컴파일러가 못 잡는다(실제로 그랬다 — 2026-09-10 실측).
            //  필드로 내면 타입이 이미 박혀 있어 뒤바뀌면 컴파일 에러다.
            public readonly LOP.MapTools.FreeSpaceProbe IsFree;
            public readonly LOP.MapTools.ExactFreeSpaceProbe IsFreeExact;

            /// <param name="tickWindow">몇 틱치 답을 나란히 들고 있을 것인가. <b>0이면 틱을 안
            /// 가린다</b>(정적 전제 — 도는 장애물을 저장된 각도의 벽으로 본다).</param>
            public FreeSpaceGrid(in FlappyShape shape, int mapMask, int tickWindow)
            {
                this.shape = shape;
                this.mapMask = mapMask;
                if (tickWindow > 0)
                {
                    ring = new Dictionary<long, bool>[tickWindow];
                    ringTick = new long[tickWindow];
                    for (int i = 0; i < tickWindow; i++)
                    {
                        ring[i] = new Dictionary<long, bool>();
                        //  실제 틱은 0 이상이라 이 값과 겹칠 수 없다 — 첫 질의가 반드시 비우고 들어간다.
                        ringTick[i] = long.MinValue;
                    }
                    SetTick(0);
                }
                else
                {
                    cache = new Dictionary<long, bool>();
                }
                IsFree = MeasureSnapped;
                IsFreeExact = Measure;
            }

            /// <summary>이 뒤의 질의는 <b>이 틱의 자세</b>에서 잰 값만 쓴다. 부르는 쪽은 같은
            /// 자리에서 풍차도 그 틱 각도로 세워야 한다(<see cref="BeginBotTick"/>).</summary>
            public void SetTick(long tick)
            {
                if (ring == null)
                {
                    //  정적 전제로 만든 캐시에 틱을 물으면 전제가 깨진 것이다 — 조용히 넘어가면
                    //  "틱을 가린다"고 믿는 쪽이 앞 틱 답을 받는다.
                    throw new System.InvalidOperationException(
                        "this cache was built on the static assumption (tickWindow=0) — it has no per-tick answers.");
                }
                int slot = (int)(((tick % ring.Length) + ring.Length) % ring.Length);
                if (ringTick[slot] != tick)
                {
                    ring[slot].Clear();
                    ringTick[slot] = tick;
                }
                cache = ring[slot];
            }

            //  묻는 쪽은 전부 연속 좌표를 준다 — 탐색은 두 축을 다 보간하고(SegmentIsFree),
            //  봇의 근거리 열도 x가 틱마다 0.22씩 늘어 격자에 안 걸린다. 그래서 "칸에 처음
            //  들어온 정확한 좌표"에서 재면 같은 칸이 누가 먼저 물었느냐에 따라 최대 0.1m
            //  떨어진 자리의 답을 갖게 되어, 판정이 스폰 순서에 좌우된다. 그래서 재기 전에
            //  좌표를 칸 중심으로 스냅해 그 자리에서 잰다 — 캐시가 격자 위에서 잘 정의된
            //  함수가 되어, 누가 언제 묻든 같은 칸이면 같은 답이 나온다. 대신 답은 최대
            //  반 칸(0.05m) 떨어진 자리의 것이므로, mm 단위 정밀도가 필요한 봇의 아치
            //  훑기는 캐시를 건너뛰는 IsFreeExact(=Measure)를 쓴다.
            private bool MeasureSnapped(float x, float y)
            {
                //  HeightGrid — ①의 세그먼트 샘플링과 같은 칸 크기를 써야 해상도가 실제로 맞는다.
                //  칸 번호와 재는 자리를 둘 다 LOP.MapTools의 같은 함수로 구한다 — 그래야 이
                //  산술을 테스트로 지킬 수 있다(캐시 자체는 이 어셈블리의 private 중첩 클래스라
                //  테스트가 못 닿는다).
                int cellX = LOP.MapTools.FreeSpaceGridMath.CellOf(x, HeightGrid);
                int cellY = LOP.MapTools.FreeSpaceGridMath.CellOf(y, HeightGrid);
                long key = ((long)cellX << 32) ^ (uint)cellY;
                if (cache.TryGetValue(key, out bool free))
                {
                    return free;
                }
                free = Measure(LOP.MapTools.FreeSpaceGridMath.SnapToGrid(x, HeightGrid),
                               LOP.MapTools.FreeSpaceGridMath.SnapToGrid(y, HeightGrid));
                cache[key] = free;
                return free;
            }

            private bool Measure(float x, float y)
            {
                //  ④ 틱을 안 가리는 캐시(전수 탐색)는 <b>틱 0 자세에서만</b> 잰다.
                //  안 고정하면 그 "정적 각도"가 <i>그 칸을 맨 처음 잰 때</i>의 각도라, 바로 앞에
                //  어떤 비행이 돌았느냐에 따라 답이 달라진다 — 스폰 순서가 판정에 스며든다.
                //  여기서 매번 되돌려 놓으므로 중간에 봇 비행이 다른 틱 자세를 세워도 캐시가
                //  오염되지 않는다(같은 틱이면 PoseWindmills가 바로 돌아와 값이 거의 안 든다).
                //  틱을 가리는 캐시(ring != null)는 부르는 쪽이 BeginBotTick으로 이미 세웠다.
                if (ring == null)
                {
                    PoseWindmills(SearchPoseTick);
                }
                var p = new Vector3(x, y, 0f);
                return shape.OverlapsAt(p, mapMask) == false;
            }
        }

        //  탐색이 준 날갯짓 순서를 게임의 진짜 커널로 그대로 굴린다. 한 번이라도 닿으면 증명 실패다.
        //  탐색은 높이를 정확히 이어 가지만 자유공간을 격자에 스냅해 재므로(그리고 이 커널은
        //  sweep에 SkinWidth 여유를 둔다), 이 재생만이 "정말 무충돌인가"의 증거다.
        //  searchHeights[t] = 탐색이 t번째 틱을 밟은 뒤 새가 있다고 믿은 높이([0]은 출발).
        //  빈 배열이면 그 줄을 안 찍는다 — 모르는 것을 0.0으로 지어내지 않는다.
        //  <paramref name="path"/>는 틱마다의 <b>몸 가운데</b> 자리다(발밑 + 몸 높이의 절반).
        //  증명 경로 보기(FlappyProvenPathView.ReplayForDrawing)가 그리는 것과 같은 값이라,
        //  회전 무관 측정과 그림이 같은 선을 본다.
        private static bool VerifyByReplay(Vector3 start, IReadOnlyList<bool> flaps,
                                           in FlappyShape shape, int mapMask,
                                           GameFramework.Physics.ICollisionQuery inner,
                                           IReadOnlyList<float> searchHeights,
                                           out LOP.MapTools.ReplayMismatch mismatch,
                                           List<Vector3> path = null)
        {
            var query = new HitWatcher(inner);
            //  다른 모든 탐색·판정 지점처럼 z=0으로 고정한다 — FlappyWorld가 매 틱 새를 z=0에
            //  붙이는 것과 같다. 마커의 z를 그대로 쓰면 그 값이 0이 아닐 때만 슬쩍 어긋난다.
            var state = new BirdState { Position = new Vector3(start.x, start.y, 0f) };
            float halfHeight = shape.Height * 0.5f;
            path?.Add(state.Position + Vector3.up * halfHeight);
            for (int i = 0; i < flaps.Count; i++)
            {
                //  마지막으로 자유롭게 움직인 틱의 자리. 부딪힌 틱의 y는 이동 커널이 벽에
                //  잘라낸 값이라, 그 차이는 실제 편향이 아니라 상한이다 — 직전 틱의 차이가
                //  진짜 편향에 가깝다(ReplayMismatch.PrevDiff 주석 참고).
                float freeY = state.Position.y;
                state = Step(state, flaps[i], shape, mapMask, query);
                path?.Add(state.Position + Vector3.up * halfHeight);
                if (state.Stun > 0f)
                {
                    //  "어긋났다"만 남기면 사람이 원인을 못 짚는다 — 몇 번째 틱에 어디서
                    //  무엇에 닿았는지를 같이 낸다(틱은 1부터 센다: 0틱째는 없다).
                    int tick = i + 1;
                    bool hasSearchY = searchHeights != null && tick < searchHeights.Count;
                    //  직전 틱은 tick−1이다. 1틱째에 부딪혔으면(tick−1 == 0) 출발점이라
                    //  차이가 늘 0이므로 안 찍는다 — 잰 것이 없는데 0을 찍으면 "편향이
                    //  없다"는 측정값으로 읽힌다.
                    bool hasPrevDiff = hasSearchY && tick >= 2 && tick - 1 < searchHeights.Count;
                    mismatch = new LOP.MapTools.ReplayMismatch(
                        detected: true, tick: tick, x: state.Position.x, y: state.Position.y,
                        verticalSpeed: state.HitVerticalSpeed, colliderPath: PathOf(state.HitCollider),
                        searchY: hasSearchY ? searchHeights[tick] : 0f, hasSearchY: hasSearchY,
                        prevDiff: hasPrevDiff ? searchHeights[tick - 1] - freeY : 0f,
                        hasPrevDiff: hasPrevDiff);
                    return false;   // 닿았다 = 무충돌이 아니다
                }
            }
            mismatch = default;
            return true;
        }

        //  고칠 사람이 씬에서 찾아갈 수 있는 이름으로 바꾼다 — ②의 낌 지점이 쓰는 것과 같은
        //  형식(부모/자식)이라, 두 절의 이름을 나란히 놓고 같은 물체인지 바로 알 수 있다.
        private static string PathOf(Collider collider)
        {
            if (collider == null)
            {
                return null;
            }
            var parent = collider.transform.parent;
            return parent != null ? parent.name + "/" + collider.name : collider.name;
        }

        /// <summary>봇 한 마리를 진짜 커널로 날린 결과.</summary>
        private readonly struct BotFlight
        {
            public readonly bool Reached;
            public readonly bool Touched;
            public readonly float FarthestX;
            public readonly int FlapCount;
            public readonly int Ticks;
            /// <summary>멈춘 순간의 실제 자리. FarthestX와 다를 수 있다 — 부딪혀 뒤로 밀리면
            /// 가장 멀리 간 지점(FarthestX)과 멈춘 지점(EndX)이 갈린다. "어디서 죽었나"를
            /// 묻는 진단은 이 자리를 봐야 한다.</summary>
            public readonly float EndX;
            public readonly float EndY;
            /// <summary>BotPilot.Decide가 GapFound=false를 낸 틱 수 — 앞에 겨냥할 틈을 못 찾아
            /// 근거 없이 날갯짓한 틱이다. 이게 크면 "봇이 눈뜬 채 놓친 것"이 아니라
            /// "봇이 애초에 못 봤다"는 뜻이라 처방이 달라진다.</summary>
            public readonly int BlindTicks;
            /// <summary>이번 비행에 허용된 최대 틱 수. Ticks와 짝지어야 "812틱"이 얼마나 위험한
            /// 수치인지(예산의 몇 %를 썼는지) 읽을 수 있다 — 분모 없는 분자는 뜻이 없다.</summary>
            public readonly int TickLimit;
            /// <summary>출발점이 이미 지형 안이라 날려 보지도 못했다. 성공도 실패도 아니다 —
            /// 검사 자체가 성립하지 않는 자리다.</summary>
            public readonly bool SpawnBlocked;
            /// <summary>무엇에 닿아 멈췄나(계층 경로). null이면 안 닿았거나 못 집어낸 것이다.</summary>
            public readonly string HitColliderPath;
            /// <summary>닿기 직전의 세로 속도 — 부호가 곧 오르던 중이었나 떨어지던 중이었나다.</summary>
            public readonly float HitVerticalSpeed;
            /// <summary>누르고 싶었는데 아치 훑기가 막은 틱 수.</summary>
            public readonly int VetoedTicks;
            /// <summary>애초에 누를 뜻이 없던 틱 수. 위와의 비는 "봇이 못 누른 것"과 "봇이 안
            /// 누른 것"을 정확히 세지만 <b>혼자서는 결론을 못 낸다</b> — 살아 있는 봇이면 어느
            /// 가설에서도 늘 이쪽이 압도한다(완벽한 봇이 열린 하늘을 날면 1:∞). 다음에 무엇을
            /// 고칠지는 되돌리기(<see cref="ProbeCounterfactual"/>)가 답한다.</summary>
            public readonly int UnwillingTicks;

            /// <summary>굴려 보기가 기반 정책의 답을 뒤집은 틱 수. 0이면 전방탐색이 아무 일도
            /// 안 한 것이다 — 결과가 안 변했을 때 "정책이 같았다"와 "정책은 달랐는데 소용없었다"를
            /// 가른다.</summary>
            public readonly int RolloutDeviations;

            public BotFlight(bool reached, bool touched, float farthestX, int flapCount, int ticks,
                             float endX, float endY, int blindTicks, int tickLimit,
                             bool spawnBlocked = false,
                             string hitColliderPath = null, float hitVerticalSpeed = 0f,
                             int vetoedTicks = 0, int unwillingTicks = 0, int rolloutDeviations = 0)
            {
                RolloutDeviations = rolloutDeviations;
                Reached = reached;
                Touched = touched;
                FarthestX = farthestX;
                FlapCount = flapCount;
                Ticks = ticks;
                EndX = endX;
                EndY = endY;
                BlindTicks = blindTicks;
                TickLimit = tickLimit;
                SpawnBlocked = spawnBlocked;
                HitColliderPath = hitColliderPath;
                HitVerticalSpeed = hitVerticalSpeed;
                VetoedTicks = vetoedTicks;
                UnwillingTicks = unwillingTicks;
            }
        }

        /// <summary>비행 한 틱의 기록 — 그 틱을 밟기 <b>전</b>의 상태와, 그 틱에 봇이 실제로 내린
        /// 결정. 되돌리기(<see cref="ProbeCounterfactual"/>)가 "그 자리에서 반대로 눌렀으면"을
        /// 물으려면 둘 다 필요하다.</summary>
        private struct FlightStep
        {
            public BirdState State;
            public bool Flap;
            //  그 틱에 봇이 <b>무엇을 보고</b> 그렇게 정했나. 되돌리기는 안 쓰지만 관문 앞
            //  판단 진단(③)이 이걸로 표를 만든다 — 굴려 보기가 이미 계산한 값을 받아 적을 뿐이라
            //  비행이 느려지지 않는다.
            public LOP.MapTools.BotDecision Decision;
            public LOP.MapTools.RolloutBranches Branches;
        }

        //  앞을 이만큼 내다본다(초 단위 — 거리가 아니라 시간으로 잡는 이유는 FlappyAutoFlapSystem의
        //  같은 주석 참고: 날갯짓은 정점까지 시간이 걸리므로 그보다 가까운 것만 보면 늦는다).
        //  0.14초는 그 시스템이 "1.5m로 보다가 계속 박아서" 버린 값이라 여기서도 쓰지 않는다 —
        //  같은 시스템이 지금 쓰는 사다리({0.05,0.20,0.40,0.60}초) 중 검증된 0.20초 단을 가져온다.
        private const float BotLookaheadSeconds = 0.20f;

        //  ── 굴려 보기(rollout) ──────────────────────────────────────────────
        //  매 틱 두 갈래(누른다 / 안 누른다)를 실제로 굴려 보고 더 나은 쪽을 고른다.
        //  왜 규칙을 또 손보지 않고 이걸 쓰는지는 <see cref="LOP.MapTools.BotRollout"/> 참고.
        //
        //  <b>왜 60틱인가 — 실측에서 나온 수다.</b> 되돌리기 진단(아래 CounterfactualTicks)이
        //  "여기서 다르게 눌렀으면 더 갔다"고 지목한 자리들은 <b>죽기 51~52틱 전</b>까지
        //  있었다(PlayerSpawn_1/_4 실측). 즉 되돌아가 손쓸 수 있는 가장 이른 자리가 그쯤이라,
        //  앞을 내다보는 창도 그보다 넉넉해야 그 자리에서 "이쪽이 죽는다"가 보인다. 30틱으로
        //  줄이면 같은 자리가 안 보인다는 것도 같은 실측에서 확인됐다(그 창에서는 "0곳"이
        //  나왔다). 그래서 되돌리기 창과 같은 60으로 맞춘다 — 두 창이 같은 현상을 앞뒤로
        //  보는 것이라 값이 갈릴 이유가 없다.
        //
        //  <b>늘려 봤고 되돌렸다 (2026-09-14).</b> 60/90/120/180/240을 전부 재 봤다. 늘리면
        //  x≈83에서 죽던 자리들이 실제로 <b>살아난다</b> — 시작 높이 18줄 중 그 자리에서 죽던
        //  줄이 90틱에서 9→2줄, 120틱 이상에서 0줄이 된다. 그러니 거기서 죽은 건 지형이 아니라
        //  이 창이 짧아서였던 게 맞다. <b>그런데 맵 전체로는 나빠진다</b>: 골인하는 스폰이
        //  60틱 2개 → 90틱 1개 → 120틱 이상 0개다. 120틱을 넘기면 시작 높이 18줄이 <b>전부</b>
        //  똑같이 x=199.5에서 멈춘다(되돌리기도 전 줄 0곳) — 시작 높이가 어디였는지가 결과에서
        //  아예 사라진다는 뜻이라, 높이 훑기 절이 말하는 "봇이 정보를 잃고 있다"의 전형이다.
        //  창을 늘리면 굴려 보기가 "창 안에서 한 틱이라도 더 사는 쪽"을 더 자주 고르게 되는데,
        //  그 고르기가 모든 출발을 한 궤적으로 몰아넣는다. 그래서 <b>값은 60 그대로 두고</b>,
        //  고칠 것은 창 길이가 아니라 두 갈래를 고르는 기준이라고 기록해 둔다.
        //
        //  <b>동점을 고친 뒤 같은 사다리를 다시 쟀다 — 그래도 60이다 (2026-09-14, Task 40).</b>
        //  위 측정은 판단의 89%가 동점이던 때의 것이라, "지평을 늘려도 고르질 못해서 안 는 것"일
        //  가능성이 남아 있었다. 동점 깨기가 들어가 비행당 120~140틱에서 기반 정책을 실제로
        //  뒤집게 된 지금 다시 쟀다. 결과는 <b>18줄 훑기 완주 기준으로 늘지 않았다</b>:
        //
        //      H     60   90  120  180  240
        //      완주   2    2    1    0    0     ← 이번(동점 수정 뒤)
        //      완주   3    4    0    0    0     ← 위 2026-09-14 1차(동점 89%이던 때)
        //
        //  <b>다만 1차와 결정적으로 달라진 것이 하나 있다 — 가드가 실제로 열렸다.</b> 관문 앞
        //  마지막 30틱 중 "누를 후보가 아예 없던"(CeilingSafe=false) 비율이
        //  60틱에서 100%인데 90틱 76% · 180틱 62% · 240틱 63%로 떨어진다. 즉 지평을 늘리면
        //  봇은 관문 근처에서 <b>고를 것을 실제로 갖게 된다.</b> 그런데도 완주가 안 는다.
        //  이게 "지평이 원인이 아니다"의 가장 강한 형태다 — 이제 고를 수 있는데도 못 지나간다.
        //
        //  그래서 다음 레버는 창 길이가 아니라 <b>기반 정책</b>(BotPilot.Decide)이다. 같은
        //  비행에서 가드가 막은 틱은 75~93틱뿐인데 <b>"애초에 누를 뜻이 없던" 틱이 1524~1539틱
        //  (전체 1675틱의 91%)</b>다 — 봇은 막혀서 못 오르는 게 아니라 트인 곳에서 안 오른다.
        private const int RolloutHorizon = 60;

        //  봇이 보는 세계를 굴려 보기에 그대로 넘기는 어댑터. <b>실제 비행이 쓰는 바로 그
        //  Decide와 그 Step</b>을 노출한다 — 굴려 보기가 자기 시뮬레이터를 갖지 않게 하는 것이
        //  이 클래스의 존재 이유다(둘이 갈라지면 이 도구의 숫자 전체가 조용히 무효가 된다).
        private sealed class BotWorld : LOP.MapTools.IRolloutWorld<BirdState>
        {
            private readonly FlappyShape shape;
            private readonly int mapMask;
            private readonly HitWatcher query;
            private readonly LOP.MapTools.FreeSpaceProbe isFree;
            private readonly LOP.MapTools.ExactFreeSpaceProbe isFreeExact;
            private readonly float bandBottom;
            private readonly float lookahead;
            private readonly int ticksToNear;
            private readonly float finishX;
            //  막힘 표는 한 벌만 두고 매번 덮어쓴다. Decide는 이 표를 자기 호출 안에서 다 쓰고
            //  끝내므로(들고 있지 않는다) 재사용해도 안전하다 — 틱마다 새로 할당하면 굴려 보기가
            //  틱당 120벌씩 쓰레기를 만든다.
            private readonly bool[] blockedNear;

            public BotWorld(in FlappyShape shape, int mapMask, HitWatcher query,
                            LOP.MapTools.FreeSpaceProbe isFree,
                            LOP.MapTools.ExactFreeSpaceProbe isFreeExact,
                            float bandBottom, int buckets, float lookahead, int ticksToNear, float finishX)
            {
                this.shape = shape;
                this.mapMask = mapMask;
                this.query = query;
                this.isFree = isFree;
                this.isFreeExact = isFreeExact;
                this.bandBottom = bandBottom;
                this.lookahead = lookahead;
                this.ticksToNear = ticksToNear;
                this.finishX = finishX;
                blockedNear = new bool[buckets];
            }

            public LOP.MapTools.BotDecision Decide(in BirdState state)
            {
                //  <b>재기 전에</b> 세계를 이 틱 모습으로 맞춘다. 이 아래 두 가지가 전부 지금
                //  자세에 달려 있다 — 근거리 열(바닥 규칙이 겨냥에 쓴다)과 아치 훑기(천장
                //  가드). 안 맞추면 봇이 한 눈으로만 난다: 판단은 이 틱 것인데 본 것은 다른
                //  틱의 풍차 각도다.
                BeginBotTick(state.Tick);
                float scanX = state.Position.x + lookahead;
                for (int i = 0; i < blockedNear.Length; i++)
                {
                    float y = bandBottom + i * HeightGrid;
                    blockedNear[i] = isFree(scanX, y) == false;
                }
                return LOP.MapTools.BotPilot.Decide(blockedNear, bandBottom, HeightGrid,
                                                    state.Position.x, state.Position.y, state.VerticalSpeed,
                                                    shape.Radius, shape.FlapImpulse, shape.Gravity,
                                                    shape.MaxFallSpeed, shape.ForwardSpeed,
                                                    ticksToNear, TickSeconds, isFreeExact);
            }

            public BirdState Advance(in BirdState state, bool flap)
                => Step(state, flap, shape, mapMask, query);

            public bool Touched(in BirdState state) => state.Stun > 0f;

            //  ①(클린런)과 같은 골인 기준 — 발(x)이 마커 중심에 닿으면 끝이다. FlyBot의
            //  본 루프와 같은 식을 써야 "굴려 본 결과"와 "실제로 간 결과"가 어긋나지 않는다.
            public bool Finished(in BirdState state) => state.Position.x >= finishX;

            public float ForwardX(in BirdState state) => state.Position.x;

            public float VerticalSpeed(in BirdState state) => state.VerticalSpeed;
        }

        //  봇을 진짜 커널로 날린다. 궤적이 하나뿐이라 상태를 묶을 이유가 없고, 그래서 반올림도
        //  표류도 생기지 않는다 — 전수 탐색이 못 하는 "증명"이 여기서 나온다.
        //  한 번이라도 닿으면(스턴이 걸리면) 무충돌이 아니므로 즉시 멈춘다.
        //  minY/maxY는 호출부가 넘긴다 — 정적 필드에 기대면 Check() 밖에서 부를 때(테스트 등)
        //  0f로 조용히 굴러 garbage 조준을 하게 된다. Check()는 SearchMinY/SearchMaxY를
        //  그대로 넘겨 "탐색과 같은 대역" 보장을 지킨다.
        //  isFree는 탐색(CleanRunSearch.Run)과 같은 이름 있는 델리게이트·같은 극성이다 —
        //  "막힘 여부를 뒤집어 쓴다"를 문장이 아니라 타입으로 강제해, grid.IsFree를 실수로
        //  그대로 넘기는 사고(막힌 곳을 뚫린 곳으로 읽어 봇이 바위로 날아드는 것)를 막는다.
        //  프로브가 둘인 이유: isFree는 근거리 열 채우기용이다 — 칸이 많아(틱당 약 1150) 캐시가
        //  값을 하고, 격자로 스냅해 재도 0.1m 격자로 훑는 표에는 충분하다. isFreeExact는 봇의
        //  아치 훑기용이다 — 훑기는 mm 단위로 문턱을 가르므로 캐시(=반 칸까지 어긋난 자리의 답)를
        //  태우면 그 정밀도가 사라진다. 둘의 타입이 다른 것도 그래서다(FreeSpaceProbe vs
        //  ExactFreeSpaceProbe) — 같은 타입이면 뒤바꿔 넘겨도 컴파일러가 못 잡는데, 뒤바뀌면
        //  훑기가 캐시를 타고 근거리 열이 틱당 1150번 캐시 없이 PhysX를 부른다.
        //  trace/flipTick/resume은 되돌리기 전용이다. 기본값이면 예전과 완전히 같은 비행이다.
        //  - trace: 틱마다의 상태·결정을 여기 담는다(null이면 안 담는다).
        //  - flipTick: 그 틱에서만 봇의 결정을 뒤집는다(누르려 했으면 안 누르고, 아니면 누른다).
        //  - resumeTick/resumeState: 처음부터가 아니라 그 틱의 상태에서 이어 난다.
        //    비행은 결정론적이라(같은 상태 → 같은 결정 → 같은 이동) 0틱부터 다시 굴린 것과
        //    같은 결과인데, 되돌릴 자리가 늘 죽기 직전이라 앞부분을 다시 굴리는 값이 순전히 낭비다.
        //    <b>시뮬레이터를 하나 더 만들지 않는 것이 요점이다</b> — 두 개가 서로 어긋나면
        //    되돌리기 결과 전체가 조용히 무효가 된다.
        private static BotFlight FlyBot(Vector3 start, float finishX, in FlappyShape shape, int mapMask,
                                        GameFramework.Physics.ICollisionQuery inner,
                                        float minY, float maxY,
                                        LOP.MapTools.FreeSpaceProbe isFree,
                                        LOP.MapTools.ExactFreeSpaceProbe isFreeExact,
                                        List<FlightStep> trace = null,
                                        int flipTick = -1,
                                        int resumeTick = 0,
                                        BirdState resumeState = default,
                                        int phase = 0)
        {
            var query = new HitWatcher(inner);
            //  스폰은 이 비행의 첫 틱(=위상) 자리다 — 그 틱 자세에서 봐야 답이 하나로 정해진다.
            //  안 세우면 직전 비행이 남긴 아무 각도에서 재게 되어, 같은 스폰이 검사할 때마다
            //  "지형 안"이 됐다 안 됐다 한다.
            PoseWindmills(phase);
            //  출발점이 이미 지형 안이면 날려 봐야 뜻이 없다 — 그런데 그냥 날리면 "통과"가
            //  나온다. 비행이 쓰는 KinematicMover.Move는 전부 CapsuleCast인데, 유니티의 캡슐
            //  스윕은 *출발 자리에 이미 겹쳐 있는* 콜라이더를 보고하지 않기 때문이다. 그래서
            //  HitWatcher가 한 번도 안 켜진 채 새가 슬래브 안을 미끄러져 결승선에 닿는다.
            //  (실제 게임은 FlappyWorld가 매 틱 Depenetrate로 밀어내지만 이 검사기의 Step엔
            //  그게 없다.) 탐색(CleanRunSearch)에는 같은 이유로 같은 가드가 이미 있다.
            if (shape.OverlapsAt(start, mapMask))
            {
                return new BotFlight(false, false, start.x, 0, 0, start.x, start.y, 0, 0,
                                     spawnBlocked: true);
            }
            //  위상 = 출발을 몇 틱 늦춰 잡았나. 새의 틱을 거기서 시작시키면 풍차 자세도
            //  이동 커널도 봇의 눈도 전부 그 각도를 본다 — 자세가 틱만의 함수라서다.
            //  루프의 tick(아래)은 0부터 세는 <b>비행 안의 순번</b>이라 flipTick·limit의 뜻이
            //  위상과 무관하게 그대로 유지된다.
            var state = new BirdState { Position = new Vector3(start.x, start.y, 0f), Tick = phase };
            if (resumeTick > 0)
            {
                state = resumeState;
            }
            float lookahead = shape.ForwardSpeed * BotLookaheadSeconds;
            //  "이 열까지 남은 틱"은 스캔 거리(초) 자체에서 그대로 나온다 — 손으로 맞춘 상수를
            //  쓰면 어긋났을 때 BotPilot.Decide가 엉뚱한 틱 수로 굴러간다. 아치를 몇 틱 훑을지는
            //  넘기지 않는다 — 훑기는 세로 속도가 0이 되는 자리(정점)에서 스스로 멈춘다.
            int ticksToNear = Mathf.RoundToInt(BotLookaheadSeconds / TickSeconds);
            //  캐시는 격자 점에서 재므로(스폰 순서에 안 흔들리게), 표의 높이들도 격자 위에
            //  있어야 한다. 안 그러면 표 전체가 같은 방향으로 최대 반 칸 어긋난 자리에서
            //  측정된다 — minY는 맵 bounds에서 온 임의의 float이라, 그 어긋남이 맵마다
            //  다른 상수 편향이 된다(봇이 맵에 따라 겁쟁이가 되거나 덜 조심스러워진다).
            float bandBottom = Mathf.Round(minY / HeightGrid) * HeightGrid;
            //  칸 수는 minY가 아니라 bandBottom에서 센다 — 밴드 바닥이 반 칸 내려갔을 때도
            //  표가 maxY까지 덮어야 한다.
            int buckets = Mathf.CeilToInt((maxY - bandBottom) / HeightGrid) + 1;
            var world = new BotWorld(shape, mapMask, query, isFree, isFreeExact,
                                     bandBottom, buckets, lookahead, ticksToNear, finishX);
            float sameReach = CounterfactualGain(shape);
            float farthest = state.Position.x;
            int flaps = 0;
            int blindTicks = 0;
            //  진단 전용 세 카운터 — 판단에는 쓰지 않는다. 앞의 둘은 <b>기반 정책</b>이 못 간
            //  이유가 "누르려 했는데 아치가 안 들어갔다"인지 "애초에 누를 뜻이 없었다"인지를
            //  가르고, 셋째는 굴려 보기가 그 기반 정책을 실제로 몇 번이나 뒤집었는지를 센다.
            //  셋째가 0이면 전방탐색이 아무 일도 안 한 것이라, 결과가 안 변한 이유가 바로 읽힌다.
            int vetoedTicks = 0;
            int unwillingTicks = 0;
            int rolloutDeviations = 0;

            //  코스 길이보다 넉넉히 잡는다. 봇이 제자리에 갇히면 여기서 끝난다.
            int limit = Mathf.CeilToInt((finishX - start.x) / (shape.ForwardSpeed * TickSeconds)) + 600;
            for (int tick = resumeTick; tick < limit; tick++)
            {
                //  기반 정책이 먼저 답하고, 굴려 보기가 그 답을 그대로 쓸지 뒤집을지 정한다.
                //  굴려 보기는 바로 이 world의 Decide/Advance를 쓰므로 실제 비행과 같은 물리다.
                var decision = world.Decide(state);
                var choice = LOP.MapTools.BotRollout.Choose(world, state, decision,
                                                            RolloutHorizon, sameReach,
                                                            out var branches);
                //  되돌리기가 지정한 틱에서만 결정을 뒤집는다. 그 뒤부터는 원래 정책 그대로다 —
                //  "다르게 눌렀으면"이지 "다른 봇이었으면"이 아니다. 뒤집는 대상은 <b>실제로
                //  내린</b> 결정(굴려 보기의 결론)이다 — 기반 정책의 답이 아니다.
                bool flap = tick == flipTick ? choice.Flap == false : choice.Flap;
                trace?.Add(new FlightStep
                {
                    State = state, Flap = flap, Decision = decision, Branches = branches,
                });
                if (flap)
                {
                    flaps++;
                }
                //  진단 전용 집계 — 판단 자체는 건드리지 않는다. 겨냥할 틈을 못 찾은
                //  틱만 센다(BotPilot.Decide의 GapFound=false — "근거 없이 날갯짓" 신호).
                if (decision.GapFound == false)
                {
                    blindTicks++;
                }
                if (decision.CeilingBlocked)
                {
                    vetoedTicks++;
                }
                if (decision.WantsFlap == false)
                {
                    unwillingTicks++;
                }
                if (choice.Deviated)
                {
                    rolloutDeviations++;
                }

                state = Step(state, flap, shape, mapMask, query);
                if (state.Position.x > farthest)
                {
                    farthest = state.Position.x;
                }
                if (state.Stun > 0f)
                {
                    return new BotFlight(false, true, farthest, flaps, tick + 1,
                                         state.Position.x, state.Position.y, blindTicks, limit,
                                         hitColliderPath: PathOf(state.HitCollider),
                                         hitVerticalSpeed: state.HitVerticalSpeed,
                                         vetoedTicks: vetoedTicks, unwillingTicks: unwillingTicks,
                                         rolloutDeviations: rolloutDeviations);
                }
                //  ①(클린런)과 같은 질문이어야 한다 — 탐색은 발(x)이 마커 중심에 닿으면 골인으로
                //  본다(TryReadFinishX 참고, 몸 반지름만큼 더 엄격한 게 의도적인 보수). +radius로
                //  코를 기준 삼으면 그만큼 일찍 끝나 마지막 구간을 안 본다. 발 기준으로 맞춘다.
                if (state.Position.x >= finishX)
                {
                    return new BotFlight(true, false, farthest, flaps, tick + 1,
                                         state.Position.x, state.Position.y, blindTicks, limit,
                                         vetoedTicks: vetoedTicks, unwillingTicks: unwillingTicks,
                                         rolloutDeviations: rolloutDeviations);
                }
            }
            return new BotFlight(false, false, farthest, flaps, limit,
                                 state.Position.x, state.Position.y, blindTicks, limit,
                                 vetoedTicks: vetoedTicks, unwillingTicks: unwillingTicks,
                                 rolloutDeviations: rolloutDeviations);
        }

        //  ── 되돌리기 ────────────────────────────────────────────────────────
        //  죽기 직전 몇 틱을 되돌린다. 60틱 = 1.2초. 날갯짓 한 번의 아치가 17틱이니 서너 번의
        //  날갯짓 만큼을 되짚는 셈이다 — 그보다 짧으면 "이미 손쓸 수 없게 된 뒤"만 보게 된다.
        //
        //  <b>60인가 30인가 — 둘 다 실제 맵에서 재 보고 60을 골랐다.</b>
        //  값: 60틱이면 검사가 110초 → 264초(되돌리기 155초, 2.4배). 30틱이면 164초(되돌리기
        //  53초, 1.5배). 비용만 보면 30이 낫다.
        //  <b>그런데 30틱은 답을 뒤집는다.</b> PlayerSpawn_1과 _4는 살릴 수 있던 자리가 전부
        //  죽기 51~52틱 전에 있어서, 30틱 창에서는 "0곳"이 나온다 — 즉 리포트가 네 자리 중
        //  둘에 대해 <b>"지형이 막았다"</b>고 <b>틀린</b> 결론을 찍는다. 이 측정을 만든 이유가
        //  바로 그런 한쪽으로 기운 답을 없애는 것이므로, 2.4배 느려지는 값을 치르고 60을 쓴다.
        //  (줄이려면 창을 좁히지 말고 되돌리기 자체를 싸게 만들 것 — 예: 이득이 안 날 게
        //  확실한 뒤집기를 미리 걸러내기.)
        private const int CounterfactualTicks = 60;
        //  "더 갔다"의 기준. 몸 지름(반지름 0.45 × 2 = 0.9m)보다 더 가야 센다. 이보다 작은
        //  차이는 부동소수 잡음이거나 한 틱 어긋난 것이지 "살릴 수 있었다"가 아니다 —
        //  기준이 없으면 잡음이 발견으로 둔갑한다.
        private static float CounterfactualGain(in FlappyShape shape) => shape.Radius * 2f;

        //  "이어 날기가 처음부터 다시 나는 것과 정말 같은가"를 검사 한 번에 딱 한 번 실제로
        //  대조했는가. 이 지름길이 어긋나면 되돌리기 결과 전체가 조용히 무효가 되므로 —
        //  그게 바로 "시뮬레이터를 하나 더 만들지 말라"가 막으려는 사고다 — 믿지 않고 잰다.
        //  매번 재지 않는 이유는 값이 비싸서다(전 구간 비행 하나). Check()가 시작할 때 푼다.
        private static bool resumeShortcutVerified;

        /// <summary>죽기 직전으로 되돌아가 <b>그 틱에만</b> 반대로 눌러 보고, 더 갔는지 잰다.
        ///
        /// <para>이 측정이 양쪽으로 열려 있는 이유: 겨냥 규칙이 문제라면 되돌린 자리에서 더 가고,
        /// 지형이 정말 못 지나가는 것이라면 어느 틱에 무엇을 해도 더 못 간다. 두 가설이 서로 다른
        /// 숫자를 예측한다. (막힘:뜻없음 두 계수기는 두 가설에서 같은 답을 내므로 결론을 못 낸다.)</para></summary>
        private static LOP.MapTools.Counterfactual ProbeCounterfactual(
            Vector3 start, float finishX, in FlappyShape shape, int mapMask,
            GameFramework.Physics.ICollisionQuery query, float minY, float maxY,
            LOP.MapTools.FreeSpaceProbe isFree, LOP.MapTools.ExactFreeSpaceProbe isFreeExact,
            in BotFlight baseline, List<FlightStep> trace)
        {
            //  날린 적이 없거나(파묻힌 스폰) 기록이 없으면 되돌릴 것도 없다.
            if (baseline.Ticks <= 0 || trace == null || trace.Count == 0)
            {
                return default;
            }
            float threshold = CounterfactualGain(shape);
            int tried = 0, savable = 0, savableByFlap = 0;
            int earliestK = 0;
            float earliestGain = 0f;
            bool earliestForcedFlap = false;
            for (int k = 1; k <= CounterfactualTicks; k++)
            {
                int flipTick = baseline.Ticks - k;
                if (flipTick < 0 || flipTick >= trace.Count)
                {
                    break;
                }
                tried++;
                BotFlight alt = FlyBot(start, finishX, shape, mapMask, query, minY, maxY,
                                       isFree, isFreeExact,
                                       flipTick: flipTick,
                                       resumeTick: flipTick, resumeState: trace[flipTick].State);
                if (resumeShortcutVerified == false)
                {
                    resumeShortcutVerified = true;
                    //  같은 뒤집기를 0틱부터 통째로 다시 굴려 본다. 답이 다르면 이어 날기가
                    //  깨진 것이므로 되돌리기 숫자를 믿으면 안 된다 — 조용히 넘어가지 않는다.
                    BotFlight whole = FlyBot(start, finishX, shape, mapMask, query, minY, maxY,
                                             isFree, isFreeExact, flipTick: flipTick);
                    if (Mathf.Approximately(whole.FarthestX, alt.FarthestX) == false
                        || whole.Ticks != alt.Ticks)
                    {
                        Debug.LogError("[맵 검사] 되돌리기의 '이어 날기'가 처음부터 다시 난 것과 다르다 —"
                            + $" 이어: x={alt.FarthestX:F4}/{alt.Ticks}틱,"
                            + $" 처음부터: x={whole.FarthestX:F4}/{whole.Ticks}틱."
                            + " 되돌리기 숫자를 믿지 말 것.");
                    }
                    else
                    {
                        Debug.Log($"[맵 검사] 되돌리기 이어 날기 대조 통과 (x={alt.FarthestX:F4}, {alt.Ticks}틱)");
                    }
                }
                float gain = alt.FarthestX - baseline.FarthestX;
                if (gain <= threshold)
                {
                    continue;
                }
                savable++;
                //  원래 안 누르려던 자리를 누르게 만든 것인가(= 겨냥이 소심했다),
                //  아니면 누르려던 자리를 참게 만든 것인가(= 겨냥이 성급했다).
                bool forcedFlap = trace[flipTick].Flap == false;
                if (forcedFlap)
                {
                    savableByFlap++;
                }
                //  k가 커질수록 더 이른 자리다 — 오름차순으로 도니 마지막에 남는 것이 가장 이르다.
                earliestK = k;
                earliestGain = gain;
                earliestForcedFlap = forcedFlap;
            }
            return new LOP.MapTools.Counterfactual(
                measured: tried > 0, tried: tried, savable: savable, savableByFlap: savableByFlap,
                earliestTicksBeforeDeath: earliestK, earliestGain: earliestGain,
                earliestForcedFlap: earliestForcedFlap);
        }

        //  위상을 몇 틱 간격으로 훑을 것인가. <b>비용을 재서 2로 정했다.</b>
        //  전수(1틱 간격, 82회)로 한 번 돌려 봤더니 위상 훑기만 <b>27.2분</b>이고 검사 전체가
        //  <b>31.1분</b>이었다 — 아무도 안 돌리는 도구가 된다. 2틱 간격(41회)이면 훑기가 절반,
        //  검사 전체가 약 17분이라 돌릴 수 있다.
        //  <b>무엇을 잃나:</b> 통과 창이 1틱이면 두 번에 한 번만 보인다. 그래서 이 값을 쓰면
        //  리포트가 "성기게 훑었다"고 스스로 밝힌다(PlayabilityReport.Coverage).
        //  <b>이 맵에서는 잃은 것이 없었다</b> — 전수 82회에서 네 자리 모두 <b>0/82</b>라
        //  놓칠 통과 창 자체가 없었다(전수 리포트는 sdd 폴더에 남겨 뒀다).
        //  맵을 고쳐 통과 위상이 생기면 그때는 1로 되돌려 창 폭을 정확히 재야 한다.
        private const int PhaseSweepStride = 2;

        //  ① 진단 — 위상 훑기. 판정이 아니다(cleanRuns에 안 들어간다).
        //  묻는 것: "장애물이 도는데, 어느 위상에 도착해야 지나갈 수 있나?" 스폰마다 출발 틱을
        //  0…위상공간−1로 밀어 가며 <b>같은 봇·같은 자리·같은 규칙</b>으로 날린다 — 바뀌는 것은
        //  풍차 각도뿐이라, 결과 차이는 전부 위상 탓이라고 말할 수 있다.
        //  되돌리기·전수 탐색은 안 돌린다: 이 절이 묻는 것은 "몇 위상이 통과하나"지 "왜 죽었나"가
        //  아니고, 그 둘을 위상마다 돌리면 비용이 수십 배가 된다.
        private static List<LOP.MapTools.PhaseSweepRow> SweepPhases(
            List<(string Name, Vector3 Position)> spawns, float finishX, in FlappyShape shape,
            int mapMask, GameFramework.Physics.ICollisionQuery query, FreeSpaceGrid botGrid,
            int phaseSpace, int stride, out string cancelNote)
        {
            cancelNote = null;
            var rows = new List<LOP.MapTools.PhaseSweepRow>();
            //  안 도는 맵은 위상이 하나뿐이라 훑을 것이 없다 — 빈 절을 찍으면 "훑었는데 한
            //  위상뿐이었다"가 아니라 "여긴 위상이 중요하다"로 잘못 읽힌다.
            if (phaseSpace <= 1)
            {
                return rows;
            }
            if (stride < 1)
            {
                stride = 1;
            }
            int perSpawn = (phaseSpace + stride - 1) / stride;
            int total = spawns.Count * perSpawn;
            int done = 0;
            for (int i = 0; i < spawns.Count; i++)
            {
                var outcomes = new List<LOP.MapTools.PhaseOutcome>(perSpawn);
                var spawnWatch = System.Diagnostics.Stopwatch.StartNew();
                for (int phase = 0; phase < phaseSpace; phase += stride, done++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Flappy 맵 검사 (1/3 클린런)",
                            $"진단 — 위상 훑기 {spawns[i].Name} 위상 {phase}/{phaseSpace}",
                            done / (float)total))
                    {
                        //  훑다 만 자리는 <b>줄 자체를 안 남긴다</b> — 반쪽 표본으로 낸
                        //  "통과 0/37"이 전수 결과로 읽히면 맵을 엉뚱하게 고치게 된다.
                        cancelNote = $"진단 위상 훑기 — 스폰 {rows.Count}/{spawns.Count}자리만 훑음";
                        return rows;
                    }
                    BotFlight flight = FlyBot(spawns[i].Position, finishX, shape, mapMask, query,
                                              SearchMinY, SearchMaxY, botGrid.IsFree, botGrid.IsFreeExact,
                                              phase: phase);
                    outcomes.Add(new LOP.MapTools.PhaseOutcome(
                        phase, flight.Reached, flight.EndX, flight.SpawnBlocked));
                }
                spawnWatch.Stop();
                Debug.Log($"[맵 검사] 위상 훑기 {spawns[i].Name} {outcomes.Count}위상"
                        + $" — {spawnWatch.ElapsedMilliseconds}ms");
                rows.Add(new LOP.MapTools.PhaseSweepRow(
                    spawns[i].Name, phaseSpace, stride, TickSeconds, outcomes));
            }
            return rows;
        }

        //  훑는 높이 구간을 스폰 높이에서 유도할 때 위아래로 더 보는 여유. 상수로 박은 구간을
        //  쓰면 맵이 바뀔 때 조용히 엉뚱한 데를 훑는다.
        private const float HeightSweepMargin = 2f;
        private const float HeightSweepStep = 1f;
        //  아무리 스폰이 벌어져 있어도 이만큼 넘게는 안 날린다 — 진단 하나가 검사 전체보다
        //  오래 걸리면 아무도 안 돌린다. 넘치면 간격을 넓혀 줄 수를 맞춘다.
        private const int HeightSweepMaxRows = 40;

        //  ① 진단 — 스폰이 아닌 높이에서도 봇을 날려 본다. 판정이 아니라 진단이다: 결과는
        //  cleanRuns에 안 들어가고 리포트의 별도 절에만 찍힌다.
        //  묻는 것: "봇이 막히는 자리가 시작 높이에 따라 연속으로 움직이나?" 계단처럼 두세
        //  값으로만 갈리면 지형이 아니라 봇(또는 그 입력)이 정보를 잃고 있다는 뜻이다.
        //  x는 스폰의 x를 그대로 쓴다 — 높이 하나만 바꿔야 그 차이가 높이 탓이라 말할 수 있다.
        private static List<LOP.MapTools.HeightSweepRow> SweepStartHeights(
            List<(string Name, Vector3 Position)> spawns, float finishX, in FlappyShape shape,
            int mapMask, GameFramework.Physics.ICollisionQuery query, FreeSpaceGrid botGrid,
            System.Diagnostics.Stopwatch counterfactualWatch, List<GateFlight> gateFlights,
            out string cancelNote)
        {
            cancelNote = null;
            var rows = new List<LOP.MapTools.HeightSweepRow>();
            float low = spawns[0].Position.y;
            float high = spawns[0].Position.y;
            for (int i = 1; i < spawns.Count; i++)
            {
                low = Mathf.Min(low, spawns[i].Position.y);
                high = Mathf.Max(high, spawns[i].Position.y);
            }
            low -= HeightSweepMargin;
            high += HeightSweepMargin;
            float step = HeightSweepStep;
            int count = Mathf.FloorToInt((high - low) / step) + 1;
            if (count > HeightSweepMaxRows)
            {
                count = HeightSweepMaxRows;
                step = (high - low) / (count - 1);
            }
            float startX = spawns[0].Position.x;
            for (int i = 0; i < count; i++)
            {
                float y = low + i * step;
                if (EditorUtility.DisplayCancelableProgressBar("Flappy 맵 검사 (1/3 클린런)",
                        $"진단 — 시작 높이 훑기 y={y:F1}", i / (float)count))
                {
                    cancelNote = $"진단 높이 훑기 — {i}/{count}줄만 훑음";
                    break;
                }
                var start = new Vector3(startX, y, 0f);
                var trace = new List<FlightStep>();
                BotFlight flight = FlyBot(start, finishX, shape, mapMask, query,
                                          SearchMinY, SearchMaxY, botGrid.IsFree, botGrid.IsFreeExact,
                                          trace: trace);
                RecordGateFlight(gateFlights, $"시작 y={y:F1}", trace, flight);
                //  훑기 줄에도 되돌리기를 건다 — 스폰은 넷뿐이라 "겨냥이냐 지형이냐"의 진짜
                //  표본은 이쪽이다. 다만 표에는 요약 한 숫자만 붙인다(AppendHeightSweep 참고).
                var counterfactual = default(LOP.MapTools.Counterfactual);
                if (flight.Reached == false && flight.SpawnBlocked == false)
                {
                    counterfactualWatch.Start();
                    counterfactual = ProbeCounterfactual(
                        start, finishX, shape, mapMask, query, SearchMinY, SearchMaxY,
                        botGrid.IsFree, botGrid.IsFreeExact, flight, trace);
                    counterfactualWatch.Stop();
                }
                rows.Add(new LOP.MapTools.HeightSweepRow(
                    y, flight.Reached, flight.SpawnBlocked,
                    new LOP.MapTools.BotDiagnostics(
                        flight.EndX, flight.EndY, flight.Touched, flight.Ticks, flight.BlindTicks,
                        flight.FarthestX, flight.TickLimit,
                        flight.HitColliderPath, flight.HitVerticalSpeed,
                        flight.VetoedTicks, flight.UnwillingTicks, counterfactual,
                        flight.RolloutDeviations)));
            }
            return rows;
        }

        //  지형 안이면 새가 있을 수 없고, 지형에서 멀면 낄 일이 없다. 그 사이만 본다.
        private static bool IsContactPoint(float x, float y, in FlappyShape shape, int mapMask)
        {
            var p = new Vector3(x, y, 0f);
            Vector3 lower = shape.Lower(p);
            Vector3 upper = shape.Upper(p);
            if (Physics.CheckCapsule(lower, upper, shape.Radius, mapMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            return Physics.CapsuleCast(lower, upper, shape.Radius, Vector3.right, out _,
                                       ContactDistance, mapMask, QueryTriggerInteraction.Ignore);
        }

        //  FlappyMoveSystem과 같은 순서로 굴린다: 중력 → 종단속도 자르기 → 전진은 상수.
        //  날갯짓은 넣지 않는다 — 사람이 아무것도 안 눌러도 빠져나올 수 있어야 한다.
        private static bool Escapes(Vector3 start, in FlappyShape shape, int mapMask,
                                    GameFramework.Physics.ICollisionQuery query)
        {
            Vector3 position = start;
            var velocity = new Vector3(shape.ForwardSpeed, 0f, 0f);
            for (int tick = 0; tick < SimulationTicks; tick++)
            {
                //  Step과 같은 자리에서 날개를 세운다 — 이 함수는 Step을 안 거치고 커널을 직접 부른다.
                PoseWindmills(tick);
                velocity.y -= shape.Gravity * TickSeconds;
                if (velocity.y < -shape.MaxFallSpeed)
                {
                    velocity.y = -shape.MaxFallSpeed;
                }
                velocity.x = shape.ForwardSpeed;

                var result = KinematicMover.Move(new KinematicMoveInput(
                    position, velocity, shape.Radius, shape.Height, TickSeconds, mapMask, stepOffset: 0f, groundProbe: 0f), query);
                position = result.position;
                velocity = result.velocity;
            }
            //  ②는 이 굴려 보기와 정지 접촉 검사(IsContactPoint)를 번갈아 부른다. 날개를 굴린
            //  자세 그대로 두고 나가면 다음 접촉 검사가 "직전 자리가 몇 틱을 굴렸는가"에 따라
            //  다른 답을 낸다 — 스캔 순서가 결과에 새어 든다. 틱 0 자세로 돌려놓고 나간다.
            RestWindmills();
            return position.x - start.x >= EscapeDistance;
        }

        //  ②가 기준으로 삼는 자세 = 틱 0. 게임의 실제 위상과는 다르지만(리포트의 주의 참고),
        //  적어도 ② 안에서는 모든 측정이 같은 자세 위에 선다.
        private static void RestWindmills() => PoseWindmills(0);

        /// <summary>새의 한 틱 상태 — 자리, 세로 속도, 스턴·무적 남은 시간.</summary>
        private struct BirdState
        {
            public Vector3 Position;
            /// <summary>몇 번째 틱을 굴릴 차례인가. 풍차 자세가 틱의 함수라 상태에 들어 있어야
            /// 한다 — 여기 두면 굴려 보기·되돌리기·재생이 따로 틱을 세지 않아도 저절로 맞는다
            /// (넷 다 이 구조체를 그대로 들고 다닌다).</summary>
            public long Tick;
            public float VerticalSpeed;
            public float Stun;
            public float Invuln;
            /// <summary>새의 기울기(도) — 게임처럼 세로 속도를 따라가고, 머리 판정 원이 그만큼 돈다.</summary>
            public float Tilt;
            /// <summary>진단 전용 — 멈춰 세운 접촉 <b>직전</b>의 세로 속도. 이동 뒤 값
            /// (<see cref="VerticalSpeed"/>)은 벽에 지워져 부호가 사라진다.</summary>
            public float HitVerticalSpeed;
            /// <summary>진단 전용 — 멈춰 세운 콜라이더.</summary>
            public Collider HitCollider;
        }

        //  게임 한 틱 그대로 굴린다(FlappyWorld.Mutation): 스턴 시간 감소 → 스턴이면 멈춤,
        //  아니면 중력·플랩·고정 전진 → 맵에 막히며 이동 → 닿았으면 스턴 진입.
        //  새끼리 몸싸움은 넣지 않는다 — 혼자 낀 자리를 찾는 검사다.
        private static BirdState Step(BirdState state, bool flap, in FlappyShape shape, int mapMask,
                                      HitWatcher query)
        {
            const float Epsilon = 1e-5f;
            //  이 틱을 굴리기 전에 날개를 세운다 — FlappyWorld.Mutation의 맨 줄과 같은 순서다.
            //  움직인 뒤에 세우면 이번 틱의 sweep이 한 틱 낡은 자세를 본다.
            PoseWindmills(state.Tick);
            if (state.Stun > 0f)
            {
                state.Stun -= TickSeconds;
                if (state.Stun <= Epsilon)
                {
                    state.Stun = 0f;
                    state.Invuln = shape.InvulnTime;
                }
            }
            else if (state.Invuln > 0f)
            {
                state.Invuln -= TickSeconds;
                if (state.Invuln <= Epsilon)
                {
                    state.Invuln = 0f;
                }
            }

            //  움직이는 장애물이 쳐서 들어오면 기절 — FlappyWorld.Mutation과 같은 자리·같은 판정.
            //  꺼진 문지기는 질의에 안 잡히므로 따로 가리지 않는다.
            if (moversLive && state.Stun <= 0f && state.Invuln <= 0f
                //  누운 길이 0 — 누운 몸이면 Run 첫머리(CheckBailout.UnsupportedBody)에서 이미 멈췄다.
                && LOP.FlappyMoverOverlap.StruckBy(state.Position, shape.Radius, shape.Height, mapMask, 0f, Tilted(shape, state.Tilt)))
            {
                state.Stun = shape.StunTime;
                state.HitVerticalSpeed = state.VerticalSpeed;
                state.HitCollider = null;
            }

            Vector3 velocity;
            if (state.Stun > 0f)
            {
                velocity = Vector3.zero;   // 스턴 중엔 전진도 없다
            }
            else
            {
                //  전수 탐색(CleanRunSearch)이 쓰는 것과 <b>같은 코드</b>다 — 중력(또는 기류)을
                //  적용하고, 종단속도로 자르고, 날갯짓이면 그때까지의 세로 속도를 덮어쓴다. 같은
                //  규칙을 양쪽에 따로 적어 두면 한쪽만 고쳐졌을 때 탐색이 찾은 경로가 여기서 깨진다.
                //  기류는 게임(FlappyMoveSystem)처럼 <b>움직이기 전</b> 자리에서 묻는다.
                float vy = LOP.MapTools.FlappyTickMath.NextVerticalSpeed(
                    state.VerticalSpeed, flap, Airflow.Sample(state.Position.x, state.Position.y),
                    shape.FlapImpulse, shape.Gravity, shape.MaxFallSpeed, TickSeconds,
                    shape.AirflowUpAccel, shape.AirflowRiseCap, shape.ShaftGravityMult);
                velocity = new Vector3(shape.ForwardSpeed, vy, 0f);
            }

            //  기울기 — FlappyWorld.Mutation처럼 속도가 정해진 뒤, 이동 앞이다. 기절이면 속도 0이라 펴진다.
            state.Tilt = LOP.FlappyTilt.Step(state.Tilt,
                LOP.FlappyTilt.Target(velocity.y, shape.FlapImpulse, shape.MaxFallSpeed), TickSeconds);
            AimHead(shape, state.Tilt);

            query.Reset();
            var result = KinematicMover.Move(new KinematicMoveInput(
                state.Position, velocity, shape.Radius, shape.Height, TickSeconds, mapMask, stepOffset: 0f, groundProbe: 0f), query);

            state.Position = result.position;
            state.VerticalSpeed = result.velocity.y;
            if (query.SawHit && state.Stun <= 0f && state.Invuln <= 0f)
            {
                state.Stun = shape.StunTime;
                //  진단 전용 — 판단에는 안 쓴다. 넣어 준 세로 속도(velocity.y)를 남기는 것이
                //  핵심이다: 이동 뒤 result.velocity.y는 벽 방향 성분이 지워져 부호가 없다.
                state.HitVerticalSpeed = velocity.y;
                state.HitCollider = query.FirstHit;
            }
            state.Tick++;
            return state;
        }

        //  날갯짓을 마음대로 넣어도 못 빠져나오는가. 매 틱 "누른다/안 누른다" 두 갈래를 넓이
        //  우선으로 펼친다 — 한 갈래라도 앞으로 빠져나가면 낌이 아니다.
        //  먼저 정해진 몇 가지(계속 누르기 등)를 싸게 시험하고, 그것들이 다 막힐 때만 펼친다.
        private static bool EscapesWithFlap(Vector3 start, in FlappyShape shape, int mapMask,
                                            GameFramework.Physics.ICollisionQuery inner)
        {
            var query = new HitWatcher(inner);
            //  계속 누르기 / 안 누르기 / 두 틱에 한 번 / 네 틱에 한 번. 정상적인 벽은 여기서 끝난다.
            int[] periods = { 1, 0, 2, 4 };
            try
            {
                for (int i = 0; i < periods.Length; i++)
                {
                    if (EscapesWithPeriod(start, periods[i], shape, mapMask, query))
                    {
                        return true;
                    }
                }
                return EscapesBySearch(start, shape, mapMask, query);
            }
            finally
            {
                RestWindmills();   // Escapes와 같은 이유 — 다음 측정에 자세를 흘리지 않는다
            }
        }

        private static bool EscapesWithPeriod(Vector3 start, int period, in FlappyShape shape, int mapMask,
                                              HitWatcher query)
        {
            var state = new BirdState { Position = start };
            for (int tick = 0; tick < FlapSearchTicks; tick++)
            {
                state = Step(state, period > 0 && tick % period == 0, shape, mapMask, query);
                if (state.Position.x - start.x >= FlapEscapeDistance)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool EscapesBySearch(Vector3 start, in FlappyShape shape, int mapMask, HitWatcher query)
        {
            var seen = new HashSet<long>();
            var frontier = new Queue<(BirdState State, int Depth)>();
            frontier.Enqueue((new BirdState { Position = start }, 0));
            int expanded = 0;
            while (frontier.Count > 0)
            {
                var (state, depth) = frontier.Dequeue();
                if (depth >= FlapSearchTicks)
                {
                    continue;
                }
                if (++expanded > MaxSearchStates)
                {
                    return true;   // 이만큼 퍼졌으면 좁은 주머니가 아니다
                }
                for (int i = 0; i < 2; i++)
                {
                    var next = Step(state, i == 0, shape, mapMask, query);
                    if (next.Position.x - start.x >= FlapEscapeDistance)
                    {
                        return true;
                    }
                    if (seen.Add(StateKey(next, start)))
                    {
                        frontier.Enqueue((next, depth + 1));
                    }
                }
            }
            return false;
        }

        private static long StateKey(in BirdState state, Vector3 start)
        {
            long x = Mathf.RoundToInt((state.Position.x - start.x) / StateGrid);
            long y = Mathf.RoundToInt((state.Position.y - start.y) / StateGrid);
            long vy = Mathf.RoundToInt(state.VerticalSpeed / StateSpeedGrid);
            long stun = Mathf.RoundToInt(state.Stun / TickSeconds);
            long invuln = Mathf.RoundToInt(state.Invuln / TickSeconds);
            return (((((x & 0xFFFF) << 16 | (y & 0xFFFF)) << 12) | (vy & 0xFFF)) << 12
                   | (stun & 0x3F) << 6 | (invuln & 0x3F));
        }

        /// <summary>sweep 도중 한 번이라도 닿았는지만 기록한다(FlappyWorld의 HitTrackingQuery와 같은 역할).</summary>
        private static LOP.FlappyTwoCircleQuery headQuery;
        private static GameFramework.Physics.ICollisionQuery headInner;

        private static LOP.FlappyHead Tilted(in FlappyShape shape, float tilt)
            => shape.Head.Exists ? shape.Head.Tilted(tilt) : shape.Head;

        //  모든 비행이 함께 쓰는 두 원 질의의 머리를 이 기울기로 세운다.
        private static void AimHead(in FlappyShape shape, float tilt)
        {
            if (headQuery != null && shape.Head.Exists)
            {
                headQuery.Reset(headInner, shape.Head.Tilted(tilt));
            }
        }

        private sealed class HitWatcher : GameFramework.Physics.ICollisionQuery
        {
            private readonly GameFramework.Physics.ICollisionQuery _inner;
            public bool SawHit { get; private set; }
            /// <summary>이 틱에 처음 닿은 콜라이더. 한 틱에 여러 번 쓸리면(미끄러짐) 뒤엣것이
            /// 아니라 <b>처음</b> 것을 남긴다 — 새를 멈춰 세운 것이 그 첫 접촉이기 때문이다.
            /// 공유 커널(KinematicMover)은 이 값을 안 돌려주므로 호스트인 이 검사기가 포트
            /// 구현(여기)에서 받아 둔다 — 커널은 건드리지 않는다.</summary>
            public Collider FirstHit { get; private set; }

            public HitWatcher(GameFramework.Physics.ICollisionQuery inner) => _inner = inner;

            public void Reset()
            {
                SawHit = false;
                FirstHit = null;
            }

            public GameFramework.Physics.CollisionHit CapsuleCast(Vector3 point1, Vector3 point2, float radius,
                Vector3 direction, float distance, int layerMask)
            {
                var hit = _inner.CapsuleCast(point1, point2, radius, direction, distance, layerMask);
                if (hit.HasHit)
                {
                    SawHit = true;
                    if (FirstHit == null)
                    {
                        FirstHit = hit.Collider;
                    }
                }
                return hit;
            }

            public GameFramework.Physics.CollisionHit Raycast(Vector3 origin, Vector3 direction,
                float distance, int layerMask)
                => _inner.Raycast(origin, direction, distance, layerMask);

            public GameFramework.Physics.CollisionHit[] OverlapSphere(Vector3 center, float radius, int layerMask)
                => _inner.OverlapSphere(center, radius, layerMask);
        }

        //  표면을 훑는 격자. 낌 스캔의 격자(0.2m)보다 촘촘히 본다 — 격자에 안 걸리는 자리를
        //  찾는 것이 이 훑기의 목적이라, 같은 간격으로 보면 아무것도 더 못 찾는다.
        private const float ShapeScanStep = 0.1f;
        //  표면을 찾으려고 쏘는 레이의 길이. 격자 한 칸보다 조금 길게 잡아 사이가 비지 않게 한다.
        private const float ShapeRayLength = 0.15f;
        //  덮개에 눌려 낀 새는 머리가 덮개에 붙고 발은 몸높이(shape.Height)만큼 아래에 있다 —
        //  거기서 이만큼만 더 내려 여유를 둔다(정확히 표면에 붙이면 겹침 판정이 흔들린다).
        private const float ShapeSeedClearance = 0.05f;
        //  ~6,300열마다 매번 진행바를 그리면 그리기 자체가 느려진다 — 이 열 수마다만 그린다.
        private const int ShapeScanProgressStride = 50;

        //  콜라이더 종류를 가리지 않고 표면 법선을 모은다 — 지금은 BoxCollider뿐이지만 메시가
        //  와도 같은 코드가 돈다. 규칙에 걸린 자리를 낌 스캔의 씨앗으로 낸다(확정하지 않는다).
        //  cancelNotes: 취소되면 "형상 훑기 — 몇/몇열만" 문구를 여기에 얹는다(1·2단계와 같은 방식).
        private static List<(float X, float Y)> ShapeSeeds(in Bounds bounds, in FlappyShape shape,
                                                           int mapMask, List<string> cancelNotes,
                                                           out int sampleCount, out int suspectCount)
        {
            var seeds = new List<(float, float)>();
            var directions = new[] { Vector3.up, Vector3.down, Vector3.right, Vector3.left };
            var rules = LOP.MapTools.TrapShapeRules.Default;
            sampleCount = 0;
            suspectCount = 0;

            int columns = Mathf.Max(1, Mathf.CeilToInt((bounds.max.x - bounds.min.x) / ShapeScanStep));
            int column = 0;
            for (float x = bounds.min.x; x <= bounds.max.x; x += ShapeScanStep, column++)
            {
                if (column % ShapeScanProgressStride == 0
                    && EditorUtility.DisplayCancelableProgressBar(
                        "Flappy 맵 검사 (2/3 낌 지점 · 지형 모양 훑기)",
                        $"x = {x:F0} / {bounds.max.x:F0} · 의심 {suspectCount}곳",
                        column / (float)columns))
                {
                    Debug.LogWarning("[맵 스캔] 취소됨 — 형상 훑기 결과가 불완전하다.");
                    cancelNotes.Add($"형상 훑기 — 열 {column}/{columns}개만 스캔됨");
                    break;
                }
                for (float y = bounds.min.y; y <= bounds.max.y; y += ShapeScanStep)
                {
                    var origin = new Vector3(x, y, 0f);
                    for (int d = 0; d < directions.Length; d++)
                    {
                        if (Physics.Raycast(origin, directions[d], out RaycastHit hit, ShapeRayLength,
                                            mapMask, QueryTriggerInteraction.Ignore) == false)
                        {
                            continue;
                        }
                        sampleCount++;
                        var sample = new LOP.MapTools.SurfaceSample(hit.point, hit.normal);
                        for (int r = 0; r < rules.Count; r++)
                        {
                            if (rules[r].IsSuspect(sample) == false)
                            {
                                continue;
                            }
                            suspectCount++;
                            //  덮개에 눌려 낀 새의 자리 — 머리는 덮개 바로 아래, 발은 몸높이만큼
                            //  더 아래(x는 부딪힌 지점 그대로, 법선 방향으로는 밀지 않는다).
                            float seedY = hit.point.y - shape.Top - ShapeSeedClearance;
                            seeds.Add((hit.point.x, seedY));
                            break;
                        }
                    }
                }
            }
            return seeds;
        }

        //  이미 잡힌 후보 옆에 또 씨앗을 뿌리면 같은 주머니를 여러 번 굴리게 된다.
        private static bool AlreadyNear(List<(float X, float Y)> taken, (float X, float Y) seed, float within)
        {
            for (int i = 0; i < taken.Count; i++)
            {
                if (Mathf.Abs(taken[i].X - seed.X) <= within && Mathf.Abs(taken[i].Y - seed.Y) <= within)
                {
                    return true;
                }
            }
            return false;
        }

        //  ② 기존 낌 스캔 — 판정 로직(IsContactPoint/Escapes/EscapesWithFlap 등)은 그대로다.
        //  진행률 문구만 (2/3 낌 지점)으로 바꾸고, Debug.Log 대신 문자열을 돌려준다.
        //  ClearProgressBar는 Check()의 바깥 finally가 맡는다 — 여기선 안 건다.
        //  cancelNotes: 두 단계 중 취소된 게 있으면 "몇 단계에서 몇/몇개만" 문구가 담긴다(둘 다
        //  취소될 수도 있어 리스트다) — 콘솔 경고와 별개로, report 문자열에 실어 보내기 위해서다.
        private static string ScanTraps(in FlappyShape shape, in Bounds bounds, int mapMask,
                                        GameFramework.Physics.ICollisionQuery query,
                                        out List<string> cancelNotes)
        {
            //  ①이 날개를 마지막으로 굴린 자세 그대로 시작하지 않는다 — ② 전체의 기준 자세를
            //  틱 0으로 못박는다(아래 Escapes/EscapesWithFlap이 끝날 때마다 여기로 돌아온다).
            RestWindmills();
            var candidates = new List<(float X, float Y)>();
            var stuck = new List<(float X, float Y)>();
            int contacts = 0;
            cancelNotes = new List<string>();
            bool stage1Cancelled = false;

            int columns = Mathf.Max(1, Mathf.CeilToInt((bounds.max.x - bounds.min.x) / GridStep));
            int column = 0;
            for (float x = bounds.min.x; x <= bounds.max.x; x += GridStep, column++)
            {
                if (EditorUtility.DisplayCancelableProgressBar(
                        "Flappy 맵 검사 (2/3 낌 지점 · 아무 입력 없이)",
                        $"x = {x:F0} / {bounds.max.x:F0} · 후보 {candidates.Count}곳",
                        column / (float)columns))
                {
                    Debug.LogWarning("[맵 스캔] 취소됨 — 결과가 불완전하다.");
                    cancelNotes.Add($"1단계(무입력) — 열 {column}/{columns}개만 스캔됨");
                    stage1Cancelled = true;
                    break;
                }
                for (float y = bounds.min.y; y <= bounds.max.y; y += GridStep)
                {
                    if (IsContactPoint(x, y, shape, mapMask) == false)
                    {
                        continue;
                    }
                    contacts++;
                    if (Escapes(new Vector3(x, y, 0f), shape, mapMask, query) == false)
                    {
                        candidates.Add((x, y));
                    }
                }
            }

            //  격자에 안 걸린 자리를 형상으로 찾아 씨앗에 더한다. 판정은 아래 2단계가 그대로 한다 —
            //  여기서 하는 일은 "어디서부터 굴려 볼까"를 늘리는 것뿐이다.
            //  1단계가 이미 취소됐으면 훑지 않는다 — 취소한 사람을 가장 오래 걸리는 단계로
            //  또 밀어 넣을 이유가 없다.
            int shapeSamples = 0, shapeSuspects = 0;
            int shapeDuplicates = 0, shapeOutOfBand = 0, shapeInsideGeometry = 0, shapeEscaped = 0, shapeAdded = 0;
            if (stage1Cancelled == false)
            {
                var shapeSeeds = ShapeSeeds(bounds, shape, mapMask, cancelNotes,
                                            out shapeSamples, out shapeSuspects);
                for (int i = 0; i < shapeSeeds.Count; i++)
                {
                    if (AlreadyNear(candidates, shapeSeeds[i], GridStep))
                    {
                        shapeDuplicates++;
                        continue;
                    }
                    //  -shape.Height만큼 내린 자리라 탐색 대역(맵 바닥 슬래브 등) 밖으로 나갈 수
                    //  있다 — 대역 밖은 애초에 새가 다닐 자리가 아니다.
                    if (shapeSeeds[i].Y < bounds.min.y || shapeSeeds[i].Y > bounds.max.y)
                    {
                        shapeOutOfBand++;
                        continue;
                    }
                    var seedPoint = new Vector3(shapeSeeds[i].X, shapeSeeds[i].Y, 0f);
                    //  IsContactPoint의 첫 관문과 같은 기준 — 지형 안이면 새가 있을 수 없는
                    //  자리라 여기서 Escapes를 부르는 것 자체가 무의미하다(얼거나 뚫고 나간다).
                    if (shape.OverlapsAt(seedPoint, mapMask))
                    {
                        shapeInsideGeometry++;
                        continue;
                    }
                    if (Escapes(seedPoint, shape, mapMask, query))
                    {
                        shapeEscaped++;
                        continue;   // 무입력으로 빠져나가면 후보가 아니다 — 격자 씨앗과 같은 기준이다
                    }
                    candidates.Add(shapeSeeds[i]);
                    shapeAdded++;
                }
            }

            //  2단계 — 눌러서 넘을 수 있는 벽을 걸러낸다. 여기까지 온 자리만 진짜 낌이다.
            for (int i = 0; i < candidates.Count; i++)
            {
                if (EditorUtility.DisplayCancelableProgressBar(
                        "Flappy 맵 검사 (2/3 낌 지점 · 날갯짓을 넣어)",
                        $"{i + 1} / {candidates.Count} · 지금까지 {stuck.Count}곳",
                        i / (float)candidates.Count))
                {
                    Debug.LogWarning("[맵 스캔] 취소됨 — 결과가 불완전하다.");
                    cancelNotes.Add($"2단계(날갯짓) — 후보 {i}/{candidates.Count}개만 검사됨");
                    break;
                }
                var point = new Vector3(candidates[i].X, candidates[i].Y, 0f);
                if (EscapesWithFlap(point, shape, mapMask, query) == false)
                {
                    stuck.Add(candidates[i]);
                }
            }

            var regions = TrapClustering.Cluster(stuck, ClusterDistance);
            return BuildTrapSection(shape, contacts, candidates.Count, stuck.Count, regions, mapMask, cancelNotes,
                                    shapeSamples, shapeSuspects, shapeDuplicates, shapeOutOfBand,
                                    shapeInsideGeometry, shapeEscaped, shapeAdded);
        }

        //  ② 절만 만든다 — 코스 범위·물리·탐색 y대역은 PlayabilityReport의 머리말이 이미 찍으므로 뺐다.
        private static string BuildTrapSection(in FlappyShape shape, int contacts,
                                               int candidateCount, int stuckCount,
                                               List<TrapRegion> regions, int mapMask,
                                               List<string> cancelNotes,
                                               int shapeSamples, int shapeSuspects,
                                               int shapeDuplicates, int shapeOutOfBand,
                                               int shapeInsideGeometry, int shapeEscaped, int shapeAdded)
        {
            var text = new StringBuilder();
            //  취소됐으면 절 맨 위, 요약 줄보다도 먼저 찍는다 — 스킴하는 사람이 숫자부터 보고
            //  넘어가기 전에 "이건 불완전하다"가 먼저 눈에 들어와야 한다.
            if (cancelNotes.Count > 0)
            {
                text.AppendLine($"  ⚠️ 취소됨 — {string.Join(" / ", cancelNotes)} (아래 수치는 불완전)");
            }
            text.AppendLine($"낌 지점 스캔: 구역 {regions.Count}개"
                          + $" (낌점 {stuckCount} / 무입력 후보 {candidateCount} / 지형에 닿는 자리 {contacts})"
                          + (cancelNotes.Count > 0 ? "  ⚠️ 취소됨" : ""));
            //  shapeSamples는 "표면 몇 곳"이 아니라 레이가 맞은 횟수다 — 0.1m 간격에 레이 4개라
            //  같은 표면 1m에도 여러 번 잡힌다. 규칙에 걸린 뒤 갈리는 다섯 갈래를 다 보여줘야
            //  "규칙이 아무것도 못 잡는 것"과 "잡았는데 전부 버려진 것"을 구분할 수 있다.
            text.AppendLine($"  형상 훑기: 레이 히트 {shapeSamples}회 중 {shapeSuspects}곳이 규칙에 걸림"
                          + $" — 중복 {shapeDuplicates} / 대역밖 {shapeOutOfBand}"
                          + $" / 지형안 {shapeInsideGeometry} / 무입력탈출 {shapeEscaped}"
                          + $" / 씨앗 {shapeAdded}곳");
            //  R16 — y대역(탐색 상/하한) 안내는 PlayabilityReport 머리말로 옮겼다 — ①(클린런)도
            //  같은 대역을 쓰는데 ②의 절에만 있으면 ①만 읽는 사람이 못 본다.
            text.AppendLine($"  1단계: 무입력 {SimulationTicks * TickSeconds:F1}초에 {EscapeDistance:F0}m 미만"
                          + $" → 2단계: 날갯짓을 어떻게 넣어도 {FlapSearchTicks * TickSeconds:F1}초에"
                          + $" {FlapEscapeDistance:F0}m 미만이면 낌");
            if (regions.Count == 0)
            {
                text.AppendLine("  낀 자리 없음.");
                return text.ToString();
            }

            for (int i = 0; i < regions.Count; i++)
            {
                var region = regions[i];
                text.Append($"  {i + 1}. x[{region.MinX:F1}~{region.MaxX:F1}] y[{region.MinY:F1}~{region.MaxY:F1}] :: ");
                text.AppendLine(string.Join(" ", NamesAround(region, mapMask)));
            }
            text.AppendLine("  (콘솔 내용은 클립보드에도 복사했다. 틈이 새 지름보다 넓거나 아예 막히게 고치면 된다.)");
            return text.ToString();
        }

        //  고칠 사람이 찾아갈 수 있도록 그 자리의 오브젝트 이름을 붙인다.
        private static IEnumerable<string> NamesAround(in TrapRegion region, int mapMask)
        {
            var center = new Vector3((region.MinX + region.MaxX) * 0.5f, (region.MinY + region.MaxY) * 0.5f, 0f);
            var names = new SortedSet<string>();
            foreach (var collider in Physics.OverlapSphere(center, 3f, mapMask, QueryTriggerInteraction.Ignore))
            {
                var parent = collider.transform.parent;
                names.Add(parent != null ? parent.name + "/" + collider.name : collider.name);
            }
            return names;
        }
    }
}
