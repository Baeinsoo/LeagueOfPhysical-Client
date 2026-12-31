using System;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 종목마다 "이렇게 하면 이긴다"를 보여 주는 그림. t는 한 바퀴의 0~1.
    /// 파란 사람이 나, 빨간 사람이 상대다. 640×470 칸에 그린다.
    /// </summary>
    public static class WinDemoDrawings
    {
        private static readonly Color32 Side = new Color32(44, 29, 99, 255);
        private static readonly Color32 Floor = new Color32(74, 52, 154, 255);
        private static readonly Color32 Edge = new Color32(255, 220, 112, 255);
        private static readonly Color32 Mine = new Color32(82, 219, 255, 255);
        private static readonly Color32 MineLight = new Color32(191, 242, 255, 255);
        private static readonly Color32 Rival = new Color32(255, 106, 92, 255);
        private static readonly Color32 RivalLight = new Color32(255, 208, 200, 255);
        private static readonly Color32 Ink = new Color32(32, 20, 69, 255);
        private static readonly Color32 Red = new Color32(255, 72, 88, 255);
        private static readonly Color32 Yellow = new Color32(255, 212, 64, 255);
        private static readonly Color32 Blue = new Color32(64, 150, 255, 255);
        private static readonly Color32 Clay = new Color32(150, 84, 58, 255);
        private static readonly Color32 ClayDark = new Color32(108, 56, 40, 255);

        private const int BrainRush = 14;

        /// <summary>그릴 그림. 없으면 null — 그 자리를 비운다.</summary>
        public static Action<WinDemoPen, float> For(int gameModeId, int mapId) => gameModeId switch
        {
            5 => Archery,
            6 => Flappy,
            7 => CoinFlip,
            8 => Skydive,
            9 => Dodge,
            10 => MountedArchery,
            11 or 12 => Knockback,
            13 => CardRush,
            BrainRush => mapId switch
            {
                23 => SpinningCards,
                24 => Jars,
                27 => Palms,
                _ => null,
            },
            _ => null,
        };

        //  쏜다 → 맞은 상대가 판 밖으로 날아가 떨어진다.
        private static void Knockback(WinDemoPen pen, float t)
        {
            Ground(pen, 540f);
            float recoil = 14f * Bump(t, .2f, .08f);
            pen.Place(new Vector2(160f - recoil, 308f), 0f, 1f);
            Shadow(pen, 50f);
            pen.Body(Mine, MineLight);
            pen.RoundRect(Color.white, new Rect(18, -68, 62, 24), 10);

            if (t > .2f && t < .42f)
            {
                pen.Place(new Vector2(Mathf.Lerp(245f, 375f, Part(t, .2f, .42f)), 252f), 0f, 1f);
                pen.Ellipse(Color.white, Vector2.zero, 22, 22);
                pen.Ellipse(Edge, Vector2.zero, 16, 16);
            }

            if (t > .92f) return;
            float hit = Part(t, .42f, .92f);
            pen.Place(new Vector2(410f + 215f * hit, 308f - 150f * Mathf.Sin(hit * 2.4f) + 170f * hit * hit), hit * 300f, 1f - .35f * hit);
            pen.Body(Rival, RivalLight);
        }

        //  과녁 한가운데를 맞힌다 → 상대의 발판이 벌어져 바다로 빠진다.
        private static void Archery(WinDemoPen pen, float t)
        {
            Ground(pen, 420f);
            pen.Place(new Vector2(352f, 190f), 0f, 1f + .12f * Bump(t, .42f, .1f));
            pen.Line(Ink, 14f, new Vector2(-14, 60), new Vector2(-30, 130));
            pen.Line(Ink, 14f, new Vector2(14, 60), new Vector2(30, 130));
            pen.Ellipse(Color.white, Vector2.zero, 74, 74);
            pen.Ellipse(Blue, Vector2.zero, 58, 58);
            pen.Ellipse(Red, Vector2.zero, 40, 40);
            pen.Ellipse(Yellow, Vector2.zero, 20, 20);

            float fly = Part(t, .22f, .42f);
            float pull = 22f * Part(t, 0f, .2f) * (1f - Part(t, .2f, .24f));
            pen.Place(new Vector2(110f, 318f), 0f, 1f);
            Shadow(pen, 50f);
            pen.Body(Mine, MineLight);
            pen.Line(Edge, 9f, new Vector2(50, -112), new Vector2(72, -62), new Vector2(50, -12));
            pen.Line(Color.white, 4f, new Vector2(50, -112), new Vector2(46 - pull, -62), new Vector2(50, -12));
            pen.Place(new Vector2(Mathf.Lerp(166f - pull, 322f, fly), Mathf.Lerp(256f, 190f, fly) - 26f * Mathf.Sin(fly * Mathf.PI)), -10f + 14f * fly, 1f);
            Arrow(pen);

            float apart = 34f * Part(t, .46f, .56f);
            float fall = Part(t, .62f, .84f);
            pen.Place(new Vector2(532f, 318f + 210f * fall * fall), 0f, 1f + .06f * Bump(t, .56f, .08f));
            pen.Body(Rival, RivalLight);
            pen.Place(new Vector2(532f, 318f), 0f, 1f);
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (27f + apart);
                pen.Box(Clay, new Rect(x - 6f, 12f, 12f, 140f));
                pen.RoundRect(Red, new Rect(x - 26f, 0f, 52f, 16f), 6);
            }
            pen.Box(Blue, new Rect(-92f, 112f, 200f, 40f));
            float splash = Part(t, .78f, 1f);
            if (splash > 0f && splash < 1f)
            {
                for (int i = 0; i < 7; i++)
                {
                    float spread = (i - 3) * 22f;
                    float rise = (110f - Mathf.Abs(spread)) * Mathf.Sin(splash * Mathf.PI);
                    pen.Ellipse(new Color32(170, 222, 255, 255), new Vector2(spread * (.5f + splash), 112f - rise), 10f * (1f - .5f * splash), 13f * (1f - .5f * splash));
                }
            }
        }

        //  날갯짓으로 기둥 틈을 지난다 → 기둥에 박은 상대를 두고 먼저 결승선을 끊는다.
        private static void Flappy(WinDemoPen pen, float t)
        {
            float shift = 560f * t;
            Pillar(pen, 400f - shift, 0f, 150f);
            Pillar(pen, 400f - shift, 300f, 470f);
            float finish = 800f - shift;
            pen.Place(new Vector2(finish, 40f), 0f, 1f);
            for (int row = 0; row < 13; row++)
                for (int col = 0; col < 2; col++)
                    pen.Box((row + col) % 2 == 0 ? (Color)Color.white : Ink, new Rect(col * 30, row * 30, 30, 30));

            bool crashed = t > .32f;
            float rivalX = crashed ? 372f - shift : 150f + 40f * t;
            if (rivalX > -60f)
            {
                pen.Place(new Vector2(rivalX, crashed ? 340f + 260f * Mathf.Pow(t - .32f, 1.4f) : 318f + 22f * Mathf.Sin(t * 26f)), crashed ? 70f : 0f, .85f);
                Bird(pen, Rival, RivalLight, t);
            }
            pen.Place(new Vector2(210f + 40f * t, 226f + 26f * Mathf.Sin(t * 25.1f + 1f)), -12f * Mathf.Cos(t * 25.1f + 1f), 1f);
            Bird(pen, Mine, MineLight, t);
        }

        //  손바닥으로 책상을 친다 → 동전이 튀어 올라 뒤집힌다.
        private static void CoinFlip(WinDemoPen pen, float t)
        {
            float slam = Bump(t, .24f, .06f);
            pen.Place(new Vector2(0f, 6f * slam), 0f, 1f);
            pen.Polygon(ClayDark, new Vector2(20, 350), new Vector2(620, 350), new Vector2(620, 392), new Vector2(20, 392));
            pen.Polygon(new Color32(206, 144, 92, 255), new Vector2(20, 350), new Vector2(110, 220), new Vector2(530, 220), new Vector2(620, 350));

            float hop = Part(t, .24f, .78f);
            Coin(pen, new Vector2(400f, 268f), hop, 150f);
            Coin(pen, new Vector2(490f, 312f), Part(t, .27f, .86f), 200f);

            float down = Part(t, .1f, .24f);
            float up = Part(t, .34f, .6f);
            float height = 170f * (1f - down * down) + 170f * up;
            if (slam > .1f)
            {
                pen.Place(new Vector2(200f, 296f), 0f, 1f);
                pen.Outline(Color.white, 8f, Ring(110f + 40f * (1f - slam), 40f + 16f * (1f - slam)));
            }
            pen.Place(new Vector2(200f, 300f - height), 0f, 1f);
            pen.RoundRect(MineLight, new Rect(-58, -34, 116, 62), 28);
            for (int i = 0; i < 4; i++) pen.RoundRect(MineLight, new Rect(-58 + i * 30, -78, 26, 62), 13);
            pen.RoundRect(MineLight, new Rect(44, -24, 52, 26), 13);
            pen.RoundRect(Mine, new Rect(-40, 14, 80, 46), 14);
        }

        //  고리 구멍을 빠져나가며 떨어진다 → 상대보다 먼저 별을 잡는다.
        private static void Skydive(WinDemoPen pen, float t)
        {
            float fall = 620f * t;
            Slab(pen, 330f - fall, 250f);
            Slab(pen, 610f - fall, 330f);
            float starY = 880f - fall;
            float grab = Part(t, .86f, 1f);
            pen.Place(new Vector2(322f, Mathf.Max(starY, 330f)), t * 200f, 1f + .5f * grab);
            pen.Polygon(Edge, Star(48f, 21f));

            bool stuck = t > .22f;
            float rivalY = stuck ? 296f - (fall - 620f * .22f) : 160f;
            if (rivalY > -120f)
            {
                pen.Place(new Vector2(500f, rivalY), stuck ? 0f : 90f + 12f * Mathf.Sin(t * 20f), .8f);
                pen.Body(Rival, RivalLight);
            }
            pen.Place(new Vector2(Mathf.Lerp(230f, 330f, Smooth(Part(t, .35f, .65f))) - 60f, 226f + 40f * grab), 90f + 10f * Mathf.Sin(t * 14f), .9f);
            pen.Body(Mine, MineLight);
            for (int i = 0; i < 5; i++)
            {
                pen.Place(new Vector2(60f + i * 130f, Mathf.Repeat(400f - fall * 1.6f + i * 170f, 470f)), 0f, 1f);
                pen.Line(new Color32(255, 255, 255, 110), 5f, Vector2.zero, new Vector2(0, 54));
            }
        }

        //  굴러오는 수박을 뛰어넘는다 → 못 피한 상대는 넘어진다.
        private static void Dodge(WinDemoPen pen, float t)
        {
            Ground(pen, 620f);
            float jump = Part(t, .42f, .8f);
            float x = Mathf.Lerp(680f, -70f, Part(t, .02f, .95f));
            float hit = Part(t, .32f, .55f);
            pen.Place(new Vector2(400f + 30f * hit, 312f - 50f * Mathf.Sin(hit * Mathf.PI)), 90f * hit, 1f);
            pen.Body(Rival, RivalLight);
            if (hit > .1f)
                for (int i = 0; i < 3; i++)
                {
                    float a = t * 9f + i * 2.1f;
                    pen.Place(new Vector2(500f + 46f * Mathf.Cos(a), 232f + 16f * Mathf.Sin(a)), t * 300f, 1f);
                    pen.Polygon(Edge, Star(15f, 7f));
                }

            pen.Place(new Vector2(160f, 320f), 0f, 1f - .4f * Mathf.Sin(jump * Mathf.PI));
            Shadow(pen, 50f);
            pen.Place(new Vector2(160f, 312f - 150f * Mathf.Sin(jump * Mathf.PI)), -8f * Mathf.Sin(jump * Mathf.PI), 1f);
            pen.Body(Mine, MineLight);

            pen.Place(new Vector2(x, 276f), -x, 1f);
            pen.Ellipse(new Color32(32, 120, 62, 255), Vector2.zero, 48, 48);
            for (int i = -1; i <= 1; i++) pen.Ellipse(new Color32(120, 214, 104, 255), new Vector2(i * 26, 0), 6, 40 - Mathf.Abs(i) * 8);
        }

        //  말을 달리며 쏜다 → 상대가 말에서 떨어진다.
        private static void MountedArchery(WinDemoPen pen, float t)
        {
            pen.Place(Vector2.zero, 0f, 1f);
            pen.Polygon(new Color32(58, 128, 78, 255), new Vector2(10, 350), new Vector2(630, 350), new Vector2(600, 400), new Vector2(40, 400));
            for (int i = 0; i < 5; i++)
            {
                pen.Place(new Vector2(Mathf.Repeat(i * 128f - t * 640f, 640f), 372f), 0f, 1f);
                pen.Line(new Color32(150, 224, 130, 255), 7f, new Vector2(-16, 0), new Vector2(16, 0));
            }
            float gallop = 10f * Mathf.Abs(Mathf.Sin(t * 22f));
            float hit = Part(t, .46f, .86f);
            Horse(pen, new Vector2(490f, 344f - gallop), new Color32(92, 62, 52, 255), t + .1f);
            pen.Place(new Vector2(484f + 70f * hit, 262f - gallop - 110f * Mathf.Sin(hit * 2.2f) + 190f * hit * hit), 200f * hit, .8f);
            if (hit < 1f) pen.Body(Rival, RivalLight);

            Horse(pen, new Vector2(150f, 344f - gallop), new Color32(214, 150, 92, 255), t);
            pen.Place(new Vector2(144f, 262f - gallop), 0f, .8f);
            pen.Body(Mine, MineLight);
            pen.Line(Edge, 9f, new Vector2(48, -112), new Vector2(70, -62), new Vector2(48, -12));
            float fly = Part(t, .24f, .46f);
            if (fly < 1f)
            {
                pen.Place(new Vector2(Mathf.Lerp(196f, 450f, fly), 212f - 30f * Mathf.Sin(fly * Mathf.PI) - (fly > 0f ? 0f : gallop)), 0f, .9f);
                Arrow(pen);
            }
        }

        //  머리 위에서 도는 카드를 고른다 → 빨강이 날아가 앞을 막은 담을 부수고 달린다.
        private static void CardRush(WinDemoPen pen, float t)
        {
            Ground(pen, 620f);
            Color32[] colors = { Yellow, Blue, Red };
            float broken = Part(t, .56f, .9f);
            for (int i = 0; i < 6; i++)
            {
                var home = new Vector2(i % 2 * 44f - 22f, -28f - i / 2 * 44f);
                float a = i * 1.3f - 1.2f;
                pen.Place(new Vector2(470f, 322f) + home + new Vector2(Mathf.Cos(a) * 130f, Mathf.Sin(a) * 90f + 190f * broken) * broken, broken * (i % 2 == 0 ? 200f : -160f), 1f - .7f * broken);
                if (broken < 1f) pen.RoundRect(i % 3 == 0 ? new Color32(255, 150, 70, 255) : new Color32(236, 122, 48, 255), new Rect(-21, -21, 42, 42), 7);
            }

            float run = Part(t, .56f, 1f);
            var me = new Vector2(150f + 420f * run * run, 312f - 9f * Mathf.Abs(Mathf.Sin(t * 26f)));
            pen.Place(me, 6f * run, 1f);
            Shadow(pen, 50f);
            pen.Body(Mine, MineLight);

            int now = Mathf.Min(2, (int)(t / .12f));
            bool picked = t > .32f;
            float flight = Part(t, .4f, .56f);
            pen.Place(me + new Vector2(0f, -206f), 0f, picked ? 1.25f : 1f);
            if (flight <= 0f) Card(pen, colors[now], picked);
            else if (flight < 1f)
            {
                pen.Place(Vector2.Lerp(me + new Vector2(60f, -80f), new Vector2(450f, 250f), flight), 720f * flight, .8f);
                Card(pen, Red, false);
            }
        }

        //  도는 판에서 같은 색만 골라 세 장을 모은다.
        private static void SpinningCards(WinDemoPen pen, float t)
        {
            pen.Place(new Vector2(320f, 190f), 0f, 1f);
            pen.Ellipse(Side, new Vector2(0, 16), 250, 112);
            pen.Ellipse(Floor, Vector2.zero, 250, 112);
            Color32[] colors = { Red, Blue, Yellow, Red, Yellow, Blue, Red, Blue, Yellow };
            for (int i = 0; i < 9; i++)
            {
                int slot = i / 3;
                float a = (i * 40f + t * 120f) * Mathf.Deg2Rad;
                var home = new Vector2(320f + Mathf.Cos(a) * 190f, 186f + Mathf.Sin(a) * 78f);
                bool red = i % 3 == 0;
                float take = red ? Smooth(Part(t, .16f + slot * .22f, .3f + slot * .22f)) : 0f;
                pen.Place(Vector2.Lerp(home, new Vector2(230f + slot * 90f, 392f), take), 0f, Mathf.Lerp(.72f, 1f, take));
                Card(pen, red ? Red : colors[i], take > 0f);
            }
            float win = Bump(t, .84f, .12f);
            if (win <= 0f) return;
            pen.Place(new Vector2(320f, 392f), 0f, 1f + .08f * win);
            pen.Outline(Edge, 9f, new Vector2(-140, -62), new Vector2(140, -62), new Vector2(140, 62), new Vector2(-140, 62));
        }

        //  큰 장독과 같은 색을 고른다 → 와장창 깨지고 다음 장독이 내려온다.
        private static void Jars(WinDemoPen pen, float t)
        {
            float smash = Part(t, .44f, .8f);
            float drop = Smooth(Part(t, .5f, .72f));
            Jar(pen, new Vector2(320f, Mathf.Lerp(196f, 372f, drop)), 1f, Blue);
            if (smash <= 0f) Jar(pen, new Vector2(320f, 372f), 1f, Red);

            float choose = Bump(t, .36f, .16f);
            Jar(pen, new Vector2(110f, 384f), .62f, Blue);
            Jar(pen, new Vector2(530f, 384f), .62f + .14f * choose, Red);
            if (t > .22f && t < .52f)
            {
                pen.Place(new Vector2(530f, 336f), 0f, 1f);
                pen.Outline(Edge, 9f, Ring(74f + 10f * choose, 74f + 10f * choose));
            }
            if (smash > 0f && smash < 1f)
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 36f * Mathf.Deg2Rad;
                    pen.Place(new Vector2(320f + Mathf.Cos(a) * 230f * smash, 310f + Mathf.Sin(a) * 150f * smash - 90f * smash + 220f * smash * smash), i * 50f + 400f * smash, 1.2f - .8f * smash);
                    pen.Polygon(i % 2 == 0 ? Clay : ClayDark, new Vector2(-26, 16), new Vector2(4, -26), new Vector2(28, 12));
                }
            }
        }

        //  판의 색과 같은 손바닥을 친다 → 제자가 비켜나고 다음 제자가 온다.
        private static void Palms(WinDemoPen pen, float t)
        {
            Ground(pen, 620f);
            float leave = Smooth(Part(t, .56f, .82f));
            if (leave > 0f) Student(pen, new Vector2(320f - 330f * (1f - leave), 330f), 1f, Yellow, Red, Yellow);
            if (leave < 1f) Student(pen, new Vector2(320f + 330f * leave, 330f), 1f, Red, Red, Blue);

            float clap = Bump(t, .44f, .1f);
            float reach = Smooth(Part(t, .2f, .42f)) * (1f - Part(t, .5f, .66f));
            pen.Place(Vector2.Lerp(new Vector2(60f, 430f), new Vector2(172f, 262f), reach), 20f, 1f);
            pen.RoundRect(Mine, new Rect(-24, 20, 48, 110), 18);
            Hand(pen, MineLight, 1f);
            if (clap <= 0f) return;
            pen.Place(new Vector2(196f, 236f), 0f, 1f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                pen.Line(Edge, 9f, dir * 62f, dir * (74f + 34f * clap));
            }
        }

        private static void Ground(WinDemoPen pen, float right)
        {
            pen.Place(Vector2.zero, 0f, 1f);
            pen.Polygon(Side, new Vector2(20, 330), new Vector2(right, 330), new Vector2(right, 372), new Vector2(20, 372));
            pen.Polygon(Floor, new Vector2(20, 330), new Vector2(110, 230), new Vector2(right - 70, 230), new Vector2(right, 330));
            pen.Outline(Edge, 8f, new Vector2(20, 330), new Vector2(110, 230), new Vector2(right - 70, 230), new Vector2(right, 330));
        }

        private static void Shadow(WinDemoPen pen, float width) => pen.Ellipse(new Color32(22, 13, 48, 128), new Vector2(0, 8), width, width * .3f);

        private static void Arrow(WinDemoPen pen)
        {
            pen.Line(Color.white, 7f, new Vector2(-46, 0), new Vector2(30, 0));
            pen.Polygon(Edge, new Vector2(24, -13), new Vector2(50, 0), new Vector2(24, 13));
            pen.Polygon(Red, new Vector2(-58, -13), new Vector2(-34, 0), new Vector2(-58, 13));
        }

        private static void Pillar(WinDemoPen pen, float x, float top, float bottom)
        {
            if (x < -90f) return;
            pen.Place(new Vector2(x, 0f), 0f, 1f);
            pen.Box(Side, new Rect(0, top, 84, bottom - top));
            pen.Box(Floor, new Rect(0, top, 60, bottom - top));
            float lip = top > 0f ? top : bottom - 28f;
            pen.RoundRect(Edge, new Rect(-10, lip, 104, 28), 8);
        }

        private static void Bird(WinDemoPen pen, Color body, Color light, float t)
        {
            pen.Ellipse(body, Vector2.zero, 48, 40);
            pen.Ellipse(light, new Vector2(20, 10), 24, 20);
            pen.Polygon(Edge, new Vector2(42, -12), new Vector2(74, 0), new Vector2(42, 12));
            pen.Ellipse(Color.white, new Vector2(24, -16), 13, 13);
            pen.Ellipse(Ink, new Vector2(28, -16), 6, 6);
            float wing = 30f * Mathf.Sin(t * 50f);
            pen.Polygon(light, new Vector2(8, -4), new Vector2(-34, -4), new Vector2(-44, -10 - wing));
        }

        private static void Coin(WinDemoPen pen, Vector2 at, float hop, float height)
        {
            pen.Place(at, 0f, 1f);
            pen.Ellipse(new Color32(60, 30, 20, 90), new Vector2(0, 6), 42, 17);
            float turn = hop * Mathf.PI * 3f;
            bool flipped = Mathf.Cos(turn) < 0f;
            float thin = hop is > 0f and < 1f ? Mathf.Abs(Mathf.Cos(turn)) : .42f;
            pen.Place(at + new Vector2(0f, -height * Mathf.Sin(hop * Mathf.PI)), 0f, 1f);
            pen.Ellipse(ClayDark, new Vector2(0, 7), 42, 42 * thin + 2);
            pen.Ellipse(flipped ? Edge : new Color32(196, 204, 222, 255), Vector2.zero, 42, 42 * thin + 2);
            pen.Ellipse(flipped ? new Color32(255, 184, 48, 255) : new Color32(140, 150, 176, 255), Vector2.zero, 27, 27 * thin + 1);
        }

        private static void Slab(WinDemoPen pen, float y, float holeX)
        {
            if (y < -60f || y > 520f) return;
            pen.Place(new Vector2(0f, y), 0f, 1f);
            pen.RoundRect(Floor, new Rect(20, 0, holeX - 110, 34), 10);
            pen.RoundRect(Floor, new Rect(holeX + 90, 0, 620 - holeX - 90, 34), 10);
            pen.RoundRect(Edge, new Rect(holeX - 100, -4, 14, 42), 6);
            pen.RoundRect(Edge, new Rect(holeX + 86, -4, 14, 42), 6);
        }

        private static void Horse(WinDemoPen pen, Vector2 at, Color32 coat, float t)
        {
            var dark = new Color32((byte)(coat.r * 7 / 10), (byte)(coat.g * 7 / 10), (byte)(coat.b * 7 / 10), 255);
            pen.Place(at, 0f, 1f);
            for (int i = 0; i < 4; i++)
            {
                float swing = 26f * Mathf.Sin(t * 22f + (i % 2) * Mathf.PI);
                float x = i < 2 ? -52f : 46f;
                pen.Line(i % 2 == 0 ? dark : coat, 17f, new Vector2(x, -48), new Vector2(x + swing, 14));
            }
            pen.Line(dark, 15f, new Vector2(-78, -76), new Vector2(-112, -50));
            pen.Ellipse(coat, new Vector2(-4, -66), 84, 38);
            pen.Line(coat, 34f, new Vector2(62, -78), new Vector2(98, -138));
            pen.Ellipse(coat, new Vector2(116, -142), 34, 20);
            pen.Line(dark, 12f, new Vector2(52, -104), new Vector2(82, -158));
            pen.Ellipse(Ink, new Vector2(112, -148), 5, 5);
        }

        private static void Card(WinDemoPen pen, Color color, bool lit)
        {
            if (lit) pen.RoundRect(Edge, new Rect(-37, -48, 74, 96), 14);
            pen.RoundRect(Color.white, new Rect(-31, -42, 62, 84), 10);
            pen.RoundRect(color, new Rect(-23, -34, 46, 68), 7);
        }

        private static void Jar(WinDemoPen pen, Vector2 foot, float size, Color32 mark)
        {
            pen.Place(foot, 0f, size);
            pen.Ellipse(Clay, new Vector2(0, -78), 92, 78);
            pen.RoundRect(ClayDark, new Rect(-54, -12, 108, 16), 6);
            pen.RoundRect(ClayDark, new Rect(-62, -168, 124, 26), 12);
            pen.Ellipse(new Color32(250, 240, 220, 255), new Vector2(0, -78), 52, 50);
            pen.Ellipse(mark, new Vector2(0, -78), 38, 36);
        }

        private static void Student(WinDemoPen pen, Vector2 foot, float size, Color32 board, Color32 left, Color32 right)
        {
            pen.Place(foot, 0f, size);
            Shadow(pen, 54f);
            pen.Body(new Color32(244, 238, 224, 255), RivalLight);
            pen.Box(Ink, new Rect(-32, -46, 64, 11));
            pen.RoundRect(Clay, new Rect(-74, -236, 148, 66), 12);
            pen.RoundRect(board, new Rect(-62, -226, 124, 46), 8);
            pen.Line(RivalLight, 17f, new Vector2(-28, -70), new Vector2(-108, -88));
            pen.Line(RivalLight, 17f, new Vector2(28, -70), new Vector2(108, -88));
            pen.Place(foot + new Vector2(-124f, -92f) * size, -14f, size * .8f);
            Hand(pen, RivalLight, 1f);
            pen.Ellipse(left, new Vector2(0, 0), 22, 20);
            pen.Place(foot + new Vector2(124f, -92f) * size, 14f, size * .8f);
            Hand(pen, RivalLight, -1f);
            pen.Ellipse(right, new Vector2(0, 0), 22, 20);
        }

        private static void Hand(WinDemoPen pen, Color color, float thumbSide)
        {
            pen.RoundRect(color, new Rect(-32, -28, 64, 60), 22);
            for (int i = 0; i < 4; i++) pen.RoundRect(color, new Rect(-32 + i * 16.5f, -66, 14.5f, 56), 7);
            pen.RoundRect(color, new Rect(thumbSide > 0f ? 22 : -50, -20, 28, 15), 7);
        }

        private static Vector2[] Ring(float rx, float ry)
        {
            var points = new Vector2[32];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.PI * 2f / points.Length;
                points[i] = new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
            }
            return points;
        }

        private static Vector2[] Star(float outer, float inner)
        {
            var points = new Vector2[10];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.PI / 5f - Mathf.PI / 2f;
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? outer : inner);
            }
            return points;
        }

        private static float Part(float t, float from, float to) => Mathf.InverseLerp(from, to, t);
        private static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, x);

        /// <summary>at에서 1, width만큼 떨어지면 0.</summary>
        private static float Bump(float t, float at, float width) => Mathf.Max(0f, 1f - Mathf.Abs(t - at) / width);
    }
}
