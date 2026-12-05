using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP
{
    /// <summary>
    /// 소리 글자 자리 계산(화면 비율 0~1, 아래가 0). 시안 v5는 1266 x 585 화면에서 내 맨 아래 벽돌 얼굴판 가운데로부터
    /// 옆 200 · 위 150에 띄운다 — 판 넷(옆 360)보다 안쪽, 판 윗줄보다 위. HUD는 세로 1080 기준(넓은 화면은 높이 맞춤)이라
    /// 글자 크기는 그 단위(패널 px)로 잰다.
    /// </summary>
    public static class BrickWallPopLayout
    {
        public const float SideOfWidth = 200f / 1266f;
        public const float AboveOfHeight = 150f / 585f;
        /// <summary>시안 1 px(585 높이 화면)의 패널 px.</summary>
        public const float ProtoToPanel = 1080f / 585f;
        /// <summary>글자 크기(패널 px) — 내 쾅·퍽·빡·쩍, 남의 팅, 완주 도장.</summary>
        public const float MyFont = 36f * ProtoToPanel, OtherFont = 24f * ProtoToPanel, StampFont = 84f * ProtoToPanel;
        /// <summary>떠오르는 높이(패널 px).</summary>
        public const float Rise = 10f * ProtoToPanel;
        /// <summary>커졌다 돌아오는 최대 배율, 기울기 최대(라디안).</summary>
        public const float PeakScale = 1.2f, MaxTilt = 0.22f;
        /// <summary>판 하나 반 크기(패널 px)에 번쩍일 때 커지는 몫(1.15)과 여유 8 px를 더한 것.</summary>
        public static readonly Vector2 PanelHalfGuard = new Vector2(85f * 1.15f + 8f, 43f * 1.15f + 8f);

        /// <summary>HUD 패널 크기(패널 px): 1920 x 1080 기준, 넓은 화면은 높이 1080에 맞추고 좁은 화면은 폭 1920에 맞춘다.</summary>
        public static Vector2 PanelSize(float aspect)
            => aspect >= 1920f / 1080f ? new Vector2(1080f * aspect, 1080f) : new Vector2(1920f, 1920f / aspect);

        /// <summary>내 틀림 "팅!"(불꽃과 함께 조금 크게), 기절 "띠용~" 글자 크기(패널 px).</summary>
        public const float MissFont = 42f * ProtoToPanel, BoingFont = 24f * ProtoToPanel;
        /// <summary>내 머리 높이(몸 발밑에서, m) — "띠용~"을 그 옆에 띄운다.</summary>
        public const float HeadHeight = 1.3f;

        /// <summary>"띠용~": 내 머리 오른쪽(시안: 머리에서 옆 92 · 위 14).</summary>
        public static Vector2 BoingCenter(Vector2 headViewport) => headViewport + new Vector2(92f / 1266f, 14f / 585f);

        /// <summary>내 소리 글자 가운데. <paramref name="side"/> -1이면 화면 왼쪽, +1이면 오른쪽(망치가 친 쪽).</summary>
        public static Vector2 MyPopCenter(Vector2 brickViewport, int side)
            => brickViewport + new Vector2(side * SideOfWidth, AboveOfHeight);

        /// <summary>글자의 대략 폭(글자 크기 배수). 한글은 한 칸, 느낌표는 좁다.</summary>
        public static float WidthEm(string text)
        {
            float em = 0f;
            foreach (char c in text) em += c < 128 ? 0.45f : 1f;
            return em;
        }

        /// <summary>글자가 화면에서 차지할 수 있는 가장 큰 네모(커짐·기울기·떠오름 포함).</summary>
        public static Rect Bounds(Vector2 center, string text, float fontPx, float aspect, float peak = PeakScale, float tilt = MaxTilt, float rise = Rise)
        {
            var size = PanelSize(aspect);
            float w = (WidthEm(text) * fontPx + 12f) * peak, h = fontPx * 1.2f * peak;
            float c = Mathf.Cos(tilt), s = Mathf.Sin(tilt);
            float bw = w * c + h * s, bh = w * s + h * c;
            float halfW = bw * 0.5f / size.x, halfH = bh * 0.5f / size.y;
            return Rect.MinMaxRect(center.x - halfW, center.y - halfH, center.x + halfW, center.y + halfH + rise / size.y);
        }

        /// <summary>내 맨 아래 벽돌 앞면 판이 화면에서 차지하는 네모.</summary>
        public static Rect FaceRect(Camera cam, int seat, int n)
        {
            var frame = Matrix4x4.TRS(BrickWallSeats.TowerPos(seat, n), BrickWallLayout.FrameRotation(seat, n), Vector3.one);
            float hx = BrickWallLayout.BrickW * 0.5f, hy = BrickWallLayout.BrickH * 0.5f, y = BrickWallLayout.BrickCenterY(0);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (float x in new[] { -hx, hx })
                foreach (float dy in new[] { -hy, hy })
                {
                    Vector2 v = cam.WorldToViewportPoint(frame.MultiplyPoint3x4(new Vector3(x, y + dy, BrickWallLayout.FaceZ)));
                    min = Vector2.Min(min, v);
                    max = Vector2.Max(max, v);
                }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>판 넷의 화면 네모(HUD와 같은 식 — <see cref="UI.BrickWallHudViewModel.PanelCenters(Vector2,float,float,Vector2[])"/>).</summary>
        public static void PanelRects(Vector2 brickViewport, float aspect, List<Rect> into)
        {
            into.Clear();
            var size = PanelSize(aspect);
            var brick = new Vector2(brickViewport.x * size.x, (1f - brickViewport.y) * size.y);
            var centers = UI.BrickWallHudViewModel.PanelCenters(brick, size.x, size.y);
            foreach (var c in centers)
            {
                into.Add(Rect.MinMaxRect(
                    (c.x - PanelHalfGuard.x) / size.x, 1f - (c.y + PanelHalfGuard.y) / size.y,
                    (c.x + PanelHalfGuard.x) / size.x, 1f - (c.y - PanelHalfGuard.y) / size.y));
            }
        }

        private static readonly List<Rect> scratch = new List<Rect>();

        /// <summary>네모가 내 얼굴판·판 넷과 겹치나. 내 자리를 모르면 false.</summary>
        public static bool Blocked(Rect r, Camera cam, int mySeat, int n)
        {
            if (cam == null || mySeat < 0 || n <= 0) return false;
            var face = FaceRect(cam, mySeat, n);
            if (r.Overlaps(face)) return true;
            Vector2 brick = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(mySeat, n));
            PanelRects(brick, cam.aspect, scratch);
            foreach (var p in scratch)
            {
                if (r.Overlaps(p)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 월드 공간에 띄우는 소리 글자(쾅!·퍽!·빡!·쩍!·팅!, 완주 도장). 자리는 화면 비율로 받고(시안처럼 화면에 붙는다),
    /// 내 탑 앞면 깊이에 놓아 크기를 화면 기준으로 맞춘다. 재생 중이 아니면(시험) 만들지 않는다. 동시에 <see cref="Capacity"/>장까지 — 넘치면 가장 오래된 것을 다시 쓴다.
    /// </summary>
    public sealed class BrickWallPopText : IDisposable
    {
        public const int Capacity = 8;
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/BrickWallPop";
        /// <summary>uss의 50px 글자가 배율 1에서 0.5 m(1 m = 100 px).</summary>
        private const float BaseFontMeters = 0.5f;

        private sealed class Item
        {
            public GameObject Go;
            public VisualElement Box;
            public Label Text;
            /// <summary>번개 판정 글자 앞의 번개 모양(글꼴에 ⚡가 없어 직접 그린다).</summary>
            public VisualElement Bolt;
            public Color BoltColor;
            public bool Active;
            public int Token;
            public float Born, Delay, Duration, Font, Tilt, Rise, Depth;
            public Vector2 At;
            public bool Stamp;
        }

        private static PanelSettings panelSettings;
        private static VisualTreeAsset uxml;

        private readonly Transform parent;
        private readonly List<Item> items = new List<Item>();

        public BrickWallPopText(Transform parent)
        {
            this.parent = parent;
        }

        public int Live
        {
            get
            {
                int n = 0;
                foreach (var i in items) if (i.Active) n++;
                return n;
            }
        }

        /// <summary>
        /// 글자 하나 띄우기. <paramref name="viewport"/>는 화면 비율 자리, <paramref name="depth"/>는 카메라에서 앞으로 잰 거리(m).
        /// <paramref name="stamp"/>면 완주 도장(커다랗게 찍혔다 2.2초에 사라짐).
        /// </summary>
        public int Show(string text, Color color, Vector2 viewport, float depth, float fontPx, float tiltRad, float now,
            float duration = 0.5f, float delay = 0f, float rise = BrickWallPopLayout.Rise, bool stamp = false, bool bolt = false)
        {
            var item = Take(now);
            if (item == null) return -1;
            item.Active = true;
            item.Token = ++tokens;
            item.Born = now;
            item.Delay = delay;
            item.Duration = duration;
            item.Font = fontPx;
            item.Tilt = tiltRad * Mathf.Rad2Deg;
            item.Rise = rise;
            item.Depth = depth;
            item.At = viewport;
            item.Stamp = stamp;
            item.Text.text = text;
            item.Text.style.color = color;
            item.Box.EnableInClassList("stamp", stamp);
            item.Box.style.display = DisplayStyle.None;
            item.BoltColor = color;
            item.Bolt.style.display = bolt ? DisplayStyle.Flex : DisplayStyle.None;
            if (bolt) item.Bolt.MarkDirtyRepaint();
            return item.Token;
        }

        private int tokens;

        /// <summary><see cref="Show"/>가 돌려준 글자를 바로 끈다(그 자리를 이미 다른 글자가 다시 썼으면 그대로 둔다).</summary>
        public void Hide(int token)
        {
            if (token < 0) return;
            foreach (var item in items)
            {
                if (item.Active && item.Token == token) Hide(item);
            }
        }

        /// <summary>한 프레임: 커졌다 돌아오고, 떠오르며, 끝에 흐려진다(시안 drawPops).</summary>
        public void Step(float now, Camera cam)
        {
            foreach (var item in items)
            {
                if (!item.Active) continue;
                float age = now - item.Born - item.Delay;
                if (age > item.Duration || cam == null)
                {
                    Hide(item);
                    continue;
                }
                if (age < 0f)
                {
                    item.Box.style.display = DisplayStyle.None;
                    continue;
                }
                float k = age / item.Duration;
                float scale, alpha;
                if (item.Stamp)
                {
                    scale = age < 0.15f ? 2.4f - age / 0.15f * 1.4f : 1f;
                    alpha = age > 1.8f ? 1f - (age - 1.8f) / 0.4f : 1f;
                }
                else
                {
                    scale = k < 0.15f ? 0.4f + k / 0.15f * 0.8f : k < 0.3f ? 1.2f - (k - 0.15f) / 0.15f * 0.2f : 1f;
                    alpha = k > 0.65f ? 1f - (k - 0.65f) / 0.35f : 1f;
                }
                var size = BrickWallPopLayout.PanelSize(cam.aspect);
                var at = item.At + new Vector2(0f, item.Rise * k / size.y);
                var world = cam.ViewportToWorldPoint(new Vector3(at.x, at.y, item.Depth));
                float metersPerPx = 2f * item.Depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / size.y;
                float s = item.Font * metersPerPx / BaseFontMeters * scale;
                item.Go.transform.SetPositionAndRotation(world, cam.transform.rotation * Quaternion.Euler(0f, 0f, item.Tilt));
                item.Go.transform.localScale = Vector3.one * s;
                item.Box.style.display = DisplayStyle.Flex;
                item.Box.style.opacity = Mathf.Clamp01(alpha);
            }
        }

        private Item Take(float now)
        {
            foreach (var i in items) if (!i.Active) return i;
            if (items.Count < Capacity)
            {
                var made = Create();
                if (made != null) items.Add(made);
                return made;
            }
            Item oldest = null;
            foreach (var i in items) if (oldest == null || i.Born < oldest.Born) oldest = i;
            return oldest;
        }

        private Item Create()
        {
            if (!UnityEngine.Application.isPlaying || parent == null) return null;
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null) return null;
            //  패널 값을 정한 뒤 OnEnable이 패널을 만들도록 꺼 둔 채 구성하고 켠다.
            var go = new GameObject("BrickWallPop");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = new Vector2(400f, 140f);
            go.SetActive(true);
            var box = document.rootVisualElement?.Q<VisualElement>("pop");
            var text = box?.Q<Label>("pop-text");
            if (box == null || text == null)
            {
                UnityEngine.Object.Destroy(go);
                return null;
            }
            box.style.display = DisplayStyle.None;
            box.style.flexDirection = FlexDirection.Row;
            var made = new Item { Go = go, Box = box, Text = text };
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.style.width = 30f;
            icon.style.height = 46f;
            icon.style.marginRight = 6f;
            icon.style.display = DisplayStyle.None;
            icon.generateVisualContent += ctx => DrawBolt(ctx, made.BoltColor);
            box.Insert(0, icon);
            made.Bolt = icon;
            return made;
        }

        private static readonly Vector2[] BoltShape =
        {
            new Vector2(0.66f, 0f), new Vector2(0.06f, 0.6f), new Vector2(0.44f, 0.6f), new Vector2(0.3f, 1f),
            new Vector2(0.94f, 0.36f), new Vector2(0.56f, 0.36f), new Vector2(0.78f, 0f),
        };

        private static void DrawBolt(MeshGenerationContext ctx, Color color)
        {
            var r = ctx.visualElement.contentRect;
            var p = ctx.painter2D;
            p.BeginPath();
            for (int i = 0; i < BoltShape.Length; i++)
            {
                var at = new Vector2(r.x + BoltShape[i].x * r.width, r.y + BoltShape[i].y * r.height);
                if (i == 0) p.MoveTo(at);
                else p.LineTo(at);
            }
            p.ClosePath();
            p.lineJoin = LineJoin.Round;
            p.lineWidth = 5f;
            p.strokeColor = new Color(13f / 255f, 11f / 255f, 22f / 255f);
            p.Stroke();
            p.fillColor = color;
            p.Fill();
        }

        //  GameObject를 껐다 켜면 UIDocument가 트리를 새로 지어 잡아 둔 요소가 끊긴다 — 켠 채 숨긴다.
        private static void Hide(Item item)
        {
            item.Active = false;
            item.Box.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
            foreach (var i in items)
            {
                if (i.Go != null) BrickWallLook.Kill(i.Go);
            }
            items.Clear();
        }
    }
}
