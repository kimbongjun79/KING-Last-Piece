using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 mode (scene EndlessMode): a 20-minute run on a 12×12 board while the black army keeps coming — a
    /// Vampire-Survivors-style spawn director. At 20:00 the 체스메가트론 comes down; taking it wins the run (surviving
    /// alone does not), and the army keeps coming during that fight.
    /// <list type="bullet">
    /// <item>A floor of pieces on the board that rises with time (a few at first, ~60 by the end), topped up a piece at
    /// a time, and a steady drip on top of it.</item>
    /// <item>A 150-second pressure cycle: 90 seconds rising, 60 seconds breathing; floor/drip vary by ±20%.
    /// Boss lead-ins and living queens sit at peak pressure; each queen kill grants a 60-second breather.</item>
    /// <item>Independent, warned playstyle patterns: a guaranteed breach ring at 1:45 and every four minutes, and in
    /// turn during rising pressure charge lanes, a cannon battery, a packed horde and a bombardment
    /// (<see cref="MusouPatterns.Playstyle"/>). Random armies remain secondary.</item>
    /// <item>Eight fixed formations (<see cref="MusouFormation"/>) at 2:00, 4:00, 6:30, 8:30, 11:30, 13:30, 16:30 and
    /// 18:30, announced three seconds before; a scheduled queen on the board holds the next one until she falls.</item>
    /// <item>Every 80 seconds the army's strength is refreshed from logarithmic curves (health, attack); every fifth refresh
    /// the pieces grow a size step. More dark pieces as time goes on.</item>
    /// <item>Bosses on a schedule: the black queen at 5:00, the Dark I queen at 10:00 and the Dark II queen at 15:00. Each
    /// one taken opens a boss chest. At 20:00 the 체스메가트론 (design doc §14).</item>
    /// <item>Every capture pays its experience at once (<see cref="XpFor"/>), and every level is an item choice (three,
    /// keep one).</item>
    /// </list>
    /// </summary>
    public class MusouDirector
    {
        /// <summary>Run length: at this time the 체스메가트론 comes. The pace (patterns, strength, eras) was laid out for 30
        /// minutes and is compressed proportionally to 20.</summary>
        public const float Duration = 20f * 60f, EraLength = Duration / 3f;
        public const int BoardSize = 12, MaxAlive = 140;
        static readonly (float at, int tier)[] BossTimes = { (300f, 0), (600f, 1), (900f, 2) };

        readonly GameManager game;
        public MusouDirector(GameManager game) => this.game = game;

        /// <summary>Seconds survived (game time while fighting: not during level-ups or the pause).</summary>
        public float Elapsed { get; private set; }
        public float Minutes => Elapsed / 60f;
        public float Remaining => Mathf.Max(0f, Duration - Elapsed);
        /// <summary>Strength step: 0 for the first third of the run (6:40), then 1, then 2.</summary>
        public int Era => Mathf.Min(2, Mathf.FloorToInt(Elapsed / EraLength));
        /// <summary>The 체스메가트론 has been taken: the run is won.</summary>
        public bool Won { get; private set; }
        /// <summary>Bosses taken this run (the queens, and the 체스메가트론 when it falls) — the coin reward counts them.</summary>
        public int QueensDefeated { get; private set; }
        /// <summary>The 체스메가트론 is on the board (20:00 onward, until it falls).</summary>
        public EnemyBase Megatron { get; private set; }
        public bool MegatronCalled { get; private set; }

        /// <summary>Lab: jumps the clock forward (the eras, the boss schedule and the patterns follow; scheduled formations
        /// whose time the jump passes are skipped, not stacked up).</summary>
        public void DebugAdvanceTo(float seconds)
        {
            Elapsed = Mathf.Max(Elapsed, seconds);
            while (nextFormation < schedule.Length && schedule[nextFormation].at < Elapsed) nextFormation++;
        }

        // ---------------------------------------------------------------- experience

        public int Level { get; private set; } = 1;
        /// <summary>Experience toward the next level.</summary>
        public float Xp { get; private set; }
        /// <summary>
        /// Experience for the next level: round(XpBase + XpScale × level^XpPower) — 5 at level 1, 19 at 5, 115 at 10, 759
        /// at 19; reaching level 20 takes ~4,100 in all, level 30 ~21,000 (design doc king-musou-balance-plan-v0-1: level 20
        /// at 20:00 for an average run, up to 30 with the King upgrades and the experience items). The bot logs showed the
        /// capture rate stays near the spawn rate all run long while each capture's experience grows with the era, so the
        /// old ×level^1.6 let strong runs reach level 40–50; the cubic keeps the opening as it was and slows the late levels.
        /// [제안 - 개발 기본값]
        /// </summary>
        public float XpNeeded => Mathf.Round(XpBase + XpScale * Mathf.Pow(Level, XpPower));
        public const float XpBase = 5f, XpScale = 0.11f, XpPower = 3f;
        /// <summary>The run log (balancing): rows every 30 s and the run's events.</summary>
        public MusouTelemetry Telemetry { get; private set; }
        public int PendingLevels { get; set; }
        public bool PendingChest { get; set; }

        /// <summary>
        /// Experience a piece is worth: the minor pieces that harass the King pay well above a pawn's 1
        /// (development defaults; raised from 3 / 3 / 5), ×(1 + 0.5 per dark tier).
        /// </summary>
        public const float KnightXp = 6f, BishopXp = 6f, RookXp = 10f, QueenXp = 30f;

        static float XpFor(EnemyBase e)
        {
            float b = (e.IsFormationGimmick ? PieceType.Pawn : e.Type) switch
            {
                PieceType.Knight => KnightXp, PieceType.Bishop => BishopXp, PieceType.Rook => RookXp, PieceType.Queen => QueenXp, _ => 1f,
            };
            return b * (1f + 0.5f * e.EliteTier);
        }

        /// <summary>A capture's experience: the piece's worth × the era × the King's experience gain.</summary>
        public float KillXp(EnemyBase e) => XpFor(e) * (1f + 0.25f * Era) * game.Player.EffectiveStats.xpGain;

        /// <summary>A boss posture break's bonus: one current level's experience at once. No gain multipliers.</summary>
        public const float BossPostureBreakXpLevels = 1f;

        /// <summary>A 무쌍 boss's posture broke: one level's worth of experience at once.</summary>
        public void RewardBossPostureBreak(EnemyBase boss)
        {
            if (Won || RunEnded || boss == null) return;
            GainXp(XpNeeded * BossPostureBreakXpLevels);
        }

        void GainXp(float xp)
        {
            if (RunEnded || xp <= 0f) return;
            Telemetry?.OnXp(xp);
            Xp += xp;
            while (Xp >= XpNeeded)
            {
                Xp -= XpNeeded;
                Level++;
                PendingLevels++;
                Telemetry?.OnLevel(Level);
            }
        }

        /// <summary>The run is over (death, victory, or the director replaced): formation warnings are cleared and the run
        /// log is closed. Safe to call more than once; <see cref="GameManager"/> calls it when the run ends.</summary>
        public void EndRun()
        {
            if (RunEnded) return;
            RunEnded = true;
            formation?.Retire();
            Current?.Retire();
            Current = null;
            playstyle?.Retire();
            playstyle = null;
            formation = null;
            formationQueue.Clear();
            var p = game.Player;
            string result = Won ? "cleared"
                : p != null && p.IsDead ? "died:" + (p.LastAttacker != null ? p.LastAttacker.Type.ToString() : "unknown")
                : "left";
            Telemetry?.Finish(result);
        }

        public bool RunEnded { get; private set; }

        // Remember capture identities, not destroyed components and their retained damage-mesh graphs.
        readonly HashSet<int> paid = new HashSet<int>();

        // ---------------------------------------------------------------- strength

        // The army's strength is refreshed every 80 seconds ("strength level" k = 0…15 over the 20 minutes). Health eases in
        // over the opening (×0.35 at the start, ×HealthGrowth per level, ×2.0 at 6:40) and then climbs ×LateGrowth per level
        // (×3.8 at 9:20, ×13 at 14:40, ×47 at 20:00) — the King's items now grow his damage far faster, and D3 wants a pawn to
        // take more blows late than early (design doc king-musou-balance-plan-v0-1 §8). Attack keeps a gentle log curve
        // ×(1 + AttackScale·ln(1 + 0.6k)) — ×1.34 at 6:40, ×1.58 at 20:00. Every five refreshes (6:40, 13:20, 20:00) the
        // pieces also grow a size step (+10%). Pieces keep the strength they were set down with.
        public const float StrengthInterval = Duration / 15f;
        public const int SizeEvery = 5;
        /// <summary>Health ×this per strength level through the opening [제안 - 개발 기본값].</summary>
        public const float HealthGrowth = 1.15f;
        /// <summary>Health ×this per strength level after the opening (<see cref="EarlyLevels"/>) [제안 - 개발 기본값].</summary>
        public const float LateGrowth = 1.37f;
        /// <summary>Attack curve scale [제안 - 개발 기본값] (was 0.45: ×2.04 at 20:00).</summary>
        public const float AttackScale = 0.25f;
        /// <summary>
        /// The opening's softer pieces ([제안 - 개발 기본값]): health × <see cref="EarlyHealth"/> at the start, easing up
        /// to the full curve by strength level <see cref="EarlyLevels"/> (6:40).
        /// </summary>
        public const float EarlyHealth = 0.35f;
        public const int EarlyLevels = 5;
        /// <summary>
        /// The 5/10/15-minute queens' and the 체스메가트론's health: this × the army's <see cref="HealthBoost"/> when they
        /// come [제안 - 개발 기본값] (the 5:00 queen ≈ 2,200, the 체스메가트론 ≈ 1,170,000), so the bosses follow the pieces'
        /// curve instead of the old strength × dark tier × boss multiplier chain.
        /// </summary>
        static readonly float[] QueenHealthPerBoost = { 2000f, 3400f, 3450f };
        public const float MegatronHealthPerBoost = 28000f;   // raised 25,000 → 28,000 (2026-11-23) [제안 - 개발 기본값]
        /// <summary>The 5/10/15-minute queens' blows × this [제안 - 개발 기본값]: the first queen is the run's first wall, the
        /// bot logs showed her duel deciding almost every early death.</summary>
        static readonly float[] QueenDamage = { 0.8f, 0.85f, 0.9f };
        /// <summary>A queen's arrival and duel: the living floor drops by this share from <see cref="BossCalmLead"/> seconds
        /// before she comes until she falls (no drip meanwhile), and pieces within <see cref="BossClearSquares"/> of the
        /// King are shoved off him as she lands. [제안 - 개발 기본값]: the bot logs showed most deaths in the queen fights,
        /// with 20–30 pieces still around.</summary>
        public const float BossCalmShare = 0.5f, BossCalmLead = 5f, BossClearSquares = 3f, BossClearForce = 2.5f;

        /// <summary>Strength level: 0 at the start, +1 every 80 seconds.</summary>
        public int StrengthLevel => Mathf.FloorToInt(Elapsed / StrengthInterval);
        static float Curve(int k, float scale) => 1f + scale * Mathf.Log(1f + 0.6f * k);
        public float HealthBoost => StrengthLevel <= EarlyLevels
            ? Mathf.Pow(HealthGrowth, StrengthLevel) * Mathf.Lerp(EarlyHealth, 1f, (float)StrengthLevel / EarlyLevels)
            : Mathf.Pow(HealthGrowth, EarlyLevels) * Mathf.Pow(LateGrowth, StrengthLevel - EarlyLevels);
        public float DamageBoost => Curve(StrengthLevel, AttackScale);
        public int SizeSteps => StrengthLevel / SizeEvery;
        public float SizeMult => 1f + 0.1f * SizeSteps;

        /// <summary>Health of a newly set piece at the current strength (queens are sturdier, as in the old endless mode).</summary>
        public float HealthMult(PieceType t) => HealthBoost * TypeHealth(t) * (t == PieceType.Queen ? EndlessRounds.QueenHealthBoost : 1f);

        /// <summary>
        /// 무쌍 per-piece health on top of the army's strength [제안 - 개발 기본값]: knights, bishops and rooks ×1.4
        /// (raised 2026-11-23; pawns unchanged). The scheduled bosses get <see cref="BossHealth"/> instead.
        /// </summary>
        public static float TypeHealth(PieceType t) =>
            t == PieceType.Knight || t == PieceType.Bishop || t == PieceType.Rook ? 1.4f : 1f;
        /// <summary>The 5/10/15-minute queens' and the 체스메가트론's health × this [제안 - 개발 기본값] (raised 2026-11-23).</summary>
        public const float BossHealth = 1.3f;
        public float StaggerMult => 1f + 0.3f * SizeSteps;

        /// <summary>How likely a common piece is dark: none for the first two minutes, rising to 60% by 20:00.</summary>
        float DarkChance => Mathf.Clamp((Minutes - 2f) / 18f * 0.6f + 0.12f * Era, 0f, 0.7f);

        /// <summary>Tier of a common piece: mostly plain; a dark one is tier I, II from 6:40, III from 13:20.</summary>
        public int RollTier(float bonus = 0f)
        {
            if (Random.value >= DarkChance + bonus) return 0;
            int top = 1 + Era;
            return Mathf.Clamp(Random.Range(1, top + 1), 1, EnemyBase.MaxEliteTier);
        }

        /// <summary>A dark piece's tier for the patterns that bring strong pieces (at least I, rising with the era).</summary>
        public int DarkTier(int extra = 0) => Mathf.Clamp(1 + Era + extra, 1, EnemyBase.MaxEliteTier);

        /// <summary>A common piece: pawns mostly; knights from 0:40, bishops from 1:20, rooks from 2:40.</summary>
        public PieceType RollType()
        {
            float m = Minutes;
            float wP = 5f, wN = m >= 0.67f ? 1.2f : 0f, wB = m >= 1.33f ? 1.1f : 0f, wR = m >= 2.67f ? 0.8f + m / 20f : 0f;
            float r = Random.value * (wP + wN + wB + wR);
            if ((r -= wR) < 0f) return PieceType.Rook;
            if ((r -= wB) < 0f) return PieceType.Bishop;
            if ((r -= wN) < 0f) return PieceType.Knight;
            return PieceType.Pawn;
        }

        // ---------------------------------------------------------------- the board

        public Vector2Int King => BoardSlots.ToSquare(game.Player.FlatPos);
        public Vector3 KingPosition => game.Player.FlatPos;

        public int Alive => game.EnemyCount(GameManager.EnemyCountKind.Alive);
        public int PawnCount => game.EnemyCount(GameManager.EnemyCountKind.Pawn);
        public int RookOrBishopCount => game.EnemyCount(GameManager.EnemyCountKind.RookOrBishop);
        public int EliteMinorCount => game.EnemyCount(GameManager.EnemyCountKind.EliteMinor);

        /// <summary>Living pieces matching <paramref name="match"/> (lab statistics; the director's own checks use the cached
        /// counts above).</summary>
        public int Count(System.Predicate<EnemyBase> match)
        {
            int n = 0;
            foreach (var e in game.Enemies) if (e != null && !e.IsDead && match(e)) n++;
            return n;
        }

        public IEnumerable<EnemyBase> Living()
        {
            foreach (var e in game.Enemies) if (e != null && !e.IsDead) yield return e;
        }

        readonly HashSet<Vector2Int> taken = new HashSet<Vector2Int>();
        int takenFrame = -1;

        HashSet<Vector2Int> Taken()
        {
            if (takenFrame == Time.frameCount) return taken;
            takenFrame = Time.frameCount;
            taken.Clear();
            foreach (var e in game.Enemies) if (e != null && !e.IsDead) taken.Add(BoardSlots.ToSquare(e.FlatPos));
            return taken;
        }

        public bool IsFree(Vector2Int s) => BoardSlots.OnBoard(s) && !Taken().Contains(s) && BoardSlots.Chebyshev(s, King) >= 2;

        /// <summary>Free squares between <paramref name="minDist"/> and <paramref name="maxDist"/> squares from the King.</summary>
        public List<Vector2Int> FreeSquares(int minDist, int maxDist)
        {
            var list = new List<Vector2Int>();
            var k = King;
            for (int x = 0; x < BoardSlots.Size; x++)
            for (int y = 0; y < BoardSlots.Size; y++)
            {
                var s = new Vector2Int(x, y);
                int d = BoardSlots.Chebyshev(s, k);
                if (d >= minDist && d <= maxDist && IsFree(s)) list.Add(s);
            }
            return list;
        }

        public bool RandomSquare(int minDist, int maxDist, out Vector2Int s)
        {
            var list = FreeSquares(minDist, maxDist);
            if (list.Count == 0) list = FreeSquares(2, BoardSlots.Size);
            s = list.Count > 0 ? list[Random.Range(0, list.Count)] : default;
            return list.Count > 0;
        }

        /// <summary>Free squares in a row along the board edge farthest from the King, centred across from him.</summary>
        public List<Vector2Int> EdgeRow(int count)
        {
            var k = King;
            int n = BoardSlots.Size - 1;
            // Distances to the four edges: west, east, south, north.
            int[] dist = { k.x, n - k.x, k.y, n - k.y };
            int side = 0;
            for (int i = 1; i < 4; i++) if (dist[i] > dist[side] || (dist[i] == dist[side] && Random.value < 0.5f)) side = i;
            var result = new List<Vector2Int>();
            for (int inward = 0; inward < 3 && result.Count < count; inward++)
                for (int o = 0; o <= n && result.Count < count; o++)
                {
                    int off = (o % 2 == 0 ? 1 : -1) * ((o + 1) / 2);
                    int along = (side < 2 ? k.y : k.x) + off;
                    if (along < 0 || along > n) continue;
                    int line = side switch { 0 => inward, 1 => n - inward, 2 => inward, _ => n - inward };
                    var s = side < 2 ? new Vector2Int(line, along) : new Vector2Int(along, line);
                    if (IsFree(s) && !result.Contains(s)) result.Add(s);
                }
            return result;
        }

        // Scripted rings use continuous circular slots in MusouPatterns instead of grid-perimeter samples.

        /// <summary>
        /// Knights, bishops and rooks on the board at once (the pieces that harass the King; pawns are the bulk): 1 at first,
        /// one more every 3.5 minutes, 6 from 17:30. Bosses don't count.
        /// </summary>
        public int SpecialCap => Mathf.Clamp(1 + Mathf.FloorToInt(Minutes / 3.5f), 1, 6);

        public static bool IsSpecial(PieceType t) => t == PieceType.Knight || t == PieceType.Bishop || t == PieceType.Rook;

        /// <summary>A knight, bishop or rook can come as itself right now (under <see cref="SpecialCap"/>).</summary>
        public bool SpecialRoom => game.EnemyCount(GameManager.EnemyCountKind.Special) < SpecialCap;

        /// <summary>The board holds <see cref="MaxAlive"/> pieces: nothing more can come until one falls.</summary>
        public bool AtCapacity => Alive >= MaxAlive;

        /// <summary>
        /// The free square nearest to <paramref name="s"/> (clamped onto the board first), ring by ring out to
        /// <paramref name="maxRing"/>; scanned in a fixed order so the same board gives the same square.
        /// </summary>
        public bool NearestFree(Vector2Int s, out Vector2Int free, int maxRing = 4)
        {
            int n = BoardSlots.Size - 1;
            s = new Vector2Int(Mathf.Clamp(s.x, 0, n), Mathf.Clamp(s.y, 0, n));
            for (int r = 0; r <= maxRing; r++)
                for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != r) continue;
                    var c = s + new Vector2Int(x, y);
                    if (IsFree(c)) { free = c; return true; }
                }
            free = default;
            return false;
        }

        /// <summary>
        /// The cardinal direction from the King toward the board edge farthest from him (ties: west, east, south, north —
        /// fixed, so the scheduled formations lay out the same way for the same position).
        /// </summary>
        public Vector2Int FarDir
        {
            get
            {
                var k = King;
                int n = BoardSlots.Size - 1;
                var dirs = new[] { Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up };
                int[] dist = { k.x, n - k.x, k.y, n - k.y };
                int best = 0;
                for (int i = 1; i < 4; i++) if (dist[i] > dist[best]) best = i;
                return dirs[best];
            }
        }

        /// <summary>
        /// A new piece on <paramref name="s"/>. A knight, bishop or rook over <see cref="SpecialCap"/> comes as a pawn instead;
        /// nothing comes once the 체스메가트론 is called (the duel is his alone).
        /// </summary>
        public EnemyBase Spawn(PieceType type, int tier, Vector2Int s, bool formationGimmick = false)
        {
            if (MegatronCalled || Alive >= MaxAlive) return null;
            formationGimmick &= game.IsEndless && type == PieceType.Rook;
            if (!formationGimmick && IsSpecial(type) && !SpecialRoom) type = PieceType.Pawn;
            Taken().Add(s);
            var piece = game.SpawnEmpowered(type, tier, BoardSlots.Center(s));
            if (formationGimmick)
                piece.ConfigureFormationGimmick(MusouPatterns.Tempo.RookDashDamage * MusouPatterns.Tempo.ContactDamage * DamageBoost);
            return piece;
        }

        /// <summary>A piece on a random free square a few squares from the King.</summary>
        public EnemyBase SpawnNear(PieceType type, int tier, int minDist = 3, int maxDist = 8) =>
            RandomSquare(minDist, maxDist, out var s) ? Spawn(type, tier, s) : null;

        /// <summary>A piece on a free square next to <paramref name="around"/> (summons around a queen, a fallen rook…).</summary>
        public EnemyBase SpawnAround(PieceType type, int tier, Vector2Int around)
        {
            for (int r = 1; r <= 3; r++)
            {
                var options = new List<Vector2Int>();
                for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                {
                    var s = around + new Vector2Int(x, y);
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) == r && IsFree(s)) options.Add(s);
                }
                if (options.Count > 0) return Spawn(type, tier, options[Random.Range(0, options.Count)]);
            }
            return SpawnNear(type, tier);
        }

        // ---------------------------------------------------------------- flow

        /// <summary>Pieces always on the board: 8 at the start, +4 a minute, 80 from 18:00 [제안 - 개발 기본값],
        /// scaled by the pressure cycle and lowered just before a queen arrives (<see cref="BossCalm"/>).</summary>
        public int MinAlive => Mathf.RoundToInt(Mathf.Min(MaxFloor, Mathf.RoundToInt(8f + 4f * Minutes)) * PressureScale *
                                                (BossCalm ? 1f - BossCalmShare : 1f));
        public const int MaxFloor = 80;
        /// <summary>
        /// While the floor holds (a breath, a formation or pattern being set down) it still keeps this many pieces up, so the
        /// board never runs empty and the combo isn't cut for lack of targets [제안 - 개발 기본값].
        /// </summary>
        public const int HoldFloor = 8;
        /// <summary>From <see cref="BossCalmLead"/> seconds before a queen until she falls: fewer pieces, no drip.</summary>
        bool BossCalm => BossAlive || (nextBoss < BossTimes.Length && Elapsed >= BossTimes[nextBoss].at - BossCalmLead &&
                                       Elapsed < BossTimes[nextBoss].at);
        /// <summary>The original drip rate, scaled by the same pressure factor as the living floor.</summary>
        float DripInterval => Mathf.Lerp(3f, 0.7f, Elapsed / Duration) / PressureScale;

        /// <summary>Design §3.3.1 tempo. Rising pressure ramps from neutral to +20%; the final 60 seconds are -20%.
        /// Bosses at 5/10/15 minutes override the phase to its peak; their deaths override it to the breather.</summary>
        float PressureScale
        {
            get
            {
                if (Elapsed < bossBreatherUntil) return 1f - MusouPatterns.Tempo.SpawnSwing;
                if (BossPressure) return 1f + MusouPatterns.Tempo.SpawnSwing;
                float phase = Elapsed % MusouPatterns.Tempo.Cycle;
                return phase < MusouPatterns.Tempo.Rising
                    ? 1f + MusouPatterns.Tempo.SpawnSwing * phase / MusouPatterns.Tempo.Rising
                    : 1f - MusouPatterns.Tempo.SpawnSwing;
            }
        }

        bool BossPressure => BossAlive || (nextBoss < BossTimes.Length &&
            Elapsed >= BossTimes[nextBoss].at - MusouPatterns.Tempo.BossLead);
        bool RisingPressure => Elapsed >= bossBreatherUntil &&
            (BossPressure || Elapsed % MusouPatterns.Tempo.Cycle < MusouPatterns.Tempo.Rising);
        /// <summary>
        /// The breath after a pattern or a formation is done (design doc v0.3 §7): this long without a new pattern, the
        /// floor top-up or the drip, so the King can pick the shards up before the next wave covers them (development
        /// default).
        /// </summary>
        public const float BreathSeconds = 5f;

        public MusouPattern Current { get; private set; }
        public string CurrentName => playstyle != null ? playstyle.name : Formation != null ? Formation.name : Current?.name;
        int nextBoss, lastStrength;
        float gap = 2.5f, fillTimer, dripTimer = 3f, breath;
        string lastPattern;
        MusouPattern playstyle;
        float nextRing = MusouPatterns.Tempo.FirstRing, nextPlaystyle = MusouPatterns.Tempo.FirstPlaystyle, bossBreatherUntil;
        int nextPlaystyleKind;
        readonly List<EnemyBase> bosses = new List<EnemyBase>();

        // The eight scheduled formations (each fires once, in time order), the ones due but waiting, and the one on the board.
        readonly MusouFormation[] schedule = MusouPatterns.Schedule();
        readonly Queue<MusouFormation> formationQueue = new Queue<MusouFormation>();
        int nextFormation;
        MusouFormation formation;

        /// <summary>The scheduled formation being announced or on the board (null: none).</summary>
        public MusouFormation Formation => formation;
        /// <summary>A scheduled queen (5:00 / 10:00 / 15:00) is on the board.</summary>
        public bool BossAlive
        {
            get
            {
                foreach (var b in bosses) if (b != null && !b.IsDead) return true;
                return false;
            }
        }

        /// <summary>A queen's name: Korean for the telemetry log, the chosen language for banners.</summary>
        static string QueenName(int tier, bool en) => tier == 0
            ? (en ? "Black Queen" : "흑색 여왕")
            : en ? $"Dark {new string('I', tier)} Queen" : $"다크 {new string('I', tier)} 여왕";
        const string MegatronName = "체스메가트론";   // telemetry log name

        public void Begin()
        {
            Telemetry = new MusouTelemetry(this, game);
            game.ShowBanner(Loc.T("무쌍 모드  ·  20:00 체스메가트론을 쓰러뜨려라", "Musou Mode  ·  Defeat Chess Megatron at 20:00"));
            for (int i = 0; i < 3; i++) SpawnNear(PieceType.Pawn, 0, 4, 7);
        }

        public void Update(float dt)
        {
            Elapsed += dt;
            if (Won || RunEnded) return;   // the run is over (the victory screen follows)
            Telemetry.Tick();
            if (StrengthLevel != lastStrength)
            {
                // Every two minutes: the strength refreshes (every fifth time the pieces grow too).
                lastStrength = StrengthLevel;
                bool grow = StrengthLevel % SizeEvery == 0;
                game.ShowBanner(Loc.En
                    ? $"Black Army Lv {StrengthLevel}  ·  HP ×{HealthBoost:0.00}  Attack ×{DamageBoost:0.00}" + (grow ? "  ·  Pieces grow larger" : "")
                    : $"흑색 군대 강화 {StrengthLevel}단계  ·  체력 ×{HealthBoost:0.00}  공격 ×{DamageBoost:0.00}" + (grow ? "  ·  기물이 커진다" : ""));
                Sfx.Play(grow ? "GAME_FinalRound" : "GAME_RoundStart");
            }
            if (nextBoss < BossTimes.Length && Elapsed >= BossTimes[nextBoss].at) SpawnBoss(BossTimes[nextBoss++].tier);
            if (!MegatronCalled && Elapsed >= Duration) SpawnMegatron();
            UpdateMusic();

            if (MegatronCalled) return;   // the duel: no more pieces, no patterns

            UpdatePlaystyles(dt);
            UpdateFormations(dt);

            // The floor: top the board up a piece at a time; and a steady drip above it. Both hold while a formation is
            // being announced and set down, and through the breath after a pattern or formation.
            breath -= dt;
            bool reserve = Elapsed >= nextRing - MusouPatterns.Tempo.ReserveLead ||
                Elapsed >= nextPlaystyle - MusouPatterns.Tempo.ReserveLead || playstyle != null;
            bool hold = breath > 0f || (formation != null && formation.Placing) || (playstyle != null && playstyle.PlacingSpawns);
            int alive = Alive;
            fillTimer -= dt;
            int floor = hold ? Mathf.Min(MinAlive, HoldFloor) : MinAlive;
            if (alive < floor && fillTimer <= 0f && (!reserve || alive < MaxAlive - MusouPatterns.Tempo.ReservedRoom))
            {
                // The further below the floor (a horde just wiped out), the faster it refills: 6 missing → every 0.33 s,
                // 20+ missing → every 0.1 s (lowered from 0.05 s for frame time) [제안 - 개발 기본값].
                fillTimer = Mathf.Clamp(2f / (floor - alive), 0.1f, 0.33f);
                SpawnNear(RollType(), RollTier());
            }
            dripTimer -= dt;
            if (dripTimer <= 0f)
            {
                dripTimer = DripInterval;
                if (!hold && !BossCalm && alive < MaxAlive - (reserve ? MusouPatterns.Tempo.ReservedRoom : 8)) SpawnNear(RollType(), RollTier(), 4, 9);
            }

            // One random pattern at a time, a breath between them; none starts while a scheduled formation is up (a pattern
            // already running carries on beside it).
            if (Current == null)
            {
                gap -= dt;
                if (gap <= 0f && formation == null && playstyle == null && RisingPressure && !BossAlive && !reserve) StartPattern();
            }
            else
            {
                Current.Tick(this, dt);
                if (Current.Done)
                {
                    lastPattern = Current.name;
                    Current.Retire();
                    Current = null;
                    gap = MusouPatterns.Tempo.RandomGap;
                    breath = Mathf.Max(breath, BreathSeconds);
                }
            }
        }

        // Rings have their own deadline, not a Fits/weight lottery. They preempt random armies and any movement pattern;
        // fixed formations keep their original schedule, but wait until scripted movement is finished before placing.
        void UpdatePlaystyles(float dt)
        {
            if (playstyle != null)
            {
                playstyle.Tick(this, dt);
                if (playstyle.Done)
                {
                    playstyle.Retire();
                    playstyle = null;
                    breath = Mathf.Max(breath, BreathSeconds);
                }
            }
            bool ringDue = Elapsed >= nextRing;
            if (BossAlive || Elapsed < bossBreatherUntil) return;
            if (!ringDue && (playstyle != null || Elapsed < nextPlaystyle || !RisingPressure ||
                MaxAlive - Alive < MusouPatterns.Tempo.ReservedRoom || (formation != null && formation.Placing))) return;
            playstyle?.Retire();
            Current?.Retire();
            Current = null;
            if (ringDue)
            {
                playstyle = MusouPatterns.ClosingRing();
                do nextRing += MusouPatterns.Tempo.RingRepeat; while (nextRing <= Elapsed);
            }
            else
            {
                playstyle = MusouPatterns.Playstyle(nextPlaystyleKind++);
            }
            nextPlaystyle = Elapsed + MusouPatterns.Tempo.PlaystyleRepeat;
            playstyle.Begin(this);
            game.ShowBanner(Loc.En
                ? $"Pattern Alert  ·  {playstyle.Title}  ·  in {MusouPatterns.Tempo.Warning:0}s"
                : $"진형 예고  ·  {playstyle.Title}  ·  {MusouPatterns.Tempo.Warning:0}초 후");
            Sfx.Play("GAME_FormationWarn");
        }

        /// <summary>
        /// The fixed formations (design doc v0.2 §7, v0.3 §7): each is announced <see cref="MusouFormation.AnnounceLead"/>
        /// seconds before its time and set down on it. A scheduled queen on the board holds it (it is announced right after
        /// she falls); a later one due while another is still being set down waits for it. Each fires once.
        /// </summary>
        void UpdateFormations(float dt)
        {
            while (nextFormation < schedule.Length && Elapsed >= schedule[nextFormation].at - MusouFormation.AnnounceLead)
                formationQueue.Enqueue(schedule[nextFormation++]);

            if (formation != null && playstyle == null)
            {
                formation.Tick(this, dt);
                if (formation.Done)
                {
                    formation.Retire();
                    formation = null;
                    breath = Mathf.Max(breath, BreathSeconds);
                }
            }

            if (formationQueue.Count == 0 || BossAlive || Elapsed < bossBreatherUntil || playstyle != null ||
                !RisingPressure || (formation != null && !formation.CanYield)) return;
            // The one still on the board hands its pieces over to the board (they stay) and the next is announced.
            formation?.Retire();
            formation = formationQueue.Dequeue();
            formation.Announce(this);
            game.ShowBanner(Loc.En
                ? $"Formation Alert  ·  {formation.Title}  ·  in {MusouFormation.AnnounceLead:0}s"
                : $"편성 예고  ·  {formation.Title}  ·  {MusouFormation.AnnounceLead:0}초 후");
            Sfx.Play("GAME_FormationWarn");   // event hook only: no sound asset yet (requested in docs/Sound/SoundList.md)
        }

        /// <summary>A scheduled formation lands (called by it when its warning runs out). The announce banner already named
        /// it, so this raises only the <c>GAME_FormationStart</c> event hook (no sound asset yet; at 4:00 the army's strength
        /// banner shows on the same frame).</summary>
        public void FormationLanded(MusouFormation f) => Sfx.Play("GAME_FormationStart");

        void StartPattern()
        {
            var options = new List<MusouPattern>();
            float total = 0f;
            foreach (var make in MusouPatterns.All)
            {
                var p = make();
                if (Minutes < p.from || Minutes >= p.to || !p.Fits(this)) continue;
                if (p.name == lastPattern) p.weight *= 0.25f;
                options.Add(p);
                total += p.weight;
            }
            if (options.Count == 0) { gap = 2f; return; }
            float r = Random.value * total;
            foreach (var p in options)
            {
                if ((r -= p.weight) > 0f) continue;
                Current = p;
                break;
            }
            Current ??= options[options.Count - 1];
            Current.Begin(this);
        }

        void SpawnBoss(int tier)
        {
            if (!RandomSquare(5, 9, out var s)) return;
            var q = game.SpawnEmpowered(PieceType.Queen, tier, BoardSlots.Center(s));
            if (q == null) return;
            playstyle?.Retire();
            playstyle = null;
            int appearance = Mathf.Clamp(nextBoss - 1, 0, QueenHealthPerBoost.Length - 1);
            q.ScaleHealth(QueenHealthPerBoost[appearance] * HealthBoost * BossHealth / Mathf.Max(1f, q.MaxHealth));
            q.ScaleDamage(QueenDamage[appearance]);
            // Room to face her: the pieces crowding the King are shoved off him as she lands.
            Vector3 king = game.Player.FlatPos;
            float clear = BossClearSquares * GameManager.TileSize;
            foreach (var e in game.Enemies)
                if (e != null && e != q && !e.IsDead && !e.IsBoss && (e.FlatPos - king).sqrMagnitude <= clear * clear)
                    e.Knock(king, BossClearForce);
            bosses.Add(q);
            Telemetry.OnBoss(q, QueenName(tier, false));
            game.ShowBanner(Loc.En ? $"{QueenName(tier, true)} appears" : $"{QueenName(tier, false)}이 나타났다");
            Sfx.Play("GAME_FinalRound");
            Sfx.Play("BGM_Boss");
            battleMusic = null;   // the battle music comes back after her
        }

        /// <summary>
        /// 20:00: the 체스메가트론 comes down across the board from the King (its 3×3 body clear of him) — the normal mode's boss
        /// (its patterns) with the health of its time (<see cref="MegatronHealthPerBoost"/>) and the army's attack and posture of the time (no
        /// size step: its 3×3 body is laid out in squares). Every other piece leaves the board as he lands and none come
        /// during the duel, so the fight is his alone.
        void SpawnMegatron()
        {
            MegatronCalled = true;
            int lo = BoardSlots.Size / 2 - 1, hi = BoardSlots.Size / 2;
            var k = King;
            var at = new Vector2Int(k.x <= lo ? hi + 3 : lo - 3, k.y <= lo ? hi + 3 : lo - 3);
            var m = game.SpawnEnemy(PieceType.Megatron, BoardSlots.Center(at));
            m.Empower(0, 1f, StaggerMult, DamageBoost);
            m.ScaleHealth(MegatronHealthPerBoost * HealthBoost * BossHealth / Mathf.Max(1f, m.MaxHealth));
            Megatron = m;
            Telemetry.OnBoss(m, MegatronName);
            game.VanishEnemies(m);
            bosses.Clear();
            Current?.Retire();
            playstyle?.Retire();
            playstyle = null;
            Current = null;
            formation?.Retire();
            formation = null;
            formationQueue.Clear();   // the duel: formations still waiting are called off
            game.ShowBanner(Loc.T("체스메가트론이 나타났다  ·  쓰러뜨리면 승리", "Chess Megatron appears  ·  Defeat it to win"));
            Sfx.Play("GAME_FinalRound");
            Sfx.Play("BGM_Megatron");
        }

        /// <summary>
        /// A capture: its experience is paid at once (<see cref="KillXp"/>). The 체스메가트론 wins the run instead (no
        /// experience: the run ends and the board is cleared).
        /// </summary>
        public void OnKill(EnemyBase e)
        {
            if (e == null || Won || RunEnded || !paid.Add(e.GetInstanceID())) return;
            Telemetry.OnKill(e);
            if (e == Megatron)
            {
                Won = true;
                QueensDefeated++;
                game.ShowBanner(Loc.T("체스메가트론 격파", "Chess Megatron Defeated"));
                EndRun();
                return;
            }
            GainXp(KillXp(e));
            Current?.OnKill(this, e);
            formation?.OnKill(this, e);
            if (bosses.Remove(e))
            {
                PendingChest = true;
                QueensDefeated++;
                bossBreatherUntil = Elapsed + MusouPatterns.Tempo.BossBreather;
                playstyle?.Retire();
                playstyle = null;
                Current?.Retire();
                Current = null;
                game.ShowBanner(Loc.T("여왕을 쓰러뜨렸다  ·  보스 보상", "Queen Defeated  ·  Boss Reward"));
                if (bosses.Count == 0 && Megatron == null) battleMusicAt = Elapsed + QueenMusicHold;   // see UpdateMusic
            }
        }

        // ---------------------------------------------------------------- music

        /// <summary>The calm battle music opens the run: the pressure music may take over from the first playstyle on.</summary>
        const float OpeningCalm = MusouPatterns.Tempo.FirstPlaystyle;
        /// <summary>A queen's music runs on this long after she falls (over QUEEN_Death), then the battle music returns.</summary>
        const float QueenMusicHold = 2f;
        string battleMusic = "BGM_Battle";   // StartMusou starts it
        float battleMusicAt;

        /// <summary>
        /// 무쌍 battle music: BGM_Battle_Rising while the pressure rises (patterns and formations on, the lead-up to a queen),
        /// BGM_Battle otherwise — the sound player crossfades the two on the beat. Queens (BGM_Boss) and the 체스메가트론
        /// (BGM_Megatron) have their own.
        /// </summary>
        void UpdateMusic()
        {
            if (MegatronCalled || BossAlive || Elapsed < battleMusicAt) return;
            string want = RisingPressure && Elapsed >= OpeningCalm ? "BGM_Battle_Rising" : "BGM_Battle";
            if (want == battleMusic) return;
            battleMusic = want;
            Sfx.Play(want);
        }
    }
}
