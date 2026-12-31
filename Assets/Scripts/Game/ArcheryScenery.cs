using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 활쏘기 맵에 새 룩을 입힌다 — 땅·뒤 벽을 툰 재질로, 옆에 나무, 과녁 너머에 먼 언덕. 맵 씬(Art)은 고치지 않는다:
    /// 서버도 같은 씬을 쓰고 맵은 원격 에셋이라 고치면 배포가 따라온다. 판이 끝나면 되돌린다.
    /// <para>게임 스코프가 맵보다 먼저 시작한다(LOPRoom: 스코프 생성 → 러너가 맵 로드) — 씬이 뜰 때마다 다시 찾아 한 번 입힌다.</para>
    /// </summary>
    public class ArcheryScenery : IStartable, ITickable, System.IDisposable
    {
        private readonly List<(Renderer renderer, Material original)> swapped = new List<(Renderer, Material)>();
        private readonly List<Object> created = new List<Object>();
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly List<Collider> disabled = new List<Collider>();
        private readonly ArcheryCourse course;
        private readonly ArcheryFeelSettings feel;
        private Transform blades, foam;
        private bool dressed;
        private bool listening;

        //  코스가 없으면(편집 모드 시험) 투석기 잔디 판도 절벽도 안 만든다.
        public ArcheryScenery(ArcheryCourse course = null, ArcheryFeelSettings feel = null)
        {
            this.feel = feel;
            this.course = course;
        }

        public void Start()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            listening = true;
            TryDress();
        }

        public void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryDress();

        //  땅(Ground)이 없는 맵이면 아무것도 안 한다.
        private void TryDress()
        {
            if (dressed)
            {
                return;
            }
            var ground = FindInLoadedScenes("Ground");
            if (ground == null)
            {
                return;
            }
            dressed = true;
            var backstop = FindInLoadedScenes("Backstop");
            if (course != null && course.IsShootOff && course.SharedLane is ArcheryRangeLayout.Lane cliffLane)
            {
                BuildFestival(ground, backstop, cliffLane.ShooterPosition, Flat(cliffLane.Forward));
                return;
            }
            var grass = Keep(LOPToonMaterials.Create(Hex("#7CC46E")));
            var wood = Keep(LOPToonMaterials.Create(Hex("#8B5E34")));
            var leaf = Keep(LOPToonMaterials.Create(Hex("#45B060")));
            var hill = Keep(LOPToonMaterials.Create(Hex("#9CC0B8")));
            Swap(ground, grass);
            if (backstop != null)
            {
                Swap(backstop, wood);
            }

            var root = new GameObject("ArcheryScenery").transform;
            created.Add(root.gameObject);
            var bounds = ground.bounds;
            var treeBounds = bounds;
            if (course != null && course.IsCatapult && course.SharedLane is ArcheryRangeLayout.Lane lane)
            {
                //  씬 땅(x −6~30)은 왼쪽으로 날아가는 표적(−24 m 언저리)을 못 덮는다 — 사대 기준 양옆 32 m까지 잔디를 더 깐다.
                //  씬 땅보다 살짝 낮게 깔아 겹치는 곳은 씬 땅이 보인다(같은 색이라 이음매가 안 보인다).
                var pad = CatapultGrass(lane.ShooterPosition, lane.Forward, bounds.max.y);
                Prim(root, PrimitiveType.Cube, grass, pad.center, pad.size, Quaternion.LookRotation(Flat(lane.Forward)));
                //  나무도 넓힌 잔디 밖으로 — 땅 바로 옆(−12 m)이면 왼쪽 표적 길 한가운데 선다.
                treeBounds = pad.bounds;
            }
            foreach (var p in TreeSpots(treeBounds))
            {
                Prim(root, PrimitiveType.Cylinder, wood, p + new Vector3(0f, 0.9f, 0f), new Vector3(0.7f, 0.9f, 0.7f));
                Prim(root, PrimitiveType.Sphere, leaf, p + new Vector3(0f, 3f, 0f), Vector3.one * 3.4f);
                Prim(root, PrimitiveType.Sphere, leaf, p + new Vector3(0.9f, 2.5f, 0.4f), Vector3.one * 2.2f);
            }
            foreach (var h in HillSpots(bounds))
            {
                Prim(root, PrimitiveType.Sphere, hill, new Vector3(h.x, h.y, h.z), Vector3.one * h.w * 2f);
            }
        }

        //  절벽 양궁 — 씬의 땅과 뒤 벽은 그림을 끄고 시안의 풍경을 세운다. 땅의 충돌체는 그대로 둔다(화살이 쓴다).
        private void BuildFestival(Renderer ground, Renderer backstop, Vector3 shooter, Vector3 forward)
        {
            Hide(ground);
            if (backstop != null)
            {
                Hide(backstop);
                //  안 보이는 벽에 화살이 꽂히면 허공에 박힌 것처럼 보인다.
                foreach (var c in backstop.GetComponents<Collider>())
                {
                    if (c.enabled) { c.enabled = false; disabled.Add(c); }
                }
            }
            var root = new GameObject("ArcheryScenery").transform;
            created.Add(root.gameObject);
            root.SetPositionAndRotation(new Vector3(shooter.x, ground.bounds.max.y, shooter.z), Quaternion.LookRotation(forward));

            Raise(root, "Land", ArcheryFestivalWorld.Land());
            var body = Keep(ArcheryFestivalWorld.MillBody());
            var mill = Raise(root, "Mill", ArcheryFestivalWorld.Mill(body));
            mill.localPosition = ArcheryFestivalWorld.MillAt;
            mill.localRotation = ArcheryFestivalWorld.MillTurn;
            blades = Raise(mill, "Blades", ArcheryFestivalWorld.MillBlades());
            blades.localPosition = ArcheryFestivalWorld.MillHub;

            //  바다·거품·구름은 빛과 안개를 안 먹는 납작한 색이다. 투명 순서로 그려지니 겹치는 차례를 정해 준다.
            Raise(root, "Sea", ArcheryFestivalWorld.Sea(), 2990);
            foam = Raise(root, "Foam", ArcheryFestivalWorld.Foam(), 2991);
            Raise(root, "Clouds", ArcheryFestivalWorld.Clouds(), 2992);

            const float near = ArcheryCliff.EdgeAhead, far = ArcheryFestivalWorld.GrassFar, half = ArcheryFestivalWorld.GrassHalfWidth;
            var meadow = Keep(LOPToonMaterials.Create(feel != null && feel.meadowGrass != null ? Color.white : Hex("#8FCF62")));
            if (feel != null && feel.meadowGrass != null) { meadow.SetTexture("_BaseMap", feel.meadowGrass); }
            var lawn = ArcheryShapeBuilder.Place("Meadow", root, Keep(new ArcheryShapeBuilder()
                .Add(ArcheryShape.Box, Color.white, Vector3.zero, Vector3.one).Bake("Meadow")), meadow).transform;
            lawn.localPosition = new Vector3(0f, -0.03f, (near + far) * 0.5f);
            lawn.localScale = new Vector3(half * 2f, 0.1f, far - near);

            //  씬 땅보다 넓은 잔디에도 화살이 꽂히게 한다. 선수들이 서는 자리는 비켜서 놓는다.
            const float from = 5f;
            var floor = new GameObject("MeadowFloor").AddComponent<BoxCollider>();
            floor.transform.SetParent(root, false);
            floor.transform.localPosition = new Vector3(0f, -0.5f, (from + far) * 0.5f);
            floor.size = new Vector3(half * 2f, 1f, far - from);
        }

        //  재질: 보통은 툰, 순서(queue)를 주면 빛과 안개를 안 먹는 납작한 색.
        private Transform Raise(Transform parent, string name, ArcheryShapeBuilder builder, int flatQueue = 0)
        {
            var materials = new Material[builder.Colors.Count];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = Keep(flatQueue == 0 ? LOPToonMaterials.Create(builder.Colors[i])
                    : new Material(Shader.Find("Sprites/Default")) { color = builder.Colors[i], renderQueue = flatQueue });
            }
            return ArcheryShapeBuilder.Place(name, parent, Keep(builder.Bake(name)), materials).transform;
        }

        public void Tick()
        {
            if (blades != null) { blades.localRotation = Quaternion.Euler(0f, 0f, Time.time * 0.5f * Mathf.Rad2Deg % 360f); }
            if (foam != null) { foam.localPosition = new Vector3(Mathf.Sin(Time.time * 0.7f) * 0.2f, 0f, 0f); }
        }

        private void Hide(Renderer renderer)
        {
            hidden.Add(renderer);
            renderer.enabled = false;
        }

        public void Dispose()
        {
            foreach (var r in hidden)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }
            hidden.Clear();
            foreach (var c in disabled)
            {
                if (c != null) { c.enabled = true; }
            }
            disabled.Clear();
            if (listening)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                listening = false;
            }
            dressed = false;
            foreach (var (renderer, original) in swapped)
            {
                if (renderer != null)
                {
                    renderer.sharedMaterial = original;
                }
            }
            swapped.Clear();
            foreach (var o in created)
            {
                if (o != null)
                {
                    if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }   // 편집 모드 시험에서도 부른다
                }
            }
            created.Clear();
        }

        /// <summary>땅 양옆 6m 바깥, 앞끝 +30m부터 16m 간격으로 한쪽 다섯 그루(관중석 구간은 비운다).</summary>
        public static List<Vector3> TreeSpots(Bounds ground)
        {
            var spots = new List<Vector3>();
            for (int i = 0; i < 5; i++)
            {
                float z = ground.min.z + 30f + i * 16f;
                spots.Add(new Vector3(ground.min.x - 6f - (i % 2) * 2f, ground.max.y, z));
                spots.Add(new Vector3(ground.max.x + 6f + ((i + 1) % 2) * 2f, ground.max.y, z + 8f));
            }
            return spots;
        }

        /// <summary>과녁 너머 먼 언덕 넷(xyz 가운데, w 반지름). 반쯤 땅에 묻는다.</summary>
        public static List<Vector4> HillSpots(Bounds ground)
        {
            float cx = ground.center.x;
            float far = ground.max.z;
            return new List<Vector4>
            {
                new Vector4(cx - 70f, -12f, far + 60f, 22f),
                new Vector4(cx - 20f, -16f, far + 80f, 28f),
                new Vector4(cx + 30f, -12f, far + 65f, 20f),
                new Vector4(cx + 75f, -14f, far + 55f, 24f),
            };
        }

        /// <summary>투석기 판 잔디 — 사대 기준 가로 −32~32 m, 앞뒤 −4~70 m, 윗면은 땅보다 1 cm 낮다.</summary>
        public static (Vector3 center, Vector3 size, Bounds bounds) CatapultGrass(Vector3 shooter, Vector3 forward, float groundTop)
        {
            forward = Flat(forward);
            const float thickness = 0.2f;
            Vector3 size = new Vector3(64f, thickness, 74f);
            Vector3 center = new Vector3(shooter.x, groundTop - 0.01f - thickness * 0.5f, shooter.z) + forward * 33f;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 extent = new Vector3(Mathf.Abs(right.x) * 32f + Mathf.Abs(forward.x) * 37f, thickness * 0.5f,
                                         Mathf.Abs(right.z) * 32f + Mathf.Abs(forward.z) * 37f);
            return (center, size, new Bounds(center, extent * 2f));
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }

        private T Keep<T>(T made) where T : Object
        {
            created.Add(made);
            return made;
        }

        private void Swap(Renderer renderer, Material material)
        {
            swapped.Add((renderer, renderer.sharedMaterial));
            renderer.sharedMaterial = material;
        }

        private static void Prim(Transform parent, PrimitiveType type, Material material, Vector3 position, Vector3 scale,
                                 Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());   // 판정 무관 — 화살이 걸리면 안 된다(바로 지워 한 프레임도 안 남긴다)
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static Renderer FindInLoadedScenes(string name)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                foreach (var root in SceneManager.GetSceneAt(i).GetRootGameObjects())
                {
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.name == name)
                        {
                            return r;
                        }
                    }
                }
            }
            return null;
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
