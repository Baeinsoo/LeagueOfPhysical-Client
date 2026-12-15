using System;
using System.Collections.Generic;

namespace LOP
{
    /// <summary>
    /// 스카이다이브 관전. 내가 떨어지는 동안은 나, 착지하면 <see cref="FlappySpectate.FinishHoldSeconds"/> 뒤
    /// 아직 안 내려온 사람 중 땅에 가장 가까운(y가 낮은) 사람으로 넘어간다. 사람이 Next/Prev로 고를 수 있다.
    /// 높이는 시뮬 위치로 잰다(후보 순서만 정하면 돼서 그림 위치까지는 필요 없다).
    /// </summary>
    public class SkydiveSpectate : ISpectateTargets
    {
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IGameDataStore gameDataStore;

        private readonly List<Ranked> scratch = new List<Ranked>();
        private readonly List<string> candidates = new List<string>();
        private static readonly Comparison<Ranked> LowestFirst = CompareLowestFirst;

        private float elapsedSinceFinish;
        private bool wasMineFinished;

        private struct Ranked
        {
            public string Id;
            public float Y;
        }

        public IReadOnlyList<string> Candidates => candidates;

        public string Current { get; private set; }

        public SkydiveSpectate(GameFramework.World.EntityRegistry entityRegistry, IGameDataStore gameDataStore)
        {
            this.entityRegistry = entityRegistry;
            this.gameDataStore = gameDataStore;
        }

        public void Refresh() => Refresh(UnityEngine.Time.deltaTime);

        //  시험 이음매 — 착지 뒤 머무는 시간을 실제 Time 없이 돌린다.
        internal void Refresh(float deltaTime)
        {
            Rebuild();

            string mine = gameDataStore.userEntityId;
            var mineEntity = string.IsNullOrEmpty(mine) ? null : entityRegistry.Get(mine);
            bool mineFinishedNow = mineEntity != null && Finished(mineEntity, true);

            elapsedSinceFinish = mineFinishedNow && wasMineFinished ? elapsedSinceFinish + deltaTime : 0f;
            wasMineFinished = mineFinishedNow;

            if (mineFinishedNow && elapsedSinceFinish < FlappySpectate.FinishHoldSeconds)
            {
                Current = mine;
                return;
            }

            if (candidates.Count == 0)
            {
                Current = null;
                return;
            }

            if (string.IsNullOrEmpty(mine) == false && candidates.Contains(mine))
            {
                Current = mine;
                return;
            }

            //  보던 사람이 그대로면 손대지 않는다 — 수동 선택이 살아남는 자리.
            if (Current != null && candidates.Contains(Current))
            {
                return;
            }

            Current = candidates[0];
        }

        public void Next() => Step(1);

        public void Prev() => Step(-1);

        private void Step(int delta)
        {
            int index = Current == null ? -1 : candidates.IndexOf(Current);
            if (index < 0)
            {
                return;
            }

            int count = candidates.Count;
            Current = candidates[((index + delta) % count + count) % count];
        }

        private void Rebuild()
        {
            scratch.Clear();
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Get<EntityKind>()?.Kind != EntityType.Character)
                {
                    continue;
                }

                var body = entity.Get<GameFramework.World.Transform>();
                bool mine = entity.Id == gameDataStore.userEntityId;
                //  쓰러진 남은 얼린 채 가장 낮은 자리에 있어 잠깐 선두로 보인다 — 후보에서 뺀다(내 몸은 그대로 둔다).
                if (body == null || Finished(entity, mine) || (mine == false && entity.Has<SkydiveDowned>()))
                {
                    continue;
                }

                scratch.Add(new Ranked { Id = entity.Id, Y = body.Position.Y });
            }

            scratch.Sort(LowestFirst);

            candidates.Clear();
            for (int i = 0; i < scratch.Count; i++)
            {
                candidates.Add(scratch[i].Id);
            }
        }

        //  스카이다이브는 남의 몸도 클라가 예측하지만(CharactersPredictedSyncPolicy) 예측한 FinishState는 틀릴 수 있다.
        //  남의 결승은 서버가 보낸 등수로만 믿는다. 내 몸은 내 예측(FinishState)도 같이 본다.
        private static bool Finished(GameFramework.World.Entity entity, bool mine)
        {
            bool placed = (entity.Get<FinishPlacement>()?.Value ?? 0) > 0;
            return placed || (mine && (entity.Get<FinishState>()?.Finished ?? false));
        }

        private static int CompareLowestFirst(Ranked a, Ranked b)
        {
            int byY = a.Y.CompareTo(b.Y);
            return byY != 0 ? byY : string.CompareOrdinal(a.Id, b.Id);
        }
    }
}
