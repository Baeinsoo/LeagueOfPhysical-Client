using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 콤보 숫자 뒤의 장독 뚜껑. 둘레 심지가 남은 시간만큼 타들어 가고, 이어 터뜨릴 때마다 금이 가고, 끊기면 여섯 조각으로 떨어진다.
    /// 값만 받아 그리고 규칙은 모른다. 숫자는 이 위에 따로 얹는다.
    /// </summary>
    [UxmlElement]
    public partial class ComboLidElement : VisualElement
    {
        public struct Look
        {
            /// <summary>콤보가 살아 있나. 아니면 떨어지는 조각만 그린다.</summary>
            public bool On;
            public float Time;
            /// <summary>남은 심지, 곧 꺼지는 정도, 막 오른 정도, 막 터뜨린 정도(모두 0~1).</summary>
            public float Fuse, Heat, Hit, Slam;
            /// <summary>다음 한 방에 여러 층이 깨지거나 방금 깼다.</summary>
            public bool Hot;
            public int Cracks;
            /// <summary>끊긴 뒤 조각이 떨어진 정도(0~1). 1이면 다 떨어져 없다.</summary>
            public float Broken;
        }

        private const float LidRadius = 73f, CordRadius = 86f, SparkRadius = 79f, GlowRadius = 135f;
        private const int CrackSteps = 3, Crumbs = 6;
        private const float FullTurn = 360f;

        private static readonly Color Cream = BrickWallLook.Hex("#ffe9c4"), Ember = BrickWallLook.Hex("#ff7a3a"), Bed = BrickWallLook.Hex("#1c1026");
        private static readonly Color Amber = BrickWallLook.Hex("#ffb347"), SparkOrange = BrickWallLook.Hex("#ff8a2a"), SparkWhite = BrickWallLook.Hex("#fff2c0");
        private static readonly Color CrackDim = BrickWallLook.Hex("#f0a24a"), CrackBright = BrickWallLook.Hex("#fff0c8");
        private static readonly Color Dead = new Color(0.62f, 0.60f, 0.70f, 1f);

        //  장식 하나 = (가로, 세로, 크기, 기울기). 심지를 가리지 않게 테두리 안쪽에 둔다.
        private static readonly (float X, float Y, float Radius, float Turn)[] Clouds = { (6f, 60f, 27f, -6f), (-57f, -24f, 20f, -62f) };

        private readonly Texture2D[] cracks = new Texture2D[CrackSteps];
        private Texture2D lid, cord, bed, glow, cloud;
        private Look look = new Look { Broken = 1f };
        private Vector2 middle;
        private float size = 1f;

        public ComboLidElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
            RegisterCallback<AttachToPanelEvent>(_ => MakeArt());
            RegisterCallback<DetachFromPanelEvent>(_ => DropArt());
        }

        public void Draw(in Look value)
        {
            look = value;
            MarkDirtyRepaint();
        }

        private void MakeArt()
        {
            if (lid != null) return;
            lid = BrickJarTextures.Lid();
            cord = BrickJarTextures.Cord();
            bed = BrickJarTextures.CordBed();
            glow = BrickJarTextures.Glow();
            cloud = BrickJarTextures.LidCloud();
            for (int i = 0; i < CrackSteps; i++) cracks[i] = BrickJarTextures.LidCrack(i);
        }

        private void DropArt()
        {
            foreach (var t in new[] { lid, cord, bed, glow, cloud }) BrickWallLook.Kill(t);
            foreach (var t in cracks) BrickWallLook.Kill(t);
            lid = cord = bed = glow = cloud = null;
            System.Array.Clear(cracks, 0, CrackSteps);
        }

        private void Paint(MeshGenerationContext context)
        {
            if (lid == null) return;
            middle = contentRect.center;
            size = 1f;
            if (look.Broken < 1f) PaintCrumbs(context);
            if (look.On) PaintLid(context);
        }

        private void PaintLid(MeshGenerationContext context)
        {
            float t = look.Time, beat = Mathf.Sin(t * 12f);
            size = (1f + 0.06f * look.Cracks) * (1f + 0.14f * look.Hit + 0.30f * look.Slam) * (look.Hot ? 1.05f + 0.02f * Mathf.Sin(t * 16f) : 1f);
            //  곧 꺼질 때 바르르 떤다.
            middle += new Vector2(Mathf.Sin(t * 71f), Mathf.Sin(t * 93f)) * (look.Heat * 2.6f);

            Disc(context, glow, GlowRadius, Fade(Amber, look.Hot ? 0.55f + 0.2f * beat : 0.16f * look.Cracks + 0.3f * look.Slam));
            Disc(context, bed, CordRadius, Bed);
            Pie(context, cord, CordRadius, 0f, FullTurn * look.Fuse, Color.Lerp(Cream, Ember, look.Heat), Vector2.zero, 0f);
            Disc(context, lid, LidRadius, Color.white);
            var glint = Color.Lerp(CrackDim, CrackBright, Mathf.Max(look.Slam, look.Hot ? 0.55f + 0.45f * beat : 0.15f + 0.2f * look.Hit));
            for (int i = 0; i < Mathf.Min(CrackSteps, look.Cracks); i++) Disc(context, cracks[i], LidRadius, glint);
            foreach (var (x, y, radius, turn) in Clouds) Pie(context, cloud, radius, 0f, FullTurn, Color.white, new Vector2(x, y), turn);

            //  칠 때마다 옅게 한 번 퍼지는 고리. 진하면 문제를 읽는 눈이 끌려간다.
            float spread = 1f - Mathf.Sqrt(look.Hit);
            if (look.Hit > 0f) Disc(context, cord, CordRadius * (1f + 0.45f * spread), Fade(Cream, 0.3f * (1f - spread)));
            if (look.Fuse > 0.02f && look.Fuse < 1f) PaintSpark(context, t);
        }

        private void PaintSpark(MeshGenerationContext context, float t)
        {
            float angle = FullTurn * look.Fuse * Mathf.Deg2Rad, grow = 0.85f + 0.25f * Mathf.Sin(t * 47f) + 0.5f * look.Heat;
            var at = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * SparkRadius;
            Pie(context, glow, 33f * grow, 0f, FullTurn, SparkOrange, at, 0f);
            const int Points = 6;
            var mesh = context.Allocate(Points * 2 + 1, Points * 6);
            mesh.SetNextVertex(new Vertex { position = Spot(at), tint = SparkWhite });
            for (int i = 0; i < Points * 2; i++)
            {
                float a = i * Mathf.PI / Points + t * 7f, reach = (i % 2 == 0 ? 15f : 5.5f) * grow;
                mesh.SetNextVertex(new Vertex { position = Spot(at + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * reach), tint = SparkWhite });
            }
            Fan(mesh, Points * 2, true);
        }

        private void PaintCrumbs(MeshGenerationContext context)
        {
            float b = look.Broken * BrickWallHudViewModel.LostSeconds;
            var tint = Fade(Dead, Mathf.Clamp01((1f - look.Broken) * 3f));
            for (int i = 0; i < Crumbs; i++)
            {
                const float Slice = FullTurn / Crumbs;
                float away = (i + 0.5f) * Slice * Mathf.Deg2Rad, speed = 100f + i * 37 % 60;
                var fly = new Vector2(Mathf.Sin(away) * speed, -Mathf.Cos(away) * 90f - speed * 0.8f) * b + Vector2.up * (620f * b * b);
                Pie(context, lid, LidRadius, i * Slice, Slice, tint, fly, (i % 2 * 2 - 1) * 190f * b);
            }
        }

        private static Color Fade(Color c, float alpha)
        {
            c.a = Mathf.Clamp01(alpha);
            return c;
        }

        private Vector3 Spot(Vector2 at) => new Vector3(middle.x + at.x * size, middle.y + at.y * size, Vertex.nearZ);

        private void Disc(MeshGenerationContext context, Texture2D art, float radius, Color tint)
        {
            if (tint.a > 0f) Pie(context, art, radius, 0f, FullTurn, tint, Vector2.zero, 0f);
        }

        //  그림을 부채꼴로 오려 그린다. 각도는 위(12시)에서 시계 방향, turn은 제자리 회전.
        private void Pie(MeshGenerationContext context, Texture2D art, float radius, float from, float sweep, Color tint, Vector2 at, float turn)
        {
            int steps = Mathf.CeilToInt(sweep / 7.5f);
            if (steps <= 0) return;
            var mesh = context.Allocate(steps + 2, steps * 3, art);
            float cos = Mathf.Cos(turn * Mathf.Deg2Rad), sin = Mathf.Sin(turn * Mathf.Deg2Rad);
            for (int i = -1; i <= steps; i++)
            {
                float a = (from + sweep * Mathf.Max(0, i) / steps) * Mathf.Deg2Rad;
                var p = i < 0 ? Vector2.zero : new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                var turned = new Vector2(p.x * cos - p.y * sin, p.x * sin + p.y * cos) * radius;
                mesh.SetNextVertex(new Vertex
                {
                    position = Spot(at + turned), tint = tint, uv = new Vector2((1f + p.x) * 0.5f, (1f - p.y) * 0.5f),
                });
            }
            Fan(mesh, steps, false);
        }

        private static void Fan(MeshWriteData mesh, int steps, bool closed)
        {
            for (int i = 0; i < steps; i++)
            {
                mesh.SetNextIndex(0);
                mesh.SetNextIndex((ushort)(i + 1));
                mesh.SetNextIndex((ushort)(closed && i == steps - 1 ? 1 : i + 2));
            }
        }
    }
}
