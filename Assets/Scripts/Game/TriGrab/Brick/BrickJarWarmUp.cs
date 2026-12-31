using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LOP
{
    /// <summary>
    /// 장독 연출에 쓸 모양과 재질을 판이 열리기 전에 카메라 앞에서 아주 작게 한 번씩 그려 둔다.
    /// 처음 그리는 물건은 그래픽 장치가 그때 준비하느라 화면이 끊긴다 — 하필 첫 폭발에 몰리지 않게 로딩 화면 뒤에서 치른다.
    /// </summary>
    public sealed class BrickJarWarmUp
    {
        //  첫 장면을 카메라가 건너뛰어도 되게 몇 번 그린다.
        private const int Frames = 3;
        private const float Ahead = 2f, Size = 0.001f;

        private readonly HashSet<(Mesh, Material)> pairs = new HashSet<(Mesh, Material)>();
        private int left = Frames;

        public bool Done => left <= 0;
        /// <summary>그려 두는 모양과 재질(시험용).</summary>
        public IReadOnlyCollection<(Mesh mesh, Material material)> Pairs => pairs;

        /// <summary>한 프레임. <paramref name="world"/> 아래 아직 숨어 있는 것까지 모아 그린다. 카메라가 없으면 기다린다.</summary>
        public void Step(Camera camera, BrickJarLook look, BrickJarFx fx, Transform world)
        {
            if (Done || camera == null) return;
            if (pairs.Count == 0) Collect(look, world);
            var at = camera.transform.position + camera.transform.forward * Ahead;
            var place = Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * Size);
            foreach (var (mesh, material) in pairs)
                Graphics.RenderMesh(new RenderParams(material) { camera = camera, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true }, mesh, 0, place);
            fx.WarmUp(at, Size);
            left--;
        }

        private void Collect(BrickJarLook look, Transform world)
        {
            foreach (var mesh in look.Meshes) pairs.Add((mesh, look.CenterGlaze));
            foreach (var material in look.Materials) pairs.Add((look.Quad, material));
            foreach (var r in world.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                foreach (var material in r.sharedMaterials) if (material != null) pairs.Add((filter.sharedMesh, material));
            }
        }
    }
}
