using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>절벽 양궁의 소리와 진동 — 쭈욱, 툭, 다다다, 휘이익, 풍덩, 꽥. 내 것은 크게, 남의 것은 작게.</summary>
    public sealed class ArcheryPlankSound : IStartable, ITickable, System.IDisposable
    {
        private const float OthersVolume = 0.4f;
        private const float HeartbeatEvery = 0.85f;

        private static readonly ArcherySfx[] Stretches = { ArcherySfx.Stretch1, ArcherySfx.Stretch2, ArcherySfx.Stretch3 };
        private static readonly (float at, ArcherySfx sfx)[] FallSounds =
        {
            (ArcheryPlankShow.SnapAt, ArcherySfx.Snap),
            (ArcheryPlankShow.SnapAt + 0.02f, ArcherySfx.Patter),
            (ArcheryPlankShow.DropAt, ArcherySfx.Whistle),
            (ArcheryPlankShow.SurfaceAt + 0.03f, ArcherySfx.Quack),
        };

        private readonly ArcheryCourse course;
        private readonly ArcheryPlankBoard board;
        private readonly IArcherySound sound;
        private readonly IHaptics haptics;
        private readonly IGameDataStore gameDataStore;
        //  떨어지는 사람마다 다음에 낼 소리 번호.
        private readonly Dictionary<string, int> falling = new Dictionary<string, int>();
        private readonly List<string> done = new List<string>();
        private readonly List<string> names = new List<string>();
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private float nextHeartbeat;
        private bool hushed;
        private bool summed;
        private bool listening;

        public ArcheryPlankSound(ArcheryCourse course, ArcheryPlankBoard board, IArcherySound sound, IHaptics haptics,
                                 IGameDataStore gameDataStore, GameFramework.World.EntityRegistry entityRegistry)
        {
            this.course = course; this.board = board; this.sound = sound; this.haptics = haptics; this.gameDataStore = gameDataStore;
            this.entityRegistry = entityRegistry;
        }

        public void Start()
        {
            if (course.IsShootOff == false)
            {
                return;
            }
            listening = true;
            board.Stepped += OnStepped;
            board.Fell += OnFell;
            board.Splashed += OnSplashed;
            board.Decided += OnDecided;
        }

        public void Dispose()
        {
            if (listening == false)
            {
                return;
            }
            board.Stepped -= OnStepped;
            board.Fell -= OnFell;
            board.Splashed -= OnSplashed;
            board.Decided -= OnDecided;
        }

        public void Tick()
        {
            if (listening == false)
            {
                return;
            }
            board.Refresh(Time.time);
            HearHeart(Time.time);
            HearSums();
            if (falling.Count == 0)
            {
                return;
            }
            names.Clear();
            names.AddRange(falling.Keys);
            foreach (var id in names)
            {
                int next = falling[id];
                bool alive = board.TryGet(id, out var line) && line.Fallen;
                while (alive && next < FallSounds.Length && line.FallAge >= FallSounds[next].at)
                {
                    sound.Play(FallSounds[next].sfx, VolumeOf(id));
                    next++;
                }
                falling[id] = next;
                if (alive == false || next >= FallSounds.Length) { done.Add(id); }
            }
            foreach (var id in done) { falling.Remove(id); }
            done.Clear();
        }

        //  합계가 뜨는 작은 소리.
        private void HearSums()
        {
            bool shown = board.IsSet && board.Showing && board.SumsShown;
            if (shown && summed == false) { sound.Play(ArcherySfx.Nice, 0.35f); }
            summed = shown;
        }

        //  모두의 발판이 벌어지기 직전의 정적에 한 번, 그리고 한 발이면 떨어질 수 있을 때 활을 당기는 동안 두근거린다.
        private void HearHeart(float now)
        {
            bool hush = board.Hush || board.AwaitsTop;
            if (hush && hushed == false) { sound.Play(ArcherySfx.Heartbeat); }
            hushed = hush;

            string me = gameDataStore.userEntityId;
            bool drawing = me != null && entityRegistry.Get(me)?.Get<ArcheryAim>()?.Drawing == true;
            if (drawing == false || board.TryGet(me, out var line) == false || line.Danger == false)
            {
                nextHeartbeat = 0f;
                return;
            }
            if (now >= nextHeartbeat)
            {
                nextHeartbeat = now + HeartbeatEvery;
                sound.Play(ArcherySfx.Heartbeat, 0.6f);
            }
        }

        private bool IsMe(string id) => id == gameDataStore.userEntityId;

        private float VolumeOf(string id) => IsMe(id) ? 1f : OthersVolume;

        private void OnStepped(int index)
        {
            bool mine = board.IsStepping(gameDataStore.userEntityId, index);
            //  누가 10점을 쏴서 모두 함께 벌어지는 박자는 내 것이 아니어도 크게 — 뚝 소리를 겹쳐 "쾅"으로 들리게 한다.
            if (board.IsTenPush(index))
            {
                sound.Play(ArcherySfx.Snap);
                sound.Play(ArcherySfx.Stretch3);
                if (mine) { haptics.Play(HapticPulse.DoubleTap); }
                return;
            }
            if (board.IsSet)
            {
                //  세트는 모든 칸이 한 번에 벌어진다 — "쩍" 한 번이면 된다.
                if (index > 0) { return; }
                sound.Play(ArcherySfx.Snap, board.IsKeySet ? 1f : 0.6f);
                sound.Play(ArcherySfx.Stretch3, mine ? 1f : OthersVolume);
                if (mine) { haptics.Play(board.IsKeySet ? HapticPulse.DoubleTap : HapticPulse.Light); }
                return;
            }
            sound.Play(Stretches[Mathf.Min(index, Stretches.Length - 1)], mine ? 1f : OthersVolume);
            if (mine)
            {
                haptics.Play(HapticPulse.Light);
            }
        }

        private void OnFell(string id) => falling[id] = 0;

        private void OnSplashed(string id)
        {
            sound.Play(ArcherySfx.Splash, IsMe(id) ? 1f : 0.7f);
            if (IsMe(id))
            {
                haptics.Play(HapticPulse.DoubleTap);
            }
        }

        private void OnDecided(string champion)
        {
            if (champion != null && IsMe(champion))
            {
                sound.Play(ArcherySfx.CliffWin);
                sound.Play(ArcherySfx.CliffRoar);
                return;
            }
            sound.Play(board.Wipeout ? ArcherySfx.Boo : ArcherySfx.TaDa);
        }
    }
}
