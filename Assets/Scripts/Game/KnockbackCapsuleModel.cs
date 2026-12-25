using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 뽑기 캡슐 모양 — 색 있는 뚜껑에 비치는 별, 같은 색을 연하게 한 아래 그릇, 가운데 크림색 띠, 어두운 테두리, 바닥의 색 빛.
    /// 에셋 파일 없이 <see cref="KnockbackShapes"/>로 짓는다. 크기는 반지름 1 기준이고 부르는 쪽이 줄인다.
    /// </summary>
    public sealed class KnockbackCapsuleModel
    {
        private static readonly Color Ink = KnockbackTheme.Hex(0x2A1250);
        public static readonly Color StarColor = KnockbackTheme.Hex(0xFFF3B0);
        private static readonly Color Cream = KnockbackTheme.Hex(0xFFF8E8);
        private const float TiltDegrees = 38f;
        private const float RockDegrees = 11f;

        public GameObject Root { get; private set; }
        /// <summary>몸통(눌림·크기를 여기에 준다). 원점은 바닥에 닿는 점.</summary>
        public Transform Body { get; private set; }
        /// <summary>까딱이는 부분(뚜껑·그릇·띠·별).</summary>
        public Transform Shell { get; private set; }
        public Transform Glow { get; private set; }

        public static KnockbackCapsuleModel Build(KnockbackShapes s, Transform parent, string name, Color color, float radius)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var m = new KnockbackCapsuleModel { Root = root };

            Color soft = color; soft.a = 0.30f;
            Color rim = color; rim.a = 0.85f;
            var glow = new GameObject("Glow").transform;
            glow.SetParent(root.transform, false);
            KnockbackShapes.Piece(s.FlatRing(0f, 40), glow, new Vector3(0f, 0.03f, 0f), Vector3.one * radius * 1.35f, s.Clear(soft), name: "Light");
            KnockbackShapes.Piece(s.FlatRing(0.88f, 40), glow, new Vector3(0f, 0.035f, 0f), Vector3.one * radius * 1.35f, s.Clear(rim), name: "Rim");
            m.Glow = glow;

            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            m.Body = body;
            var center = new GameObject("Center").transform;
            center.SetParent(body, false);
            center.localPosition = new Vector3(0f, radius, 0f);
            center.localScale = Vector3.one * radius;

            KnockbackShapes.Prim(PrimitiveType.Sphere, center, Vector3.zero, Vector3.one * 2.16f, s.Outline(Ink)).name = "Outline";

            var shell = new GameObject("Shell").transform;
            shell.SetParent(center, false);
            m.Shell = shell;
            Color glass = Color.Lerp(color, Color.white, 0.1f); glass.a = 0.5f;
            KnockbackShapes.Piece(s.Dome(), shell, Vector3.zero, Vector3.one, s.Unlit(BowlColor(color)), Quaternion.Euler(180f, 0f, 0f), "Bowl");
            KnockbackShapes.Piece(s.FlatRing(0f, 32), shell, new Vector3(0f, 0.03f, 0f), Vector3.one * 0.94f, s.Unlit(Color.Lerp(color, Ink, 0.12f)), name: "Floor");
            KnockbackShapes.Piece(s.Star(), shell, new Vector3(0.06f, 0.7f, -0.66f), new Vector3(0.4f, 0.08f, 0.4f), s.Unlit(StarColor), Quaternion.Euler(-43f, 0f, 0f), "Star");
            KnockbackShapes.Piece(s.Dome(), shell, Vector3.zero, Vector3.one, s.Clear(glass), name: "Lid");
            KnockbackShapes.Piece(s.Torus(0.12f, 32, 8), shell, Vector3.zero, Vector3.one * 0.99f, s.Unlit(Cream), name: "Band");

            //  반짝임은 같이 까딱이지 않는다 — 빛은 제자리에 있다.
            Color shine = Color.white; shine.a = 0.9f;
            KnockbackShapes.Prim(PrimitiveType.Sphere, center, new Vector3(-0.42f, 0.78f, 0.22f), new Vector3(0.42f, 0.16f, 0.26f), s.Clear(shine),
                                 Quaternion.Euler(12f, -28f, 26f)).name = "Shine";
            return m;
        }

        public static Color BowlColor(Color lid) => Color.Lerp(lid, Color.white, 0.62f);

        /// <summary>눕힌 채로 까딱인다 — 위에서 봐도 뚜껑과 그릇이 반반 보인다. 빙글 돌리면 어느 순간 한 색 공으로만 보인다.</summary>
        public void SetRock(float phase)
            => Shell.localRotation = Quaternion.Euler(TiltDegrees + 4f * Mathf.Sin(phase * 1.7f), 0f, RockDegrees * Mathf.Sin(phase));
    }
}
