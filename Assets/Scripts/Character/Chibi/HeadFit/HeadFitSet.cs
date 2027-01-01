using System;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 머리에 붙는 것들을 얼굴형에 맞추는 자료 한 벌 — 머리 틀, 얼굴형 항목마다 틀 점이 움직이는 양, 머리 모양마다의 겉틀, 물건마다 묶은 자료.
    /// 모든 자리는 머리 메시의 좌표다. 에디터 메뉴 LOP/Chibi/Bind Head Items가 만들고 손으로 고치지 않는다.
    /// </summary>
    public sealed class HeadFitSet : ScriptableObject
    {
        public const string Address = "Assets/Characters/Chibi/HeadFitSet.asset";
        public const int CagePointCount = 162;

        [Serializable]
        public sealed class HairCage
        {
            /// <summary>머리카락 메시 이름(Hair_Boy 등).</summary>
            public string hair;
            public Vector3[] points;
        }

        /// <summary>머리 뼈 아래의 자리 하나(모자 자리·얼굴 앞 자리·흔들림 뼈).</summary>
        [Serializable]
        public sealed class Spot
        {
            public string name;
            public Vector3 point;
        }

        /// <summary>쓰는 물건(고글)을 만들 때 기준으로 삼은 머리카락. 이 위에 쓰면 맞출 것이 없다.</summary>
        public const string ReferenceHair = "Hair_Boy";
        public const string HairPrefix = "Hair_", OverHairPrefix = "Goggles_";

        public Vector3[] cage;
        public int[] triangles;

        /// <summary>머리 틀 항목 × (늘리는 끝, 줄이는 끝) × 틀 점.</summary>
        public Vector3[] shapeMoves;

        public HairCage[] hairCages;

        /// <summary>쓰는 물건을 만들 때 기준이 되는 머리카락.</summary>
        public string referenceHair;

        public HeadFitBinding[] bindings;
        public Spot[] spots;
        public HeadFitBinding spotBinding;

        /// <summary>눈·입 자리(<see cref="HeadFitMeshBuilder.FacePointsToBind"/>)를 묶은 자료.</summary>
        public HeadFitBinding faceBinding;

        public HeadFitBinding BindingOf(string mesh) => Array.Find(bindings, b => b.mesh == mesh);

        public Vector3[] HairCageOf(string hair) => Array.Find(hairCages, h => h.hair == hair)?.points;

        /// <summary>그 얼굴형일 때의 머리 틀.</summary>
        public Vector3[] CageFor(HeadShape shape) => Move(cage, shape);

        /// <summary>그 얼굴형일 때의 겉틀. 겉틀 점은 같은 번호의 틀 점을 따라간다.</summary>
        public Vector3[] HairCageFor(string hair, HeadShape shape) => Move(HairCageOf(hair) ?? cage, shape);

        private Vector3[] Move(Vector3[] points, HeadShape shape)
        {
            var result = (Vector3[])points.Clone();
            for (int item = 0; item < HeadShape.CageItemCount; item++)
            {
                int value = shape[(HeadShapeItem)item];
                if (value == 0) continue;
                int from = (item * 2 + (value > 0 ? 0 : 1)) * CagePointCount;
                float amount = Mathf.Abs(value) / (float)HeadShape.Limit;
                for (int i = 0; i < result.Length; i++) result[i] += shapeMoves[from + i] * amount;
            }
            return result;
        }
    }
}
