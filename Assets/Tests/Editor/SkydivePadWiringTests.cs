using System;
using System.Reflection;
using GameFramework;
using LOP.UI;
using MessagePipe;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>조작판 배선: 진짜 되돌림 핸들러 경로로 알림이 뜨고, 스태미나 고리는 화면 기준 오른쪽 위에 놓인다.</summary>
    public class SkydivePadWiringTests
    {
        private sealed class FakeStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private sealed class FakeSubscriber : ISubscriber<WorldEventBatchToC>
        {
            public IMessageHandler<WorldEventBatchToC> Handler;
            public IDisposable Subscribe(IMessageHandler<WorldEventBatchToC> handler, params MessageHandlerFilter<WorldEventBatchToC>[] filters)
            {
                Handler = handler;
                return new Empty();
            }
            private sealed class Empty : IDisposable { public void Dispose() { } }
        }

        private sealed class FakeContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        [Test]
        public void RespawnEvent_ThroughHandler_ShowsBandAndFlash()
        {
            var sub = new FakeSubscriber();
            var handler = new SkydiveRespawnHandler(new FakeStore { userEntityId = "me" }, sub);
            ((VContainer.Unity.IInitializable)handler).Initialize();
            var vm = new SkydivePadViewModel(null, null, null, null, default, null, null, null, null, handler);
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/SkydivePad/SkydivePad.uxml").Instantiate();
            var view = new SkydivePadView(vm);
            view.Initialize(root);
            view.OnOpen();

            var batch = new WorldEventBatchToC { Tick = 10 };
            batch.Events.Add(WorldEventWire.ToWire(new SkydiveRespawnEvent("me", SkydiveRespawnCause.Laser, 2)));
            sub.Handler.Handle(batch);

            Assert.AreEqual("레이저! 저장 지점으로", root.Q<Label>("notice-band").text);
            Assert.Greater(root.Q("respawn-flash").style.opacity.value, 0.5f);
        }

        [Test]
        public void RingAnchor_IsOnCameraRight_EvenWhenBodyFacesCamera()
        {
            var camGo = new GameObject("cam");
            var actorGo = new GameObject("Actor_me");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                camGo.transform.rotation = Quaternion.identity;   // 오른쪽 = +x

                var view = actorGo.AddComponent<LOPEntityView>();
                var actor = actorGo.AddComponent<LOPActor>();
                actor.SetEntityId("me");
                actor.SetView(view);
                var visual = new GameObject("Visual_me");
                visual.transform.SetParent(actorGo.transform, false);
                visual.transform.position = new Vector3(5f, 10f, 0f);
                visual.transform.rotation = Quaternion.Euler(0f, 180f, 0f);   // 몸이 카메라를 본다
                typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(view, visual);
                var actors = new ActorRegistry();
                actors.Add(actor);

                var vm = new SkydivePadViewModel(null, null, new FakeContext { entityId = "me" }, null, default, null, null, null, actors, null);
                vm.cameraProvider = () => cam;

                Assert.IsTrue(vm.TryGetRingAnchor(out var world));
                Assert.Greater(world.x, 5f, "고리가 화면 왼쪽으로 갔다");
                Assert.AreEqual(5.6f, world.x, 1e-4f);
                Assert.AreEqual(11.8f, world.y, 1e-4f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(actorGo);
            }
        }
    }
}
