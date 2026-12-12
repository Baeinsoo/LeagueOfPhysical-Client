using System.Collections.Generic;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackAimFeelTests
    {
        [Test]
        public void 떼는_순간_미끄러진_좌표는_버리고_직전에_멈춰_있던_방향으로_쏜다()
        {
            //  3시로 겨눠 0.1초 멈췄다가, 떼는 순간 손가락 면이 줄며 아래로 7px쯤 밀렸다(옛 식이면 약 5° 틀어진다).
            var samples = new List<(float, Vector2)>
            {
                (0.00f, new Vector2(0.5f, 0f)),
                (0.10f, new Vector2(1f, 0f)),
                (0.20f, new Vector2(1f, 0f)),
                (0.28f, new Vector2(0.97f, -0.08f)),
            };
            var drag = KnockbackPadViewModel.SettledDrag(samples, 0.29f, new Vector2(0.97f, -0.08f));
            Assert.AreEqual(90f, KnockbackPadViewModel.YawOf(drag), 0.01f);
        }

        [Test]
        public void 끌자마자_튕겨_놓으면_지금_방향을_그대로_쓴다()
        {
            //  끈 시간 전체가 버리는 구간보다 짧으면 버릴 것이 없다 — 빠른 튕기기 입력.
            var samples = new List<(float, Vector2)> { (1.00f, new Vector2(0f, 0.6f)), (1.03f, new Vector2(0.4f, 0.9f)) };
            var current = new Vector2(0.4f, 0.9f);
            Assert.AreEqual(current, KnockbackPadViewModel.SettledDrag(samples, 1.04f, current));
            Assert.AreEqual(current, KnockbackPadViewModel.SettledDrag(new List<(float, Vector2)>(), 1.04f, current));
        }

        [Test]
        public void 직전_끌기가_가운데_근처면_지금_끌기로_쏜다()
        {
            //  가운데에서 빠르게 튕겨 낸 손가락 — 0.06초 전엔 아직 조준 문턱(0.3) 안이었다.
            var samples = new List<(float, Vector2)> { (0.00f, new Vector2(0.05f, 0.02f)), (0.05f, new Vector2(-0.8f, 0.1f)) };
            var current = new Vector2(-0.8f, 0.1f);
            Assert.AreEqual(current, KnockbackPadViewModel.SettledDrag(samples, 0.07f, current));
        }

        [Test]
        public void 마지막에_크게_다시_겨눈_것은_미끄러짐이_아니다()
        {
            //  3시에 두었다가 마지막 0.05초에 12시로 크게 옮겼다 — 일부러 다시 겨눈 것.
            var samples = new List<(float, Vector2)> { (0.00f, new Vector2(1f, 0f)), (0.25f, new Vector2(0f, 1f)) };
            var current = new Vector2(0f, 1f);
            Assert.AreEqual(current, KnockbackPadViewModel.SettledDrag(samples, 0.29f, current));
        }

        [Test]
        public void 화면에서_끈_각도_그대로_바닥에_나간다()
        {
            var go = new GameObject("cam");
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.fieldOfView = 50f;
                camera.pixelRect = new Rect(0, 0, 1280, 720);
                go.transform.SetPositionAndRotation(new Vector3(0f, 13.856406f, -8f), Quaternion.Euler(60f, 0f, 0f));
                var me = Vector3.zero;

                var right = KnockbackPadViewModel.ProjectedAimDirection(camera, me, new Vector2(1f, 0f));
                Assert.AreEqual(90f, KnockbackPadViewModel.YawOf(right), 0.5f, "3시는 3시");

                //  화면 대각선(45°)으로 끌면, 나가는 방향도 화면에서 45°로 보여야 한다.
                var diag = KnockbackPadViewModel.ProjectedAimDirection(camera, me, new Vector2(1f, 1f));
                Vector3 a = camera.WorldToScreenPoint(me);
                Vector3 b = camera.WorldToScreenPoint(me + new Vector3(diag.x, 0f, diag.y));
                float screenDegrees = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                Assert.AreEqual(45f, screenDegrees, 0.5f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    
        [Test]
        public void Aim_SpreadShowsThreeLines()
        {
            var yaws = new System.Collections.Generic.List<float>();
            KnockbackAimIndicatorView.LineYaws(90f, true, 15f, yaws);
            CollectionAssert.AreEquivalent(new[] { 75f, 90f, 105f }, yaws);
            KnockbackAimIndicatorView.LineYaws(90f, false, 15f, yaws);
            CollectionAssert.AreEqual(new[] { 90f }, yaws, "산탄이 아니면 하나");
        }

        [Test]
        public void 조준선_폭은_탄_지름이다()
        {
            // 브롤스타즈처럼 공격이 지나가는 폭만큼 그린다 — 탄 반지름 0.28이면 0.56.
            Assert.AreEqual(0.56f, KnockbackAimIndicatorView.LineWidthFor(0.28f), 1e-5f);
            Assert.AreEqual(1f, KnockbackAimIndicatorView.LineWidthFor(0.5f), 1e-5f);
        }

        [Test]
        public void 조준선은_탄이_멈추는_곳까지_닿는다()
        {
            //  탄은 총구에서 출발하니 선 길이 = 총구 거리 + 사거리.
            Assert.AreEqual(KnockbackFireSystem.MuzzleOffset + 13f, KnockbackAimIndicatorView.LineLength(13f), 1e-5f);
        }

        [Test]
        public void 조준선_폭은_날아가는_탄_그림과_같다()
        {
            //  탄 크기를 설정에서 바꿔도 선과 공이 함께 바뀐다(예전엔 공 지름이 코드에 0.56으로 박혀 있었다).
            Assert.AreEqual(KnockbackAimIndicatorView.LineWidthFor(0.4f), KnockbackShotView.DiameterOf(false, 0.4f), 1e-5f);
        }

        [Test]
        public void 폭탄을_들면_사거리_끝에_터짐_범위_고리()
        {
            //  폭탄은 날아가는 폭이 아니라 끝에서 터지는 범위가 공격 범위다. 탄은 몸이 아니라 총구(몸 앞 0.7 m)에서
            //  출발해 사거리만큼 가서 터진다 — 바라보는 쪽(yaw 90 = +x)으로 0.7 + 10.
            var center = KnockbackAimIndicatorView.BlastRingCenter(new Vector3(1f, 0f, 2f), 90f, 10f);
            Assert.AreEqual(1f + KnockbackFireSystem.MuzzleOffset + 10f, center.x, 1e-4f);
            Assert.AreEqual(2f, center.z, 1e-4f);
            Assert.IsTrue(KnockbackAimIndicatorView.ShowsBlastRing(KnockbackPadViewModel.AimKind.Aim, true));
            Assert.IsFalse(KnockbackAimIndicatorView.ShowsBlastRing(KnockbackPadViewModel.AimKind.Aim, false), "보통 탄");
            Assert.IsFalse(KnockbackAimIndicatorView.ShowsBlastRing(KnockbackPadViewModel.AimKind.Cancel, true), "취소면 안 그린다");
            Assert.IsFalse(KnockbackAimIndicatorView.ShowsBlastRing(KnockbackPadViewModel.AimKind.AutoTarget, true), "톡 대상 고리와 겹치지 않는다");
        }
}
}
