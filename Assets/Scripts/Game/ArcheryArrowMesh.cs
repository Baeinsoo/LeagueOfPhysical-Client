using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 화살 모양을 코드로 만든다 — 육각 대, 촉, 깃 세 장. 에셋이 아니라서 전달 과정이 없고 숫자만 고치면 된다.
    /// 날아가는 쪽이 +Z이고, 기준점은 촉 끝에서 <see cref="TipEmbed"/>만큼 뒤다(꽂히면 촉이 묻힌다).
    /// 실물보다 조금 굵다 — 멀리서 보이는 건 꼬리선이 맡는다.
    /// </summary>
    public static class ArcheryArrowMesh
    {
        public const float Length = 0.8f;
        public const float ShaftRadius = 0.018f;
        public const float HeadLength = 0.11f;
        public const float HeadRadius = 0.038f;
        public const float FletchLength = 0.17f;
        public const float FletchHeight = 0.05f;
        public const float TipEmbed = 0.05f;

        //  부분 번호 — 렌더러의 재질 순서와 같다.
        public const int ShaftPart = 0;
        public const int HeadPart = 1;
        public const int FletchPart = 2;

        private const int Sides = 6;

        /// <summary>
        /// 화살 한 벌의 재질. 순서는 위 부분 번호(대·촉·깃)와 같다. 만든 쪽이 다 쓰고 지운다.
        /// </summary>
        public static Material[] BuildMaterials()
        {
            return new[]
            {
                LOPToonMaterials.Create(new Color(0.92f, 0.78f, 0.52f)),   // 나무 대
                LOPToonMaterials.Create(new Color(0.3f, 0.3f, 0.34f)),     // 쇠 촉
                LOPToonMaterials.Create(new Color(1f, 0.25f, 0.3f)),        // 빨간 깃 — 꽂힌 화살이 눈에 띈다
            };
        }

        public static Mesh Build()
        {
            var vertices = new List<Vector3>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>() };

            float tipZ = TipEmbed;
            float headBaseZ = TipEmbed - HeadLength;
            float tailZ = TipEmbed - Length;

            //  대: 촉 밑동부터 꼬리까지 육각 기둥 + 꼬리 뚜껑.
            for (int i = 0; i < Sides; i++)
            {
                Vector3 a = Ring(i, ShaftRadius), b = Ring(i + 1, ShaftRadius);
                Quad(vertices, parts[ShaftPart],
                     a + Vector3.forward * tailZ, b + Vector3.forward * tailZ,
                     b + Vector3.forward * headBaseZ, a + Vector3.forward * headBaseZ);
                Tri(vertices, parts[ShaftPart],
                    new Vector3(0f, 0f, tailZ), b + Vector3.forward * tailZ, a + Vector3.forward * tailZ);
            }

            //  촉: 육각뿔 + 밑면.
            for (int i = 0; i < Sides; i++)
            {
                Vector3 a = Ring(i, HeadRadius) + Vector3.forward * headBaseZ;
                Vector3 b = Ring(i + 1, HeadRadius) + Vector3.forward * headBaseZ;
                Tri(vertices, parts[HeadPart], a, b, new Vector3(0f, 0f, tipZ));
                Tri(vertices, parts[HeadPart], new Vector3(0f, 0f, headBaseZ), b, a);
            }

            //  깃: 꼬리 쪽에 세 장, 뒤로 갈수록 높아지는 사다리꼴. 앞뒤 양면.
            float fletchBackZ = tailZ + 0.02f;
            float fletchFrontZ = fletchBackZ + FletchLength;
            for (int k = 0; k < 3; k++)
            {
                float angle = Mathf.PI * 0.5f + k * Mathf.PI * 2f / 3f;
                var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 innerBack = dir * ShaftRadius + Vector3.forward * fletchBackZ;
                Vector3 innerFront = dir * ShaftRadius + Vector3.forward * fletchFrontZ;
                Vector3 outerBack = dir * (ShaftRadius + FletchHeight) + Vector3.forward * fletchBackZ;
                Vector3 outerFront = dir * (ShaftRadius + FletchHeight) + Vector3.forward * (fletchBackZ + FletchLength * 0.45f);
                Quad(vertices, parts[FletchPart], innerBack, outerBack, outerFront, innerFront);
                Quad(vertices, parts[FletchPart], innerFront, outerFront, outerBack, innerBack);
            }

            var mesh = new Mesh { name = "ArcheryArrow" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++)
            {
                mesh.SetTriangles(parts[i], i);
            }
            mesh.RecalculateNormals();   // 면마다 점을 따로 두어 각진 로우폴리 음영이 난다
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>절벽 양궁의 장난감 화살 길이(꼬리에서 과녁 면까지). 촉은 과녁 속에 있다.</summary>
        public const float ToyLength = 1f;

        /// <summary>절벽 양궁의 장난감 화살 — 통통한 대, 둥근 빨간 촉, 사람 색 깃. 부분 순서와 방향은 <see cref="Build"/>와 같다.</summary>
        public static Mesh BuildToy()
        {
            const float k = 1.25f;
            return new ArcheryShapeBuilder()
                .Add(ArcheryShape.Drum, ToyShaft, new Vector3(0f, 0f, 0.45f * k - ToyLength), new Vector3(0.016f, 0.9f, 0.016f) * k, Quaternion.Euler(90f, 0f, 0f))
                .Add(ArcheryShape.Ball, ToyHead, new Vector3(0f, 0f, 0.92f * k - ToyLength), new Vector3(0.05f, 0.05f, 0.04f) * k)
                .Add(ArcheryShape.Box, Color.white, new Vector3(0f, 0f, 0.06f * k - ToyLength), new Vector3(0.13f, 0.012f, 0.14f) * k)
                .Add(ArcheryShape.Box, Color.white, new Vector3(0f, 0f, 0.06f * k - ToyLength), new Vector3(0.012f, 0.13f, 0.14f) * k)
                .Bake("ArcheryToyArrow");
        }

        /// <summary>세트 맵의 화살 — 가늘고 밝은 대에 먹선을 둘러 과녁 그림에 안 묻힌다. 촉 끝이 기준점이라 그 끝이 곧 맞은 자리다.</summary>
        public static Mesh BuildSet()
        {
            const float line = 0.012f;
            return new ArcheryShapeBuilder()
                .Lined(ArcheryShape.Drum, SetShaft, new Vector3(0f, 0f, SetTipEmbed - SetLength * 0.5f), new Vector3(0.02f, SetLength, 0.02f), line, Quaternion.Euler(90f, 0f, 0f))
                .Lined(ArcheryShape.Box, Color.white, new Vector3(0f, 0f, SetTipEmbed - SetLength + 0.1f), new Vector3(0.17f, 0.014f, 0.2f), line)
                .Lined(ArcheryShape.Box, Color.white, new Vector3(0f, 0f, SetTipEmbed - SetLength + 0.1f), new Vector3(0.014f, 0.17f, 0.2f), line)
                .Bake("ArcherySetArrow");
        }

        public const float SetLength = 1f;
        public const float SetTipEmbed = 0.02f;

        /// <summary><see cref="BuildSet"/>의 부분 순서(대, 먹선, 깃)대로.</summary>
        public static Material[] BuildSetMaterials(Color fletch)
            => new[] { LOPToonMaterials.Create(SetShaft), LOPToonMaterials.Create(ArcheryShapeBuilder.Ink), LOPToonMaterials.Create(fletch) };

        private static readonly Color SetShaft = ArcheryShapeBuilder.Hex("#FFF3DC");

        /// <summary>세트 맵에서 과녁에 꽂힌 방향. 꽁무니를 조금 들어 어디에 꽂혔는지 보이고, 화살마다 살짝 다르게 기운다.</summary>
        public static Quaternion StuckRotation(Vector3 facing, long fireTick)
        {
            float a = Mathf.Repeat(fireTick * 0.618f, 1f) * 2f - 1f, b = Mathf.Repeat(fireTick * 0.377f, 1f) * 2f - 1f;
            return Quaternion.LookRotation(-facing) * Quaternion.Euler(17f + 4f * a, 12.5f * b, 0f);
        }

        public static Material[] BuildToyMaterials(Color fletch)
            => new[] { LOPToonMaterials.Create(ToyShaft), LOPToonMaterials.Create(ToyHead), LOPToonMaterials.Create(fletch) };

        private static readonly Color ToyShaft = ArcheryShapeBuilder.Hex("#E9C48A");
        private static readonly Color ToyHead = ArcheryShapeBuilder.Hex("#E8392F");

        private static Vector3 Ring(int i, float radius)
        {
            float angle = i * Mathf.PI * 2f / Sides;
            return new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
        }

        private static void Tri(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        private static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(vertices, triangles, a, b, c);
            Tri(vertices, triangles, a, c, d);
        }
    }
}
