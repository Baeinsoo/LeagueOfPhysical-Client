using UnityEngine;

namespace LOP
{
    /// <summary>꼬리 그림의 모양 — 옅은 빛 띠 하나와 흰 속도선 세 줄의 양 끝(a = 머리 쪽, b = 꼬리 쪽).</summary>
    public readonly struct ShotTrailShape
    {
        public readonly Vector2 GlowHead, GlowTail;
        public readonly (Vector2 a, Vector2 b) Center, Left, Right;
        public readonly bool HasGlow, HasCenter, HasSides;

        public ShotTrailShape(Vector2 glowHead, Vector2 glowTail, (Vector2, Vector2) center, (Vector2, Vector2) left, (Vector2, Vector2) right,
                              bool hasGlow, bool hasCenter, bool hasSides)
        {
            GlowHead = glowHead; GlowTail = glowTail; Center = center; Left = left; Right = right;
            HasGlow = hasGlow; HasCenter = hasCenter; HasSides = hasSides;
        }
    }

    /// <summary>
    /// 탄 한 발의 꼬리 그림: 흰 속도선 세 줄(만화의 "슉")과 그 밑에 까는 옅은 빛 띠.
    /// 가운데 선은 장갑 바로 뒤에서 꼬리 끝까지, 양옆 선은 조금 더 뒤에서 시작해 짧게 끝난다.
    /// </summary>
    public sealed class KnockbackShotTrail
    {
        /// <summary>가운데 선이 머리(탄 중심)에서 떨어져 시작하는 거리(탄 지름 배). 장갑 주먹에 가려지지 않게.</summary>
        public const float CenterStart = 0.4f;
        /// <summary>양옆 선이 시작하는 거리(탄 지름 배).</summary>
        public const float SideStart = 0.7f;
        /// <summary>양옆 선이 가운데에서 비켜난 거리(탄 지름 배).</summary>
        public const float SideOffset = 0.38f;
        /// <summary>양옆 선의 길이 = 가운데 선 길이 × 이 값.</summary>
        public const float SideLength = 0.65f;

        public static ShotTrailShape Shape(Vector2 head, Vector2 tail, float diameter)
        {
            var back = tail - head;
            float length = back.magnitude;
            if (length < 1e-4f)
            {
                return default;
            }
            var dir = back / length;                      // 머리 → 꼬리
            var side = new Vector2(dir.y, -dir.x) * (diameter * SideOffset);   // 날아가는 방향의 왼쪽
            bool hasCenter = length > diameter * CenterStart;
            bool hasSides = length > diameter * SideStart;
            var centerA = head + dir * (diameter * CenterStart);
            var sideA = head + dir * (diameter * SideStart);
            var sideB = centerA + (tail - centerA) * SideLength;
            if (hasSides && Vector2.Dot(sideB - sideA, dir) <= 0f)
            {
                hasSides = false;
            }
            return new ShotTrailShape(head, tail, (centerA, tail), (sideA + side, sideB + side), (sideA - side, sideB - side),
                                      true, hasCenter, hasSides);
        }

        private static readonly AnimationCurve GlowWidth =
            new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.12f, 1f), new Keyframe(0.7f, 0.75f), new Keyframe(1f, 0.3f));
        private static readonly AnimationCurve LineWidth = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.6f));
        private static readonly Gradient CenterGradient = Fade(Color.white, Color.white, 1f, 0.9f, 0.4f);
        private static readonly Gradient SideGradient = Fade(Color.white, Color.white, 0.95f, 0.8f, 0.4f);
        private const int Points = 8;
        private const float GlowY = 0.94f;
        private const float LineY = 0.97f;

        /// <summary>머리 색 → 흰색으로 바뀌며 꼬리 끝에서 투명해지는 색.</summary>
        public static Gradient Fade(Color head, Color mid, float headAlpha, float midAlpha, float midAt)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(head, 0f), new GradientColorKey(mid, midAt), new GradientColorKey(mid, 1f) },
                      new[] { new GradientAlphaKey(headAlpha, 0f), new GradientAlphaKey(midAlpha, midAt), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        private readonly GameObject root;
        private readonly LineRenderer glow, center, left, right;
        private readonly Vector3[] points = new Vector3[Points];
        private Gradient glowGradient;

        public KnockbackShotTrail(Transform parent, Material glowMaterial)
        {
            root = new GameObject("KnockbackShotTrail");
            root.transform.SetParent(parent, false);
            glow = Line("Glow", glowMaterial, 1);
            center = Line("Center", glowMaterial, 2);
            left = Line("Left", glowMaterial, 2);
            right = Line("Right", glowMaterial, 2);
            center.widthCurve = LineWidth; center.colorGradient = CenterGradient;
            left.widthCurve = LineWidth; left.colorGradient = SideGradient;
            right.widthCurve = LineWidth; right.colorGradient = SideGradient;
            glow.widthCurve = GlowWidth;
        }

        private LineRenderer Line(string name, Material material, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.positionCount = Points;
            line.numCapVertices = 5;
            line.sortingOrder = order;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        public bool IsActive => root.activeSelf;
        public void SetActive(bool on) => root.SetActive(on);

        public void Draw(in ShotTrailShape s, float diameter, Gradient glowColor)
        {
            if (!ReferenceEquals(glowGradient, glowColor))
            {
                glowGradient = glowColor;
                glow.colorGradient = glowColor;
            }
            glow.widthMultiplier = diameter * 1.1f;
            center.widthMultiplier = diameter * 0.16f;
            left.widthMultiplier = right.widthMultiplier = diameter * 0.11f;
            Place(glow, s.HasGlow, s.GlowHead, s.GlowTail, GlowY);
            Place(center, s.HasCenter, s.Center.a, s.Center.b, LineY);
            Place(left, s.HasSides, s.Left.a, s.Left.b, LineY);
            Place(right, s.HasSides, s.Right.a, s.Right.b, LineY);
        }

        private void Place(LineRenderer line, bool on, Vector2 a, Vector2 b, float y)
        {
            line.enabled = on;
            if (!on) return;
            for (int i = 0; i < Points; i++)
            {
                var q = Vector2.Lerp(a, b, i / (float)(Points - 1));
                points[i] = new Vector3(q.x, y, q.y);
            }
            line.SetPositions(points);
        }

        public void Destroy() => Object.Destroy(root);
    }
}
