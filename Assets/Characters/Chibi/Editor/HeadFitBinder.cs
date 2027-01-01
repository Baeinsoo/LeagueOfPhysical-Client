using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LOP.CharacterEditor
{
    /// <summary>
    /// 머리에 붙는 메시를 머리 틀에 묶어 <see cref="LOP.HeadFitSet"/>에 적는다. Player.fbx나 PlayerHeadCage.fbx를 바꾸면 다시 돌린다.
    /// 틀은 Tools/Blender/player_head_cage.py가 낸다.
    /// </summary>
    public static class HeadFitBinder
    {
        public const string CagePath = "Assets/Art/Characters/Player/PlayerHeadCage.fbx";
        private const string HeadCage = "HeadCage";

        private static readonly string[] OnHead = { "Head_Boy", "Head_Girl", "Hair_Boy", "Hair_Girl" };
        private static readonly string[] OverHair = { "Goggles_Boy" };
        private static readonly string[] SpotNames = { LOP.ChibiHeadSpots.HatAnchorName, LOP.ChibiHeadSpots.FaceAnchorName, "HairTop_Boy", "HairTop_Girl", "HairLow_Girl" };

        [MenuItem("LOP/Chibi/Bind Head Items")]
        public static void BindAll()
        {
            ImportCage();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPrefabBuilder.PrefabPath);
            var set = AssetDatabase.LoadAssetAtPath<LOP.HeadFitSet>(LOP.HeadFitSet.Address);
            bool isNew = set == null;
            if (isNew) set = ScriptableObject.CreateInstance<LOP.HeadFitSet>();

            ReadCage(set, prefab);
            set.bindings = OnHead.Select(n => Bind(set, prefab, n, false)).Concat(OverHair.Select(n => Bind(set, prefab, n, true))).ToArray();
            set.spotBinding = Bind("자리", set.spots.Select(s => s.point).ToArray(), Array.Empty<int>(), set.cage, set.triangles, false);
            set.faceBinding = Bind("눈·입", LOP.HeadFitMeshBuilder.FacePointsToBind, Array.Empty<int>(), set.cage, set.triangles, false);

            if (isNew) AssetDatabase.CreateAsset(set, LOP.HeadFitSet.Address);
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(set);
            Debug.Log("[HeadFit] 묶기 완료: " + string.Join(", ", set.bindings.Select(b => b.mesh + " " + b.weights.Length)));
        }

        /// <summary>틀 파일의 모양(머리 틀·겉틀·얼굴형)과 머리 뼈 아래 자리를 메시 좌표로 옮겨 적는다.</summary>
        public static void ReadCage(LOP.HeadFitSet set, GameObject prefab)
        {
            var head = Find(prefab, OnHead[0]);
            var toMesh = MeshFromModel(prefab, head);
            var cages = AssetDatabase.LoadAllAssetsAtPath(CagePath).OfType<Mesh>().ToDictionary(m => m.name);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(CagePath);
            Matrix4x4 ToMesh(string name) => toMesh * model.GetComponentsInChildren<Transform>(true).First(t => t.name == name).localToWorldMatrix;

            var cageMesh = cages[HeadCage];
            var order = OrderOf(cageMesh);
            set.cage = PointsOf(cageMesh, order, ToMesh(HeadCage));
            var numberOf = NumbersOf(cageMesh);
            set.triangles = cageMesh.triangles.Select(i => numberOf[i]).ToArray();
            set.shapeMoves = ShapeMoves(cageMesh, order, ToMesh(HeadCage));
            set.hairCages = OnHead.Where(n => n.StartsWith("Hair_")).Select(hair =>
            {
                var mesh = cages["HairCage" + hair.Substring("Hair".Length)];
                return new LOP.HeadFitSet.HairCage { hair = hair, points = PointsOf(mesh, OrderOf(mesh), ToMesh(mesh.name)) };
            }).ToArray();
            set.referenceHair = LOP.HeadFitSet.ReferenceHair;

            var headBone = Array.Find(head.bones, b => b.name == "Head");
            var fromHeadBone = head.sharedMesh.bindposes[Array.IndexOf(head.bones, headBone)].inverse;
            set.spots = SpotNames.Select(n => new LOP.HeadFitSet.Spot { name = n, point = fromHeadBone.MultiplyPoint3x4(headBone.Find(n).localPosition) }).ToArray();
        }

        private static LOP.HeadFitBinding Bind(LOP.HeadFitSet set, GameObject prefab, string name, bool overHair)
        {
            var mesh = Find(prefab, name).sharedMesh;
            return Bind(name, mesh.vertices, mesh.GetIndices(0), overHair ? set.HairCageOf(set.referenceHair) : set.cage, set.triangles, overHair);
        }

        public static LOP.HeadFitBinding Bind(string name, Vector3[] points, int[] faces, Vector3[] cage, int[] triangles, bool overHair)
        {
            var binding = new LOP.HeadFitBinding
            {
                mesh = name,
                overHair = overHair,
                corners = new byte[points.Length * 3],
                weights = new Vector2[points.Length],
                weld = Weld(points),
                fingerprint = LOP.HeadFitBinding.FingerprintOf(points),
            };
            binding.rigid = overHair ? Rigidity(points, faces, binding.weld) : Array.Empty<float>();
            for (int i = 0; i < points.Length; i++)
            {
                float best = float.MaxValue;
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    var w = ClosestOnTriangle(points[i], cage[triangles[t]], cage[triangles[t + 1]], cage[triangles[t + 2]], out float distance);
                    if (distance >= best) continue;
                    best = distance;
                    binding.weights[i] = w;
                    for (int k = 0; k < 3; k++) binding.corners[i * 3 + k] = (byte)triangles[t + k];
                }
            }
            return binding;
        }

        /// <summary>면에서 그 점에 가장 가까운 곳의 둘째·셋째 꼭짓점 몫(Ericson, Real-Time Collision Detection 5.1.5).</summary>
        public static Vector2 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float squaredDistance)
        {
            Vector2 w;
            Vector3 ab = b - a, ac = c - a, ap = p - a, bp = p - b, cp = p - c;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap), d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp), d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            float va = d3 * d6 - d5 * d4, vb = d5 * d2 - d1 * d6, vc = d1 * d4 - d3 * d2;
            if (d1 <= 0f && d2 <= 0f) w = Vector2.zero;
            else if (d3 >= 0f && d4 <= d3) w = new Vector2(1f, 0f);
            else if (d6 >= 0f && d5 <= d6) w = new Vector2(0f, 1f);
            else if (vc <= 0f && d1 >= 0f && d3 <= 0f) w = new Vector2(d1 / (d1 - d3), 0f);
            else if (vb <= 0f && d2 >= 0f && d6 <= 0f) w = new Vector2(0f, d2 / (d2 - d6));
            else if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            {
                float k = (d4 - d3) / (d4 - d3 + (d5 - d6));
                w = new Vector2(1f - k, k);
            }
            else w = new Vector2(vb, vc) / (va + vb + vc);
            squaredDistance = (a + ab * w.x + ac * w.y - p).sqrMagnitude;
            return w;
        }

        private static ushort[] Weld(Vector3[] points)
        {
            var first = new Dictionary<Vector3Int, int>();
            return points.Select((p, i) =>
            {
                var key = Vector3Int.RoundToInt(p * 100000f);
                if (!first.TryGetValue(key, out int k)) first[key] = k = i;
                return checked((ushort)k);
            }).ToArray();
        }

        //  이어진 조각 중 앞뒤로 긴 것은 머리를 두르는 띠라 부드럽고, 나머지(알·테)는 모두 한 덩어리로 딱딱하다.
        //  띠는 테와 만나는 곳에서 테를 그대로 따라가고 멀어지며 서서히 풀린다 — 이은 곳이 벌어지지 않는다.
        private static float[] Rigidity(Vector3[] points, int[] faces, ushort[] weld)
        {
            const float BandDepth = 0.1f, Release = 0.03f;   // 머리 깊이 0.145
            var parent = Enumerable.Range(0, points.Length).ToArray();
            int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int f = 0; f < faces.Length; f += 3)
            {
                parent[Root(weld[faces[f]])] = Root(weld[faces[f + 1]]);
                parent[Root(weld[faces[f + 1]])] = Root(weld[faces[f + 2]]);
            }
            var band = new bool[points.Length];
            foreach (var piece in Enumerable.Range(0, points.Length).GroupBy(i => Root(weld[i])))
            {
                bool wraps = piece.Max(i => points[i].z) - piece.Min(i => points[i].z) > BandDepth;
                foreach (int i in piece) band[i] = wraps;
            }
            var hard = points.Where((_, i) => !band[i]).ToArray();
            return points.Select((p, i) =>
            {
                if (!band[i]) return 1f;
                if (hard.Length == 0) return 0f;
                return 1f - Mathf.SmoothStep(0f, 1f, hard.Min(h => Vector3.Distance(h, p)) / Release);
            }).ToArray();
        }

        private static Vector3[] ShapeMoves(Mesh mesh, int[] order, Matrix4x4 toMesh)
        {
            var moves = new Vector3[LOP.HeadShape.CageItemCount * 2 * LOP.HeadFitSet.CagePointCount];
            var delta = new Vector3[mesh.vertexCount];
            for (int item = 0; item < LOP.HeadShape.CageItemCount; item++)
            {
                for (int end = 0; end < 2; end++)
                {
                    string name = (LOP.HeadShapeItem)item + (end == 0 ? "+" : "-");
                    int shape = Enumerable.Range(0, mesh.blendShapeCount).ToList().FindIndex(i => mesh.GetBlendShapeName(i).EndsWith(name));
                    if (shape < 0) throw new InvalidOperationException("[HeadFit] 틀에 얼굴형이 없다: " + name);
                    mesh.GetBlendShapeFrameVertices(shape, 0, delta, null, null);
                    for (int i = 0; i < order.Length; i++) moves[(item * 2 + end) * order.Length + i] = toMesh.MultiplyVector(delta[order[i]]);
                }
            }
            return moves;
        }

        //  유니티는 점 순서를 바꾼다 — 블렌더가 UV에 적어 둔 번호로 되찾는다.
        private static int[] NumbersOf(Mesh mesh) => mesh.uv.Select(u => Mathf.FloorToInt(u.x * LOP.HeadFitSet.CagePointCount)).ToArray();

        private static int[] OrderOf(Mesh mesh)
        {
            var numbers = NumbersOf(mesh);
            var order = Enumerable.Range(0, LOP.HeadFitSet.CagePointCount).Select(n => Array.IndexOf(numbers, n)).ToArray();
            return order.Contains(-1) ? throw new InvalidOperationException("[HeadFit] 틀에 빠진 점이 있다: " + mesh.name) : order;
        }

        private static Vector3[] PointsOf(Mesh mesh, int[] order, Matrix4x4 toMesh)
        {
            var points = mesh.vertices;
            return order.Select(i => toMesh.MultiplyPoint3x4(points[i])).ToArray();
        }

        //  기본 자세에서 모델 좌표(키 0.475) → 머리 메시 좌표. 머리에 붙는 메시는 모두 같은 좌표를 쓴다.
        private static Matrix4x4 MeshFromModel(GameObject prefab, SkinnedMeshRenderer part)
        {
            var model = LOP.ChibiRig.AnimatorOf(prefab).transform;
            int head = Array.FindIndex(part.bones, b => b.name == "Head");
            return (model.worldToLocalMatrix * part.bones[head].localToWorldMatrix * part.sharedMesh.bindposes[head]).inverse;
        }

        private static SkinnedMeshRenderer Find(GameObject prefab, string name)
            => prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == name);

        private static void ImportCage()
        {
            var cage = (ModelImporter)AssetImporter.GetAtPath(CagePath);
            if (!cage.isReadable || cage.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                cage.isReadable = true;
                cage.importBlendShapes = true;
                cage.importAnimation = false;
                cage.animationType = ModelImporterAnimationType.None;
                cage.materialImportMode = ModelImporterMaterialImportMode.None;
                cage.importTangents = ModelImporterTangents.None;
                cage.SaveAndReimport();
            }
            var player = (ModelImporter)AssetImporter.GetAtPath(ChibiModelImporter.ModelPath);
            if (!player.isReadable)
            {
                player.isReadable = true;   // 얼굴형을 입힐 때 메시를 읽는다
                player.SaveAndReimport();
            }
        }
    }
}
