using System;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 활쏘기 <b>손맛 숫자</b> 한 장 — 조준 감도, 화각과 카메라 시간, 조준점 크기, 과녁에 맞았을 때의 연출.
    /// 화면과 조작에만 쓰므로 서버는 모른다. 에디터에서 판을 하는 중에 고쳐도 바로 먹는다.
    ///
    /// <para>맞히기 어려움을 정하는 값(손떨림 폭·빠르기, 화살 속도, 과녁 거리·크기)은 서버와 같아야 해서 여기 없다 —
    /// 마스터데이터 <c>#ArcheryConfig.xlsx</c>와 <c>#ArcheryRange.xlsx</c>에 있다.</para>
    /// </summary>
    [CreateAssetMenu(fileName = "ArcheryFeelSettings", menuName = "LOP/Archery/Feel Settings")]
    public class ArcheryFeelSettings : ScriptableObject
    {
        [Header("조준 감도 (말 활쏘기를 뺀 모든 활쏘기)")]
        [Tooltip("1이면 손가락 밑 물체가 손가락을 그대로 따라온다")]
        [Min(0.1f)] public float dragGain = LOP.UI.ArcheryBowControls.DragBaseGain;
        [Tooltip("위아래만 더 곱한다 — 엄지가 위아래로 움직일 거리가 짧다")]
        [Min(0.1f)] public float dragPitchExtra = LOP.UI.ArcheryBowControls.DragPitchExtra;
        [Tooltip("x = 손가락 빠르기(화면 세로/초), y = 곱할 배율. 느린 것부터 차례로")]
        public Vector2[] aimAccelCurve = LOP.UI.ArcheryAimAccel.DefaultCurve();

        [Header("절벽 양궁 — 활 버튼")]
        [Tooltip("지름(화면 세로의 몇 배)")]
        [Range(0.1f, 0.28f)] public float bowDiameter = 0.27f;
        [Tooltip("누르는 자리가 보이는 원의 몇 배인가")]
        [Range(1f, 2.5f)] public float bowHitSlack = 1.5f;
        [Tooltip("활을 누른 직후 이 시간(초) 동안은 엄지가 눌리며 밀린 것으로 보고 조준하지 않는다")]
        [Min(0f)] public float pressSettleSeconds = 0.08f;
        [Tooltip("그 시간 안에도 이보다 크게 끌면(화면 세로의 몇 배) 바로 조준한다. 아이폰 17 Pro에서 약 2.5mm")]
        [Min(0f)] public float pressSettleSlop = 0.035f;

        [Header("절벽 양궁 — 화각과 카메라")]
        [Range(20f, 90f)] public float wideFov = 54f;
        [Range(5f, 90f)] public float drawnFov = 28f;
        [Tooltip("화면이 목표 화각을 따라가는 빠르기(초당)")]
        [Min(0.1f)] public float fovFollowPerSecond = 8f;
        [Tooltip("쏜 뒤 과녁으로 다가가는 시간(초)")]
        [Min(0.01f)] public float lookSeconds = 0.35f;
        [Tooltip("다가갔을 때 화면 반높이가 과녁 반지름의 몇 배인가 — 작을수록 크게 보인다")]
        [Min(1f)] public float lookMargin = 1.75f;
        [Tooltip("결과 화면으로 물러나는 시간(초)")]
        [Min(0.01f)] public float wideSeconds = 0.55f;
        [Tooltip("바다 쪽에서 모두를 보는 결과 화면의 화각과, 떨어지는 사람을 따라 바다까지 넓히는 시간(초)")]
        [Range(20f, 70f)] public float stageFov = 36f;
        [Min(0.01f)] public float seaSeconds = 0.5f;
        [Tooltip("세트 맵: 결과 화면으로 물러나고 돌아오는 시간(초)")]
        [Min(0.01f)] public float setWideSeconds = 0.34f;

        [Header("절벽 양궁 — 벌어지는 발판")]
        [Tooltip("고무줄처럼 벌어지는 세기와 잦아드는 빠르기")]
        [Min(1f)] public float plankStiffness = 520f;
        [Min(0f)] public float plankDamping = 11f;
        [Tooltip("몸이 벌어진 발판을 뒤늦게 따라가는 세기. 작을수록 늦게 따라간다")]
        [Min(1f)] public float bodyStiffness = 210f;
        [Min(0f)] public float bodyDamping = 11f;
        [Tooltip("세트 맵: 한 번에 여러 칸이 벌어지므로 발판은 더 세게, 몸은 더 늦게")]
        [Min(1f)] public float setPlankStiffness = 760f;
        [Min(0f)] public float setPlankDamping = 15f;
        [Min(1f)] public float setBodyStiffness = 130f;
        [Min(0f)] public float setBodyDamping = 9f;

        [Header("절벽 양궁 — 그림")]
        [Tooltip("과녁 면 그림. 비면 띠 색만 칠한 과녁이 선다")]
        public Texture2D targetFace;
        public Texture2D meadowGrass;

        [Header("절벽 양궁 — 조준점")]
        [Tooltip("떨림이 없을 때 크기, 떨림이 가장 클 때 더해지는 크기")]
        public float reticleCalmScale = 0.62f;
        public float reticleShakeScale = 1.15f;
        [Tooltip("이보다 심하게 떨리면 지친 색")]
        [Range(0f, 1f)] public float tiredRatio = 0.6f;
        [Tooltip("라운드를 시작할 때 과녁에서 벗어나 있는 거리(과녁 반지름의 배수, 최소~최대)")]
        public Vector2 startAimSide = new Vector2(1.3f, 2f);
        public Vector2 startAimUp = new Vector2(-0.9f, 1.1f);

        [Header("절벽 양궁 — 맞는 순간 멈칫(초)")]
        [Tooltip("내 화살이 꽂히면 과녁이 이만큼 굳었다가 휘청인다. 10점, 그 밖의 점수")]
        [Min(0f)] public float hitStopSeconds = 0.11f;
        [Min(0f)] public float hitStopOtherSeconds = 0.05f;

        [Header("절벽 양궁 — 과녁 휘청임")]
        [Tooltip("맞은 충격. 내 화살, 내 10점, 남의 화살")]
        public float wobbleKick = 5f;
        public float wobbleBullKick = 9f;
        public float wobbleOtherKick = 2f;
        [Tooltip("클수록 빨리 떤다")]
        [Min(1f)] public float wobbleStiffness = 190f;
        [Tooltip("클수록 빨리 멎는다")]
        [Min(0f)] public float wobbleDamping = 7f;
        [Tooltip("좌우로 도는 정도와 옆으로 기우는 정도")]
        public float wobbleYaw = 0.5f;
        public float wobbleRoll = 0.35f;

        [Header("절벽 양궁 — 터지는 색종이와 고리")]
        public Confetti bullConfetti = new Confetti
        {
            count = 120, speedMin = 6f, speedMax = 15f, up = 2f, lifeMin = 0.7f, lifeMax = 1.5f, sizeMin = 0.16f, sizeMax = 0.34f,
            colors = new[] { Rgb(0xFF, 0xD4, 0x2E), Rgb(0xFF, 0xF3, 0xC0), Rgb(0xEE, 0x44, 0x38), Rgb(0x3F, 0xA9, 0xE8) },
        };
        public Confetti goodConfetti = new Confetti
        {
            count = 26, speedMin = 2.8f, speedMax = 7f, up = 1f, lifeMin = 0.7f, lifeMax = 1.5f, sizeMin = 0.11f, sizeMax = 0.23f,
            colors = new[] { Rgb(0xFF, 0xD4, 0x2E), Rgb(0xEE, 0x44, 0x38) },
        };
        [Tooltip("이 점수부터 작은 색종이(10점은 늘 큰 색종이)")]
        public int goodPoints = 8;
        public Ring[] bullRings =
        {
            new Ring { size = 3.4f, seconds = 0.5f, color = Rgb(0xFF, 0xE2, 0x5A) },
            new Ring { size = 1.8f, seconds = 0.5f, color = Rgb(0xFF, 0xFF, 0xFF) },
        };

        [Header("절벽 양궁 — 세트 맵에서 터지는 것들")]
        [Tooltip("10점 한 발은 작게 — 세 발 모두 10점일 때 크게 터지게")]
        public Confetti setBullConfetti = new Confetti
        {
            count = 34, speedMin = 3f, speedMax = 9f, up = 1f, lifeMin = 0.7f, lifeMax = 1.5f, sizeMin = 0.12f, sizeMax = 0.24f,
            colors = new[] { Rgb(0xFF, 0xD4, 0x2E), Rgb(0xFF, 0xF3, 0xC0), Rgb(0xEE, 0x44, 0x38), Rgb(0x3F, 0xA9, 0xE8) },
        };
        public Ring[] setBullRings = { new Ring { size = 1.8f, seconds = 0.5f, color = Rgb(0xFF, 0xE2, 0x5A) } };
        public Confetti perfectConfetti = new Confetti
        {
            count = 200, speedMin = 7f, speedMax = 16f, up = 2f, lifeMin = 0.8f, lifeMax = 1.7f, sizeMin = 0.18f, sizeMax = 0.38f,
            colors = new[] { Rgb(0xFF, 0xD2, 0x3E), Rgb(0xFF, 0x5A, 0x4E), Rgb(0x2F, 0x8D, 0xF0), Rgb(0x36, 0xB8, 0x6A),
                             Rgb(0xA4, 0x63, 0xE8), Rgb(0xFF, 0x8A, 0x2B), Rgb(0x19, 0xC3, 0xC9), Rgb(0xFF, 0x6F, 0xB0) },
        };
        public Ring[] perfectRings =
        {
            new Ring { size = 3.4f, seconds = 0.5f, color = Rgb(0xFF, 0xE2, 0x5A) },
            new Ring { size = 5f, seconds = 0.6f, color = Rgb(0xFF, 0xFF, 0xFF) },
        };
        [Tooltip("벌어지는 순간 발판에서 튀는 나무 조각")]
        public Confetti plankChips = new Confetti
        {
            count = 8, speedMin = 1f, speedMax = 3f, up = 1.2f, lifeMin = 0.4f, lifeMax = 0.8f, sizeMin = 0.05f, sizeMax = 0.12f,
            colors = new[] { Rgb(0xD9, 0xB3, 0x6A), Rgb(0xA8, 0x74, 0x3A), Rgb(0xFF, 0xE7, 0xB0) },
        };
        [Tooltip("몇 칸 안 남은 사람의 식은땀")]
        public Confetti sweat = new Confetti
        {
            count = 1, speedMin = 0.5f, speedMax = 1.3f, up = 0.8f, lifeMin = 0.4f, lifeMax = 0.7f, sizeMin = 0.06f, sizeMax = 0.1f,
            colors = new[] { Rgb(0x7F, 0xD0, 0xFA), Rgb(0xBF, 0xEA, 0xFF) },
        };

        [Header("절벽 양궁 — 화면 떨림과 번쩍임")]
        [Tooltip("화면이 좌우로 갸웃거리며 떠는 시간(초) — 내 10점, 내 발판이 벌어질 때, 내가 바다에 빠질 때. 길수록 크게 떤다")]
        [Min(0f)] public float shakeBullSeconds = 0.16f;
        [Min(0f)] public float shakeStepSeconds = 0.1f;
        [Tooltip("누가 10점을 쏴서 못 쏜 사람 발판이 한꺼번에 벌어질 때")]
        [Min(0f)] public float shakeTenPushSeconds = 0.3f;
        [Min(0f)] public float shakeSplashSeconds = 0.25f;
        [Tooltip("세트 맵: 큰일이 난 세트에서 발판이 벌어지는 순간(가장 많이 잃은 칸 1개당 더하는 시간)")]
        [Min(0f)] public float shakeCrackSeconds = 0.1f;
        [Min(0f)] public float shakeCrackPerStep = 0.03f;
        [Tooltip("남은 시간 1초당 기우는 각(도)")]
        [Min(0f)] public float shakeRollDegrees = 2.9f;
        [Min(0f)] public float flashSeconds = 0.5f;
        [Range(0f, 1f)] public float flashPeak = 0.75f;
        [Range(0f, 1f)] public float flashTenPushPeak = 0.35f;

        [Header("절벽 양궁 — 내 점수를 알리는 큰 글자")]
        [Min(0.1f)] public float bigTextSeconds = 1.3f;
        [Tooltip("이 크기로 나타나 제 크기로 조여든다")]
        [Min(1f)] public float bigTextStartScale = 1.7f;
        [Tooltip("과녁 반지름을 1로 본 거리. 이보다 가까운 10점은 '한가운데!!', 이보다 가까운 9점은 '아깝다!'")]
        [Range(0f, 0.1f)] public float deadCenter = 0.04f;
        [Range(0.1f, 0.2f)] public float nearMiss = 0.135f;

        [Header("절벽 양궁 — 승부가 났을 때 터지는 색종이")]
        public Confetti winConfetti = new Confetti
        {
            count = 160, speedMin = 3f, speedMax = 7f, up = 1.5f, lifeMin = 0.7f, lifeMax = 1.5f, sizeMin = 0.11f, sizeMax = 0.24f,
            colors = new[] { Rgb(0xFF, 0xD2, 0x3E), Rgb(0xFF, 0x5A, 0x4E), Rgb(0x2F, 0x8D, 0xF0), Rgb(0x36, 0xB8, 0x6A),
                             Rgb(0xA4, 0x63, 0xE8), Rgb(0xFF, 0x8A, 0x2B), Rgb(0x19, 0xC3, 0xC9), Rgb(0xFF, 0x6F, 0xB0) },
        };

        [Header("절벽 양궁 — 켜고 끄는 덤")]
        [Tooltip("과녁 뒤를 지나가는 닭, 머리 옆 만화 그림, 우승자 얼굴 컷")]
        public bool chickens;
        public bool comicPictures;
        public bool winnerCutIn;

        private static Color32 Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        [Serializable]
        public struct Confetti
        {
            public int count;
            public float speedMin, speedMax;
            [Tooltip("위로 더하는 속도")] public float up;
            public float lifeMin, lifeMax;
            public float sizeMin, sizeMax;
            public Color32[] colors;

            public ArcheryFxBurst ToBurst()
                => new ArcheryFxBurst(ArcheryFxChannel.Confetti, count, speedMin, speedMax, up, lifeMin, lifeMax, sizeMin, sizeMax, colors);
        }

        [Serializable]
        public struct Ring
        {
            [Tooltip("다 커졌을 때 반지름(m)")] public float size;
            public float seconds;
            public Color32 color;

            public ArcheryFxRing ToRing() => new ArcheryFxRing(0f, seconds, 0f, size, color);
        }
    }
}
