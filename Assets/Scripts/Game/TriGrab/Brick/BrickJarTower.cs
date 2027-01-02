using LOP.TriGrab.Brick;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LOP
{
    /// <summary>
    /// 한 자리의 장독대: 받침, 쌓인 장독과 좌우 작은 장독, 큰 장독, 글자. 무엇을 보일지와 언제 깨질지는 <see cref="BrickJarSeat"/>가 정한다.
    /// ★ 글자는 내 탑(mine)에만 만든다 — 모두 같은 순서로 풀어서 남의 글자가 보이면 답이 샌다.
    /// </summary>
    public sealed class BrickJarTower
    {
        private const float H = BrickJarShape.JarHeight, Ped = BrickJarShape.Pedestal, BigH = BrickJarShape.BigHeight;
        private const float BigMiddle = BigH * 0.47f;
        private static readonly int GlowId = Shader.PropertyToID("_Glow"), TintId = Shader.PropertyToID("_FxTint");
        private static readonly int FillId = Shader.PropertyToID("_Fill"), FlashId = Shader.PropertyToID("_Flash"), PlateId = Shader.PropertyToID("_Plate");
        private static readonly Color PlateDark = new Color(0.05f, 0.035f, 0.08f, 1f);
        private static readonly int OnId = Shader.PropertyToID("_On"), OffId = Shader.PropertyToID("_Off"), SizeId = Shader.PropertyToID("_Size");
        //  다섯 답 색과 헷갈리지 않게 빨강까지는 안 간다.
        private static readonly Color FrameCalm = new Color(1.6f, 1.1f, 0.3f, 1f), FrameRush = new Color(2.6f, 0.75f, 0.1f, 1f);
        private static readonly Color AnswerGold = new Color(1f, 0.82f, 0.25f, 1f);

        /// <summary>한 층: 가운데 장독과 좌우 작은 장독.</summary>
        private sealed class Row
        {
            public Transform Jar;
            public MeshRenderer JarRenderer;
            public readonly Transform[] Small = new Transform[2];
            public readonly MeshRenderer[] SmallRenderer = new MeshRenderer[2];
            public bool Painted;
        }

        /// <summary>한 프레임에 탑을 어떻게 비출지.</summary>
        public struct Mood
        {
            public float Time, Dt;
            /// <summary>망치가 다 찼고 깨질 층들이 달아오른 정도의 기준 시각(없으면 큰 값).</summary>
            public float GlowFrom;
            /// <summary>깨질 층이 속에서부터 환해지기 시작한 때와 층 수.</summary>
            public float SwellFrom;
            public int SwellFloors;
            /// <summary>별이 다 찼을 때 달아오를 층 수.</summary>
            public int GlowFloors;
            public bool ShowWords;
            /// <summary>글자판 테두리에 남은 시간(0이면 끔).</summary>
            public float Fuse;
            /// <summary>곧 식어 촉박한 정도(0~1)와 콤보를 이은 채 터뜨린 횟수 — 테두리가 달아오르고 두꺼워진다.</summary>
            public float Rush;
            public int Stage;
            /// <summary>글씨 색이 번진 정도, 정답 장독이 들썩이는 정도, 빛나는 정도(0~1).</summary>
            public float Bleed, Hop, Reveal;
            /// <summary>무쇠로 드러난 작은 장독(-1 없음)과 그 뒤 흐른 시간.</summary>
            public int IronSide;
            public float IronSince;
            /// <summary>입장 때 떠 있는 높이.</summary>
            public float Sky;
        }

        private readonly BrickJarLook look;
        private readonly BrickJarFx fx;
        private readonly Transform stage, stack, big, core, bigWhole, bigSplit, hue, heat;
        private readonly MeshFilter hueFilter;
        private readonly MeshRenderer hueRenderer;
        private static readonly int HueId = Shader.PropertyToID("_BaseColor");
        private readonly bool mine;
        private readonly Color seatColor;
        private readonly Row[] rows = new Row[BrickJarShape.VisibleJars];
        /// <summary>내 큰 장독만 조각으로 벌어진다. 남의 것은 늘 통째라 null.</summary>
        private readonly Transform[] bigPieces;
        private readonly bool[] bigGone;
        private readonly MeshRenderer plate;
        private readonly MeshRenderer[] smallPlates = new MeshRenderer[2];
        private readonly BrickWallFace word;
        private readonly BrickWallFace[] smallWords = new BrickWallFace[2];
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        private BrickCell cell;
        private int floor = -1, height;
        private bool bigShown, wordsShown, plateGone;
        private float drop, dropSpeed, dropPull, hang, squash, bigShake, lean, leanSpeed, shove;
        private bool heavyLanding;

        public BrickJarTower(BrickJarLook look, BrickJarFx fx, Transform stage, Color seatColor, bool mine, bool shadows)
        {
            this.look = look;
            this.fx = fx;
            this.stage = stage;
            this.mine = mine;
            this.seatColor = seatColor;
            BuildStand(shadows);

            stack = Node("Stack", stage);
            for (int i = 0; i < rows.Length; i++)
            {
                var row = new Row { Jar = Part("Jar", stack, look.Jar, look.CenterGlaze, shadows) };
                row.JarRenderer = row.Jar.GetComponent<MeshRenderer>();
                for (int side = 0; side < 2; side++)
                {
                    row.Small[side] = Part("SmallJar", stack, look.SmallJar, look.SmallGlaze, shadows && mine);
                    row.SmallRenderer[side] = row.Small[side].GetComponent<MeshRenderer>();
                }
                rows[i] = row;
            }

            //  큰 장독은 평소엔 한 덩어리로 그리고, 내 것만 두드리는 순간 조각으로 바꿔 틈을 벌린다.
            big = Node("Big", stack);
            bigGone = new bool[look.BigPieces.Length];
            bigWhole = Part("Whole", big, look.BigWhole, look.BigGlaze, shadows);
            if (mine)
            {
                bigSplit = Node("Split", big);
                bigPieces = new Transform[look.BigPieces.Length];
                for (int i = 0; i < bigPieces.Length; i++)
                    bigPieces[i] = Part("Piece", bigSplit, look.BigPieces[i].Mesh, look.BigGlaze, shadows);
                Split(false);
                hue = Part("CoreHue", big, look.CoreHues[0], look.CoreHue, false);
                hueFilter = hue.GetComponent<MeshFilter>();
                hueRenderer = hue.GetComponent<MeshRenderer>();
                hue.gameObject.SetActive(false);
                heat = Part("CoreHeat", big, look.Quad, look.CoreHeat, false);
                heat.gameObject.SetActive(false);
            }
            core = Part("Core", big, look.Core, look.CoreGlow, false);
            big.gameObject.SetActive(false);

            if (!mine) return;
            plate = Part("Plate", stack, look.Plate, look.PlateFrame, false).GetComponent<MeshRenderer>();
            plate.transform.localPosition = new Vector3(0f, Ped + H * 0.5f, 0f);
            word = Words("Word", new Vector3(0f, Ped + H * 0.5f - 0.005f, -BrickJarShape.JarRadius - 0.05f), 1.05f);
            for (int side = 0; side < 2; side++)
            {
                smallPlates[side] = Part("SmallPlate", rows[0].Small[side], look.SmallPlate, look.SmallPlateFrame, false).GetComponent<MeshRenderer>();
                smallWords[side] = Words("SmallWord", Vector3.zero, 0.85f);
            }
        }

        /// <summary>달아오른 층 수(시험용).</summary>
        public int Glowing { get; private set; }
        /// <summary>탑이 막 내려앉았다(여러 층·큰 장독처럼 크게 무너진 뒤에만).</summary>
        public event System.Action Landed;

        /// <summary>아직 내려앉는 높이(m).</summary>
        public float Drop => drop;
        public bool IsBigFront => cell != null && cell.Big;
        public BrickCell Cell => cell;
        public int Floor => floor;
        /// <summary>보이는 문제가 이 층에서 몇 번 틀린 뒤의 것인가.</summary>
        public int MissHere { get; private set; }
        /// <summary>문제 글자가 지금 보이나.</summary>
        public bool WordsShown => wordsShown;
        public bool PrepareWords(string letters) => word == null || word.Prepare(letters);
        //  세 층 넘게 떠 있으면 가로 화면 위로 벗어난다.
        public bool WordsInSight => wordsShown && drop <= 2f * H + 0.01f;

        /// <summary>글자를 그리는 판의 수(시험용 — 남의 탑은 0이어야 한다).</summary>
        public int WordCount => (word != null ? 1 : 0) + (smallWords[0] != null ? 1 : 0) + (smallWords[1] != null ? 1 : 0);
        /// <summary>글자판 틀의 수(시험용).</summary>
        public int PlateCount => (plate != null ? 1 : 0) + (smallPlates[0] != null ? 1 : 0) + (smallPlates[1] != null ? 1 : 0);

        /// <summary>작은 장독의 월드 자리(손가락 판정·효과).</summary>
        public Vector3 SmallJarAt(int side) => rows[0].Small[side].position;

        private static Transform Node(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static Transform Part(string name, Transform parent, Mesh mesh, Material material, bool shadows)
        {
            var go = BrickWallLook.MeshObject(name, parent, mesh, material, Vector3.zero, Quaternion.identity, Vector3.one);
            if (shadows) BrickWallLook.ShadowsOn(go, true, true);
            return go.transform;
        }

        private BrickWallFace Words(string name, Vector3 at, float scale)
        {
            var face = BrickWallFace.Create(name, stack);
            if (face == null) return null;
            face.Transform.localPosition = at;
            face.Transform.localScale = Vector3.one * scale;
            face.Hide();
            return face;
        }

        //  나무 평상 + 구름 무늬 돌 받침. 자리 색 띠를 두른다.
        private void BuildStand(bool shadows)
        {
            Material stone = look.Toon(BrickWallLook.Hex("#8b95bf") * BrickStagePlace.MoonlitStone), stoneLight = look.Toon(BrickWallLook.Hex("#a4add2") * BrickStagePlace.MoonlitStone);
            Material wood = look.Toon(BrickWallLook.Hex("#c98b52")), woodDark = look.Toon(BrickWallLook.Hex("#8a5630"));
            void Put(Mesh mesh, Material material, Vector3 at, Vector3 scale, float roll = 0f)
            {
                var t = Part("Stand", stage, mesh, material, shadows);
                t.localPosition = at;
                t.localRotation = Quaternion.Euler(0f, 0f, roll);
                t.localScale = scale;
            }
            Put(look.PedestalBase, stone, Vector3.zero, Vector3.one);
            Put(look.PedestalStep, stoneLight, new Vector3(0f, 0.17f, 0f), Vector3.one);
            Put(look.PedestalColumn, look.Carved(), new Vector3(0f, 0.30f, 0f), new Vector3(1f, Ped - 0.46f, 1f));
            Put(look.PedestalBand, look.Toon(seatColor), new Vector3(0f, Ped - 0.50f, 0f), Vector3.one);
            Put(look.PedestalTop, wood, new Vector3(0f, Ped - 0.16f, 0f), Vector3.one);
            Put(look.PedestalRim, woodDark, new Vector3(0f, Ped - 0.19f, 0f), Vector3.one);
            for (int side = -1; side < 2; side += 2)
            {
                Put(look.Cube, wood, new Vector3(side * 1.24f, Ped - 0.07f, 0f), new Vector3(1.0f, 0.13f, 0.72f));
                Put(look.Cube, woodDark, new Vector3(side * 1.12f, Ped - 0.27f, 0f), new Vector3(0.75f, 0.10f, 0.16f), side * 38f);
            }
        }

        // ── 무엇을 보일까 ─────────────────────────────────

        /// <summary>이 층부터 위로 쌓아 보인다. <paramref name="shown"/>은 맨 아래 문제(꼭대기면 null).</summary>
        public void Show(int floor, int height, BrickCell shown, int missHere = 0)
        {
            MissHere = missHere;
            bool samePlace = this.floor == floor && this.height == height;
            if (samePlace && cell == shown && !plateGone) return;
            cell = shown;
            this.floor = floor;
            this.height = height;
            plateGone = false;
            Stack();
            WriteWords();
        }

        private void Stack()
        {
            float y = Ped;
            bool anyBig = false;
            for (int i = 0; i < rows.Length; i++)
            {
                int f = floor + i;
                bool exists = f < height, isBig = exists && BrickConfig.IsBigFloor(f);
                var row = rows[i];
                bool jar = exists && !isBig;
                row.Jar.gameObject.SetActive(jar);
                for (int side = 0; side < 2; side++) row.Small[side].gameObject.SetActive(jar);
                if (!exists) continue;
                if (isBig)
                {
                    if (!anyBig)
                    {
                        anyBig = true;
                        big.localPosition = new Vector3(0f, y, 0f);
                    }
                    y += BrickJarLayout.FloorHeight(f);
                    continue;
                }
                row.Jar.localPosition = new Vector3(0f, y, 0f);
                row.Jar.localRotation = Quaternion.Euler(0f, f * 47f, 0f);
                for (int side = 0; side < 2; side++)
                {
                    row.Small[side].localPosition = new Vector3(BrickJarShape.Side(side) * BrickJarShape.SmallX, y + H * 0.5f, 0f);
                    row.Small[side].localRotation = Quaternion.identity;
                    row.Small[side].localScale = Vector3.one;
                    row.SmallRenderer[side].sharedMaterial = look.SmallGlaze;
                }
                y += H;
            }
            if (anyBig && !bigShown) MendBig();
            bigShown = anyBig;
            big.gameObject.SetActive(anyBig);
        }

        private void MendBig()
        {
            System.Array.Clear(bigGone, 0, bigGone.Length);
            lean = leanSpeed = shove = 0f;
            if (bigPieces == null) return;
            foreach (var piece in bigPieces) piece.gameObject.SetActive(true);
            Split(false);
        }

        private void Split(bool on)
        {
            bigSplit.gameObject.SetActive(on);
            bigWhole.gameObject.SetActive(!on);
        }

        private void WriteWords()
        {
            HideWords();
            if (!mine || cell == null || cell.Big) return;
            word?.Show(BrickJarInk.Name(cell.Word), BrickJarInk.Of(cell.Ink), Color.clear, Color.clear, null, false);
            for (int side = 0; side < 2; side++)
                smallWords[side]?.Show(BrickJarInk.Name(cell.Options[side]),
                    cell.Level == 1 ? Color.white : BrickJarInk.Of(cell.Paints[side]), Color.clear, Color.clear, null, false);
            wordsShown = true;
        }

        // ── 매 프레임 ─────────────────────────────────────

        public void Step(in Mood m)
        {
            StepDrop(m.Dt);
            squash = Mathf.Max(0f, squash - m.Dt * 5f);
            float wobble = Mathf.Sin(squash * 9f) * squash * 0.07f;
            stack.localPosition = Vector3.up * (drop + m.Sky + Ped * wobble);
            stack.localScale = new Vector3(1f + wobble, 1f - wobble, 1f + wobble);
            Glowing = 0;
            for (int i = 0; i < rows.Length; i++) PaintRow(i, m);
            StepFront(m);
        }

        //  처음엔 잠깐 떠 있다가 점점 빨라져 쿵.
        private void StepDrop(float dt)
        {
            if (hang > 0f)
            {
                hang -= dt;
                return;
            }
            if (drop <= 0f) return;
            dropSpeed += dropPull * dt;
            drop -= dropSpeed * dt;
            if (drop > 0f) return;
            drop = 0f;
            squash = heavyLanding ? 2.2f : 0.7f;
            if (heavyLanding) Landed?.Invoke();
            heavyLanding = false;
        }

        private void StartDrop(float height, float seconds, float pause, bool heavy)
        {
            drop += height;
            dropPull = 2f * drop / (seconds * seconds);
            dropSpeed = 0f;
            hang = pause;
            heavyLanding = heavy;
        }

        //  망치가 다 차면 날아갈 층들이 함께 달아오르고, 치는 순간 속에서부터 환해진다.
        private void PaintRow(int i, in Mood m)
        {
            var row = rows[i];
            if (!row.Jar.gameObject.activeSelf) return;
            float since = m.Time - m.GlowFrom - i * BrickJarTiming.FullStep;
            bool glows = i < m.GlowFloors && since > 0f && !BigBelow(i);
            if (glows) Glowing++;
            float pop = glows ? Mathf.Clamp01(1f - since / 0.14f) : 0f;
            float swellFor = mine ? 0.22f : BrickJarTiming.OthersBoom - BrickJarTiming.Hit + 0.02f;
            float swellSince = m.Time - m.SwellFrom;
            float swell = i < m.SwellFloors && swellSince >= 0f && swellSince < swellFor ? Mathf.Clamp01((swellSince - i * 0.012f) / 0.04f) : 0f;

            var glow = swell > 0f ? new Color(1.9f, 0.55f, 0.06f) * swell
                : glows ? new Color(1.1f, 0.5f, 0.06f) * (0.8f + 0.35f * Mathf.Sin(m.Time * 13f - i) + 2.2f * pop) : Color.clear;
            var tint = swell > 0f ? new Color(1f, 0.55f, 0.15f, 0.4f * swell) : Color.clear;
            Paint(row, i, glow, tint, m);

            float shake = glows || swell > 0f ? Mathf.Sin(m.Time * 61f + i * 2f) * (swell > 0f ? 0.02f : 0.012f) : 0f;
            var at = row.Jar.localPosition;
            at.x = shake;
            row.Jar.localPosition = at;
            float wide = 1f + 0.10f * swell + 0.13f * pop;
            row.Jar.localScale = new Vector3(wide, 1f + 0.02f * swell, wide);
        }

        private void Paint(Row row, int i, Color glow, Color tint, in Mood m)
        {
            bool special = i == 0 && (m.Bleed > 0f || m.Reveal > 0f);
            bool plain = glow.maxColorComponent <= 0f && tint.a <= 0f && !special;
            if (plain && !row.Painted) return;
            row.Painted = !plain;
            Brush(row.JarRenderer, glow, special && cell != null && !cell.Big ? Inked(m) : tint, plain);
            for (int side = 0; side < 2; side++)
            {
                bool answer = i == 0 && m.Reveal > 0f && cell != null && !cell.Big && cell.Answer == side;
                var shine = AnswerGold * (m.Reveal * (0.55f + 0.35f * Mathf.Sin(m.Time * 14f)));
                Brush(row.SmallRenderer[side], answer ? shine : glow,
                    answer ? new Color(AnswerGold.r, AnswerGold.g, AnswerGold.b, 0.45f * m.Reveal) : tint, plain);
            }
        }

        //  가운데 장독에 글씨 색 물감이 번진다.
        private Color Inked(in Mood m)
        {
            var ink = BrickJarInk.Of(cell.Ink);
            ink.a = Mathf.Max(m.Bleed * 0.38f, m.Reveal * (0.40f + 0.18f * Mathf.Sin(m.Time * 14f)));
            return ink;
        }

        private void Brush(Renderer renderer, Color glow, Color tint, bool clear)
        {
            if (clear)
            {
                renderer.SetPropertyBlock(null);
                return;
            }
            block.Clear();
            block.SetColor(GlowId, glow);
            block.SetColor(TintId, tint);
            renderer.SetPropertyBlock(block);
        }

        private bool BigBelow(int i)
        {
            for (int k = 0; k <= i; k++) if (BrickConfig.IsBigFloor(floor + k)) return true;
            return false;
        }

        //  맨 아래 층: 글자, 무쇠, 정답 들썩임, 큰 장독의 떨림.
        private void StepFront(in Mood m)
        {
            bigShake = Mathf.Max(0f, bigShake - m.Dt * 7f);
            if (bigShown) PoseBig(m.Time, m.Dt);
            var row = rows[0];
            for (int side = 0; side < 2; side++)
            {
                if (!row.Small[side].gameObject.activeSelf) continue;
                bool iron = m.IronSide == side;
                row.SmallRenderer[side].sharedMaterial = iron ? look.Iron : look.SmallGlaze;
                float k = iron ? Mathf.Clamp01(m.IronSince / 0.3f) : 1f, left = 1f - k;
                float hop = cell != null && cell.Answer == side ? m.Hop : 0f;
                float beat = Mathf.Abs(Mathf.Sin(m.Time * 7f));
                row.Small[side].localPosition = new Vector3(
                    BrickJarShape.Side(side) * (BrickJarShape.SmallX + 0.025f * Mathf.Sin(k * 60f) * left),
                    Ped + H * 0.5f + hop * 0.09f * beat, 0f);
                row.Small[side].localRotation = Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(k * 55f) * left + hop * 5f * Mathf.Sin(m.Time * 14f));
                row.Small[side].localScale = Vector3.one * (1f + 0.10f * Mathf.Sin(k * 50f) * left * left + hop * 0.05f * beat);
            }
            if (!mine) return;

            bool jarFront = cell != null && !cell.Big && !plateGone && m.ShowWords;
            Toggle(plate, jarFront);
            if (jarFront)
            {
                block.Clear();
                block.SetFloat(FillId, m.Fuse);
                block.SetFloat(FlashId, 0f);
                //  촉박하면 이미 줄어든 쪽 테두리까지 달아올라 깜빡인다 — 남은 금빛이 거의 없는 때라 이쪽이 눈에 띈다.
                block.SetColor(OffId, Color.Lerp(look.PlateFrame.GetColor(OffId), FrameRush, m.Rush * (0.65f + 0.35f * Mathf.Sin(m.Time * 30f))));
                block.SetColor(OnId, Color.Lerp(FrameCalm, FrameRush, m.Rush));
                var size = look.PlateFrame.GetVector(SizeId);
                size.w += 0.006f * Mathf.Min(m.Stage, BrickJarTiming.TopTier) + 0.022f * m.Rush;
                block.SetVector(SizeId, size);
                var ink = cell != null ? BrickJarInk.Of(cell.Ink) : Color.white;
                float wash = Mathf.Max(m.Bleed * 0.42f, m.Reveal * (0.42f + 0.16f * Mathf.Sin(m.Time * 14f)));
                block.SetColor(PlateId, Color.Lerp(PlateDark, new Color(ink.r, ink.g, ink.b, 1f), wash));
                plate.SetPropertyBlock(block);
            }
            if (jarFront != wordsShown)
            {
                if (jarFront) WriteWords();
                else HideWords();
            }
            for (int side = 0; side < 2; side++)
            {
                //  기절해 정답을 보일 때는 정답이던 쪽 글자만 남긴다.
                bool show = jarFront && m.IronSide != side && !(m.Reveal > 0f && cell.Answer != side);
                Toggle(smallPlates[side], show);
                if (smallWords[side] == null) continue;
                var small = row.Small[side];
                //  껐다 켜면 글자 판이 새로 지어지므로 안 보일 때는 멀리 치워 둔다.
                smallWords[side].Transform.localPosition = small.localPosition + new Vector3(0f, show ? -0.005f : -1000f, -BrickJarShape.SmallRadius - 0.05f);
                smallWords[side].Transform.localRotation = small.localRotation;
            }
        }

        private static void Toggle(Renderer r, bool on)
        {
            if (r.enabled != on) r.enabled = on;
        }

        private void HideWords()
        {
            word?.Hide();
            foreach (var w in smallWords) w?.Hide();
            wordsShown = false;
        }

        // ── 큰 장독 ───────────────────────────────────────

        //  빛 꼬리를 단 것까지 합친 수.
        private const int BigCoins = 90;
        private float bigHurt;
        private int bigGrade = 1;

        /// <summary>큰 장독이 얼마나 깨졌나(0 멀쩡, 1 마지막 한 대). 칠수록 틈이 벌어져 속이 비친다.</summary>
        /// <param name="grade">속에 갇힌 도깨비 빛의 단계. 콤보를 오래 이을수록 높다.</param>
        public void SetBigHurt(float hurt, int grade)
        {
            bigHurt = hurt;
            bigGrade = grade;
        }

        /// <summary>큰 장독이 한 번 움찔한다.</summary>
        public void ShakeBig(float amount) => bigShake = Mathf.Max(bigShake, amount);

        //  맞은 반대쪽으로 기우뚱했다가 용수철처럼 돌아온다. 프레임이 느려도 튀지 않게 잘게 나눠 셈한다.
        private void Sway(float dt)
        {
            const float Stiff = 1500f, Drag = 17f, Slice = 1f / 120f;
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= Slice)
            {
                float step = Mathf.Min(left, Slice);
                leanSpeed -= (lean * Stiff + leanSpeed * Drag) * step;
                lean += leanSpeed * step;
            }
            shove *= Mathf.Exp(-14f * dt);
        }

        private void PoseBig(float time, float dt)
        {
            float hurt = cell != null && cell.Big ? bigHurt : 0f;
            Sway(dt);
            big.localPosition = new Vector3(shove, big.localPosition.y, 0f);
            big.localRotation = Quaternion.Euler(0f, 0f, lean);
            big.localScale = new Vector3(1f - 0.05f * bigShake, 1f + 0.06f * bigShake, 1f);
            float swell = (0.60f + 0.20f * hurt) * (1f + 0.03f * Mathf.Sin(time * 20f)) * 1.05f;
            core.localPosition = Vector3.up * BigMiddle;
            core.localScale = new Vector3(BrickJarShape.BigRadius, BigH * 0.55f, BrickJarShape.BigRadius) * swell;
            if (bigPieces == null) return;
            GlowBig(core.localScale, hurt, time);
            if (!bigSplit.gameObject.activeSelf && (hurt > 0f || bigShake > 0f)) Split(true);
            for (int i = 0; bigSplit.gameObject.activeSelf && i < bigPieces.Length; i++)
            {
                var at = look.BigPieces[i].At;
                var outward = at - Vector3.up * BigMiddle;
                if (at.y > BigH * 0.8f || at.y < BigH * 0.15f) outward.y = 0f;
                float gap = hurt * (0.03f + 0.05f * (i * 7 % 5) / 4f) + bigShake * 0.02f;
                bigPieces[i].localPosition = at + outward * gap;
            }
        }

        //  주황 속빛 위에 도깨비 빛을 덮는다. 두드릴수록 진해지고 돌면서 밝아진다.
        private void GlowBig(Vector3 size, float hurt, float time)
        {
            hue.gameObject.SetActive(hurt > 0f);
            heat.gameObject.SetActive(hurt > 0f);
            if (hurt <= 0f) return;
            hueFilter.sharedMesh = look.CoreHues[Mathf.Clamp(bigGrade, 1, look.CoreHues.Length) - 1];
            hue.localPosition = core.localPosition;
            hue.localScale = size * 1.01f;
            hue.localRotation = Quaternion.Euler(0f, time * (60f + 160f * hurt), 0f);
            float bright = 0.75f + 0.35f * hurt + 0.1f * Mathf.Sin(time * 22f) * hurt;
            block.Clear();
            block.SetColor(HueId, new Color(bright, bright, bright, Mathf.Clamp01(0.35f + hurt * 1.1f)));
            hueRenderer.SetPropertyBlock(block);
            //  가운데는 하얗게 뜨겁고 가장자리로 갈수록 색이 짙다 — 이게 없으면 색칠한 알처럼 납작하다.
            heat.localPosition = core.localPosition + Vector3.back * size.z * 1.02f;
            heat.localScale = Vector3.one * (size.x * (1.2f + 0.5f * hurt + 0.08f * Mathf.Sin(time * 27f)));
        }

        /// <summary>큰 장독을 두드렸다: 맞은 쪽 앞 조각부터 떨어지고, 칠수록 크게 기운다. 엽전은 한두 개만 튄다.</summary>
        public void HitBig(int dir, float hurt)
        {
            int side = BrickJarShape.Side(dir);
            bigShake = 1f;
            leanSpeed += side * Mathf.Lerp(70f, 190f, hurt);
            shove = -side * Mathf.Lerp(0.05f, 0.13f, hurt);
            int gone = 0;
            foreach (bool lost in bigGone) if (lost) gone++;
            for (int want = Mathf.RoundToInt(bigGone.Length * 0.34f * hurt); gone < want; gone++)
            {
                int k = NextChip(side);
                if (k < 0) break;
                bigGone[k] = true;
                if (bigPieces != null) bigPieces[k].gameObject.SetActive(false);
                var at = look.BigPieces[k].At;
                float to = Mathf.Abs(at.x) < 0.3f ? side : Mathf.Sign(at.x);
                fx.Throw(stage, mine, look.BigPieces[k].Mesh, big.TransformPoint(at), look.BigGlaze,
                    stage.TransformDirection(new Vector3(to * Random.Range(3.2f, 6f), Random.Range(2.5f, 5f), -0.8f)), 1.6f, 1f);
            }
            var hit = new Vector3(side * BrickJarShape.BigRadius, Ped + BigH * 0.5f, -0.3f);
            fx.Clay(stage, hit, mine ? 5 + (int)(hurt * 9f) : 2, 0.9f + 0.9f * hurt, side);
            fx.Sparks(stage.TransformPoint(hit), mine ? 10 + (int)(hurt * 14f) : 3, 5f + 4f * hurt, BrickJarInk.Of(1));
            if (mine) fx.Leak(stage.TransformPoint(hit), bigGrade, hurt);
            //  칠 때 많이 튀면 마지막에 쏟아지는 것이 덜 반갑다 — 치는 맛은 조각이 맡는다.
            fx.Coins(stage, mine, hit, side, mine && hurt > 0.5f ? 2 : 1, 5f + 4f * hurt);
            if (mine) fx.Crumbs(stage, hit, side, 3 + (int)(hurt * 7f), 6f + 3f * hurt);
        }

        //  다음에 떨어질 조각: 맞은 쪽 앞면에 가까운 것. 뒤쪽 조각은 떨어져도 안 보이니 남긴다.
        private int NextChip(int side)
        {
            var near = new Vector3(side * BrickJarShape.BigRadius * 0.62f, BigH * 0.5f, -BrickJarShape.BigRadius * 0.7f);
            int best = -1;
            float bestAway = float.MaxValue;
            for (int i = 0; i < bigGone.Length; i++)
            {
                var at = look.BigPieces[i].At;
                if (bigGone[i] || at.z > 0.15f) continue;
                float away = Vector3.Distance(at, near) + Random.value * 0.7f;
                if (away >= bestAway) continue;
                bestAway = away;
                best = i;
            }
            return best;
        }

        /// <summary>큰 장독이 터진다. 위 탑이 크게 내려앉는다.</summary>
        public void BreakBig()
        {
            for (int i = 0; i < bigGone.Length; i++)
            {
                if (bigGone[i]) continue;
                var at = look.BigPieces[i].At;
                float up = at.y - BigH * 0.4f;
                fx.Throw(stage, mine, look.BigPieces[i].Mesh, big.TransformPoint(at), look.BigGlaze, stage.TransformDirection(new Vector3(
                    Mathf.Sign(at.x + 0.01f) * (4f + Mathf.Abs(at.x) * 6f), 3.5f + up * 4f + Random.value * 3f, Mathf.Abs(at.z) * 2.5f + 1.5f)), 4f, 1f);
            }
            var middle = new Vector3(0f, Ped + 0.8f, 0f);
            int lit = fx.Release(stage, mine, bigGrade);
            if (mine)
            {
                fx.Coins(stage, true, middle, 0, BigCoins - lit, 14f);
                fx.Crumbs(stage, middle, 0, 26, 11f);
            }
            fx.Clay(stage, middle, mine ? 46 : 14, 2.6f, 0);
            fx.Sparks(stage.TransformPoint(middle + Vector3.back * 0.6f), mine ? 60 : 12, 10f, BrickJarInk.Of(1));
            fx.Shock(stage.TransformPoint(middle), mine);
            bigShown = false;
            StartDrop(BigH + 0.02f, 0.2f, 0f, true);
        }

        // ── 깨기 ─────────────────────────────────────────

        /// <summary>깨지기 직전 탑이 꾹 눌린다.</summary>
        public void Press() => squash = 2.4f;

        /// <summary>하늘에서 떨어진 탑이 닿았다(입장).</summary>
        public void LandFromSky() => squash = 1.4f;

        /// <summary>깨지는 층의 문제. 맨 아래는 화면에 떠 있던 것이다 — 한 번 틀린 층은 처음 낸 문제와 다르다.</summary>
        public BrickCell Broken(BrickSequence sequence, int from, int k) => k == 0 && floor == from && cell != null ? cell : sequence?.At(from + k, 0);

        /// <summary>한 층(맨 아래에서 <paramref name="k"/>번째)만 먼저 터뜨린다. 위층은 그대로 서 있는다.</summary>
        public void Pop(int k, int answer, int dir)
        {
            if (k < 0 || k >= rows.Length || !rows[k].Jar.gameObject.activeSelf) return;
            rows[k].Jar.gameObject.SetActive(false);
            for (int side = 0; side < 2; side++)
            {
                rows[k].Small[side].gameObject.SetActive(false);
                FlySmall(side, stage.TransformPoint(SmallJarLocal(k, side)), side != answer, 0.8f);
            }
            if (k == 0)
            {
                plateGone = true;
                HideWords();
            }
            fx.Break(stage, mine, look.JarPiecesFine, new Vector3(0f, Ped + k * H, 0f), look.CenterGlaze, -BrickJarShape.Side(dir),
                1.7f + k * 0.12f, true, BrickWallLook.Hex("#ff8a2a"));
            fx.Layer(stage, k);
        }

        /// <summary>맨 아래 <paramref name="floors"/>층이 터지고 위 탑이 내려앉기 시작한다. 보이는 층은 부른 쪽이 이어서 <see cref="Show"/>로 바꾼다.</summary>
        public void Burst(BrickSequence sequence, int from, int floors, int dir, bool mega)
        {
            int away = -BrickJarShape.Side(dir);
            bool popped = mega && mine;
            for (int k = 0; k < floors && !popped; k++)
            {
                var broken = Broken(sequence, from, k);
                int answer = k == 0 || broken == null ? dir : broken.Answer;
                for (int side = 0; side < 2; side++)
                    FlySmall(side, stage.TransformPoint(SmallJarLocal(k, side)), side != answer, mega ? 1.5f : 1f);
                fx.Break(stage, mine, mega ? look.JarPiecesFine : look.JarPieces, new Vector3(0f, Ped + k * H, 0f), look.CenterGlaze, away,
                    mega ? 1.9f + k * 0.16f : 1f, mega, broken != null ? BrickJarInk.Of(broken.Ink) : Color.white);
            }
            if (mega)
            {
                if (!mine) fx.Hoop(stage.TransformPoint(new Vector3(0f, Ped + H, 0f)), false);
                for (int k = 0; k < floors; k++) fx.Clay(stage, new Vector3(0f, Ped + (k + 0.5f) * H, 0f), mine ? 14 : 5, 2.4f, 0);
            }
            else fx.Clay(stage, new Vector3(0f, Ped + H * 0.5f, 0f), mine ? 9 : 5, 1f, away);
            fx.Sparks(stage.TransformPoint(new Vector3(-away * BrickJarShape.JarRadius, Ped + H * 0.5f, -0.3f)),
                mega ? (mine ? 60 : 16) : mine ? 12 : 5, mega ? 11f : 5f, seatColor);
            StartDrop(floors * H, mega ? 0.165f : 0.105f, mega ? 0.06f : 0f, mega);
        }

        private static Vector3 SmallJarLocal(int k, int side) =>
            new Vector3(BrickJarShape.Side(side) * BrickJarShape.SmallX, Ped + (k + 0.5f) * H, 0f);

        /// <summary>작은 장독이 부서지거나, 가짜였다면 무쇠째 튕겨 나간다.</summary>
        public void FlySmall(int side, Vector3 at, bool fake, float power)
        {
            int s = BrickJarShape.Side(side);
            if (fake)
            {
                fx.Throw(stage, mine, look.SmallJar, at, look.Iron, stage.TransformDirection(
                    new Vector3(s * Random.Range(4.5f, 6f) * power, Random.Range(2f, 3.4f), 1.2f)), 0.9f, 1f);
                return;
            }
            foreach (var piece in look.SmallPieces)
            {
                if (!mine && Random.value > 0.4f) continue;
                fx.Throw(stage, mine, piece.Mesh, at + stage.TransformDirection(piece.At - Vector3.up * (H * 0.5f)), look.SmallGlaze, stage.TransformDirection(
                    new Vector3(s * Random.Range(2.5f, 7f) * power, Random.Range(0.5f, 4f), Random.Range(-1f, 2.5f))), 0.85f, 1f);
            }
        }

        /// <summary>내려앉던 것·흔들림을 모두 멈춘다(서버 보정으로 층이 되살아날 때).</summary>
        public void Settle()
        {
            drop = dropSpeed = hang = squash = bigShake = 0f;
            heavyLanding = false;
        }

        public void Destroy()
        {
            word?.Destroy();
            foreach (var w in smallWords) w?.Destroy();
        }
    }
}
