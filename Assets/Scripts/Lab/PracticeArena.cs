using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KingLastPiece
{
    /// <summary>
    /// Training ground (Scenes/Practice.unity): areas the King travels between from the area menu (B, then click an
    /// area or press 1–5): dummies, sparring (1-5 spawn Pawn…Queen, E Dark tier, X clear), the 체스메가트론 (6 drop it
    /// again, 7 next pattern, 8 second phase, F1–F8 counter previews), the item lab (T item window) and the heavy-cut
    /// motion comparison (1-3). Everywhere: C reset the area, G invincible, I infinite stamina, H hit-stop, V board slots.
    /// A player build run with "-autoshot &lt;dir&gt;" captures regression sheets + stats (styles, dodge, stagger…).
    /// </summary>
    public class PracticeArena : MonoBehaviour
    {
        public static PracticeArena Instance { get; private set; }
        public bool IsTutorial { get; private set; }

        public int StyleIndex { get; private set; } = AttackStyles.DefaultIndex;
        public bool Invincible { get; private set; }
        public bool InfiniteStamina { get; private set; } = true;

        static readonly PieceType[] SpawnKeys = { PieceType.Pawn, PieceType.Knight, PieceType.Bishop, PieceType.Rook, PieceType.Queen };
        public AttackStyle Style => AttackStyles.All[StyleIndex];

        static readonly Vector3 PlayerStart = new Vector3(0f, 0f, -3f);

        // Front, front-left/right (~40°), sides (90°), behind — shows each style's coverage.
        static readonly Vector3[] DummySlots =
        {
            new Vector3(0f, 0f, -0.5f),
            new Vector3(-1.9f, 0f, -0.9f), new Vector3(1.9f, 0f, -0.9f),
            new Vector3(-2.4f, 0f, -3f), new Vector3(2.4f, 0f, -3f),
            new Vector3(0f, 0f, -5.4f),
        };

        /// <summary>The training ground's areas, in the order of the area menu.</summary>
        public enum Area { Dummies, Sparring, Boss, Items, Motion }
        static readonly string[] AreaNamesKo = { "허수아비 훈련장", "실전 대련장", "보스 훈련장", "아이템 연구소", "강공격 모션 비교" };
        static readonly string[] AreaNamesEn = { "Dummy Yard", "Sparring Ring", "Boss Practice", "Item Lab", "Heavy Motion Test" };
        static readonly string[] AreaLinesKo =
        {
            "허수아비 6개 — 콤보 범위와 타격감",
            "흑색 기물 소환 — 일반 · 다크 단계 선택",
            "체스메가트론 — 패턴과 완벽한 회피 반격",
            "아이템 조합 장착·초기화, 허수아비와 실제 기물에 효과 시험",
            "강공격 모션 3안을 허수아비로 비교",
        };
        static readonly string[] AreaLinesEn =
        {
            "6 dummies — combo range and hit feel",
            "Summon black pieces — Normal or Dark tier",
            "Chess Megatron — patterns and Perfect Dodge counters",
            "Equip/reset item builds, test on dummies and pieces",
            "Compare 3 Heavy Attack motions on dummies",
        };
        /// <summary>The areas' names in the chosen language (area menu order).</summary>
        public static string[] AreaNames => Loc.En ? AreaNamesEn : AreaNamesKo;
        /// <summary>The areas' one-line descriptions in the chosen language.</summary>
        public static string[] AreaLines => Loc.En ? AreaLinesEn : AreaLinesKo;

        // Heavy-cut comparison: three starting spots side by side, a dummy in front of each.
        static readonly float[] MotionX = { -5.5f, 0f, 5.5f };
        static readonly string[] MotionNamesKo = { "1. 탄력형", "2. 균형형", "3. 무게형" };
        static readonly string[] MotionNamesEn = { "1. Springy", "2. Balanced", "3. Weighty" };
        static readonly string[] MotionDetailsKo =
        {
            "준비 0.68 · 높이 2.15 · X 0.88 · 머리 착지 0.96 · 복귀 1.32",
            "준비 0.72 · 높이 2.40 · X 0.92 · 머리 착지 1.00 · 복귀 1.36",
            "준비 0.75 · 높이 2.60 · X 0.97 · 머리 착지 1.05 · 복귀 1.41",
        };
        static readonly string[] MotionDetailsEn =
        {
            "Windup 0.68 · Height 2.15 · X 0.88 · Head land 0.96 · Recover 1.32",
            "Windup 0.72 · Height 2.40 · X 0.92 · Head land 1.00 · Recover 1.36",
            "Windup 0.75 · Height 2.60 · X 0.97 · Head land 1.05 · Recover 1.41",
        };
        public static string[] MotionNames => Loc.En ? MotionNamesEn : MotionNamesKo;
        public static string[] MotionDetails => Loc.En ? MotionDetailsEn : MotionDetailsKo;
        // The old leaping cuts, kept for comparison: the game's heavy is now the charged rush (every other area).
        // Built in Awake: the attack styles read the balance sheet (Resources.Load), which Unity forbids while the
        // component is being constructed — a static initializer here would run then.
        AttackDef[] MotionTrials;
        public static Vector3 MotionStation(int i) => new Vector3(MotionX[i], 0f, 0.5f);
        static Vector3 MotionStart(int i) => MotionStation(i) - Vector3.forward * 2.4f;
        static readonly Vector3[] MotionDummies =
        {
            MotionStation(0) + Vector3.forward * 2f, MotionStation(1) + Vector3.forward * 2f, MotionStation(2) + Vector3.forward * 2f,
        };

        public Area Current { get; private set; } = Area.Dummies;
        /// <summary>The area menu is open: the cursor is free to click an area.</summary>
        public bool AreaMenuOpen { get; private set; }
        /// <summary>The leaping-cut motion tried in the comparison area (0–2).</summary>
        public int MotionIndex { get; private set; } = 2;

        Vector3[] dummyLayout = DummySlots;
        TrainingDummy[] dummies = new TrainingDummy[0];
        float[] respawnTimers = new float[0];
        GameManager game;
        bool automated;
        Coroutine bossCounterPreview;
        public int BossRangedPreviewIndex { get; private set; } = 1;
        public int BossClosePreviewIndex { get; private set; } = -1;

        static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        static readonly Key[] BossCounterKeys = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8 };

        void Awake()
        {
            Instance = this;
            IsTutorial = GameManager.TutorialRequested;
            GameManager.TutorialRequested = false;
            MotionTrials = new[] { AttackStyles.HeavyCut(0), AttackStyles.HeavyCut(1), AttackStyles.HeavyCut(2) };
            // The scene has a baked GameManager (set to Practice); older scenes get one created here.
            GameManager.StartMode = GameManager.Mode.Practice;
            game = FindFirstObjectByType<GameManager>();
            if (game == null) game = new GameObject("GameManager").AddComponent<GameManager>();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (IsTutorial)
            {
                SelectStyle(AttackStyles.DefaultIndex);
                gameObject.AddComponent<TutorialDirector>();
                return;
            }
            game.Player.InfiniteStamina = true;
            SelectStyle(StyleIndex);
            ResetLab();

            string dir = GetArg("-autoshot");
            if (dir != null) StartCoroutine(AutoShot(dir));
        }

        public void SelectStyle(int index)
        {
            StyleIndex = Mathf.Clamp(index, 0, AttackStyles.All.Length - 1);
            game.Player.Style = Style;
        }

        /// <summary>V: show the board slots (attack squares red, waiting squares grey, the King's square gold).</summary>
        public bool SlotViewOn { get { var v = GetComponent<SlotDebugView>(); return v != null && v.enabled; } }

        // ---------------------------------------------------------------- item test window (T)

        /// <summary>The item test window is open: the cursor is free to click items.</summary>
        public bool ItemPanelOpen { get; private set; }
        /// <summary>The base the item tests start from: the endless mode's weak King (true) or the classic one.</summary>
        public bool EndlessBase { get; private set; }

        public void ToggleItemPanel()
        {
            ItemPanelOpen = !ItemPanelOpen;
            ApplyCursor();
            Sfx.Play(ItemPanelOpen ? "UI_Confirm" : "UI_Back");
        }

        /// <summary>B: opens or closes the area menu.</summary>
        public void ToggleAreaMenu()
        {
            AreaMenuOpen = !AreaMenuOpen;
            ApplyCursor();
            Sfx.Play(AreaMenuOpen ? "UI_Confirm" : "UI_Back");
        }

        /// <summary>A window over the arena frees the cursor; with none the cursor goes back to the camera.</summary>
        void ApplyCursor()
        {
            bool free = ItemPanelOpen || AreaMenuOpen;
            Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = free;
        }

        /// <summary>Travels to an area: the board is cleared and set up for it, the King on its starting spot.</summary>
        public void GoTo(Area area)
        {
            Current = area;
            AreaMenuOpen = false;
            ItemPanelOpen = area == Area.Items;
            if (area == Area.Items && !EndlessBase)
            {
                EndlessBase = true;
                ResetItems();
            }
            ApplyCursor();
            ResetLab();
            if (area == Area.Items) ResetDamageMeter();
            game.ShowBanner(AreaNames[(int)area]);
            Sfx.Play("UI_Confirm");
        }

        /// <summary>1–3 in the comparison area: the King steps to that motion's spot and its heavy cut uses it.</summary>
        void SelectMotion(int i)
        {
            MotionIndex = i;
            game.Player.HeavyMotionTrial = MotionTrials[i];
            game.Player.ResetForWave(MotionStart(i), 0f);
            game.Rig.Snap();
        }

        /// <summary>Gives an offerable item to the King; the same core-slot exclusions apply as in a real run.</summary>
        public void GiveItem(Item item)
        {
            var p = game.Player;
            if (item == null || !ItemCatalog.Offerable(item, p))
            {
                Sfx.Play("UI_Back");
                return;
            }
            p.ApplyItem(item);
            Sfx.Play("UI_Confirm");
        }

        /// <summary>Forgets every item: back to the chosen base stats.</summary>
        public void ResetItems()
        {
            game.Player.ResetStatsForLab(EndlessBase ? PlayerStats.EndlessStart() : PlayerStats.Classic());
            Sfx.Play("UI_Back");
        }

        public void ToggleBase()
        {
            EndlessBase = !EndlessBase;
            ResetItems();
        }

        // ---------------------------------------------------------------- item lab: build presets and damage meter
        // (design doc king-musou-balance-plan-v0-1 §4 step 1: measure each build's damage at each point of a run)

        /// <summary>The three reference builds, items in the order a run would pick them (cores first). Each item once,
        /// as in a run. [제안 - 개발 기본값]: the measurement reference, not a recommended build.</summary>
        static readonly (string name, string nameEn, string[] items)[] Presets =
        {
            ("근접 · 검무", "Melee · Sword Dance", new[]
            {
                "ks_tempest", "accel_gear", "s_overlord_token", "chain_lightning", "s_berserker_token", "s_destroyer_seal",
                "s_dancer_seal", "overdrive", "s_headsman_token", "s_fate_orb", "s_sharp_scope", "king_heal",
                "s_burning_whetstone", "s_swordsman_charm", "s_lucky_potato", "s_glass_claw", "s_sharp_powder",
                "s_heavy_pole", "s_double_edge", "s_light_pole", "s_unyielding_orb", "s_alchemist_scale",
            }),
            ("공전 탄환", "Orbiting Rounds", new[]
            {
                "orbit_bullets", "magazine", "million_volt", "accel_gear", "ricochet", "s_overlord_token", "chain_lightning",
                "s_berserker_token", "s_destroyer_seal", "s_dancer_seal", "s_headsman_token", "s_fate_orb", "ks_tempest",
                "s_sharp_scope", "s_lucky_potato", "s_glass_claw", "s_burning_whetstone", "s_swordsman_charm",
                "s_rusty_giantblade", "s_heavy_spear", "s_sharp_powder", "s_unyielding_orb",
            }),
            ("강공격 · 대지 폭발", "Heavy Attack · Earthwake", new[]
            {
                "ks_issen", "charge_up", "double_dash", "overcharge", "kill_reload", "s_overlord_token", "s_destroyer_seal",
                "s_rusty_giantblade", "s_glass_claw", "chain_blast", "s_headsman_token", "s_fate_orb", "meteor",
                "s_berserker_token", "s_lucky_potato", "s_burning_whetstone", "s_heavy_pole", "s_heavy_spear",
                "s_sharp_powder", "s_long_fuse", "s_unyielding_orb", "s_sharp_lens",
            }),
        };
        /// <summary>Points of a run the presets stand for, and the items a run has by then (level 20 at 20:00: a level
        /// about every minute, boss chests at 5, 10 and 15 minutes).</summary>
        static readonly int[] PresetMinutes = { 5, 10, 15, 20 };
        static readonly int[] PresetItemCounts = { 6, 12, 17, 22 };
        int presetMinute = PresetMinutes.Length - 1, presetKind = -1;

        /// <summary>The preset on the King now ("" for none).</summary>
        public string PresetLabel => presetKind < 0 ? "" : Loc.En
            ? $"{Presets[presetKind].nameEn} · {PresetMinutes[presetMinute]} min ({PresetItemCounts[presetMinute]} items)"
            : $"{Presets[presetKind].name} · {PresetMinutes[presetMinute]}분 ({PresetItemCounts[presetMinute]}개)";
        public int PresetMinute => PresetMinutes[presetMinute];

        /// <summary>
        /// F5–F7: the 무쌍 starting King with that build's first items for the chosen minute (F8 cycles it). An item that
        /// can't be offered yet (오버 드라이브 needs 200% attack speed) waits and is given as soon as the items after it
        /// unlock it, still within the minute's item count.
        /// </summary>
        void ApplyPreset(int kind)
        {
            presetKind = kind;
            EndlessBase = true;
            game.Player.ResetStatsForLab(PlayerStats.EndlessStart());
            var p = game.Player;
            int want = PresetItemCounts[presetMinute], given = 0;
            var waiting = new List<Item>();
            foreach (var id in Presets[kind].items)
            {
                if (given >= want) break;
                var it = ItemCatalog.Find(id);
                if (it == null) { Debug.LogWarning($"[Preset] unknown item {id}"); continue; }
                if (!ItemCatalog.Offerable(it, p)) { waiting.Add(it); continue; }
                p.ApplyItem(it);
                given++;
                for (int i = 0; i < waiting.Count && given < want; i++)
                {
                    if (!ItemCatalog.Offerable(waiting[i], p)) continue;
                    p.ApplyItem(waiting[i]);
                    waiting.RemoveAt(i);
                    given++;
                    i = -1;   // one item may unlock another
                }
            }
            foreach (var it in waiting) Debug.LogWarning($"[Preset] {it.id} not given (never offerable in this build)");
            ResetDamageMeter();
            game.ShowBanner(Loc.En ? $"Preset  ·  {PresetLabel}" : $"프리셋  ·  {PresetLabel}");
            Sfx.Play("UI_Confirm");
        }

        void CyclePresetMinute()
        {
            presetMinute = (presetMinute + 1) % PresetMinutes.Length;
            if (presetKind >= 0) ApplyPreset(presetKind);
            else { game.ShowBanner(Loc.En ? $"Preset Time  ·  {PresetMinute} min" : $"프리셋 시점  ·  {PresetMinute}분"); Sfx.Play("UI_Confirm"); }
        }

        /// <summary>Damage meter window: the damage dealt over the last this many seconds.</summary>
        public const int MeterSeconds = 10;
        readonly float[] meterBuckets = new float[MeterSeconds];
        int meterBucket;
        float meterBucketAt, meterLastTotal, meterStartedAt;

        /// <summary>Damage per second over the last <see cref="MeterSeconds"/> seconds (all targets).</summary>
        public float MeterDps { get; private set; }
        public float MeterPeak { get; private set; }
        /// <summary>Damage since the meter was last reset (R or a preset), and for how long.</summary>
        public float MeterTotal { get; private set; }
        public float MeterSecondsRunning => Time.time - meterStartedAt;

        void ResetDamageMeter()
        {
            System.Array.Clear(meterBuckets, 0, meterBuckets.Length);
            meterLastTotal = game.Record.damageDealt;
            meterBucketAt = meterStartedAt = Time.time;
            MeterDps = MeterPeak = MeterTotal = 0f;
        }

        void UpdateDamageMeter()
        {
            float total = game.Record.damageDealt, dealt = total - meterLastTotal;
            meterLastTotal = total;
            MeterTotal += dealt;
            while (Time.time - meterBucketAt >= 1f)
            {
                meterBucketAt += 1f;
                meterBucket = (meterBucket + 1) % MeterSeconds;
                meterBuckets[meterBucket] = 0f;
            }
            meterBuckets[meterBucket] += dealt;
            float sum = 0f;
            foreach (float b in meterBuckets) sum += b;
            MeterDps = sum / MeterSeconds;
            MeterPeak = Mathf.Max(MeterPeak, MeterDps);
        }

        void ToggleSlotView()
        {
            var view = GetComponent<SlotDebugView>();
            if (view == null) gameObject.AddComponent<SlotDebugView>();
            else view.enabled = !view.enabled;
        }

        /// <summary>C: sets the current area up again (pieces cleared, dummies back, the King on his spot).</summary>
        void ResetLab()
        {
            Balance.Reload();
            if (bossCounterPreview != null) { StopCoroutine(bossCounterPreview); bossCounterPreview = null; }
            game.ClearEnemies();
            Megatron = null;
            RestoreBossCounterDefaults();
            dummyLayout = Current switch
            {
                Area.Dummies or Area.Items => DummySlots,
                Area.Motion => MotionDummies,
                _ => System.Array.Empty<Vector3>(),
            };
            dummies = new TrainingDummy[dummyLayout.Length];
            respawnTimers = new float[dummyLayout.Length];
            game.Player.HeavyMotionTrial = Current == Area.Motion ? MotionTrials[MotionIndex] : null;
            game.Player.ResetForWave(Current == Area.Motion ? MotionStart(MotionIndex) : PlayerStart, 0f);
            game.Rig.Snap();
            for (int i = 0; i < dummyLayout.Length; i++) SpawnDummy(i);
            if (Current == Area.Boss) SpawnMegatron();
        }

        /// <summary>Reuses the arena reset and spawn helpers without enabling the developer controls.</summary>
        public EnemyBase PrepareTutorial(bool dummy, int pawns = 0)
        {
            Current = Area.Sparring;
            ResetLab();
            game.Player.InfiniteStamina = false;
            Vector3 ahead = game.Player.FlatPos + game.Rig.FlatForward * 4f;
            Vector3 right = game.Rig.FlatRight;
            if (dummy)
            {
                var lessonTarget = game.SpawnCustom<TrainingDummy>(PieceType.Pawn, ahead);
                lessonTarget.PrepareForTutorial();
                return lessonTarget;
            }
            EnemyBase first = null;
            for (int i = 0; i < pawns; i++)
            {
                var pawn = game.SpawnEnemy(PieceType.Pawn, ahead + right * (i * 2.4f - (pawns - 1) * 1.2f));
                if (first == null) first = pawn;
            }
            return first;
        }

        /// <summary>Drops a hostile piece on a free square of the 7th/8th rank, facing the King.</summary>
        void SpawnPiece(PieceType type)
        {
            string rank = type == PieceType.Pawn ? "7" : "8";
            string file = "abcdefgh".Substring(Random.Range(1, 7), 1);
            // One Dark piece, as in the normal mode (a Dark queen is always tier II: see EnemyBase.Empower).
            int tier = SpawnDark ? 1 : 0;
            game.SpawnEmpowered(type, tier, GameManager.SquareToWorld(file + rank));
        }

        // ---------------------------------------------------------------- 체스메가트론 (boss test)

        /// <summary>The boss on the board, if any (the training dummies stay away while it is).</summary>
        public ChessMegatron Megatron { get; private set; }
        int megatronPattern = -1;
        /// <summary>The pattern 7 started last (shown in the key list).</summary>
        public string MegatronPatternName => megatronPattern < 0 ? "-" : ChessMegatron.AllPatterns[megatronPattern].ToString();

        void RestoreBossCounterDefaults()
        {
            game.Player.BossRangedCounterVariant = 1;
            game.Player.BossCloseCounterVariant = 2;
        }

        /// <summary>6: clears the board (dummies too) and drops the colossus on e6, facing the King.</summary>
        void SpawnMegatron()
        {
            game.ClearEnemies();
            RestoreBossCounterDefaults();
            for (int i = 0; i < dummies.Length; i++) dummies[i] = null;
            Megatron = game.SpawnCustom<ChessMegatron>(PieceType.Pawn, GameManager.SquareToWorld("e6"));
            megatronPattern = -1;
        }

        /// <summary>7: makes the boss use its next pattern now (cycling through all of them).</summary>
        void NextMegatronPattern()
        {
            if (Megatron == null) return;
            megatronPattern = (megatronPattern + 1) % ChessMegatron.AllPatterns.Length;
            Megatron.DebugPattern(ChessMegatron.AllPatterns[megatronPattern]);
        }

        /// <summary>F1–F4: ranged; F5–F8: close. Repeat a perfect dodge against a stationary boss.</summary>
        void PreviewBossCounter(int variant, bool close)
        {
            if (bossCounterPreview != null) StopCoroutine(bossCounterPreview);
            if (close) BossClosePreviewIndex = variant;
            else BossRangedPreviewIndex = variant;
            bossCounterPreview = StartCoroutine(PreviewBossCounterRoutine(variant, close));
        }

        IEnumerator PreviewBossCounterRoutine(int variant, bool close)
        {
            SpawnMegatron();
            var boss = Megatron;
            boss.DebugHold = true;
            var player = game.Player;
            if (close) player.BossCloseCounterVariant = variant;
            else player.BossRangedCounterVariant = variant;
            Vector3 front = boss.transform.forward;
            front.y = 0f;
            front.Normalize();
            // Ranged: well past the close range (130% of the attack reach from the boss's edge).
            player.ResetForWave(boss.FlatPos + front * (boss.Radius + (close ? 0.75f : 6.5f)), 0f);
            game.Rig.Snap();
            for (int frame = 0; frame < 180 && boss != null && !boss.CanBeGrabbed; frame++) yield return null;
            if (boss != null && boss.CanBeGrabbed)
            {
                player.DebugPerfectDodge(boss);
                player.Press(PlayerController.Buffered.Light);
            }
            bossCounterPreview = null;
        }

        /// <summary>E: the pieces spawned with 1–5 are Dark pieces.</summary>
        public bool SpawnDark { get; private set; }

        /// <summary>Removes every hostile piece but keeps the training dummies.</summary>
        void ClearPieces()
        {
            foreach (var e in game.Enemies.ToArray())
                if (e != null && !(e is TrainingDummy)) Destroy(e.gameObject);
        }

        void SpawnDummy(int slot)
        {
            dummies[slot] = game.SpawnCustom<TrainingDummy>(PieceType.Pawn, dummyLayout[slot]);
            respawnTimers[slot] = 0f;
        }

        void Update()
        {
            if (IsTutorial || automated || game == null) return;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.bKey.wasPressedThisFrame) ToggleAreaMenu();
                if (AreaMenuOpen)
                {
                    // The menu takes the number keys: 1–5 travel.
                    for (int i = 0; i < AreaNames.Length; i++)
                        if (kb[DigitKeys[i]].wasPressedThisFrame) { GoTo((Area)i); break; }
                }
                else
                    AreaKeys(kb);

                bool confirm = false;
                if (kb.cKey.wasPressedThisFrame) { ResetLab(); confirm = true; }
                if (kb.hKey.wasPressedThisFrame) { game.HitStopEnabled = !game.HitStopEnabled; confirm = true; }
                if (kb.gKey.wasPressedThisFrame) { game.Player.GodMode = Invincible = !Invincible; confirm = true; }
                if (kb.iKey.wasPressedThisFrame) { game.Player.InfiniteStamina = InfiniteStamina = !InfiniteStamina; confirm = true; }
                if (kb.vKey.wasPressedThisFrame) ToggleSlotView();
                if (confirm) Sfx.Play("UI_Confirm");
            }

            // Kept topped up — except while testing items (low-health items like Martyr's Crown need the King hurt).
            if (game.Player.Items.Count == 0 && game.Player.Health < game.Player.MaxHealth * 0.3f) game.Player.RestoreHealthAndFlasks();

            if (Current == Area.Items) UpdateDamageMeter();
            if (Megatron != null && Megatron.IsDead) Megatron = null;
            for (int i = 0; i < dummies.Length; i++)
            {
                if (dummies[i] != null && !dummies[i].IsDead) continue;
                respawnTimers[i] += Time.deltaTime;
                if (respawnTimers[i] > 2.5f) SpawnDummy(i);
            }
        }

        /// <summary>The keys of the area the King is in.</summary>
        void AreaKeys(Keyboard kb)
        {
            switch (Current)
            {
                case Area.Sparring:
                    for (int i = 0; i < SpawnKeys.Length; i++)
                        if (kb[DigitKeys[i]].wasPressedThisFrame) SpawnPiece(SpawnKeys[i]);
                    if (kb.xKey.wasPressedThisFrame) { ClearPieces(); Sfx.Play("UI_Confirm"); }
                    if (kb.eKey.wasPressedThisFrame) { SpawnDark = !SpawnDark; Sfx.Play("UI_Confirm"); }
                    break;
                case Area.Boss:
                    if (kb.digit6Key.wasPressedThisFrame) SpawnMegatron();
                    if (kb.digit7Key.wasPressedThisFrame) NextMegatronPattern();
                    if (kb.digit8Key.wasPressedThisFrame && Megatron != null) Megatron.DebugPhase2();
                    for (int i = 0; i < BossCounterKeys.Length; i++)
                        if (kb[BossCounterKeys[i]].wasPressedThisFrame) PreviewBossCounter(i % 4, i >= 4);
                    break;
                case Area.Items:
                    if (kb.tKey.wasPressedThisFrame) ToggleItemPanel();
                    if (ItemPanelOpen) break;
                    for (int i = 0; i < SpawnKeys.Length; i++)
                        if (kb[DigitKeys[i]].wasPressedThisFrame) SpawnPiece(SpawnKeys[i]);
                    if (kb.xKey.wasPressedThisFrame) { ClearPieces(); Sfx.Play("UI_Confirm"); }
                    if (kb.f5Key.wasPressedThisFrame) ApplyPreset(0);
                    if (kb.f6Key.wasPressedThisFrame) ApplyPreset(1);
                    if (kb.f7Key.wasPressedThisFrame) ApplyPreset(2);
                    if (kb.f8Key.wasPressedThisFrame) CyclePresetMinute();
                    if (kb.rKey.wasPressedThisFrame) { ResetDamageMeter(); Sfx.Play("UI_Confirm"); }
                    break;
                case Area.Motion:
                    for (int i = 0; i < MotionTrials.Length; i++)
                        if (kb[DigitKeys[i]].wasPressedThisFrame) SelectMotion(i);
                    break;
            }
        }

        // ---------------------------------------------------------------- automated capture

        /// <summary>
        /// Automated perfect dodge → Royal Throw: a rook attacks, the King rolls just before it connects,
        /// then counters. Captures a 5×2 sheet (slow-mo, grab, swing, release, flight) and logs the outcome.
        /// </summary>
        IEnumerator JustDodgeScenario(string dir, StringBuilder stats)
        {
            var player = game.Player;
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = true;
            SelectStyle(AttackStyles.DefaultIndex);
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            var attacker = game.SpawnEnemy(PieceType.Rook, PlayerStart + new Vector3(0f, 0f, 2.0f));
            game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + new Vector3(-2.2f, 0f, -0.6f));
            game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + new Vector3(2.2f, 0f, -0.6f));
            int justBefore = player.JustDodgeCount, throwsBefore = player.ThrowCount, hitsBefore = game.DamageEvents;

            // Roll ~0.12s before the attack would connect.
            var rookLine = new StringBuilder();
            for (int f = 0; f < 600 && attacker != null && attacker.TimeToImpact > 0.12f; f++)
            {
                if (f % 6 == 0) rookLine.Append(attacker.StateCode);
                yield return null;
            }
            player.Press(PlayerController.Buffered.Dodge);
            for (int f = 0; f < 60 && !player.CounterReady; f++) yield return null;
            bool perfect = player.CounterReady;

            const int cols = 5, rows = 2;
            Texture2D sheet = null;
            int tileW = 0, tileH = 0, shot = 0;
            // Frames to wait (at the fixed 60 fps capture step) before each capture.
            int[] waits = { 0, 12, 0, 8, 10, 10, 8, 6, 14, 24 };
            for (int i = 0; i < waits.Length; i++)
            {
                for (int f = 0; f < waits[i]; f++) yield return null;
                if (i == 2) { player.Press(PlayerController.Buffered.Light); yield return null; yield return null; }
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (sheet == null)
                {
                    tileW = tex.width;
                    tileH = tex.height;
                    sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                }
                int c = shot % cols, r = shot / cols;
                if (tex.width == tileW && tex.height == tileH)
                    sheet.SetPixels32(c * tileW, (rows - 1 - r) * tileH, tileW, tileH, tex.GetPixels32());
                Destroy(tex);
                shot++;
            }

            stats.AppendLine($"JustDodge\tperfect={perfect}\tjust_count={player.JustDodgeCount - justBefore}\t" +
                             $"throws={player.ThrowCount - throwsBefore}\tdamage_events={game.DamageEvents - hitsBefore}\t" +
                             $"rook_dead={(attacker == null || attacker.IsDead)}\trook={rookLine}");
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "7_Perfect_Dodge_Royal_Throw.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
        }

        /// <summary>
        /// Perfect dodge against the queen, then the counter: a short leap and one blow (no throw), the King invincible
        /// throughout. Logs the counter's length, whether he stayed invincible, and the queen's lost health.
        /// </summary>
        IEnumerator QueenCounterScenario(string dir, StringBuilder stats)
        {
            var player = game.Player;
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            var queen = game.SpawnEnemy(PieceType.Queen, PlayerStart + new Vector3(0f, 0f, 2.6f));
            for (int f = 0; f < 60; f++) yield return null;   // dropped in
            int throwsBefore = player.ThrowCount;
            player.GodMode = true;   // missed attempts don't end the test
            bool perfect = false;
            var tries = new StringBuilder();
            float[] leads = { 0.12f, 0.08f, 0.16f, 0.05f, 0.2f };
            for (int k = 0; k < leads.Length && !perfect; k++)
            {
                for (int f = 0; f < 900 && queen != null && queen.TimeToImpact > leads[k]; f++) yield return null;
                tries.Append($"{queen.AttackLabel}@{queen.TimeToImpact:0.00} ");
                player.Press(PlayerController.Buffered.Dodge);
                for (int f = 0; f < 50 && !player.CounterReady; f++) yield return null;
                perfect = player.CounterReady;
                if (!perfect) for (int f = 0; f < 40 && queen.IsAttacking; f++) yield return null;   // let that attack finish
            }
            player.GodMode = Invincible;
            float hpBefore = queen.Health;
            player.Press(PlayerController.Buffered.Light);
            int counterFrames = 0, vulnerableFrames = 0;
            var sheet = new List<Texture2D>();
            for (int f = 0; f < 90; f++)
            {
                yield return null;
                if (player.IsCountering) { counterFrames++; if (!player.IsInvulnerable) vulnerableFrames++; }
                if (f % 6 == 3 && sheet.Count < 5)
                {
                    yield return new WaitForEndOfFrame();
                    sheet.Add(ScreenCapture.CaptureScreenshotAsTexture());
                }
            }
            if (sheet.Count > 0)
            {
                int w = sheet[0].width, h = sheet[0].height;
                var strip = new Texture2D(w * sheet.Count, h, TextureFormat.RGB24, false);
                for (int i = 0; i < sheet.Count; i++)
                {
                    if (sheet[i].width == w && sheet[i].height == h) strip.SetPixels32(i * w, 0, w, h, sheet[i].GetPixels32());
                    Destroy(sheet[i]);
                }
                strip.Apply();
                File.WriteAllBytes(Path.Combine(dir, "7b_Queen_Leap_Counter.png"), strip.EncodeToPNG());
                Destroy(strip);
            }
            stats.AppendLine($"QueenCounter\ttries={tries}\tperfect={perfect}\tcounter_time={counterFrames / 60f:0.00}s\tunprotected_frames={vulnerableFrames}(should be 0)\t" +
                             $"queen_damage={hpBefore - queen.Health:0}\tthrows={player.ThrowCount - throwsBefore}(should be 0)");
            game.ClearEnemies();
        }

        /// <summary>All piece models side by side, turned toward the King: front, side and close-up views.</summary>
        IEnumerator PieceLineup(string dir)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(new Vector3(0f, 0f, -4f), 0f);
            var types = new[] { PieceType.Pawn, PieceType.Knight, PieceType.Bishop, PieceType.Rook, PieceType.Queen };
            for (int i = 0; i < types.Length; i++)
                game.SpawnCustom<TrainingDummy>(types[i], new Vector3((i - 2) * 1.8f, 0f, 0f));
            for (int f = 0; f < 150; f++) yield return null;  // land + turn toward the King

            var views = new[]
            {
                (new Vector3(0f, 2.2f, -8.5f), new Vector3(0f, 1.1f, 0f)),   // front (from behind the King)
                (new Vector3(9f, 1.8f, 0.5f), new Vector3(0f, 1.0f, 0f)),     // side
                (new Vector3(-1.5f, 1.8f, -3.2f), new Vector3(-0.9f, 1.2f, 0f)), // close-up pawn / knight
            };
            Texture2D sheet = null;
            int tileW = 0, tileH = 0;
            for (int v = 0; v < views.Length; v++)
            {
                game.Rig.OverridePosition = views[v].Item1;
                game.Rig.OverrideLookAt = views[v].Item2;
                yield return null;
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (sheet == null)
                {
                    tileW = tex.width;
                    tileH = tex.height;
                    sheet = new Texture2D(tileW * views.Length, tileH, TextureFormat.RGB24, false);
                }
                if (tex.width == tileW && tex.height == tileH) sheet.SetPixels32(v * tileW, 0, tileW, tileH, tex.GetPixels32());
                Destroy(tex);
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(dir, "8_Piece_Models.png"), sheet.EncodeToPNG());
            Destroy(sheet);
        }

        /// <summary>
        /// Stagger system check: hold light attack on a real pawn and log its state every 6 frames
        /// (m move, w/a attack, r recover, s flinch, U airborne, g get-up, x dead; uppercase-V marks Vulnerable).
        /// Captures a 5×2 sheet of the sequence.
        /// </summary>
        /// <summary>
        /// Break a rook's guard, wait until it recovers, then try to break it again at once (should hold for the
        /// immunity window) and once more after it (should break).
        /// </summary>
        IEnumerator StaggerImmunityScenario(StringBuilder stats)
        {
            game.ClearEnemies();
            game.Player.ResetForWave(PlayerStart, 0f);
            var rook = game.SpawnEnemy(PieceType.Rook, PlayerStart + new Vector3(0f, 0f, 6f));
            for (int f = 0; f < 50; f++) yield return null;
            game.Player.GodMode = true;
            rook.AddStagger(9999f, game.Player.transform.position);
            bool broke = rook.IsVulnerable;
            float t0 = Time.time;
            while (rook.IsVulnerable && Time.time - t0 < 10f) yield return null;
            float dazed = Time.time - t0;
            rook.AddStagger(9999f, game.Player.transform.position);
            bool rebrokeAtOnce = rook.IsVulnerable;
            for (float t = 0f; t < 3.2f; t += Time.deltaTime) yield return null;
            rook.AddStagger(9999f, game.Player.transform.position);
            bool brokeAfter = rook.IsVulnerable;
            stats.Append($"StaggerImmunity\tbroke={broke}\tdazed={dazed:0.0}s\trebroke_at_once={rebrokeAtOnce}(should be False)\tbroke_after_3s={brokeAfter}\n");
            game.Player.GodMode = Invincible;
            game.ClearEnemies();
        }

        IEnumerator StaggerScenario(string dir, StringBuilder stats)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(PlayerStart, 0f);
            var pawn = game.SpawnEnemy(PieceType.Pawn, PlayerStart + new Vector3(0f, 0f, 1.8f));
            game.Rig.OverridePosition = PlayerStart + new Vector3(4.5f, 2.6f, 1.2f);
            game.Rig.OverrideLookAt = PlayerStart + new Vector3(0f, 1.2f, 2.2f);
            for (int f = 0; f < 50; f++) yield return null;
            player.LockOn(pawn);

            var timeline = new StringBuilder();
            const int cols = 5, rows = 2, frames = 300;
            Texture2D sheet = null;
            int tileW = 0, tileH = 0, shot = 0;
            float startHp = pawn.Health;
            int launches = 0, airFrames = 0;
            float maxAir = 0f;
            bool wasAir = false;
            for (int f = 0; f < frames && pawn != null; f++)
            {
                player.Press(PlayerController.Buffered.Light);  // like holding LMB
                yield return null;
                if (pawn == null) break;
                if (pawn.IsAirborne && !wasAir) launches++;
                wasAir = pawn.IsAirborne;
                if (pawn.IsAirborne) airFrames++;
                maxAir = Mathf.Max(maxAir, pawn.AirHeight);
                if (f % 6 == 0) timeline.Append(pawn.IsAirborne ? 'U' : pawn.IsVulnerable ? 'V' : pawn.StateCode);
                if (f % 30 == 15 && shot < cols * rows)
                {
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (sheet == null)
                    {
                        tileW = tex.width;
                        tileH = tex.height;
                        sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                    }
                    int c = shot % cols, r = shot / cols;
                    if (tex.width == tileW && tex.height == tileH)
                        sheet.SetPixels32(c * tileW, (rows - 1 - r) * tileH, tileW, tileH, tex.GetPixels32());
                    Destroy(tex);
                    shot++;
                }
                if (pawn.IsDead) break;
            }

            stats.AppendLine($"Stagger\tpawn_hp={startHp:0}\tlaunches={launches}\tair_time={airFrames / 60f:0.00}s\tmax_height={maxAir:0.00}\tdead={(pawn == null || pawn.IsDead)}\ttimeline={timeline}");
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "9_Stagger_System.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
        }

        /// <summary>
        /// Auto-dodge: a bishop / rook dashes at the King and he rolls with NO direction input — the roll should be
        /// perpendicular to the dash and take no damage. Auto-target: with no lock-on, a light attack should turn to
        /// a dummy at the King's side, but ignore one directly behind him.
        /// </summary>
        IEnumerator AutoAssistScenario(string dir, StringBuilder stats)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            var player = game.Player;
            Texture2D sheet = null;
            int tileW = 0, tileH = 0, shot = 0;
            const int cols = 5, rows = 2;

            var cases = new[]
            {
                (PieceType.Bishop, new Vector3(-4.2f, 0f, 4.2f)),
                (PieceType.Rook, new Vector3(0f, 0f, 6.5f)),
            };
            for (int c = 0; c < cases.Length; c++)
            {
                game.ClearEnemies();
                player.ResetForWave(PlayerStart, 0f);
                player.GodMode = false;
                var enemy = game.SpawnEnemy(cases[c].Item1, PlayerStart + cases[c].Item2);
                game.Rig.OverridePosition = PlayerStart + new Vector3(7f, 6f, -3f);
                game.Rig.OverrideLookAt = PlayerStart + new Vector3(0f, 0.5f, 1.5f);

                bool dashing = false;
                for (int f = 0; f < 900 && enemy != null; f++)
                {
                    yield return null;
                    if (enemy.TryGetThreat(player.FlatPos, player.Radius, out _, out var line, out var tti) && line && tti < 0.3f)
                    {
                        dashing = true;
                        break;
                    }
                }
                float hpBefore = player.Health;
                Vector3 atkDir = enemy != null ? enemy.AttackDirection : Vector3.zero;
                player.Press(PlayerController.Buffered.Dodge);  // no movement input
                for (int i = 0; i < cols; i++)
                {
                    for (int f = 0; f < 7; f++) yield return null;
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (sheet == null)
                    {
                        tileW = tex.width;
                        tileH = tex.height;
                        sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                    }
                    if (tex.width == tileW && tex.height == tileH)
                        sheet.SetPixels32(i * tileW, (rows - 1 - c) * tileH, tileW, tileH, tex.GetPixels32());
                    Destroy(tex);
                    shot++;
                }
                for (int f = 0; f < 40; f++) yield return null;
                float angle = Vector3.Angle(atkDir, player.LastDodgeDirection);
                stats.AppendLine($"AutoDodge\t{cases[c].Item1}\tdashing={dashing}\troll_vs_attack_angle={angle:0}\tdamage_taken={hpBefore - player.Health:0}");
            }
            player.GodMode = true;

            // Auto-aim. King at PlayerStart facing +Z, no lock-on, no input.
            // 1) Cluster of three to the front-right vs. one closer piece to the left: should face the cluster.
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            var cluster = new[] { 50f, 72f, 94f };
            foreach (var a in cluster)
                game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 2.2f);
            game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + Quaternion.Euler(0f, -70f, 0f) * Vector3.forward * 1.7f);
            for (int f = 0; f < 50; f++) yield return null;
            int before = game.DamageEvents;
            player.Press(PlayerController.Buffered.Light);
            for (int f = 0; f < 8; f++) yield return null;
            float facing = Vector3.SignedAngle(Vector3.forward, player.transform.forward, Vector3.up);
            for (int f = 0; f < 32; f++) yield return null;
            int clusterHits = game.DamageEvents - before;

            // 2) A single close piece directly behind: close enemies are always faced.
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            var behind = game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + new Vector3(0f, 0f, -2.2f));
            for (int f = 0; f < 50; f++) yield return null;
            player.Press(PlayerController.Buffered.Light);
            for (int f = 0; f < 8; f++) yield return null;
            float behindAngle = Vector3.Angle(player.transform.forward, behind.FlatPos - player.FlatPos);

            // 3) A far piece (6 units, to the side): no assist.
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            var far = game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + new Vector3(6f, 0f, 0f));
            for (int f = 0; f < 50; f++) yield return null;
            player.Press(PlayerController.Buffered.Light);
            for (int f = 0; f < 8; f++) yield return null;
            float farAngle = Vector3.Angle(player.transform.forward, far.FlatPos - player.FlatPos);

            // 4) Input wins: a close piece behind, but the player steers right — the attack goes right.
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + new Vector3(0f, 0f, -2.2f));
            for (int f = 0; f < 50; f++) yield return null;
            player.DebugMove = Vector3.right;
            player.Press(PlayerController.Buffered.Light);
            for (int f = 0; f < 8; f++) yield return null;
            float inputAngle = Vector3.Angle(player.transform.forward, Vector3.right);
            player.DebugMove = Vector3.zero;
            stats.AppendLine($"AutoAim\tcluster_facing={facing:0}deg(cluster 50-94, lone -70)\tcluster_hits={clusterHits}" +
                             $"\tbehind_facing_err={behindAngle:0}\tfar_facing_err={farAngle:0}(should stay ~90)\tinput_facing_err={inputAngle:0}");

            // Dodge cancel: during a light wind-up, and right after the heavy's first hit (the rush, released at the minimum
            // charge: its lane ends when the cut lands, and the roll waits for the cut's dodge cancel point).
            game.ClearEnemies();
            player.ResetForWave(PlayerStart, 0f);
            for (int f = 0; f < 10; f++) yield return null;
            player.Press(PlayerController.Buffered.Light);
            for (int f = 0; f < 4; f++) yield return null;
            player.Press(PlayerController.Buffered.Dodge);
            for (int f = 0; f < 2; f++) yield return null;
            bool cancelWindup = player.IsDodging;
            for (int f = 0; f < 60; f++) yield return null;
            player.Press(PlayerController.Buffered.Heavy);
            for (int f = 0; f < 120 && player.CurrentAttack == null; f++) yield return null;
            var heavy = player.CurrentAttack;
            while (player.CurrentAttack == heavy && player.StateTime < heavy.hits[0].end + 0.03f) yield return null;
            float pressedAt = player.StateTime;
            player.Press(PlayerController.Buffered.Dodge);
            for (int f = 0; f < 2; f++) yield return null;
            stats.AppendLine($"DodgeCancel\tduring_light_windup={cancelWindup}\tafter_heavy_hit={player.IsDodging}" +
                             $"\tat={pressedAt:0.00}s_vs_old_cancel={heavy.cancelAt:0.00}s");

            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "10_Auto_Dodge.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
        }

        /// <summary>Death crumble: a pawn, rook and queen are captured at once; 5×2 frames over ~3s.</summary>
        IEnumerator CrumbleScenario(string dir)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(new Vector3(0f, 0f, -5f), 0f);
            var victims = new[]
            {
                game.SpawnEnemy(PieceType.Pawn, new Vector3(-2.2f, 0f, 0f)),
                game.SpawnEnemy(PieceType.Rook, new Vector3(0f, 0f, 0f)),
                game.SpawnEnemy(PieceType.Queen, new Vector3(2.6f, 0f, 0f)),
            };
            game.Rig.OverridePosition = new Vector3(0.5f, 2.6f, -6.5f);
            game.Rig.OverrideLookAt = new Vector3(0.2f, 1.1f, 0f);
            for (int f = 0; f < 60; f++)
            {
                yield return null;
                if (f == 40)
                {
                    // Spawn landing: the dark ripple under each piece.
                    yield return new WaitForEndOfFrame();
                    var spawnTex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(dir, "13_Spawn_Wave.png"), spawnTex.EncodeToPNG());
                    Destroy(spawnTex);
                }
            }
            foreach (var v in victims) v.TakeHit(99999f, 0f, player.transform.position);

            const int cols = 5, rows = 2;
            int[] waits = { 4, 6, 8, 10, 14, 18, 24, 30, 36, 40 };
            Texture2D sheet = null;
            int tileW = 0, tileH = 0;
            for (int i = 0; i < waits.Length; i++)
            {
                for (int f = 0; f < waits[i]; f++) yield return null;
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (sheet == null)
                {
                    tileW = tex.width;
                    tileH = tex.height;
                    sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                }
                if (tex.width == tileW && tex.height == tileH)
                    sheet.SetPixels32((i % cols) * tileW, (rows - 1 - i / cols) * tileH, tileW, tileH, tex.GetPixels32());
                Destroy(tex);
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(dir, "11_Death_Crumble.png"), sheet.EncodeToPNG());
            Destroy(sheet);
        }

        /// <summary>Mid-range opener: a dummy 5 units ahead; holding light should dash in, then run hits 1-4.</summary>
        IEnumerator GapCloserScenario(string dir, StringBuilder stats)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(PlayerStart, 0f);
            game.SpawnCustom<TrainingDummy>(PieceType.Pawn, PlayerStart + new Vector3(0f, 0f, 5f));
            game.Rig.OverridePosition = PlayerStart + new Vector3(5.5f, 3.2f, 1.5f);
            game.Rig.OverrideLookAt = PlayerStart + new Vector3(0f, 0.8f, 3f);
            for (int f = 0; f < 50; f++) yield return null;

            var seq = new StringBuilder();
            AttackDef last = null;
            int before = game.DamageEvents;
            const int cols = 5, rows = 2;
            Texture2D sheet = null;
            int tileW = 0, tileH = 0, shot = 0;
            for (int f = 0; f < 200; f++)
            {
                player.Press(PlayerController.Buffered.Light);  // like holding LMB
                yield return null;
                var cur = player.CurrentAttack;
                if (cur != null && cur != last) { seq.Append(seq.Length > 0 ? " > " : "").Append(cur.name); last = cur; }
                if (f % 18 == 4 && shot < cols * rows)
                {
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (sheet == null)
                    {
                        tileW = tex.width;
                        tileH = tex.height;
                        sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                    }
                    if (tex.width == tileW && tex.height == tileH)
                        sheet.SetPixels32((shot % cols) * tileW, (rows - 1 - shot / cols) * tileH, tileW, tileH, tex.GetPixels32());
                    Destroy(tex);
                    shot++;
                }
            }
            stats.AppendLine($"GapCloser	sequence={seq}	hits={game.DamageEvents - before}");
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "12_Gap_Closer.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
        }

        static string GetArg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        /// <summary>
        /// Board slots: the final round's army against a still King (invincible, on e4, moving to c3 halfway).
        /// Logs every attack with the square it started from relative to the King's square, checks it against the
        /// piece's move pattern, and captures a top-down 5×2 sheet with the slot view on.
        /// </summary>
        IEnumerator SlotScenario(string dir, StringBuilder stats, bool detour = true)
        {
            EnemyBase.DetourAroundKing = detour;
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(GameManager.SquareToWorld("e4"), 0f);
            player.GodMode = true;
            (PieceType, string)[] army =
            {
                (PieceType.Pawn, "b7"), (PieceType.Pawn, "c7"), (PieceType.Pawn, "d7"), (PieceType.Pawn, "e7"),
                (PieceType.Pawn, "f7"), (PieceType.Pawn, "g7"), (PieceType.Knight, "b8"), (PieceType.Queen, "d8"),
                (PieceType.Bishop, "f8"), (PieceType.Rook, "h8"),
            };
            foreach (var (type, sq) in army) game.SpawnEnemy(type, GameManager.SquareToWorld(sq));
            var view = gameObject.AddComponent<SlotDebugView>();
            game.Rig.OverridePosition = new Vector3(0f, 15.5f, -8.5f);
            game.Rig.OverrideLookAt = new Vector3(0f, 0f, -0.5f);

            var attacking = new Dictionary<EnemyBase, bool>();
            var byType = new Dictionary<PieceType, (int ok, int bad)>();
            var bad = new StringBuilder();
            int maxWaiting = 0;
            int pawnThroughKing = 0;   // frames a walking pawn is right on top of the King (should stay ~0)
            var pawnDist = new Dictionary<EnemyBase, float>();
            const int cols = 5, rows = 2, frames = 900;
            Texture2D sheet = null;
            int tileW = 0, tileH = 0, shot = 0;
            for (int f = 0; f < frames; f++)
            {
                if (f == frames / 2) player.ResetForWave(GameManager.SquareToWorld("c3"), 0f);
                yield return null;

                int waiting = 0;
                foreach (var e in game.Enemies)
                {
                    if (e == null || e.IsDead) continue;
                    if (!e.HoldsAttackSlot && BoardSlots.TryGet(e, out _)) waiting++;
                    if (e.Type == PieceType.Pawn && e.StateCode == 'm')
                    {
                        // Walking INTO the King (closer than 1.2 m and getting closer) — leaving after a thrust doesn't count.
                        float dk = (e.FlatPos - player.FlatPos).magnitude;
                        if (pawnDist.TryGetValue(e, out float prev) && dk < 1.2f && dk < prev - 0.001f) pawnThroughKing++;
                        pawnDist[e] = dk;
                    }
                    bool now = e.IsAttacking;
                    attacking.TryGetValue(e, out bool was);
                    attacking[e] = now;
                    if (!now || was || e.WindupProgress > 0.2f || (f >= frames / 2 && f < frames / 2 + 3)) continue;   // skip the teleport frames
                    var off = BoardSlots.ToSquare(e.FlatPos) - BoardSlots.KingSquare;
                    bool ok = FitsPattern(e.Type, off);
                    byType.TryGetValue(e.Type, out var c);
                    byType[e.Type] = ok ? (c.ok + 1, c.bad) : (c.ok, c.bad + 1);
                    if (!ok) bad.Append($" {e.Type}{off}");
                }
                maxWaiting = Mathf.Max(maxWaiting, waiting);

                if (f % 90 == 45 && shot < cols * rows)
                {
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (sheet == null)
                    {
                        tileW = tex.width;
                        tileH = tex.height;
                        sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                    }
                    int c = shot % cols, r = shot / cols;
                    if (tex.width == tileW && tex.height == tileH)
                        sheet.SetPixels32(c * tileW, (rows - 1 - r) * tileH, tileW, tileH, tex.GetPixels32());
                    Destroy(tex);
                    shot++;
                }
            }

            EnemyBase.DetourAroundKing = true;
            var line = new StringBuilder(detour ? "Slots" : "SlotsNoDetour");
            foreach (var kv in byType) line.Append($"\t{kv.Key}={kv.Value.ok}ok/{kv.Value.bad}bad");
            line.Append($"\tmax_waiting={maxWaiting}\tpawn_through_king={pawnThroughKing}\toff_pattern:{(bad.Length > 0 ? bad.ToString() : " none")}");
            stats.AppendLine(line.ToString());
            Destroy(view);
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "14_Board_Slots.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
        }

        /// <summary>Does an attack starting <paramref name="o"/> squares from the King follow the piece's move?</summary>
        static bool FitsPattern(PieceType type, Vector2Int o)
        {
            int ax = Mathf.Abs(o.x), ay = Mathf.Abs(o.y), m = Mathf.Max(ax, ay);
            bool line = ax == 0 || ay == 0 || ax == ay;
            switch (type)
            {
                case PieceType.Pawn: return true;                                                 // pawns are outside the slot system
                case PieceType.Knight: return (ax == 1 && ay == 2) || (ax == 2 && ay == 1);
                case PieceType.Bishop: return ax == ay && m >= 2;
                case PieceType.Rook: return ((ax == 0 || ay == 0) && m >= 2) || m <= 1;               // ram from anywhere on the line, or slam when crowded
                default: return true;                                                            // queen: lines, slam, or a leap from anywhere
            }
        }

        /// <summary>
        /// The King at low health (red vignette closing in), then killed by a blow from the front: he shatters into
        /// physics rubble with white insides. 5 frames.
        /// </summary>
        IEnumerator KingFallScenario(string dir)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = true;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(PlayerStart, 0f);
            player.GodMode = false;
            game.Rig.OverridePosition = PlayerStart + new Vector3(3.6f, 2.4f, 3.2f);
            game.Rig.OverrideLookAt = PlayerStart + new Vector3(0f, 0.9f, -0.6f);
            for (int f = 0; f < 20; f++) yield return null;
            player.TakeHit(80f, 0f, player.transform.position + Vector3.forward);
            Texture2D sheet = null;
            int tileW = 0, tileH = 0;
            int[] waits = { 70, 70, 12, 14, 30 };
            for (int i = 0; i < waits.Length; i++)
            {
                if (i == 2) player.TakeHit(999f, 0f, player.transform.position + Vector3.forward * 1.5f);
                for (int f = 0; f < waits[i]; f++) yield return null;
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (sheet == null)
                {
                    tileW = tex.width;
                    tileH = tex.height;
                    sheet = new Texture2D(tileW * waits.Length, tileH, TextureFormat.RGB24, false);
                }
                if (tex.width == tileW && tex.height == tileH) sheet.SetPixels32(i * tileW, 0, tileW, tileH, tex.GetPixels32());
                Destroy(tex);
            }
            player.GodMode = true;
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "15_King_Fall.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
            for (int f = 0; f < 120; f++) yield return null;   // revive (practice mode) before the next scenario
        }

        /// <summary>The King drinking a flask: healing aura through the drink (0.15–1.0 s) and fading out after.</summary>
        IEnumerator HealScenario(string dir)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = true;
            game.ClearEnemies();
            var player = game.Player;
            player.ResetForWave(PlayerStart, 0f);
            player.GodMode = false;
            // A far-off pawn keeps the round live (with no pieces left the round is over and input is ignored).
            game.SpawnEnemy(PieceType.Pawn, GameManager.SquareToWorld("h8"));
            game.Rig.OverridePosition = PlayerStart + new Vector3(3.4f, 2.6f, 3.4f);
            game.Rig.OverrideLookAt = PlayerStart + new Vector3(0f, 0.8f, 0f);
            for (int f = 0; f < 20; f++) yield return null;
            player.TakeHit(40f, 0f, player.transform.position + Vector3.forward);
            player.GodMode = true;
            for (int f = 0; f < 90; f++) yield return null;
            player.Press(PlayerController.Buffered.Heal);
            Texture2D sheet = null;
            int tileW = 0, tileH = 0;
            float[] at = { 0.15f, 0.45f, 0.7f, 1.0f, 1.6f };
            float t0 = Time.time;
            for (int i = 0; i < at.Length; i++)
            {
                while (Time.time - t0 < at[i]) yield return null;
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (sheet == null)
                {
                    tileW = tex.width;
                    tileH = tex.height;
                    sheet = new Texture2D(tileW * at.Length, tileH, TextureFormat.RGB24, false);
                }
                if (tex.width == tileW && tex.height == tileH) sheet.SetPixels32(i * tileW, 0, tileW, tileH, tex.GetPixels32());
                Destroy(tex);
            }
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "17_King_Heal.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
            game.ClearEnemies();
        }

        /// <summary>
        /// Attack warnings, one piece at a time against the King on e4 (pawn d5, knight f6, bishop g6, rook e7,
        /// queen b4): top row mid wind-up (lit squares filling in, arrow / L route / ghost), bottom row the final blink.
        /// </summary>
        IEnumerator TelegraphScenario(string dir)
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            var player = game.Player;
            (PieceType type, string square)[] cases =
            {
                (PieceType.Pawn, "d5"), (PieceType.Knight, "f6"), (PieceType.Bishop, "g6"), (PieceType.Rook, "e7"), (PieceType.Queen, "b4"),
            };
            game.Rig.OverridePosition = GameManager.SquareToWorld("e4") + new Vector3(2.5f, 11f, -9.5f);
            game.Rig.OverrideLookAt = GameManager.SquareToWorld("e4") + new Vector3(-0.5f, 0f, 2.2f);
            Texture2D sheet = null;
            int tileW = 0, tileH = 0;
            for (int c = 0; c < cases.Length; c++)
            {
                game.ClearEnemies();
                player.ResetForWave(GameManager.SquareToWorld("e4"), 0f);
                player.GodMode = true;
                var e = game.SpawnEnemy(cases[c].type, GameManager.SquareToWorld(cases[c].square));
                for (int f = 0; f < 900 && e != null && !(e.IsAttacking && e.WindupProgress >= 0.6f); f++) yield return null;
                for (int row = 0; row < 2; row++)
                {
                    if (row == 1)
                        for (int f = 0; f < 120 && e != null && e.IsAttacking && e.WindupProgress < 0.92f; f++) yield return null;
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (sheet == null)
                    {
                        tileW = tex.width;
                        tileH = tex.height;
                        sheet = new Texture2D(tileW * cases.Length, tileH * 2, TextureFormat.RGB24, false);
                    }
                    if (tex.width == tileW && tex.height == tileH)
                        sheet.SetPixels32(c * tileW, (1 - row) * tileH, tileW, tileH, tex.GetPixels32());
                    Destroy(tex);
                }
            }
            game.ClearEnemies();
            if (sheet != null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, "16_Telegraphs.png"), sheet.EncodeToPNG());
                Destroy(sheet);
            }
        }

        IEnumerator AutoShot(string dir)
        {
            automated = true;
            Directory.CreateDirectory(dir);
            Time.captureDeltaTime = 1f / 60f;
            game.HitStopEnabled = false;
            game.Player.GodMode = true;
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;

            game.Rig.UseOverride = true;
            game.Rig.OverridePosition = new Vector3(4.0f, 3.6f, -7.0f);
            game.Rig.OverrideLookAt = new Vector3(0f, 0.9f, -2.2f);

            var stats = new StringBuilder();
            stats.AppendLine("style\tattack\tstartup\tactive_end\tduration\tcancel\treach\tcoverage\tdamage\tdummies_hit");

            for (int s = 0; s < AttackStyles.All.Length; s++)
            {
                SelectStyle(s);
                var style = Style;
                Texture2D sheet = null;
                int tileW = 0, tileH = 0;
                const int cols = 5;
                int lightRows = Mathf.Clamp(style.lights.Length, 2, 4);
                int rows = lightRows + 1;

                for (int row = 0; row < rows; row++)
                {
                    ResetLab();
                    for (int f = 0; f < 50; f++) yield return null;

                    var player = game.Player;
                    AttackDef target;
                    if (row == rows - 1)
                    {
                        // A charged heavy is built when it fires (here at the minimum charge: the button isn't held).
                        player.Press(PlayerController.Buffered.Heavy);
                        for (int f = 0; f < 120 && player.CurrentAttack == null; f++) yield return null;
                        target = player.CurrentAttack ?? style.heavy;
                    }
                    else
                    {
                        player.Press(PlayerController.Buffered.Light);
                        yield return null;
                        for (int chain = 0; chain < row; chain++)
                        {
                            // Chain into the next combo hit at the earliest cancel point.
                            var prev = player.CurrentAttack;
                            while (player.StateTime < prev.cancelAt) yield return null;
                            player.Press(PlayerController.Buffered.Light);
                            yield return null;
                        }
                        target = player.CurrentAttack;
                    }
                    yield return null;

                    int hitsBefore = game.DamageEvents;
                    float[] samples =
                    {
                        target.FirstHit * 0.6f, target.FirstHit, (target.FirstHit + target.LastHit) * 0.5f,
                        target.LastHit, Mathf.Min(target.duration - 0.02f, target.LastHit + 0.14f),
                    };

                    for (int c = 0; c < cols; c++)
                    {
                        while (player.CurrentAttack == target && player.StateTime < samples[c]) yield return null;
                        yield return new WaitForEndOfFrame();
                        var shot = ScreenCapture.CaptureScreenshotAsTexture();
                        if (sheet == null)
                        {
                            tileW = shot.width;
                            tileH = shot.height;
                            sheet = new Texture2D(tileW * cols, tileH * rows, TextureFormat.RGB24, false);
                        }
                        if (shot.width == tileW && shot.height == tileH)
                            sheet.SetPixels32(c * tileW, (rows - 1 - row) * tileH, tileW, tileH, shot.GetPixels32());
                        Destroy(shot);
                    }

                    while (player.CurrentAttack == target) yield return null;
                    int hits = game.DamageEvents - hitsBefore;
                    stats.AppendLine($"{style.name}\t{target.name}\t{target.FirstHit:0.00}\t{target.LastHit:0.00}\t{target.duration:0.00}\t" +
                                     $"{target.cancelAt:0.00}\t{target.Reach:0.0}\t{target.Coverage:0}\t{target.TotalDamage:0}\t{hits}");
                }

                stats.AppendLine($"{style.name}\tCOMBO_DPS\t{style.ComboDps:0.0}");
                if (sheet != null)
                {
                    sheet.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"{s + 1}_{style.name.Replace(' ', '_')}.png"), sheet.EncodeToPNG());
                    Destroy(sheet);
                }
            }

            yield return JustDodgeScenario(dir, stats);
            yield return QueenCounterScenario(dir, stats);
            yield return PieceLineup(dir);
            yield return StaggerScenario(dir, stats);
            yield return StaggerImmunityScenario(stats);
            yield return AutoAssistScenario(dir, stats);
            yield return CrumbleScenario(dir);
            yield return GapCloserScenario(dir, stats);
            yield return SlotScenario(dir, stats, false);   // A/B: pawns walking straight through the King
            yield return SlotScenario(dir, stats);
            yield return TelegraphScenario(dir);
            yield return HealScenario(dir);
            yield return KingFallScenario(dir);

            File.WriteAllText(Path.Combine(dir, "stats.tsv"), stats.ToString());
            Application.Quit();
        }
    }
}
