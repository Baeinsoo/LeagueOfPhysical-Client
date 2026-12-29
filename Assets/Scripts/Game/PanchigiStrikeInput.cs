using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using VContainer;

namespace LOP
{
    /// <summary>
    /// 판치기 조준·타격(클라). 판 위 한 점을 누르고, 끌고, 뗀다 — 끈 방향이 수평 힘이고
    /// 누른 시간이 수직 힘이다. 예측은 하지 않는다(판치기는 서버가 굴린 물리를 보기만 한다).
    /// 누른 세기는 <see cref="Charge"/>로 내보내 화면의 세기 막대가 읽어 간다.
    /// </summary>
    public class PanchigiStrikeInput : MonoBehaviour
    {
        [SerializeField] private Camera aimCamera;

        [Inject] private IPlayerContext playerContext;   // session 전송용
        [Inject] private IGameDataStore gameDataStore;   // "내가 누구인가" — 몸이 없어도 답이 있어야 한다
        [Inject] private LOP.MasterData.LOPMasterData masterData;
        [Inject] private PanchigiStateStore stateStore;
        [Inject] private GameFramework.Runner.IRunner runner;
        [Inject] private GameFramework.World.IWorld world;

        //  판만 맞힌다 — 동전을 눌러도 "판의 그 자리를 쳤다"로 읽어야 조작이 자연스럽다.
        //  그래서 판에 전용 레이어를 준다. Default를 쓰면 레이가 동전에도 맞아, 판 끝에 걸친
        //  동전을 짚었을 때 "판을 못 맞혔다"가 되어 치기가 통째로 거절된다.
        //  static 필드 초기화자에서 LayerMask.GetMask를 부르면 Unity가 예외를 던진다
        //  (MonoBehaviour 생성자/필드 초기화자에서 금지) — Awake에서 인스턴스 필드로 채운다.
        private int BoardLayerMask;

        //  마우스는 손가락이 하나뿐이다. 터치 id와 겹치지 않는 값을 준다.
        private const int MouseTouchId = -1;

        private PanchigiContactCollector collector;

        //  ViewModel이 매 프레임 읽어 간다. Time.time을 순수 C# 쪽으로 넘기지 않으려고
        //  여기서 재 둔다.
        private float charge;

        /// <summary>지금 얼마나 눌렀나 — 0~1. 아무도 안 누르고 있으면 0.</summary>
        public float Charge => charge;

        //  매 프레임 씬을 뒤지지 않으려고 잡아 둔다. 판은 한 판에 하나뿐이고 안 바뀐다.
        private PanchigiBoard board;

        /// <summary>
        /// 판이 화면에서 차지하는 네모. 게이지를 <b>판 옆</b>에 붙이는 데 쓴다 — 화면 가장자리에
        /// 붙이면 폰이 길수록 판에서 멀어져 곁눈질로 안 읽힌다. 화면 비율이 달라져도 판을 따라간다.
        /// </summary>
        public bool TryGetBoardScreenRect(out Rect rect)
        {
            rect = default;
            if (aimCamera == null)
            {
                return false;
            }
            if (board == null)
            {
                board = FindFirstObjectByType<PanchigiBoard>();
                if (board == null)
                {
                    return false;
                }
            }

            Bounds bounds = board.Bounds;
            //  판이 기울어 보이므로 어느 한 모서리가 아니라 여덟 꼭짓점을 다 투영해 감싸는 네모를 낸다.
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 p = aimCamera.WorldToScreenPoint(corner);
                if (p.z <= 0f)
                {
                    return false;   // 카메라 뒤 — 이 프레임은 자리를 못 정한다
                }
                if (p.x < minX) { minX = p.x; }
                if (p.x > maxX) { maxX = p.x; }
                if (p.y < minY) { minY = p.y; }
                if (p.y > maxY) { maxY = p.y; }
            }

            rect = Rect.MinMaxRect(minX, minY, maxX, maxY);
            return true;
        }

        private void Awake()
        {
            BoardLayerMask = LayerMask.GetMask("Board");
            if (aimCamera == null)
            {
                aimCamera = Camera.main;
            }
        }

        private void OnDisable()
        {
            //  조준 중에 꺼지면 다음 켜질 때 절반쯤 조준된 상태로 시작한다 — 꺼질 때
            //  확실히 리셋한다.
            collector?.Clear();
        }

        private void Update()
        {
            var config = masterData.Tables.TbPanchigiConfig.GetOrDefault(1);
            if (config == null)
            {
                return;
            }

            charge = collector?.ChargeNormalized(Time.time, config.HoldTimeMax) ?? 0f;

            if (IsMyTurn() == false)
            {
                //  조준하는 중에 차례가 넘어갔다 — 모은 것도 남으면 안 된다.
                if (collector != null && (collector.Pressed.Count > 0 || collector.Contacts.Count > 0))
                {
                    collector.Clear();
                }
                return;
            }

            collector ??= new PanchigiContactCollector(config.ContactMax);

            if (Touchscreen.current != null)
            {
                PollTouches(config);
            }
            else if (Mouse.current != null)
            {
                PollMouse(config);
            }

            //  손가락이 전부 떨어졌다 = 한 번의 치기가 끝났다.
            if (collector.IsComplete)
            {
                SendStrike();
                collector.Clear();
            }
        }

        //  아직 내가 누구인지 모르면(GameInfoToC 전) 물어볼 것이 없다. 이 확인을 여기서 하는 이유는
        //  스토어가 이제 id 없는 질문에 답하지 않고 터뜨리기 때문이다 — 물을 자격은 부르는 쪽이 갖춘다.
        private bool IsMyTurn()
        {
            string mine = gameDataStore.userEntityId;
            return string.IsNullOrEmpty(mine) == false && runner.tickUpdater != null
                && stateStore.AcceptsStrikeFrom(mine, runner.tickUpdater.tick, world.GameplayStartTick);
        }

        private void PollTouches(LOP.MasterData.PanchigiConfig config)
        {
            foreach (TouchControl touch in Touchscreen.current.touches)
            {
                int touchId = touch.touchId.ReadValue();
                Vector2 screen = touch.position.ReadValue();

                if (touch.press.wasPressedThisFrame)
                {
                    //  판을 못 맞힌 손가락은 접수하지 않고 자리도 먹지 않는다.
                    if (TryBoardPoint(screen, out Vector3 begin))
                    {
                        collector.Begin(touchId, begin, Time.time);
                    }
                    //  여기서 다음 손가락으로 건너뛰면 안 된다 — 누름과 뗌이 같은 프레임에
                    //  같이 true인 짧은 탭에서 뗌 검사를 아예 못 보게 된다(수집기가 영구히
                    //  물림). 아래 뗌 검사로 그대로 흘러가게 둔다.
                }

                //  뗀 그 프레임엔 isPressed가 아직 true일 수 있다 — release를 먼저 본다.
                //  순서를 바꾸면 누르고 뗀 게 같은 프레임인 탭이 씹힌다.
                if (touch.press.wasReleasedThisFrame)
                {
                    EndTouch(touchId, screen, config);
                }
                else if (touch.press.isPressed)
                {
                    if (TryBoardPoint(screen, out Vector3 moved))
                    {
                        collector.Update(touchId, moved);
                    }
                }
            }
        }

        private void PollMouse(LOP.MasterData.PanchigiConfig config)
        {
            Vector2 screen = Mouse.current.position.ReadValue();

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (TryBoardPoint(screen, out Vector3 begin))
                {
                    collector.Begin(MouseTouchId, begin, Time.time);
                }
                //  여기서 돌아가면 안 된다 — 누름과 뗌이 같은 프레임에 같이 true인 짧은
                //  클릭에서 뗌 검사를 못 보게 된다. 아래 뗌 검사로 그대로 흘러가게 둔다.
            }

            if (Mouse.current.leftButton.wasReleasedThisFrame)
            {
                EndTouch(MouseTouchId, screen, config);
            }
            else if (Mouse.current.leftButton.isPressed)
            {
                if (TryBoardPoint(screen, out Vector3 moved))
                {
                    collector.Update(MouseTouchId, moved);
                }
            }
        }

        //  뗀 자리가 판 밖이면 마지막으로 판 위에 있던 자리를 쓴다 — 손가락이 판을 벗어나며
        //  떨어졌다고 그 손가락의 힘이 사라지면 안 된다.
        private void EndTouch(int touchId, Vector2 screen, LOP.MasterData.PanchigiConfig config)
        {
            Vector3 endPoint;
            if (TryBoardPoint(screen, out Vector3 hit))
            {
                endPoint = hit;
            }
            else if (TryGetPressedCurrent(touchId, out Vector3 last))
            {
                endPoint = last;
            }
            else
            {
                return;   // 추적 중이 아닌 손가락이다
            }

            collector.End(touchId, endPoint, Time.time, config.HoldTimeMax, config.StrikePowerMax);
        }

        private bool TryGetPressedCurrent(int touchId, out Vector3 point)
        {
            foreach (PanchigiContactCollector.Aim aim in collector.Pressed)
            {
                if (aim.TouchId == touchId)
                {
                    point = aim.Current;
                    return true;
                }
            }
            point = default;
            return false;
        }

        private void SendStrike()
        {
            if (playerContext.session == null)
            {
                return;
            }

            var message = new PanchigiStrikeToS();
            foreach (PanchigiContactCollector.Contact contact in collector.Contacts)
            {
                message.Contacts.Add(new PanchigiStrikeContact
                {
                    StrikePoint = MapperConfig.mapper.Map<ProtoVector3>(contact.StrikePoint),
                    DragDelta = MapperConfig.mapper.Map<ProtoVector3>(contact.DragDelta),
                    HoldTime = contact.HoldTime,
                });
            }

            playerContext.session.Send(message);
        }

        private bool TryBoardPoint(Vector2 screenPosition, out Vector3 point)
        {
            Ray ray = aimCamera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, BoardLayerMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                return true;
            }
            point = default;
            return false;
        }
    }
}
