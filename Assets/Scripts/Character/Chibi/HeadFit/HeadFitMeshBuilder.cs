using System;
using UnityEngine;

namespace LOP
{
    /// <summary>원본 메시를 얼굴형에 맞춘 사본을 만든다. 점 순서·뼈 몫·멀리서 쓰는 가벼운 단계는 원본 그대로다.</summary>
    public static class HeadFitMeshBuilder
    {
        /// <summary>얼굴 그림은 정면에서 비춘 것이다: 그림 자리 = 메시 자리 × 이 값 + 상수. 메시의 +x는 캐릭터의 오른쪽이라 가로는 거꾸로다.</summary>
        public static readonly Vector2 FaceTexturePerUnit = new Vector2(-6.25f, 6.25f);

        //  눈·입 그림의 자리(메시 좌표).
        private const float EyeHeight = 0.318f, MouthHeight = 0.275f, EyeSide = 0.035f, FaceDepth = 0.06f, MinGap = 0.0005f;
        private const float EyeBottom = (ChibiFacePlacement.EyeBottom + 1.531f) / 6.25f, MouthTop = (ChibiFacePlacement.MouthTop + 1.531f) / 6.25f;

        private static readonly Vector3[] FacePoints =
        {
            new Vector3(0f, EyeHeight, FaceDepth), new Vector3(0f, MouthHeight, FaceDepth), new Vector3(EyeSide, EyeHeight, FaceDepth - 0.01f),
        };

        /// <param name="hair">지금 쓰고 있는 머리카락(머리카락 위에 쓰는 물건에만 쓰인다).</param>
        public static Mesh Build(Mesh source, Transform[] bones, HeadFitSet set, string hair, HeadShape shape)
        {
            var binding = set.BindingOf(source.name);
            var points = source.vertices;
            if (binding == null || !binding.Matches(points)) throw new InvalidOperationException("[HeadFit] 묶은 자료가 메시와 다르다 — LOP/Chibi/Bind Head Items를 다시 돌린다: " + source.name);

            var from = binding.overHair ? set.HairCageOf(set.referenceHair) : set.cage;
            var to = binding.overHair ? set.HairCageFor(hair, shape) : set.CageFor(shape);
            var moved = HeadFitter.Fit(points, binding, from, to);

            var mesh = UnityEngine.Object.Instantiate(source);
            mesh.name = source.name;
            mesh.hideFlags = HideFlags.DontSave;
            mesh.vertices = moved;
            mesh.normals = HeadFitter.TurnNormals(source.normals, points, moved, source.GetTriangles(0), binding.weld);
            MoveBindposes(mesh, source, bones, set, shape);
            var face = source.uv2;
            if (face.Length > 0) mesh.uv2 = PlaceFace(face, points, moved, set, shape);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>머리 뼈 아래 자리들이 얼굴형에 따라 가는 곳(메시 좌표).</summary>
        public static Vector3[] MoveSpots(HeadFitSet set, HeadShape shape)
            => HeadFitter.Fit(Array.ConvertAll(set.spots, s => s.point), set.spotBinding, set.cage, set.CageFor(shape));

        //  흔들림 뼈도 자리를 옮긴다(ChibiHeadFit). 메시가 기억하는 뼈 자리를 같이 옮겨야 그 뼈를 따르는 점이 두 번 움직이지 않는다.
        private static void MoveBindposes(Mesh mesh, Mesh source, Transform[] bones, HeadFitSet set, HeadShape shape)
        {
            Vector3[] spots = null;
            Matrix4x4[] poses = null;
            for (int i = 0; i < set.spots.Length; i++)
            {
                int bone = Array.FindIndex(bones, b => b != null && b.name == set.spots[i].name);
                if (bone < 0) continue;
                spots ??= MoveSpots(set, shape);
                poses ??= source.bindposes;
                poses[bone] *= Matrix4x4.Translate(set.spots[i].point - spots[i]);
            }
            if (poses != null) mesh.bindposes = poses;
        }

        //  입(볼 표시까지)과 눈 사이의 빈 살만 늘었다 줄었다 한다.
        //  눈과 입은 새 높이로 옮기되 가로세로를 고르게만 키운다 — 얼굴이 넓어져도 눈이 납작해지지 않는다.
        private static Vector2[] PlaceFace(Vector2[] face, Vector3[] points, Vector3[] moved, HeadFitSet set, HeadShape shape)
        {
            var spots = HeadFitter.Fit(FacePoints, set.faceBinding, set.cage, set.CageFor(shape));
            float eye = spots[0].y, mouth = spots[1].y;
            float wider = (spots[2].x - spots[0].x) / EyeSide;
            float taller = (eye - mouth) / (EyeHeight - MouthHeight);
            float size = Mathf.Clamp(Mathf.Sqrt(wider * taller), 0.9f, 1.12f);
            //  눈 아래와 입 위 사이가 좁아지면 그만큼 작게 그린다 — 두 그림이 겹치지 않는다.
            size = Mathf.Min(size, (eye - mouth - MinGap) / (EyeHeight - EyeBottom + MouthTop - MouthHeight));
            float bottom = eye - (EyeHeight - EyeBottom) * size, top = mouth + (MouthTop - MouthHeight) * size;

            float Original(float y)
            {
                if (y >= bottom) return EyeHeight + (y - eye) / size;
                if (y <= top) return MouthHeight + (y - mouth) / size;
                return Mathf.Lerp(MouthTop, EyeBottom, (y - top) / (bottom - top));
            }

            var result = (Vector2[])face.Clone();
            for (int i = 0; i < result.Length; i++)
            {
                if (face[i].x < 0f || face[i].y < 0f) continue;   // 얼굴 그림이 닿지 않는 뒤쪽 점
                var at = new Vector2(moved[i].x / size, Original(moved[i].y));
                result[i] += Vector2.Scale(at - (Vector2)points[i], FaceTexturePerUnit);
            }
            return result;
        }

        /// <summary>눈·입 자리를 머리 틀에 묶을 점들.</summary>
        public static Vector3[] FacePointsToBind => (Vector3[])FacePoints.Clone();
    }
}
