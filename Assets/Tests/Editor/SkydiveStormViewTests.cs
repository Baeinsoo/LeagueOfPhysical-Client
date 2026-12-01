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
                    case "StormPyramid":
                    {
                        //  바닥 1×1(y=0)·꼭짓점 y=1인 뿔: 높이 y에서 반폭은 0.5×(1−y).
                        float half = 0.5f * (1f - lp.y);
                        if (lp.y >= -tol / sc.y && lp.y <= 1f + tol / sc.y
                            && Mathf.Abs(lp.x) <= half + tol / sc.x && Mathf.Abs(lp.z) <= half + tol / sc.z) return true;
                        break;
                    }
                    case "Cylinder":
                        if (new Vector2(lp.x * sc.x, lp.z * sc.z).magnitude <= sc.x * 0.5f + tol && Mathf.Abs(lp.y * sc.y) <= sc.y + tol) return true;
                        break;
                }
            }
            return false;
        }

        // 진짜 콜라이더 표면 위의 점들(월드). 도형 규칙을 시험이 다시 짜지 않고 콜라이더에게 가장 가까운 점을 물어 얻는다.
        private static IEnumerable<Vector3> SurfacePoints(Collider c)
        {
            Bounds b = c.bounds;
            float far = b.extents.magnitude * 2f + 1f;
            foreach (Vector3 d in SphereDirections()) yield return c.ClosestPoint(b.center + d * far);
            if (c is BoxCollider bc)
            {
                //  모서리·모서리 가운뎃점·면 가운뎃점을 콜라이더 자기 크기로 직접.
                Vector3 h = bc.size * 0.5f;
                for (int ix = -1; ix <= 1; ix++)
                    for (int iy = -1; iy <= 1; iy++)
                        for (int iz = -1; iz <= 1; iz++)
                        {
                            if (ix == 0 && iy == 0 && iz == 0) continue;
                            yield return bc.transform.TransformPoint(bc.center + new Vector3(ix * h.x, iy * h.y, iz * h.z));
                        }
            }
            else if (c is CapsuleCollider cc)
            {
                Assert.AreEqual(1, cc.direction, "캡슐 축이 Y가 아니다");
                float reach = Mathf.Max(0f, cc.height * 0.5f - cc.radius);
                for (int k = 0; k <= 8; k++)
                {
                    float y = Mathf.Lerp(-reach, reach, k / 8f);
                    for (int a = 0; a < 12; a++)
                    {
                        float ang = a * Mathf.PI * 2f / 12f;
                        yield return cc.transform.TransformPoint(cc.center + new Vector3(Mathf.Cos(ang) * cc.radius, y, Mathf.Sin(ang) * cc.radius));
                    }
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

        private sealed class FakeOldObstacle : MonoBehaviour, IPosedObstacle
        {
            public void Pose(double tick) { }
        }

        // 공용 짓기(StormBodyRebuilder)로 진짜 물체를 세우고, 물체마다 콜라이더가 붙은 노드를 돌려준다.
        private List<Transform> BuildRealBodies(IReadOnlyList<StormBodySpec> specs)
        {
            var holder = Make("RealBodies");
            var field = new ObstacleField();
            var old = new GameObject("Disc_old");
            old.transform.SetParent(holder.transform, false);
            old.AddComponent<FakeOldObstacle>();
            field.Add(old.GetComponent<FakeOldObstacle>());
            Assert.IsTrue(StormBodyRebuilder.EnsureBuilt(field, null, StormHazardLayout.TyphoonEyeMapId, holder.transform));
            Physics.SyncTransforms();
            Transform root = holder.transform.Find("StormBodies");
            Assert.IsNotNull(root);
            Assert.AreEqual(specs.Count, root.childCount, "짓는 물체 수");
            var list = new List<Transform>();
            foreach (Transform t in root) list.Add(t);
            return list;
        }

        [Test]
        public void 판정_표면은_그림_안에_있다()
        {
            var specs = StormBodyLayout.ForMap(StormHazardLayout.TyphoonEyeMapId);
            Assert.That(specs.Count, Is.GreaterThan(0));
            List<Transform> real = BuildRealBodies(specs);
            var sampledPerKind = new Dictionary<StormBodyPartKind, int>();
            var wanted = new HashSet<StormBodyPartKind>();
            int islands = 0;

            for (int s = 0; s < specs.Count; s++)
            {
                StormBodySpec spec = specs[s];
                Transform volume = real[s];
                var body = Make(spec.Name);
                Transform[] nodes = SkydiveStormBodyDress.DressParts(body.transform, spec.Parts, _ => null);
                int child = 0;
                for (int i = 0; i < spec.Parts.Count; i++)
                {
                    StormBodyPart part = spec.Parts[i];
                    if (part.Shape == StormBodyShape.None) continue;
                    Collider col = volume.GetChild(child++).GetComponent<Collider>();
                    Assert.IsNotNull(col, $"{spec.Name} {part.Kind} 콜라이더");

                    if (part.Kind == StormBodyPartKind.IslandSlab)
                    {
                        //  땅덩이는 콜라이더 메시를 그대로 그린다 — 같은 메시이므로 판정 = 그림.
                        var mc = (MeshCollider)col;
                        Transform island = SkydiveStormBodyDress.DressIsland(body.transform, mc.sharedMesh, spec.Island.Value, 0x7cc265, _ => null);
                        Assert.AreSame(mc.sharedMesh, island.GetComponent<MeshFilter>().sharedMesh, $"{spec.Name} 땅덩이 그림 메시");
                        islands++;
                        continue;
                    }

                    bool secondaryRoof = part.Kind == StormBodyPartKind.Roof && i > 0 && spec.Parts[i - 1].Kind == StormBodyPartKind.Roof;
                    int drawIndex = i;
                    while (part.Kind == StormBodyPartKind.Roof && drawIndex > 0 && spec.Parts[drawIndex - 1].Kind == StormBodyPartKind.Roof) drawIndex--;
                    if (secondaryRoof) Assert.IsNull(nodes[i], $"{spec.Name} 지붕은 집마다 뿔 하나만");
                    wanted.Add(part.Kind);
                    Transform node = nodes[drawIndex];
                    Assert.IsNotNull(node, $"{spec.Name} {part.Kind} 그림이 없다");

                    if (part.Kind == StormBodyPartKind.Roof && !secondaryRoof)
                    {
                        Bounds b = LocalBounds(node);
                        StormBodyPart wall = spec.Parts[i - 1];
                        Assert.That(b.max.x, Is.LessThanOrEqualTo(wall.Size.x * 0.5f + SkydiveStormBodyDress.EaveReach + Eps), spec.Name + " 지붕 x");
                        Assert.That(b.min.x, Is.GreaterThanOrEqualTo(-wall.Size.x * 0.5f - SkydiveStormBodyDress.EaveReach - Eps), spec.Name + " 지붕 -x");
                        Assert.That(b.max.z, Is.LessThanOrEqualTo(wall.Size.z * 0.5f + SkydiveStormBodyDress.EaveReach + Eps), spec.Name + " 지붕 z");
                        Assert.That(b.min.z, Is.GreaterThanOrEqualTo(-wall.Size.z * 0.5f - SkydiveStormBodyDress.EaveReach - Eps), spec.Name + " 지붕 -z");
                    }

                    foreach (Vector3 world in SurfacePoints(col))
                    {
                        sampledPerKind.TryGetValue(part.Kind, out int n);
                        sampledPerKind[part.Kind] = n + 1;
                        Vector3 p = node.InverseTransformPoint(volume.InverseTransformPoint(world));
                        Assert.IsTrue(Covers(node, p, SkydiveStormBodyDress.HitTolerance), $"{spec.Name} {part.Kind} 판정 표면 {p}가 그림 밖");
                    }
                }
            }

            //  양성 대조: 판정이 있는 조각 종류마다 표본이 실제로 쌓였다(한 종류가 통째로 빠져도 다른 종류가 채워 주지 못하게).
            foreach (StormBodyPartKind kind in wanted)
            {
                Assert.That(sampledPerKind.TryGetValue(kind, out int count) ? count : 0, Is.GreaterThanOrEqualTo(20), $"{kind} 표본");
            }
            Assert.That(wanted, Does.Contain(StormBodyPartKind.Roof));
            Assert.That(wanted, Does.Contain(StormBodyPartKind.Crown));
            Assert.That(wanted, Does.Contain(StormBodyPartKind.Log));
            Assert.That(islands, Is.GreaterThan(0), "땅덩이를 하나도 못 봤다");
        }

        [Test]
        public void 판정_표면_검사는_작게_그린_그림을_잡아낸다()
        {
            //  음성 대조: 판정(반지름 5)보다 작은 구(반지름 4)를 그리면 Covers가 거짓이어야 한다.
            var body = Make("Neg");
            var hit = body.AddComponent<SphereCollider>();
            hit.radius = 5f;
            var node = new GameObject("n").transform;
            node.SetParent(body.transform, false);
            var ball = CardRushDraw.Primitive(PrimitiveType.Sphere, "Ball", node, null);
            ball.transform.localScale = Vector3.one * 8f;
            Physics.SyncTransforms();
            int outside = 0, inside = 0;
            foreach (Vector3 w in SurfacePoints(hit))
            {
                if (Covers(node, node.InverseTransformPoint(w), SkydiveStormBodyDress.HitTolerance)) inside++; else outside++;
            }
            Assert.That(outside, Is.GreaterThan(0));
            Assert.That(inside, Is.EqualTo(0), "반지름 1이 모자란 구가 표면을 덮을 수는 없다");
        }

        [Test]
        public void 지붕_판정_상자_셋은_모두_뿔_안에_있다()
        {
            //  뿔을 좁게 줄이면 둘째·셋째 상자가 그림 밖으로 삐져나와야 한다(음성 대조까지).
            foreach (var spec in StormBodyLayout.ForMap(StormHazardLayout.TyphoonEyeMapId))
            {
                for (int i = 0; i + 2 < spec.Parts.Count; i++)
                {
                    if (spec.Parts[i].Kind != StormBodyPartKind.Roof || spec.Parts[i + 1].Kind != StormBodyPartKind.Roof) continue;
                    if (i > 0 && spec.Parts[i - 1].Kind == StormBodyPartKind.Roof) continue;
                    var body = Make("Roof");
                    var node = new GameObject("n").transform;
                    node.SetParent(body.transform, false);
                    node.localPosition = spec.Parts[i].Center;
                    node.localRotation = spec.Parts[i].Rotation;
                    SkydiveStormBodyDress.BuildPart(node, spec.Parts[i], _ => null);

                    int boxes = 0, outsideAtTop = 0;
                    for (int k = i; k < spec.Parts.Count && spec.Parts[k].Kind == StormBodyPartKind.Roof; k++)
                    {
                        boxes++;
                        StormBodyPart box = spec.Parts[k];
                        for (int c = 0; c < 8; c++)
                        {
                            Vector3 corner = Vector3.Scale(box.Size * 0.5f, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                            Vector3 inBody = box.Center + box.Rotation * corner;
                            Vector3 p = node.InverseTransformPoint(body.transform.TransformPoint(inBody));
                            Assert.IsTrue(Covers(node, p, SkydiveStormBodyDress.HitTolerance), $"{spec.Name} 지붕 {k - i}번 상자 꼭짓점 {c}가 뿔 밖");
                            //  뿔 폭을 0.8배로 줄이면 위쪽 상자 꼭짓점이 밖으로 나가는지.
                            Vector3 squeezed = new Vector3(p.x / 0.8f, p.y, p.z / 0.8f);
                            if (k > i && !Covers(node, squeezed, SkydiveStormBodyDress.HitTolerance)) outsideAtTop++;
                        }
                    }
                    Assert.AreEqual(3, boxes, "지붕 상자 수");
                    Assert.That(outsideAtTop, Is.GreaterThan(0), "좁힌 뿔을 못 잡는다");
                    return;
                }
            }
            Assert.Fail("지붕이 없다");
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
        public void 먹구름_덩이는_판정_반지름까지_모든_방향으로_닿고_넘지_않는다()
        {
            foreach (float radius in new[] { 7f, 9.5f, 14f })
            {
                for (int seed = 0; seed < 12; seed++)
                {
                    var node = Make("Cloud");
                    SkydiveStormBodyDress.BuildCloudPuffs(node.transform, radius, seed, _ => null);
                    Assert.That(node.transform.childCount, Is.EqualTo(15));
                    foreach (Transform puff in node.transform)
                    {
                        float reach = puff.localPosition.magnitude + puff.localScale.x * 0.5f;
                        Assert.That(reach, Is.LessThanOrEqualTo(radius + Eps), $"r={radius} seed={seed}");
                    }
                    //  어느 방향에서 와도 구름이 판정 반지름 근처까지 그려져 있다 — 덩이가 방향별로 가장 멀리 닿는 거리(지지 함수).
                    foreach (Vector3 d in SphereDirections())
                    {
                        float support = float.NegativeInfinity;
                        foreach (Transform puff in node.transform)
                        {
                            support = Mathf.Max(support, Vector3.Dot(puff.localPosition, d) + puff.localScale.x * 0.5f);
                        }
                        Assert.That(support, Is.GreaterThanOrEqualTo(radius * 0.85f), $"방향 {d} r={radius} seed={seed}");
                    }
                    //  축 여섯 방향은 판정 반지름에 정확히 닿는다.
                    foreach (Vector3 d in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                    {
                        float support = float.NegativeInfinity;
                        foreach (Transform puff in node.transform)
                        {
                            support = Mathf.Max(support, Vector3.Dot(puff.localPosition, d) + puff.localScale.x * 0.5f);
                        }
                        Assert.That(support, Is.GreaterThanOrEqualTo(radius - SkydiveStormBodyDress.HitTolerance), $"축 {d} r={radius} seed={seed}");
                    }
                }
            }
        }

        [Test]
        public void 소는_판정_반지름까지_닿되_크게_넘지_않는다()
        {
            var parent = Make("Cows");
            Transform cow = SkydiveStormBodyDress.BuildCow(parent.transform, _ => null);
            Bounds b = LocalBounds(cow);
            Assert.That(b.size.x, Is.GreaterThan(1f), "소가 그려졌다");
            float far = 0f;
            foreach (Vector3 v in LocalVertices(cow)) far = Mathf.Max(far, v.magnitude);
            Assert.That(far, Is.GreaterThanOrEqualTo(CowRun.Radius), "가장 먼 점");
            Assert.That(far, Is.LessThanOrEqualTo(CowRun.Radius + 0.6f), "가장 먼 점이 판정보다 너무 크다");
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
