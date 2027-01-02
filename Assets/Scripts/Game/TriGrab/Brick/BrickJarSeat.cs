using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LOP
{
    /// <summary>장독 와장창 그림 사건. 소리 말고 다른 연출(관중·카메라·HUD)이 듣는다.</summary>
    public enum BrickJarHappening { Break, Miss, BigHit, BigBreak, Full, BurnOut, Finish, TowerLand }

    public struct BrickJarEvent
    {
        public BrickJarHappening Kind;
        public string EntityId;
        public bool Mine;
        /// <summary>깨진 층 수(Break).</summary>
        public int Floors;
        /// <summary>여러 층을 콤보를 이은 채 몇 번째로 터뜨렸나(Break). 한 층씩 깬 것은 0.</summary>
        public int Tier;
    }

    /// <summary>모든 자리가 함께 쓰는 것들.</summary>
    public sealed class BrickJarStage
    {
        public BrickJarLook Look;
        public BrickJarFx Fx;
        public BrickJarFeel Feel;
        public BrickWallArenaDecor Decor;
        public Action<BrickWallSfx, float, float> Sound;
        public Action<BrickJarEvent> Happened;
    }

    /// <summary>
    /// 한 자리: 장독대·망치·몸을 묶고, 상태가 바뀐 순간 "언제 무엇을"의 시간표를 짠다. 상태를 읽어 그리기만 한다.
    /// 뿌리(<see cref="Root"/>)는 선수가 -z, 화면 오른쪽이 +x.
    /// </summary>
    public sealed class BrickJarSeat
    {
        /// <summary>한 프레임에 이 자리가 알아야 하는 것.</summary>
        public struct Frame
        {
            public BrickMatch Match;
            public BrickPlayer Player;
            public GameObject Visual;
            /// <summary>그리는 틱(내 것은 예측, 남의 것은 보간). 모르면 NaN.</summary>
            public double Tick;
            /// <summary>판 여는 틱(머뭇거림을 재는 시작점).</summary>
            public long OpenTick;
            public float Now, Dt;
            /// <summary>입장 때 하늘에 떠 있는 높이.</summary>
            public float Sky;
            public bool Live, Over;
            /// <summary>남을 쳐다보느라 돌린 각도(도).</summary>
            public float Look;
            public Quaternion Eye;
            public Vector3 EyeForward;
        }

        private enum CueKind { Sound, Hit, Press, Pop, Burst, Clang, Whoosh, Bonk, FullPop, BigLast, BigBreak, Shower }

        /// <summary>시간표 한 줄.</summary>
        private struct Cue
        {
            public float At;
            public CueKind Kind;
            public int Dir, From, Count, Index, Answer;
            /// <summary>여러 층을 터뜨린 단계(0이면 한 층).</summary>
            public int Tier;
            public bool Mega => Tier > 0;
            public BrickWallSfx Sfx;
            public float Volume, Pitch;
            /// <summary>별이 찬 정도(0~1).</summary>
            public float Filled;
        }

        private const float Never = 99f;

        private readonly BrickJarStage shared;
        private readonly BrickSwingTracker tracker = new BrickSwingTracker();
        private readonly List<Cue> cues = new List<Cue>(24);
        private readonly bool mine;
        private readonly string id;
        private BrickSwingTracker.Swing swing;
        private readonly Color seatColor;
        private bool swung, swungBig, wasFull, wasWarm, wasDone, airborne, first = true;
        private float swingAt = -Never, blastAt = -Never, fullAt = Never * 1000f, swellAt = -Never, doneAt = -Never, frontAt = -Never, bigAt = -Never;
        private int swellFloors, restSide = 1, tapped, clock, weight;
        private long clockFuse;
        private float bleed, hop, reveal, lastBurstAt = -Never;
        private bool bigFront, rewound;

        public BrickJarSeat(BrickJarStage shared, Transform parent, BrickPlayer player, bool mine, bool shadows)
        {
            this.shared = shared;
            this.mine = mine;
            id = player.EntityId;
            Root = new GameObject("JarSeat_" + player.Seat).transform;
            Root.SetParent(parent, false);
            seatColor = TriGrabPalette.Seat(player.Seat);
            Tower = new BrickJarTower(shared.Look, shared.Fx, Root, seatColor, mine, shadows);
            Maul = new BrickJarMaul(shared.Look, Root, mine, shadows);
            Body = new BrickJarBody();
            Tower.Landed += OnTowerLanded;
            wasDone = player.Done;
        }

        public Transform Root { get; }
        public BrickJarTower Tower { get; }
        public BrickJarMaul Maul { get; }
        public BrickJarBody Body { get; }
        public bool Stunned { get; private set; }
        public bool LongStun { get; private set; }
        /// <summary>정답 보기가 켜진 정도(0~1).</summary>
        public float Reveal => reveal;
        /// <summary>머뭇거림 도움이 켜진 정도(0~1).</summary>
        public float Hint => bleed;
        /// <summary>망치가 다 찼거나 여러 층을 깨는 중 — 카메라가 한 걸음 물러난다.</summary>
        public bool Hyped { get; private set; }
        /// <summary>큰 장독을 얼마나 깼나(0~1) — 카메라가 그만큼 다가간다. 앞에 없으면 0.</summary>
        public float BigClose { get; private set; }
        /// <summary>아직 안 끝난 시간표가 있나(시험용).</summary>
        public bool Busy => cues.Count > 0;
        /// <summary>이번 프레임에 새로 쳤나 — 고개 돌리기를 멈춘다.</summary>
        public bool JustSwung { get; private set; }

        /// <summary>이 선수가 지금 풀 문제의 글자가 눈앞에 있나. 안 떴거나 아직 높은 데서 내려오는 중이면 답을 받지 않는다.</summary>
        public bool Asks(BrickPlayer p) => !Stunned && Tower.WordsInSight && Tower.Floor == p.Idx && Tower.MissHere == p.MissHere;

        public void Step(in Frame f)
        {
            var p = f.Player;
            var sequence = f.Match.Sequence;
            int height = f.Match.Height;
            Stunned = !f.Over && BrickWallStunFx.IsStunned(p.StunUntilTick, f.Tick);
            LongStun = Stunned && BrickJarRead.IsLongStun(p);

            JustSwung = tracker.Detect(p, out var fresh);
            if (JustSwung) OnSwing(fresh, p, f.Now);
            WatchCharge(p, f);
            RunCues(sequence, height, p, f.Now);
            Sync(sequence, p, height, f.Now);
            if (p.Done && !wasDone && !Pending()) Finish(f.Now);
            Land(f.Sky);
            Draw(f, sequence, p);
            first = false;
        }

        // ── 상태가 바뀐 순간 ───────────────────────────────

        private void OnSwing(in BrickSwingTracker.Swing fresh, BrickPlayer p, float now)
        {
            swing = fresh;
            swung = true;
            swingAt = now;
            restSide = BrickJarShape.Side(fresh.Dir);
            swungBig = fresh.BigHit || BrickConfig.IsBigFloor(fresh.From);
            Maul.BeginSwing();
            if (!fresh.Ok) PlanMiss(now, fresh);
            else if (swungBig) PlanBig(now, fresh);
            else if (fresh.Mega) PlanMega(now, fresh);
            else if (fresh.Broken > 0) PlanHit(now, fresh, p);
        }

        private void PlanHit(float now, in BrickSwingTracker.Swing s, BrickPlayer p)
        {
            int charge = p.Charge;
            float at = Mathf.Max(now + BrickJarTiming.Hit, lastBurstAt + 0.02f);
            lastBurstAt = at;
            float filled = charge / (float)BrickConfig.StarsAt(p.Combo);
            Add(new Cue { At = at, Kind = CueKind.Hit, Dir = s.Dir, Index = charge, Filled = filled });
            Add(new Cue { At = at, Kind = CueKind.Burst, Dir = s.Dir, From = s.From, Count = s.Broken });
            if (!mine) return;
            Say(at, BrickWallSfx.Pyong, 0.7f, 0.92f + 0.28f * filled);
            Say(at, CrackOf(Random.Range(0, 3)), 0.75f, 1f + 0.22f * filled);
            if (charge > 0) Say(at, BrickWallSfx.Tick, 0.55f, Mathf.Pow(1.122f, 8f * filled));
        }

        private void PlanMega(float now, in BrickSwingTracker.Swing s)
        {
            float hit = now + BrickJarTiming.Hit;
            float boom = Mathf.Max(now + (mine ? BrickJarTiming.BoomAt(s.Tier) : BrickJarTiming.OthersBoom), lastBurstAt + 0.02f);
            lastBurstAt = boom;
            swellAt = hit;
            swellFloors = Mathf.Min(s.Broken, BrickConfig.MaxSmashFloors);
            blastAt = boom;
            if (mine)
            {
                Say(now, BrickWallSfx.Suck, 0.5f, 1f);
                Add(new Cue { At = hit, Kind = CueKind.Press, Dir = s.Dir });
                Say(hit, BrickWallSfx.Pyong, 0.9f, 0.62f);
                Say(hit, BrickWallSfx.Knock, 0.9f, 0.6f);
                //  꾹 눌렀다가 아래부터 한 층씩, 음이 올라가며.
                for (int k = 0; k < swellFloors; k++)
                {
                    float at = now + BrickJarTiming.FirstPop + k * BrickJarTiming.PopGap;
                    Add(new Cue { At = at, Kind = CueKind.Pop, Dir = s.Dir, From = s.From, Index = k });
                    Say(at, CrackOf(k), 0.95f, 0.85f * Mathf.Pow(1.122f, k * 2));
                    Say(at, BrickWallSfx.Knock, 0.5f, 0.8f + k * 0.2f);
                }
            }
            Add(new Cue { At = boom, Kind = CueKind.Burst, Dir = s.Dir, From = s.From, Count = s.Broken, Tier = s.Tier });
            if (!mine) return;
            Say(boom, BrickWallSfx.Mega, 1f, 1f);
            //  콤보를 이을수록 반짝이는 소리가 높아지고, 둘째부터 낮은 쿵이 겹친다.
            Say(boom + 0.03f, BrickWallSfx.Shine, 0.55f + 0.12f * s.Tier, Mathf.Pow(1.122f, 2f * (s.Tier - 1)));
            if (s.Tier > 1) Say(boom + 0.01f, BrickWallSfx.Boom, 0.6f + 0.2f * (s.Tier - 1), 1f);
            for (int k = 0; k < swellFloors; k++) Say(boom + 0.02f + k * 0.03f, CrackOf(k), 0.7f, 0.8f + k * 0.16f);
            Say(boom + 0.2f, BrickWallSfx.Cheer, 0.5f + 0.2f * s.Tier, 1f);
        }

        private void PlanBig(float now, in BrickSwingTracker.Swing s)
        {
            bigAt = now;
            if (!s.BigBroke)
            {
                Add(new Cue { At = now + 0.01f, Kind = CueKind.Hit, Dir = s.Dir, Index = -1 });
                return;
            }
            lastBurstAt = now + (mine ? BrickJarTiming.BigHush : 0.02f);
            blastAt = lastBurstAt;
            if (mine)
            {
                Add(new Cue { At = now + 0.01f, Kind = CueKind.BigLast, Dir = s.Dir });
                Say(now + 0.01f, BrickWallSfx.Knock, 1f, 1.25f);
                Say(now + 0.01f, BrickWallSfx.Suck, 1f, 0.8f);
            }
            Add(new Cue { At = lastBurstAt, Kind = CueKind.BigBreak, Dir = s.Dir, From = s.From, Count = s.Broken });
            if (!mine) return;
            Say(lastBurstAt, BrickWallSfx.Mega, 1f, 0.82f);
            Say(lastBurstAt + 0.05f, BrickWallSfx.Coins, 0.9f, 1f);
            Say(lastBurstAt + 0.1f, BrickWallSfx.Cheer, 0.8f, 1f);
        }

        private void PlanMiss(float now, in BrickSwingTracker.Swing s)
        {
            Tell(BrickJarHappening.Miss);
            Add(new Cue { At = now + BrickJarTiming.Hit, Kind = CueKind.Clang, Dir = s.Dir });
            if (!mine)
            {
                Say(now + BrickJarTiming.Hit, BrickWallSfx.ClangFar, BrickWallAudio.FarVolume, 1f);
                return;
            }
            Say(now + BrickJarTiming.Hit, BrickWallSfx.Clang, 0.75f, 0.62f);
            Say(now + BrickJarTiming.Fly, BrickWallSfx.Whoosh, 0.5f, 1f);
            PlanBonk(now + BrickJarTiming.Bonk, false);
            if (s.LongStun) PlanBonk(now + BrickJarTiming.SecondBonk, true);
            Say(now + (s.LongStun ? BrickJarTiming.SecondBonk : BrickJarTiming.Bonk) + 0.26f, BrickWallSfx.Knock, 0.4f, 1.2f);
        }

        private void PlanBonk(float at, bool second)
        {
            Add(new Cue { At = at, Kind = CueKind.Bonk });
            Say(at, BrickWallSfx.Bonk, 0.85f, second ? 0.84f : 1f);
            Say(at, BrickWallSfx.Thud, 0.6f, 1.5f);
        }

        //  다 참·식음은 치는 순간이 아니라 값이 바뀐 순간으로 안다(식는 것은 시간이 지나서 생긴다).
        private void WatchCharge(BrickPlayer p, in Frame f)
        {
            bool full = BrickJarRead.IsFull(p, f.Tick) && !p.Done;
            bool warm = BrickJarRead.Combo(p, f.Tick) > 0;
            if (full && !wasFull)
            {
                fullAt = f.Now;
                Add(new Cue { At = f.Now + BrickJarTiming.FullDelay, Kind = CueKind.FullPop });
                if (mine && !first)
                    for (int k = 0; k < p.Charge; k++) Say(f.Now + BrickJarTiming.FullDelay + k * BrickJarTiming.FullStep, BrickWallSfx.Tick, 0.7f, 1.6f * Mathf.Pow(1.11f, k));
            }
            if (!full) fullAt = Never * 1000f;
            bool cooled = wasWarm && !warm && p.Combo > 0;
            if (cooled)
            {
                Tell(BrickJarHappening.BurnOut);
                if (mine)
                {
                    shared.Sound?.Invoke(BrickWallSfx.Fizz, 0.7f, 1f);
                    for (int i = 0; i < 12; i++)
                        shared.Fx.Puff(Maul.HeadAt, Vector3.up * Random.Range(0.6f, 1.6f) + Random.insideUnitSphere * 0.4f, 0.45f, 0.6f);
                }
            }
            wasFull = full;
            wasWarm = warm;
        }

        // ── 시간표 ────────────────────────────────────────

        private void Add(in Cue cue) => cues.Add(cue);

        private void Say(float at, BrickWallSfx sfx, float volume, float pitch) =>
            cues.Add(new Cue { At = at, Kind = CueKind.Sound, Sfx = sfx, Volume = volume, Pitch = pitch });

        private static BrickWallSfx CrackOf(int k) => BrickWallSfx.Crack0 + k % 3;

        private void RunCues(BrickSequence sequence, int height, BrickPlayer p, float now)
        {
            //  넣은 차례대로 본다 — 같은 때의 것은 짠 순서로 일어난다.
            for (int i = 0; i < cues.Count; i++)
            {
                if (cues[i].At > now) continue;
                var cue = cues[i];
                cues.RemoveAt(i--);
                Do(cue, sequence, height, p, now);
            }
        }

        private void Do(in Cue c, BrickSequence sequence, int height, BrickPlayer p, float now)
        {
            int side = BrickJarShape.Side(c.Dir);
            var feel = shared.Feel;
            switch (c.Kind)
            {
                case CueKind.Sound:
                    shared.Sound?.Invoke(c.Sfx, c.Volume, c.Pitch);
                    break;
                case CueKind.Hit when c.Index < 0:
                    Tower.HitBig(c.Dir, Hurt(p));
                    Tell(BrickJarHappening.BigHit);
                    if (!mine) break;
                    float hurt = Hurt(p);
                    Flash(c.Dir, true, 0.9f + 0.5f * hurt, now);
                    shared.Sound?.Invoke(BrickWallSfx.Pyong, 0.5f, 0.85f + 0.35f * hurt);
                    shared.Sound?.Invoke(BrickWallSfx.Knock, 0.95f, 0.75f + 0.45f * hurt);
                    shared.Sound?.Invoke(BrickWallSfx.Coin0 + p.BigHp % 3, 0.25f, 0.95f + 0.3f * hurt);
                    //  연타하는 동안 화면이 멈추거나 크게 흔들리면 버벅여 보인다 — 센 것은 마지막 한 대에 몰아 둔다.
                    feel.AddShake(0.2f + 0.12f * hurt);
                    feel.AddPunch(0.16f + 0.26f * hurt);
                    if (hurt > 0.8f) shared.Fx.Focus(0.3f);
                    break;
                case CueKind.BigLast:
                    Tower.ShakeBig(1f);
                    Flash(c.Dir, true, 1.05f, now);
                    shared.Fx.Focus(0.8f);
                    feel.Pause(BrickJarTiming.BigHush);
                    break;
                case CueKind.Hit:
                    if (!mine) break;
                    Flash(c.Dir, false, 0.8f + 0.4f * c.Filled, now);
                    feel.Pause(0.03f);
                    feel.AddPunch(0.22f);
                    feel.AddShake(0.12f);
                    shared.Fx.Pull(Root.TransformPoint(new Vector3(side * 0.5f, BrickJarShape.Pedestal + 0.35f, -0.5f)),
                        Root.TransformPoint(new Vector3(side * 1.05f, 0.65f, -1.64f)), 6 + Mathf.RoundToInt(16f * c.Filled), BrickWallLook.Hex("#ffb52e"));
                    break;
                case CueKind.Press:
                    Tower.Press();
                    Flash(c.Dir, false, 1.5f, now);
                    feel.AddShake(0.3f);
                    break;
                case CueKind.Pop:
                    Tower.Pop(c.Index, Tower.Broken(sequence, c.From, c.Index)?.Answer ?? c.Dir, c.Dir);
                    feel.AddShake(0.3f + c.Index * 0.1f);
                    break;
                case CueKind.Burst:
                    Burst(c, sequence, height, p);
                    break;
                case CueKind.BigBreak:
                    Tower.BreakBig();
                    shared.Fx.Rainbow(Root, mine, BrickJarTiming.RainbowAt(p.Combo));
                    ShowFloor(c.From + c.Count, sequence, height, p, now);
                    Tell(BrickJarHappening.BigBreak);
                    if (!mine) break;
                    feel.AddKick(1f);
                    feel.AddShake(1.2f);
                    feel.AddPunch(1f);
                    feel.Pause(0.09f);
                    Crowd(p, 1.5f, 2.4f, now);
                    break;
                case CueKind.Clang:
                    Tower.FlySmall(c.Dir, Tower.SmallJarAt(c.Dir), false, 0.8f);
                    shared.Fx.Sparks(Root.TransformPoint(new Vector3(side * 1.5f, BrickJarShape.Pedestal + 0.4f, -0.45f)), mine ? 26 : 6, 7f, BrickWallLook.Hex("#ffe08a"));
                    if (mine) feel.AddShake(0.4f);
                    break;
                case CueKind.Bonk:
                    shared.Fx.Sparks(Root.TransformPoint(Body.At + Vector3.up * BrickJarPath.Tall), 16, 4.5f, BrickWallLook.Hex("#ffd640"));
                    feel.AddShake(0.75f);
                    feel.AddPunch(0.5f);
                    break;
                case CueKind.Shower:
                    shared.Fx.Shower(Root, seatColor);
                    break;
                case CueKind.FullPop:
                    if (!wasFull) break;
                    Maul.FullPop();
                    Tell(BrickJarHappening.Full);
                    if (!mine) break;
                    shared.Fx.Shock(Maul.HeadAt, true);
                    shared.Fx.Sparks(Maul.HeadAt, 40, 7f, BrickWallLook.Hex("#ffb52e"));
                    shared.Sound?.Invoke(BrickWallSfx.Full, 0.9f, 1f);
                    shared.Sound?.Invoke(BrickWallSfx.Thud, 0.7f, 1.3f);
                    shared.Decor?.Cheer(0.6f);
                    feel.AddShake(0.4f);
                    feel.Pause(0.05f);
                    feel.AddPunch(0.4f);
                    break;
            }
        }

        private void Flash(int dir, bool big, float power, float now)
        {
            int side = BrickJarShape.Side(dir);
            var at = BrickJarPath.FlashPoint(side, big);
            Maul.Flash(at, power, now);
            shared.Fx.Impact(Root, at, side, power);
        }

        private void Burst(in Cue c, BrickSequence sequence, int height, BrickPlayer p)
        {
            //  남의 선수는 멈췄다 돌아오면 여러 층이 한꺼번에 올 수 있다 — 조각은 한 번에 깰 수 있는 층 몫까지만.
            int floors = Mathf.Min(c.Count, BrickConfig.MaxSmashFloors);
            Tower.Burst(sequence, c.From, floors, c.Dir, c.Mega);
            ShowFloor(c.From + c.Count, sequence, height, p, c.At);
            Tell(BrickJarHappening.Break, c.Count, c.Tier);
            if (!mine || !c.Mega) return;
            shared.Fx.Blast(Root, floors, c.Tier);
            shared.Feel.AddKick(0.5f + 0.15f * c.Tier);
            shared.Feel.AddShake(0.8f + 0.12f * c.Tier);
            shared.Feel.AddPunch(0.95f + 0.12f * c.Tier);
            Crowd(p, 1.2f + 0.4f * c.Tier, 2.4f, c.At);
        }

        private void Crowd(BrickPlayer p, float cheer, float seconds, float now)
        {
            shared.Decor?.Cheer(cheer);
            shared.Decor?.StartWave(p.Seat, SeatCount, seconds, now);
        }

        /// <summary>앉은 선수 수(관중 파도가 자리 각도를 재는 데 쓴다).</summary>
        public int SeatCount { get; set; } = 1;

        // ── 상태와 그림 맞추기 ─────────────────────────────

        private bool Pending()
        {
            for (int i = 0; i < cues.Count; i++)
                if (cues[i].Kind == CueKind.Burst || cues[i].Kind == CueKind.BigBreak) return true;
            return false;
        }

        //  곧 깨질 층까지 셈한, 지금 시간표가 끝났을 때의 층.
        private int PlannedFloor()
        {
            int floor = Tower.Floor;
            for (int i = 0; i < cues.Count; i++)
                if (cues[i].Kind == CueKind.Burst || cues[i].Kind == CueKind.BigBreak) floor = Mathf.Max(floor, cues[i].From + cues[i].Count);
            return floor;
        }

        //  서버가 되돌렸거나(층이 되살아남) 건너뛴 층이 있으면 연출 없이 바로 맞춘다.
        private void Sync(BrickSequence sequence, BrickPlayer p, int height, float now)
        {
            if (PlannedFloor() != p.Idx)
            {
                if (Tower.Floor >= 0)
                {
                    cues.Clear();
                    lastBurstAt = -Never;
                    swellAt = -Never;
                    Tower.Settle();
                    rewound = true;
                }
                ShowFloor(p.Idx, sequence, height, p, now);
                return;
            }
            if (!Pending()) ShowFloor(p.Idx, sequence, height, p, now);
        }

        private void ShowFloor(int floor, BrickSequence sequence, int height, BrickPlayer p, float now)
        {
            var cell = floor == p.Idx ? BrickJarRead.Shown(sequence, p, Stunned) : sequence.At(floor, 0);
            Tower.Show(floor, height, cell, floor != p.Idx ? 0 : Stunned ? Mathf.Max(0, p.MissHere - 1) : p.MissHere);
            bool big = cell != null && cell.Big;
            if (big && !bigFront)
            {
                frontAt = now;
                tapped = 0;
            }
            bigFront = big;
        }

        private void Finish(float now)
        {
            wasDone = true;
            doneAt = now;
            shared.Fx.Confetti(Root.position + Vector3.up * 2f, mine ? 130 : 60, seatColor);
            if (mine)
            {
                shared.Fx.Finale(Root, seatColor);
                for (int k = 0; k < 4; k++) Add(new Cue { At = now + 0.15f + k * 0.28f, Kind = CueKind.Shower });
            }
            shared.Decor?.Cheer(mine ? 1.5f : 0.4f);
            if (mine)
            {
                Say(now, BrickWallSfx.Finish, 0.9f, 1f);
                Say(now + 0.1f, BrickWallSfx.Cheer, 1f, 1f);
            }
            Tell(BrickJarHappening.Finish);
        }

        //  입장 때 하늘에서 떨어지는 탑. 떠 있는 것을 본 자리만 "쿵"을 낸다(늦게 들어온 사람에겐 이미 서 있다).
        private void Land(float sky)
        {
            if (sky > 0f)
            {
                airborne = true;
                return;
            }
            if (!airborne) return;
            airborne = false;
            Tower.LandFromSky();
            shared.Fx.Land(Root, mine);
            shared.Sound?.Invoke(mine ? BrickWallSfx.Thud : BrickWallSfx.ThudFar, mine ? 1f : 0.6f, 1f);
            Tell(BrickJarHappening.TowerLand);
        }

        private void OnTowerLanded()
        {
            shared.Fx.Land(Root, mine);
            if (!mine) return;
            shared.Sound?.Invoke(BrickWallSfx.Thud, 1f, 0.8f);
            shared.Sound?.Invoke(BrickWallSfx.Knock, 0.7f, 0.5f);
            shared.Feel.AddKick(1.15f);
            shared.Feel.AddShake(1.15f);
        }

        private void Tell(BrickJarHappening kind, int floors = 0, int tier = 0) =>
            shared.Happened?.Invoke(new BrickJarEvent { Kind = kind, EntityId = id, Mine = mine, Floors = floors, Tier = tier });

        // ── 그리기 ────────────────────────────────────────

        private static float Hurt(BrickPlayer p) => Mathf.Clamp01(1f - p.BigHp / (float)BrickConfig.BigHits);

        private void Draw(in Frame f, BrickSequence sequence, BrickPlayer p)
        {
            float e = f.Now - swingAt;
            int charge = BrickJarRead.Charge(p, f.Tick);
            bool full = wasFull, big = Tower.IsBigFront;
            bool missed = swung && !swing.Ok && Stunned;
            Hyped = full || swung && swing.Mega && e < BrickJarTiming.BoomAt(swing.Tier);

            float left = f.Live && !Pending() ? BrickJarRead.FuseSeconds(p, f.Tick) : float.PositiveInfinity;
            TickClock(left, p.FuseUntilTick);
            Help(f, p, big);
            Demo(f, p, big, out float near, out float tap);
            //  마지막 한 대 뒤 터지기를 기다리는 동안: 규칙은 이미 다음 층이라 남은 횟수가 도로 가득이다.
            float hurt = big && Pending() ? 1f : Hurt(p);
            Tower.SetBigHurt(hurt);
            BigClose = big && !p.Done ? hurt : 0f;
            Tower.Step(new BrickJarTower.Mood
            {
                Time = f.Now, Dt = f.Dt, Sky = f.Sky,
                GlowFrom = full ? fullAt + BrickJarTiming.FullDelay : Never * 1000f,
                SwellFrom = swellAt, SwellFloors = swellFloors, GlowFloors = full ? BrickConfig.SmashFloorsAt(p.Combo) : 0,
                ShowWords = mine && !p.Done,
                Fuse = BrickJarRead.Combo(p, f.Tick) > 0 && p.FuseUntilTick >= 0 ? BrickJarRead.FuseLeft(p, f.Tick) : 0f,
                Rush = BrickJarRead.Rush(left), Stage = BrickConfig.FuseStage(BrickJarRead.Combo(p, f.Tick)),
                Bleed = bleed, Hop = hop, Reveal = reveal,
                IronSide = missed && e >= BrickJarTiming.Hit ? swing.Dir : -1, IronSince = e - BrickJarTiming.Hit,
            });

            Body.Attach(f.Visual);
            Body.Step(new BrickJarBody.Pose
            {
                Time = f.Now, Since = e, Side = restSide, Swung = swung, Mega = swing.Mega, Stunned = missed, LongStun = LongStun,
                Done = p.Done && wasDone, SinceDone = f.Now - doneAt, SinceBlast = Mathf.Max(0f, f.Now - blastAt), Demo = near, Look = Stunned ? 0f : f.Look, Mine = mine,
            }, Root);
            Maul.Step(new BrickJarMaul.Pose
            {
                Time = f.Now, Dt = f.Dt, Since = swung ? e : Never, Side = restSide, Ok = swing.Ok || !swung, Mega = swing.Mega, Hold = mine && swing.Mega ? BrickJarTiming.BoomAt(swing.Tier) - BrickJarTiming.Boom : 0f, Big = swungBig,
                LongStun = LongStun, Stunned = missed, Done = p.Done && wasDone, BigFront = big, Charge = charge, Full = full, Need = BrickJarRead.Stars(p, f.Tick), Weight = ShownWeight(p, f),
                FuseLeft = BrickJarRead.FuseLeft(p, f.Tick), DemoNear = near, DemoTap = tap, BodyAt = Body.At, BodyTurn = Body.Turn,
            }, f.Eye, f.EyeForward);
            Body.HoldHammer(Maul, Root);
        }

        //  쇠테는 쾅 소리와 함께 조여지고, 콤보가 끊기면 튕겨 나간다. 그 사이(망치가 닿아 터지기 전)에는 앞의 모습 그대로.
        private int ShownWeight(BrickPlayer p, in Frame f)
        {
            if (p.Done) return weight;
            int want = BrickJarRead.HammerWeight(p, f.Tick);
            if (rewound)
            {
                rewound = false;
                return weight = want;
            }
            if (want > weight && Pending()) return weight;
            if (want < weight && !first) shared.Fx.Unband(Root, mine, Maul);
            if (want > weight && mine && !first)
            {
                Maul.Tighten();
                shared.Sound?.Invoke(BrickWallSfx.Clang, 0.55f, want == 1 ? 1.25f : 1f);
                shared.Fx.Sparks(Maul.HeadAt, 22, 6f, BrickWallLook.Hex("#ffe08a"));
            }
            return weight = want;
        }

        //  콤보가 식기 직전 세 번 똑딱, 갈수록 높게.
        private void TickClock(float left, long fuse)
        {
            if (!mine) return;
            if (fuse != clockFuse) clock = 0;
            clockFuse = fuse;
            int step = BrickJarRead.Clock(left);
            if (step > clock) shared.Sound?.Invoke(BrickWallSfx.Clock, 0.45f + 0.12f * step, 0.9f + 0.12f * step);
            clock = Mathf.Max(clock, step);
        }

        //  쉬운 층에서 머뭇거리면 글씨 색이 번지고 정답이 들썩인다. 기절하면 방금 문제의 정답이 빛난다. 내 탑만.
        private void Help(in Frame f, BrickPlayer p, bool big)
        {
            if (!mine) return;
            bool hint = f.Live && !big && !Pending() && Hesitates(p, f.OpenTick, f.Tick);
            bleed = Mathf.MoveTowards(bleed, hint ? 1f : 0f, f.Dt * (hint ? 2.5f : 8f));
            hop = bleed;
            bool show = Stunned && swung && !swing.Ok && f.Now - swingAt > BrickJarTiming.Fly;
            reveal = show ? Mathf.MoveTowards(reveal, 1f, f.Dt * 8f) : 0f;
        }

        /// <summary>쉬운 층에서 1.5초 넘게 아무것도 안 하고 있나.</summary>
        public static bool Hesitates(BrickPlayer p, long openTick, double tick)
        {
            if (double.IsNaN(tick) || openTick == long.MaxValue || p.Done || p.Idx >= BrickJarTiming.HelpFloors) return false;
            long from = Math.Max(openTick, Math.Max(p.LastTick, p.StunUntilTick));
            return (tick - from) * BrickConfig.TickSeconds >= BrickJarTiming.HesitateSeconds;
        }

        //  큰 장독 앞에서 가만히 있으면 캐릭터가 톡톡 두 번 쳐 보인다.
        private void Demo(in Frame f, BrickPlayer p, bool big, out float near, out float tap)
        {
            near = tap = 0f;
            if (!mine || !big || !f.Live || Pending()) return;
            float since = f.Now - Mathf.Max(frontAt + 0.42f, bigAt + 1f);
            if (since < 0f) return;
            const float Period = 1.45f, First = 0.26f, Second = 0.50f;
            int round = Mathf.FloorToInt(since / Period);
            float k = since - round * Period;
            near = Mathf.Clamp01(k / 0.18f) * Mathf.Clamp01((0.95f - k) / 0.25f);
            tap = Mathf.Max(BrickJarPath.Tap(k - First), BrickJarPath.Tap(k - Second));
            int done = round * 2 + (k >= Second ? 2 : k >= First ? 1 : 0);
            if (done <= tapped) return;
            tapped = done;
            var at = BrickJarPath.FlashPoint(restSide, true);
            shared.Fx.Impact(Root, at, restSide, 0.8f);
            shared.Fx.Sparks(Root.TransformPoint(at), 9, 4f, BrickJarInk.Of(1));
            Tower.ShakeBig(0.8f);
            shared.Sound?.Invoke(BrickWallSfx.Knock, 0.45f, 1.1f);
        }

        public void Destroy()
        {
            Body.Release();
            Maul.Destroy();
            Tower.Landed -= OnTowerLanded;
            Tower.Destroy();
            //  판을 나갈 때는 장면이 먼저 사라져 Root가 이미 없다.
            if (Root != null) BrickWallLook.Kill(Root.gameObject);
        }
    }
}
