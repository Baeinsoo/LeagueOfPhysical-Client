using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>로비에서 손가락으로 선수를 돌린다. 앞면이 손가락을 따라가고, 출전하면 정면으로 돌아온다.</summary>
    public class LobbyPlayerTurnTests
    {
        private static void Settle(LobbyPlayerTurn turn)
        {
            for (int i = 0; i < 120; i++) turn.Tick(1f / 60f);
        }

        [Test]
        public void 오른쪽으로_끌면_앞면이_오른쪽으로_간다()
        {
            var turn = new LobbyPlayerTurn();
            turn.Drag(200f);
            Settle(turn);

            var front = Quaternion.Euler(0f, 180f + turn.Yaw, 0f) * Vector3.forward;
            Assert.Greater(front.x, 0.5f);
        }

        [Test]
        public void 한_번에_튀지_않고_따라간다()
        {
            var turn = new LobbyPlayerTurn();
            turn.Drag(200f);
            turn.Tick(1f / 60f);
            float first = Mathf.Abs(turn.Yaw);
            Settle(turn);

            Assert.Greater(first, 0f);
            Assert.Less(first, Mathf.Abs(turn.Yaw) * 0.5f);
        }

        [Test]
        public void 놓은_자리에_그대로_있는다()
        {
            var turn = new LobbyPlayerTurn();
            turn.Drag(300f);
            Settle(turn);
            float held = turn.Yaw;
            Settle(turn);
            Assert.AreEqual(held, turn.Yaw, 0.01f);
            Assert.AreEqual(-300f * LobbyPlayerTurn.DegreesPerPixel, held, 0.1f);
        }

        [Test]
        public void 여러_바퀴_돌린_뒤에도_가까운_쪽으로_정면에_온다()
        {
            var turn = new LobbyPlayerTurn();
            turn.Drag(-(720f + 30f) / LobbyPlayerTurn.DegreesPerPixel);
            Settle(turn);
            turn.FaceFront();
            Assert.AreEqual(30f, turn.Yaw, 0.5f, "감긴 바퀴를 되감지 않는다");
            Settle(turn);
            Assert.AreEqual(0f, turn.Yaw, 0.1f);
        }

        [Test]
        public void 끌던_손가락을_안_떼고_출전해도_정면을_지킨다()
        {
            var turn = new LobbyPlayerTurn();
            turn.Drag(100f);
            Settle(turn);
            turn.FaceFront();
            turn.Drag(225f);
            Settle(turn);
            Assert.AreEqual(0f, turn.Yaw, 0.1f);

            turn.Release();
            turn.Drag(100f);
            Settle(turn);
            Assert.AreEqual(-100f * LobbyPlayerTurn.DegreesPerPixel, turn.Yaw, 0.1f, "출전이 취소되면 다시 돌릴 수 있다");
        }

        [Test]
        public void 선수_몸이_돌고_다시_입혀_세워도_각이_남는다()
        {
            var player = new GameObject("player").AddComponent<LobbyPlayer>();
            try
            {
                player.AttachVisual(new GameObject("body"));
                player.Visual.transform.SetParent(player.transform);
                player.SetTurn(40f);
                Assert.AreEqual(220f, player.Visual.transform.eulerAngles.y, 0.1f);
                player.ResetRunOut();
                Assert.AreEqual(220f, player.Visual.transform.eulerAngles.y, 0.1f);
                player.PoseRunOut(5f, 0f, false);
                Assert.AreEqual(40f, player.Visual.transform.eulerAngles.y, 0.1f, "출전 자세 위에도 남은 각이 이어진다");
            }
            finally { Object.DestroyImmediate(player.gameObject); }
        }
    }
}
