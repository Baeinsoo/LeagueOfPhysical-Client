using System.Collections.Generic;
using GameFramework.World;
using LOP.Event.Entity;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// 스카이다이브 화면 흐름 — 내 몸이 생기면 조작판·HUD·카운트다운, 서버 등수가 오면 완주·관전.
    /// </summary>
    public class SkydiveHudCoordinatorTests
    {
        private sealed class FakeGameDataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        //  열린 뷰는 진짜 화면 없이 껍데기만 만든다 — 코디네이터는 참조를 들고 닫기만 한다.
        private sealed class RecordingWindowManager : LOP.UI.IWindowManager
        {
            public readonly List<LOP.UI.UIView> Opened = new List<LOP.UI.UIView>();
            public readonly List<LOP.UI.UIView> Closed = new List<LOP.UI.UIView>();

            public T Open<T>() where T : LOP.UI.UIView
            {
                var view = (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));
                Opened.Add(view);
                return view;
            }

            public System.IDisposable RegisterViewFactory<T>(System.Func<T> factory) where T : LOP.UI.UIView => null;
            public void Close(LOP.UI.UIView view) => Closed.Add(view);
            public bool Back() => false;
            public Cysharp.Threading.Tasks.UniTask<TResult> OpenModalAsync<TView, TResult>()
                where TView : LOP.UI.UIView, LOP.UI.IResultView<TResult> => default;
        }

        private sealed class CapturingSubscriber<T> : MessagePipe.ISubscriber<T>
        {
            private readonly List<MessagePipe.IMessageHandler<T>> handlers = new List<MessagePipe.IMessageHandler<T>>();

            public System.IDisposable Subscribe(MessagePipe.IMessageHandler<T> handler, params MessagePipe.MessageHandlerFilter<T>[] filters)
            {
                handlers.Add(handler);
                return new Noop();
            }

            public void Publish(T message)
            {
                foreach (var h in handlers) h.Handle(message);
            }

            private sealed class Noop : System.IDisposable
            {
                public void Dispose() { }
            }
        }

        private sealed class NoSpectate : ISpectateTargets
        {
            public IReadOnlyList<string> Candidates => System.Array.Empty<string>();
            public string Current => null;
            public void Refresh() { }
            public void Next() { }
            public void Prev() { }
        }

        private RecordingWindowManager windows;
        private Entity me;
        private CapturingSubscriber<MatchEndedToC> matchEnded;
        private SkydiveHudCoordinator coordinator;

        [SetUp]
        public void SetUp()
        {
            var registry = new EntityRegistry();
            me = new Entity("me");
            me.Add(new FinishState());
            me.Add(new FinishPlacement());
            registry.Add(me);

            windows = new RecordingWindowManager();
            matchEnded = new CapturingSubscriber<MatchEndedToC>();
            var created = new CapturingSubscriber<EntityCreated>();
            coordinator = new SkydiveHudCoordinator(new FakeGameDataStore { userEntityId = "me" }, windows, registry,
                created, matchEnded, new NoSpectate(), new AppStateMachine(null, null),
                new MatchLeaveRequester(new CapturingSubscriber<LeaveMatchToC>(), _ => { }),
                new ActorRegistry(), null);
            ((VContainer.Unity.IInitializable)coordinator).Initialize();
            created.Publish(new EntityCreated("me"));
        }

        [TearDown]
        public void TearDown() => coordinator.Dispose();

        private int CountOpened<T>() where T : LOP.UI.UIView => windows.Opened.FindAll(v => v is T).Count;

        private void FinishMe()
        {
            me.Get<FinishState>().FinishedTick = 4012;
            me.Get<FinishPlacement>().Value = 2;
        }

        [Test]
        public void OpensRaceWindows_OnMyEntity()
        {
            Assert.AreEqual(1, CountOpened<LOP.UI.SkydivePadView>());
            Assert.AreEqual(1, CountOpened<LOP.UI.RaceHudView>());
            Assert.AreEqual(1, CountOpened<LOP.UI.DebugHudView>());
            Assert.AreEqual(1, CountOpened<LOP.UI.RaceStartView>());
            Assert.AreEqual(0, CountOpened<LOP.UI.RaceFinishView>());
        }

        [Test]
        public void Finished_ClosesPad_NoReopen()
        {
            coordinator.Tick();
            Assert.AreEqual(0, windows.Closed.Count, "달리는 중엔 아무것도 안 닫는다");

            FinishMe();
            coordinator.Tick();
            coordinator.Tick();

            Assert.AreEqual(1, windows.Closed.FindAll(v => v is LOP.UI.SkydivePadView).Count);
            Assert.AreEqual(1, CountOpened<LOP.UI.RaceFinishView>(), "두 번째 틱에 다시 열지 않는다");
            Assert.AreEqual(1, CountOpened<LOP.UI.RaceSpectateView>());
        }

        [Test]
        public void PredictedFinish_WithoutPlacement_KeepsPad()
        {
            me.Get<FinishState>().FinishedTick = 4012;
            coordinator.Tick();
            Assert.AreEqual(0, windows.Closed.Count);
        }

        //  내 예측은 결승을 못 봤는데(정령을 놓쳤다고 예측) 서버는 잡았다고 등수를 줬다. 결승 틱은 스냅에 안 실려
        //  예측이 끝내 결승으로 안 바뀌므로, 서버 등수만으로 닫지 않으면 조작판이 영영 남는다.
        [Test]
        public void 서버_등수만_와도_결승_화면으로_넘어간다()
        {
            me.Get<FinishPlacement>().Value = 1;
            coordinator.Tick();

            Assert.AreEqual(1, windows.Closed.FindAll(v => v is LOP.UI.SkydivePadView).Count);
            Assert.AreEqual(1, CountOpened<LOP.UI.RaceFinishView>());
        }

        [Test]
        public void MatchEnded_NoFinishWindow()
        {
            matchEnded.Publish(new MatchEndedToC());
            FinishMe();
            coordinator.Tick();

            Assert.AreEqual(0, CountOpened<LOP.UI.RaceFinishView>());
            Assert.AreEqual(0, windows.Closed.Count);
        }

        [Test]
        public void ShouldEnterFinish_Rules()
        {
            Assert.IsTrue(SkydiveHudCoordinator.ShouldEnterFinish(false, true, true));
            Assert.IsFalse(SkydiveHudCoordinator.ShouldEnterFinish(true, true, true));
            Assert.IsFalse(SkydiveHudCoordinator.ShouldEnterFinish(false, false, true));
            Assert.IsFalse(SkydiveHudCoordinator.ShouldEnterFinish(false, true, false));
        }
    }
}
