using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>태풍의 눈 그림 크기 규칙 — 판정은 그림보다 크지 않다(치명 조각은 판정 표면이 그림 안, 웃음 장애물은 그림이 판정 반지름까지 닿는다).</summary>
    public class SkydiveStormViewTests
    {
        private const float Eps = 0.01f;
        private readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
        }

        private GameObject Make(string name)
        {
            var go = new GameObject(name);
            made.Add(go);
            return go;
        }

        // 노드 로컬 기준으로 모든 메시 조각의 축 정렬 범위를 잰다.
        private static Bounds LocalBounds(Transform node)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in node.GetComponentsInChildren<MeshFilter>())
            {
                Matrix4x4 m = node.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Bounds mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        // 노드 로컬 기준 모든 꼭짓점(조각 메시의 실제 점).
        private static IEnumerable<Vector3> LocalVertices(Transform node)
        {
            foreach (var mf in node.GetComponentsInChildren<MeshFilter>())
            {
                Matrix4x4 m = node.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                foreach (Vector3 v in mf.sharedMesh.vertices) yield return m.MultiplyPoint3x4(v);
            }
        }

        // 노드 아래 원시 도형(Cube/Sphere/Cylinder) 하나가 노드 로컬 점 p를 오차 tol 안에서 덮는가.
        private static bool Covers(Transform node, Vector3 p, float tol)
        {
            foreach (var mf in node.GetComponentsInChildren<MeshFilter>())
            {
                Vector3 lp = mf.transform.InverseTransformPoint(node.TransformPoint(p));
                Vector3 sc = mf.transform.lossyScale;
                switch (mf.sharedMesh.name)
                {
                    case "Cube":
                        if (Mathf.Abs(lp.x) <= 0.5f + tol / sc.x && Mathf.Abs(lp.y) <= 0.5f + tol / sc.y && Mathf.Abs(lp.z) <= 0.5f + tol / sc.z) return true;
                        break;
                    case "Sphere":
                        if (new Vector3(lp.x * sc.x, lp.y * sc.y, lp.z * sc.z).magnitude <= sc.x * 0.5f + tol) return true;
                        break;
                    case "Cylinder":
                        if (new Vector2(lp.x * sc.x, lp.z * sc.z).magnitude <= sc.x * 0.5f + tol && Mathf.Abs(lp.y * sc.y) <= sc.y + tol) return true;
                        break;
                }
            }
            return false;
        }

        // 판정 도형 표면 위의 점들(조각 로컬).
        private static IEnumerable<Vector3> HitSurface(StormBodyPart part)
        {
            switch (part.Shape)
            {
                case StormBodyShape.Box:
                {
                    Vector3 h = part.Size * 0.5f;
                    for (int ix = -2; ix <= 2; ix++)
                        for (int iy = -2; iy <= 2; iy++)
                            for (int iz = -2; iz <= 2; iz++)
                            {
                                if (Mathf.Abs(ix) < 2 && Mathf.Abs(iy) < 2 && Mathf.Abs(iz) < 2) continue;
                                yield return new Vector3(ix * 0.5f * h.x, iy * 0.5f * h.y, iz * 0.5f * h.z);
                            }
                    break;
                }
                case StormBodyShape.Sphere:
                    foreach (Vector3 d in SphereDirections()) yield return d * part.Size.x;
                    break;
                case StormBodyShape.Capsule:
                {
                    float r = part.Size.x, reach = part.Size.y * 0.5f - r;
                    for (int k = 0; k <= 8; k++)
                    {
                        float y = Mathf.Lerp(-reach, reach, k / 8f);
                        for (int a = 0; a < 12; a++)
                        {
                            float ang = a * Mathf.PI * 2f / 12f;
                            yield return new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                        }
                    }
                    foreach (Vector3 d in SphereDirections())
                    {
                        yield return new Vector3(0f, Mathf.Sign(d.y) * reach, 0f) + d * r;
                    }
                    break;
                }
            }
        }

        private static IEnumerable<Vector3> SphereDirections()
        {
            for (int i = 0; i <= 8; i++)
            {
                float pol = i * Mathf.PI / 8f;
                for (int a = 0; a < 12; a++)
                {
                    float ang = a * Mathf.PI * 2f / 12f;
                    yield return new Vector3(Mathf.Sin(pol) * Mathf.Cos(ang), Mathf.Cos(pol), Mathf.Sin(pol) * Mathf.Sin(ang));
                }
            }
        }

        [Test]
        public void 판정_표면은_그림_안에_있다()
        {
            var specs = StormBodyLayout.ForMap(StormHazardLayout.TyphoonEyeMapId);
            Assert.That(specs.Count, Is.GreaterThan(0));
            var drawn = new HashSet<StormBodyPartKind>();
            var wanted = new HashSet<StormBodyPartKind>();
            int sampled = 0;

            foreach (var spec in specs)
            {
                var body = Make(spec.Name);
                Transform[] nodes = SkydiveStormBodyDress.DressParts(body.transform, spec.Parts, _ => null);
                for (int i = 0; i < spec.Parts.Count; i++)
                {
                    StormBodyPart part = spec.Parts[i];
                    if (part.Kind == StormBodyPartKind.IslandSlab) continue;
                    bool secondaryRoof = part.Kind == StormBodyPartKind.Roof && i > 0 && spec.Parts[i - 1].Kind == StormBodyPartKind.Roof;
                    if (secondaryRoof)
                    {
                        Assert.IsNull(nodes[i], $"{spec.Name} 지붕은 집마다 뿔 하나만");
                        continue;
                    }
                    wanted.Add(part.Kind);
                    Assert.IsNotNull(nodes[i], $"{spec.Name} {part.Kind} 그림이 없다");
                    drawn.Add(part.Kind);

                    if (part.Kind == StormBodyPartKind.Roof)
                    {
                        // 지붕 판정은 뿔 안의 상자 — 그림(뿔)이 더 크다. 처마는 바로 아래 몸통 발자국에서 1m까지만.
                        Bounds b = LocalBounds(nodes[i]);
                        StormBodyPart wall = spec.Parts[i - 1];
                        Assert.That(b.max.x, Is.LessThanOrEqualTo(wall.Size.x * 0.5f + SkydiveStormBodyDress.EaveReach + Eps), spec.Name + " 지붕 x");
                        Assert.That(b.min.x, Is.GreaterThanOrEqualTo(-wall.Size.x * 0.5f - SkydiveStormBodyDress.EaveReach - Eps), spec.Name + " 지붕 -x");
                        Assert.That(b.max.z, Is.LessThanOrEqualTo(wall.Size.z * 0.5f + SkydiveStormBodyDress.EaveReach + Eps), spec.Name + " 지붕 z");
                        Assert.That(b.min.z, Is.GreaterThanOrEqualTo(-wall.Size.z * 0.5f - SkydiveStormBodyDress.EaveReach - Eps), spec.Name + " 지붕 -z");
                        continue;
                    }
                    foreach (Vector3 p in HitSurface(part))
                    {
                        sampled++;
                        Assert.IsTrue(Covers(nodes[i], p, SkydiveStormBodyDress.HitTolerance), $"{spec.Name} {part.Kind} 판정 표면 {p}가 그림 밖");
                    }
                }
            }

            //  양성 대조: 배치표에 나오는 조각 종류가 전부 실제로 그려졌고, 표본이 실제로 쌓였다.
            Assert.That(drawn, Is.EquivalentTo(wanted));
            Assert.That(drawn, Does.Contain(StormBodyPartKind.Roof));
            Assert.That(drawn, Does.Contain(StormBodyPartKind.Crown));
            Assert.That(drawn, Does.Contain(StormBodyPartKind.Log));
            Assert.That(sampled, Is.GreaterThan(1000));
        }

        [Test]
        public void 판정_표면_검사는_작게_그린_그림을_잡아낸다()
        {
            //  음성 대조: 판정보다 작은 구를 그리면 Covers가 거짓이어야 한다.
            var body = Make("Neg");
            var part = new StormBodyPart(StormBodyPartKind.Crown, StormBodyShape.Sphere, Vector3.zero, new Vector3(5f, 0f, 0f), Quaternion.identity, 0);
            var node = new GameObject("n").transform;
            node.SetParent(body.transform, false);
            var ball = CardRushDraw.Primitive(PrimitiveType.Sphere, "Ball", node, null);
            ball.transform.localScale = Vector3.one * 8f;
            int outside = 0;
            foreach (Vector3 p in HitSurface(part)) if (!Covers(node, p, SkydiveStormBodyDress.HitTolerance)) outside++;
            Assert.That(outside, Is.GreaterThan(0));
        }

        [Test]
        public void 흙뿌리_원뿔은_땅_위에만_매달린다()
        {
            int cones = 0;
            foreach (var spec in StormBodyLayout.ForMap(StormHazardLayout.TyphoonEyeMapId))
            {
                if (!spec.Island.HasValue) continue;
                var body = Make(spec.Name);
                var mesh = new Mesh();
                Transform node = SkydiveStormBodyDress.DressIsland(body.transform, mesh, spec.Island.Value, 0x7cc265, _ => null);
                Object.DestroyImmediate(mesh);
                foreach (Transform cone in node)
                {
                    cones++;
                    float x = cone.localPosition.x, z = cone.localPosition.z, r = cone.localScale.x * 0.5f;
                    Assert.IsTrue(StormIsland.IsSolid(spec.Island.Value, x + r, z) && StormIsland.IsSolid(spec.Island.Value, x - r, z)
                        && StormIsland.IsSolid(spec.Island.Value, x, z + r) && StormIsland.IsSolid(spec.Island.Value, x, z - r), $"{spec.Name} 원뿔이 틈 위에");
                    Assert.That(cone.localPosition.y, Is.LessThan(0f));
                }
            }
            Assert.That(cones, Is.GreaterThan(0));
        }

        [Test]
        public void 먹구름_덩이는_판정_반지름까지_닿고_넘지_않는다()
        {
            foreach (float radius in new[] { 7f, 9.5f, 14f })
            {
                for (int seed = 0; seed < 12; seed++)
                {
                    var node = Make("Cloud");
                    SkydiveStormBodyDress.BuildCloudPuffs(node.transform, radius, seed, _ => null);
                    Assert.That(node.transform.childCount, Is.InRange(6, 10));
                    float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
                    foreach (Transform puff in node.transform)
                    {
                        float reach = puff.localPosition.magnitude + puff.localScale.x * 0.5f;
                        Assert.That(reach, Is.LessThanOrEqualTo(radius + Eps), $"r={radius} seed={seed}");
                        top = Mathf.Max(top, puff.localPosition.y + puff.localScale.y * 0.5f);
                        bottom = Mathf.Min(bottom, puff.localPosition.y - puff.localScale.y * 0.5f);
                    }
                    //  위에서 오는 몸이 닿기 전에 구름이 보이도록 꼭대기가 판정 반지름까지 닿는다.
                    Assert.That(top, Is.GreaterThanOrEqualTo(radius - SkydiveStormBodyDress.HitTolerance), $"꼭대기 r={radius} seed={seed}");
                    Assert.That(bottom, Is.LessThanOrEqualTo(-radius + SkydiveStormBodyDress.HitTolerance), $"바닥 r={radius} seed={seed}");
                }
            }
        }

        [Test]
        public void 소는_판정_반지름까지_닿는다()
        {
            var parent = Make("Cows");
            Transform cow = SkydiveStormBodyDress.BuildCow(parent.transform, _ => null);
            Bounds b = LocalBounds(cow);
            Assert.That(b.size.x, Is.GreaterThan(1f), "소가 그려졌다");
            //  구르며 어느 방향으로 돌아도 그림의 가장 먼 점이 판정 반지름 이상, 위아래 한쪽은 반지름에 닿는다.
            float far = 0f;
            foreach (Vector3 v in LocalVertices(cow)) far = Mathf.Max(far, v.magnitude);
            Assert.That(far, Is.GreaterThanOrEqualTo(CowRun.Radius), "가장 먼 점");
            float vertical = Mathf.Max(Mathf.Abs(b.min.y), Mathf.Abs(b.max.y));
            Assert.That(vertical, Is.GreaterThanOrEqualTo(CowRun.Radius - SkydiveStormBodyDress.HitTolerance), "높이");
        }

        [Test]
        public void 지붕_단_비율은_배치표_상수를_쓴다()
        {
            foreach (var spec in StormBodyLayout.ForMap(StormHazardLayout.TyphoonEyeMapId))
            {
                for (int i = 0; i + 1 < spec.Parts.Count; i++)
                {
                    if (spec.Parts[i].Kind != StormBodyPartKind.Roof || spec.Parts[i + 1].Kind != StormBodyPartKind.Roof) continue;
                    if (i > 0 && spec.Parts[i - 1].Kind == StormBodyPartKind.Roof) continue;
                    var body = Make("Roof");
                    var node = new GameObject("n").transform;
                    node.SetParent(body.transform, false);
                    SkydiveStormBodyDress.BuildPart(node, spec.Parts[i], _ => null);
                    Bounds b = LocalBounds(node);
                    //  뿔은 첫 단 상자 바닥에서 시작해 꼭짓점까지: 높이 = 첫 단 높이 / 비율.
                    Assert.That(b.size.y, Is.EqualTo(spec.Parts[i].Size.y / StormBodyLayout.RoofFirstHeightFraction).Within(0.01f));
                    return;
                }
            }
            Assert.Fail("지붕이 없다");
        }
    }
}
