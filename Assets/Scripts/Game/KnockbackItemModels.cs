using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 바닥 아이템 모양을 기본 도형으로 짓는다(에셋 없음). 이름을 몰라도 모양으로 읽히게:
    /// 속도 = 날개 달린 신발, 사거리 = 조준경, 탄 +1 = 탄알 세 개, 되살아남 = 원판 턱을 넘어 돌아오는 U턴 화살표, 폭탄 = 심지 폭탄.
    /// 가운데가 원점, 크기는 대략 지름 1m 안. 바닥 아이템과 HUD 아이콘이 같은 모양을 쓴다.
    /// </summary>
    public static class KnockbackItemModels
    {
        /// <summary>폭탄 심지 끝 불꽃 — 보는 쪽이 깜박이게 한다.</summary>
        public const string SparkName = "Spark";

        public static GameObject Build(KnockbackItemKind kind, KnockbackShapes shapes, Transform parent)
        {
            var root = new GameObject($"ItemModel_{kind}");
            root.transform.SetParent(parent, false);
            switch (kind)
            {
                case KnockbackItemKind.Speed: WingedShoe(shapes, root.transform); break;
                case KnockbackItemKind.Range: Scope(shapes, root.transform); break;
                case KnockbackItemKind.Ammo: Bullets(shapes, root.transform); break;
                case KnockbackItemKind.OneUp: ComeBackArrow(shapes, root.transform); break;
                default: Bomb(shapes, root.transform); break;
            }
            return root;
        }

        private static void WingedShoe(KnockbackShapes shapes, Transform t)
        {
            var sole = shapes.Lit(Color.white);
            var upper = shapes.Lit(new Color(0.25f, 0.75f, 1f));
            var wing = shapes.Lit(new Color(0.96f, 0.97f, 1f));
            var P = PrimitiveType.Cube;
            KnockbackShapes.Prim(P, t, new Vector3(0.02f, -0.2f, 0f), new Vector3(0.66f, 0.09f, 0.3f), sole);
            KnockbackShapes.Prim(PrimitiveType.Sphere, t, new Vector3(0.17f, -0.1f, 0f), new Vector3(0.34f, 0.22f, 0.28f), upper);
            KnockbackShapes.Prim(PrimitiveType.Capsule, t, new Vector3(-0.08f, -0.06f, 0f), new Vector3(0.28f, 0.2f, 0.28f), upper,
                                 Quaternion.Euler(0f, 0f, 90f));
            KnockbackShapes.Prim(PrimitiveType.Cylinder, t, new Vector3(-0.16f, 0.08f, 0f), new Vector3(0.26f, 0.12f, 0.26f), upper);
            //  발목 양옆에 깃털 셋씩 — 뒤로 비스듬히 펼친 날개.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 3; i++)
                {
                    float angle = 20f + i * 22f;
                    float length = 0.42f - i * 0.07f;
                    var rot = Quaternion.Euler(0f, 0f, angle);
                    var center = new Vector3(-0.2f, 0.12f, side * 0.17f) + rot * new Vector3(-length * 0.5f, 0f, 0f);
                    KnockbackShapes.Prim(PrimitiveType.Sphere, t, center, new Vector3(length, 0.09f, 0.04f), wing, rot);
                }
            }
        }

        private static void Scope(KnockbackShapes shapes, Transform t)
        {
            var frame = shapes.Lit(new Color(0.35f, 0.95f, 0.45f));
            var line = shapes.Lit(new Color(0.12f, 0.3f, 0.14f));
            var dot = shapes.Unlit(new Color(1f, 0.25f, 0.2f));
            //  세운 고리(도넛을 일으켜 세운다) 안에 십자선, 가운데 빨간 점.
            KnockbackShapes.Piece(shapes.Torus(0.14f), t, Vector3.zero, Vector3.one * 0.4f, frame, Quaternion.Euler(90f, 0f, 0f), "Ring");
            KnockbackShapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.22f, 0f), new Vector3(0.05f, 0.22f, 0.05f), line);
            KnockbackShapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, -0.22f, 0f), new Vector3(0.05f, 0.22f, 0.05f), line);
            KnockbackShapes.Prim(PrimitiveType.Cube, t, new Vector3(0.22f, 0f, 0f), new Vector3(0.22f, 0.05f, 0.05f), line);
            KnockbackShapes.Prim(PrimitiveType.Cube, t, new Vector3(-0.22f, 0f, 0f), new Vector3(0.22f, 0.05f, 0.05f), line);
            KnockbackShapes.Prim(PrimitiveType.Sphere, t, Vector3.zero, Vector3.one * 0.1f, dot);
        }

        private static void Bullets(KnockbackShapes shapes, Transform t)
        {
            var casing = shapes.Lit(new Color(1f, 0.78f, 0.2f));
            var tip = shapes.Lit(new Color(0.85f, 0.45f, 0.2f));
            var rim = shapes.Lit(new Color(0.7f, 0.5f, 0.12f));
            var cone = shapes.Frustum(0.5f, 0f, 16);
            for (int i = -1; i <= 1; i++)
            {
                float lift = i == 0 ? 0.06f : 0f;
                var at = new Vector3(i * 0.25f, lift - 0.12f, 0f);
                KnockbackShapes.Prim(PrimitiveType.Cylinder, t, at, new Vector3(0.2f, 0.18f, 0.2f), casing);
                KnockbackShapes.Prim(PrimitiveType.Cylinder, t, at + new Vector3(0f, -0.18f, 0f), new Vector3(0.22f, 0.02f, 0.22f), rim);
                KnockbackShapes.Piece(cone, t, at + new Vector3(0f, 0.18f, 0f), new Vector3(0.2f, 0.22f, 0.2f), tip, null, "Tip");
            }
        }

        private static void ComeBackArrow(KnockbackShapes shapes, Transform t)
        {
            var disc = shapes.Lit(new Color(0.85f, 0.82f, 0.9f));
            var arrow = shapes.Lit(new Color(1f, 0.45f, 0.75f));
            //  원판 가장자리(왼쪽 판자)와 그 턱 밖 아래에서 올라와 턱을 넘어 안쪽을 가리키는 화살표 — "떨어져도 돌아온다".
            KnockbackShapes.Prim(PrimitiveType.Cube, t, new Vector3(-0.2f, -0.02f, 0f), new Vector3(0.5f, 0.07f, 0.16f), disc);
            var path = new[]
            {
                new Vector3(0.3f, -0.46f, 0f), new Vector3(0.38f, -0.24f, 0f), new Vector3(0.37f, 0.0f, 0f),
                new Vector3(0.27f, 0.16f, 0f), new Vector3(0.1f, 0.2f, 0f),
            };
            for (int i = 0; i + 1 < path.Length; i++) Segment(t, path[i], path[i + 1], 0.13f, arrow);
            //  화살촉: 원뿔을 눕혀 안쪽(왼쪽)을 가리킨다.
            KnockbackShapes.Piece(shapes.Frustum(0.5f, 0f, 16), t, path[path.Length - 1], new Vector3(0.34f, 0.3f, 0.34f), arrow,
                                  Quaternion.Euler(0f, 0f, 90f), "Head");
        }

        private static void Bomb(KnockbackShapes shapes, Transform t)
        {
            var body = shapes.Lit(new Color(0.14f, 0.14f, 0.18f));
            var cap = shapes.Lit(new Color(0.45f, 0.45f, 0.5f));
            var fuse = shapes.Lit(new Color(0.75f, 0.6f, 0.4f));
            KnockbackShapes.Prim(PrimitiveType.Sphere, t, new Vector3(0f, -0.08f, 0f), Vector3.one * 0.56f, body);
            //  반짝이는 자리 — 검은 공이 맨들맨들해 보이게.
            KnockbackShapes.Prim(PrimitiveType.Sphere, t, new Vector3(-0.12f, 0.06f, -0.2f), Vector3.one * 0.08f, shapes.Unlit(Color.white));
            KnockbackShapes.Prim(PrimitiveType.Cylinder, t, new Vector3(0f, 0.22f, 0f), new Vector3(0.18f, 0.05f, 0.18f), cap);
            var a = new Vector3(0f, 0.26f, 0f);
            var b = new Vector3(0.08f, 0.36f, 0f);
            var c = new Vector3(0.16f, 0.4f, 0f);
            Segment(t, a, b, 0.04f, fuse);
            Segment(t, b, c, 0.04f, fuse);
            var spark = KnockbackShapes.Prim(PrimitiveType.Sphere, t, c + new Vector3(0.02f, 0.02f, 0f), Vector3.one * 0.12f,
                                             shapes.Unlit(new Color(1f, 0.55f, 0.1f)));
            spark.name = SparkName;
            KnockbackShapes.Prim(PrimitiveType.Sphere, spark.transform, Vector3.zero, Vector3.one * 0.55f, shapes.Unlit(new Color(1f, 0.95f, 0.6f)));
        }

        /// <summary>두 점을 잇는 캡슐 막대(굵기 = 지름).</summary>
        private static void Segment(Transform t, Vector3 from, Vector3 to, float thickness, Material material)
        {
            var dir = to - from;
            float length = dir.magnitude;
            //  캡슐은 y축으로 높이 2 — 양 끝 반구가 굵기만큼 겹쳐 이음매가 매끄럽다.
            KnockbackShapes.Prim(PrimitiveType.Capsule, t, (from + to) * 0.5f,
                                 new Vector3(thickness, (length + thickness) * 0.5f, thickness), material,
                                 Quaternion.FromToRotation(Vector3.up, dir));
        }
    }
}
