using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using LOP.UI;
using Newtonsoft.Json;
using NUnit.Framework;
using R3;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>첫 선수 고르기 — 언제 열리나, 저장, 선수 자리와 누르는 칸, 줄 세우기.</summary>
    public class CharacterSelectTests
    {
        private sealed class FakeUserDataStore : IUserDataStore
        {
            public User user { get; set; } = new User { id = "me" };
            public UserProfile userProfile { get; set; }
            public ReadOnlyReactiveProperty<UserLocation> userLocation => null;
            public IReadOnlyDictionary<int, UserRating> userRatingByQueueId => null;
            public void Clear() { }
        }

        private readonly List<SetCharacterAppearanceRequest> _sent = new();
        private readonly ReactiveProperty<LobbyFlow> _flow = new(LobbyFlow.Checking);
        private CharacterAppearanceStore _store;
        private GameObject _host;

        [SetUp]
        public void SetUp()
        {
            _sent.Clear();
            _flow.Value = LobbyFlow.Checking;
        }

        [TearDown]
        public void TearDown()
        {
            if (_host != null) UnityEngine.Object.DestroyImmediate(_host);
        }

        private static CharacterAppearanceResponse Saved(int skin, int hair, int body, bool? chosen) => new()
        {
            code = ResponseCode.SUCCESS,
            characterAppearance = new CharacterAppearanceDto { skinColorId = skin, hairColorId = hair, bodyStyleId = body },
            bodyStyleChosen = chosen,
        };

        private CharacterSelectViewModel NewViewModel(bool? chosenBefore,
            Func<SetCharacterAppearanceRequest, UniTask<CharacterAppearanceResponse>> save = null)
        {
            var users = new FakeUserDataStore();
            _store = new CharacterAppearanceStore(users, (_, __) => UniTask.FromResult(Saved(103, 202, 1, chosenBefore)));
            _store.RefreshAsync(CancellationToken.None).Forget();
            return new CharacterSelectViewModel(_store, users, _flow, (_, request, __) =>
            {
                _sent.Add(request);
                return save != null ? save(request) : UniTask.FromResult(Saved(request.skinColorId, request.hairColorId, request.bodyStyleId.Value, true));
            });
        }

        [TestCase(LobbyFlow.Checking, CharacterSelectState.Waiting)]
        [TestCase(LobbyFlow.Idle, CharacterSelectState.Open)]
        [TestCase(LobbyFlow.Busy, CharacterSelectState.Off)]
        public void 고른_적_없으면_쉬고_있을_때만_연다(LobbyFlow flow, CharacterSelectState expected)
        {
            using var vm = NewViewModel(false);
            _flow.Value = flow;
            Assert.AreEqual(expected, vm.State.CurrentValue);
        }

        [Test]
        public void 확인이_늦으면_이번_로비에서는_띄우지_않는다()
        {
            using var vm = NewViewModel(false);
            vm.GiveUpWaiting();
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
            _flow.Value = LobbyFlow.Idle;
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
        }

        [Test]
        public void 이미_열렸으면_늦음_처리가_닫지_않는다()
        {
            using var vm = NewViewModel(false);
            _flow.Value = LobbyFlow.Idle;
            vm.GiveUpWaiting();
            Assert.AreEqual(CharacterSelectState.Open, vm.State.CurrentValue);
        }

        [Test]
        public void 경기로_돌아가던_로비에서는_다시_확인해도_띄우지_않는다()
        {
            using var vm = NewViewModel(false);
            _flow.Value = LobbyFlow.Busy;
            _flow.Value = LobbyFlow.Checking;
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
            _flow.Value = LobbyFlow.Idle;
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
        }

        [Test]
        public void 로비에_들어온_뒤_알게_되면_띄우지_않는다()
        {
            using var vm = NewViewModel(null);
            _flow.Value = LobbyFlow.Idle;
            _store.Apply(Saved(103, 202, 1, false));
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue, "라커룸 위에 겹쳐 뜨지 않게");
        }

        [Test]
        public void 저장에_실패한_뒤에만_나중에_고를_수_있다()
        {
            using var vm = NewViewModel(false, _ => UniTask.FromException<CharacterAppearanceResponse>(new Exception("끊김")));
            _flow.Value = LobbyFlow.Idle;
            vm.Skip();
            Assert.AreEqual(CharacterSelectState.Open, vm.State.CurrentValue);

            vm.Choose(ChibiBodyStyle.Girl);
            vm.ConfirmAsync().Forget();
            vm.Skip();
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
            Assert.IsTrue(_store.NeedsBodyStyleChoice.CurrentValue, "다음 로비에서 다시 묻는다");
        }

        [TestCase(true)]
        [TestCase(null)]
        public void 고른_적_있거나_모르면_열지_않는다(bool? chosen)
        {
            using var vm = NewViewModel(chosen);
            _flow.Value = LobbyFlow.Idle;
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
        }

        [Test]
        public void 아무도_안_눌렀으면_시작해도_보내지_않는다()
        {
            using var vm = NewViewModel(false);
            _flow.Value = LobbyFlow.Idle;
            Assert.IsNull(vm.Chosen.CurrentValue);
            vm.ConfirmAsync().Forget();
            Assert.IsEmpty(_sent);
        }

        //  앞서 라커룸에서 섞어 골랐어도 여기서 누른 것은 눈앞에 선 한 벌이다. 칸을 모르는 백엔드에는 보내지 않는다.
        [TestCase(true)]
        [TestCase(false)]
        public void 고르면_부위를_그_캐릭터의_원래_것으로_저장한다(bool knowsParts)
        {
            using var vm = NewViewModel(false);
            var mixed = Saved(103, 202, 1, false);
            if (knowsParts) (mixed.characterAppearance.headShapeId, mixed.characterAppearance.faceStyleId, mixed.characterAppearance.hairStyleId) = (0, 402, 502);
            _store.Apply(mixed);
            _flow.Value = LobbyFlow.Idle;
            vm.Choose(ChibiBodyStyle.Girl);
            vm.ConfirmAsync().Forget();

            int? want = knowsParts ? 0 : (int?)null;
            Assert.AreEqual((want, want, want), (_sent[0].headShapeId, _sent[0].faceStyleId, _sent[0].hairStyleId));
        }

        [Test]
        public void 고르고_시작하면_색은_그대로_저장하고_닫힌다()
        {
            using var vm = NewViewModel(false);
            _flow.Value = LobbyFlow.Idle;
            vm.Choose(ChibiBodyStyle.Girl);
            vm.ConfirmAsync().Forget();

            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual((103, 202, (int?)2, (bool?)true), (_sent[0].skinColorId, _sent[0].hairColorId, _sent[0].bodyStyleId, _sent[0].bodyStyleChosen));
            Assert.AreEqual(new CharacterAppearance(103, 202, 2), _store.Current.CurrentValue);
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
        }

        [Test]
        public void 저장에_실패하면_남아서_다시_누를_수_있다()
        {
            bool fail = true;
            using var vm = NewViewModel(false, r => fail
                ? UniTask.FromException<CharacterAppearanceResponse>(new Exception("끊김"))
                : UniTask.FromResult(Saved(r.skinColorId, r.hairColorId, r.bodyStyleId.Value, true)));
            _flow.Value = LobbyFlow.Idle;
            vm.Choose(ChibiBodyStyle.Boy);
            vm.ConfirmAsync().Forget();

            Assert.AreEqual(CharacterSelectState.Open, vm.State.CurrentValue);
            Assert.AreEqual(CharacterSelectViewModel.SaveFailedText, vm.Message.CurrentValue);
            Assert.IsFalse(vm.Busy.CurrentValue);

            fail = false;
            vm.ConfirmAsync().Forget();
            Assert.AreEqual(CharacterSelectState.Off, vm.State.CurrentValue);
        }

        [Test]
        public void 저장하는_동안엔_두_번_보내지도_바꾸지도_않는다()
        {
            var pending = new UniTaskCompletionSource<CharacterAppearanceResponse>();
            using var vm = NewViewModel(false, _ => pending.Task);
            _flow.Value = LobbyFlow.Idle;
            vm.Choose(ChibiBodyStyle.Boy);
            vm.ConfirmAsync().Forget();
            vm.ConfirmAsync().Forget();
            vm.Choose(ChibiBodyStyle.Girl);

            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual(ChibiBodyStyle.Boy, vm.Chosen.CurrentValue);
        }

        [Test]
        public void 로비를_떠난_뒤_저장이_끝나도_스토어에는_반영한다()
        {
            var pending = new UniTaskCompletionSource<CharacterAppearanceResponse>();
            var vm = NewViewModel(false, _ => pending.Task);
            _flow.Value = LobbyFlow.Idle;
            vm.Choose(ChibiBodyStyle.Girl);
            vm.ConfirmAsync().Forget();
            vm.Dispose();
            pending.TrySetResult(Saved(103, 202, 2, true));

            Assert.IsFalse(_store.NeedsBodyStyleChoice.CurrentValue);
        }

        [Test]
        public void 라커룸_요청에는_골랐다는_표시를_싣지_않는다()
        {
            StringAssert.DoesNotContain("bodyStyleChosen", JsonConvert.SerializeObject(new SetCharacterAppearanceRequest { bodyStyleId = 1 }));
        }

        [Test]
        public void 로비_흐름은_확인이_끝나야_쉬는_중이다()
        {
            Assert.AreEqual(LobbyFlow.Checking, MatchmakingViewModel.FlowOf(new CheckMatch(null, null, null, null)));
            Assert.AreEqual(LobbyFlow.Idle, MatchmakingViewModel.FlowOf(new Idle(null)));
        }

        [Test]
        public void 자리는_가운데로_모이고_화면_안에서_겹치지_않는다(
            [Values(2, 4)] int count, [Values(1.33f, 1.78f, 2.17f)] float aspect)
        {
            float step = CharacterSelectLayout.Step(count, aspect);
            float first = CharacterSelectLayout.CenterX(0, count, aspect), last = CharacterSelectLayout.CenterX(count - 1, count, aspect);
            Assert.AreEqual(1f, first + last, 1e-4);
            Assert.GreaterOrEqual(first - step * 0.5f, 0.05f);
            Assert.AreEqual(step, CharacterSelectLayout.CenterX(1, count, aspect) - first, 1e-4);
            Assert.Greater(CharacterSelectLayout.Scale(count, aspect, true, true), CharacterSelectLayout.Scale(count, aspect, false, true));
        }

        [Test]
        public void 누르는_칸은_선수_자리와_같은_곳에_놓인다()
        {
            var zones = new VisualElement();
            zones.Add(new Button());
            zones.Add(new Button());
            CharacterSelectView.PlaceZones(zones, 1.78f);
            for (int i = 0; i < 2; i++)
            {
                float center = zones[i].style.left.value.value + zones[i].style.width.value.value * 0.5f;
                Assert.AreEqual(CharacterSelectLayout.CenterX(i, 2, 1.78f) * 100f, center, 1e-3);
            }
        }

        [Test]
        public void 줄에_선_선수는_고른_쪽만_밝고_빛이_따라간다()
        {
            _host = new GameObject("host");
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.transform.SetParent(_host.transform);
            LobbyStage.ConfigureCamera(cam);
            cam.aspect = 1.78f;
            var lineup = new GameObject("lineup").AddComponent<CharacterSelectLineup>();
            lineup.transform.SetParent(_host.transform);
            lineup.Init(cam, ChibiBodyStyles.All, null, null);
            var bodies = new List<GameObject>();
            foreach (var p in lineup.Players)
            {
                var body = new GameObject("body");
                body.transform.SetParent(p.transform);
                p.AttachVisual(body);
                bodies.Add(body);
            }

            lineup.Choose(null);
            lineup.Place(0f);
            Assert.IsFalse(lineup.Glow.activeSelf);
            Assert.AreEqual(bodies[0].transform.localScale.x, bodies[1].transform.localScale.x, 1e-4);
            Assert.AreEqual(CharacterSelectLayout.CenterX(0, 2, 1.78f), cam.WorldToViewportPoint(bodies[0].transform.position).x, 1e-3);

            lineup.Choose(ChibiBodyStyle.Girl);
            lineup.Place(10f);
            Assert.IsTrue(lineup.Glow.activeSelf);
            Assert.AreEqual(bodies[1].transform.position.x, lineup.Glow.transform.position.x, 1e-3);
            Assert.Greater(bodies[1].transform.localScale.x, bodies[0].transform.localScale.x);
            Assert.AreEqual(ResultReaction.Happy, lineup.Players[1].LastReaction);

            lineup.Choose(ChibiBodyStyle.Boy);
            Assert.AreEqual(ResultReaction.None, lineup.Players[1].LastReaction);
        }
    }
}
