using System.Collections.Generic;
using GameFramework.World;
using LOP;
using NUnit.Framework;
using UnityEngine;

/// <summary>열차 꼬리 바람을 타는 표시 — 탈 때 켜지고 벗어나면 꺼지나, 소리는 내 것만 한 번 나나.</summary>
public class FlappyTailWindFxTests
{
    private sealed class FakeAudio : IFlappyAudio
    {
        public readonly List<FlappySfx> Played = new List<FlappySfx>();
        public void Play(FlappySfx sfx) => Played.Add(sfx);
        public void StartMusic() { }
        public void StopMusic() { }
        public void SetFinalStretch(bool on) { }
        public void DuckMusic() { }
    }

    private readonly List<GameObject> made = new List<GameObject>();
    private readonly Dictionary<string, UnityEngine.Transform> views = new Dictionary<string, UnityEngine.Transform>();
    private FakeAudio audio;
    private FlappyTailWindFx fx;
    private EntityRegistry registry;

    [SetUp]
    public void SetUp()
    {
        var path = New("path").AddComponent<FlappyRailPath>();
        path.StartX = -100f; path.Step = 100f; path.Heights = new[] { 0f, 0f, 0f };
        var car = New("car").AddComponent<FlappyPathMover>();
        car.Path = path; car.TailWind = true; car.RearOffset = 1.5f; car.WindFromX = -90f; car.WindToX = 90f;
        car.transform.position = new Vector3(10f, 0f, 0f);   // 뒤끝 8.5 m
        var field = new FlappyPathMoverField();
        field.Add(car);
        registry = new EntityRegistry();
        foreach (string id in new[] { "me", "other" })
        {
            var e = new Entity(id);
            e.Add(new EntityKind(EntityType.Character));
            e.Add(new FlappyStun());
            registry.Add(e);
            views[id] = New("view_" + id).transform;
            views[id].position = new Vector3(-30f, 1f, 0f);
        }
        audio = new FakeAudio();
        var config = new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10f, gravity: 33f, maxFallSpeed: 11f, bodyRadius: 0.45f, bodyHeight: 0.9f, restitution: 0.35f,
                                      stunTime: 1.2f, invulnTime: 0.6f, dashMult: 2.2f, dashDuration: 0.48f, dashChargeBase: 0f, dashChargeDive: 1.3f);
        fx = new FlappyTailWindFx(new PlayerContext { entityId = "me" }, registry, field, config, null, audio) { viewLookup = id => views[id] };
    }

    [TearDown]
    public void TearDown()
    {
        fx.Dispose();
        foreach (var go in made) { if (go != null) { Object.DestroyImmediate(go); } }
        made.Clear();
        views.Clear();
    }

    private GameObject New(string name) { var go = new GameObject(name); made.Add(go); return go; }

    private void Put(string id, float x) { views[id].position = new Vector3(x, 1f, 0f); fx.Tick(0.6f); }

    [Test]
    public void 바람에_들어가면_켜지고_벗어나면_꺼진다()
    {
        fx.Tick(0.6f);
        Assert.IsFalse(fx.IsRiding("me"));
        Put("me", 5f);
        Assert.IsTrue(fx.IsRiding("me"));
        Put("me", -10f);
        Assert.IsFalse(fx.IsRiding("me"));
    }

    [Test]
    public void 소리는_내가_탈_때만_한_번_난다()
    {
        Put("other", 5f);
        Assert.IsTrue(fx.IsRiding("other"), "남이 타는 것도 보여야 한다");
        Assert.IsEmpty(audio.Played);
        Put("me", 5f);
        Put("me", 5.1f);
        CollectionAssert.AreEqual(new[] { FlappySfx.Whoosh }, audio.Played);
    }

    [Test]
    public void 기절하면_꺼진다()
    {
        Put("me", 5f);
        registry.Get("me").Get<FlappyStun>().StunRemaining = 1f;
        fx.Tick(0.02f);
        Assert.IsFalse(fx.IsRiding("me"));
    }
}
