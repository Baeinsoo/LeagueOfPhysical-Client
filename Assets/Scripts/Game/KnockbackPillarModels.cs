using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 테마별 기둥 모양. 크기는 반지름 1 m 기둥 기준이고, 부르는 쪽이 실제 반지름만큼 키운다.
    /// 움직이는 부분(불꽃·구슬·집게·버튼·동전·샌드백)은 <paramref name="animate"/>에 (지금 시각 → 자세) 함수로 넣는다.
    /// </summary>
    public static class KnockbackPillarModels
    {
        private static readonly Color Outline = KnockbackTheme.Hex(0x2A1250);

        public static void Build(KnockbackTheme theme, int index, ulong seed, KnockbackShapes shapes, Transform parent,
                                 List<Action<float>> animate)
        {
            if (theme.Kind == KnockbackThemeKind.Lava) Obelisk(shapes, parent, animate, index);
            else if (theme.Kind == KnockbackThemeKind.Arcade)
            {
                switch (KnockbackTheme.ArcadePillarKind(index, seed))
                {
                    case 0: Gumball(shapes, parent, animate, index); break;
                    case 1: ClawMachine(shapes, parent, animate, index); break;
                    case 2: RhythmButtons(shapes, parent, animate, index); break;
                    case 3: CoinTower(shapes, parent, animate, index); break;
                    default: PunchMachine(shapes, parent, animate, index); break;
                }
            }
        }

        // 용암: 돌 받침 + 네모 오벨리스크 + 주황 빛줄 + 꼭대기 화로 불꽃.
        private static void Obelisk(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            KnockbackShapes.Piece(s.Frustum(1f, 1f, 8), p, Vector3.zero, new Vector3(1f, 0.3f, 1f), s.Lit(KnockbackTheme.Hex(0x4A3D37)));
            KnockbackShapes.Piece(s.Frustum(0.85f, 0.55f, 4), p, new Vector3(0f, 0.25f, 0f), new Vector3(1f, 2.6f, 1f),
                                  s.Lit(KnockbackTheme.Hex(0x3D332E)), Quaternion.Euler(0f, 45f, 0f));
            var glow = s.Unlit(KnockbackTheme.Hex(0xFF8A2A));
            foreach (float side in new[] { 1f, -1f })
            {
                KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 1.5f, 0.52f * side), new Vector3(0.08f, 1.6f, 0.03f), glow,
                                     Quaternion.Euler(-6f * side, 0f, 0f));
                KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0.52f * side, 1.5f, 0f), new Vector3(0.03f, 1.6f, 0.08f), glow,
                                     Quaternion.Euler(0f, 0f, 6f * side));
            }
            KnockbackShapes.Piece(s.Frustum(0.3f, 0.55f, 10), p, new Vector3(0f, 2.82f, 0f), new Vector3(1f, 0.35f, 1f),
                                  s.Lit(KnockbackTheme.Hex(0x2B2421)));
            var flame = KnockbackShapes.Piece(s.Frustum(0.35f, 0f, 8), p, new Vector3(0f, 3.12f, 0f), Vector3.one,
                                              s.Clear(new Color(1f, 0.70f, 0.28f, 0.9f)));
            var inner = KnockbackShapes.Piece(s.Frustum(0.2f, 0f, 8), p, new Vector3(0f, 3.12f, 0f), new Vector3(1f, 0.6f, 1f),
                                              s.Unlit(KnockbackTheme.Hex(0xFFF1A8)));
            float ph = index * 1.7f;
            animate.Add(t =>
            {
                float f = 1f + Mathf.Sin(t * 17f + ph) * 0.12f + Mathf.Sin(t * 29f + ph * 2f) * 0.08f;
                flame.transform.localScale = new Vector3(f, 0.9f * 1.1f * f, f);
                inner.transform.localScale = new Vector3(2f - f, 0.6f * (2f - f), 2f - f);
            });
        }

        // 오락실 공통: 바닥 흰 고리(색이 돈다).
        private static Material Base(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            var ringMat = s.Fresh(Color.white);
            KnockbackShapes.Piece(s.Torus(0.07f, 32, 6), p, new Vector3(0f, 0.05f, 0f), Vector3.one * 1.08f, ringMat);
            float ph = index * 0.13f;
            animate.Add(t => ringMat.color = KnockbackTheme.FromHsl(Mathf.Repeat(t * 0.25f + ph, 1f), 0.9f, 0.72f));
            return ringMat;
        }

        private static Color Pastel(int i) => Color.Lerp(KnockbackTheme.Rainbow[((i % 6) + 6) % 6], Color.white, 0.45f);

        private static void Gumball(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            Base(s, p, animate, index);
            KnockbackShapes.Piece(s.Frustum(1f, 0.9f, 20), p, Vector3.zero, new Vector3(1f, 1.3f, 1f), s.Lit(Pastel(index)));
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 0.75f, 0.92f), new Vector3(0.5f, 0.32f, 0.06f), s.Lit(Color.white));
            KnockbackShapes.Prim(PrimitiveType.Cylinder, p, new Vector3(0.38f, 0.42f, 0.95f), new Vector3(0.16f, 0.05f, 0.16f),
                                 s.Lit(Outline), Quaternion.Euler(90f, 0f, 0f));
            KnockbackShapes.Prim(PrimitiveType.Sphere, p, new Vector3(0f, 2.05f, 0f), Vector3.one * 1.84f, s.Clear(new Color(1f, 1f, 1f, 0.35f)));
            var balls = new GameObject("Balls").transform;
            balls.SetParent(p, false);
            balls.localPosition = new Vector3(0f, 1.8f, 0f);
            for (int k = 0; k < 9; k++)
            {
                float a = k * 2.4f;
                KnockbackShapes.Prim(PrimitiveType.Sphere, balls, new Vector3(Mathf.Cos(a) * 0.5f, (k % 3) * 0.28f, Mathf.Sin(a) * 0.5f),
                                     Vector3.one * 0.48f, s.Lit(KnockbackTheme.Rainbow[k % 6]));
            }
            KnockbackShapes.Piece(s.Frustum(0.5f, 0.42f, 16), p, new Vector3(0f, 2.86f, 0f), new Vector3(1f, 0.28f, 1f), s.Lit(Pastel(index + 3)));
            KnockbackShapes.Prim(PrimitiveType.Sphere, p, new Vector3(0f, 3.25f, 0f), Vector3.one * 0.4f, s.Unlit(Color.white));
            animate.Add(t => balls.localRotation = Quaternion.Euler(0f, t * 40f, 0f));
        }

        private static void ClawMachine(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            Base(s, p, animate, index);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 0.5f, 0f), new Vector3(1.36f, 1f, 1.36f), s.Lit(Pastel(index)));
            for (int k = 0; k < 4; k++)
            {
                float x = (k & 1) == 0 ? -0.62f : 0.62f, z = k < 2 ? -0.62f : 0.62f;
                KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(x, 1.95f, z), new Vector3(0.12f, 1.9f, 0.12f),
                                     s.Lit(KnockbackTheme.Rainbow[k % 6]));
            }
            var bar = s.Lit(Color.white);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 2.9f, -0.62f), new Vector3(1.36f, 0.12f, 0.12f), bar);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 2.9f, 0.62f), new Vector3(1.36f, 0.12f, 0.12f), bar);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(-0.62f, 2.9f, 0f), new Vector3(0.12f, 0.12f, 1.36f), bar);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0.62f, 2.9f, 0f), new Vector3(0.12f, 0.12f, 1.36f), bar);
            for (int k = 0; k < 4; k++)
                KnockbackShapes.Prim(PrimitiveType.Sphere, p, new Vector3(-0.3f + (k & 1) * 0.6f, 1.22f, -0.28f + (k >> 1) * 0.56f),
                                     Vector3.one * 0.4f, s.Lit(KnockbackTheme.Rainbow[(k + index) % 6]));
            var claw = new GameObject("Claw").transform;
            claw.SetParent(p, false);
            KnockbackShapes.Prim(PrimitiveType.Cube, claw, new Vector3(0f, 0.45f, 0f), new Vector3(0.04f, 0.9f, 0.04f), s.Lit(Color.white));
            for (int k = 0; k < 3; k++)
                KnockbackShapes.Prim(PrimitiveType.Cube, claw, new Vector3(Mathf.Cos(k * 2.1f) * 0.12f, 0f, Mathf.Sin(k * 2.1f) * 0.12f),
                                     new Vector3(0.05f, 0.22f, 0.05f), s.Lit(KnockbackTheme.Hex(0xFFE45A)),
                                     Quaternion.Euler(Mathf.Sin(k * 2.1f) * 25f, 0f, -Mathf.Cos(k * 2.1f) * 25f));
            animate.Add(t => claw.localPosition = new Vector3(Mathf.Sin(1.3f * t) * 0.45f, 1.95f, Mathf.Sin(0.9f * t) * 0.3f));
        }

        private static void RhythmButtons(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            Base(s, p, animate, index);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 0.75f, 0f), new Vector3(1.36f, 1.5f, 1.36f), s.Lit(Pastel(index)));
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 1.53f, 0f), new Vector3(1.3f, 0.06f, 1.3f), s.Lit(Outline));
            var buttons = new Transform[4];
            var bright = new Material[4];
            for (int k = 0; k < 4; k++)
            {
                bright[k] = s.Fresh(KnockbackTheme.Rainbow[k] * 0.85f);
                buttons[k] = KnockbackShapes.Prim(PrimitiveType.Cylinder, p, new Vector3(-0.3f + (k & 1) * 0.6f, 1.64f, -0.3f + (k >> 1) * 0.6f),
                                                  new Vector3(0.48f, 0.08f, 0.48f), bright[k]).transform;
            }
            var screen = s.Fresh(KnockbackTheme.Hex(0x6FF3FF));
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 2.2f, -0.62f), new Vector3(1.3f, 1.1f, 0.12f), s.Lit(Pastel(index + 2)));
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 2.2f, -0.55f), new Vector3(1.05f, 0.8f, 0.02f), screen);
            animate.Add(t =>
            {
                int on = Mathf.FloorToInt(t * 3.2f) % 4;
                for (int k = 0; k < 4; k++)
                {
                    var lp = buttons[k].localPosition;
                    lp.y = k == on ? 1.6f : 1.66f;
                    buttons[k].localPosition = lp;
                    bright[k].color = k == on ? Color.white : KnockbackTheme.Rainbow[k] * 0.85f;
                }
                screen.color = KnockbackTheme.FromHsl(Mathf.Repeat(0.5f + Mathf.Sin(t) * 0.05f, 1f), 0.9f, 0.6f);
            });
        }

        private static void CoinTower(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            Base(s, p, animate, index);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 1.05f, 0f), new Vector3(1.36f, 2.1f, 1.36f), s.Lit(Pastel(index)));
            var band = s.Fresh(Color.white);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 1.36f, 0f), new Vector3(1.4f, 0.16f, 1.4f), band);
            KnockbackShapes.Prim(PrimitiveType.Cube, p, new Vector3(0f, 1.2f, 0.69f), new Vector3(0.5f, 0.08f, 0.04f), s.Lit(Outline));
            var coin = KnockbackShapes.Prim(PrimitiveType.Cylinder, p, new Vector3(0f, 2.95f, 0f), new Vector3(1.44f, 0.1f, 1.44f),
                                            s.Lit(KnockbackTheme.Hex(0xFFE45A)), Quaternion.Euler(90f, 0f, 0f)).transform;
            KnockbackShapes.Prim(PrimitiveType.Cube, coin, new Vector3(0f, 1.05f, 0f), new Vector3(0.3f, 0.2f, 0.5f), s.Unlit(Color.white));
            float ph = index * 0.13f;
            animate.Add(t =>
            {
                coin.localRotation = Quaternion.Euler(0f, t * 90f, 0f) * Quaternion.Euler(90f, 0f, 0f);
                coin.localPosition = new Vector3(0f, 2.95f + Mathf.Sin(t * 2f) * 0.08f, 0f);
                band.color = KnockbackTheme.FromHsl(Mathf.Repeat(t * 0.25f + ph, 1f), 0.9f, 0.72f);
            });
        }

        private static void PunchMachine(KnockbackShapes s, Transform p, List<Action<float>> animate, int index)
        {
            Base(s, p, animate, index);
            KnockbackShapes.Piece(s.Frustum(0.95f, 0.75f, 20), p, Vector3.zero, new Vector3(1f, 2.2f, 1f), s.Lit(Pastel(index)));
            var ring = s.Fresh(Color.white);
            KnockbackShapes.Piece(s.Torus(0.1f, 32, 6), p, new Vector3(0f, 1.5f, 0f), Vector3.one * 0.88f, ring);
            KnockbackShapes.Prim(PrimitiveType.Cylinder, p, new Vector3(0f, 2.24f, 0f), new Vector3(1.4f, 0.04f, 1.4f), s.Lit(Color.white));
            var pivot = new GameObject("BagPivot").transform;
            pivot.SetParent(p, false);
            pivot.localPosition = new Vector3(0f, 3.4f, 0f);
            KnockbackShapes.Prim(PrimitiveType.Cylinder, pivot, new Vector3(0f, -0.3f, 0f), new Vector3(0.05f, 0.3f, 0.05f), s.Lit(Outline));
            KnockbackShapes.Prim(PrimitiveType.Sphere, pivot, new Vector3(0f, -0.85f, 0f), new Vector3(0.84f, 1.1f, 0.84f),
                                 s.Lit(KnockbackTheme.Hex(0xFF5FA2)));
            float ph = index * 0.13f;
            animate.Add(t =>
            {
                pivot.localRotation = Quaternion.Euler(Mathf.Sin(t * 2.3f + ph * 9f) * 18f, 0f, Mathf.Sin(t * 1.7f) * 12f);
                ring.color = KnockbackTheme.FromHsl(Mathf.Repeat(t * 0.25f + ph, 1f), 0.9f, 0.72f);
            });
        }
    }
}
