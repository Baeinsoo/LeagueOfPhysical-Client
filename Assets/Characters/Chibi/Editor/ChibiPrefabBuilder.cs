using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LOP.CharacterEditor
{
    /// <summary>
    /// 선수 몸 프리팹을 처음부터 만든다(몇 번 돌려도 같은 결과). 스크립트는 붙이지 않는다 — 서버도 로드한다.
    /// 몸 메시 하나를 소년·소녀 재질로 두 벌 두고 머리·고글을 이름 끝(_Boy/_Girl)으로 가른다(<see cref="LOP.ChibiBodyStyles"/>).
    /// 애니메이션은 PolyOne 치비 것을 그대로 쓴다(휴머노이드 근육 곡선이라 뼈 길이가 달라도 맞는다).
    /// </summary>
    public static class ChibiPrefabBuilder
    {
        public const string PrefabPath = "Assets/Characters/Chibi/Chibi.prefab";
        private const string Dir = "Assets/Characters/Chibi";
        private const string Anim = "Assets/Art/PolyOne/Chibi Character/Animation/";
        private const string Player = "Assets/Art/Characters/Player";
        private const string Model = Player + "/Player.fbx";

        //  옛 몸과 같은 키가 되는 배율 — 모델 0.475 × 3 ≈ 1.43 m(캡슐 1.5 m).
        private const float ModelScale = 3f;

        [MenuItem("LOP/Chibi/Build Prefab")]
        public static void Build()
        {
            Directory.CreateDirectory(Player + "/Materials");
            var controller = BuildController(Dir + "/ChibiArcher.controller");

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            //  뿌리는 크기 1 — 쓰는 화면(로비 자리·거인·경기)이 뿌리 크기를 정한다. 모델 배율은 자식 Model이 맡는다.
            var go = new GameObject("Chibi");
            var modelGo = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(modelGo, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            modelGo.name = "Model";
            modelGo.transform.SetParent(go.transform, false);
            modelGo.transform.localScale = Vector3.one * ModelScale;
            Dress(modelGo);
            var animator = modelGo.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            //  모자·머리 위 카드·별은 정수리 자리를, 철썩 카드는 얼굴 자리를 따른다(ChibiHeadSpots). 위 = 세상 위, 앞 = 몸 앞(기본 자세 기준).
            AddHeadSpot(animator, LOP.ChibiHeadSpots.HatAnchorName, CrownInModel(Find(modelGo, "Hair_Boy")), Quaternion.identity);
            AddHeadSpot(animator, LOP.ChibiHeadSpots.FaceAnchorName, FaceFrontInModel(Find(modelGo, "Body_Boy")), Quaternion.identity);

            //  지우지 않고 덮어쓴다 — 지우면 GUID가 바뀌어 원격 에셋(Addressables) 등록이 끊긴다(서버·클라가 치비를 못 찾는다).
            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chibi] 프리팹 완료: " + PrefabPath);
        }

        /// <summary>
        /// 머리 뼈 아래에 연출 자리(정수리·얼굴 앞)를 둔다. 위치·방향은 모델(기본 자세) 좌표.
        /// 머리 뼈를 못 찾으면(휴머노이드가 아니거나 Head 매핑이 빠짐) 멈춘다 — 그냥 두면 자리가 프리팹 밖에 생겨 조용히 빠진다.
        /// </summary>
        public static Transform AddHeadSpot(Animator animator, string name, Vector3 positionInModel, Quaternion rotationInModel)
        {
            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null)
            {
                throw new System.InvalidOperationException("[Chibi] 머리 뼈를 못 찾았다 — 모델 아바타가 휴머노이드이고 Head가 매핑됐는지 본다: " + Model);
            }
            var model = animator.transform;
            var spot = new GameObject(name).transform;
            spot.SetParent(head, false);
            spot.SetPositionAndRotation(model.TransformPoint(positionInModel), model.rotation * rotationInModel);
            return spot;
        }

        private static void Dress(GameObject modelGo)
        {
            var body = Find(modelGo, "Body");
            var girlBody = Object.Instantiate(body.gameObject, body.transform.parent).GetComponent<SkinnedMeshRenderer>();
            body.name = "Body_Boy";
            girlBody.name = "Body_Girl";

            foreach (var style in new[] { LOP.ChibiBodyStyle.Boy, LOP.ChibiBodyStyle.Girl })
            {
                string suffix = LOP.ChibiBodyStyles.SuffixOf(style);
                var own = LOP.ChibiBodyStyles.DefaultColors(style);

                var skin = NewMaterial("Player_Body" + suffix, own);
                skin.SetTexture("_RegionMask", Texture("Player_Mask" + suffix));
                skin.SetTexture("_FaceMap", Texture("Player_Face" + suffix));
                skin.SetFloat("_UseFace", 1f);
                Vector4 normal = LOP.ChibiFaceAtlas.CellST(LOP.ChibiExpression.Normal);
                skin.SetTextureScale("_FaceMap", new Vector2(normal.x, normal.y));
                skin.SetTextureOffset("_FaceMap", new Vector2(normal.z, normal.w));
                Find(modelGo, "Body" + suffix).sharedMaterials = new[] { Save("Body" + suffix, skin) };

                var hair = NewMaterial("Player_Hair" + suffix, own);
                hair.SetFloat("_HairAmount", 1f);
                hair.SetFloat("_Gloss", 0.08f);
                hair.SetFloat("_OutlineInset", 0.022f);   // 머리 다발 사이 얕은 골에는 선을 긋지 않는다
                Find(modelGo, "Hair" + suffix).sharedMaterials = new[] { Save("Hair" + suffix, hair) };
            }

            var goggles = NewMaterial("Player_Goggles", LOP.ChibiBodyStyles.DefaultColors(LOP.ChibiBodyStyle.Boy));
            goggles.SetFloat("_Gloss", 0.55f);
            goggles.SetFloat("_GlossPower", 60f);
            Find(modelGo, "Goggles_Boy").sharedMaterials = new[] { Save("Goggles", goggles) };

            LOP.ChibiBodyStyles.Apply(modelGo, LOP.ChibiBodyStyle.Boy);
        }

        private static Material NewMaterial(string texture, LOP.ChibiColors colors)
        {
            var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/LOP/LOPToonCharacter.shader"));
            m.SetTexture("_BaseMap", Texture(texture));
            m.SetColor("_SkinColor", colors.Skin);
            m.SetColor("_TopColor", colors.Top);
            m.SetColor("_BottomColor", colors.Bottom);
            m.SetColor("_HairColor", colors.Hair);
            return m;
        }

        private static Texture2D Texture(string name)
        {
            string path = Player + "/Textures/" + name + ".png";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            return texture != null ? texture : throw new FileNotFoundException("[Chibi] 그림이 없다: " + path);
        }

        private static SkinnedMeshRenderer Find(GameObject modelGo, string name)
        {
            foreach (var r in modelGo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name == name) return r;
            }
            throw new System.InvalidOperationException("[Chibi] 모델에 " + name + "이 없다: " + Model);
        }

        //  모자가 얹힐 정수리 — 삐죽 솟은 머리카락 끝을 뺀 높이(높은 쪽 5%를 버린다), 앞뒤는 머리 가운데.
        private static Vector3 CrownInModel(SkinnedMeshRenderer hair)
        {
            var points = PointsInModel(hair, out _);
            var heights = new System.Collections.Generic.List<float>();
            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in points)
            {
                heights.Add(p.y);
                minZ = Mathf.Min(minZ, p.z);
                maxZ = Mathf.Max(maxZ, p.z);
            }
            heights.Sort();
            return new Vector3(0f, heights[(int)(heights.Count * 0.95f)], (minZ + maxZ) * 0.5f);
        }

        //  얼굴 그림이 그려지는 면(둘째 UV가 0~1)의 앞 가운데 — 높이는 면의 가운데, 앞뒤는 가장 앞(기본 자세, 모델 좌표).
        private static Vector3 FaceFrontInModel(SkinnedMeshRenderer body)
        {
            var points = PointsInModel(body, out var faceUV);
            float minY = float.MaxValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i < points.Length; i++)
            {
                if (faceUV[i].x < 0f || faceUV[i].x > 1f || faceUV[i].y < 0f || faceUV[i].y > 1f) continue;
                minY = Mathf.Min(minY, points[i].y);
                maxY = Mathf.Max(maxY, points[i].y);
                maxZ = Mathf.Max(maxZ, points[i].z);
            }
            return new Vector3(0f, (minY + maxY) * 0.5f, maxZ);
        }

        private static Vector3[] PointsInModel(SkinnedMeshRenderer renderer, out Vector2[] faceUV)
        {
            var baked = new Mesh();
            renderer.BakeMesh(baked, true);
            var points = baked.vertices;
            faceUV = baked.uv2;
            Object.DestroyImmediate(baked);
            var model = renderer.GetComponentInParent<Animator>(true).transform;
            for (int i = 0; i < points.Length; i++) points[i] = model.InverseTransformPoint(renderer.transform.TransformPoint(points[i]));
            return points;
        }

        private static AnimatorController BuildController(string path)
        {
            AssetDatabase.DeleteAsset(path);
            var c = AnimatorController.CreateAnimatorControllerAtPath(path);
            c.AddParameter("Run", AnimatorControllerParameterType.Bool);
            c.AddParameter("Hit", AnimatorControllerParameterType.Trigger);   // LOPEntityView가 부른다 — 연결 없음(경고만 막는다)
            c.AddParameter("Happy", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Sad", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Falling", AnimatorControllerParameterType.Bool);   // 스카이다이브 — 공중이면 켠다
            var sm = c.layers[0].stateMachine;
            var idle = sm.AddState("Idle");
            idle.motion = LoopingCopy("Idle", Dir + "/Anim/Idle.anim");   // 원본은 루프가 꺼져 있어 한 번 돌고 멈춘다
            var run = sm.AddState("Run");
            run.motion = LoopingCopy("Run", Dir + "/Anim/Run.anim");
            AddRunSpeed(c, run);
            var happy = sm.AddState("Happy");
            happy.motion = Clip("Happy");
            var sad = sm.AddState("Sad");
            sad.motion = Clip("Sad");
            var fall = sm.AddState("Fall");
            fall.motion = LoopingCopy("Jumping Down", Dir + "/Anim/Fall.anim");
            sm.defaultState = idle;
            foreach (var from in new[] { idle, run })
            {
                var t = from.AddTransition(fall);
                t.AddCondition(AnimatorConditionMode.If, 0, "Falling");
                t.duration = 0.15f;
            }
            var land = fall.AddTransition(idle);
            land.AddCondition(AnimatorConditionMode.IfNot, 0, "Falling");
            land.duration = 0.15f;
            AddSkyPoses(c, sm, fall);
            idle.AddTransition(run).AddCondition(AnimatorConditionMode.If, 0, "Run");
            run.AddTransition(idle).AddCondition(AnimatorConditionMode.IfNot, 0, "Run");
            foreach (var (state, trigger) in new[] { (happy, "Happy"), (sad, "Sad") })
            {
                var enter = sm.AddAnyStateTransition(state);
                enter.AddCondition(AnimatorConditionMode.If, 0, trigger);
                enter.canTransitionToSelf = false;
                enter.duration = 0.1f;
                var back = state.AddTransition(idle);
                back.hasExitTime = true;
                back.exitTime = 1f;
                back.duration = 0.2f;
            }
            return c;
        }

        //  스카이다이브 자세 — 스카이다이빙에 들어가면 Fall에서 SkyPose(낙하↔다이브 블렌드)로, 패러세일이면 Glide로.
        //  다른 모드는 Skydiving을 켜지 않으므로 기존 동작은 그대로다.
        private static void AddSkyPoses(AnimatorController c, AnimatorStateMachine sm, AnimatorState fall)
        {
            c.AddParameter(LOP.SkydiveGliderRules.SkydivingParam, AnimatorControllerParameterType.Bool);
            c.AddParameter(LOP.SkydiveGliderRules.GlidingParam, AnimatorControllerParameterType.Bool);
            c.AddParameter(LOP.SkydiveGliderRules.DiveAxisParam, AnimatorControllerParameterType.Float);

            var tree = new BlendTree { name = "SkyPose", blendParameter = LOP.SkydiveGliderRules.DiveAxisParam, useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, c);
            tree.AddChild(ChibiSkyPoses.BuildSpread(Dir + "/Anim"), 0f);
            tree.AddChild(ChibiSkyPoses.BuildDive(Dir + "/Anim"), 1f);
            var skyPose = sm.AddState("SkyPose");
            skyPose.motion = tree;
            var glide = sm.AddState("Glide");
            glide.motion = ChibiSkyPoses.BuildGlide(Dir + "/Anim");

            Transition(fall, skyPose, LOP.SkydiveGliderRules.SkydivingParam, AnimatorConditionMode.If, 0.15f);
            Transition(skyPose, glide, LOP.SkydiveGliderRules.GlidingParam, AnimatorConditionMode.If, 0.2f);
            Transition(glide, skyPose, LOP.SkydiveGliderRules.GlidingParam, AnimatorConditionMode.IfNot, 0.15f);
            Transition(skyPose, fall, LOP.SkydiveGliderRules.SkydivingParam, AnimatorConditionMode.IfNot, 0.15f);
            Transition(glide, fall, LOP.SkydiveGliderRules.SkydivingParam, AnimatorConditionMode.IfNot, 0.15f);
        }

        private static void Transition(AnimatorState from, AnimatorState to, string parameter, AnimatorConditionMode mode, float duration)
        {
            var t = from.AddTransition(to);
            t.AddCondition(mode, 0, parameter);
            t.duration = duration;
            t.hasExitTime = false;
        }

        /// <summary>달리기 빠르기 배수(기본 1) — 넉백은 실제 속도에 맞춰 바꾼다(<see cref="LOP.KnockbackRunFxView"/>).</summary>
        public static void AddRunSpeed(AnimatorController c, AnimatorState run)
        {
            c.AddParameter(new AnimatorControllerParameter { name = LOP.KnockbackRunFxView.RunSpeedParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            run.speedParameterActive = true;
            run.speedParameter = LOP.KnockbackRunFxView.RunSpeedParameter;
        }

        //  PolyOne 원본 클립은 루프가 아니다 — 원본은 두고 루프를 켠 복사본을 만든다.
        private static AnimationClip LoopingCopy(string source, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var copy = Object.Instantiate(Clip(source));
            copy.name = Path.GetFileNameWithoutExtension(path);
            var settings = AnimationUtility.GetAnimationClipSettings(copy);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(copy, settings);
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(copy, path);
            return copy;
        }

        private static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>(Anim + name + ".anim");

        //  이미 있으면 그 재질에 값만 옮긴다(GUID 유지).
        private static Material Save(string name, Material m)
        {
            string path = Player + "/Materials/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(m, path);
                return m;
            }
            existing.shader = m.shader;
            existing.CopyPropertiesFromMaterial(m);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(m);
            return existing;
        }
    }
}
