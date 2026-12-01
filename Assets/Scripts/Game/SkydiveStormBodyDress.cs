using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 태풍의 눈 큰 물체(<see cref="StormBodyVolume"/>)·먹구름·소의 그림 모양을 짓는 순수 도우미.
    /// 판정은 그림보다 크지 않다 — 조각마다 판정과 같은 자리·회전의 그림 노드를 만들고, 치명 조각(통나무·나무·집·상자)은
    /// 판정 도형의 표면이 그림 안에 들어오게(오차 <see cref="HitTolerance"/>) 그린다. 웃음 장애물(먹구름·소)은 그림이 판정 반지름까지 닿는다.
    /// 지붕은 판정이 사각뿔에 내접한 상자 셋이라 뿔 그림이 더 크다(처마는 몸통 둘레 1m까지).
    /// </summary>
    internal static class SkydiveStormBodyDress
    {
        internal const int Window = 0x37436b, Trim = 0x6b4b36, Ring = 0xd9b37a, Fence = 0xcaa577, Rug = 0x9b4f8f;
        internal const int Leaf2 = 0x6cb85a, Dirt = 0x8a6242, CowWhite = 0xfaf7f0, CowSpot = 0x2b2b2b, CowPink = 0xf2a3b3;

        /// <summary>판정 표면이 그림 밖으로 나가도 되는 오차(m). 시험이 이 값으로 잰다.</summary>
        internal const float HitTolerance = 0.15f;

        /// <summary>벽을 판정 면보다 들여 그리는 두께(m) — 오차 안.</summary>
        private const float Inset = 0.1f;

        /// <summary>처마가 몸통 바깥으로 나올 수 있는 한도(m).</summary>
        internal const float EaveReach = 1.0f;

        private static float RoofFirstHeightFraction => StormBodyLayout.RoofFirstHeightFraction;
        private static float RoofFirstWidthFraction => StormBodyLayout.RoofFirstWidthFraction;

        internal static Color ToColor(int rgb) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        // ---------------- 조각 ----------------

        /// <summary>
        /// 물체의 조각마다 그림 노드를 만든다(그릴 게 없는 조각은 null). 땅덩이 조각은 <see cref="DressIsland"/>가 맡는다.
        /// 지붕은 집마다 사각뿔 하나 — 쌓인 상자 셋 중 처음 것에만 그린다.
        /// </summary>
        internal static Transform[] DressParts(Transform body, IReadOnlyList<StormBodyPart> parts, Func<int, Material> mat)
        {
            var nodes = new Transform[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                StormBodyPart part = parts[i];
                if (part.Kind == StormBodyPartKind.IslandSlab) continue;
                if (part.Kind == StormBodyPartKind.Roof && i > 0 && parts[i - 1].Kind == StormBodyPartKind.Roof) continue;

                var go = new GameObject("Dress_" + part.Kind);
                go.AddComponent<SkydiveStormDecor>();
                go.transform.SetParent(body, false);
                go.transform.localPosition = part.Center;
                go.transform.localRotation = part.Rotation;
                BuildPart(go.transform, part, mat);
                if (go.transform.childCount == 0)
                {
                    UnityEngine.Object.DestroyImmediate(go);
                    continue;
                }
                nodes[i] = go.transform;
            }
            return nodes;
        }

        internal static void BuildPart(Transform node, in StormBodyPart part, Func<int, Material> mat)
        {
            Vector3 size = part.Size;
            int color = part.Color;
            switch (part.Kind)
            {
                case StormBodyPartKind.HouseBody:
                case StormBodyPartKind.Barn:
                {
                    float w = size.x, h = size.y, d = size.z;
                    //  벽은 앞쪽을 Inset만큼 들여 그리고, 창·문이 그 두께만큼 판정 면까지 나온다.
                    Cube(node, "Wall", new Vector3(0f, 0f, -Inset * 0.5f), new Vector3(w, h, d - Inset), color, mat);
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        Cube(node, "Window", new Vector3(sx * w * 0.22f, h * 0.05f, d * 0.5f - Inset * 0.5f), new Vector3(w * 0.18f, h * 0.3f, Inset), Window, mat);
                    }
                    Cube(node, "Door", new Vector3(0f, -h * 0.275f, d * 0.5f - Inset * 0.5f), new Vector3(w * 0.16f, h * 0.45f, Inset), Trim, mat);
                    break;
                }
                case StormBodyPartKind.Roof:
                {
                    float width = size.x / RoofFirstWidthFraction, depth = size.z / RoofFirstWidthFraction;
                    float height = size.y / RoofFirstHeightFraction;
                    MeshPart(node, "Pyramid", Pyramid(), new Vector3(0f, -size.y * 0.5f, 0f), Quaternion.identity, new Vector3(width, height, depth), color, mat);
                    break;
                }
                case StormBodyPartKind.Chimney:
                    Cube(node, "Chimney", Vector3.zero, size, color, mat);
                    break;
                case StormBodyPartKind.Hay:
                    //  판정이 상자라 네모난 짚단으로 그린다(둥글게 깎으면 모서리가 그림 밖).
                    Cube(node, "Hay", Vector3.zero, size, color, mat);
                    Cube(node, "Band", Vector3.zero, new Vector3(size.x * 0.12f, size.y + 0.1f, size.z + 0.1f), Trim, mat);
                    break;
                case StormBodyPartKind.BoatHull:
                    Cube(node, "Hull", new Vector3(0f, -0.25f, 0f), new Vector3(size.x, size.y - 0.5f, size.z), color, mat);
                    Cube(node, "Deck", new Vector3(0f, size.y * 0.5f - 0.25f, 0f), new Vector3(size.x, 0.5f, size.z), Fence, mat);
                    break;
                case StormBodyPartKind.BoatCabin:
                    Cube(node, "Cabin", new Vector3(0f, 0f, -Inset * 0.5f), new Vector3(size.x, size.y, size.z - Inset), color, mat);
                    Cube(node, "Window", new Vector3(0f, size.y * 0.1f, size.z * 0.5f - Inset * 0.5f), new Vector3(size.x * 0.6f, size.y * 0.3f, Inset), Window, mat);
                    break;
                case StormBodyPartKind.Wall:
                    BuildWall(node, size, color, mat);
                    break;
                case StormBodyPartKind.RoofPiece:
                {
                    //  기와는 판정 상자를 그대로 덮고, 용마루는 그 위에 얹는다.
                    Cube(node, "Tiles", Vector3.zero, size, color, mat);
                    Cube(node, "Ridge", new Vector3(0f, size.y * 0.5f + 0.3f, 0f), new Vector3(size.x, 0.6f, 1.2f), Trim, mat);
                    break;
                }
                case StormBodyPartKind.Floor:
                    Cube(node, "Boards", new Vector3(0f, -Inset * 0.5f, 0f), new Vector3(size.x, size.y - Inset, size.z), color, mat);
                    Cube(node, "Rug", new Vector3(0f, size.y * 0.5f - 0.1f, 0f), new Vector3(size.x * 0.6f, 0.2f, size.z * 0.45f), Rug, mat);
                    break;
                case StormBodyPartKind.Sofa:
                {
                    //  판정은 앉는 자리 덩이뿐 — 그 덩이를 그대로 덮고, 등받이·팔걸이는 그 위로 솟는다.
                    Cube(node, "Seat", Vector3.zero, size, color, mat);
                    Cube(node, "Back", new Vector3(0f, size.y * 0.5f + 0.9f, -size.z * 0.5f + 0.5f), new Vector3(size.x, 1.8f, 1f), color, mat);
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        Cube(node, "Arm", new Vector3(sx * (size.x * 0.5f - 0.5f), size.y * 0.5f + 0.4f, 0f), new Vector3(1f, 0.8f, size.z), color, mat);
                    }
                    break;
                }
                case StormBodyPartKind.Log:
                case StormBodyPartKind.Trunk:
                    BuildTrunk(node, size.x, size.y, color, mat);
                    break;
                case StormBodyPartKind.Crown:
                    BuildCrown(node, size.x, color, mat);
                    break;
                case StormBodyPartKind.RootBall:
                    BuildRootBall(node, size.x, color, mat);
                    break;
            }
        }

        // 위쪽 테두리는 판정 상자 맨 윗 0.6m, 벽 몸통은 그 아래. 창은 긴 쪽 앞뒤 면에 일정 간격으로.
        private static void BuildWall(Transform node, Vector3 size, int color, Func<int, Material> mat)
        {
            const float cap = 0.6f, inset = Inset, spacing = 28f;
            bool alongX = size.x >= size.z;
            float length = alongX ? size.x : size.z, thick = alongX ? size.z : size.x;
            float bodyH = size.y - cap;
            Vector3 Along(float along, float y, float across) => alongX ? new Vector3(along, y, across) : new Vector3(across, y, along);

            Cube(node, "Wall", new Vector3(0f, -size.y * 0.5f + bodyH * 0.5f, 0f), Along(length, bodyH, thick - inset * 2f), color, mat);
            Cube(node, "Cap", new Vector3(0f, size.y * 0.5f - cap * 0.5f, 0f), new Vector3(size.x, cap, size.z), Trim, mat);

            int count = Mathf.Max(1, Mathf.FloorToInt((length - 16f) / spacing));
            for (int k = 0; k < count; k++)
            {
                float along = count == 1 ? 0f : -((count - 1) * spacing) * 0.5f + k * spacing;
                for (int side = -1; side <= 1; side += 2)
                {
                    Cube(node, "Window", Along(along, -size.y * 0.5f + bodyH * 0.55f, side * (thick * 0.5f - inset * 0.5f)), Along(4f, 3f, inset), Window, mat);
                }
            }
        }

        // 길쭉한 통나무: 로컬 Y가 길이 방향. 판정 캡슐과 같게 곧은 원기둥(전체 길이 − 지름) 양 끝에 반구를 붙인다.
        private static void BuildTrunk(Transform node, float radius, float height, int color, Func<int, Material> mat)
        {
            float len = Mathf.Max(0.1f, height - radius * 2f);
            Cylinder(node, "Bark", Vector3.zero, Quaternion.identity, radius * 2f, len, color, mat);
            for (int e = -1; e <= 1; e += 2)
            {
                Ball(node, "EndCap", new Vector3(0f, e * len * 0.5f, 0f), Vector3.one * (radius * 2f), color, mat);
            }
        }

        // 판정 구와 같은 크기의 잎 덩이 하나 + 그 위로 살짝 솟는 잎 덩이 다섯.
        private static void BuildCrown(Transform node, float radius, int color, Func<int, Material> mat)
        {
            Ball(node, "Leaf", Vector3.zero, Vector3.one * (radius * 2f), color, mat);
            for (int k = 0; k < 5; k++)
            {
                float a = k * Mathf.PI * 2f / 5f + 0.4f;
                var at = new Vector3(Mathf.Cos(a) * radius * 0.6f, ((k % 2) - 0.5f) * radius * 0.3f, Mathf.Sin(a) * radius * 0.6f);
                Ball(node, "Leaf", at, Vector3.one * (radius * 0.9f), k % 2 == 0 ? Leaf2 : color, mat);
            }
        }

        // 흙 공은 판정 구와 같은 크기, 가는 뿌리는 그 바깥으로 삐져나온다.
        private static void BuildRootBall(Transform node, float radius, int color, Func<int, Material> mat)
        {
            Ball(node, "Earth", Vector3.zero, Vector3.one * (radius * 2f), color, mat);
            for (int k = 0; k < 7; k++)
            {
                float a = k * Mathf.PI * 2f / 7f;
                float tilt = ((k * 37) % 5 - 2) * 0.18f;
                Vector3 dir = new Vector3(Mathf.Cos(a), tilt, Mathf.Sin(a)).normalized;
                float from = radius * 0.9f, to = radius * 1.25f;
                Quaternion q = Quaternion.FromToRotation(Vector3.up, dir);
                Cylinder(node, "Root", dir * ((from + to) * 0.5f), q, radius * 0.12f, to - from, 0x4d3624, mat);
            }
        }

        // ---------------- 땅덩이 ----------------

        /// <summary>땅덩이 윗면·옆면 메시(콜라이더가 쓰는 것과 같은 메시)와, 판정 바닥 아래에 늘어진 흙뿌리 원뿔들.</summary>
        internal static Transform DressIsland(Transform body, Mesh mesh, in StormIslandShape shape, int topColor, Func<int, Material> mat)
        {
            var node = new GameObject("Dress_Island");
            node.AddComponent<SkydiveStormDecor>();
            node.transform.SetParent(body, false);
            var mr = node.AddComponent<MeshRenderer>();
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr.sharedMaterials = new[] { mat(topColor), mat(Dirt) };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var rng = new System.Random(shape.Seed * 97 + 5);
            for (int i = 0; i < 14; i++)
            {
                float th = (float)rng.NextDouble() * Mathf.PI * 2f;
                float edge = StormIsland.EdgeRadius(shape, th * Mathf.Rad2Deg);
                float rr = (float)rng.NextDouble() * edge * 0.7f;
                float radius = 1.5f + (float)rng.NextDouble() * 2.5f, height = 4f + (float)rng.NextDouble() * 7f;
                float x = rr * Mathf.Cos(th), z = -rr * Mathf.Sin(th);
                //  뿔 윗면 둘레가 모두 땅 위일 때만 — 틈 위에 매달리면 허공에 흙이 떠 보인다.
                if (!StormIsland.IsSolid(shape, x + radius, z) || !StormIsland.IsSolid(shape, x - radius, z)
                    || !StormIsland.IsSolid(shape, x, z + radius) || !StormIsland.IsSolid(shape, x, z - radius)) continue;
                MeshPart(node.transform, "Root", ConeDown(), new Vector3(x, -shape.Depth + 0.4f, z), Quaternion.identity,
                         new Vector3(radius * 2f, height, radius * 2f), Dirt, mat);
            }
            return node.transform;
        }

        // ---------------- 먹구름 ----------------

        /// <summary>
        /// 먹구름 덩이: 구 6~10개가 판정 반지름까지 닿는다(맨 위 덩이가 꼭대기를 채운다). 납작하게 누르지 않는다.
        /// </summary>
        internal static void BuildCloudPuffs(Transform node, float hitRadius, int seed, Func<int, Material> mat)
        {
            const int dark = 0x3c4152, lighter = 0x4c5266;
            var rng = new System.Random(seed * 17 + 3);
            int count = 6 + rng.Next(5);
            for (int k = 0; k < count; k++)
            {
                float pr = hitRadius * (k == 0 ? 0.55f : 0.25f + (float)rng.NextDouble() * 0.2f);
                float reach = hitRadius - pr;
                Vector3 at;
                if (k == 1) at = new Vector3(0f, reach, 0f);
                else if (k == 2) at = new Vector3(0f, -reach, 0f);
                else if (k == 0) at = Vector3.zero;
                else
                {
                    //  구 안 아무 데나, 덩이 바깥이 판정 반지름을 넘지 않게.
                    Vector3 dir = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f).normalized;
                    at = dir * reach * (0.5f + (float)rng.NextDouble() * 0.5f);
                }
                Ball(node, "Puff", at, Vector3.one * (pr * 2f), k % 3 == 2 ? lighter : dark, mat);
            }
        }

        // ---------------- 소 ----------------

        /// <summary>
        /// 웹 시안의 소(흰 몸통·검은 점·머리·분홍 코·다리 넷). 몸이 판정 구(<see cref="CowRun.Radius"/>)까지 닿게 지어 "보이는 소 = 맞는 소"에 가깝다.
        /// 반환 노드가 "Body" 자식을 갖고, 구르는 건 Body만 돌린다.
        /// </summary>
        /// <summary>소 모델 배율. 다리 끝~등 높이가 판정 구 반지름(2.4m)에 닿는 크기.</summary>
        internal const float CowScale = 0.85f;

        internal static Transform BuildCow(Transform parent, Func<int, Material> mat)
        {
            const float s = CowScale;
            var root = new GameObject("Cow");
            root.AddComponent<SkydiveStormDecor>();
            root.transform.SetParent(parent, false);
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            body.localScale = Vector3.one * s;

            Cube(body, "Torso", Vector3.zero, new Vector3(5.2f, 3f, 2.8f), CowWhite, mat);
            var rng = new System.Random(11);
            for (int k = 0; k < 4; k++)
            {
                Cube(body, "Spot", new Vector3(((float)rng.NextDouble() - 0.5f) * 3.4f, 1.52f, ((float)rng.NextDouble() - 0.5f) * 1.6f),
                     new Vector3(1.4f + (float)rng.NextDouble(), 0.1f, 1.2f + (float)rng.NextDouble()), CowSpot, mat);
            }
            Cube(body, "Head", new Vector3(3.2f, 0.7f, 0f), new Vector3(1.8f, 1.8f, 1.8f), CowWhite, mat);
            Cube(body, "Nose", new Vector3(4.2f, 0.4f, 0f), new Vector3(0.5f, 0.9f, 1.4f), CowPink, mat);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Cube(body, "Leg", new Vector3(sx * 1.8f, -2f, sz * 0.9f), new Vector3(0.6f, 1.6f, 0.6f), CowWhite, mat);
                }
            }
            return root.transform;
        }

        // ---------------- 도형 ----------------

        private static GameObject Cube(Transform parent, string name, Vector3 at, Vector3 size, int color, Func<int, Material> mat)
        {
            var go = CardRushDraw.Primitive(PrimitiveType.Cube, name, parent, mat(color));
            go.transform.localPosition = at;
            go.transform.localScale = size;
            return go;
        }

        private static GameObject Ball(Transform parent, string name, Vector3 at, Vector3 scale, int color, Func<int, Material> mat)
        {
            var go = CardRushDraw.Primitive(PrimitiveType.Sphere, name, parent, mat(color));
            go.transform.localPosition = at;
            go.transform.localScale = scale;
            return go;
        }

        // 길이 방향이 로컬 Y인 원기둥(회전으로 눕힌다). 유니티 원기둥은 높이 2·지름 1이라 y 배율은 길이의 절반.
        private static GameObject Cylinder(Transform parent, string name, Vector3 at, Quaternion rot, float diameter, float length, int color, Func<int, Material> mat)
        {
            var go = CardRushDraw.Primitive(PrimitiveType.Cylinder, name, parent, mat(color));
            go.transform.localPosition = at;
            go.transform.localRotation = rot;
            go.transform.localScale = new Vector3(diameter, length * 0.5f, diameter);
            return go;
        }

        private static GameObject MeshPart(Transform parent, string name, Mesh mesh, Vector3 at, Quaternion rot, Vector3 scale, int color, Func<int, Material> mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat(color);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private static Mesh pyramid, coneDown;

        /// <summary>바닥 1×1(y=0), 꼭짓점 y=1인 사각뿔. 면마다 꼭짓점을 따로 둬 각져 보이게 한다.</summary>
        internal static Mesh Pyramid()
        {
            if (pyramid != null) return pyramid;
            var apex = new Vector3(0f, 1f, 0f);
            var c = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                int b = v.Count;
                v.Add(c[i]); v.Add(c[(i + 1) % 4]); v.Add(apex);
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
            }
            int bb = v.Count;
            v.AddRange(c);
            t.AddRange(new[] { bb, bb + 2, bb + 1, bb, bb + 3, bb + 2 });
            pyramid = Make("StormPyramid", v, t);
            return pyramid;
        }

        /// <summary>윗면 반지름 0.5(y=0), 꼭짓점 y=-1로 내려가는 6각 원뿔 — 땅덩이 밑에 매달린 흙뿌리.</summary>
        internal static Mesh ConeDown()
        {
            if (coneDown != null) return coneDown;
            const int sides = 6;
            var apex = new Vector3(0f, -1f, 0f);
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                int b = v.Count;
                v.Add(new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f));
                v.Add(new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f));
                v.Add(apex);
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
            }
            coneDown = Make("StormConeDown", v, t);
            return coneDown;
        }

        private static Mesh Make(string name, List<Vector3> v, List<int> t)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
