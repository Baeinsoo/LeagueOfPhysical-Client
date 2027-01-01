using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    // 상점과 장비 목록에 쓰는 2D 아이콘. 색과 모양은 장착에 쓰는 카탈로그에서 읽는다.
    internal sealed class CosmeticIcon : VisualElement
    {
        private readonly string _shape;
        private readonly Color _color;
        private readonly bool _wornAsOriginal;
        private static readonly Color Ink = new Color32(32, 19, 69, 255);

        public CosmeticIcon(LOP.MasterData.Cosmetic item)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("cosmetic-icon");
            string key = item.AssetKey ?? "";
            _shape = item.AssetKind;
            //  모자 칸의 기본은 "없음"이 아니라 "캐릭터가 원래 쓴 것"이다.
            _wornAsOriginal = item.Code == "hat_none";
            _color = new Color32(255, 195, 56, 255);
            if (_shape == "primitive" || _shape == "tint")
            {
                var parts = key.Split(':');
                if (_shape == "tint") _shape = item.Code.StartsWith("bottom_") ? "pants" : "shirt";
                else _shape = parts[0];
                foreach (var part in parts)
                    if (ColorUtility.TryParseHtmlString(part, out var c)) _color = c;
            }
            else if (_shape == "expression") _shape = key;
            else if (_shape == "banner") _shape = key;
            else if (_shape == "mount" && key.Contains("Blue")) _color = new Color32(64, 176, 255, 255);
            if (item.AssetKind == "text" && key.Length > 0)
            {
                var title = new Label(key) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("kit-title");
                title.AddToClassList("cosmetic-title");
                Add(title);
                return;
            }
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            float scale = Mathf.Min(contentRect.width, contentRect.height) / 100f;
            if (scale <= 0) return;
            var origin = contentRect.center - Vector2.one * (50 * scale);
            Vector2 V(float x, float y) => origin + new Vector2(x, y) * scale;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            void Finish(Color c, float line)
            {
                p.fillColor = c;
                p.Fill();
                if (line <= 0) return;
                p.lineWidth = line * scale;
                p.strokeColor = Ink;
                p.Stroke();
            }
            void Shape(Color c, float line, params float[] xy)
            {
                p.BeginPath();
                p.MoveTo(V(xy[0], xy[1]));
                for (int i = 2; i < xy.Length; i += 2) p.LineTo(V(xy[i], xy[i + 1]));
                p.ClosePath();
                Finish(c, line);
            }
            void Dot(float x, float y, float r, Color c, float line = 0)
            {
                p.BeginPath();
                p.Arc(V(x,y), r * scale, Angle.Degrees(0), Angle.Degrees(360));
                Finish(c,line);
            }
            var c = _color;
            var dark = Color.Lerp(c, Ink, .38f);
            var light = Color.Lerp(c, Color.white, .44f);
            switch (_shape)
            {
                case "shirt":
                    Shape(c, 4, 32,16, 42,15, 50,23, 58,15, 68,16, 92,37, 77,53, 69,46, 71,85, 29,85, 31,46, 23,53, 8,37);
                    Shape(dark,0, 32,72, 68,66, 69,82, 31,82);
                    Shape(light,0, 14,37, 34,20, 40,22, 18,41);
                    Shape(Color.white,0, 53,38, 64,38, 64,47, 59,51, 53,47);
                    break;
                case "pants":
                    Shape(c,4, 25,16, 75,16, 84,80, 56,84, 50,49, 44,84, 16,80);
                    Shape(light,0, 27,20, 73,20, 74,27, 26,27);
                    Shape(dark,0, 63,31, 73,30, 81,77, 71,78);
                    break;
                case "cube":
                    Shape(c,4, 19,30, 51,14, 82,27, 82,70, 50,86, 19,73);
                    Shape(light,2, 19,30, 51,14, 82,27, 50,44);
                    Shape(dark,2, 50,44, 82,27, 82,70, 50,86);
                    break;
                case "sphere":
                    Dot(50,50,34,dark,4); Dot(47,45,28,c); Dot(37,34,10,Color.white);
                    break;
                case "Normal":
                case "Cheer":
                    Dot(50,50,36,c,4);
                    Dot(36,42,4,Ink); Dot(64,42,4,Ink);
                    if (_shape == "Cheer") Shape(Ink,2, 32,56, 68,56, 60,69, 50,72, 40,69);
                    else Shape(Ink,1, 38,58, 50,62, 62,58, 51,66);
                    break;
                case "stripe":
                case "plain":
                    Shape(c,4, 22,15, 79,15, 79,85, 50,69, 22,85);
                    if (_shape == "stripe") Shape(dark,0, 24,51, 77,20, 77,39, 24,71);
                    break;
                case "mount":
                    Shape(light,3, 36,50, 4,27, 13,56, 36,69, 64,69, 87,56, 96,27, 64,50);
                    Dot(50,52,29,c,4); Dot(40,46,4,Ink); Dot(60,46,4,Ink);
                    Shape(new Color32(255,128,35,255),2, 41,54, 59,54, 50,62);
                    break;
                case "part":
                    Shape(dark,3, 6,40, 94,40, 94,56, 6,56);
                    Dot(31,49,21,c,4); Dot(69,49,21,c,4);
                    Dot(31,49,12,new Color32(64,176,255,255)); Dot(69,49,12,new Color32(64,176,255,255));
                    Dot(27,44,4,Color.white); Dot(65,44,4,Color.white);
                    break;
                case "none" when _wornAsOriginal:
                    Dot(50,38,18,light,4);
                    Shape(c,4, 18,88, 24,68, 38,60, 62,60, 76,68, 82,88);
                    break;
                default:
                    Dot(50,50,30,light,4); Shape(Ink,1, 27,68, 68,27, 73,32, 32,73);
                    break;
            }
        }
    }
}
