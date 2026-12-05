using UnityEngine;
using UnityEngine.UIElements;

namespace LOP
{
    /// <summary>짐 상자 라벨 패널(월드 공간) — "N층" 위, "Nkg" 아래. 110×70 px = 1.1×0.7 m(배율 1).</summary>
    public sealed class ElevatorBoxFace
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/ElevatorBox";
        public static readonly Vector2 PanelPixels = new Vector2(110f, 70f);
        public const float PanelMeters = 1.1f;

        private static PanelSettings panelSettings;
        private static VisualTreeAsset uxml;

        private readonly GameObject go;
        private readonly VisualElement root;
        private readonly Label floor;
        private readonly Label kg;
        private int shownFloor = -1, shownKg = -1;
        private bool shown = true;

        private ElevatorBoxFace(GameObject go, VisualElement root)
        {
            this.go = go;
            this.root = root.Q<VisualElement>("box");
            floor = root.Q<Label>("floor");
            kg = root.Q<Label>("kg");
        }

        public static ElevatorBoxFace Create(string name, Transform parent)
        {
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null) return null;
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = PanelPixels;
            go.SetActive(true);
            var rootElement = document.rootVisualElement;
            return rootElement?.Q<VisualElement>("box") == null ? null : new ElevatorBoxFace(go, rootElement);
        }

        public void Show(Vector3 at, Quaternion facing, float width, int floorNumber, int weight)
        {
            if (go == null) return;
            SetShown(true);
            go.transform.SetPositionAndRotation(at, facing);
            go.transform.localScale = Vector3.one * (width / PanelMeters);
            if (floorNumber != shownFloor)
            {
                shownFloor = floorNumber;
                floor.text = floorNumber + "층";
            }
            if (weight != shownKg)
            {
                shownKg = weight;
                kg.text = weight + "kg";
            }
        }

        public string FloorText => floor.text;
        public string KgText => kg.text;
        public bool Visible => shown;

        public void Hide() => SetShown(false);

        private void SetShown(bool on)
        {
            if (shown == on || root == null) return;
            shown = on;
            root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Destroy()
        {
            if (go == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }
    }
}
