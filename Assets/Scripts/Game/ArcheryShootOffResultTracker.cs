using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 한 발 승부의 지난 라운드 결과와 선수별 마지막 10점 시각을 모아 둔다. HUD·발판·캐릭터
    /// 리액션이 같은 값을 읽는다.
    /// </summary>
    public class ArcheryShootOffResultTracker : MessageHandlerBase
    {
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;
        private readonly ArcheryCourse course;
        private readonly ArcheryWorld world;

        private readonly List<ArcheryRoundPlacement> byRank = new List<ArcheryRoundPlacement>();
        private readonly Dictionary<string, float> bullAt = new Dictionary<string, float>();

        public ArcheryRoundResultEvent Current { get; private set; }
        public IReadOnlyList<ArcheryRoundPlacement> ByRank => byRank;
        public float OpenedAt { get; private set; }
        public int Version { get; private set; }

        public ArcheryShootOffResultTracker(ISubscriber<WorldEventBatchToC> batchSubscriber, ArcheryCourse course,
                                            ArcheryWorld world)
        {
            this.batchSubscriber = batchSubscriber;
            this.course = course;
            this.world = world;
        }

        protected override void Subscribe() => Track(batchSubscriber.Subscribe(OnWorldEventBatch));

        private void OnWorldEventBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryRoundResult)
                {
                    var result = (ArcheryRoundResultEvent)WorldEventWire.FromWire(rec);
                    OnRoundResult(result, Time.time);
                }
                else if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryHit)
                {
                    OnHit((ArcheryTargetHitEvent)WorldEventWire.FromWire(rec), Time.time);
                }
            }
        }

        public void OnRoundResult(ArcheryRoundResultEvent result, float now)
        {
            Current = result;
            byRank.Clear();
            byRank.AddRange(result.placements);
            byRank.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Distance.CompareTo(b.Distance));
            OpenedAt = now;
            Version++;
        }

        //  한 발 승부에서 적중 사건의 points는 띠 점수(1~10)다.
        public void OnHit(ArcheryTargetHitEvent hit, float now)
        {
            if (hit.points == 10)
            {
                bullAt[hit.shooterId] = now;
            }
        }

        //  닫는 때는 매번 코스에 묻는다 — 일찍 마감한 틱이 결과보다 늦게 도착하면 닫는 때도 당겨진다.
        public bool IsShowing(double renderTick)
            => Current != null && renderTick < course.ResultEndTick(Current.roundIndex, world.GameplayStartTick);

        /// <summary>마지막 10점 시각. 없으면 음의 무한대.</summary>
        public float BullAtOf(string entityId)
            => bullAt.TryGetValue(entityId, out float at) ? at : float.NegativeInfinity;
    }
}
