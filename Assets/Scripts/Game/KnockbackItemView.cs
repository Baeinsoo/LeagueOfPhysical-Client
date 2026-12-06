using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 바닥에 떨어진 아이템 그림. 서버 상태의 아이템 목록만으로 그린다 — 종류 색의 공과 고리가 떠다니며 돌고,
    /// 머리 위에 기능 이름이 뜬다. 사라지기 3초 전부터 깜박인다. 주운 아이템은 목록에서 빠져 바로 사라진다.
    /// </summary>
    public class KnockbackItemView : IStartable, System.IDisposable
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/KnockbackDamageLabel";
        private const float BallDiameter = 0.6f;
        private const float HoverHeight = 0.9f;
        private const float HoverAmplitude = 0.12f;
        private const float HoverSpeed = 2.5f;
        private const float SpinDegreesPerSecond = 70f;
        private const float LabelHeight = 1.7f;
        private const float LabelScreenFactor = 0.05f;

        private sealed class Entry
        {
            public GameObject root;
            public Material material;
            public GameObject label;
            public Label text;
            public KnockbackItemKind kind;
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackClientState state;

        private readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        private readonly HashSet<int> seen = new HashSet<int>();
        private readonly List<int> scratch = new List<int>();
        private GameObject root;
        private PanelSettings panelSettings;
        private VisualTreeAsset uxml;
        private Camera camera;
        private KnockbackLateUpdateDriver driver;

        public KnockbackItemView(GameFramework.Runner.IRunner runner, KnockbackClientState state)
        {
            this.runner = runner;
            this.state = state;
        }

        public void Start()
        {
            root = new GameObject("KnockbackItems");
            driver = KnockbackLateUpdateDriver.Create("KnockbackItemViewDriver", Place);
        }

        private void Place()
        {
            if (runner?.tickUpdater == null || root == null)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            if (camera == null) camera = Camera.main;

            seen.Clear();
            var items = state.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (!KnockbackItemDisplay.IsOnFloor(renderTick, item.DropTick, item.ExpireTick))
                {
                    continue;
                }
                seen.Add(item.Id);
                if (!entries.TryGetValue(item.Id, out var entry) || entry.kind != item.Kind)
                {
                    if (entry != null) Remove(item.Id);
                    entry = Create(item);
                    entries[item.Id] = entry;
                }

                bool on = KnockbackItemDisplay.BlinkOn(renderTick, item.ExpireTick, (float)interval);
                entry.root.SetActive(on);
                if (entry.label != null) entry.label.SetActive(on);
                if (!on) continue;

                float hover = HoverHeight + HoverAmplitude * Mathf.Sin(Time.unscaledTime * HoverSpeed + item.Id);
                entry.root.transform.SetPositionAndRotation(
                    new Vector3(item.Position.x, hover, item.Position.y),
                    Quaternion.Euler(0f, Time.unscaledTime * SpinDegreesPerSecond, 0f));

                if (entry.label != null && camera != null)
                {
                    var pos = new Vector3(item.Position.x, LabelHeight, item.Position.y);
                    entry.label.transform.SetPositionAndRotation(pos, camera.transform.rotation);
                    entry.label.transform.localScale = Vector3.one * (Vector3.Distance(pos, camera.transform.position) * LabelScreenFactor);
                }
            }

            scratch.Clear();
            foreach (var id in entries.Keys)
            {
                if (!seen.Contains(id)) scratch.Add(id);
            }
            for (int i = 0; i < scratch.Count; i++) Remove(scratch[i]);
        }

        private Entry Create(KnockbackItemInfo item)
        {
            var color = KnockbackItemDisplay.ColorOf(item.Kind);
            var go = new GameObject($"Item_{item.Id}");
            go.transform.SetParent(root.transform, false);
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = color };

            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(ball.GetComponent<Collider>());
            ball.name = "Ball";
            ball.transform.SetParent(go.transform, false);
            ball.transform.localScale = Vector3.one * BallDiameter;
            Style(ball, material);

            // 공 둘레를 감싸는 납작한 고리(속이 찬 얇은 원판)로 멀리서도 아이템임을 알린다.
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(ring.GetComponent<Collider>());
            ring.name = "Ring";
            ring.transform.SetParent(go.transform, false);
            ring.transform.localScale = new Vector3(BallDiameter * 1.7f, 0.02f, BallDiameter * 1.7f);
            Style(ring, material);

            var entry = new Entry { root = go, material = material, kind = item.Kind };
            CreateLabel(entry, KnockbackItemDisplay.NameOf(item.Kind), color);
            return entry;
        }

        private static void Style(GameObject go, Material material)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void CreateLabel(Entry entry, string text, Color color)
        {
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null)
            {
                return;   // 리소스가 없으면 이름표만 못 띄운다 — 게임은 계속된다
            }
            var go = new GameObject($"ItemLabel_{text}");
            go.transform.SetParent(root.transform, false);
            go.SetActive(false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = new Vector2(160f, 60f);
            go.SetActive(true);
            var label = document.rootVisualElement.Q<Label>("percent-text");
            label.text = text;
            label.style.color = color;
            label.style.fontSize = 30;
            entry.label = go;
            entry.text = label;
        }

        private void Remove(int id)
        {
            if (!entries.TryGetValue(id, out var entry)) return;
            if (entry.root != null) Object.Destroy(entry.root);
            if (entry.label != null) Object.Destroy(entry.label);
            if (entry.material != null) Object.Destroy(entry.material);
            entries.Remove(id);
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            scratch.Clear();
            scratch.AddRange(entries.Keys);
            for (int i = 0; i < scratch.Count; i++) Remove(scratch[i]);
            if (root != null) Object.Destroy(root);
        }
    }
}
