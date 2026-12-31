using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>절벽 양궁의 1인칭 활 — 빨간 장난감 활, 노란 손잡이, 파란 소매. 화면 오른쪽 아래에 기울여 든다. 그림일 뿐이다.</summary>
    public sealed class ArcheryToyBow : System.IDisposable
    {
        private const int LimbPoints = 31;
        /// <summary>이 화각에서 잡은 자리와 크기다. 화각이 바뀌면 그만큼 줄이고 키워 화면에서 같게 보인다.</summary>
        private const float BaseFov = 58f;
        private const float DrawMeters = 0.42f;
        private const float LoweredY = -0.8f;
        private const float ReloadSeconds = 0.22f;

        //  활대가 지나는 점들. 양 끝에 시위가 걸린다.
        private static readonly Vector3[] Curve =
        {
            new Vector3(0f, 0.78f, -0.05f), new Vector3(0f, 0.62f, 0.2f), new Vector3(0f, 0.3f, 0.33f), new Vector3(0f, 0f, 0.3f),
            new Vector3(0f, -0.3f, 0.33f), new Vector3(0f, -0.62f, 0.2f), new Vector3(0f, -0.78f, -0.05f),
        };
        private static readonly Quaternion Tilt = Quaternion.AngleAxis(-0.12f * Mathf.Rad2Deg, Vector3.right)
            * Quaternion.AngleAxis(-0.22f * Mathf.Rad2Deg, Vector3.up) * Quaternion.AngleAxis(-0.62f * Mathf.Rad2Deg, Vector3.forward);

        private readonly List<Object> made = new List<Object>();
        private readonly ArcheryTubeMesh thread;
        private readonly Vector3[] threadPoints = { Curve[0], Vector3.zero, Curve[Curve.Length - 1] };
        private readonly float[] threadRadii = { 0.004f, 0.004f, 0.004f };
        private readonly Transform arrow;

        public GameObject Root { get; }

        public ArcheryToyBow(Transform camera)
        {
            Root = new GameObject("ArcheryToyBow(내 화면)");
            Root.transform.SetParent(camera, false);

            var limb = new ArcheryTubeMesh("ArcheryToyLimb", LimbPoints);
            var points = new Vector3[LimbPoints];
            var radii = new float[LimbPoints];
            for (int i = 0; i < LimbPoints; i++)
            {
                points[i] = Along(i / (LimbPoints - 1f) * (Curve.Length - 1));
                radii[i] = 0.035f;
            }
            limb.Set(points, radii);
            Part("Limb", limb.Mesh, LOPToonMaterials.Create(ArcheryShapeBuilder.Hex("#B8482A")));
            thread = new ArcheryTubeMesh("ArcheryToyThread", 3);
            Part("String", thread.Mesh, LOPToonMaterials.Create(Color.white));

            var hand = new ArcheryShapeBuilder()
                .Add(ArcheryShape.Drum, ArcheryShapeBuilder.Hex("#FFD23E"), new Vector3(0f, 0f, 0.3f), new Vector3(0.052f, 0.26f, 0.052f))
                .Add(ArcheryShape.Ball, ArcheryShapeBuilder.Hex("#FFF3DF"), new Vector3(0.03f, -0.02f, 0.27f), new Vector3(0.1f, 0.13f, 0.1f))
                .Add(ArcheryShape.Drum, ArcheryShapeBuilder.Hex("#1F5FD0"), new Vector3(0.14f, -0.3f, 0.05f), new Vector3(0.1f, 0.6f, 0.1f),
                     Quaternion.AngleAxis(0.6f * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(0.35f * Mathf.Rad2Deg, Vector3.forward));
            var skins = new Material[hand.Colors.Count];
            for (int i = 0; i < skins.Length; i++) { skins[i] = LOPToonMaterials.Create(hand.Colors[i]); }
            Part("Hand", hand.Bake("ArcheryToyHand"), skins);

            arrow = Part("Arrow", ArcheryArrowMesh.BuildToy(), ArcheryArrowMesh.BuildToyMaterials(ArcheryPlankColors.Mine));
            arrow.localScale = Vector3.one * 0.8f;
            Pose(BaseFov, 16f / 9f, 0f, 10f, 0f);
        }

        public void Pose(float fieldOfView, float aspect, float draw, float sinceRelease, float raise01)
        {
            float k = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(BaseFov * 0.5f * Mathf.Deg2Rad);
            float ease = raise01 * raise01 * (3f - 2f * raise01);
            Root.transform.localPosition = new Vector3(Mathf.Min(0.92f, 0.44f * aspect + 0.12f) * k, (-0.66f + LoweredY * (1f - ease)) * k, 1.25f);
            Root.transform.localRotation = Tilt;
            Root.transform.localScale = new Vector3(k, k, 1f);

            float nockZ = -0.05f - DrawMeters * draw + ArcheryBowPose.WobbleAt(sinceRelease);
            threadPoints[1] = new Vector3(0f, 0f, nockZ);
            thread.Set(threadPoints, threadRadii);
            bool loaded = sinceRelease > ReloadSeconds;
            if (arrow.gameObject.activeSelf != loaded) { arrow.gameObject.SetActive(loaded); }
            arrow.localPosition = new Vector3(0f, 0f, nockZ + ArcheryArrowMesh.ToyLength * 0.8f);
        }

        //  점들을 부드럽게 잇는 곡선 위의 자리.
        private static Vector3 Along(float t)
        {
            int i = Mathf.Min((int)t, Curve.Length - 2);
            float f = t - i;
            Vector3 b = Curve[i], c = Curve[i + 1];
            Vector3 a = i > 0 ? Curve[i - 1] : b * 2f - c, d = i + 2 < Curve.Length ? Curve[i + 2] : c * 2f - b;
            return 0.5f * (2f * b + (c - a) * f + (2f * a - 5f * b + 4f * c - d) * (f * f) + (3f * b - a - 3f * c + d) * (f * f * f));
        }

        private Transform Part(string name, Mesh mesh, params Material[] materials)
        {
            made.Add(mesh);
            made.AddRange(materials);
            var go = ArcheryShapeBuilder.Place(name, Root.transform, mesh, materials);
            go.GetComponent<MeshRenderer>().receiveShadows = false;
            return go.transform;
        }

        public void Dispose()
        {
            foreach (var o in made) { Release(o); }
            made.Clear();
            Release(Root);
        }

        private static void Release(Object o)
        {
            if (o == null) { return; }
            if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }
        }
    }
}
