using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 엔티티 id로 그려진 몸의 트랜스폼을 찾는다. 몸은 늦게 생길 수 있어 못 찾은 id는 0.25초마다 다시 훑는다(프레임마다 훑지 않는다).
    /// </summary>
    public sealed class ElevatorBodyLookup
    {
        private const float RescanSeconds = 0.25f;
        private readonly Dictionary<string, Transform> found = new Dictionary<string, Transform>();
        private float nextScan;

        public Transform Find(string entityId)
        {
            if (string.IsNullOrEmpty(entityId)) return null;
            if (found.TryGetValue(entityId, out var t) && t != null) return t;
            if (Time.unscaledTime < nextScan) return null;
            nextScan = Time.unscaledTime + RescanSeconds;
            foreach (var view in UnityEngine.Object.FindObjectsByType<LOPEntityView>(FindObjectsSortMode.None))
            {
                found[view.entityId] = view.visualGameObject != null ? view.visualGameObject.transform : view.transform;
            }
            return found.TryGetValue(entityId, out t) && t != null ? t : null;
        }
    }

    /// <summary>
    /// 짐 상자. 바닥 짐은 서버 자리에 두고, 든 짐은 든 사람의 그려진 몸 머리 위에 얹는다(몸 보간 뒤에 놓아야 떨리지 않아 늦은 갱신 발판을 쓴다).
    /// 무게가 클수록 크게, 목적 층·무게 라벨은 카메라를 보는 패널로 상자 앞(카메라 쪽)에 띄운다.
    /// </summary>
    public sealed class ElevatorBoxView : ITickable, IDisposable
    {
        /// <summary>몸 발밑에서 든 상자 바닥까지(m).</summary>
        public const float CarryHeight = 1.55f;
        private static readonly Color BoxColor = new Color(0.78f, 0.58f, 0.35f);

        private sealed class BoxArt
        {
            public GameObject Root;
            public Renderer Cube;
            public ElevatorBoxFace Face;
        }

        public static float BoxSize(int kg) => 0.45f + 0.07f * kg;

        private readonly ElevatorClientState state;
        private readonly ElevatorBodyLookup bodies = new ElevatorBodyLookup();
        private TriGrabPool<BoxArt> pool;
        private GameObject root;
        private Material material;
        private KnockbackLateUpdateDriver driver;

        public ElevatorBoxView(ElevatorClientState state)
        {
            this.state = state;
        }

        public void Tick()
        {
            if (driver != null) return;
            root = new GameObject("ElevatorBoxes");
            material = CardRushDraw.Opaque("Elevator_Box", BoxColor);
            pool = new TriGrabPool<BoxArt>(Make, Hide);
            driver = KnockbackLateUpdateDriver.Create("ElevatorBoxDriver", Place);
        }

        private BoxArt Make()
        {
            var go = new GameObject("Box");
            go.transform.SetParent(root.transform, false);
            var cube = CardRushDraw.Primitive(PrimitiveType.Cube, "Cube", go.transform, material);
            return new BoxArt { Root = go, Cube = cube.GetComponent<Renderer>(), Face = ElevatorBoxFace.Create("Label", go.transform) };
        }

        private static void Hide(BoxArt art)
        {
            if (art.Root != null) art.Root.SetActive(false);
            art.Face?.Hide();
        }

        private void Place()
        {
            if (root == null) return;
            foreach (var box in state.State.Boxes)
            {
                var art = pool.Get(box.Id, out _);
                if (!art.Root.activeSelf) art.Root.SetActive(true);
                float size = BoxSize(box.Weight);
                var center = new Vector3(box.Pos.X, size * 0.5f, box.Pos.Y);
                if (box.Held)
                {
                    var body = bodies.Find(box.Holder);
                    if (body != null) center = body.position + Vector3.up * (CarryHeight + size * 0.5f);
                }
                var cube = art.Cube.transform;
                cube.position = center;
                cube.localScale = Vector3.one * size;
                // 라벨은 카메라 쪽으로 상자 밖까지 띄워 상자 면과 같은 깊이에서 깜빡이지 않게 한다.
                var labelAt = center - ElevatorCameraFit.View * Vector3.forward * (size * 0.95f);
                art.Face?.Show(labelAt, ElevatorCameraFit.View, size * 1.5f, box.Floor, box.Weight);
            }
            pool.EndFrame();
        }

        public void Dispose()
        {
            if (driver != null) ElevatorDestroy.Kill(driver.gameObject);
            if (root != null) ElevatorDestroy.Kill(root);
            if (material != null) ElevatorDestroy.Kill(material);
        }
    }
}
