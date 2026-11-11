using System;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Combat balance numbers. Edit <c>Assets/Resources/Balance/combat_balance.json</c> (the balance sheet) and the game
    /// picks the new values up at the next round / practice reset (<see cref="Reload"/>). The field initializers below are
    /// only the fallback used when the file is missing or a key is left out; the JSON file is the source of truth.
    /// Design notes: Docs/ ▸ GDD "king-balance-sheet".
    /// </summary>
    public static class Balance
    {
        public const string ResourcePath = "Balance/combat_balance";

        static BalanceData data;

        /// <summary>The current numbers (loaded on first use).</summary>
        public static BalanceData D => data ??= Load();

        /// <summary>Re-reads the sheet. Called when a round starts and when the practice arena resets.</summary>
        public static void Reload() => data = Load();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => data = null;

        static BalanceData Load()
        {
            var result = new BalanceData();
            var sheet = Resources.Load<TextAsset>(ResourcePath);
            if (sheet == null)
            {
                Debug.LogWarning($"Balance sheet 'Resources/{ResourcePath}.json' not found: using built-in numbers.");
                return result;
            }
            try { JsonUtility.FromJsonOverwrite(sheet.text, result); }
            catch (Exception e) { Debug.LogError($"Balance sheet is not valid JSON ({e.Message}): using built-in numbers."); return new BalanceData(); }
            return result;
        }

        /// <summary>Gauge tuning of one common piece, from its sheet entry and the shared recovery numbers.</summary>
        public static StaggerProfile Profile(PieceBalance b)
        {
            var r = D.pieceRecovery;
            var p = StaggerProfile.Create(b.posture, b.exposedSeconds, D.stun.pieceSeconds, b.launchForce, b.flinchSeconds, r.delaySeconds, r.percentPerSecond);
            p.fastDelay = r.fastAfterSeconds;
            p.fastDecayPerSecond = b.posture * r.fastPercentPerSecond;
            p.recoveryImmunity = r.immunitySeconds;
            return p;
        }

        /// <summary>Boss posture refill speed multiplier at this health fraction (slower the lower its health).</summary>
        public static float BossRegenMultiplier(float healthFraction)
        {
            var s = D.boss;
            int n = Mathf.Min(s.regenHealthFloor.Length, s.regenMultiplier.Length);
            for (int i = 0; i < n; i++)
                if (healthFraction >= s.regenHealthFloor[i]) return s.regenMultiplier[i];
            return n > 0 ? s.regenMultiplier[n - 1] : 1f;
        }

        /// <summary>Whether the two-stage posture (exposed, then broken) is on in this game mode.</summary>
        public static bool TwoStageOn(GameManager.Mode mode)
        {
            var t = D.twoStage;
            switch (mode)
            {
                case GameManager.Mode.Game: return t.normalMode;
                case GameManager.Mode.Endless: return t.endlessMode;
                default: return t.labModes;
            }
        }
    }

    [Serializable]
    public class BalanceData
    {
        public PlayerBalance player = new PlayerBalance();
        public CounterBalance counter = new CounterBalance();
        public PieceBalance pawn = new PieceBalance { health = 250f, posture = 24f, exposedSeconds = 6f, launchForce = 7.5f, flinchSeconds = 0.4f, kingRatio = 0.8f };
        public PieceBalance knight = new PieceBalance { health = 660f, posture = 48f, exposedSeconds = 6f, launchForce = 6.5f, flinchSeconds = 0.35f, kingRatio = 1.2f };
        public PieceBalance bishop = new PieceBalance { health = 660f, posture = 48f, exposedSeconds = 6f, launchForce = 6.5f, flinchSeconds = 0.35f, kingRatio = 1.2f };
        public PieceBalance rook = new PieceBalance { health = 950f, posture = 72f, exposedSeconds = 5f, launchForce = 4.8f, flinchSeconds = 0.3f, kingRatio = 1.26f };
        public PieceRecoveryBalance pieceRecovery = new PieceRecoveryBalance();
        public StunBalance stun = new StunBalance();
        public BossBalance queen = new BossBalance { health = 1400f, posture = 120f, scale = 1.15f };
        public QueenPatternBalance queenPatterns = new QueenPatternBalance();
        public BossBalance megatron = new BossBalance { health = 6000f, posture = 240f };
        public BossSharedBalance boss = new BossSharedBalance();
        public JuggleBalance juggle = new JuggleBalance();
        /// <summary>Boss attack damage the sheet adjusts (other attacks keep their numbers in code).</summary>
        public float megatronLeapDamage = 36f;
        public TwoStageBalance twoStage = new TwoStageBalance();
        public BreakDamageBalance breakDamage = new BreakDamageBalance();
        public DamageFxBalance damageFx = new DamageFxBalance();
        public WorldBalance world = new WorldBalance();
    }

    /// <summary>
    /// The queen's patterns: damage, wind-ups and how they are picked. The two board-wide ones (the purge and the line
    /// sweep) only come once her health is down to <see cref="lateHealth"/>, at most every <see cref="lateCooldown"/>
    /// seconds, taking turns. The Dark queen runs the same patterns, strengthened (the <c>dark*</c> keys), on top of her
    /// tier's damage and tempo, plus the fork.
    /// </summary>
    [Serializable]
    public class QueenPatternBalance
    {
        /// <summary>Chasing charges: how many, the first's and the follow-ups' wind-up, how far past the King each runs,
        /// and how long she then stands still (Dark: after the closing slam).</summary>
        public int dashCount = 4;
        public float dashDamage = 18f, dashWindup = 0.7f, dashFollowWindup = 0.5f, dashOvershoot = 4f, dashRest = 3f;
        /// <summary>Rain of squares: waves, how far around the King (squares) and what share of them each wave strikes.</summary>
        public int rainWaves = 3, rainRadius = 4;
        public float rainShare = 0.6f, rainDamage = 16f, rainWindup = 1f, rainFollowWindup = 0.72f;
        /// <summary>Checkmate: the eight lines through the King's square.</summary>
        public float checkmateDamage = 22f, checkmateWindup = 1.35f;
        /// <summary>Two-step check: her eight lines end to end, then at once every other square.</summary>
        public float checkDamage = 20f, checkWindup = 1.15f, checkSecondDamage = 20f, checkSecondWindup = 0.8f;
        /// <summary>Purge: off the board, everything but <see cref="purgeSafeSquares"/> random squares.</summary>
        public int purgeSafeSquares = 2;
        public float purgeDamage = 30f, purgeWindup = 3f;
        /// <summary>Line sweep: off the board, the board's lines one after another, then its diagonals one after another.</summary>
        public float sweepDamage = 20f, sweepLeadWindup = 1.4f, sweepLineWindup = 0.4f, sweepStageGap = 0.8f;
        /// <summary>The leap back onto the King after a board-wide pattern.</summary>
        public float returnLeapDamage = 20f, returnLeapWindup = 0.75f;
        /// <summary>Health share at or below which the board-wide patterns join in, and their cooldown.</summary>
        public float lateHealth = 0.5f, lateCooldown = 18f;

        /// <summary>Dark: three-step check — her eight lines again after the rest of the board; that step may be a feint
        /// (violet warning, phantoms charge along the King's rank and file instead).</summary>
        public float darkCheckThirdWindup = 0.8f, darkCheckThirdDamage = 20f, darkCheckFeintChance = 0.3f;
        /// <summary>Dark: chasing charges, then a slam where the last one stopped (a block of
        /// <see cref="darkDashSlamRing"/> squares around her).</summary>
        public int darkDashCount = 5, darkDashSlamRing = 1;
        public float darkDashSlamWindup = 0.6f, darkDashSlamDamage = 20f;
        /// <summary>Dark: rain waves (the last one always strikes the King's square).</summary>
        public int darkRainWaves = 4;
        /// <summary>Dark: two-step purge — two neighbouring safe squares, then one of them is struck too after this wind-up.</summary>
        public float darkPurgeShiftWindup = 0.9f, darkPurgeShiftDamage = 30f;
        /// <summary>Dark: the fork — a leap onto the King's cross, then phantoms down both diagonals toward his side.</summary>
        public float darkForkLeapWindup = 0.9f, darkForkLeapDamage = 22f, darkForkWindup = 0.55f, darkForkDamage = 20f, darkForkSpeed = 22f;
    }

    [Serializable]
    public class PlayerBalance
    {
        /// <summary>Stamina refilled per second (before the item multiplier) and the pause after spending it.</summary>
        public float staminaRegen = 54f, staminaDelay = 0.5f;
        /// <summary>Combo hits 1-4: stamina cost, total damage of the hit (before attack power) and posture damage.</summary>
        public float[] lightCost = { 5f, 5f, 6f, 8f };
        public float[] lightDamage = { 14f, 14f, 18f, 20f };
        public float[] lightPosture = { 4f, 4f, 6f, 10f };
        /// <summary>
        /// Charged heavy (Royal Rush Cut): hold to charge, release to dash forward and cross-cut. Charging drains
        /// <see cref="heavyChargeDrain"/> stamina per second (the release itself is free); it fires no earlier than
        /// <see cref="heavyChargeMin"/> seconds and stops growing at <see cref="heavyChargeMax"/>. Dash distance, damage
        /// (<see cref="heavyDamage"/> → <see cref="heavyDamageMax"/>) and posture damage (<see cref="heavyPosture"/> →
        /// <see cref="heavyPostureMax"/>, a far smaller rise) grow linearly from the minimum to the full charge. Defaults: a
        /// full charge drains 80 (26.667 × 3 s), the minimum ~26.7.
        /// </summary>
        public float heavyChargeMin = 1f, heavyChargeMax = 3f, heavyChargeDrain = 26.667f;
        public float heavyDashMin = 3.5f, heavyDashMax = 8.5f;
        public float heavyDamage = 70f, heavyDamageMax = 300f, heavyPosture = 40f, heavyPostureMax = 55f;
        /// <summary>Half-width of the lane the dash cuts through (before the attack range stat).</summary>
        public float heavyPathWidth = 1.1f;
        /// <summary>Reach and width (degrees in front of the King) of the cross cut at the end of the dash (before the attack range stat).</summary>
        public float heavyRange = 3.2f, heavyArc = 150f;
        /// <summary>Seconds after a dodge during which the next light attack continues the combo it interrupted (0 = off).</summary>
        public float comboKeepSeconds = 0.5f;
    }

    [Serializable]
    public class CounterBalance
    {
        /// <summary>A boss within this fraction of the King's attack reach gets the close counter, further away the ranged one.</summary>
        public float closeRangeRatio = 1.3f;
        public BossCounterBalance bossClose = new BossCounterBalance { damage = 60f, posturePercent = 0.45f };
        public BossCounterBalance bossRanged = new BossCounterBalance { damage = 40f, posturePercent = 0.3f };
        /// <summary>Royal Throw (common pieces): the swing hits and the crash landing.</summary>
        public float throwSwingDamage = 25f, throwSwingPosture = 20f, throwLandingDamage = 80f, throwLandingPosture = 50f;
        /// <summary>Counter on an exposed boss: this damage and it breaks the boss's posture.</summary>
        public float bossVulnerableDamage = 120f;
        /// <summary>The counters strike everything in their area, not only the dodged piece: the close counter's radius and
        /// arc in front of the King (radius before the attack range stat), and the ranged wave's half-width along its path.</summary>
        public float closeAreaRadius = 3.6f, closeAreaArc = 200f, rangedHalfWidth = 1.6f;
    }

    [Serializable]
    public class BossCounterBalance
    {
        public float damage;
        /// <summary>Posture damage as a fraction of the boss's maximum posture (0.15 = 15%).</summary>
        public float posturePercent;
    }

    [Serializable]
    public class TwoStageBalance
    {
        /// <summary>Where the two-stage posture applies: the normal mode, the endless mode, the training ground.</summary>
        public bool normalMode = true, endlessMode = false, labModes = true;
        /// <summary>Damage multiplier on an exposed target, the part of its posture returned when an exposure times out
        /// (0.25 = 25%), and how far a hit pushes an exposed piece back (board units).</summary>
        public float vulnerableDamageMultiplier = 1.2f, timeoutRestorePercent = 0.25f, pushDistance = 0.35f;
        /// <summary>Seconds an exposed boss stays open to a break (the pieces' own time is <c>exposedSeconds</c>).</summary>
        public float bossVulnerableSeconds = 6f;
        /// <summary>Damage multiplier on a broken (stunned) target. 1 = none: the break damage is the stun's reward.</summary>
        public float stunnedDamageMultiplier = 1f;
        /// <summary>Posture does not refill while the target winds up or strikes.</summary>
        public bool noRegenWhileAttacking = true;
    }

    [Serializable]
    public class BreakDamageBalance
    {
        /// <summary>Damage dealt once when a posture is broken, as a fraction of the target's maximum health.</summary>
        public float piecePercent = 0.25f, bossPercent = 0.08f;
    }

    [Serializable]
    public class WorldBalance
    {
        /// <summary>Normal mode only: board square size (×2 m). Read when the scene starts (not on a round reload). The
        /// pieces' sizes are their own (<c>kingRatio</c>, the queen's <c>scale</c>); the King keeps his size.</summary>
        public float normalBoardScale = 1.3f;
    }

    [Serializable]
    public class DamageFxBalance
    {
        /// <summary>Piece damage visuals (silver cracks when exposed, shell chips when broken). Only where the two-stage posture is on.</summary>
        public bool enabled = true;
        /// <summary>Seconds the cracks take to spread from the struck point, to fade when the exposure ends, and the pulse period.</summary>
        public float crackGrowSeconds = 0.25f, crackFadeSeconds = 0.4f, crackPulseSeconds = 1.2f;
        /// <summary>How many hairline cracks appear (min..max), how many steps along the mesh's edges each takes (its length)
        /// and how thick they are (1 = the model's whole length; 0.0055 is a hairline).</summary>
        public int crackCountMin = 12, crackCountMax = 16, crackSteps = 9;
        public float crackWidth = 0.0055f;
        /// <summary>Per break: the share of the piece's original shell that comes off, in how many chunks (min..max).</summary>
        public float chipAreaPercent = 0.2f;
        public int chipMinPieces = 2, chipMaxPieces = 3;
        /// <summary>How many breaks of one piece chip it (later breaks only launch it).</summary>
        public int maxChipSteps = 3;
        /// <summary>How hard the chips fly (1 = like a normal blow's rubble).</summary>
        public float debrisForce = 1.3f;
    }

    [Serializable]
    public class PieceBalance
    {
        /// <summary><c>exposedSeconds</c>: two-stage posture only — how long the piece stays exposed (open to a break).</summary>
        public float health, posture, exposedSeconds, launchForce, flinchSeconds;
        /// <summary>Normal mode: the piece's height as a share of the King's (0.8 = 80% of his height).</summary>
        public float kingRatio = 1f;
    }

    [Serializable]
    public class PieceRecoveryBalance
    {
        /// <summary>Seconds without a hit before posture refills and its slow refill speed (fraction of max per second);
        /// after <c>fastAfterSeconds</c> without a hit it refills at <c>fastPercentPerSecond</c>; and the seconds a piece
        /// cannot be broken again after recovering.</summary>
        public float delaySeconds = 1f, percentPerSecond = 0.04f, fastAfterSeconds = 4f, fastPercentPerSecond = 0.6f, immunitySeconds = 2f;
    }

    [Serializable]
    public class BossBalance
    {
        public float health, posture;
        /// <summary>Normal mode: size multiplier on the boss's model (the colossus ignores it).</summary>
        public float scale = 1f;
    }

    [Serializable]
    public class StunBalance
    {
        /// <summary>
        /// Seconds a stunned common piece stays stunned (two-stage: after its posture is broken; classic: after a full
        /// gauge), counted on the board — time in the air comes on top; and a stunned boss's seconds. Every mode.
        /// </summary>
        public float pieceSeconds = 5f, bossSeconds = 4f;
    }

    [Serializable]
    public class BossSharedBalance
    {
        public float postureRegenDelaySeconds = 1.5f, postureRegenPercentPerSecond = 0.015f, stunImmunitySeconds = 5f;
        /// <summary>After this long without posture damage the boss's poise refills fast (fraction of max per second).</summary>
        public float postureFastAfterSeconds = 5f, postureFastPercentPerSecond = 0.25f;
        /// <summary>Refill speed by health: at or above <c>regenHealthFloor[i]</c> the speed is multiplied by <c>regenMultiplier[i]</c>.</summary>
        public float[] regenHealthFloor = { 0.75f, 0.5f, 0f };
        public float[] regenMultiplier = { 1f, 0.66f, 0.33f };
    }

    [Serializable]
    public class JuggleBalance
    {
        public int maxHits = 5;
    }
}
