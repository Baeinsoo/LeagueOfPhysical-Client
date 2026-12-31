using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LOP.CharacterEditor
{
    /// <summary>
    /// 선수 모델(FBX)을 갈아 끼운다. 모델은 Tools/Blender/player_rig.py가 만든다.
    /// 유니티가 뼈 이름으로 짐작하게 두면 틀린다(엄지를 검지로 잡은 적이 있다) — 어느 뼈가 사람의 어느 뼈인지 여기 적어 둔다.
    /// </summary>
    public static class ChibiModelImporter
    {
        public const string ModelPath = "Assets/Art/Characters/Player/Player.fbx";

        //  손가락 넷은 한 덩어리다. 가운뎃손가락으로 등록한다 — 가져온 동작에서 검지는 혼자 펴고 있을 때가 많다.
        public static readonly (string bone, string human)[] Bones =
            new[]
            {
                ("Hips", "Hips"), ("Spine", "Spine"), ("Spine1", "Chest"), ("Spine2", "UpperChest"), ("Neck", "Neck"), ("Head", "Head"),
            }
            .Concat(new[] { ("Left_", "Left"), ("Right", "Right") }.SelectMany(side => new[]
            {
                ("Shoulder", "Shoulder"), ("Arm", "UpperArm"), ("ForeArm", "LowerArm"), ("Hand", "Hand"),
                ("HandThumb1", " Thumb Proximal"), ("HandThumb2", " Thumb Intermediate"),
                ("HandIndex1", " Middle Proximal"), ("HandIndex2", " Middle Intermediate"),
                ("UpLeg", "UpperLeg"), ("Leg", "LowerLeg"), ("Foot", "Foot"), ("ToeBase", "Toes"),
            }.Select(b => (side.Item1 + b.Item1, side.Item2 + b.Item2))))
            .ToArray();

        [MenuItem("LOP/Chibi/Import Player Model")]
        private static void ImportFromMenu()
        {
            string source = EditorUtility.OpenFilePanel("player_rig.py가 만든 FBX", "", "fbx");
            if (!string.IsNullOrEmpty(source)) Import(source);
        }

        /// <summary>파일을 갈아 끼우고 뼈 등록을 다시 한다. 프리팹은 이어서 <see cref="ChibiPrefabBuilder.Build"/>로 다시 만든다.</summary>
        public static void Import(string source)
        {
            if (Path.GetFullPath(source) == Path.GetFullPath(ModelPath)) throw new System.ArgumentException("[Chibi] 지금 쓰는 모델 자신이다: " + source);
            byte[] model = File.ReadAllBytes(source), oldModel = File.ReadAllBytes(ModelPath), oldMeta = File.ReadAllBytes(ModelPath + ".meta");
            try
            {
                Replace(model);
            }
            catch
            {
                //  중간에 멈추면 뼈 등록이 빠진 채 남는다 — 쓰던 모델로 되돌린다.
                File.WriteAllBytes(ModelPath, oldModel);
                File.WriteAllBytes(ModelPath + ".meta", oldMeta);
                AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport);
                throw;
            }
        }

        private static void Replace(byte[] file)
        {
            //  기준 자세(팔을 옆으로 뻗은 자세)의 뼈 방향은 지금 등록에 들어 있는 것을 이어 쓴다.
            var human = Importer().humanDescription;
            var tPose = human.skeleton.GroupBy(b => b.name).ToDictionary(g => g.Key, g => g.First().rotation);

            //  뼈 이름이 바뀐 모델을 휴머노이드 상태로 바로 읽으면 옛 등록과 어긋나 실패한다 — 먼저 일반 모델로 읽는다.
            var importer = Importer();
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.SaveAndReimport();
            File.WriteAllBytes(ModelPath, file);
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            human.skeleton = model.GetComponentsInChildren<Transform>(true)
                .Where(t => t.GetComponent<Renderer>() == null)
                .Select(t => new SkeletonBone
                {
                    name = t.name,
                    position = t.localPosition,
                    rotation = tPose.TryGetValue(t.name, out var r) ? r : t.localRotation,
                    scale = t.localScale,
                })
                .ToArray();
            human.human = Bones.Select(b => new HumanBone { boneName = b.bone, humanName = b.human, limit = new HumanLimit { useDefaultValues = true } }).ToArray();

            importer = Importer();
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.humanDescription = human;
            importer.SaveAndReimport();

            var avatar = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).GetComponent<Animator>().avatar;
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                throw new System.InvalidOperationException("[Chibi] 모델의 뼈 등록이 실패했다: " + ModelPath);
            }
        }

        private static ModelImporter Importer() => (ModelImporter)AssetImporter.GetAtPath(ModelPath);
    }
}
