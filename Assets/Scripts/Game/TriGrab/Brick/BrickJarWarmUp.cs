using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using LOP.TriGrab.Brick;

namespace LOP
{
    /// <summary>
    /// 장독 연출에 쓸 모양과 재질을 판이 열리기 전에 안 보이게 한 번씩 그려 둔다. 글자 그림도 미리 만든다.
    /// 처음 그리는 물건은 그래픽 장치가 그때 준비하느라 화면이 끊긴다 — 하필 첫 폭발에 몰리지 않게 로딩 화면 뒤에서 치른다.
    /// </summary>
    public sealed class BrickJarWarmUp
    {
        //  첫 장면을 카메라가 건너뛰어도 되게 몇 번 그린다.
        private const int Frames = 3;
        private const float Ahead = 2f, Size = 0.001f;
        //  경기장 아래 안 보이는 곳. 선수 소개 때는 카메라가 그리는 순간에만 딴 곳으로 가므로 자리 대신 범위를 크게 잡아 늘 그리게 한다.
        private static readonly Matrix4x4 Hidden = Matrix4x4.TRS(Vector3.down * 50f, Quaternion.identity, Vector3.one * Size);
        private static readonly Bounds Everywhere = new Bounds(Vector3.zero, Vector3.one * 1000f);

        private readonly HashSet<(Mesh, Material)> pairs = new HashSet<(Mesh, Material)>();
        private int left = Frames;
        private bool wordsReady, bitsReady;

        public bool Done => left <= 0 && wordsReady && bitsReady;
        /// <summary>그려 두는 모양과 재질(시험용).</summary>
        public IReadOnlyCollection<(Mesh mesh, Material material)> Pairs => pairs;

        /// <summary>한 프레임. <paramref name="world"/> 아래 아직 숨어 있는 것까지 모아 그린다. 카메라가 없으면 기다린다.</summary>
        public void Step(Camera camera, BrickJarStage stage, Transform world, BrickJarSeat mine)
        {
            if (Done || camera == null) return;
            if (left > 0) DrawAll(camera, stage, world);
            if (!wordsReady) wordsReady = mine == null || mine.Tower.PrepareWords(Letters());
            //  알갱이는 범위를 못 바꾸니 화면에 잡힐 때까지 눈앞에 띄운다.
            if (!bitsReady) bitsReady = stage.Fx.WarmUp(camera.transform.position + camera.transform.forward * Ahead, Size);
        }

        private void DrawAll(Camera camera, BrickJarStage stage, Transform world)
        {
            left--;
            if (pairs.Count == 0)
            {
                Collect(stage.Look, world);
                pairs.Add(stage.Fx.TailDrawn);
            }
            foreach (var (mesh, material) in pairs)
            {
                if (mesh == null || material == null) continue;
                Graphics.RenderMesh(new RenderParams(material)
                {
                    camera = camera, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = Everywhere,
                }, mesh, 0, Hidden);
            }
        }

        private static string Letters()
        {
            string all = "0123456789콤보";
            for (int i = 0; i < BrickConfig.ColorCount + BrickConfig.RareColorCount; i++) all += BrickJarInk.Name(i);
            return all;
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
