using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LOP.CharacterEditor
{
    /// <summary>
    /// 스카이다이브 자세 클립 셋(낙하·다이브·패러세일)을 Humanoid 근육 값으로 만든다.
    /// 값은 치비 몸에 샘플해 재 가며 맞췄다 — 치비는 머리가 크고 팔이 짧아 손이 머리 위로 못 올라간다.
    /// 그래서 패러세일은 가슴 앞 손잡이를 쥔다(<see cref="LOP.SkydiveGliderLook.GliderGrip"/>).
    /// </summary>
    public static class ChibiSkyPoses
    {
        //  몸 높이(정규화된 몸 중심). 기존 Fall 클립과 같은 값 — 없으면 몸이 바닥에 묻힌다.
        private const float BodyHeight = 1.45f;
        //  다리가 숨 쉬듯 흔들리는 폭(근육 값, 약 ±5°)과 주기.
        private const float SwayAmount = 0.05f;
        private const float SwaySeconds = 1f;

        private static readonly Dictionary<string, float> Spread = Mirror(new Dictionary<string, float>
        {
            { "Arm Down-Up", 0.4f }, { "Arm Front-Back", 0.2f }, { "Forearm Stretch", 0.6f },
            { "Hand Down-Up", 0.4f }, { "Upper Leg Front-Back", 0.72f }, { "Upper Leg In-Out", 0.45f }, { "Lower Leg Stretch", 0.25f }, { "Foot Up-Down", 0.25f },
        }, ("Head Nod Down-Up", 0.25f), ("Neck Nod Down-Up", 0.2f), ("Spine Front-Back", 0.15f));

        private static readonly Dictionary<string, float> Dive = Mirror(new Dictionary<string, float>
        {
            { "Arm Down-Up", -0.8f }, { "Arm Front-Back", 0.7f }, { "Forearm Stretch", 1f },
            { "Upper Leg Front-Back", 0.62f }, { "Upper Leg In-Out", 0f }, { "Lower Leg Stretch", 0.95f }, { "Foot Up-Down", 0.45f },
        }, ("Head Nod Down-Up", 0.2f));

        private static readonly Dictionary<string, float> Glide = Mirror(new Dictionary<string, float>
        {
            { "Arm Down-Up", -0.3f }, { "Arm Front-Back", -0.3f }, { "Forearm Stretch", 1f },
            { "Upper Leg Front-Back", 0.42f }, { "Upper Leg In-Out", 0.08f }, { "Lower Leg Stretch", 0.7f }, { "Foot Up-Down", 0.4f },
        });

        public static AnimationClip BuildSpread(string dir) => Save(dir, "SkySpread", Spread, sway: true);
        public static AnimationClip BuildDive(string dir) => Save(dir, "SkyDive", Dive, sway: false);
        public static AnimationClip BuildGlide(string dir) => Save(dir, "SkyGlide", Glide, sway: true);

        private static Dictionary<string, float> Mirror(Dictionary<string, float> oneSide, params (string name, float value)[] middle)
        {
            var both = new Dictionary<string, float>();
            foreach (var kv in oneSide)
            {
                both["Left " + kv.Key] = kv.Value;
                both["Right " + kv.Key] = kv.Value;
            }
            foreach (var (name, value) in middle) both[name] = value;
            return both;
        }

        //  덮어쓸 때 GUID를 지키려고 있던 클립에 곡선만 갈아 넣는다.
        private static AnimationClip Save(string dir, string name, Dictionary<string, float> muscles, bool sway)
        {
            Directory.CreateDirectory(dir);
            string path = dir + "/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip { name = name };
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.ClearCurves();

            Set(clip, "RootT.y", AnimationCurve.Constant(0f, SwaySeconds, BodyHeight));
            Set(clip, "RootQ.w", AnimationCurve.Constant(0f, SwaySeconds, 1f));
            foreach (var kv in muscles)
            {
                Set(clip, kv.Key, AnimationCurve.Constant(0f, SwaySeconds, kv.Value));
            }
            if (sway)
            {
                //  두 다리를 반대로 — 한쪽이 앞이면 다른 쪽은 뒤.
                muscles.TryGetValue("Left Upper Leg Front-Back", out float middle);
                Set(clip, "Left Upper Leg Front-Back", SineCurve(middle, SwayAmount));
                Set(clip, "Right Upper Leg Front-Back", SineCurve(middle, -SwayAmount));
            }

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static void Set(AnimationClip clip, string attribute, AnimationCurve curve)
            => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), attribute), curve);

        private static AnimationCurve SineCurve(float middle, float amount)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i <= 8; i++)
            {
                float t = SwaySeconds * i / 8f;
                curve.AddKey(t, middle + amount * Mathf.Sin(2f * Mathf.PI * i / 8f));
            }
            for (int i = 0; i < curve.length; i++)
            {
                curve.SmoothTangents(i, 0f);
            }
            return curve;
        }
    }
}
