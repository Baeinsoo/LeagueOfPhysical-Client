using System.Collections.Generic;
using System.Linq;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>선수 소개 자리 — 소개가 있는 종목의 맵마다 하나씩 있고, 모든 게임 스코프가 소개를 등록한다.</summary>
    public class LineupSpotsTests
    {
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(12)]
        [TestCase(13)]
        [TestCase(14)]
        [TestCase(20)]
        [TestCase(23)]
        [TestCase(24)]
        [TestCase(27)]
        [TestCase(28)]
        public void 맵마다_소개_자리가_있다(int mapId) => Assert.IsTrue(LineupSpots.Has(mapId));

        [Test]
        public void 자리를_안_정한_맵이어도_던지지_않는다()
        {
            Assert.IsFalse(LineupSpots.Has(999));
            Assert.DoesNotThrow(() => LineupSpots.For(999));
        }

        [Test]
        public void 이름표는_소개하는_동안_숨는다()
        {
            var state = new MatchLineupState();
            Assert.IsTrue(CharacterNameplate.IsShown(state));
            state.Active = true;
            Assert.IsFalse(CharacterNameplate.IsShown(state));
        }

        [Test]
        public void 경기_카메라에_붙은_물건도_소개_동안만_안_그린다()
        {
            var cameraObject = new GameObject("cam");
            var bow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bow.transform.SetParent(cameraObject.transform, false);
            try
            {
                var stage = new MapLineupStage(cameraObject.AddComponent<Camera>(), LineupSpots.For(7));
                var set = new LineupSet(stage, new List<LineupPlayer>(), null);
                set.HideHeldByCamera();
                Assert.IsTrue(bow.GetComponent<Renderer>().forceRenderingOff);
                set.Dispose();
                Assert.IsFalse(bow.GetComponent<Renderer>().forceRenderingOff);
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
