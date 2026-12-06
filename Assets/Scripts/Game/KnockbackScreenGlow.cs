using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 화면 가장자리 빛 두 겹의 값(시안 #vig·#heat). 연출 쪽이 켜고, HUD가 매 프레임 읽어 불투명도로 쓴다.
    /// HUD 뷰모델은 열 때마다 새로 만들어지므로 값은 이 한 곳에 둔다.
    /// </summary>
    public sealed class KnockbackScreenGlow
    {
        /// <summary>내가 맞았을 때 빨간 둘레(시안 .55) — 0.4초 뒤 꺼진다(시안 setTimeout).</summary>
        public const float HurtOpacity = 0.55f;
        public const float HurtSeconds = 0.4f;
        /// <summary>내가 위험 칸 위에 있는 동안(시안 .7).</summary>
        public const float HeatOpacity = 0.7f;

        private float hurtUntil = -1f;

        public bool OnHazard { get; set; }

        public void FlashHurt(float now) => hurtUntil = now + HurtSeconds;

        public float Hurt(float now) => now < hurtUntil ? HurtOpacity : 0f;

        public float Heat => OnHazard ? HeatOpacity : 0f;

        /// <summary>가장자리로 갈수록 짙어지는 알파 텍스처. bottomOnly면 아래쪽만(용암 열기).</summary>
        public static Texture2D EdgeTexture(Color color, bool bottomOnly, int size = 64)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                float edge = bottomOnly ? 1f - v : Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2f;
                float a = EdgeAlpha(edge, bottomOnly);
                tex.SetPixel(x, y, new Color(color.r, color.g, color.b, a));
            }
            tex.Apply();
            return tex;
        }

        /// <summary>가운데(0)는 투명, 가장자리(1)는 짙게 — 시안 inset 그림자 모양.</summary>
        public static float EdgeAlpha(float edge, bool bottomOnly)
        {
            float start = bottomOnly ? 0.45f : 0.55f;
            float t = Mathf.Clamp01((edge - start) / (1f - start));
            return t * t;
        }
    }
}
