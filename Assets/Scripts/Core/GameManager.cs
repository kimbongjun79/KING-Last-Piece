using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Builds the chessboard arena at runtime, runs the wave flow
    /// (Title → waves → boss → victory, death restarts the current wave) and resolves body collisions.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class GameManager : MonoBehaviour
    {
        public enum GameState { Title, Playing, WaveClear, Upgrade, Dead, Victory, RecordEntry }

        /// <summary>Width of one board square: 2 m, times the sheet's board scale in the normal and 무쌍 modes (set when a
        /// scene starts). The board is baked at 2 m; <see cref="ArenaBoard.FitTiles"/> refits it at start.</summary>
        public static float TileSize { get; private set; } = BaseTileSize;
        public const float BaseTileSize = 2f;
        /// <summary>The square width a mode plays on: the normal and 무쌍 boards share the sheet's scale (the training ground keeps the base size).</summary>
        public static float TileSizeFor(Mode mode) =>
            BaseTileSize * (mode == Mode.Game || mode == Mode.Endless ? Mathf.Max(0.5f, Balance.D.world.normalBoardScale) : 1f);
        /// <summary>Half the board's width (8 m for the 8×8 board; the endless board grows a ring every 20 rounds).</summary>
        public static float BoardHalf => BoardSlots.Size * TileSize * 0.5f;
        public static float PlayableHalf => BoardHalf - 0.7f;
        public static readonly Color LightSquare = new Color(0.74f, 0.7f, 0.62f);
        public static readonly Color DarkSquare = new Color(0.26f, 0.12f, 0.1f);

        public static GameManager Instance { get; private set; }

        public GameState State { get; private set; }
        public bool Paused { get; private set; }
        public PlayerController Player { get; private set; }
        public CameraRig Rig { get; private set; }
        public readonly List<EnemyBase> Enemies = new List<EnemyBase>();

        public int WaveIndex { get; private set; }
        /// <summary>Normal mode: the number of rounds (see <see cref="ClassicRounds"/>).</summary>
        public int WaveCount => ClassicRounds.Count;
        public string WaveName => ClassicRounds.All[Mathf.Clamp(WaveIndex, 0, ClassicRounds.Count - 1)].name;
        public string Banner { get; private set; }
        public float BannerTime { get; private set; }
        public float StateTime { get; private set; }
        public int Deaths { get; private set; }
        public float RunTime { get; private set; }

        /// <summary>Game: the classic ten rounds (scene NormalMode). Endless: endless rounds with upgrades (scene EndlessMode).
        /// Practice: the training ground. The values are serialized in the scenes (2 was the removed effects lab).</summary>
        public enum Mode { Game = 0, Practice = 1, Endless = 3 }

        /// <summary>Endless mode: the round number (1-based; two a minute over the 20-minute run).</summary>
        public int Round => IsEndless && Director != null ? 1 + Mathf.FloorToInt(Director.Minutes * 2f) : WaveIndex + 1;
        public bool IsEndless => CurrentMode == Mode.Endless;
        /// <summary>Round-end items on offer, and the one chosen this time (endless mode).</summary>
        public readonly List<Item> Offers = new List<Item>();
        public readonly List<int> Picked = new List<int>();
        /// <summary>Item card under the cursor / selected with the keys or pad (−1: none).</summary>
        public int OfferCursor { get; set; } = -1;
        ArenaBoard board;

        [Tooltip("Mode this scene boots into (set by the world bake).")]
        [SerializeField] Mode sceneMode = Mode.Game;
        [Tooltip("Baked piece prefabs (enemy component + model), used instead of building pieces at runtime.")]
        [SerializeField] GameObject[] piecePrefabs = new GameObject[0];

        /// <summary>Set before the GameManager is created to boot into a different mode (e.g. the Attack Lab).</summary>
        public static Mode StartMode = Mode.Game;
        public static bool TutorialRequested;
        public bool IsTutorial => CurrentMode == Mode.Practice && PracticeArena.Instance != null && PracticeArena.Instance.IsTutorial;
        public Mode CurrentMode { get; private set; }
        public bool HitStopEnabled { get; set; } = true;

        public struct DamagePopup
        {
            public Vector3 position;
            public float amount, time;
            /// <summary>0 normal, 1 crit, 2+ crit with extra crits (1 + extra crits).</summary>
            public int critTier;
            public DamageKind kind;
            public bool crit => critTier > 0;
        }

        public readonly List<DamagePopup> Popups = new List<DamagePopup>();


        bool returnedToStart;
        bool musicStarted;

        public void RevivePlayerInPlace()
        {
            Player.ResetForWave(Player.FlatPos, Player.transform.eulerAngles.y);
            EnterState(GameState.Playing);
        }

        public static Vector3 SquareToWorld(string sq)
        {
            int file = char.ToLower(sq[0]) - 'a';
            int rank = sq[1] - '1';
            return new Vector3((file - 3.5f) * TileSize, 0f, (rank - 3.5f) * TileSize);
        }

        void Awake()
        {
            // One per scene (a manager left over from the previous scene while switching modes doesn't count).
            if (Instance != null && Instance != this && Instance.gameObject.scene == gameObject.scene) { Destroy(gameObject); return; }
            Instance = this;

            CurrentMode = StartMode != Mode.Game ? StartMode : sceneMode;
            StartMode = Mode.Game;
            TileSize = TileSizeFor(CurrentMode);

            // The world is baked into the scene (KING ▸ Setup ▸ Bake World Into Scenes); anything missing is built here.
            board = FindFirstObjectByType<ArenaBoard>();
            if (board == null)
            {
                board = WorldBuilder.BuildArena();
                WorldBuilder.ApplyLighting();
            }
            WorldBuilder.EnsureColliders(board);
            // Normal mode: gem towers stand around the hall in place of the stone pillars.
            if (CurrentMode == Mode.Game) WorldBuilder.GemTowers(board.transform);
            BoardSlots.SetSize(8);   // static: a previous endless run may have grown it
            board.FitTiles();        // the baked squares sit 2 m apart; the normal mode's board is scaled up
            BoardFx.Register(board.Grid);

            Player = FindFirstObjectByType<PlayerController>();
            if (Player == null) Player = WorldBuilder.BuildPlayer();
            else Player.Build();
            if (IsEndless) Player.Stats = PlayerStats.EndlessStart();
            Player.ResetForWave(SquareToWorld("e1"), 0f);

            var cam = WorldBuilder.SetupCamera();
            Rig = cam.GetComponent<CameraRig>();
            Rig.Init(cam, Player);
            // Normal mode: cool moonlight, a piece-readable fill, the towers' red spill and the King's light.
            if (CurrentMode == Mode.Game) HallAmbience.Ensure(board.transform);

            if (GetComponent<Hud>() == null) gameObject.AddComponent<Hud>();
            titleChoice = IsEndless ? 1 : 0;   // this scene's own mode (the field: the setter would reload a scene)
            EnterState(UsesRounds ? GameState.Title : GameState.Playing);
            // Picked on the other scene's title: start right away instead of showing this title again.
            skipTitle = UsesRounds && startFromMenu;
            startFromMenu = false;
        }

        /// <summary>The classic game and the endless mode run rounds (title, round clears, restarts); the labs don't.</summary>
        public bool UsesRounds => CurrentMode == Mode.Game || CurrentMode == Mode.Endless;

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; TileSize = BaseTileSize; }   // edit-time bakes work at the base size
            Time.timeScale = 1f;
        }

        // ---------------------------------------------------------------- flow

        TitleTableau tableau;

        void EnterState(GameState s)
        {
            State = s;
            StateTime = 0f;
            if (s == GameState.Dead) DeathFocus = 0;
            bool lockCursor = s == GameState.Playing && !Paused;
            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;

            // Normal mode's title backdrop: a checkmate scene around the White King, gone once a run starts. The 무쌍 mode's
            // title is its own scene as it stands (the chess club).
            if (s == GameState.Title && !IsEndless && tableau == null && Player != null)
            {
                TitleTableau.Show(Player.transform);
                tableau = FindFirstObjectByType<TitleTableau>();
            }
            else if (s != GameState.Title && tableau != null)
            {
                Destroy(tableau.gameObject);
                tableau = null;
            }
        }

        void StartWave(int index)
        {
            Balance.Reload();   // pick up edits to the balance sheet before the round's pieces are made
            // A new run (from the title or a debug jump) starts its record afresh; retrying a round after a death keeps the
            // deaths and the time (the normal mode's ranking counts them).
            if (index == 0 && State != GameState.WaveClear && State != GameState.Dead)
            {
                Deaths = 0;
                RunTime = 0f;
                Record = new RunRecord();
            }
            WaveIndex = index;
            Paused = false;
            ResetTime();

            foreach (var e in Enemies) if (e != null) Destroy(e.gameObject);
            Enemies.Clear();
            BoardSlots.Clear();

            if (IsEndless)
            {
                StartMusou();
                return;
            }

            bool keepPlayer = State == GameState.WaveClear || State == GameState.Upgrade;
            if (!keepPlayer)
            {
                Player.ResetForWave(SquareToWorld("e1"), 0f);
                Rig.Snap();
            }

            bool boss = SetUpClassicRound(index);
            ShowBanner(ClassicRounds.All[index].name);
            Sfx.Play("GAME_RoundStart");
            if (boss) Sfx.Play("GAME_FinalRound");
            Sfx.Play(boss ? "BGM_Boss" : "BGM_Battle");
            EnterState(GameState.Playing);
        }

        // ---------------------------------------------------------------- normal mode rounds and reinforcements

        // Each round remembers its own pieces; a capture that meets a reinforcement's condition queues it (each fires once
        // per attempt), and it lands on the next playing frame — never while a fight loop is running — before the
        // round-clear check, so a round never ends with a reinforcement still on its way.
        ClassicRounds.Round classicRound;
        readonly List<EnemyBase> roundPieces = new List<EnemyBase>();
        bool[] reinforcementFired = new bool[0];
        readonly List<ClassicRounds.Reinforcement> pendingReinforcements = new List<ClassicRounds.Reinforcement>();

        /// <summary>Sets normal-mode round <paramref name="index"/> on the board; true when it is a boss round (boss music).</summary>
        bool SetUpClassicRound(int index)
        {
            classicRound = ClassicRounds.All[index];
            roundPieces.Clear();
            pendingReinforcements.Clear();
            reinforcementFired = new bool[classicRound.reinforcements?.Length ?? 0];
            bool boss = false;
            foreach (var (type, square, tier) in classicRound.pieces)
            {
                roundPieces.Add(SpawnEmpowered(type, tier, SquareToWorld(square)));
                if (type == PieceType.Queen || type == PieceType.Megatron) boss = true;
            }
            return boss;
        }

        /// <summary>A piece of the round was captured: queue the reinforcements waiting on it.</summary>
        void OnRoundPieceCaptured(EnemyBase piece)
        {
            int index = roundPieces.IndexOf(piece);
            if (index < 0 || classicRound.reinforcements == null) return;   // reinforcements and summons call nobody
            for (int k = 0; k < classicRound.reinforcements.Length; k++)
            {
                if (reinforcementFired[k]) continue;
                var r = classicRound.reinforcements[k];
                bool go = r.when switch
                {
                    ClassicRounds.When.Captured => r.piece == index,
                    ClassicRounds.When.AnyCaptured => true,
                    _ => AllRoundPiecesCaptured(r.ofType),
                };
                if (!go) continue;
                reinforcementFired[k] = true;
                pendingReinforcements.Add(r);
            }
        }

        /// <summary>Every one of the round's own pieces of <paramref name="type"/> is gone.</summary>
        bool AllRoundPiecesCaptured(PieceType type)
        {
            for (int i = 0; i < roundPieces.Count; i++)
                if (classicRound.pieces[i].type == type && roundPieces[i] != null && !roundPieces[i].IsDead) return false;
            return true;
        }

        /// <summary>Lands the reinforcements the captures called in.</summary>
        void LandReinforcements()
        {
            if (pendingReinforcements.Count == 0) return;
            foreach (var r in pendingReinforcements) SpawnEmpowered(r.type, r.tier, SquareToWorld(r.square));
            pendingReinforcements.Clear();
            Sfx.Play("QUEEN_Summon");
        }

        // ---------------------------------------------------------------- endless mode

        /// <summary>무쌍 mode's spawn director (time, experience, bosses, spawn patterns) — the run in progress.</summary>
        public MusouDirector Director { get; private set; }

        /// <summary>
        /// A new 무쌍 run: the King from scratch (weak stats plus the king upgrades bought on the title, no items) in the
        /// middle of the 12×12 board, and the director starts the clock.
        /// </summary>
        void StartMusou()
        {
            Player.Stats = MetaProgress.Apply(PlayerStats.EndlessStart());
            CoinsEarned = 0;
            chestsOpened = 0;
            RerollsLeft = MetaProgress.RerollsPerRun;
            if (BoardSlots.Size != MusouDirector.BoardSize) board.Resize(MusouDirector.BoardSize);
            Player.ResetForWave(BoardSlots.Center(new Vector2Int(BoardSlots.Size / 2, BoardSlots.Size / 2 - 3)), 0f);
            Rig.Snap();
            Director = new MusouDirector(this);
            Director.Begin();
            Sfx.Play("GAME_RoundStart");
            Sfx.Play("BGM_Battle");
            EnterState(GameState.Playing);
        }

        /// <summary>무쌍: a level gained or a queen taken opens the item choice (the battle freezes meanwhile).</summary>
        void CheckMusouRewards()
        {
            if (Director == null || State != GameState.Playing) return;
            if (Director.PendingChest)
            {
                Director.PendingChest = false;
                EnterUpgrade(boss: true);
            }
            else if (Director.PendingLevels > 0)
            {
                Director.PendingLevels--;
                // Health and stamina back to full (flasks come only from items).
                Player.OnLevelUp();
                EnterUpgrade(boss: false);
            }
        }

        /// <summary>
        /// Spawns a piece at the given empowered tier (0 = normal); in 무쌍 mode with the army's strength of the time
        /// (every ten minutes; queens are sturdier there too). In the other modes only the tier applies.
        /// </summary>
        public EnemyBase SpawnEmpowered(PieceType type, int tier, Vector3 pos)
        {
            var e = SpawnEnemy(type, pos);
            bool musou = IsEndless && Director != null;
            if (musou) e.Empower(tier, Director.HealthMult(type), Director.StaggerMult, Director.DamageBoost, Director.SizeMult);
            else e.Empower(tier);
            return e;
        }

        /// <summary>A queen at half health calls her pieces onto the squares around her.</summary>
        public void SummonFor(EnemyBase queen)
        {
            if (!IsEndless)
            {
                // Classic: one pawn on a square beside her (the normal mode keeps few pieces on the board at a time).
                Vector3 side = queen.transform.right * 3f;
                SpawnEnemy(PieceType.Pawn, BoardSlots.Center(BoardSlots.ToSquare(queen.FlatPos + side)));
                return;
            }
            var summons = EndlessRounds.QueenSummons(Round);
            var center = BoardSlots.ToSquare(queen.FlatPos);
            var king = BoardSlots.KingSquare;
            var free = new List<Vector2Int>();
            for (int ring = 1; ring <= 3 && free.Count < summons.Count; ring++)
                for (int x = -ring; x <= ring; x++)
                for (int y = -ring; y <= ring; y++)
                {
                    var s = center + new Vector2Int(x, y);
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring || !BoardSlots.OnBoard(s) || BoardSlots.Chebyshev(s, king) < 2) continue;
                    if (!free.Contains(s)) free.Add(s);
                }
            for (int i = 0; i < summons.Count && i < free.Count; i++)
                SpawnEmpowered(summons[i].type, summons[i].tier, BoardSlots.Center(free[i]));
        }

        /// <summary>How many cards must be chosen before the confirm button unlocks (one item; two from a boss chest).</summary>
        public int PicksNeeded => Mathf.Min(bossPick ? Upgrades.BossPicks : Upgrades.Picks, Offers.Count);
        bool bossPick;   // a boss chest: five items offered, two kept
        bool keystoneLead;   // this offer leads with a keystone card (the run's first boss chest); a reroll keeps that
        int chestsOpened;   // boss chests this run (the first one leads with a keystone card)
        public bool CanConfirmUpgrades => State == GameState.Upgrade && upgradeDoneAt < 0f && Picked.Count == PicksNeeded;
        /// <summary>The cursor index of the confirm button (after the cards).</summary>
        public int ConfirmSlot => Offers.Count;
        /// <summary>The cursor index of the reroll button (after confirm; only while the run has rerolls at all).</summary>
        public int RerollSlot => Offers.Count + 1;

        /// <summary>무쌍: item-card rerolls left this run (킹 강화 ▸ 리롤 gives 0–3 at the start).</summary>
        public int RerollsLeft { get; private set; }
        /// <summary>The reroll button is shown (the run started with rerolls).</summary>
        public bool ShowsReroll => IsEndless && MetaProgress.RerollsPerRun > 0;
        public bool CanReroll => State == GameState.Upgrade && upgradeDoneAt < 0f && RerollsLeft > 0;

        /// <summary>Spends a reroll: the offer is drawn again (same size and kind), the choice cleared.</summary>
        public void RerollUpgrades()
        {
            if (!CanReroll) { Sfx.Play("UI_Back"); return; }
            RerollsLeft--;
            RollOffers();
            Picked.Clear();
            Sfx.Play("UI_Confirm");
        }

        void RollOffers()
        {
            Offers.Clear();
            Offers.AddRange(ItemCatalog.Roll(Player, Director != null ? Director.Minutes : 0f,
                bossPick ? Upgrades.BossOffered : Upgrades.Offered, bossPick, keystoneLead));
        }

        /// <summary>Selects item card <paramref name="i"/> (another card switches to it), or unselects it if it was selected.</summary>
        public void PickUpgrade(int i)
        {
            if (State != GameState.Upgrade || upgradeDoneAt >= 0f || i < 0 || i >= Offers.Count) return;
            if (Picked.Remove(i)) { Sfx.Play("UI_Back"); return; }
            if (Picked.Count >= PicksNeeded) Picked.RemoveAt(0);   // one item: choosing another card switches to it
            Picked.Add(i);
            Sfx.Play("UI_Confirm");
        }

        /// <summary>Confirm button: the chosen item is kept for good and the next round starts.</summary>
        public void ConfirmUpgrades()
        {
            if (!CanConfirmUpgrades) return;
            foreach (int i in Picked) Player.ApplyItem(Offers[i]);
            Record.upgrades += Picked.Count;
            Sfx.Play("UI_Title_Start");
            upgradeDoneAt = StateTime;
        }

        float upgradeDoneAt = -1f;

        void EnterUpgrade(bool boss)
        {
            bossPick = boss;
            keystoneLead = boss && chestsOpened == 0;
            RollOffers();
            if (boss) chestsOpened++;
            Picked.Clear();
            OfferCursor = -1;
            upgradeDoneAt = Offers.Count == 0 ? 0f : -1f;
            EnterState(GameState.Upgrade);
        }

        void UpdateUpgrade()
        {
            if (upgradeDoneAt >= 0f)
            {
                // A short beat to see the upgrades land, then on to the next round.
                if (StateTime - upgradeDoneAt > 0.5f)
                {
                    // 무쌍: back into the fight (the next level, if any, comes up straight after).
                    EnterState(GameState.Playing);
                    ApplyTimeScale();
                }
                return;
            }
            int key = GameInput.NumberPressed;
            if (key >= 1 && key <= Offers.Count) PickUpgrade(key - 1);
            // ←/→ walk the cards, the confirm button and the reroll button; Enter / A toggles a card or presses a button.
            int step = GameInput.MenuStep, slots = Offers.Count + (ShowsReroll ? 2 : 1);
            if (step != 0)
            {
                OfferCursor = OfferCursor < 0 ? 0 : (OfferCursor + step + slots) % slots;
                Sfx.Play("UI_Hover");
            }
            if (ShowsReroll && GameInput.Reroll) RerollUpgrades();
            if (GameInput.Confirm)
            {
                if (OfferCursor == RerollSlot && ShowsReroll) RerollUpgrades();
                else if (OfferCursor == ConfirmSlot || (OfferCursor < 0 && CanConfirmUpgrades)) ConfirmUpgrades();
                else if (OfferCursor >= 0) PickUpgrade(OfferCursor);
            }
        }

        public EnemyBase SpawnEnemy(PieceType type, Vector3 pos)
        {
            switch (type)
            {
                case PieceType.Knight: return SpawnCustom<KnightEnemy>(type, pos);
                case PieceType.Bishop: return SpawnCustom<BishopEnemy>(type, pos);
                case PieceType.Rook: return SpawnCustom<RookEnemy>(type, pos);
                case PieceType.Queen: return SpawnCustom<QueenEnemy>(type, pos);
                case PieceType.Megatron: return SpawnCustom<ChessMegatron>(PieceType.Pawn, pos);
                default: return SpawnCustom<PawnEnemy>(type, pos);
            }
        }

        public T SpawnCustom<T>(PieceType modelType, Vector3 pos) where T : EnemyBase
        {
            var at = new Vector3(pos.x, 0f, pos.z);
            var facing = Quaternion.LookRotation(Vector3.back);
            T e;
            Transform model;
            var prefab = FindPiecePrefab<T>();
            if (prefab != null)
            {
                // Baked prefab: the enemy component plus its model (first child).
                e = Instantiate(prefab, at, facing).GetComponent<T>();
                e.name = prefab.name;
                model = e.transform.GetChild(0);
            }
            else
            {
                var go = new GameObject(typeof(T).Name);
                go.transform.SetPositionAndRotation(at, facing);
                e = go.AddComponent<T>();
                model = PieceFactory.BuildEnemy(modelType, go.transform);
            }
            e.Setup(modelType, model);
            Enemies.Add(e);
            return e;
        }

        GameObject FindPiecePrefab<T>() where T : EnemyBase
        {
            if (piecePrefabs == null) return null;
            foreach (var p in piecePrefabs)
            {
                if (p == null) continue;
                var c = p.GetComponent<EnemyBase>();
                if (c != null && c.GetType() == typeof(T)) return p;
            }
            return null;
        }

        public void ClearEnemies()
        {
            foreach (var e in Enemies) if (e != null) Destroy(e.gameObject);
            Enemies.Clear();
            BoardSlots.Clear();
        }

        public int DamageEvents { get; private set; }

        /// <summary>Play record of the current run (shown on the endless mode's results screen).</summary>
        public class RunRecord
        {
            public float damageDealt, damageTaken, biggestHit;
            public int kills, darkKills, crits, flasksUsed, upgrades;
        }

        public RunRecord Record { get; private set; } = new RunRecord();

        public void ReportKill(EnemyBase e)
        {
            Record.kills++;
            if (e.EliteTier > 0) Record.darkKills++;
            if (CurrentMode == Mode.Game) OnRoundPieceCaptured(e);   // a round's reinforcements may be waiting on this capture
            if (Player != null)
            {
                Player.Restore(Player.Stats.lifeSteal);   // life steal: a fixed amount of health back for every capture
                Director?.OnKill(e);
            }
        }

        public void ReportPlayerDamage(float amount) => Record.damageTaken += amount;
        public void ReportFlask() => Record.flasksUsed++;

        /// <param name="quiet">No popup sound (damage that ticks often, like the Black Aurora).</param>
        public void ReportDamage(EnemyBase e, float amount, bool crit = false, bool quiet = false) =>
            ReportDamage(e, amount, crit ? 1 : 0, DamageKind.Direct, quiet);

        /// <summary>A blow's damage number: <paramref name="critTier"/> 0 normal, 1 crit, 2+ extra crits.</summary>
        public void ReportDamage(EnemyBase e, float amount, int critTier, DamageKind kind, bool quiet = false)
        {
            DamageEvents++;
            Record.damageDealt += amount;
            Record.biggestHit = Mathf.Max(Record.biggestHit, amount);
            if (critTier > 0) Record.crits++;
            if (!quiet) Sfx.Play("UI_DamagePopup");
            Popups.Add(new DamagePopup
            {
                position = e.transform.position + Vector3.up * (e.IsBoss ? 3.3f : 2.3f) + Random.insideUnitSphere * 0.3f,
                amount = amount,
                time = Time.unscaledTime,
                critTier = critTier,
                kind = kind,
            });
            if (Popups.Count > 32) Popups.RemoveAt(0);
        }

        public void ShowBanner(string text)
        {
            Banner = text;
            BannerTime = Time.unscaledTime;
        }

        public void OnPlayerDied()
        {
            Deaths++;
            Sfx.Play("GAME_Defeat");
            ResetTime();
            // An endless run ends here: coins for it, and keep it if it's the best yet.
            if (IsEndless && Director != null) FinishMusou(false);
            else NewBest = false;
            EnterState(GameState.Dead);
        }

        /// <summary>The run that just ended (무쌍) or was won (normal) beat the saved best.</summary>
        public bool NewBest { get; private set; }

        /// <summary>무쌍: coins earned by the run that just ended (death or clear; see <see cref="MetaProgress.AwardRun"/>).</summary>
        public int CoinsEarned { get; private set; }

        /// <summary>무쌍 run over (fallen, or the 체스메가트론 taken): the coins and the best record.</summary>
        void FinishMusou(bool cleared)
        {
            CoinsEarned = MetaProgress.AwardRun(Director.Elapsed, Record.kills);
            NewBest = BestRecord.Submit(Director.Elapsed, Director.Level, Record.damageDealt, Record.kills, cleared);
        }

        /// <summary>
        /// Pieces attacking right now in the same turn pool as <paramref name="except"/>: pawns share their own pool, the
        /// other pieces another, so pawns keep pressing while the bigger pieces take their turns.
        /// </summary>
        public int ActiveAttackers(EnemyBase except)
        {
            int n = 0;
            bool pawn = except != null && except.Type == PieceType.Pawn;
            foreach (var e in Enemies)
                if (e != null && e != except && !e.IsDead && e.IsAttacking && (e.Type == PieceType.Pawn) == pawn) n++;
            return n;
        }

        /// <summary>No other (non-boss) piece in the same turn pool has been waiting longer for its turn to strike.</summary>
        public bool IsNextInLine(EnemyBase e)
        {
            float mine = e.ReadySince;
            bool pawn = e.Type == PieceType.Pawn;
            foreach (var o in Enemies)
                if (o != null && o != e && !o.IsDead && !o.IsBoss && (o.Type == PieceType.Pawn) == pawn && o.ReadySince < mine) return false;
            return true;
        }

        public EnemyBase Boss
        {
            get
            {
                foreach (var e in Enemies)
                    if (e != null && e.IsBoss && !e.IsDead) return e;
                return null;
            }
        }

        int AliveCount()
        {
            int n = 0;
            foreach (var e in Enemies) if (e != null && !e.IsDead) n++;
            return n;
        }

        void Update()
        {
            Enemies.RemoveAll(e => e == null);
            if (Player != null) BoardSlots.UpdateKing(Player.FlatPos);
            if (!musicStarted)
            {
                // First frame (listeners are attached by now): ambience and the opening music.
                musicStarted = true;
                Sfx.Play("AMB_Hall");
                if (CurrentMode == Mode.Practice) Sfx.Play("BGM_Practice");
                else if (State == GameState.Title) Sfx.Play("BGM_Title");
            }
            StateTime += Time.unscaledDeltaTime;
            TickTime();

            switch (State)
            {
                case GameState.Title:
                    if (skipTitle) { skipTitle = false; StartWave(0); break; }
                    // Title menu: ←/→ the mode, ↑/↓ the button, Enter / A / Start presses it. The options and king-upgrade
                    // windows take the keys while they are open (and on the frame they close).
                    if (TitleOptions || titleOptionsFrame == Time.frameCount || TitleUpgrades || titleUpgradesFrame == Time.frameCount) break;
                    int step = GameInput.MenuStep;
                    if (step != 0) { TitleChoice = (TitleChoice + step + 2) % 2; Sfx.Play("UI_Hover"); }
                    int vstep = GameInput.MenuVStep;
                    if (vstep != 0) { TitleFocus = (TitleFocus + vstep + TitleButtons) % TitleButtons; Sfx.Play("UI_Hover"); }
                    if (GameInput.Confirm) PressTitleButton(TitleFocus);
                    break;

                case GameState.Playing:
                    if (GameInput.Pause) TogglePause();
                    if (Paused && GameInput.MainMenu) { QuitToTitle(); break; }
                    if (Paused) break;
                    RunTime += Time.deltaTime;
                    ResolveCollisions();
                    if (IsEndless && Director != null)
                    {
                        Director.Update(Time.deltaTime);
                        if (Director.Won)
                        {
                            // The 체스메가트론 taken: the run is won (it crumbles behind the results; the rest stand still).
                            FinishMusou(true);
                            ResetTime();
                            EnterState(GameState.Victory);
                            Sfx.Play("GAME_Victory");
                            break;
                        }
                        CheckMusouRewards();
                        break;
                    }
                    if (CurrentMode == Mode.Game) LandReinforcements();
                    if (UsesRounds && AliveCount() == 0 && StateTime > 1f)
                    {
                        if (!IsEndless && WaveIndex >= ClassicRounds.Count - 1)
                        {
                            // The normal mode won: keep the clear if it's the best yet (fewest deaths, then fastest).
                            NewBest = NormalRecord.Submit(Deaths, RunTime);
                            EnterState(GameState.Victory);
                            Sfx.Play("GAME_Victory");
                        }
                        else
                        {
                            Player.Rest();
                            returnedToStart = false;
                            ShowBanner("기물 포획");
                            Sfx.Play("GAME_RoundClear");
                            EnterState(GameState.WaveClear);
                        }
                    }
                    break;

                case GameState.WaveClear:
                    // Let the King finish his last move, then put him back on e1 before the next round.
                    if (!returnedToStart && StateTime > 2.3f)
                    {
                        returnedToStart = true;
                        Player.ReturnToStart(SquareToWorld("e1"), 0f);
                        Rig.Snap();
                    }
                    if (StateTime > 3.4f)
                    {
                        // (무쌍 mode has no rounds: never here.)
                        if (IsEndless) StartWave(0);
                        else StartWave(WaveIndex + 1);
                    }
                    break;

                case GameState.Upgrade:
                    UpdateUpgrade();
                    break;

                case GameState.Dead:
                    if (!UsesRounds)
                    {
                        if (StateTime > 1.5f) RevivePlayerInPlace();
                        break;
                    }
                    // Endless keeps its results flow; normal offers a retry or a challenge record.
                    if (CurrentMode == Mode.Game && StateTime > 1.8f)
                    {
                        int deathStep = GameInput.MenuStep;
                        if (deathStep == 0) deathStep = GameInput.MenuVStep;
                        if (deathStep != 0) { DeathFocus = (DeathFocus + deathStep + 2) % 2; Sfx.Play("UI_Hover"); }
                        if (GameInput.Confirm) PressDeathButton(DeathFocus);
                    }
                    break;

                case GameState.RecordEntry:
                    if (!Submitting && StateTime > 0.2f && GameInput.Back) BackToTitle();
                    break;

                case GameState.Victory:
                    // The run is won: the results / victory screen takes the nickname and its own confirm (see SubmitRun).
                    break;
            }
        }

        // ---------------------------------------------------------------- lab automation hooks

        // ---------------------------------------------------------------- main menu (mode select)

        /// <summary>Scenes of the two game modes (both in the build settings).</summary>
        public const string NormalScene = "NormalMode", EndlessScene = "EndlessMode";

        /// <summary>Title menu selection: 0 normal mode (ten rounds), 1 endless mode.</summary>
        public int TitleChoice
        {
            get => titleChoice;
            set
            {
                if (value == titleChoice) return;
                titleChoice = value;
                // The other mode's title is its own scene: show it (the backdrop is that mode's real world).
                if (State == GameState.Title && (titleChoice == 1) != IsEndless && !switchingTitle)
                {
                    switchingTitle = true;
                    UnityEngine.SceneManagement.SceneManager.LoadScene(titleChoice == 1 ? EndlessScene : NormalScene);
                }
            }
        }

        int titleChoice;
        bool switchingTitle;

        /// <summary>The 무쌍 title has the 킹 강화 button (between start and options).</summary>
        public bool TitleHasUpgrades => IsEndless && TitleChoice == 1;

        public bool TitleHasTutorial => !IsEndless && TitleChoice == 0;
        /// <summary>Start, the mode-specific extra button, options, quit.</summary>
        public int TitleButtons => TitleHasUpgrades || TitleHasTutorial ? 4 : 3;

        /// <summary>The title button the keyboard / pad is on (the mouse moves it too).</summary>
        public int TitleFocus { get; set; }

        bool titleOptions, titleUpgrades;
        int titleOptionsFrame = -1, titleUpgradesFrame = -1;

        /// <summary>The options window is open over the title.</summary>
        public bool TitleOptions
        {
            get => titleOptions;
            set
            {
                if (titleOptions == value) return;
                titleOptions = value;
                titleOptionsFrame = Time.frameCount;   // the key that toggled it must not also press a title button
            }
        }

        /// <summary>The king-upgrade window (킹 강화, 무쌍 title) is open over the title.</summary>
        public bool TitleUpgrades
        {
            get => titleUpgrades;
            set
            {
                if (titleUpgrades == value) return;
                titleUpgrades = value;
                titleUpgradesFrame = Time.frameCount;   // the key that toggled it must not also press a title button
            }
        }

        /// <summary>
        /// Presses a title button: 0 starts the chosen mode; on the 무쌍 title 1 opens 킹 강화; then options and quit.
        /// </summary>
        public void PressTitleButton(int button)
        {
            if (State != GameState.Title || TitleOptions || TitleUpgrades) return;
            TitleFocus = button;
            if (TitleHasTutorial)
            {
                if (button == 1)
                {
                    TutorialRequested = true;
                    Sfx.Play("UI_Confirm");
                    UnityEngine.SceneManagement.SceneManager.LoadScene("Practice");
                    return;
                }
                if (button > 1) button--;
            }
            if (TitleHasUpgrades)
            {
                if (button == 1) { TitleUpgrades = true; Sfx.Play("UI_Confirm"); return; }
                if (button > 1) button--;
            }
            if (button == 0) ChooseMode(TitleChoice);
            else if (button == 1) { TitleOptions = true; Sfx.Play("UI_Confirm"); }
            else Application.Quit();
        }

        static bool startFromMenu;   // set before loading the other mode's scene: it skips its title
        bool skipTitle;

        /// <summary>
        /// Starts the chosen mode: this scene's own mode begins at once; the other loads its scene, which then starts
        /// without showing the title again.
        /// </summary>
        public void ChooseMode(int choice)
        {
            if (State != GameState.Title) return;
            Sfx.Play("UI_Title_Start");
            bool endless = choice == 1;
            if (endless == IsEndless)
            {
                StartWave(0);
                return;
            }
            startFromMenu = true;
            UnityEngine.SceneManagement.SceneManager.LoadScene(endless ? EndlessScene : NormalScene);
        }

        public int DeathFocus { get; set; }

        /// <summary>Normal death: retry this round or review the unfinished run before leaving.</summary>
        public void PressDeathButton(int button)
        {
            if (CurrentMode != Mode.Game || State != GameState.Dead || StateTime <= 1.8f) return;
            Sfx.Play("UI_Confirm");
            if (button == 0) StartWave(WaveIndex);
            else EnterState(GameState.RecordEntry);
        }

        /// <summary>True while the finished run is on its way to the online ranking.</summary>
        public bool Submitting { get; private set; }

        /// <summary>Finished runs and normal challenge records can be submitted to their mode's ranking.</summary>
        public bool CanSubmitRun => IsEndless ? State == GameState.Dead || State == GameState.Victory
            : State == GameState.Victory || CurrentMode == Mode.Game && State == GameState.RecordEntry;

        /// <summary>
        /// Results confirm sends a finished run or a normal challenge record to its mode's ranking under
        /// <paramref name="nickname"/> (at most a few seconds — offline just skips it), then back to the title.
        /// Normal clears rank by deaths and time; unfinished challenges by round reached and captures.
        /// </summary>
        public async void SubmitRun(string nickname)
        {
            if (Submitting || !CanSubmitRun) return;
            Submitting = true;
            nickname = OnlineBoard.Sanitize(nickname);
            if (nickname.Length > 0) OnlineBoard.SavedName = nickname;
            Sfx.Play("UI_Confirm");
            System.Threading.Tasks.Task<bool> send;
            if (IsEndless)
            {
                float survived = Director != null ? Director.Elapsed : RunTime;
                int level = Director != null ? Director.Level : 1;
                send = OnlineBoard.Musou.Submit(nickname, Record.kills, survived, new Dictionary<string, object>
                    { { "level", level }, { "time", Mathf.FloorToInt(survived) }, { "kills", Record.kills }, { "damage", Mathf.RoundToInt(Record.damageDealt) } });
            }
            else
            {
                bool cleared = State == GameState.Victory;
                send = cleared || OnlineBoard.SubmitNormalChallenges
                    ? OnlineBoard.Normal.Submit(nickname, Deaths, RunTime, new Dictionary<string, object>
                    {
                        { "cleared", cleared }, { "round", WaveIndex + 1 }, { "deaths", Deaths },
                        { "time", Mathf.RoundToInt(RunTime) }, { "kills", Record.kills },
                        { "damage", Mathf.RoundToInt(Record.damageDealt) }, { "damageTaken", Mathf.RoundToInt(Record.damageTaken) },
                        { "perfectDodges", Player.JustDodgeCount }
                    })
                    : System.Threading.Tasks.Task.FromResult(false);
            }
            await System.Threading.Tasks.Task.WhenAny(send, System.Threading.Tasks.Task.Delay(6000));
            if (this == null) return;   // the scene went away meanwhile
            Submitting = false;
            BackToTitle();
        }

        /// <summary>Pause ▸ 메인 메뉴: abandons the run (nothing is recorded) and reloads this scene's title.</summary>
        public void QuitToTitle()
        {
            if (!UsesRounds && !IsTutorial) return;
            Paused = false;
            Time.timeScale = 1f;
            Sfx.Play("UI_Back");
            StartMode = Mode.Game;
            TutorialRequested = false;
            UnityEngine.SceneManagement.SceneManager.LoadScene(IsTutorial ? NormalScene : gameObject.scene.name);
        }

        /// <summary>Results → the title: the scene reloads (a fresh board, King and run).</summary>
        public void BackToTitle()
        {
            if (Submitting || State != GameState.Dead && State != GameState.Victory && State != GameState.RecordEntry) return;
            Sfx.Play("UI_Confirm");
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>Title → first round, as if Confirm was pressed (used by the sound-reference capture).</summary>
        public void DebugStartGame()
        {
            Sfx.Play("UI_Title_Start");
            StartWave(0);
        }

        public void DebugStartWave(int index) => StartWave(IsEndless ? Mathf.Max(0, index) : Mathf.Clamp(index, 0, ClassicRounds.Count - 1));
        public void DebugTogglePause() => TogglePause();

        void TogglePause()
        {
            Paused = !Paused;
            Sfx.Play(Paused ? "GAME_Pause" : "UI_Back");
            Cursor.lockState = Paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = Paused;
            ApplyTimeScale();
        }

        // ---------------------------------------------------------------- time control
        // Hit-stop and slow motion are timers in real time; the world's timeScale is their product.
        // The King runs on PlayerDeltaTime, which ignores slow motion (but not hit-stop),
        // so a perfect dodge slows the enemies while the King keeps full speed.

        const float HitStopScale = 0.1f;
        float hitStopTimer, slowTimer, slowScale = 1f;

        /// <summary>Real-time frame delta (uses the fixed capture step when frames are being recorded).</summary>
        static float RealDelta => Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;

        public bool SlowMoActive => slowTimer > 0f;
        /// <summary>The current slow motion belongs to a perfect dodge (무쌍 only).</summary>
        public bool PerfectDodgeSlowMoActive { get; private set; }
        public float SlowMoRemaining => slowTimer;
        /// <summary>How long the current (or last) slow motion was set to run.</summary>
        public float SlowMoLength { get; private set; }

        public float PlayerDeltaTime
        {
            get
            {
                if (Paused) return 0f;
                if (!SlowMoActive) return Time.deltaTime;
                return RealDelta * (hitStopTimer > 0f ? HitStopScale : 1f);
            }
        }

        /// <summary>
        /// 무쌍: many sources ask for hit-stops (the swing, power feedback, multi-hits, crits, posture breaks), and on a
        /// crowded board they used to run back to back — the battle stuttered. They share one budget there: a stop lasts at
        /// most <see cref="MusouStopMax"/>, and after one ends the next waits <see cref="MusouStopGap"/> real seconds (asks
        /// in between are dropped). The normal mode keeps every stop as asked.
        /// </summary>
        const float MusouStopMax = 0.1f, MusouStopGap = 0.25f;
        float stopReadyAt;
        bool PacedStops => IsEndless && Director != null;

        /// <summary>
        /// Hit-stop of at least <paramref name="duration"/>: lengthens one already running instead of being ignored (the
        /// 무쌍 crit tiers stack their stop on a heavy's longer one without cutting it).
        /// </summary>
        public void ExtendHitStop(float duration)
        {
            if (!HitStopEnabled || Paused) return;
            if (PacedStops)
            {
                if (hitStopTimer <= 0f && Time.unscaledTime < stopReadyAt) return;
                duration = Mathf.Min(duration, MusouStopMax);
                if (duration <= hitStopTimer) return;
                stopReadyAt = Time.unscaledTime + duration + MusouStopGap;
            }
            hitStopTimer = Mathf.Max(hitStopTimer, duration);
            ApplyTimeScale();
        }

        public void HitStop(float duration)
        {
            if (!HitStopEnabled || Paused || hitStopTimer > 0f) return;
            if (PacedStops)
            {
                if (Time.unscaledTime < stopReadyAt) return;
                duration = Mathf.Min(duration, MusouStopMax);
                stopReadyAt = Time.unscaledTime + duration + MusouStopGap;
            }
            hitStopTimer = duration;
            ApplyTimeScale();
        }

        public void SlowMo(float scale, float duration)
        {
            CancelPerfectDodgeSlowMo();
            Sfx.Play("PL_SlowMo_Loop");
            slowScale = scale;
            slowTimer = duration;
            SlowMoLength = duration;
            ApplyTimeScale();
        }

        public void StartPerfectDodgeSlowMo(float scale, float duration)
        {
            SlowMo(scale, duration);
            if (IsEndless) PerfectDodgeSlowMoActive = true;
        }

        void CancelPerfectDodgeSlowMo()
        {
            if (!PerfectDodgeSlowMoActive) return;
            PerfectDodgeSlowMoActive = false;
            Player?.CancelPendingPerfectDodge();
        }

        public void EndSlowMo()
        {
            CancelPerfectDodgeSlowMo();
            if (slowTimer > 0f) Sfx.Play("PL_SlowMo_End");
            slowTimer = 0f;
            ApplyTimeScale();
        }

        void ResetTime()
        {
            CancelPerfectDodgeSlowMo();
            hitStopTimer = slowTimer = 0f;
            ApplyTimeScale();
        }

        void TickTime()
        {
            if (Paused) return;
            float dt = RealDelta;
            if (hitStopTimer > 0f) hitStopTimer -= dt;
            if (slowTimer > 0f)
            {
                slowTimer -= dt;
                if (slowTimer <= 0f)
                {
                    CancelPerfectDodgeSlowMo();
                    Sfx.Play("PL_SlowMo_End");
                }
            }
            ApplyTimeScale();
        }

        void ApplyTimeScale()
        {
            // Paused, or a 무쌍 level-up choice on screen: the battle stands still.
            if (Paused || (State == GameState.Upgrade && IsEndless)) { Time.timeScale = 0f; return; }
            Time.timeScale = (hitStopTimer > 0f ? HitStopScale : 1f) * (slowTimer > 0f ? slowScale : 1f);
        }

        void ResolveCollisions()
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                var a = Enemies[i];
                if (a == null || a.IgnoresCollision) continue;

                for (int j = i + 1; j < Enemies.Count; j++)
                {
                    var b = Enemies[j];
                    if (b == null || b.IgnoresCollision) continue;
                    Push(a.transform, b.transform, a.Radius + b.Radius, a.IsBoss ? 0.1f : b.IsBoss ? 0.9f : 0.5f);
                }

                if (!Player.IsDead && !Player.PassesThroughPieces)
                    Push(Player.transform, a.transform, Player.Radius + a.Radius, a.IsBoss ? 0.9f : 0.6f);
            }
        }

        /// <summary>Separates two bodies; <paramref name="shareA"/> is how much of the overlap A absorbs.</summary>
        static void Push(Transform a, Transform b, float minDist, float shareA)
        {
            Vector3 d = a.position - b.position;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist >= minDist) return;
            Vector3 n = dist > 0.001f ? d / dist : Vector3.right;
            float overlap = minDist - dist;
            a.position += n * (overlap * shareA);
            b.position -= n * (overlap * (1f - shareA));
        }
    }
}
