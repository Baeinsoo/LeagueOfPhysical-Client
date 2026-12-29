using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 위험도가 한계(300%)에 닿은 탈락의 그림. 한계 직전이면 발밑 뚜껑이 덜컹거리고,
    /// 탈락하면 뚜껑이 열리며 스프링 달린 권투 장갑이 몸을 위로 쳐 날린다.
    /// 탈락은 서버가 정하고 여기선 그리기만 한다. 날아가는 몸은 복제한 그림이라 아무와도 부딪히지 않는다.
    /// </summary>
    public sealed class KnockbackLimitOutView : IStartable, System.IDisposable
    {
        /// <summary>한계까지 이만큼 남으면 발밑 뚜껑이 덜컹거린다.</summary>
        public const int LidMargin = 20;
        //  몸은 탈락 소식과 같은 프레임에 치워질 수 있어 미리 복제해 둔다. 한 번에 이만큼 오르는 공격은 없다.
        private const int StandInMargin = 100;

        public const float OpenSeconds = 0.08f;
        public const float PunchSeconds = 0.12f;
        public const float HoldUntil = 0.5f;
        public const float RetractUntil = 0.72f;
        public const float CloseUntil = 0.9f;
        public const float FlySeconds = 0.9f;
        public const float SpringTop = 2.3f;
        public const float LidRadius = 1.05f;
        private const float FlySpeed = 24f;
        private const float GloveSize = 1.7f;
        private const int Coils = 7;

        private static readonly Color LidColor = KnockbackTheme.Hex(0xFF8A1F);
        //  젖혀졌을 때 보이는 뒷면. 까맣게 두면 구멍이 둘로 보인다.
        private static readonly Color LidBackColor = KnockbackTheme.Hex(0xB4560F);
        private static readonly Color LidMark = KnockbackTheme.Hex(0xFFE36B);
        private static readonly Color DarkColor = KnockbackTheme.Hex(0x1B1530);
        private static readonly Color SpringColor = KnockbackTheme.Hex(0xE8ECF4);

        private sealed class Watched
        {
            public Vector3 position;
            public Quaternion rotation;
            public GameObject lid;
            public GameObject standIn;
        }

        private sealed class Launch
        {
            public GameObject root;
            public Transform hole, hinge, glove;
            public readonly List<Transform> coils = new List<Transform>();
            public GameObject body;
            public Quaternion bodyRotation;
            public float bornAt;
        }

        private readonly ActorRegistry actors;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly KnockbackClientState state;
        private readonly KnockbackConfig config;
        private readonly KnockbackGloveModel gloveModel;
        private readonly IKnockbackSound sound;
        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly Dictionary<string, Watched> watched = new Dictionary<string, Watched>();
        private readonly Dictionary<string, Vector3> baseScales = new Dictionary<string, Vector3>();
        private readonly HashSet<string> launched = new HashSet<string>();
        private readonly List<Launch> launches = new List<Launch>();
        private readonly List<string> gone = new List<string>();
        private GameObject root;
        private KnockbackLateUpdateDriver driver;

        public KnockbackLimitOutView(ActorRegistry actors, GameFramework.World.EntityRegistry entityRegistry, KnockbackClientState state,
                                     KnockbackConfig config, KnockbackGloveModel gloveModel, IKnockbackSound sound)
        {
            this.actors = actors;
            this.entityRegistry = entityRegistry;
            this.state = state;
            this.config = config;
            this.gloveModel = gloveModel;
            this.sound = sound;
        }

        /// <summary>발밑 뚜껑이 덜컹거릴 때인가. 한계가 없는 맵(0)은 늘 false.</summary>
        public static bool ShowsLid(int percent, int limit) => limit > 0 && percent >= limit - LidMargin;

        /// <summary>장갑이 올라온 높이. 빠르게 튀어나와 살짝 출렁이다가 내려간다.</summary>
        public static float SpringHeight(float t)
        {
            if (t <= OpenSeconds || t >= RetractUntil) return 0f;
            float up = t - OpenSeconds;
            if (up < PunchSeconds) return SpringTop * Mathf.Sin(up / PunchSeconds * Mathf.PI * 0.5f);
            if (t < HoldUntil)
            {
                float s = up - PunchSeconds;
                return SpringTop * (1f - 0.22f * Mathf.Exp(-7f * s) * Mathf.Sin(s * 38f));
            }
            return SpringTop * (1f - (t - HoldUntil) / (RetractUntil - HoldUntil));
        }

        /// <summary>뚜껑이 젖혀진 각도(0 닫힘).</summary>
        public static float LidAngle(float t)
        {
            const float open = 115f;
            if (t < OpenSeconds) return open * t / OpenSeconds;
            if (t < RetractUntil) return open;
            return open * Mathf.Clamp01(1f - (t - RetractUntil) / (CloseUntil - RetractUntil));
        }

        public void Start()
        {
            if (config.DangerLimit <= 0) return;
            root = new GameObject("KnockbackLimitOut");
            state.Changed += OnStateChanged;
            driver = KnockbackLateUpdateDriver.Create("KnockbackLimitOutDriver", Place);
        }

        private void Place()
        {
            foreach (var actor in actors.Values)
            {
                var visual = actor.visualGameObject;
                if (visual == null) continue;
                string id = actor.entityId;
                //  맞는 순간엔 번쩍이며 몸이 잠깐 커진다 — 처음 본 크기를 기준으로 적어 둔다.
                if (!baseScales.ContainsKey(id)) baseScales[id] = visual.transform.localScale;
                if (launched.Contains(id)) continue;
                int percent = entityRegistry.Get(id)?.Get<KnockbackBody>()?.DamagePercent ?? 0;
                if (percent < config.DangerLimit - StandInMargin)
                {
                    continue;
                }
                if (!watched.TryGetValue(id, out var w))
                {
                    watched[id] = w = new Watched();
                }
                if (w.standIn == null) w.standIn = StandInOf(visual);
                w.position = visual.transform.position;
                w.rotation = visual.transform.rotation;

                bool lid = ShowsLid(percent, config.DangerLimit) && !state.IsEliminated(id) && state.AliveCount > 1
                    && KnockbackTeamRingView.ShowsRing(w.position.y);
                if (lid && w.lid == null) w.lid = Lid(root.transform, "Lid");
                if (w.lid == null) continue;
                if (w.lid.activeSelf != lid) w.lid.SetActive(lid);
                if (lid) Rattle(w.lid.transform, w.position, Time.time);
            }

            gone.Clear();
            foreach (var id in watched.Keys) if (!actors.Contains(id)) gone.Add(id);
            foreach (var id in gone) Forget(id);

            for (int i = launches.Count - 1; i >= 0; i--)
            {
                if (Animate(launches[i])) continue;
                Object.Destroy(launches[i].root);
                launches.RemoveAt(i);
            }
        }

        //  뚜껑은 땅에 붙어 양쪽이 번갈아 들썩인다.
        private static void Rattle(Transform lid, Vector3 at, float time)
        {
            float tilt = Mathf.Sin(time * 34f) * 5f;
            float roll = Mathf.Sin(time * 27f + 1f) * 4f;
            lid.position = new Vector3(at.x, 0.07f + Mathf.Abs(Mathf.Sin(time * 17f)) * 0.05f, at.z);
            lid.rotation = Quaternion.Euler(tilt, 0f, roll);
        }

        private void OnStateChanged()
        {
            foreach (var id in state.LimitOuts)
            {
                //  지켜보던 몸만 그린다 — 다시 접속해 받은 지난 탈락은 다시 틀지 않는다.
                if (!launched.Add(id) || !watched.TryGetValue(id, out var w)) continue;
                if (actors.TryGet(id, out var actor) && actor.visualGameObject != null)
                {
                    w.position = actor.visualGameObject.transform.position;
                    w.rotation = actor.visualGameObject.transform.rotation;
                    CopyPose(actor.visualGameObject, w.standIn);
                    actor.visualGameObject.SetActive(false);
                }
                if (w.standIn != null && baseScales.TryGetValue(id, out var scale)) w.standIn.transform.localScale = scale;
                launches.Add(Build(w));
                w.standIn = null;
                Forget(id);
                sound.Play(KnockbackSfx.Spring);
            }
        }

        private Launch Build(Watched w)
        {
            var l = new Launch { bornAt = Time.time, root = new GameObject("LimitOutLaunch") };
            l.root.transform.SetParent(root.transform, false);
            l.root.transform.position = new Vector3(w.position.x, 0f, w.position.z);

            l.hole = KnockbackShapes.Prim(PrimitiveType.Cylinder, l.root.transform, new Vector3(0f, 0.03f, 0f),
                new Vector3(LidRadius * 1.9f, 0.005f, LidRadius * 1.9f), shapes.Unlit(DarkColor)).transform;
            //  경첩은 화면 위쪽(+z) 끝 — 열린 뚜껑이 장갑을 가리지 않는다.
            l.hinge = new GameObject("Hinge").transform;
            l.hinge.SetParent(l.root.transform, false);
            l.hinge.localPosition = new Vector3(0f, 0.06f, LidRadius);
            Lid(l.hinge, "Lid").transform.localPosition = new Vector3(0f, 0f, -LidRadius);

            var coil = shapes.Torus(0.17f, 24, 8);
            for (int i = 0; i < Coils; i++)
            {
                l.coils.Add(KnockbackShapes.Piece(coil, l.root.transform, Vector3.zero, Vector3.one * 0.42f, shapes.Lit(SpringColor), name: "Coil").transform);
            }
            if (gloveModel.TryInstantiate(l.root.transform, out var made))
            {
                l.glove = made.transform;
                l.glove.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
                l.glove.localScale = Vector3.one * GloveSize;
            }
            else
            {
                l.glove = KnockbackShapes.Prim(PrimitiveType.Sphere, l.root.transform, Vector3.zero, Vector3.one * GloveSize,
                    shapes.Lit(KnockbackTheme.Hex(0xE8372F))).transform;
            }

            if (w.standIn != null)
            {
                l.body = w.standIn;
                l.body.transform.SetParent(l.root.transform, false);
                l.bodyRotation = w.rotation;
                l.body.transform.SetPositionAndRotation(w.position, w.rotation);
                l.body.SetActive(true);
            }
            Animate(l);
            return l;
        }

        /// <summary>한 프레임 그린다. 다 끝났으면 false.</summary>
        private static bool Animate(Launch l)
        {
            float t = Time.time - l.bornAt;
            if (t >= Mathf.Max(CloseUntil, OpenSeconds + FlySeconds)) return false;

            l.hinge.localRotation = Quaternion.Euler(LidAngle(t), 0f, 0f);
            float h = SpringHeight(t);
            bool outside = h > 0.02f;
            l.glove.gameObject.SetActive(outside);
            l.glove.localPosition = Vector3.up * h;
            for (int i = 0; i < l.coils.Count; i++)
            {
                l.coils[i].gameObject.SetActive(outside);
                l.coils[i].localPosition = Vector3.up * (Mathf.Max(0f, h - GloveSize * 0.35f) * (i + 0.5f) / l.coils.Count);
                l.coils[i].localRotation = Quaternion.Euler(i % 2 == 0 ? 9f : -9f, 0f, 0f);
            }

            if (l.body != null)
            {
                float f = t - OpenSeconds;
                bool visible = f < FlySeconds;
                if (l.body.activeSelf != visible) l.body.SetActive(visible);
                if (visible && f > 0f)
                {
                    l.body.transform.localPosition = new Vector3(0f, FlySpeed * f, 0f);
                    l.body.transform.localRotation = Quaternion.Euler(f * 540f, f * 200f, 0f) * l.bodyRotation;
                }
            }
            return true;
        }

        private GameObject Lid(Transform parent, string name)
        {
            var lid = new GameObject(name);
            lid.transform.SetParent(parent, false);
            float d = LidRadius * 2f;
            KnockbackShapes.Prim(PrimitiveType.Cylinder, lid.transform, Vector3.zero, new Vector3(d, 0.03f, d), shapes.Unlit(DarkColor));
            KnockbackShapes.Prim(PrimitiveType.Cylinder, lid.transform, new Vector3(0f, 0.015f, 0f), new Vector3(d * 0.92f, 0.03f, d * 0.92f), shapes.Unlit(LidColor));
            KnockbackShapes.Prim(PrimitiveType.Cylinder, lid.transform, new Vector3(0f, -0.015f, 0f), new Vector3(d * 0.92f, 0.03f, d * 0.92f), shapes.Unlit(LidBackColor));
            KnockbackShapes.Piece(shapes.FlatRing(0.82f), lid.transform, new Vector3(0f, 0.05f, 0f), Vector3.one * (LidRadius * 0.72f), shapes.Unlit(LidMark));
            return lid;
        }

        //  화면에 그리는 것만 남긴 복제. 꺼진 채로 만들어 스크립트가 한 번도 돌지 않게 하고, 옷·얼굴 색 블록은 복제가 안 되니 옮겨 준다.
        private GameObject StandInOf(GameObject visual)
        {
            var holder = new GameObject("StandInHolder");
            holder.SetActive(false);
            var copy = Object.Instantiate(visual, holder.transform, false);
            copy.name = "LimitOutBody";
            copy.SetActive(false);

            var from = visual.GetComponentsInChildren<Renderer>(true);
            var to = copy.GetComponentsInChildren<Renderer>(true);
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < from.Length && i < to.Length; i++)
            {
                if (!from[i].HasPropertyBlock()) continue;
                from[i].GetPropertyBlock(block);
                to[i].SetPropertyBlock(block);
            }
            foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true)) script.enabled = false;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            copy.transform.SetParent(root.transform, false);
            Object.Destroy(holder);
            return copy;
        }

        //  복제는 200%를 넘을 때 떠 둔 것이라, 날아가기 직전의 자세로 맞춘다.
        private static void CopyPose(GameObject from, GameObject to)
        {
            if (to == null) return;
            var a = from.GetComponentsInChildren<Transform>(true);
            var b = to.GetComponentsInChildren<Transform>(true);
            if (a.Length != b.Length) return;   // 그사이 붙거나 떨어진 것이 있으면 짝이 안 맞는다
            for (int i = 1; i < a.Length; i++)
            {
                if (a[i].name != b[i].name) return;
                b[i].localPosition = a[i].localPosition;
                b[i].localRotation = a[i].localRotation;
                b[i].localScale = a[i].localScale;
            }
        }

        private void Forget(string id)
        {
            if (!watched.TryGetValue(id, out var w)) return;
            if (w.lid != null) Object.Destroy(w.lid);
            if (w.standIn != null) Object.Destroy(w.standIn);
            watched.Remove(id);
        }

        public void Dispose()
        {
            state.Changed -= OnStateChanged;
            if (driver != null) Object.Destroy(driver.gameObject);
            if (root != null) Object.Destroy(root);
            watched.Clear();
            launches.Clear();
            shapes.Dispose();
        }
    }
}
