using GameFramework.World;
using LOP;
using NUnit.Framework;
using UnityEngine;

public class SkydiveSeeThroughTests
{
    private sealed class FakeContext : IPlayerContext
    {
        public GameFramework.ISession session { get; set; }
        public string entityId { get; set; }
        public LOPActor actor { get; set; }
    }

    private static float On => Shader.GetGlobalFloat(SkydiveSeeThrough.OnId);
    private static float Y => Shader.GetGlobalFloat(SkydiveSeeThrough.YId);

    [SetUp]
    public void SetUp()
    {
        Shader.SetGlobalFloat(SkydiveSeeThrough.OnId, 0f);
        Shader.SetGlobalFloat(SkydiveSeeThrough.YId, -1f);
    }

    [TearDown]
    public void TearDown()
    {
        Shader.SetGlobalFloat(SkydiveSeeThrough.OnId, 0f);
    }

    private static (SkydiveSeeThrough sut, EntityRegistry registry, FakeContext ctx) Make()
    {
        var registry = new EntityRegistry();
        var ctx = new FakeContext();
        return (new SkydiveSeeThrough(ctx, registry), registry, ctx);
    }

    private static void AddMe(EntityRegistry registry, FakeContext ctx, float altitude)
    {
        var e = new Entity("me");
        e.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(3f, altitude, -2f) });
        registry.Add(e);
        ctx.entityId = "me";
    }

    [Test]
    public void 내_몸이_있으면_켜고_내_높이를_셰이더에_준다()
    {
        var (sut, registry, ctx) = Make();
        AddMe(registry, ctx, 812.5f);

        sut.LateTick();

        Assert.That(On, Is.EqualTo(1f));
        Assert.That(Y, Is.EqualTo(812.5f));
    }

    [Test]
    public void 높이가_바뀌면_따라간다()
    {
        var (sut, registry, ctx) = Make();
        AddMe(registry, ctx, 900f);
        sut.LateTick();

        registry.Get("me").Get<GameFramework.World.Transform>().Position = new System.Numerics.Vector3(0f, 400f, 0f);
        sut.LateTick();

        Assert.That(Y, Is.EqualTo(400f));
    }

    [Test]
    public void 내_몸이_아직_없으면_끈다()
    {
        Shader.SetGlobalFloat(SkydiveSeeThrough.OnId, 1f);
        var (sut, _, _) = Make();

        sut.LateTick();

        Assert.That(On, Is.EqualTo(0f));
    }

    [Test]
    public void 내_몸이_사라지면_끈다()
    {
        var (sut, registry, ctx) = Make();
        AddMe(registry, ctx, 700f);
        sut.LateTick();
        Assume.That(On, Is.EqualTo(1f));

        registry.Remove("me");
        sut.LateTick();

        Assert.That(On, Is.EqualTo(0f));
    }

    [Test]
    public void 판이_끝나면_꺼서_다른_모드로_새지_않는다()
    {
        var (sut, registry, ctx) = Make();
        AddMe(registry, ctx, 700f);
        sut.LateTick();
        Assume.That(On, Is.EqualTo(1f));

        sut.Dispose();

        Assert.That(On, Is.EqualTo(0f));
    }

    [Test]
    public void 툰_셰이더가_비치기_값을_읽는다()
    {
        //  셰이더가 이 이름을 안 쓰면 C#이 아무리 값을 줘도 화면은 그대로다 — 이름이 어긋나지 않게 묶는다.
        string source = System.IO.File.ReadAllText("Assets/Shaders/LOP/LOPToon.shader");
        StringAssert.Contains("_LOPSeeThroughOn", source);
        StringAssert.Contains("_LOPSeeThroughY", source);
    }

    [Test]
    public void 캐릭터_몸_재질은_비치기에서_빠진다()
    {
        //  셰이더는 정점 영역으로 칠하는 재질(_UseRegions)을 캐릭터 몸으로 보고 비우지 않는다.
        //  캐릭터 툰 재질이 이 표시를 잃으면 남의 몸·내 몸이 점으로 지워진다.
        string source = System.IO.File.ReadAllText("Assets/Shaders/LOP/LOPToon.shader");
        StringAssert.Contains("_LOPSeeThroughOn < 0.5 || _UseRegions > 0.5h", source);

        var toon = Shader.Find("LOP/Toon");
        int checkedCount = 0;
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Material", new[] { "Assets/Characters", "Assets/Art/Characters" }))
        {
            var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (m == null || m.shader != toon) continue;   // LOP/ToonCharacter는 비치기 코드가 아예 없다
            Assert.That(m.GetFloat("_UseRegions"), Is.EqualTo(1f), m.name);
            checkedCount++;
        }
        Assert.That(checkedCount, Is.GreaterThanOrEqualTo(1), "LOP/Toon을 쓰는 캐릭터 재질");
    }

    //  선수 셰이더에는 비치기 코드가 없어야 한다 — 있으면 가림 처리 때 내 몸까지 점으로 지워진다.
    [Test]
    public void 선수_재질은_비치기를_모르는_셰이더를_쓴다()
    {
        StringAssert.DoesNotContain("_LOPSeeThrough", System.IO.File.ReadAllText("Assets/Shaders/LOP/LOPToonCharacter.shader"));
        var player = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab");
        var renderers = player.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Assert.That(renderers.Length, Is.EqualTo(13));   // 두 캐릭터의 머리·머리카락·살·윗옷·바지·신발 + 소년 고글
        foreach (var r in renderers)
        foreach (var m in r.sharedMaterials)
        {
            Assert.That(m.shader.name, Is.EqualTo("LOP/ToonCharacter"), r.name);
        }
    }
}
