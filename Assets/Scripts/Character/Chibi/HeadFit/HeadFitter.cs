using System;
using UnityEngine;

namespace LOP
{
    /// <summary>틀이 움직인 만큼 묶인 물건의 점을 옮긴다. 입력이 같으면 결과가 같다.</summary>
    public static class HeadFitter
    {
        public static Vector3[] Fit(Vector3[] source, HeadFitBinding binding, Vector3[] cageFrom, Vector3[] cageTo)
        {
            if (binding.corners.Length != source.Length * 3) throw new ArgumentException("[HeadFit] 묶은 자료와 메시의 점 수가 다르다: " + binding.mesh);
            var moves = new Vector3[cageFrom.Length];
            for (int i = 0; i < moves.Length; i++) moves[i] = cageTo[i] - cageFrom[i];

            var result = new Vector3[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                var w = binding.weights[i];
                result[i] = source[i]
                    + moves[binding.corners[i * 3]] * (1f - w.x - w.y)
                    + moves[binding.corners[i * 3 + 1]] * w.x
                    + moves[binding.corners[i * 3 + 2]] * w.y;
            }
            if (binding.rigid.Length > 0) KeepRigid(source, binding.rigid, result);
            return result;
        }

        //  옮겨진 점들에 가장 가까운 "회전 + 고른 배율 + 이동" 하나를 찾아 통째로 옮긴다 — 고글 알이 찌그러지지 않는다.
        private static void KeepRigid(Vector3[] source, float[] rigid, Vector3[] result)
        {
            Vector3 from = Vector3.zero, to = Vector3.zero;
            int count = 0;
            for (int i = 0; i < source.Length; i++)
            {
                if (rigid[i] < 1f) continue;
                from += source[i];
                to += result[i];
                count++;
            }
            if (count == 0) return;
            from /= count;
            to /= count;

            //  두 점 무리의 짝 곱 합(3×3). 회전은 이것에 가장 잘 맞는 것을 찾는다.
            Vector3 x = Vector3.zero, y = Vector3.zero, z = Vector3.zero;
            float spread = 0f;
            for (int i = 0; i < source.Length; i++)
            {
                if (rigid[i] < 1f) continue;
                var a = source[i] - from;
                var b = result[i] - to;
                x += b * a.x;
                y += b * a.y;
                z += b * a.z;
                spread += a.sqrMagnitude;
            }
            if (spread <= 0f) return;
            var turn = BestRotation(x, y, z);
            float scale = (Vector3.Dot(turn * Vector3.right, x) + Vector3.Dot(turn * Vector3.up, y) + Vector3.Dot(turn * Vector3.forward, z)) / spread;
            for (int i = 0; i < source.Length; i++)
            {
                if (rigid[i] > 0f) result[i] = Vector3.Lerp(result[i], to + turn * (source[i] - from) * scale, rigid[i]);
            }
        }

        //  세 축이 x·y·z 쪽으로 가장 가까이 가도록 조금씩 돌린다(Müller 2016, 행렬에서 회전 뽑기).
        private static Quaternion BestRotation(Vector3 x, Vector3 y, Vector3 z)
        {
            var q = Quaternion.identity;
            for (int i = 0; i < 60; i++)
            {
                Vector3 rx = q * Vector3.right, ry = q * Vector3.up, rz = q * Vector3.forward;
                var axis = (Vector3.Cross(rx, x) + Vector3.Cross(ry, y) + Vector3.Cross(rz, z))
                    / (Mathf.Abs(Vector3.Dot(rx, x) + Vector3.Dot(ry, y) + Vector3.Dot(rz, z)) + 1e-12f);
                float angle = axis.magnitude;
                if (angle < 1e-7f) break;
                q = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis / angle) * q;
            }
            return q.normalized;
        }

        /// <summary>
        /// 모양이 돈 만큼 결을 돌린다. 옮기기 전과 뒤의 매끈한 결을 각각 구해 그 사이의 회전을 원래 결에 준다 —
        /// 모양이 그대로인 곳은 원래 결이 그대로 남는다.
        /// </summary>
        public static Vector3[] TurnNormals(Vector3[] normals, Vector3[] before, Vector3[] after, int[] triangles, ushort[] weld)
        {
            var from = SmoothNormals(before, triangles, weld);
            var to = SmoothNormals(after, triangles, weld);
            var result = new Vector3[normals.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                Vector3 a = from[weld[i]], b = to[weld[i]];
                result[i] = a == Vector3.zero || b == Vector3.zero ? normals[i] : Quaternion.FromToRotation(a, b) * normals[i];
            }
            return result;
        }

        private static Vector3[] SmoothNormals(Vector3[] points, int[] triangles, ushort[] weld)
        {
            var sum = new Vector3[points.Length];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                //  1000배 — 몸이 0.5 m라 면 넓이가 아주 작다. 그대로 두면 normalized가 0으로 본다.
                var n = Vector3.Cross((points[b] - points[a]) * 1000f, (points[c] - points[a]) * 1000f);
                sum[weld[a]] += n;
                sum[weld[b]] += n;
                sum[weld[c]] += n;
            }
            for (int i = 0; i < sum.Length; i++) sum[i] = sum[i].normalized;
            return sum;
        }
    }
}
