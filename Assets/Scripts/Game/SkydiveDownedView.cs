using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 쓰러진 몸(<see cref="SkydiveDowned"/>)의 만화 장면 — 땅은 인간 전병, 문은 인간 영수증, 레이저는 인간 숯덩이. 끝은 흰 뭉게 연기.
    /// 시간표는 <see cref="SkydiveDownedLook"/>에 있고, 여기서는 그 값을 몸·효과·소리·카메라에 옮긴다.
    /// 뿌리는 보간기가 덮고 이름표·HUD가 읽으므로 Model만 건드린다 — 그것도 직접 쓰지 않고 <see cref="PostureTiltView"/>에
    /// 위치·회전·크기 세 값만 넘긴다(Model 자세를 쓰는 곳은 그 뷰 하나라 실행 순서를 다툴 일이 없다).
    /// 효과는 Model 밖(몸 뿌리 자식)에 둔다 — Model 밑에 두면 몸과 같이 납작해진다.
    /// </summary>
    public sealed class SkydiveDownedView : ILateTickable, System.IDisposable
    {
        private const float HearingRange = 14f;
        /// <summary>처음 본 몸이 이만큼 지난 소리는 건너뛴다 — 늦게 합류하면 이미 지난 쾅을 다시 듣지 않게.</summary>
        private const float LateCueSlack = 0.1f;
        /// <summary>머리 지름(m) — 효과 크기의 기준.</summary>
        private const float Head = 0.9f;
        private const float BodyHeight = 1.8f;
        private static readonly string[] TintProps = { "_TopColor", "_SleeveColor", "_BottomColor", "_ShoeColor", "_SkinColor", "_HairColor" };

        //  고정된 흩어짐 — 매번 같은 모양이라 모든 화면이 같은 장면을 본다.
        private static readonly float[] Jitter = { 0.37f, -0.81f, 0.12f, 0.93f, -0.45f, 0.66f, -0.18f, -0.72f, 0.54f, -0.29f, 0.85f, -0.6f, 0.05f, 0.41f };

        private sealed class Body
        {
            public GameObject Visual;
            public Transform Model;
            public PostureTiltView Tilt;
            public SkydiveRespawnCause Cause;
            public bool Applied;
            public long StartTick = -1;
            public int NextCue;
            public float PaperYaw;
            public float PaperLift;
            public bool Shaking;
            public Color? Tint;
            public Renderer[] Renderers;
            public MaterialPropertyBlock[] Saved;
            public GameObject Fx;
            public readonly List<Transform> Lines = new List<Transform>();
            public readonly List<Transform> Dust = new List<Transform>();
            public readonly List<Transform> Smoke = new List<Transform>();
            public readonly List<LineRenderer> Bolts = new List<LineRenderer>();
            public Transform Paper;
            public bool HatTried;
            public Transform FlyingHat;
            public Vector3 HatStart;
            public Quaternion HatStartRotation;
            public readonly List<Renderer> HiddenHat = new List<Renderer>();
            public Transform Poof;
            public readonly List<Transform> PoofCore = new List<Transform>();
            public readonly List<Transform> PoofOuter = new List<Transform>();
            public readonly List<Transform> PoofCrumbs = new List<Transform>();
        }

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly IFlappyAudio audio;
        private readonly IGameDataStore gameDataStore;
        private readonly DoorField doors;
        private readonly Dictionary<string, Body> bodies = new Dictionary<string, Body>();
        private readonly List<string> gone = new List<string>();
        private Material lineMat, boltMat;
        private Material[] dustMats, smokeMats, poofMats;

        //  시험 이음매 — 실제로는 카메라 흔들림 칸에 쓴다.
        internal System.Action<Vector3> applyShake;

        public SkydiveDownedView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry,
                                 GameFramework.Runner.IRunner runner, IFlappyAudio audio, IGameDataStore gameDataStore,
                                 DoorField doors, CameraController cameraController)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.runner = runner;
            this.audio = audio;
            this.gameDataStore = gameDataStore;
            this.doors = doors;
            applyShake = v =>
            {
                if (cameraController != null)
                {
                    cameraController.ShakeOffset = v;
                }
            };
        }

        public void LateTick()
        {
            var updater = runner?.tickUpdater;
            if (updater == null || updater.interval <= 0d)
            {
                return;
            }
            Tick((float)((updater.elapsedTime - updater.interval) / updater.interval), Time.time);
        }

        internal void Tick(float renderTick, float now)
        {
            gone.Clear();
            foreach (var pair in bodies)
            {
                if (entityRegistry.Contains(pair.Key) == false)
                {
                    gone.Add(pair.Key);
                }
            }
            foreach (var id in gone)
            {
                Forget(bodies[id]);
                bodies.Remove(id);
            }

            foreach (var entity in entityRegistry.All)
            {
                var downed = entity.Get<SkydiveDowned>();
                bodies.TryGetValue(entity.Id, out var body);
                if (downed == null && (body == null || body.Applied == false))
                {
                    continue;
                }
                if (actorRegistry.TryGet(entity.Id, out var actor) == false || actor == null)
                {
                    continue;
                }
                var visual = actor.visualGameObject;
                if (visual == null || ChibiDresser.IsChibi(visual) == false)
                {
                    continue;
                }
                var model = visual.transform.Find(ChibiRig.ModelChildName);
                if (model == null)
                {
                    continue;
                }

                actor.TryGetComponent<PostureTiltView>(out var tilt);
                if (body == null || body.Visual != visual || body.Model != model || body.Tilt != tilt)
                {
                    if (body != null) Forget(body);
                    body = Capture(visual, model, tilt);
                    bodies[entity.Id] = body;
                }

                if (downed == null)
                {
                    Release(body);
                    continue;
                }
                Show(entity, downed, body, renderTick, now);
            }
        }

        private static Body Capture(GameObject visual, Transform model, PostureTiltView tilt)
        {
            return new Body { Visual = visual, Model = model, Tilt = tilt, Renderers = model.GetComponentsInChildren<Renderer>(true) };
        }

        private void Show(GameFramework.World.Entity entity, SkydiveDowned downed, Body b, float renderTick, float now)
        {
            float t = SkydiveDownedLook.Progress(renderTick, downed.StartTick, downed.EndTick);

            if (b.Applied && b.Cause != downed.Cause)
            {
                ApplyTint(b, null);
                DestroyFx(b);
            }
            if (b.StartTick != downed.StartTick)
            {
                b.StartTick = downed.StartTick;
                var cues = SkydiveDownedLook.Cues(downed.Cause);
                b.NextCue = 0;
                while (b.NextCue < cues.Length && cues[b.NextCue].At < t - LateCueSlack)
                {
                    b.NextCue++;
                }
                if (downed.Cause == SkydiveRespawnCause.Door)
                {
                    AimPaper(entity, b);
                }
            }
            b.Cause = downed.Cause;
            b.Applied = true;

            var schedule = SkydiveDownedLook.Cues(downed.Cause);
            while (b.NextCue < schedule.Length && schedule[b.NextCue].At <= t)
            {
                if (Audible(entity))
                {
                    audio.Play(schedule[b.NextCue].Sfx);
                }
                b.NextCue++;
            }

            if (b.Tilt != null)
            {
                var pose = SkydiveDownedLook.ModelPose(downed.Cause, t, b.PaperYaw, b.PaperLift);
                b.Tilt.DownedOffset = pose.Offset;
                b.Tilt.DownedRotation = pose.Rotation;
                b.Tilt.DownedScale = pose.Scale;
            }

            bool hidden = SkydiveDownedLook.Hidden(t);
            ApplyTint(b, downed.Cause == SkydiveRespawnCause.Laser && hidden == false ? SkydiveDownedLook.LaserTint(t) : (Color?)null);

            if (IsMine(entity))
            {
                b.Shaking = true;
                applyShake?.Invoke(SkydiveDownedLook.CameraKick(downed.Cause, t));
            }

            UpdateFx(b, downed.Cause, t, now);
        }

        private bool IsMine(GameFramework.World.Entity entity)
        {
            string mine = gameDataStore?.userEntityId;
            return string.IsNullOrEmpty(mine) == false && mine == entity.Id;
        }

        //  문짝이 닫히는 축을 몸 뿌리 공간 각도로 — 몸이 어느 쪽을 보든 문 방향으로 얇아지게.
        //  누울 때는 문짝 윗면 위로 — 문 아래에 누우면 위에서 보는 카메라에 안 보인다.
        private void AimPaper(GameFramework.World.Entity entity, Body b)
        {
            b.PaperYaw = 0f;
            b.PaperLift = 0f;
            var feet = entity.Get<GameFramework.World.Transform>()?.Position;
            if (doors == null || feet == null)
            {
                return;
            }
            Door nearest = default;
            float best = float.MaxValue;
            foreach (var volume in doors.All)
            {
                if (volume == null) continue;
                var door = volume.ToDoor();
                float dx = door.Center.X - feet.Value.X;
                float dz = door.Center.Z - feet.Value.Z;
                float d = dx * dx + dz * dz;
                if (d < best)
                {
                    best = d;
                    nearest = door;
                }
            }
            if (best == float.MaxValue)
            {
                return;
            }
            var axis = new Vector3(Mathf.Cos(nearest.AxisAngle), 0f, Mathf.Sin(nearest.AxisAngle));
            var local = Quaternion.Inverse(b.Visual.transform.rotation) * axis;
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            //  축은 방향이 없다(앞뒤 같음) — 덜 도는 쪽으로.
            if (yaw > 90f) yaw -= 180f;
            if (yaw < -90f) yaw += 180f;
            b.PaperYaw = yaw;
            b.PaperLift = Mathf.Max(0f, nearest.Center.Y + nearest.Thickness * 0.5f + 0.02f - feet.Value.Y);
        }

        private bool Audible(GameFramework.World.Entity entity)
        {
            string mine = gameDataStore?.userEntityId;
            if (string.IsNullOrEmpty(mine) || mine == entity.Id)
            {
                return true;
            }
            var me = entityRegistry.Get(mine)?.Get<GameFramework.World.Transform>();
            var other = entity.Get<GameFramework.World.Transform>();
            if (me == null || other == null)
            {
                return true;
            }
            return (me.Position - other.Position).Length() <= HearingRange;
        }

        private void Release(Body b)
        {
            ResetPose(b);
            b.Applied = false;
            b.StartTick = -1;
            b.NextCue = 0;
            ApplyTint(b, null);
            DestroyFx(b);
            StopShake(b);
        }

        private void StopShake(Body b)
        {
            if (b.Shaking)
            {
                b.Shaking = false;
                applyShake?.Invoke(Vector3.zero);
            }
        }

        private static void ResetPose(Body b)
        {
            if (b.Tilt != null)
            {
                b.Tilt.DownedOffset = Vector3.zero;
                b.Tilt.DownedRotation = Quaternion.identity;
                b.Tilt.DownedScale = Vector3.one;
            }
        }

        //  옷·피부·머리 여섯 색 칸을 한 색으로 덮는다(null이면 되돌린다).
        private static void ApplyTint(Body b, Color? tint)
        {
            if (b.Tint == tint)
            {
                return;
            }
            var block = new MaterialPropertyBlock();
            if (tint.HasValue)
            {
                bool first = b.Tint.HasValue == false;
                if (first)
                {
                    b.Saved = new MaterialPropertyBlock[b.Renderers.Length];
                }
                b.Tint = tint;
                for (int i = 0; i < b.Renderers.Length; i++)
                {
                    var r = b.Renderers[i] as SkinnedMeshRenderer;
                    if (r == null) continue;
                    if (first)
                    {
                        b.Saved[i] = new MaterialPropertyBlock();
                        r.GetPropertyBlock(b.Saved[i]);
                    }
                    r.GetPropertyBlock(block);
                    foreach (var prop in TintProps) block.SetColor(prop, tint.Value);
                    r.SetPropertyBlock(block);
                }
                return;
            }
            b.Tint = null;
            if (b.Saved == null)
            {
                return;
            }
            //  블록째 되돌리면 그사이 다른 곳(얼굴 칸 등)이 쓴 값이 지워진다 — 여섯 색 칸만 되돌린다.
            //  원래 블록에 없던 칸은 지울 방법이 없으니 재질의 기본 색을 써서(블록이 없을 때 보이는 색과 같다) 덮인 색이 남지 않게 한다.
            for (int i = 0; i < b.Renderers.Length; i++)
            {
                var r = b.Renderers[i] as SkinnedMeshRenderer;
                if (r == null || b.Saved[i] == null) continue;
                r.GetPropertyBlock(block);
                var material = r.sharedMaterial;
                foreach (var prop in TintProps)
                {
                    if (b.Saved[i].HasColor(prop)) block.SetColor(prop, b.Saved[i].GetColor(prop));
                    else if (material != null && material.HasProperty(prop)) block.SetColor(prop, material.GetColor(prop));
                }
                r.SetPropertyBlock(block);
            }
            b.Saved = null;
        }

        // ---------------- 효과 ----------------

        private void EnsureMaterials()
        {
            if (lineMat != null) return;
            lineMat = CardRushDraw.Opaque("Downed_Line", new Color(1f, 0.957f, 0.776f));
            dustMats = new[]
            {
                CardRushDraw.Opaque("Downed_Dust0", new Color(0.945f, 0.875f, 0.757f)),
                CardRushDraw.Opaque("Downed_Dust1", new Color(1f, 0.945f, 0.847f)),
                CardRushDraw.Opaque("Downed_Dust2", new Color(0.847f, 0.773f, 0.659f)),
            };
            smokeMats = new[]
            {
                CardRushDraw.Opaque("Downed_Smoke0", new Color(0.506f, 0.471f, 0.529f)),
                CardRushDraw.Opaque("Downed_Smoke1", new Color(0.773f, 0.733f, 0.765f)),
            };
            poofMats = new[]
            {
                CardRushDraw.Opaque("Downed_Poof0", new Color(1f, 0.992f, 0.953f)),
                CardRushDraw.Opaque("Downed_Poof1", new Color(0.933f, 0.914f, 0.890f)),
                CardRushDraw.Opaque("Downed_Poof2", new Color(0.796f, 0.773f, 0.816f)),
            };
            //  전기는 빛이라 명암 없이 — 선 색을 그대로 쓰는 재질.
            boltMat = new Material(Shader.Find("Sprites/Default")) { name = "Downed_Bolt", hideFlags = HideFlags.DontSave };
        }

        private void Build(Body b, SkydiveRespawnCause cause)
        {
            b.Fx = CardRushDraw.Node("DownedFx", b.Visual.transform);
            var root = b.Fx.transform;
            switch (cause)
            {
                case SkydiveRespawnCause.Landing:
                    for (int i = 0; i < 8; i++)
                    {
                        b.Lines.Add(CardRushDraw.Primitive(PrimitiveType.Cube, "ImpactLine", root, lineMat).transform);
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        b.Dust.Add(CardRushDraw.Primitive(PrimitiveType.Sphere, "Dust", root, dustMats[i % dustMats.Length]).transform);
                    }
                    break;
                case SkydiveRespawnCause.Door:
                    b.Paper = CardRushDraw.Node("Paper", root).transform;
                    b.Paper.localRotation = Quaternion.Euler(0f, b.PaperYaw, 0f);
                    for (int i = 0; i < 6; i++)
                    {
                        b.Lines.Add(CardRushDraw.Primitive(PrimitiveType.Cube, "SqueezeLine", b.Paper, lineMat).transform);
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        b.Dust.Add(CardRushDraw.Primitive(PrimitiveType.Sphere, "Dust", b.Paper, dustMats[i % dustMats.Length]).transform);
                    }
                    break;
                case SkydiveRespawnCause.Laser:
                    for (int i = 0; i < 4; i++)
                    {
                        var go = CardRushDraw.Node("Bolt", root);
                        var line = go.AddComponent<LineRenderer>();
                        line.useWorldSpace = false;
                        line.sharedMaterial = boltMat;
                        line.positionCount = 5;
                        line.widthMultiplier = 0.075f * Head;
                        line.startColor = Color.white;
                        line.endColor = new Color(0.451f, 0.875f, 1f);
                        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        b.Bolts.Add(line);
                    }
                    for (int i = 0; i < 6; i++)
                    {
                        b.Smoke.Add(CardRushDraw.Primitive(PrimitiveType.Sphere, "Smoke", root, smokeMats[i < 3 ? 0 : 1]).transform);
                    }
                    break;
            }

            b.Poof = CardRushDraw.Node("Poof", root).transform;
            for (int i = 0; i < 3; i++) b.PoofCore.Add(CardRushDraw.Primitive(PrimitiveType.Sphere, "Core", b.Poof, poofMats[0]).transform);
            for (int i = 0; i < 7; i++) b.PoofOuter.Add(CardRushDraw.Primitive(PrimitiveType.Sphere, "Outer", b.Poof, poofMats[i % 2]).transform);
            for (int i = 0; i < 4; i++) b.PoofCrumbs.Add(CardRushDraw.Primitive(PrimitiveType.Sphere, "Crumb", b.Poof, poofMats[i % 3]).transform);
        }

        private void UpdateFx(Body b, SkydiveRespawnCause cause, float t, float now)
        {
            EnsureMaterials();
            if (b.Fx == null)
            {
                Build(b, cause);
            }
            if (b.HatTried == false)
            {
                b.HatTried = true;
                TakeOffHat(b);
            }
            bool over = t >= 1f;
            b.Fx.SetActive(over == false);
            if (over)
            {
                return;
            }

            switch (cause)
            {
                case SkydiveRespawnCause.Landing:
                    LandingLines(b, t);
                    LandingDust(b, t);
                    break;
                case SkydiveRespawnCause.Door:
                    DoorLines(b, t);
                    DoorDust(b, t);
                    break;
                case SkydiveRespawnCause.Laser:
                    Bolts(b, t);
                    LaserSmoke(b, t, now);
                    break;
            }
            Poof(b, cause, t);
            FlyHat(b, t);
        }

        //  머리 위 모자는 납작하게 펴지면 몸을 덮는 큰 판이 된다 — 쾅에 벗겨 따로 날린다.
        private static void TakeOffHat(Body b)
        {
            var hat = FindDeep(b.Model, ChibiLookApplier.HatChildName);
            if (hat == null || hat.gameObject.activeInHierarchy == false)
            {
                return;
            }
            var copy = Object.Instantiate(hat.gameObject, b.Fx.transform, true);
            copy.name = "FlyingHat";
            b.FlyingHat = copy.transform;
            b.HatStart = b.FlyingHat.localPosition;
            b.HatStartRotation = b.FlyingHat.localRotation;
            foreach (var r in hat.GetComponentsInChildren<Renderer>())
            {
                if (r.enabled == false) continue;
                r.enabled = false;
                b.HiddenHat.Add(r);
            }
        }

        private static void FlyHat(Body b, float t)
        {
            if (b.FlyingHat == null)
            {
                return;
            }
            b.FlyingHat.gameObject.SetActive(SkydiveDownedLook.Hidden(t) == false);
            var offset = SkydiveDownedLook.HatOffset(t, b.HatStart.y, out float spin);
            b.FlyingHat.localPosition = b.HatStart + offset;
            b.FlyingHat.localRotation = Quaternion.Euler(0f, 0f, -spin) * b.HatStartRotation;
        }

        private static void PutHatBack(Body b)
        {
            foreach (var r in b.HiddenHat)
            {
                if (r != null) r.enabled = true;
            }
            b.HiddenHat.Clear();
            b.HatTried = false;
            b.FlyingHat = null;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name) return child;
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        //  땅: 크림색 충격선 8개가 바깥으로 튀며 짧아진다(첫 0.12).
        private static void LandingLines(Body b, float t)
        {
            float k = t / 0.12f;
            for (int i = 0; i < b.Lines.Count; i++)
            {
                var line = b.Lines[i];
                bool on = k < 1f;
                line.gameObject.SetActive(on);
                if (on == false) continue;
                float angle = i * 45f + Jitter[i] * 12f;
                float length = Head * Mathf.Lerp(0.25f, 0.65f, (Jitter[i + 3] + 1f) * 0.5f) * (1f - k);
                float inner = Head * (0.6f + 0.7f * Ease(k));
                var dir = Quaternion.Euler(0f, angle, 0f);
                line.localRotation = dir;
                line.localPosition = dir * new Vector3(0f, 0.03f, inner + length * 0.5f);
                line.localScale = new Vector3(Head * Mathf.Lerp(0.085f, 0.035f, k), 0.02f, Mathf.Max(0.001f, length));
            }
        }

        //  땅: 먼지 덩어리가 빠르게 퍼졌다가 줄며 걷힌다 — 가운데는 비워 납작한 몸이 보이게.
        private static void LandingDust(Body b, float t)
        {
            float k = t / 0.28f;
            for (int i = 0; i < b.Dust.Count; i++)
            {
                var dust = b.Dust[i];
                bool on = k < 1f;
                dust.gameObject.SetActive(on);
                if (on == false) continue;
                float angle = i * 45f + 22f + Jitter[i + 2] * 15f;
                float radius = Head * Mathf.Lerp(0.45f, 1.65f, 1f - Mathf.Pow(1f - k, 4f));
                float size = Head * Mathf.Lerp(0.18f, 0.4f, (Jitter[i + 5] + 1f) * 0.5f) * (k < 0.3f ? k / 0.3f : 1f - (k - 0.3f) / 0.7f);
                dust.localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0.2f * Head * Mathf.Sin(k * Mathf.PI), radius);
                dust.localScale = Vector3.one * Mathf.Max(0.001f, size);
            }
        }

        //  문: 눌리는 순간 문이 닫히는 축 양옆으로 짧은 선 셋씩.
        private static void DoorLines(Body b, float t)
        {
            float k = t / 0.09f;
            for (int i = 0; i < b.Lines.Count; i++)
            {
                var line = b.Lines[i];
                bool on = k < 1f;
                line.gameObject.SetActive(on);
                if (on == false) continue;
                float side = i < 3 ? 1f : -1f;
                int j = i % 3;
                float length = Head * Mathf.Lerp(0.25f, 0.45f, (Jitter[i] + 1f) * 0.5f) * (1f - k);
                float x = (j - 1) * 0.35f;
                float y = 0.7f + j * 0.35f;
                float z = side * (0.25f + Head * 0.6f * Ease(k) + length * 0.5f);
                line.localPosition = new Vector3(x, y, z);
                line.localRotation = Quaternion.Euler(0f, Jitter[i + 4] * 15f * side, 0f);
                line.localScale = new Vector3(0.04f, 0.04f, Mathf.Max(0.001f, length));
            }
        }

        //  문: 종이가 바닥에 닿을 때 작은 먼지 셋 — 큰 먼지면 종이의 가벼움이 사라진다.
        private static void DoorDust(Body b, float t)
        {
            float k = (t - 0.54f) / 0.18f;
            for (int i = 0; i < b.Dust.Count; i++)
            {
                var dust = b.Dust[i];
                bool on = k >= 0f && k < 1f;
                dust.gameObject.SetActive(on);
                if (on == false) continue;
                float along = -BodyHeight * (0.3f + 0.3f * i);
                float side = (i - 1) * 0.6f + Jitter[i] * 0.1f;
                dust.localPosition = new Vector3(side * (1f + k * 0.4f), b.PaperLift + 0.08f + 0.1f * k, along);
                dust.localScale = Vector3.one * (Head * 0.22f * Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI));
            }
        }

        //  레이저: 몸 둘레에 지그재그 전기(첫 0.16) — 위에서 보이게 가로로 뻗는다. 0.035마다 모양이 바뀐다.
        private static void Bolts(Body b, float t)
        {
            bool on = t < 0.16f;
            int frame = Mathf.FloorToInt(t / 0.035f);
            for (int i = 0; i < b.Bolts.Count; i++)
            {
                var line = b.Bolts[i];
                line.gameObject.SetActive(on);
                if (on == false) continue;
                float angle = i * 90f + 40f * Jitter[(i + frame) % Jitter.Length];
                float height = 0.35f + i * 0.45f;
                float length = Head * Mathf.Lerp(0.35f, 0.75f, (Jitter[(i * 3 + frame) % Jitter.Length] + 1f) * 0.5f);
                var dir = Quaternion.Euler(0f, angle, 0f);
                for (int p = 0; p < 5; p++)
                {
                    float along = 0.3f + length * p / 4f;
                    float zig = (p % 2 == 0 ? 1f : -1f) * 0.08f * (p == 0 ? 0f : 1f) * (1f + Jitter[(p + i + frame) % Jitter.Length] * 0.5f);
                    line.SetPosition(p, dir * new Vector3(zig, height + 0.05f * Jitter[(p * 2 + frame) % Jitter.Length], along));
                }
            }
        }

        //  레이저: 한참 뒤 머리 옆에서 가느다란 S자 연기 한 줄(0.40~0.66).
        private static void LaserSmoke(Body b, float t, float now)
        {
            float k = (t - 0.4f) / 0.26f;
            for (int i = 0; i < b.Smoke.Count; i++)
            {
                var puff = b.Smoke[i];
                float born = i / (float)b.Smoke.Count * 0.5f;
                float life = (k - born) / 0.5f;
                bool on = k >= 0f && k < 1f && life >= 0f && life < 1f;
                puff.gameObject.SetActive(on);
                if (on == false) continue;
                float rise = life * 0.65f * BodyHeight;
                float sway = Mathf.Sin(life * Mathf.PI * 2f + now * 0.5f) * 0.3f * Head;
                puff.localPosition = new Vector3(0.45f + sway + life * 0.35f, 1.25f + rise, 0.1f);
                float size = Head * Mathf.Lerp(0.1f, 0.3f, life) * (life > 0.75f ? (1f - life) / 0.25f : 1f);
                puff.localScale = Vector3.one * Mathf.Max(0.001f, size);
            }
        }

        //  공통 퇴장: 가운데 큰 덩어리가 확 부풀어 몸을 덮고(그때 몸을 숨긴다), 바깥 덩어리가 퍼지고, 가운데가 먼저 비고, 부스러기가 남는다.
        private static void Poof(Body b, SkydiveRespawnCause cause, float t)
        {
            bool on = t >= SkydiveDownedLook.PoofAt;
            b.Poof.gameObject.SetActive(on);
            if (on == false) return;

            //  누운 종이·납작한 몸을 덮을 자리.
            b.Poof.localPosition = cause == SkydiveRespawnCause.Door
                ? Quaternion.Euler(0f, b.PaperYaw, 0f) * new Vector3(0f, b.PaperLift + 0.35f, -0.45f * BodyHeight)
                : new Vector3(0f, cause == SkydiveRespawnCause.Landing ? 0.35f : 0.9f, 0f);

            float hide = SkydiveDownedLook.HideAt;
            float grow = Mathf.Clamp01((t - SkydiveDownedLook.PoofAt) / (hide - SkydiveDownedLook.PoofAt));
            float empty = Mathf.Clamp01((t - 0.91f) / 0.07f);
            for (int i = 0; i < b.PoofCore.Count; i++)
            {
                float size = Head * Mathf.Lerp(0.9f, 0.55f, i / 2f) * Ease(grow) * (1f - Ease(empty)) * 1.6f;
                b.PoofCore[i].localPosition = new Vector3(Jitter[i] * 0.3f, Jitter[i + 1] * 0.15f, Jitter[i + 2] * 0.3f);
                b.PoofCore[i].localScale = Vector3.one * Mathf.Max(0.001f, size);
            }

            float spread = Mathf.Clamp01((t - hide) / (0.98f - hide));
            for (int i = 0; i < b.PoofOuter.Count; i++)
            {
                float angle = i * (360f / 7f) + Jitter[i] * 20f;
                float radius = Head * Mathf.Lerp(0.5f, 1.15f, Ease(spread));
                float size = Head * Mathf.Lerp(0.22f, 0.55f, (Jitter[i + 4] + 1f) * 0.5f)
                             * (t < hide ? grow : spread < 0.5f ? 1f : 1f - (spread - 0.5f) * 2f);
                b.PoofOuter[i].localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, Jitter[i + 6] * 0.2f, t < hide ? radius * grow : radius);
                b.PoofOuter[i].localScale = Vector3.one * Mathf.Max(0.001f, size);
            }

            float drift = Mathf.Clamp01((t - 0.93f) / 0.07f);
            for (int i = 0; i < b.PoofCrumbs.Count; i++)
            {
                bool crumb = t >= 0.93f;
                b.PoofCrumbs[i].gameObject.SetActive(crumb);
                if (crumb == false) continue;
                float angle = i * 90f + 45f + Jitter[i + 8] * 25f;
                b.PoofCrumbs[i].localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0.25f * drift, Head * (1.2f + 0.4f * drift));
                b.PoofCrumbs[i].localScale = Vector3.one * Mathf.Max(0.001f, Head * 0.12f * (1f - drift));
            }
        }

        private static float Ease(float k) => 1f - (1f - k) * (1f - k) * (1f - k);

        private static void DestroyFx(Body b)
        {
            PutHatBack(b);
            if (b.Fx != null) DestroyAny(b.Fx);
            b.Fx = null;
            b.Paper = b.Poof = null;
            b.Lines.Clear();
            b.Dust.Clear();
            b.Smoke.Clear();
            b.Bolts.Clear();
            b.PoofCore.Clear();
            b.PoofOuter.Clear();
            b.PoofCrumbs.Clear();
        }

        private void Forget(Body b)
        {
            ResetPose(b);
            ApplyTint(b, null);
            DestroyFx(b);
            StopShake(b);
        }

        private static void DestroyAny(Object o)
        {
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        public void Dispose()
        {
            foreach (var b in bodies.Values) Forget(b);
            bodies.Clear();
            var all = new List<Material> { lineMat, boltMat };
            if (dustMats != null) all.AddRange(dustMats);
            if (smokeMats != null) all.AddRange(smokeMats);
            if (poofMats != null) all.AddRange(poofMats);
            foreach (var m in all)
            {
                if (m != null) DestroyAny(m);
            }
            lineMat = boltMat = null;
            dustMats = smokeMats = poofMats = null;
        }
    }
}
