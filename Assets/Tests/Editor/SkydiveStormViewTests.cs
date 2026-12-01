using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>태풍의 눈 그림 크기 규칙 — 그림은 판정 조각 밖으로 나가지 않는다(지붕 처마만 1m 예외).</summary>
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

        // 캡슐은 축(로컬 Y, ±(h/2−r)) 선분과의 거리, 구는 중심과의 거리가 반지름 이하여야 한다.
        private static float FarthestOutside(Transform node, in StormBodyPart part)
        {
            float worst = float.NegativeInfinity;
            foreach (Vector3 v in LocalVertices(node))
            {
                if (part.Shape == StormBodyShape.Capsule)
                {
                    float r = part.Size.x, reach = part.Size.y * 0.5f - r;
                    var onAxis = new Vector3(0f, Mathf.Clamp(v.y, -reach, reach), 0f);
                    worst = Mathf.Max(worst, (v - onAxis).magnitude - r);
                }
                else
                {
                    worst = Mathf.Max(worst, v.magnitude - part.Size.x);
                }
            }
            return worst;
        }

        private static Vector3 HitHalf(in StormBodyPart part)
        {
            switch (part.Shape)
            {
                case StormBodyShape.Capsule: return new Vector3(part.Size.x, part.Size.y * 0.5f, part.Size.x);
                case StormBodyShape.Sphere: return Vector3.one * part.Size.x;
                default: return part.Size * 0.5f;
            }
        }

        [Test]
        public void 그림은_판정_상자_밖으로_나가지_않는다()
        {
            var specs = StormBodyLayout.ForMap(StormHazardLayout.TyphoonEyeMapId);
            Assert.That(specs.Count, Is.GreaterThan(0));
            var drawn = new HashSet<StormBodyPartKind>();
            var wanted = new HashSet<StormBodyPartKind>();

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

                    Bounds b = LocalBounds(nodes[i]);
                    Vector3 half = HitHalf(part);
                    if (part.Kind == StormBodyPartKind.Roof)
                    {
                        // 처마: 바로 아래 몸통 발자국에서 1m까지. 뿔 바닥은 지붕 판정 맨 아래.
                        StormBodyPart wall = spec.Parts[i - 1];
                        Assert.That(b.max.x, Is.LessThanOrEqualTo(wall.Size.x * 0.5f + SkydiveStormBodyDress.EaveReach + Eps), spec.Name + " 지붕 x");
                        Assert.That(b.min.x, Is.GreaterThanOrEqualTo(-wall.Size.x * 0.5f - SkydiveStormBodyDress.EaveReach - Eps), spec.Name + " 지붕 -x");
                        Assert.That(b.max.z, Is.LessThanOrEqualTo(wall.Size.z * 0.5f + SkydiveStormBodyDress.EaveReach + Eps), spec.Name + " 지붕 z");
                        Assert.That(b.min.z, Is.GreaterThanOrEqualTo(-wall.Size.z * 0.5f - SkydiveStormBodyDress.EaveReach - Eps), spec.Name + " 지붕 -z");
                        Assert.That(b.min.y, Is.GreaterThanOrEqualTo(-half.y - Eps), spec.Name + " 지붕 바닥");
                        continue;
                    }
                    if (part.Shape == StormBodyShape.Capsule || part.Shape == StormBodyShape.Sphere)
                    {
                        Assert.That(FarthestOutside(nodes[i], part), Is.LessThanOrEqualTo(Eps), $"{spec.Name} {part.Kind} 캡슐·구 밖");
                        continue;
                    }
                    Assert.That(b.max.x, Is.LessThanOrEqualTo(half.x + Eps), $"{spec.Name} {part.Kind} +x");
                    Assert.That(b.min.x, Is.GreaterThanOrEqualTo(-half.x - Eps), $"{spec.Name} {part.Kind} -x");
                    Assert.That(b.max.y, Is.LessThanOrEqualTo(half.y + Eps), $"{spec.Name} {part.Kind} +y");
                    Assert.That(b.min.y, Is.GreaterThanOrEqualTo(-half.y - Eps), $"{spec.Name} {part.Kind} -y");
                    Assert.That(b.max.z, Is.LessThanOrEqualTo(half.z + Eps), $"{spec.Name} {part.Kind} +z");
                    Assert.That(b.min.z, Is.GreaterThanOrEqualTo(-half.z - Eps), $"{spec.Name} {part.Kind} -z");
                }
            }

            //  양성 대조: 배치표에 나오는 조각 종류가 전부 실제로 그려졌다(아무것도 안 그리면서 통과하는 걸 막는다).
            Assert.That(drawn, Is.EquivalentTo(wanted));
            Assert.That(drawn, Does.Contain(StormBodyPartKind.Roof));
            Assert.That(drawn, Does.Contain(StormBodyPartKind.Crown));
            Assert.That(drawn, Does.Contain(StormBodyPartKind.Log));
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
        public void 먹구름_덩이는_판정_반지름의_0점9_안에_있다()
        {
            foreach (float radius in new[] { 7f, 9.5f, 14f })
            {
                for (int seed = 0; seed < 12; seed++)
                {
                    var node = Make("Cloud");
                    SkydiveStormBodyDress.BuildCloudPuffs(node.transform, radius, seed, _ => null);
                    Assert.That(node.transform.childCount, Is.InRange(6, 10));
                    foreach (Transform puff in node.transform)
                    {
                        float reach = puff.localPosition.magnitude + puff.localScale.x * 0.5f;
                        Assert.That(reach, Is.LessThanOrEqualTo(radius * 0.9f + Eps), $"r={radius} seed={seed}");
                    }
                }
            }
        }

        [Test]
        public void 소는_판정_구_안에_있다()
        {
            var parent = Make("Cows");
            Transform cow = SkydiveStormBodyDress.BuildCow(parent.transform, _ => null);
            Bounds b = LocalBounds(cow);
            //  구르며 어느 방향으로 돌아도 구 안: 가장 먼 모서리가 반지름 이하.
            float far = 0f;
            foreach (var mf in cow.GetComponentsInChildren<MeshFilter>())
            {
                Matrix4x4 m = cow.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Bounds mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    far = Mathf.Max(far, m.MultiplyPoint3x4(corner).magnitude);
                }
            }
            Assert.That(b.size.x, Is.GreaterThan(1f), "소가 그려졌다");
            Assert.That(far, Is.LessThanOrEqualTo(CowRun.Radius + Eps));
        }
    }
}
