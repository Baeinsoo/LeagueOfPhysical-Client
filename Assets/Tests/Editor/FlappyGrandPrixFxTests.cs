using System.Collections.Generic;
using LOP;
using LOP.Tests;
using NUnit.Framework;
using UnityEngine;

/// <summary>광산 그랑프리의 경고등·쿵·바람 줄 — 박자를 시뮬과 같은 식으로 읽어, 등이 켜지고 나서 움직이고 멈추는 순간에 쿵 한다.</summary>
public class FlappyGrandPrixFxTests
{
    private const float Dt = 0.02f, Far = 5000f;   // 열린 맵 씬의 진짜 굴착기와 섞이지 않게 멀리 둔다
    //  굴착기와 같은 박자: 멈칫 0.9초 → 1.1초 만에 확 → 멈칫 → 확.
    private static readonly Vector2[] Bite = { new Vector2(0f, 2f), new Vector2(0.9f, 2f), new Vector2(2f, -2f), new Vector2(2.9f, -2f), new Vector2(4f, 2f) };
    private readonly List<Object> spawned = new List<Object>();
    private readonly List<float> traumas = new List<float>();
    private readonly List<Vector3> dusts = new List<Vector3>();
    private FakeFlappyAudio audio;
    private FlappyGrandPrixFx fx;
    private long tick;
    private float view;

    [SetUp]
    public void SetUp()
    {
        traumas.Clear();
        dusts.Clear();
        tick = 0;
        view = Far;
        audio = new FakeFlappyAudio();
        fx = new FlappyGrandPrixFx(() => tick, () => Dt, () => view, traumas.Add, dusts.Add, audio);
    }

    [TearDown]
    public void TearDown()
    {
        fx.Dispose();
        foreach (var o in spawned) { if (o != null) { Object.DestroyImmediate(o); } }
        spawned.Clear();
    }

    private T Make<T>(string name, Transform parent, Vector3 at) where T : Component
    {
        var go = new GameObject(name);
        spawned.Add(go);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        return typeof(T) == typeof(Transform) ? (T)(Component)go.transform : go.AddComponent<T>();
    }

    private FlappyCycleMover Digger()
    {
        Transform map = Make<FlappyCorridorLine>("Map", null, Vector3.zero).transform;
        var m = Make<FlappyCycleMover>("Digger", map, Vector3.zero);
        m.Period = 4f;
        m.Keys = Bite;
        m.Wheels = new[] { Make<Transform>("Wheel", m.transform, new Vector3(Far, 0f, 0f)) };
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Beacon" };
        spawned.Add(material);
        Make<MeshRenderer>(FlappyGrandPrixFx.BeaconPrefix + "a", m.transform, new Vector3(Far, 0f, 0f)).sharedMaterial = material;
        return m;
    }

    private void RunTo(long to) { for (; tick < to; tick++) { fx.Tick(Dt); } }

    [TestCase(0.0, false, 0.9f)]
    [TestCase(0.5, false, 0.4f)]
    [TestCase(0.9, true, 0f)]
    [TestCase(1.98, true, 0f)]
    [TestCase(2.0, false, 0.9f)]
    [TestCase(3.0, true, 0f)]
    public void 다음_움직임까지_남은_시간을_안다(double s, bool moving, float until)
    {
        Assert.AreEqual(moving, FlappyGrandPrixFx.MovingAt(Bite, 4f, s, out float left));
        Assert.AreEqual(until, left, 1e-4f);
    }

    [Test]
    public void 표의_마지막_움직임_뒤에는_다음_바퀴를_센다()
    {
        var keys = new[] { new Vector2(0.5f, 0f), new Vector2(1f, -3f) };
        Assert.IsFalse(FlappyGrandPrixFx.MovingAt(keys, 4f, 3d, out float left));
        Assert.AreEqual(1.5f, left, 1e-4f);
    }

    [Test]
    public void 경고등은_덮치기_직전에_깜박이고_덮치는_동안_켜져_있다()
    {
        Digger();
        int early = 0, warned = 0, moving = 0;
        for (; tick < 100; tick++)
        {
            fx.Tick(Dt);
            int lit = fx.LitBeacons;
            if (tick < 22) { early += lit; }
            else if (tick < 45) { warned += lit; }
            else { moving += lit; }
        }
        Assert.AreEqual(0, early, "멈칫한 앞쪽엔 꺼져 있다");
        Assert.That(warned, Is.InRange(6, 20), "직전 0.45초엔 깜박인다(켜짐과 꺼짐이 섞인다)");
        Assert.AreEqual(55, moving, "덮치는 동안은 내내 켜져 있다");
    }

    [Test]
    public void 덮치고_멈춘_순간_한_번_쿵_하고_먼지가_난다()
    {
        Digger();
        RunTo(100);
        Assert.IsEmpty(traumas, "움직이는 동안은 아직");
        RunTo(120);
        Assert.AreEqual(1, traumas.Count);
        Assert.AreEqual(1, dusts.Count, "바퀴마다 한 번");
        Assert.AreEqual(1, audio.Played.FindAll(s => s == FlappySfx.CrashFar).Count);
        Assert.AreEqual(1, audio.Played.FindAll(s => s == FlappySfx.Rumble).Count, "덮치기 직전 우르르도 한 번");
    }

    //  큰 바퀴는 위(아래 끝 y=+3), 맞은편 작은 바퀴는 아래(위 끝 y=−2). 틈 한가운데는 y=0.5다.
    private (FlappyCycleMover m, Transform drawn, Transform judged) FacingDigger()
    {
        FlappyCycleMover m = Digger();
        Transform main = m.Wheels[0], jaw = Make<Transform>("Jaw", m.transform, new Vector3(Far, -5f, 0f)), side = Make<Transform>("SideJaw", m.transform, new Vector3(Far + 5f, -1f, 0f));
        main.localPosition = new Vector3(Far, 11f, 0f);
        Make<SphereCollider>("Hub", main, Vector3.zero).radius = 5f;
        var tooth = Make<SphereCollider>("Tooth", main, new Vector3(6.5f, 0f, 0f));
        tooth.radius = 1.5f;
        Make<SphereCollider>("Hub", jaw, Vector3.zero).radius = 3f;
        Make<SphereCollider>("Hub", side, Vector3.zero).radius = 3f;
        m.Wheels = new[] { main, side, jaw };
        return (m, Make<MeshRenderer>("BigWheel", main, Vector3.zero).transform, tooth.transform);
    }

    [TestCase(5, 0, -1)]
    [TestCase(20, 1, -1)]
    [TestCase(35, 2, -1)]
    [TestCase(60, 3, -1)]
    [TestCase(105, 0, 1)]
    [TestCase(135, 2, 1)]
    [TestCase(170, 3, 1)]
    public void 화살표는_다음에_갈_쪽을_가리키고_멈춘_동안_한_칸씩_켜진다(int at, int lit, int direction)
    {
        FacingDigger();
        tick = at;
        fx.Tick(Dt);
        Assert.AreEqual(3, fx.Arrows.Count);
        Assert.AreEqual(lit, fx.LitArrows);
        foreach (SpriteRenderer a in fx.Arrows) { Assert.AreEqual(direction, Mathf.RoundToInt(a.transform.up.y)); }
    }

    [Test]
    public void 화살표는_큰_바퀴와_마주_보는_바퀴_사이_틈_한가운데에_선다()
    {
        var (m, _, _) = FacingDigger();
        fx.Tick(Dt);
        Assert.AreEqual(0.5f, fx.Arrows[1].transform.position.y, 1e-3f);
        Assert.AreEqual(Far, fx.Arrows[1].transform.position.x, 1e-3f);
        m.transform.position += Vector3.up * 2f;
        fx.Tick(Dt);
        Assert.AreEqual(2.5f, fx.Arrows[1].transform.position.y, 1e-3f, "틈이 움직이면 같이 움직인다");
    }

    [Test]
    public void 카메라가_아직_없으면_화살표는_안_보인다()
    {
        fx.Dispose();
        fx = new FlappyGrandPrixFx(() => tick, () => Dt, () => null, traumas.Add, dusts.Add, audio);
        FacingDigger();
        fx.Tick(Dt);
        Assert.AreEqual(3, fx.Arrows.Count);
        foreach (SpriteRenderer a in fx.Arrows) { Assert.IsFalse(a.enabled); }
    }

    [Test]
    public void 화면_밖_굴착기의_화살표는_숨는다()
    {
        FacingDigger();
        fx.Tick(Dt);
        view = Far - 60f;
        fx.Tick(Dt);
        foreach (SpriteRenderer a in fx.Arrows) { Assert.IsFalse(a.enabled); }
    }

    [Test]
    public void 움직이기_직전에만_바퀴_그림이_떨고_판정은_그대로다()
    {
        var (_, drawn, judged) = FacingDigger();
        Vector3 toothHome = judged.position;
        float calm = 0f, shaken = 0f, moving = 0f;
        for (; tick < 100; tick++)
        {
            fx.Tick(Dt);
            float off = drawn.localPosition.magnitude;
            if (tick < 22) { calm = Mathf.Max(calm, off); } else if (tick < 45) { shaken = Mathf.Max(shaken, off); } else { moving = Mathf.Max(moving, off); }
            Assert.AreEqual(toothHome, judged.position);
        }
        Assert.AreEqual(0f, calm, 1e-5f);
        Assert.That(shaken, Is.InRange(0.04f, FlappyGrandPrixFx.ShakeAmplitude + 1e-4f));
        Assert.AreEqual(0f, moving, 1e-5f, "움직이기 시작하면 제자리로 돌아온다");
    }

    [Test]
    public void 맵이_늦게_떠도_연출이_나온다()
    {
        bool arrived = false;
        fx.Dispose();
        fx = new FlappyGrandPrixFx(() => tick, () => Dt, () => view, traumas.Add, dusts.Add, audio, () => arrived);
        for (int i = 0; i < 1500; i++) { fx.Tick(Dt); }   // 30초 동안 맵이 없다
        Digger();
        arrived = true;
        RunTo(120);
        Assert.AreEqual(1, traumas.Count);
    }

    [Test]
    public void 먼_굴착기는_흔들지_않는다()
    {
        Digger();
        view = Far - 30f;
        RunTo(400);
        Assert.IsEmpty(traumas);
        Assert.IsEmpty(audio.Played);
    }

    [TestCase(5000f, true)]
    [TestCase(4000f, false)]
    public void 바람_줄은_바람이_부는_구간에서만_보인다(float windFrom, bool visible)
    {
        Digger();
        var path = Make<FlappyRailPath>("Rail", null, Vector3.zero);
        path.Heights = new[] { 0f, 0f };
        var car = Make<FlappyPathMover>("Car", null, new Vector3(Far + 5f, 0f, 0f));
        car.Path = path;
        car.TailWind = true;
        car.RearOffset = 1.5f;
        car.WindFromX = windFrom;
        car.WindToX = windFrom + 100f;
        fx.Tick(Dt);
        Assert.AreEqual(visible, fx.VisibleWindLines > 0);
    }
}
