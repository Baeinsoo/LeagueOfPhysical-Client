using System.Collections.Generic;
using LOP.MapTools;
using UnityEngine;
using GP = LOP.MapTools.GrandPrixCourse;
using Course = LOP.EditorTools.FlappyGrandPrixCourseBuilder;

namespace LOP.EditorTools
{
    /// <summary>
    /// 앞에 서는 물건(열차·파이프·발판·승강기·광차·관중)의 그림. 그림마다 실제 크기(m)에 꼭 맞춰 잘라 두었으므로, 판정 크기의 판에 그대로 붙이면
    /// 그려진 가장자리가 곧 판정선이다. 판은 새가 나는 z 0 평면에 세운다 — 앞이나 뒤로 옮기면 원근 때문에 판정과 어긋나 보인다.
    /// </summary>
    internal static partial class FlappyGrandPrixDressing
    {
        //  grand_prix_props.png(2048×2048) 안의 자리: 왼쪽 위에서 잰 화소.
        private static readonly Rect PadArt = Prop(8, 8, 840, 800), LocoArt = Prop(864, 8, 430, 297), CarArt = Prop(1306, 8, 310, 238), WeightArt = Prop(1628, 8, 390, 236),
            OreBoxArt = Prop(864, 320, 540, 239), BoothArt = Prop(1416, 320, 624, 270), BucketOnRopeArt = Prop(864, 612, 262, 342), RollArt = Prop(1150, 612, 120, 120), TrolleyBarArt = Prop(1150, 745, 278, 48), HangerArt = Prop(1150, 800, 44, 160),
            BoulderArt = Prop(1436, 612, 340, 340), WheelSteelArt = Prop(1792, 612, 240, 240), StandArt = Prop(8, 830, 330, 66), InkArt = Prop(360, 836, 40, 40),
            PipeArt = Prop(8, 921, 230, 308), LipArt = Prop(8, 1250, 230, 73), PostArt = Prop(21, 406, 241, 335),   // PostArt는 옆 여백 없이 꽉 찬 자리(발판 나무 틀 한 칸)
            FinishTowerArt = Prop(690, 1230, 150, 702), FinishClothArt = Prop(1580, 1540, 460, 136), FinishFlagArt = Prop(1580, 1690, 140, 100), WheelWoodArt = Prop(1790, 1690, 240, 240), HeadframeArt = Prop(1140, 1230, 420, 600),
            BigBaseArt = Prop(8, 1500, 672, 427), SmallBaseArt = Prop(1590, 980, 300, 383), TitleArt = Prop(690, 1940, 800, 100), BoardArt = Prop(1590, 1380, 440, 147),
            GateArt = Prop(840, 1195, 269, 560), GateFarArt = Prop(1975, 847, 65, 520), SignalArt = Prop(1567, 1797, 160, 221);
        //  GateArt(오른쪽으로 열린 갱도 틀)는 바위에 지는 그늘 몫으로 둘레에 20화소를 비웠다. 틀 높이는 520화소, 기둥의 열린 쪽 모서리는 왼쪽에서 152화소.
        private const float GatePixels = 520f, GatePad = 20f, GatePost = 152f, GatePostMiddle = 105f, GateInset = 40f;
        private const int FanCount = 5;
        private static Rect FanArt(int i) => Prop(690 + i * 170, 980, 156, 208);

        private const float PropZ = 0.02f;

        private static Rect Prop(float x, float y, float w, float h) => new Rect(x / 2048f, 1f - (y + h) / 2048f, w / 2048f, h / 2048f);

        //  네모 판 하나. (x0, y0)~(x1, y1) = 그림이 덮는 자리(m).
        private static void Face(Quads q, Rect art, float x0, float y0, float x1, float y1, float z = PropZ)
            => Card(q, art, new Vector2(x0, y0), new Vector2(x1, y0), y1 - y0, z);

        //  위아래를 뒤집은 그림.
        private static Rect Upside(Rect r) => new Rect(r.x, r.yMax, r.width, -r.height);

        private static GameObject Painted(Transform parent, string name, Quads q, string material = "Prop")
        {
            parts++;
            return Mesh(parent, name, q, material, Vector3.zero);
        }

        // ── 파이프 ──
        private static void Pipes(Transform parent)
        {
            const float body = GP.PipeHalf, tile = 3.1f, lip = 0.7f;
            foreach (GP.Pipe p in GP.Pipes())
            {
                var q = new Quads();
                if (p.HasLow) { One(p.Low, -1f, (float)GP.Floor(p.X)); }
                One(p.High, 1f, (float)GP.Ceil(p.X));
                Painted(parent, $"PipeLook_{p.X:F1}", q);

                void One(float end, float dir, float wall)
                {
                    //  통로 벽 속까지만 — 벽이 기울어 있으니 넉넉히 묻는다.
                    float length = Mathf.Max(1.5f, (wall - end) * dir + 4f);
                    for (float d = 0.3f; d < length; d += tile)
                    {
                        float a = end + dir * d, b = end + dir * (d + tile);
                        Face(q, PipeArt, p.X - body, Mathf.Min(a, b) - 0.01f, p.X + body, Mathf.Max(a, b) + 0.01f);
                    }
                    Face(q, LipArt, p.X - GP.PipeHalf, Mathf.Min(end, end + dir * lip), p.X + GP.PipeHalf, Mathf.Max(end, end + dir * lip));
                }
            }
        }

        // ── 발판 ──
        private static void Pad(Transform body)
        {
            const float half = 4.2f, tall = 8f, tier = 3.4f;
            var q = new Quads();
            //  그림 한 장은 8 m — 그 아래는 맨 아래층을 되풀이한다.
            var bottom = new Rect(PadArt.x, PadArt.y, PadArt.width, PadArt.height * tier / tall);
            for (float y = -tall; y > -Course.PadDepth; y -= tier) { Face(q, bottom, -half, y - tier, half, y); }
            Face(q, PadArt, -half, -tall, half, 0f);
            Painted(body, "Pad", q);
        }

        // ── 굴착기 몸통 ──
        //  드릴 틀(끝이 원점, 몸통이 +y)에 세운다. 그림은 날을 무는 쪽이 위라서 뒤집어 붙인다.
        private static GameObject DrillBase(Transform shape, GP.DrillSize s, Rect art, float tall, float tail)
        {
            var q = new Quads();
            var plain = new Rect(art.x, art.y, art.width, art.height * tail / tall);
            for (float y = s.Length + tall; y < Course.DrillReach; y += tail) { Face(q, Upside(plain), -s.Body, y, s.Body, y + tail); }
            Face(q, Upside(art), -s.Body, s.Length, s.Body, s.Length + tall);
            return Painted(shape, "DrillBase", q);
        }

        // ── 열차·광차 ──
        private static void Runner(LOP.FlappyPathMover m)
        {
            var q = new Quads();
            bool hangs = m.name.StartsWith("TubHanging"), loco = m.name.StartsWith("Loco");
            if (loco) { Face(q, LocoArt, -GP.LocoLength * 0.5f, 0f, GP.LocoLength * 0.5f, GP.LocoHeight); }
            else if (hangs)
            {
                const float perPixel = 2.7f / 262f, bottom = -1.4f;
                Face(q, BucketOnRopeArt, -1.35f, bottom, 1.35f, bottom + 342f * perPixel);
                Trolley(m.transform);
            }
            else
            {
                if (m.name.StartsWith("Car")) { Face(q, InkArt, GP.CarLength * 0.5f - 0.35f, 0.62f, GP.CarLength * 0.5f + GP.CarLink + 0.1f, 0.8f); }
                Face(q, CarArt, -GP.CarLength * 0.5f, 0f, GP.CarLength * 0.5f, GP.CarHeight);
                foreach (float side in new[] { -GP.CarAxle, GP.CarAxle }) { Roll(m.transform, new Vector3(side, CarWheel, 0f), CarWheel); }
            }
            Painted(m.transform, m.name.Split('_')[0], q);
            if (loco == false) { return; }
            Course.Child(m.transform, LOP.FlappyGrandPrixFx.SmokePrefix + m.name, ChimneyTop);
            var lamp = new Quads();
            Face(lamp, new Rect(0f, 0f, 1f, 1f), Headlamp.x - 1.1f, Headlamp.y - 1.1f, Headlamp.x + 1.1f, Headlamp.y + 1.1f, 0f);
            Mesh(m.transform, "Headlamp", lamp, "TrainGlow", Vector3.zero);
        }

        private const float CarWheel = 0.44f, TrolleyWheel = 0.42f;

        //  굴러간 거리만큼 도는 바퀴(FlappyGrandPrixFx). 이름에 반지름을 적는다.
        private static void Roll(Transform parent, Vector3 at, float radius)
        {
            Transform spin = Course.Child(parent, LOP.FlappyGrandPrixFx.RollPrefix + radius.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), at);
            var q = new Quads();
            Face(q, RollArt, -radius, -radius, radius, radius);
            Painted(spin, "Wheel", q, "PropRoll");
        }

        //  도르래: 두 바퀴와 막대는 줄 기울기를 따라 눕고(연출이 기울인다), 걸이는 핀에서 늘 곧장 아래로 내려온다.
        private static void Trolley(Transform basket)
        {
            Transform tilt = Course.Child(basket, LOP.FlappyGrandPrixFx.TiltPrefix + "Trolley", Vector3.up * GP.BasketDrop);
            foreach (float side in new[] { -GP.TrolleyAxle, GP.TrolleyAxle }) { Roll(tilt, new Vector3(side, TrolleyWheel + 0.05f - GP.TrolleyPin, 0f), TrolleyWheel); }
            var bar = new Quads();
            Face(bar, TrolleyBarArt, -0.7f, -0.12f + 0.06f, 0.7f, 0.12f + 0.06f);
            Painted(tilt, "Bar", bar, "PropBar");
            var hanger = new Quads();
            const float half = 0.19f, tall = half * 2f * 160f / 44f;
            Face(hanger, HangerArt, -half, GP.BasketDrop + half - tall, half, GP.BasketDrop + half);
            Painted(basket, "Hanger", hanger, "PropHanger");
        }

        //  기관차 그림 속 굴뚝 끝과 앞등(m, 칸 가운데 아래 기준).
        private static readonly Vector3 ChimneyTop = new Vector3(0.88f, 2.9f, 0.6f);
        private static readonly Vector2 Headlamp = new Vector2(1.87f, 1.76f);

        // ── 결승 ──
        //  권양탑과 같은 나무 탑 둘 사이에 체크무늬 천. 천과 깃발은 연출이 물결치게 한다.
        private static void Finish(Transform parent, float x, float ground)
        {
            const float span = 4.3f, half = 1.3f, tall = 12.2f, z = 0.3f;
            var towers = new Quads();
            foreach (float side in new[] { -span, span }) { Face(towers, FinishTowerArt, x + side - half, ground - 0.2f, x + side + half, ground - 0.2f + tall, z); }
            Painted(parent, "FinishTowers", towers, "PropBack");
            Cloth("both_Finish", FinishClothArt, x - span + 0.35f, ground + 8.1f, x + span - 0.35f, ground + 10.5f, z + 0.05f);
            foreach (float side in new[] { -span, span }) { Cloth($"left_{side:F0}", FinishFlagArt, x + side + 0.05f, ground + 10.95f, x + side + 1.55f, ground + 12f, z - 0.02f); }

            void Cloth(string name, Rect art, float x0, float y0, float x1, float y1, float depth)
            {
                const int cells = 16;
                var q = new Quads();
                for (int i = 0; i < cells; i++)
                {
                    float a = i / (float)cells, b = (i + 1f) / cells;
                    Face(q, new Rect(art.x + art.width * a, art.y, art.width / cells, art.height), Mathf.Lerp(x0, x1, a), y0, Mathf.Lerp(x0, x1, b), y1, depth);
                }
                Painted(parent, LOP.FlappyGrandPrixFx.WavePrefix + name, q, "PropBack");
            }
        }

        // ── 관중 ──
        private static void Fan(Transform fan, int kind, float size)
        {
            var q = new Quads();
            float tall = 1.5f * size, half = tall * 156f / 208f * 0.5f;
            Face(q, FanArt(kind), -half, 0f, half, tall, 0f);
            Painted(fan, "Fan", q, "PropBack");
        }

        //  지상의 먼 풍경. 그림의 오른쪽 끝이 옅어지며 굴로 이어진다 — 결승에서는 좌우를 뒤집어 쓴다.
        private static void Outdoors(Transform parent)
        {
            var q = new Quads();
            One(-26f, 44f, (float)GP.CameraY(8), false);
            One(484f, 568f, (float)GP.CameraY(528), true);
            Mesh(parent, "Outdoors", q, "Outdoors", Vector3.zero);

            void One(float from, float to, float y, bool flip)
            {
                float height = (to - from) * 0.5f;
                Card(q, new Rect(0f, 0f, 1f, 1f), new Vector2(from, y - height * 0.45f), new Vector2(to, y - height * 0.45f), height, BackdropZ - 1.5f, flip);
            }
        }
    }
}
