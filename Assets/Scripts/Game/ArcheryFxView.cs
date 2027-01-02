using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁의 색종이와 커지는 고리를 그린다. 언제 어디서 터뜨릴지는 부르는 쪽
    /// (<see cref="ArcheryShootOffHitView"/>, <see cref="ArcheryPlankView"/>)이 정한다. 키트에 재질이 없으면 아무것도 안 그린다.
    /// </summary>
    public sealed class ArcheryFxView : IStartable, ILateTickable, System.IDisposable
    {
        private const float ConfettiGravity = 0.55f;

        private readonly ArcheryCourse course;
        private readonly ArcheryFestivalKit kit;
        private readonly CameraController cameraController;

        private readonly List<RingFx> rings = new List<RingFx>();
        private readonly Stack<GameObject> ringPool = new Stack<GameObject>();
        private ParticleSystem confetti;
        private GameObject root;
        private Mesh quadMesh;
        private MaterialPropertyBlock block;

        private sealed class RingFx { public ArcheryFxRing Ring; public Vector3 At; public float StartedAt; public GameObject Quad; }

        public ArcheryFxView(ArcheryCourse course, ArcheryFestivalKit kit, CameraController cameraController)
        {
            this.course = course; this.kit = kit; this.cameraController = cameraController;
        }

        public void Start()
        {
            if (course.IsShootOff == false || kit.HasFx == false)
            {
                return;
            }
            root = new GameObject("ArcheryFx");
            block = new MaterialPropertyBlock();
            quadMesh = QuadMesh();
            confetti = NewConfetti();
        }

        /// <summary>색종이 한 묶음을 뿜는다.</summary>
        public void Burst(in ArcheryFxBurst burst, Vector3 at)
        {
            var palette = burst.Palette;
            if (root == null || palette == null || palette.Length == 0) { return; }
            for (int i = 0; i < burst.Count; i++)
            {
                confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = Random.onUnitSphere * Random.Range(burst.SpeedMin, burst.SpeedMax) + Vector3.up * burst.UpBoost,
                    startLifetime = Random.Range(burst.LifeMin, burst.LifeMax),
                    startSize = Random.Range(burst.SizeMin, burst.SizeMax),
                    startColor = palette[Random.Range(0, palette.Length)],
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = Random.Range(-600f, 600f),
                    applyShapeToPosition = false,
                }, 1);
            }
        }

        /// <summary>커지며 사라지는 고리 하나.</summary>
        public void Ring(in ArcheryFxRing ring, Vector3 at)
        {
            if (root == null) { return; }
            var quad = ringPool.Count > 0 ? ringPool.Pop() : NewRingQuad();
            quad.SetActive(false);
            rings.Add(new RingFx { Ring = ring, At = at, StartedAt = Time.time, Quad = quad });
        }

        public void LateTick()
        {
            if (root == null)
            {
                return;
            }
            var camera = cameraController != null ? cameraController.MainCamera : null;
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var r = rings[i];
                if (r.Ring.At(Time.time - r.StartedAt, out float radius, out float alpha) == false)
                {
                    r.Quad.SetActive(false);
                    ringPool.Push(r.Quad);
                    rings.RemoveAt(i);
                    continue;
                }
                r.Quad.SetActive(true);
                r.Quad.transform.position = r.At;
                if (camera != null) { r.Quad.transform.rotation = camera.transform.rotation; }   // 카메라를 본다
                r.Quad.transform.localScale = Vector3.one * (radius * 2f);
                Color c = r.Ring.Color;
                c.a = alpha;
                block.SetColor("_Color", c);
                r.Quad.GetComponent<MeshRenderer>().SetPropertyBlock(block);
            }
        }

        private ParticleSystem NewConfetti()
        {
            var go = new GameObject("confetti");
            go.transform.SetParent(root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = ConfettiGravity;
            main.maxParticles = 1500;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.enabled = false;   // Emit()으로만 낸다
            var shape = ps.shape;
            shape.enabled = false;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = kit.fxSolid;
            ps.Play();
            return ps;
        }

        private GameObject NewRingQuad()
        {
            var go = new GameObject("ring");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = kit.fxRing;
            return go;
        }

        //  고리 = 한 변 1인 정사각형(지름 = 배율). 정점 색을 흰색으로 박아 둔다 — 셰이더가 정점 색 × _Color다.
        private static Mesh QuadMesh()
        {
            var m = new Mesh { name = "archery-fx-quad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        public void Dispose()
        {
            rings.Clear();
            ringPool.Clear();
            if (root != null) { Object.Destroy(root); root = null; }
            if (quadMesh != null) { Object.Destroy(quadMesh); quadMesh = null; }
        }
    }
}
