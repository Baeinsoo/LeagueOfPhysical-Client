using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 바닥에 떨어진 아이템 그림. 서버 상태의 아이템 목록만으로 그린다 — 종류의 3D 모델(<see cref="KnockbackItemModels"/>)이
    /// 떠다니며 돌고 발밑에 종류 색 고리가 깔리며,
    /// 머리 위에 기능 이름이 뜬다. 사라지기 3초 전부터 깜박인다. 주운 아이템은 주운 몸으로 빨려 들며 사라진다.
    /// </summary>
    public class KnockbackItemView : IStartable, System.IDisposable
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/KnockbackDamageLabel";
        // 위에서 비스듬히 보는 카메라 쪽으로 눕힌다 — 세운 납작한 모양(조준경·화살표)이 옆으로 납작해 보이지 않게.
        private const float TiltTowardCamera = 40f;
        private const float SwayDegrees = 30f;
        private const float GroundRingRadius = 0.55f;
        private const float HoverHeight = 0.9f;
        private const float HoverAmplitude = 0.12f;
        private const float HoverSpeed = 2.5f;
        private const float SwaySpeed = 1.6f;
        private const float LabelHeight = 2.3f;
        private const float LabelScreenFactor = 0.05f;
        private const float PullSeconds = 0.22f;
        private const float PullTargetHeight = 1f;
        //  목록에서 빠진 아이템이 "누가 주웠다" 사건을 기다리는 시간 — 넘으면 그냥 사라진다(시간이 다 됨).
        private const float WaitForPickupSeconds = 0.3f;

        private sealed class Entry
        {
            public GameObject root;
            public Transform model;
            public GameObject label;
            public Label text;
            public KnockbackItemKind kind;
            public float pullStarted = -1f;
            public string pulledBy;
            public Vector3 pullFrom;
            public float goneSince = -1f;
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackClientState state;
        private readonly KnockbackItemModelLibrary library;
        private readonly KnockbackFxSource fxSource;
        private readonly ActorRegistry actors;

        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        private readonly HashSet<int> seen = new HashSet<int>();
        private readonly HashSet<int> listed = new HashSet<int>();
        private readonly KnockbackPickedItems picked = new KnockbackPickedItems();
        private readonly List<int> scratch = new List<int>();
        private GameObject root;
        private PanelSettings panelSettings;
        private VisualTreeAsset uxml;
        private Camera camera;
        private KnockbackLateUpdateDriver driver;

        public KnockbackItemView(GameFramework.Runner.IRunner runner, KnockbackClientState state, KnockbackItemModelLibrary library,
                                 KnockbackFxSource fxSource, ActorRegistry actors)
        {
            this.runner = runner;
            this.state = state;
            this.library = library;
            this.fxSource = fxSource;
            this.actors = actors;
        }

        public void Start()
        {
            root = new GameObject("KnockbackItems");
            driver = KnockbackLateUpdateDriver.Create("KnockbackItemViewDriver", Place);
            fxSource.Fx += OnFx;
        }

        private void OnFx(KnockbackFx fx)
        {
            if (fx.Kind != KnockbackFxKind.ItemPicked && fx.Kind != KnockbackFxKind.ItemToGauge) return;
            if (!entries.TryGetValue(fx.ItemId, out var entry) || entry.pullStarted >= 0f) return;
            StartPull(fx.ItemId, entry, fx.ActorId);
        }

        private void StartPull(int id, Entry entry, string actorId)
        {
            entry.pullStarted = Time.unscaledTime;
            entry.pulledBy = actorId;
            entry.pullFrom = entry.model.position;
            picked.MarkPicked(id);
            entry.root.SetActive(true);
            //  날아가는 것은 아이템뿐 — 발밑 고리는 그 자리에서 바로 지운다.
            var ring = entry.root.transform.Find("GroundRing");
            if (ring != null) ring.gameObject.SetActive(false);
            //  이름표는 바로 지운다 — 날아가는 것은 아이템뿐.
            if (entry.label != null) Object.Destroy(entry.label);
            entry.label = null;
        }

        //  빨려 드는 중이면 그리고 true. 다 빨려 들었으면 지운다.
        private bool Pull(int id, Entry entry)
        {
            if (entry.pullStarted < 0f) return false;
            float t = (Time.unscaledTime - entry.pullStarted) / PullSeconds;
            var body = actors.Get(entry.pulledBy)?.visualGameObject;
            if (t >= 1f || body == null)
            {
                Remove(id);
                return true;
            }
            var (position, scale) = KnockbackItemDisplay.PullPose(entry.pullFrom, body.transform.position + Vector3.up * PullTargetHeight, t);
            entry.model.position = position;
            entry.model.localScale = Vector3.one * scale;
            return true;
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
            listed.Clear();
            var items = state.Items;
            for (int i = 0; i < items.Count; i++) listed.Add(items[i].Id);
            picked.Forget(listed);
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (!picked.ShouldDraw(item.Id) && !entries.ContainsKey(item.Id)) continue;
                if (!KnockbackItemDisplay.IsOnFloor(renderTick, item.DropTick, item.ExpireTick))
                {
                    continue;
                }
                seen.Add(item.Id);
                if (entries.TryGetValue(item.Id, out var pulling) && pulling.pullStarted >= 0f) continue;
                if (!entries.TryGetValue(item.Id, out var entry) || entry.kind != item.Kind)
                {
                    if (entry != null) Remove(item.Id);
                    entry = Create(item);
                    entries[item.Id] = entry;
                }
                entry.goneSince = -1f;

                bool on = KnockbackItemDisplay.BlinkOn(renderTick, item.ExpireTick, (float)interval);
                entry.root.SetActive(on);
                ShowLabel(entry, on);
                if (!on) continue;

                float hover = HoverHeight + HoverAmplitude * Mathf.Sin(Time.unscaledTime * HoverSpeed + item.Id);
                entry.root.transform.position = new Vector3(item.Position.x, 0f, item.Position.y);
                entry.model.localPosition = new Vector3(0f, hover, 0f);
                //  한 바퀴 돌면 납작한 모양이 반은 옆면만 보인다 — 앞을 보며 좌우로만 흔든다.
                float sway = SwayDegrees * Mathf.Sin(Time.unscaledTime * SwaySpeed + item.Id);
                entry.model.localRotation = Quaternion.Euler(TiltTowardCamera, 0f, 0f) * Quaternion.Euler(0f, sway, 0f);
                //  불러오기가 늦게 끝났으면 이제 붙인다.
                KnockbackItemModels.TryAttach(entry.model, item.Kind, library);

                if (entry.label != null && camera != null)
                {
                    var pos = new Vector3(item.Position.x, LabelHeight, item.Position.y);
                    entry.label.transform.SetPositionAndRotation(pos, camera.transform.rotation);
                    entry.label.transform.localScale = Vector3.one * (Vector3.Distance(pos, camera.transform.position) * LabelScreenFactor);
                }
            }

            //  목록에서 빠진 것: 빨려 드는 중이면 계속, 아니면 "누가 주웠다"를 잠깐 기다렸다가(사건이 스냅샷보다 늦을 수 있다) 사라진다.
            scratch.Clear();
            scratch.AddRange(entries.Keys);
            for (int i = 0; i < scratch.Count; i++)
            {
                int id = scratch[i];
                var entry = entries[id];
                if (Pull(id, entry) || seen.Contains(id)) continue;
                if (entry.goneSince < 0f)
                {
                    entry.goneSince = Time.unscaledTime;
                    entry.root.SetActive(false);
                    ShowLabel(entry, false);
                }
                else if (Time.unscaledTime - entry.goneSince >= WaitForPickupSeconds)
                {
                    Remove(id);
                }
            }
        }

        private Entry Create(KnockbackItemInfo item)
        {
            var color = KnockbackItemDisplay.ColorOf(item.Kind);
            var go = new GameObject($"Item_{item.Id}");
            go.transform.SetParent(root.transform, false);
            var model = KnockbackItemModels.Build(item.Kind, library, go.transform);
            // 발밑 종류 색 고리 — 멀리서도 아이템 자리와 종류 색이 보이게.
            KnockbackShapes.Piece(shapes.FlatRing(0.75f), go.transform, new Vector3(0f, 0.03f, 0f),
                                  Vector3.one * GroundRingRadius, shapes.Unlit(color), null, "GroundRing");

            var entry = new Entry
            {
                root = go, model = model.transform, kind = item.Kind,
            };
            CreateLabel(entry, KnockbackItemDisplay.NameOf(item.Kind), color);
            return entry;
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
            entry.label = go;
            WriteLabel(entry, text, color);
        }

        //  UIDocument는 껐다 켤 때마다 글자를 새로 만든다 — 깜박여 다시 켜질 때 이름을 다시 쓴다.
        private static void ShowLabel(Entry entry, bool on)
        {
            if (entry.label == null || entry.label.activeSelf == on) return;
            entry.label.SetActive(on);
            if (on) WriteLabel(entry, KnockbackItemDisplay.NameOf(entry.kind), KnockbackItemDisplay.ColorOf(entry.kind));
        }

        private static void WriteLabel(Entry entry, string text, Color color)
        {
            var label = entry.label.GetComponent<UIDocument>().rootVisualElement.Q<Label>("percent-text");
            label.text = text;
            label.style.color = color;
            label.style.fontSize = 30;
            entry.text = label;
        }

        private void Remove(int id)
        {
            if (!entries.TryGetValue(id, out var entry)) return;
            if (entry.root != null) Object.Destroy(entry.root);
            if (entry.label != null) Object.Destroy(entry.label);
            entries.Remove(id);
        }

        public void Dispose()
        {
            fxSource.Fx -= OnFx;
            if (driver != null) Object.Destroy(driver.gameObject);
            scratch.Clear();
            scratch.AddRange(entries.Keys);
            for (int i = 0; i < scratch.Count; i++) Remove(scratch[i]);
            if (root != null) Object.Destroy(root);
            shapes.Dispose();
        }
    }
}
