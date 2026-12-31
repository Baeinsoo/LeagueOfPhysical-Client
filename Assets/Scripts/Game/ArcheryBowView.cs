using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 화면에만 보이는 활과 손(1인칭). 당기면 활대가 휘고 시위 잡은 손이 물러나며, 놓으면 시위가 떨린다.
    /// 판정은 읽기만 한다. 투석기는 평소 3인칭이라 당겨서 1인칭이 된 동안만, 절벽 양궁은 쏘기 전까지 늘 올라와 있다(생김새는 <see cref="ArcheryToyBow"/>).
    /// </summary>
    public sealed class ArcheryBowView : ILateTickable, System.IDisposable
    {
        //  화각 60도일 때 카메라 앞 자리(m). 오른쪽 아래 — 가운데 조준점과 하늘의 과녁을 비운다.
        public static readonly Vector3 HoldPosition = new Vector3(0.34f, -0.34f, 1f);
        /// <summary>활을 오른쪽으로 눕힌 각도. 세워 들면 위쪽 활대가 과녁이 나오는 하늘을 가린다.</summary>
        public const float CantDegrees = -58f;
        private const float LoweredY = -0.75f;
        private const float RaisePerSecond = 5f;
        private const float ReloadSeconds = 0.22f;
        private const int LimbPoints = 13;

        private readonly ArcheryCourse course;
        private readonly CameraController cameraController;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryShootOffCameraRig shootOffRig;

        private readonly List<Material> materials = new List<Material>();
        private readonly Vector3[] limbPoints = new Vector3[LimbPoints];
        private readonly float[] limbRadii = new float[LimbPoints];
        private readonly Vector3[] stringPoints = new Vector3[3];
        private readonly float[] stringRadii = { 0.0045f, 0.0045f, 0.0045f };

        private ArcheryToyBow toy;
        private GameObject root;
        private Transform drawArm, arrow;
        private ArcheryTubeMesh limb, bowString;
        private Mesh arrowMesh;
        private float raised, draw, releasedAt = -10f;
        private bool wasDrawing;

        public ArcheryBowView(ArcheryCourse course, CameraController cameraController,
                              GameFramework.World.EntityRegistry entityRegistry, IPlayerContext playerContext,
                              GameFramework.Runner.IRunner runner, ArcheryShootOffCameraRig shootOffRig)
        {
            this.course = course; this.cameraController = cameraController; this.entityRegistry = entityRegistry;
            this.playerContext = playerContext; this.runner = runner; this.shootOffRig = shootOffRig;
        }

        public void LateTick()
        {
            var camera = cameraController != null ? cameraController.MainCamera : null;
            var aim = playerContext.entityId != null ? entityRegistry.Get(playerContext.entityId)?.Get<ArcheryAim>() : null;
            if (camera == null || aim == null)
            {
                if (root != null) { root.SetActive(false); }
                return;
            }
            if (root == null)
            {
                Release();   // 카메라가 갈렸으면 앞서 만든 것부터 치운다
                if (course.IsShootOff)
                {
                    toy = new ArcheryToyBow(camera.transform);
                    root = toy.Root;
                }
                else
                {
                    Build(camera.transform);
                }
            }

            bool drawing = aim.Drawing;
            if (wasDrawing && drawing == false && draw >= ArcheryAimSystem.DrawThreshold)
            {
                releasedAt = Time.time;
            }
            wasDrawing = drawing;
            //  놓는 순간 시위는 바로 튕겨 돌아온다. 당김은 시뮬 값을 그대로 따라간다.
            draw = drawing ? aim.DrawRatio : 0f;

            //  활을 못 드는 벌을 받는 동안은 활이 화면 아래로 내려간다.
            var clock = runner?.tickUpdater;
            bool stunned = clock != null && clock.interval > 0d
                && (long)System.Math.Floor((clock.elapsedTime - clock.interval) / clock.interval) <= aim.StunnedUntilTick;
            float goal = stunned ? 0f : course.UsesSharedLane ? shootOffRig.BowUp : 1f;
            raised = Mathf.MoveTowards(raised, goal, RaisePerSecond * Time.deltaTime);
            bool visible = raised > 0.01f;
            if (root.activeSelf != visible) { root.SetActive(visible); }
            if (visible)
            {
                if (toy != null) { toy.Pose(camera.fieldOfView, camera.aspect, draw, Time.time - releasedAt, raised); }
                else { Pose(camera.fieldOfView, draw, Time.time - releasedAt, raised); }
            }
        }

        private void Pose(float fieldOfView, float draw01, float sinceRelease, float raise01)
        {
            float k = ArcheryBowPose.ScreenLock(fieldOfView);
            float ease = raise01 * raise01 * (3f - 2f * raise01);
            Vector3 at = HoldPosition + Vector3.up * (LoweredY * (1f - ease));
            //  놓은 직후 활이 앞으로 살짝 튄다.
            float kick = sinceRelease < 0.18f ? Mathf.Sin(sinceRelease / 0.18f * Mathf.PI) * 0.04f : 0f;
            root.transform.localPosition = new Vector3(at.x * k, at.y * k, at.z + kick);
            root.transform.localScale = Vector3.one * k;

            float wobble = ArcheryBowPose.WobbleAt(sinceRelease);
            for (int i = 0; i < LimbPoints; i++)
            {
                float side = i / (LimbPoints - 1f) * 2f - 1f;   // −1 아래 끝 … +1 위 끝
                Vector3 p = ArcheryBowPose.LimbPoint(Mathf.Abs(side), draw01);
                limbPoints[i] = new Vector3(0f, side < 0f ? -p.y : p.y, p.z);
                limbRadii[i] = Mathf.Lerp(0.024f, 0.009f, Mathf.Abs(side));
            }
            limb.Set(limbPoints, limbRadii);

            float nockZ = ArcheryBowPose.NockZ(draw01, wobble);
            stringPoints[0] = limbPoints[0];
            stringPoints[1] = new Vector3(0f, 0f, nockZ);
            stringPoints[2] = limbPoints[LimbPoints - 1];
            bowString.Set(stringPoints, stringRadii);

            bool loaded = sinceRelease > ReloadSeconds;
            if (arrow.gameObject.activeSelf != loaded) { arrow.gameObject.SetActive(loaded); }
            //  화살 메시는 꼬리가 −(Length − TipEmbed)에 있다 — 꼬리를 시위에 맞춘다.
            arrow.localPosition = new Vector3(0f, 0.02f, nockZ + ArcheryArrowMesh.Length - ArcheryArrowMesh.TipEmbed);
            drawArm.localPosition = new Vector3(0f, 0f, nockZ - 0.02f);
        }

        internal void Build(Transform camera)
        {
            root = new GameObject("ArcheryBow(내 화면)");
            root.transform.SetParent(camera, false);

            var wood = Make(new Color(0.86f, 0.36f, 0.16f));
            var gold = Make(new Color(1f, 0.8f, 0.25f));
            var thread = Make(new Color(0.97f, 0.96f, 0.9f));
            var glove = Make(new Color(1f, 0.97f, 0.9f));
            var sleeve = Make(new Color(0.2f, 0.48f, 0.95f));

            var bow = new GameObject("Bow").transform;
            bow.SetParent(root.transform, false);
            bow.localRotation = Quaternion.Euler(0f, 0f, CantDegrees);
            limb = new ArcheryTubeMesh("ArcheryBowLimb", LimbPoints);
            bowString = new ArcheryTubeMesh("ArcheryBowString", 3);
            Part("Limb", bow, limb.Mesh, wood);
            Part("String", bow, bowString.Mesh, thread);
            Solid(PrimitiveType.Capsule, "Grip", bow, Vector3.zero, Quaternion.identity, new Vector3(0.06f, 0.075f, 0.06f), gold);

            arrowMesh = ArcheryArrowMesh.Build();
            var arrowMaterials = ArcheryArrowMesh.BuildMaterials();
            materials.AddRange(arrowMaterials);
            arrow = Part("Arrow", root.transform, arrowMesh, arrowMaterials);

            Arm("BowArm", root.transform, new Vector3(0.24f, -0.42f, -0.34f), glove, sleeve);
            drawArm = Arm("DrawArm", root.transform, new Vector3(0.34f, -0.3f, -0.2f), glove, sleeve);
            Pose(ArcheryAimView.WideFov, 0f, 10f, 0f);
        }

        //  장갑 낀 주먹 + 소매. 주먹이 원점이고 소매는 toElbow 쪽으로 뻗어 화면 밖으로 나간다.
        private Transform Arm(string name, Transform parent, Vector3 toElbow, Material glove, Material sleeve)
        {
            var arm = new GameObject(name).transform;
            arm.SetParent(parent, false);
            Vector3 dir = toElbow.normalized;
            Quaternion along = Quaternion.FromToRotation(Vector3.up, dir);
            Solid(PrimitiveType.Sphere, "Fist", arm, Vector3.zero, along, new Vector3(0.115f, 0.13f, 0.115f), glove);
            Solid(PrimitiveType.Sphere, "Thumb", arm, new Vector3(-0.045f, 0.045f, 0.01f), Quaternion.identity, Vector3.one * 0.052f, glove);
            Solid(PrimitiveType.Cylinder, "Cuff", arm, dir * 0.085f, along, new Vector3(0.12f, 0.022f, 0.12f), glove);
            Solid(PrimitiveType.Capsule, "Sleeve", arm, dir * 0.33f, along, new Vector3(0.125f, 0.25f, 0.125f), sleeve);
            return arm;
        }

        private Material Make(Color color)
        {
            var material = LOPToonMaterials.Create(color);
            materials.Add(material);
            return material;
        }

        private static Transform Part(string name, Transform parent, Mesh mesh, params Material[] shared)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            NoShadow(go.AddComponent<MeshRenderer>()).sharedMaterials = shared;
            return go.transform;
        }

        private static void Solid(PrimitiveType type, string name, Transform parent, Vector3 at, Quaternion rotation, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            //  충돌체가 남으면 카메라 앞에서 화살·땅 검사에 걸린다. 프레임 끝까지 남는 Destroy 대신 바로 끈다.
            var collider = go.GetComponent<Collider>();
            collider.enabled = false;
            DestroyObject(collider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            NoShadow(go.GetComponent<MeshRenderer>()).sharedMaterial = material;
        }

        private static MeshRenderer NoShadow(MeshRenderer renderer)
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        public void Dispose() => Release();

        //  활은 카메라에 매달려 있어 카메라가 먼저 사라지면 그림만 없어진다 — 메시와 재질은 따로 지운다.
        private void Release()
        {
            toy?.Dispose();
            toy = null;
            DestroyObject(root);
            root = null;
            DestroyObject(limb?.Mesh);
            DestroyObject(bowString?.Mesh);
            DestroyObject(arrowMesh);
            foreach (var material in materials) { DestroyObject(material); }
            materials.Clear();
        }

        private static void DestroyObject(Object o)
        {
            if (o == null) { return; }
            if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }
        }
    }
}
