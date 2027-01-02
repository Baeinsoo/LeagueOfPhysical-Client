using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LOP.CharacterEditor
{
    /// <summary>
    /// 선수 몸 프리팹을 처음부터 만든다(몇 번 돌려도 같은 결과). 스크립트는 붙이지 않는다 — 서버도 로드한다.
    /// 모델 파일 하나에 뼈대 하나와 두 캐릭터의 부위(머리·머리카락·살·윗옷·바지·신발·고글)가 들어 있고, 이름 끝(_Boy/_Girl)으로 가른다(<see cref="LOP.ChibiBodyStyles"/>).
    /// 동작(Idle·Run·Happy·HappyTwirl·Sad·Fall)은 이 몸에 맞춰 손본 클립이 Anim 폴더에 있다 — 여기서는 꽂기만 한다. 하늘 자세만 <see cref="ChibiSkyPoses"/>가 만든다.
    /// </summary>
    public static class ChibiPrefabBuilder
    {
        public const string PrefabPath = "Assets/Characters/Chibi/Chibi.prefab";
        private const string Dir = "Assets/Characters/Chibi";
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
            AddHeadSpot(animator, LOP.ChibiHeadSpots.FaceAnchorName, FaceFrontInModel(Find(modelGo, "Head_Boy")), Quaternion.identity);

            AddGrip(animator, Find(modelGo, "Skin_Boy"), HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal);
            AddGrip(animator, Find(modelGo, "Skin_Boy"), HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal);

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

        /// <summary>
        /// 손 뼈 아래에 물건을 쥐는 자리(<see cref="LOP.ChibiHandSpots"/>)를 둔다. 손가락 뿌리 바로 안쪽, 손바닥 면에서 손가락 반 굵기만큼 띄운 곳 —
        /// 손가락을 말면 그 사이로 막대가 지나간다. 기본 자세는 팔을 옆으로 뻗어 손바닥이 아래, 엄지가 앞이다.
        /// </summary>
        private static void AddGrip(Animator animator, SkinnedMeshRenderer skin, HumanBodyBones handBone, HumanBodyBones knuckleBone)
        {
            const float AlongPalm = 0.85f, Slice = 0.004f, Lift = 0.004f, HandThickness = 0.025f;   // 모델 단위(키 0.475)
            var model = animator.transform;
            var hand = animator.GetBoneTransform(handBone);
            var wrist = model.InverseTransformPoint(hand.position);
            var knuckle = model.InverseTransformPoint(animator.GetBoneTransform(knuckleBone).position);
            var along = (knuckle - wrist).normalized;
            var thumbSide = Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
            var palm = Vector3.ProjectOnPlane(Vector3.down, along).normalized;
            var center = Vector3.Lerp(wrist, knuckle, AlongPalm);

            float surface = float.MinValue;
            foreach (var p in PointsInModel(skin, out _))
            {
                var d = p - center;
                if (d.sqrMagnitude > HandThickness * HandThickness) continue;   // 살 메시에는 다리도 있다
                if (Mathf.Abs(Vector3.Dot(d, along)) < Slice && Mathf.Abs(Vector3.Dot(d, thumbSide)) < Slice) surface = Mathf.Max(surface, Vector3.Dot(d, palm));
            }
            if (surface == float.MinValue) throw new System.InvalidOperationException("[Chibi] 손바닥 면을 못 찾았다: " + handBone);

            var grip = new GameObject(LOP.ChibiHandSpots.GripName).transform;
            grip.SetParent(hand, false);
            grip.SetPositionAndRotation(model.TransformPoint(center + palm * (surface + Lift)), model.rotation * Quaternion.LookRotation(palm, thumbSide));
        }

        private static void Dress(GameObject modelGo)
        {
            foreach (var style in new[] { LOP.ChibiBodyStyle.Boy, LOP.ChibiBodyStyle.Girl })
            {
                string suffix = LOP.ChibiBodyStyles.SuffixOf(style);
                var own = LOP.ChibiBodyStyles.DefaultColors(style);

                var hair = NewMaterial("Player_Hair" + suffix, "Player_HairMask" + suffix, own);
                hair.SetFloat("_HairInGreen", 1f);
                hair.SetFloat("_OutlineInset", 0.022f);   // 머리 다발 사이 얕은 골에는 선을 긋지 않는다
                hair.SetColor("_RimColor", style == LOP.ChibiBodyStyle.Boy ? new Color(0.40f, 0.42f, 1f) : new Color(1f, 0.62f, 0.42f));
                hair.SetFloat("_RimStrength", 0.1f);
                Put(modelGo, "Hair" + suffix, hair);

                var head = NewMaterial("Player_Head" + suffix, "Player_SkinMask", own);
                head.SetTexture("_FaceMap", Texture("Player_Face" + suffix));
                head.SetTexture("_FaceMask", Texture("Player_FaceMask" + suffix));
                head.SetFloat("_UseFace", 1f);
                Vector4 normal = LOP.ChibiFaceAtlas.CellST(LOP.ChibiExpression.Normal);
                head.SetTextureScale("_FaceMap", new Vector2(normal.x, normal.y));
                head.SetTextureOffset("_FaceMap", new Vector2(normal.z, normal.w));
                head.SetVector("_FaceEyes_ST", normal);
                Put(modelGo, "Head" + suffix, head);

                Put(modelGo, "Skin" + suffix, NewMaterial("Player_Skin" + suffix, "Player_SkinMask", own));
                Put(modelGo, "Top" + suffix, NewMaterial("Player_Top" + suffix, "Player_TopMask" + suffix, own));
                Put(modelGo, "Bottom" + suffix, NewMaterial("Player_Bottom" + suffix, "Player_BottomMask" + suffix, own));
                Put(modelGo, "Shoes" + suffix, NewMaterial("Player_Shoes" + suffix, null, own));
            }
            Put(modelGo, "Goggles_Boy", NewMaterial("Player_Goggles_Boy", null, LOP.ChibiBodyStyles.DefaultColors(LOP.ChibiBodyStyle.Boy)));

            ShareBounds(modelGo, "_Boy");
            ShareBounds(modelGo, "_Girl");
            LOP.ChibiBodyStyles.Apply(modelGo, LOP.ChibiBodyStyle.Boy);
        }

        //  부위마다 제 크기 상자를 쓰면 화면 가장자리에서 뻗은 손발만 먼저 사라지고, 부위마다 다른 때에 가벼운 단계로 바뀐다.
        //  기본 자세의 크기로 재면 팔을 들거나 구를 때 벗어난다 — 관절을 어떻게 꺾어도 못 벗어나게 뿌리 뼈(Hips)에서 가장 멀리 닿는 거리로 잡는다.
        private static void ShareBounds(GameObject modelGo, string suffix)
        {
            var parts = System.Array.FindAll(modelGo.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name.EndsWith(suffix));
            float reach = 0f;
            foreach (var part in parts) reach = Mathf.Max(reach, FarthestReach(part));
            foreach (var part in parts) part.localBounds = new Bounds(Vector3.zero, Vector3.one * (reach * 2f));
        }

        /// <summary>뿌리 뼈에서 점까지, 뼈를 일자로 다 폈을 때의 거리 중 가장 먼 것(뿌리 뼈 단위).</summary>
        private static float FarthestReach(SkinnedMeshRenderer part)
        {
            var root = part.rootBone;
            var bones = part.bones;
            var chain = System.Array.ConvertAll(bones, bone =>
            {
                float length = 0f;
                for (var b = bone; b != root; b = b.parent)
                {
                    if (b == null) throw new System.InvalidOperationException("[Chibi] 뿌리 뼈 밖의 뼈를 쓴다: " + part.name + " " + bone.name);
                    length += Vector3.Distance(b.position, b.parent.position);
                }
                return length;
            });
            var points = part.sharedMesh.vertices;
            var weights = part.sharedMesh.boneWeights;
            var bind = part.sharedMesh.bindposes;
            float reach = 0f;
            for (int i = 0; i < points.Length; i++)
            {
                var w = weights[i];
                foreach (var (bone, weight) in new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) })
                {
                    if (weight <= 0f) continue;
                    float fromBone = bones[bone].TransformVector(bind[bone].MultiplyPoint3x4(points[i])).magnitude;
                    reach = Mathf.Max(reach, chain[bone] + fromBone);
                }
            }
            return reach / root.lossyScale.x;
        }

        private static void Put(GameObject modelGo, string part, Material material)
            => Find(modelGo, part).sharedMaterials = new[] { Save(part, material) };

        private static Material NewMaterial(string texture, string mask, LOP.ChibiColors colors)
        {
            var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/LOP/LOPToonCharacter.shader"));
            m.SetTexture("_BaseMap", Texture(texture));
            if (mask != null) m.SetTexture("_RegionMask", Texture(mask));
            foreach (var (name, color) in new[] { ("Skin", colors.Skin), ("Top", colors.Top), ("Bottom", colors.Bottom), ("Hair", colors.Hair) })
            {
                m.SetColor("_" + name + "Color", color);
                m.SetColor("_Own" + name + "Color", color);
            }
            //  그늘은 부드럽게, 번들거림은 없이 — 원본 그림의 매끈한 채색.
            m.SetFloat("_Gloss", 0f);
            m.SetFloat("_Softness", 0.2f);
            m.SetFloat("_Smooth", 0.75f);
            m.SetColor("_RimColor", new Color(1f, 0.9f, 0.8f));
            m.SetFloat("_RimStrength", 0.06f);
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
            idle.motion = Clip("Idle");
            var run = sm.AddState("Run");
            run.motion = Clip("Run");
            AddRunSpeed(c, run);
            var happy = sm.AddState("Happy");
            happy.motion = Clip("Happy");
            //  Happy 상태는 이름과 클립을 그대로 둔다 — 브레인 러시가 이름으로 틀고, 선수 소개가 클립을 쓴다(둘 다 돌면 안 된다).
            var twirl = sm.AddState("HappyTwirl");
            twirl.motion = Clip("HappyTwirl");
            var sad = sm.AddState("Sad");
            sad.motion = Clip("Sad");
            var fall = sm.AddState("Fall");
            fall.motion = Clip("Fall");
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
            foreach (var (state, trigger) in new[] { (twirl, "Happy"), (sad, "Sad") })
            {
                var enter = sm.AddAnyStateTransition(state);
                enter.AddCondition(AnimatorConditionMode.If, 0, trigger);
                enter.canTransitionToSelf = false;
                enter.duration = 0.1f;
            }
            foreach (var state in new[] { happy, twirl, sad })
            {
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

        private static AnimationClip Clip(string name)
        {
            string path = Dir + "/Anim/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            return clip != null ? clip : throw new FileNotFoundException("[Chibi] 동작이 없다: " + path);
        }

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
