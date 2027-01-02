using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Palm;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>손바닥 수련 클라 — 상태·예측, 쓸기 방향, 그림 사건, 무대가 문제와 같은 글자를 보이는지.</summary>
    public class PalmClientTests
    {
        private const string Me = "me", Bot = "bot";
        private const long Open = 1000;

        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = Me;
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private readonly List<GameObject> spawned = new List<GameObject>();
        private PalmMatch server;
        private PalmClientState state;

        [SetUp]
        public void SetUp()
        {
            server = new PalmMatch(77);
            server.AddPlayer(Bot);
            server.AddPlayer(Me);
            server.Start(Open);
            state = new PalmClientState(new Store(), () => Open);
            Send(Open);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var g in spawned) if (g != null) Object.DestroyImmediate(g);
            spawned.Clear();
        }

        private void Send(long tick) => Assert.IsTrue(state.Apply(PalmTrainingWire.ToWire(server, tick)));
        private int Right(PalmPlayer p) => server.Sequence.Question(p.Idx, p.Tries).Answer;

        [Test]
        public void PredictSwipe_ShowsAtOnce_AndServerCopyOnlyMovesWithServer()
        {
            state.PredictSwipe(Right(state.Me), Open + 10);
            Assert.AreEqual(1, state.Me.Idx);
            Assert.AreEqual(0, state.Match.Get(Me).Idx);

            server.TrySwipe(Me, Right(server.Get(Me)), Open + 10);
            server.Get(Me).InputTick = Open + 12;
            Send(Open + 12);
            Assert.AreEqual(1, state.Me.Idx, "서버가 이미 본 쓸기를 또 얹지 않는다");
        }

        [Test]
        public void ServerDroppedMySwipe_RollsBack()
        {
            state.PredictSwipe(Right(state.Me), Open + 10);
            server.Get(Me).InputTick = Open + 20;
            Send(Open + 20);
            Assert.AreEqual(0, state.Me.Idx);
        }

        [Test]
        public void OldMessage_IsIgnored()
        {
            Send(Open + 50);
            Assert.IsFalse(state.Apply(PalmTrainingWire.ToWire(server, Open + 49)));
            Assert.AreEqual(Open + 50, state.ServerTick);
        }

        [Test]
        public void CanSwipe_OnlyBetweenOpenAndEnd_AndNotWhileStunned()
        {
            Assert.IsFalse(state.CanSwipe(Open - 1));
            Assert.IsTrue(state.CanSwipe(Open));
            int wrong = (Right(state.Me) + 1) % 3;
            state.PredictSwipe(wrong, Open);
            Assert.IsFalse(state.CanSwipe(Open + PalmConfig.StunTicks - 1));
            Assert.IsTrue(state.CanSwipe(Open + PalmConfig.StunTicks));
        }

        [Test]
        public void NoState_WarnsOnce()
        {
            var empty = new PalmClientState(new Store(), () => Open);
            Assert.IsFalse(empty.ShouldWarnNoState(Open + 10));
            Assert.IsTrue(empty.ShouldWarnNoState(Open + 400));
            Assert.IsFalse(empty.ShouldWarnNoState(Open + 401));
            Assert.IsFalse(state.ShouldWarnNoState(Open + 400));
        }

        [TestCase(-200f, 20f, PalmDir.Left)]
        [TestCase(200f, -20f, PalmDir.Right)]
        [TestCase(30f, -200f, PalmDir.Up)]
        [TestCase(30f, 200f, -1)]
        [TestCase(10f, 0f, -1)]
        public void SwipeDir_PanelYGrowsDown(float x, float y, int want) =>
            Assert.AreEqual(want, PalmHudViewModel.SwipeDir(new Vector2(x, y), 1000f));

        [Test]
        public void TapDir_SplitsScreenInHalf()
        {
            Assert.AreEqual(PalmDir.Left, PalmHudViewModel.TapDir(400f, 1000f));
            Assert.AreEqual(PalmDir.Right, PalmHudViewModel.TapDir(600f, 1000f));
        }

        [Test]
        public void Touch_OverlappingThumbs_BothCount()
        {
            var touch = new PalmTouch();
            touch.Down(1, new Vector2(200f, 500f));
            touch.Down(2, new Vector2(800f, 500f));
            Assert.AreEqual(PalmDir.Left, touch.Up(1, new Vector2(202f, 500f), 1000f));
            Assert.AreEqual(PalmDir.Right, touch.Up(2, new Vector2(801f, 500f), 1000f));
        }

        [Test]
        public void Touch_FlickSeenOnlyAtRelease_Counts_AndNeverTwice()
        {
            var touch = new PalmTouch();
            touch.Down(1, new Vector2(500f, 500f));
            Assert.AreEqual(PalmDir.Up, touch.Up(1, new Vector2(510f, 300f), 1000f));
            touch.Down(1, new Vector2(500f, 500f));
            Assert.AreEqual(PalmDir.Right, touch.Move(1, new Vector2(600f, 500f), 1000f));
            Assert.AreEqual(-1, touch.Move(1, new Vector2(700f, 500f), 1000f));
            Assert.AreEqual(-1, touch.Up(1, new Vector2(700f, 500f), 1000f));
            touch.Down(1, new Vector2(500f, 500f));
            Assert.AreEqual(-1, touch.Up(1, new Vector2(500f, 800f), 1000f), "아래로 끌기");
            touch.Down(1, new Vector2(500f, 500f));
            touch.Cancel(1);
            Assert.AreEqual(-1, touch.Up(1, new Vector2(500f, 500f), 1000f), "끊긴 손가락");
        }

        [Test]
        public void Racer_CelebratesOnlyWhileDone_AndReturnsBody()
        {
            using var look = new PalmLook();
            var lane = new GameObject("lane"); spawned.Add(lane);
            var visual = new GameObject("visual"); spawned.Add(visual);
            var model = new GameObject(ChibiRig.ModelChildName).transform;
            model.SetParent(visual.transform, false);
            model.localPosition = new Vector3(0f, 0.2f, 0f);
            var racer = new PalmRacer(look, lane.transform);
            racer.Borrow(visual);
            racer.On(new PalmFxEvent(Me, true, PalmFxKind.Finish, 1, 1, 39), 1f);
            racer.Pose(5f, false);
            var working = model.rotation;
            racer.Pose(5f, true);
            Assert.Greater(Quaternion.Angle(working, model.rotation), 90f, "완주하면 돌아선다");
            racer.Pose(5.1f, false);
            Assert.Less(Quaternion.Angle(working, model.rotation), 1f, "서버가 완주를 물리면 다시 문제를 본다");
            racer.Return();
            Assert.AreEqual(new Vector3(0f, 0.2f, 0f), model.localPosition);
            Assert.AreEqual(Vector3.one, model.localScale);
        }

        //  진짜 선수 몸으로 재 본다 — 몸이 새로 바뀌면 손이 볼을 비껴갈 수 있다.
        [TestCase(ChibiBodyStyle.Boy, false)]
        [TestCase(ChibiBodyStyle.Boy, true)]
        [TestCase(ChibiBodyStyle.Girl, false)]
        [TestCase(ChibiBodyStyle.Girl, true)]
        public void Miss_PupilPinchesMyCheeks_OnTheRealBody(ChibiBodyStyle style, bool longMiss)
        {
            using var look = new PalmLook();
            var lane = new GameObject("lane"); spawned.Add(lane);
            var visual = (GameObject)Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            spawned.Add(visual);
            var racer = new PalmRacer(look, lane.transform);
            racer.Borrow(visual);
            ChibiDresser.Dress(visual, null, null, null, null);
            ChibiBodyStyles.Apply(visual, style);
            var pupil = new PalmPupil(look, lane.transform);
            pupil.Assign(0, 40);
            pupil.Wake(0f, true);
            var face = visual.GetComponent<ChibiFace>();

            racer.On(new PalmFxEvent(Me, true, longMiss ? PalmFxKind.LongMiss : PalmFxKind.Miss, 1, 0, 0), 10f);
            float at = 10f + PalmMotion.HoldSeconds(longMiss) - 0.02f;
            racer.Pose(at, false);
            pupil.PoseQueue(at, 0f, racer.MissAge(at), racer.LongMiss, racer.MissSide);

            var cheeks = new List<Transform>();
            foreach (var t in lane.GetComponentsInChildren<Transform>()) if (t.name == "Cheek" && t.parent == lane.transform) cheeks.Add(t);
            Assert.AreEqual(longMiss ? 2 : 1, cheeks.Count, "짧으면 한 볼, 길면 두 볼");
            foreach (var cheek in cheeks)
            {
                var palm = pupil.Palms[cheek.position.x > 0f ? 1 : 0];
                var bounds = cheek.GetComponent<Renderer>().bounds;
                Assert.Less(Vector3.Distance(bounds.ClosestPoint(palm.position), palm.position), 0.3f, "손이 볼에 닿는다");
                Assert.Greater(bounds.extents.x, 0.2f, "눈에 보이게 늘어난다");
            }
            if (!longMiss) Assert.Greater(cheeks[0].position.x, 0f, "잘못 고른 쪽 볼을 잡힌다");
            var head = visual.transform.Find(ChibiRig.ModelChildName).GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Assert.Less(ChibiHeadSpots.FaceFront(racer.Model, head).z, head.position.z - 0.1f, "얼굴이 카메라를 본다");
            Assert.AreEqual(ChibiExpression.Focus, face.expression);

            racer.Pose(20f, false);
            Assert.AreEqual(ChibiExpression.Normal, face.expression);
            Assert.IsFalse(cheeks[0].gameObject.activeSelf);
            racer.Return();
        }

        [Test]
        public void CheekStretch_LongPullGrowsTugByTug_ThenLetsGo()
        {
            float first = PalmMotion.CheekStretch(0.3f, true), last = PalmMotion.CheekStretch(PalmMotion.LongMissHold - 0.01f, true);
            Assert.Greater(last, first * 2f);
            Assert.Greater(last, PalmMotion.CheekStretch(PalmMotion.MissHold - 0.01f, false) * 1.5f, "연달아 틀린 쪽이 더 늘어난다");
            Assert.Less(Mathf.Abs(PalmMotion.CheekStretch(PalmMotion.MissSeconds(true), true)), 0.05f);
            Assert.Less(PalmMotion.LongMissHold, PalmMotion.MissSeconds(true) - 0.2f);
            Assert.Less(PalmMotion.MissHold, PalmMotion.MissSeconds(false) - 0.2f);
        }

        [Test]
        public void Stage_HidesOthersQuestions_AndSkyDarkens()
        {
            var stage = new PalmStage(state, null, new ActorRegistry(), null, null, null, null);
            stage.Start();
            try
            {
                float now = 1f;
                stage.Refresh(now, Open);
                stage.Refresh(now += 0.05f, Open + 3);
                var early = RenderSettings.fogColor;
                Assert.AreEqual(3, Words(stage, Bot).Count);
                CollectionAssert.AreEqual(new[] { "?", "?", "?" }, Words(stage, Bot));
                CollectionAssert.DoesNotContain(Words(stage, Me), "?");
                for (int i = 0; i < 20; i++) state.PredictSwipe(Right(state.Me), Open + 4);
                for (int i = 0; i < 20; i++) stage.Refresh(now += 0.05f, Open + 5);
                Assert.Less(RenderSettings.fogColor.grayscale, early.grayscale - 0.05f);
            }
            finally { stage.Dispose(); }
        }

        [Test]
        public void Stage_DressesThePlayerInTheirOwnLook()
        {
            var entity = new GameFramework.World.Entity(Me);
            entity.Add(new PlayerLook(null, "나", 1, new CharacterAppearance(0, 0, (int)ChibiBodyStyle.Girl)));
            var registry = new GameFramework.World.EntityRegistry();
            registry.Add(entity);
            var go = new GameObject("Actor_me"); spawned.Add(go);
            var view = go.AddComponent<LOPEntityView>();
            var actor = go.AddComponent<LOPActor>();
            actor.SetEntityId(Me);
            actor.SetView(view);
            var visual = (GameObject)Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"), go.transform);
            typeof(LOPEntityView).GetField("_visualGameObject", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(view, visual);
            var actors = new ActorRegistry();
            actors.Add(actor);

            var stage = new PalmStage(state, null, actors, null, registry, null, null);
            stage.Start();
            try
            {
                stage.Refresh(1f, Open);
                var block = new MaterialPropertyBlock();
                ChibiFace.ModelFaceRenderer(visual).GetPropertyBlock(block);
                Vector4 want = ChibiBodyStyles.DefaultColors(ChibiBodyStyle.Girl).Hair, got = block.GetColor("_HairColor");
                Assert.Less(Vector4.Distance(want, got), 0.01f);
                Assert.IsNotNull(visual.GetComponent<ChibiFace>(), "표정을 바꿀 수 있다");
            }
            finally { stage.Dispose(); }
        }

        private List<string> Words(PalmStage stage, string id)
        {
            var words = new List<string>();
            foreach (var d in stage.Root.Find("Lane_" + state.Match.Get(id).Seat).GetComponentsInChildren<UnityEngine.UIElements.UIDocument>())
                words.Add(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(d.rootVisualElement, "word").text);
            return words;
        }

        [Test]
        public void FxTracker_OncePerSwipe_EvenWhenServerRewritesTheTick()
        {
            var tracker = new PalmFxTracker();
            var got = new List<PalmFxEvent>();
            var p = new PalmPlayer { EntityId = Me };
            tracker.Observe(p, true, got);
            PalmMatch.ApplySwipe(server.Sequence, p, server.Sequence.Question(0, 0).Answer, Open);
            tracker.Observe(p, true, got);
            p.LastTick += 7;
            tracker.Observe(p, true, got);
            Assert.AreEqual(1, got.Count);
            Assert.AreEqual(0, got[0].Pupil);
            PalmMatch.ApplySwipe(server.Sequence, p, (server.Sequence.Question(1, 0).Answer + 1) % 3, Open + 10);
            tracker.Observe(p, true, got);
            Assert.AreEqual(PalmFxKind.Miss, got[1].Kind);
            PalmMatch.ApplySwipe(server.Sequence, p, (server.Sequence.Question(1, 1).Answer + 1) % 3, Open + 60);
            tracker.Observe(p, true, got);
            Assert.AreEqual(PalmFxKind.LongMiss, got[2].Kind);
        }

        [Test]
        public void FxTracker_FirstSight_IsSilent()
        {
            var got = new List<PalmFxEvent>();
            new PalmFxTracker().Observe(new PalmPlayer { EntityId = Me, Hits = 9, Idx = 9, LastDir = 1, LastOk = true }, true, got);
            Assert.IsEmpty(got, "다시 들어왔을 때 지난 일이 터지지 않는다");
        }

        [Test]
        public void ShownQuestion_KeepsMissedOneWhileStunned()
        {
            var p = state.Me;
            var first = server.Sequence.Question(0, 0);
            state.PredictSwipe((first.Answer + 1) % 3, Open);
            Assert.AreEqual(first.Ink, PalmStage.ShownQuestion(state.Match, p, Open + 5).Value.Ink);
            Assert.AreEqual(server.Sequence.Question(0, 1), PalmStage.ShownQuestion(state.Match, p, p.StunUntilTick).Value);
        }

        [Test]
        public void Rank_UsesServerCopy_NotPrediction()
        {
            server.TrySwipe(Bot, Right(server.Get(Bot)), Open + 5);
            Send(Open + 5);
            state.PredictSwipe(Right(state.Me), Open + 6);
            state.PredictSwipe(Right(state.Me), Open + 7);
            Assert.AreEqual(2, PalmHudViewModel.RankOf(state.Match, Me));
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, -1)]
        [TestCase(3, 2)]
        [TestCase(4, -2)]
        public void LaneSlot_AlternatesSides(int order, int want) => Assert.AreEqual(want, PalmStage.LaneSlot(order));

        [Test]
        public void Look_RobesDarkenEveryTen_LastIsMaster()
        {
            Assert.AreEqual(0, PalmLook.RobeOf(9, 40));
            Assert.AreEqual(1, PalmLook.RobeOf(10, 40));
            Assert.AreEqual(3, PalmLook.RobeOf(38, 40));
            Assert.AreEqual(4, PalmLook.RobeOf(39, 40));
        }

        [Test]
        public void Sounds_AllAudible_NoneClipBadly()
        {
            foreach (PalmSfx sfx in System.Enum.GetValues(typeof(PalmSfx)))
            {
                float peak = 0f;
                foreach (float v in FlappySynth.Render(PalmAudio.Recipe(sfx, 14), 1)) peak = Mathf.Max(peak, Mathf.Abs(v));
                Assert.Greater(peak, 0.05f, sfx.ToString());
                Assert.LessOrEqual(peak, 1f, sfx.ToString());
            }
        }

        //  무대를 진짜로 세워 한 판의 앞부분을 돌린다. 그림 쪽 예외와 되돌리기를 함께 지킨다.
        [Test]
        public void Stage_FullRun_RestoresFogCameraAndBodies()
        {
            var camGo = new GameObject("palm-test-camera");
            spawned.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 33f;
            var controller = camGo.AddComponent<CameraController>();
            typeof(CameraController).GetField("mainCamera", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(controller, cam);
            bool fog = RenderSettings.fog;
            var fogColor = RenderSettings.fogColor;

            var stage = new PalmStage(state, null, new ActorRegistry(), controller, null, null, null);
            var got = new List<PalmFxEvent>();
            stage.Fx += got.Add;
            stage.Start();
            try
            {
                float now = 1f;
                long tick = Open;
                stage.Refresh(now, Open - 1);
                for (int i = 0; i < PalmConfig.Height; i++)
                {
                    if (i == 3 || i == 5)
                    {
                        state.PredictSwipe((Right(state.Me) + 1) % 3, tick);
                        for (int k = 0; k < 40; k++) stage.Refresh(now += 0.05f, tick += 3);
                    }
                    state.PredictSwipe(Right(state.Me), tick);
                    for (int k = 0; k < 4; k++) stage.Refresh(now += 0.05f, tick += 3);
                }
                Assert.IsTrue(state.Me.Done);
                Assert.AreEqual(PalmConfig.Height, got.FindAll(e => e.Kind == PalmFxKind.Clap || e.Kind == PalmFxKind.Pinch).Count);
                Assert.AreEqual(1, got.FindAll(e => e.Kind == PalmFxKind.Miss).Count);
                Assert.AreEqual(1, got.FindAll(e => e.Kind == PalmFxKind.LongMiss).Count);
                Assert.AreEqual(1, got.FindAll(e => e.Kind == PalmFxKind.Finish).Count);
                Assert.IsTrue(stage.TryHead(Bot, out _));
                Assert.AreEqual(48f, cam.fieldOfView);
            }
            finally { stage.Dispose(); }
            Assert.IsNull(GameObject.Find("PalmStage"));
            Assert.AreEqual(fog, RenderSettings.fog);
            Assert.AreEqual(fogColor, RenderSettings.fogColor);
            Assert.AreEqual(33f, cam.fieldOfView);
        }

        //  시안 좌표를 뒤집어 놓은 메시가 안팎이 뒤집히지 않았나 — 뒤집히면 화면에 뒷면(윤곽선 색)만 보인다.
        [Test]
        public void Meshes_FaceOutward()
        {
            using var look = new PalmLook();
            foreach (var mesh in new[] { look.Head, look.Palms[0], look.BoardMesh, look.RobeMeshes[0], look.Gate })
            {
                var v = mesh.vertices; var n = mesh.normals; var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (cross.sqrMagnitude < 1e-12f) continue;
                    Assert.Greater(Vector3.Dot(cross, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]), 0f, mesh.name);
                }
            }
        }
    }
}
