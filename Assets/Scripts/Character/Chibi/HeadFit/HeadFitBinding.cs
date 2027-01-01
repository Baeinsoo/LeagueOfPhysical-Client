using System;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 물건 하나를 틀에 묶은 자료 — 점마다 가장 가까운 틀 면의 세 점과 몫. 에디터 메뉴 LOP/Chibi/Bind Head Items가 만든다.
    /// 메시를 다시 들이면 다시 묶어야 한다(<see cref="Matches"/>).
    /// </summary>
    [Serializable]
    public sealed class HeadFitBinding
    {
        /// <summary>묶은 메시의 이름(= 렌더러 이름).</summary>
        public string mesh;

        /// <summary>머리카락 위에 쓰는 물건인가 — 머리 틀이 아니라 머리카락의 겉틀에 묶는다.</summary>
        public bool overHair;

        /// <summary>점마다 셋: 틀 점 번호.</summary>
        public byte[] corners;

        /// <summary>점마다 하나: 둘째·셋째 틀 점의 몫. 첫째는 나머지다.</summary>
        public Vector2[] weights;

        /// <summary>점마다 하나: 딱딱한 정도. 1인 점들은 한 덩어리로 통째로 움직이고 0은 틀을 따라 늘어난다. 비어 있으면 모두 0이다.</summary>
        public float[] rigid;

        /// <summary>점마다 하나: 같은 자리에 있는 점들의 대표 번호. 결을 이음매 없이 구하는 데 쓴다.</summary>
        public ushort[] weld;

        /// <summary>묶을 때의 점 자리로 만든 지문.</summary>
        public int fingerprint;

        public bool Matches(Vector3[] points) => corners != null && corners.Length == points.Length * 3 && fingerprint == FingerprintOf(points);

        public static int FingerprintOf(Vector3[] points)
        {
            unchecked
            {
                int hash = points.Length;
                foreach (var p in points)
                {
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(p.x);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(p.y);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(p.z);
                }
                return hash;
            }
        }
    }
}
