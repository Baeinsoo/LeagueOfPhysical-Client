using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LOP
{
    /// <summary>서 있는 자세 위에 인사 동작을 시간에 맞춰 섞는다. 동작 상태 기계는 건드리지 않아 어떤 동작이든 끼울 수 있다.</summary>
    public sealed class LineupGreetingPlayer : IDisposable
    {
        private readonly LineupGreeting greeting;
        private readonly ChibiFace face;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable clip;
        private bool cheered;

        private LineupGreetingPlayer(Animator animator, ChibiFace face, LineupGreeting greeting)
        {
            this.greeting = greeting;
            this.face = face;
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create("LineupGreeting");
            mixer = AnimationMixerPlayable.Create(graph, 2);
            graph.Connect(AnimatorControllerPlayable.Create(graph, animator.runtimeAnimatorController), 0, mixer, 0);
            clip = AnimationClipPlayable.Create(graph, greeting.clip);
            clip.SetSpeed(0d);   // 시간은 Sample이 직접 넣는다
            //  서 있는 동작은 발을 바닥에 맞추는 기능이 꺼져 있다. 한쪽만 켜면 섞이는 동안 발이 골반까지 끌려 올라간다.
            clip.SetApplyFootIK(false);
            graph.Connect(clip, 0, mixer, 1);
            AnimationPlayableOutput.Create(graph, "LineupGreeting", animator).SetSourcePlayable(mixer);
            Sample(double.NegativeInfinity);
            graph.Play();
        }

        /// <summary>몸이나 동작이 없으면 null — 그 선수는 서 있기만 한다.</summary>
        public static LineupGreetingPlayer TryCreate(GameObject body, LineupGreeting greeting)
        {
            var animator = body != null ? body.GetComponentInChildren<Animator>() : null;
            if (animator == null || animator.runtimeAnimatorController == null || greeting?.clip == null) return null;
            return new LineupGreetingPlayer(animator, body.GetComponent<ChibiFace>(), greeting);
        }

        public void Sample(double secondsInTurn)
        {
            float weight = greeting.WeightAt(secondsInTurn);
            mixer.SetInputWeight(0, 1f - weight);
            mixer.SetInputWeight(1, weight);
            clip.SetTime(greeting.ClipTimeAt(secondsInTurn));
            if (cheered || !greeting.cheer || secondsInTurn < 0d || face == null) return;
            cheered = true;
            face.SetReaction(ChibiExpression.Cheer);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
