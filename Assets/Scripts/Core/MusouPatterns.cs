using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// One spawn pattern of the 무쌍 mode: it sets pieces down (all at once, in bursts, or as kills come in) and is done
    /// when its kill condition is met — then the director picks the next one by the time and by what is left on the
    /// board. <see cref="from"/> / <see cref="to"/> are the minutes it can be chosen in (the catalogue was laid out for a
    /// 30-minute run and is compressed to the 20-minute one: every time ×2/3, every per-minute rate ×1.5).
    /// </summary>
    public abstract class MusouPattern
    {
        /// <summary>Korean name: also the pattern's id (repeat check, telemetry). Shown through <see cref="Title"/>.</summary>
        public string name;
        public string nameEn;
        /// <summary>The name in the chosen language (banners).</summary>
        public string Title => Loc.T(name, nameEn);
        public float from, to = 99f, weight = 1f;   // to: until the run ends (the 체스메가트론 fight runs past 20:00)
        public bool Done { get; protected set; }

        /// <summary>Whether the pattern suits the board as it stands (what is left of the previous patterns).</summary>
        public virtual bool Fits(MusouDirector d) => true;
        public abstract void Begin(MusouDirector d);
        public virtual void Tick(MusouDirector d, float dt) { }
        public virtual void Retire() { }
        public virtual bool PlacingSpawns => false;
        public virtual void OnKill(MusouDirector d, EnemyBase e) { }

        /// <summary>The pieces this pattern put down (or took charge of).</summary>
        protected readonly List<EnemyBase> mine = new List<EnemyBase>();
        protected int total;

        protected void Add(EnemyBase e)
        {
            if (e == null) return;
            mine.Add(e);
            total++;
        }

        protected int MineAlive
        {
            get
            {
                int n = 0;
                foreach (var e in mine) if (e != null && !e.IsDead) n++;
                return n;
            }
        }

        /// <summary>Share of this pattern's pieces already taken (1 when it put none down).</summary>
        protected float TakenShare => total == 0 ? 1f : 1f - MineAlive / (float)total;
    }

    /// <summary>
    /// One of the eight fixed formations of the 무쌍 run (design doc v0.2 §7, v0.3 §7): at a set time, a set army in a set
    /// shape. <see cref="Announce"/> lays the squares out around the King as he stands (a banner, and the existing red
    /// square warning on the knight / bishop / rook squares for <see cref="AnnounceLead"/> seconds); then the pieces come,
    /// each on its square or the nearest free one, at its delay. The limits are never bypassed: at 70 pieces a piece waits
    /// for one to fall; a knight, bishop or rook over the special cap waits up to <see cref="SpecialWait"/> seconds for
    /// room, then comes as a pawn (the director's rule). Done when everything is down and three in four are taken.
    /// </summary>
    public abstract class MusouFormation : MusouPattern
    {
        public const float AnnounceLead = 3f, SpecialWait = 6f, DoneShare = 0.75f;
        /// <summary>A formation on the board yields to the next one only once it is all down and this old.</summary>
        public const float MinHold = 15f;

        /// <summary>Run time (seconds) the formation lands at.</summary>
        public float at;

        sealed class Slot
        {
            public PieceType type;
            public int tier;
            public Vector2Int square;
            public float delay, waited;
            public bool placed;
        }

        readonly List<Slot> plan = new List<Slot>();
        Telegraph warning;
        float announceLeft, age;
        int unplaced;
        bool announced, landed;

        /// <summary>Being announced, or not all of its pieces are down yet (the floor top-up and drip hold meanwhile).</summary>
        public bool Placing => !landed || unplaced > 0;
        /// <summary>A later formation may take over: all down, and on the board long enough.</summary>
        public bool CanYield => !Placing && age >= MinHold;

        /// <summary>Lays the pieces out (squares relative to the King now) with <see cref="Put"/>.</summary>
        protected abstract void Lay(MusouDirector d);

        protected void Put(PieceType type, int tier, Vector2Int square, float delay = 0f)
        {
            plan.Add(new Slot { type = type, tier = tier, square = square, delay = delay });
            unplaced++;
        }

        /// <summary>The square sideways from <paramref name="f"/> (a quarter turn).</summary>
        protected static Vector2Int Side(Vector2Int f) => new Vector2Int(-f.y, f.x);

        /// <summary>The King's square pushed out along <paramref name="f"/> to the board edge.</summary>
        protected static Vector2Int Edge(Vector2Int k, Vector2Int f)
        {
            int n = BoardSlots.Size - 1;
            return f.x != 0 ? new Vector2Int(f.x > 0 ? n : 0, k.y) : new Vector2Int(k.x, f.y > 0 ? n : 0);
        }

        /// <summary>Offset i of <paramref name="count"/> spread across a line: −2, −1, 0, 1 for four.</summary>
        protected static int Spread(int i, int count) => i - count / 2;

        /// <summary>+1 or −1: which way along <paramref name="lateral"/> the King has more board (ties: +1).</summary>
        protected static int RoomierSide(Vector2Int k, Vector2Int lateral)
        {
            int n = BoardSlots.Size - 1;
            int plus = lateral.x != 0 ? (lateral.x > 0 ? n - k.x : k.x) : (lateral.y > 0 ? n - k.y : k.y);
            int minus = lateral.x != 0 ? (lateral.x > 0 ? k.x : n - k.x) : (lateral.y > 0 ? k.y : n - k.y);
            return plus >= minus ? 1 : -1;
        }

        public void Announce(MusouDirector d)
        {
            announced = true;
            announceLeft = AnnounceLead;
            Lay(d);
            var marks = new List<Vector2Int>();
            int n = BoardSlots.Size - 1;
            foreach (var s in plan)
            {
                if (!MusouDirector.IsSpecial(s.type)) continue;
                var sq = new Vector2Int(Mathf.Clamp(s.square.x, 0, n), Mathf.Clamp(s.square.y, 0, n));
                if (!marks.Contains(sq)) marks.Add(sq);
            }
            if (marks.Count > 0) warning = Telegraph.Squares(marks, AnnounceLead, marks[0]);
        }

        public override void Begin(MusouDirector d)
        {
            landed = true;
            ClearWarning();
            d.FormationLanded(this);
        }

        public override void Tick(MusouDirector d, float dt)
        {
            if (!announced) return;
            if (!landed)
            {
                announceLeft -= dt;
                if (warning != null) warning.SetTiming(1f - announceLeft / AnnounceLead, Mathf.Max(0f, announceLeft));
                if (announceLeft > 0f) return;
                Begin(d);
            }
            age += dt;
            foreach (var s in plan)
            {
                if (s.placed || s.delay > age) continue;
                if (d.AtCapacity) break;
                if (MusouDirector.IsSpecial(s.type) && !d.SpecialRoom && s.waited < SpecialWait) { s.waited += dt; continue; }
                if (!d.NearestFree(s.square, out var sq)) continue;
                var e = d.Spawn(s.type, s.tier, sq);
                if (e == null) continue;
                Add(e);
                s.placed = true;
                unplaced--;
            }
            if (!Placing && TakenShare >= DoneShare) Done = true;
        }

        /// <summary>Off the schedule (done, handed over, or called off by the 체스메가트론): the warning goes; pieces stay.</summary>
        public override void Retire()
        {
            ClearWarning();
            foreach (var s in plan) s.placed = true;   // nothing left to set down
            unplaced = 0;
            landed = true;
        }

        void ClearWarning()
        {
            if (warning != null) warning.Release();
            warning = null;
        }
    }

    /// <summary>The pattern catalogue, by the time they come in (the director picks among those that fit).</summary>
    public static class MusouPatterns
    {
        // [제안 - 개발 기본값] Playstyle and director tempo tuning; seconds and world metres unless named Squares.
        public static class Tempo
        {
            public const float Cycle = 150f, Rising = 90f, SpawnSwing = 0.2f, BossLead = 15f;
            public const float BossBreather = 60f, RandomGap = 12f;
            public const float FirstRing = 105f, RingRepeat = 240f, FirstPlaystyle = 40f, PlaystyleRepeat = 75f;
            public const float Warning = 3f, MaxMotionTime = 40f, ReserveLead = 30f, SlotSpeed = 1f;
            // Gimmick rooks: size, and health × a pawn's at the time [제안 - 개발 기본값] (raised 3 → 6).
            public const float GimmickSize = 1.4f, GimmickHealth = 6f;
            // RookEnemy.Dash lists 22 base damage; contact uses 60% before director strength and player tuning.
            public const float RookDashDamage = 22f, ContactDamage = 0.6f, ContactPoise = 30f, ContactRepeat = 1f;
            public const float ContactTolerance = 0.02f, SpacingMargin = 0.12f;
            // Rook radius and Empower growth cap; gimmick rooks use tier zero, so director size gives their exact footprint.
            public const float GimmickBaseRadius = 0.55f, EmpowerSizeCap = 1.6f;
            public const int ReservedRoom = 30, HordeMin = 30, HordeMax = 70, HordeColumns = 7, HordeDarkEvery = 6;
            public const float HordeFrom = 120f, HordeFullAt = 1080f, HordeDarkAt = 480f;
            public const float HordePackingSquares = 0.35f, HordeJitterSquares = 0.08f;

            // Sources (the battery's cannons, the bombardment's tower): health × SourceHealth on top of GimmickHealth. Their
            // pawn guards hold posts until the King comes within GuardAggroSquares, then fight as usual. From LateAt on the
            // playstyles bring more (guards, cannons, charge waves).
            public const float SourceHealth = 4f, GuardSpeed = 2.5f, GuardAggroSquares = 2.5f, LateAt = 600f;
            public const int Guards = 5, LateGuards = 7;
            // 돌격 차선: waves, share of the lanes each wave takes, a lane's warning (the first wave's is Warning), time
            // between the waves' charges, charge speed (m/s).
            public const int ChargeWaves = 4, LateChargeWaves = 5;
            public const float ChargeShare = 0.35f, LateChargeShare = 0.5f, ChargeWarn = 1.6f, ChargeEvery = 3.4f, ChargeSpeed = 9f;
            // 포대: cannons, how long they fire, the reload → track → aim rhythm, start offset between cannons, rail speed
            // (m/s), lane blow (× RookDashDamage), how far off the King's line a cannon is set down.
            public const int Cannons = 2, LateCannons = 3;
            public const float BatteryTime = 40f, BatteryReload = 1.8f, BatteryTrack = 1.2f, BatteryAim = 1.5f, BatteryStagger = 1.1f;
            public const float BatterySlide = 2.2f, BatteryLaneDamage = 0.7f, BatteryOffsetSquares = 3f;
            // 포격: how long shells fall, time between shells (start → 20:00), warning, blast radius, aim lead (seconds of the
            // King's motion), scatter, blow (× RookDashDamage).
            public const float BombardTime = 28f, BombardEvery = 0.85f, LateBombardEvery = 0.55f, BombardWarn = 1.4f;
            public const float BombardRadiusSquares = 0.6f, BombardLead = 0.6f, BombardScatterSquares = 0.4f, BombardDamage = 0.6f;
            // 균열 성벽: start radius, gap between ring bodies (share of the King's width: under 1, he can't slip through),
            // closing speed, crush warning and blow (× RookDashDamage), strong / weak rook health (× GimmickHealth), weak
            // rooks in the marked segment, seconds outside the ring that count as a breakout.
            public const float BreachRadiusSquares = 3f, BreachGap = 0.8f, BreachCloseSpeed = 0.35f, BreachCrushWarn = 2f;
            // Weak rooks keep about the old breakable health (0.35 × the former ×3) after GimmickHealth doubled.
            public const float BreachCrushDamage = 1f, BreachStrongHealth = 4f, BreachWeakHealth = 0.18f, BreachOutside = 0.3f;
            public const int BreachWeak = 2;
        }

        /// <summary>The ring due at 1:45 and every four minutes (<see cref="Tempo.FirstRing"/>, <see cref="Tempo.RingRepeat"/>).</summary>
        public static MusouPattern ClosingRing() => new BreachRing();

        /// <summary>The rotating playstyles, in turn: charge lanes, the battery, the packed horde, the bombardment.</summary>
        public static MusouPattern Playstyle(int turn) => (turn % 4) switch
        {
            0 => new ChargeLanes(),
            1 => new Battery(),
            2 => new PackedHorde(),
            _ => new Bombardment(),
        };

        public static readonly System.Func<MusouPattern>[] All =
        {
            () => new PawnLine(), () => new KnightRaid(), () => new TwinRooks(), () => new PawnHorde(),
            () => new HordeEscort(), () => new Court(), () => new EliteFew(),
            () => new BishopCorners(), () => new KnightSwarm(), () => new BlackTide(),
            () => new DarkPawnWall(), () => new Relief(), () => new Retaliation(),
        };

        /// <summary>
        /// The eight fixed formations, in time order (design doc v0.2 §7 table; v0.3 §7 keeps the times). Squares are laid
        /// out from the King and the board edge farthest from him when each is announced.
        /// </summary>
        public static MusouFormation[] Schedule() => new MusouFormation[]
        {
            new ShieldWall(), new DiagonalCross(), new KnightGap(), new WallBreach(),
            new FourCorners(), new DarkPawnCharge(), new TwinGates(), new LastEscort(),
        };

        static readonly Vector2Int[] AroundEight =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(-1, -1), new Vector2Int(1, -1), new Vector2Int(-1, 1),
        };

        // The fixed formations carry 20–32 pieces each ([제안 - 개발 기본값]; they were 8–14, too few to change the fight
        // against a living floor of up to 40). Pieces past the board's room (MaxAlive) wait their turn.

        /// <summary>2:00 폰 방패벽: 20 pawns in two rows of ten along the edge across from the King, then 4 more behind.</summary>
        class ShieldWall : MusouFormation
        {
            public ShieldWall() { name = "폰 방패벽"; nameEn = "Pawn Shield Wall"; at = 120f; }
            protected override void Lay(MusouDirector d)
            {
                var k = d.King;
                var f = d.FarDir;
                var l = Side(f);
                var edge = Edge(k, f);
                for (int row = 0; row < 2; row++)
                    for (int i = 0; i < 10; i++) Put(PieceType.Pawn, 0, edge - f * row + l * Spread(i, 10), 0.3f * row);
                for (int i = 0; i < 4; i++) Put(PieceType.Pawn, 0, edge + l * Spread(i * 3, 10), 3f);
            }
        }

        /// <summary>4:00 대각 십자: two crosses, each a bishop with 12 pawns on its two diagonals (three out each way) — ahead of
        /// the King, then to his roomier side.</summary>
        class DiagonalCross : MusouFormation
        {
            public DiagonalCross() { name = "대각 십자"; nameEn = "Diagonal Cross"; at = 240f; }
            protected override void Lay(MusouDirector d)
            {
                int n = BoardSlots.Size - 1;
                var k = d.King;
                var l = Side(d.FarDir);
                Vector2Int[] centres = { k + d.FarDir * 5, k + l * (RoomierSide(k, l) * 5) };
                for (int c = 0; c < 2; c++)
                {
                    var at = new Vector2Int(Mathf.Clamp(centres[c].x, 3, n - 3), Mathf.Clamp(centres[c].y, 3, n - 3));
                    float delay = c * 3f;
                    Put(PieceType.Bishop, 0, at, delay);
                    for (int r = 1; r <= 3; r++)
                        foreach (var dir in new[] { new Vector2Int(1, 1), new Vector2Int(-1, -1), new Vector2Int(1, -1), new Vector2Int(-1, 1) })
                            Put(PieceType.Pawn, 0, at + dir * r, delay);
                }
            }
        }

        /// <summary>6:30 기병의 틈: 6 knights and 14 pawns in columns four and five squares to either side of the King, set down
        /// left and right in turn.</summary>
        class KnightGap : MusouFormation
        {
            static readonly int[] Along = { 0, 1, -1, 2, -2, 3, -3, 4 };
            public KnightGap() { name = "기병의 틈"; nameEn = "Knight's Gap"; at = 390f; }
            protected override void Lay(MusouDirector d)
            {
                var k = d.King;
                var f = d.FarDir;
                var l = Side(f);
                for (int i = 0; i < 20; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1, step = i / 2;
                    bool knight = step % 3 == 1;
                    int column = step < 8 ? 4 : 5;
                    Put(knight ? PieceType.Knight : PieceType.Pawn, 0, k + l * (side * column) + f * Along[step % Along.Length], 0.35f * i);
                }
            }
        }

        /// <summary>8:30 성벽 돌파: two rooks four squares out, 21 pawns in three rows of seven behind them.</summary>
        class WallBreach : MusouFormation
        {
            public WallBreach() { name = "성벽 돌파"; nameEn = "Wall Breach"; at = 510f; }
            protected override void Lay(MusouDirector d)
            {
                var k = d.King;
                var f = d.FarDir;
                var l = Side(f);
                Put(PieceType.Rook, 0, k + f * 4 + l * 2);
                Put(PieceType.Rook, 0, k + f * 4 - l * 2);
                for (int row = 5; row <= 7; row++)
                    for (int i = 0; i < 7; i++) Put(PieceType.Pawn, row == 7 ? d.RollTier() : 0, k + f * row + l * Spread(i, 7), 0.4f * (row - 5));
            }
        }

        /// <summary>11:30 체스판 네 귀퉁이: a bishop and 5 pawns in every corner, a knight in the two corners farthest from the
        /// King.</summary>
        class FourCorners : MusouFormation
        {
            public FourCorners() { name = "체스판 네 귀퉁이"; nameEn = "Four Corners"; at = 690f; }
            protected override void Lay(MusouDirector d)
            {
                int n = BoardSlots.Size - 1;
                var k = d.King;
                Vector2Int[] corners = { new Vector2Int(0, 0), new Vector2Int(n, 0), new Vector2Int(0, n), new Vector2Int(n, n) };
                // Farthest first (ties keep the order above).
                for (int i = 1; i < corners.Length; i++)
                    for (int j = i; j > 0 && BoardSlots.Chebyshev(corners[j], k) > BoardSlots.Chebyshev(corners[j - 1], k); j--)
                        (corners[j], corners[j - 1]) = (corners[j - 1], corners[j]);
                for (int i = 0; i < corners.Length; i++)
                {
                    var c = corners[i];
                    var inX = new Vector2Int(c.x == 0 ? 1 : -1, 0);
                    var inY = new Vector2Int(0, c.y == 0 ? 1 : -1);
                    float delay = i * 1.2f;
                    Put(PieceType.Bishop, 0, c, delay);
                    if (i < 2) Put(PieceType.Knight, 0, c + inX + inY, delay);
                    Put(PieceType.Pawn, 0, c + inX, delay);
                    Put(PieceType.Pawn, 0, c + inY, delay);
                    Put(PieceType.Pawn, 0, c + inX * 2, delay);
                    Put(PieceType.Pawn, 0, c + inY * 2, delay);
                    Put(PieceType.Pawn, 0, c + inX * 2 + inY * 2, delay);
                }
            }
        }

        /// <summary>13:30 다크 폰 돌격: 32 dark pawns, eight at a time from the far edge, the near edge and both sides.</summary>
        class DarkPawnCharge : MusouFormation
        {
            public DarkPawnCharge() { name = "다크 폰 돌격"; nameEn = "Dark Pawn Charge"; at = 810f; }
            protected override void Lay(MusouDirector d)
            {
                var k = d.King;
                var f = d.FarDir;
                var l = Side(f);
                int tier = d.DarkTier(-1);
                Vector2Int[] from = { f, f * -1, l, l * -1 };
                for (int wave = 0; wave < from.Length; wave++)
                {
                    var edge = Edge(k, from[wave]);
                    var across = Side(from[wave]);
                    for (int i = 0; i < 8; i++) Put(PieceType.Pawn, tier, edge + across * Spread(i, 8), 2.5f * wave);
                }
            }
        }

        /// <summary>16:30 양쪽 성문: on each side of the King five squares out, a rook ringed by 8 pawns and a knight; a second
        /// rook behind each gate a moment later.</summary>
        class TwinGates : MusouFormation
        {
            public TwinGates() { name = "양쪽 성문"; nameEn = "Twin Gates"; at = 990f; }
            protected override void Lay(MusouDirector d)
            {
                var k = d.King;
                var f = d.FarDir;
                var l = Side(f);
                foreach (int side in new[] { -1, 1 })
                {
                    var g = k + l * (side * 5);
                    float delay = side < 0 ? 0f : 0.6f;
                    Put(PieceType.Rook, 0, g, delay);
                    foreach (var o in AroundEight) Put(PieceType.Pawn, d.RollTier(), g + o, delay);
                    Put(PieceType.Knight, 0, k + l * (side * 3) + f * 2, delay);
                    Put(PieceType.Rook, 0, g + l * side * 2, delay + 4f);
                }
            }
        }

        /// <summary>18:30 최후의 호위: three escorts, each a piece ringed by 8 dark pawns — a rook across from the King, a bishop
        /// to his roomier side, then a rook to the other side.</summary>
        class LastEscort : MusouFormation
        {
            public LastEscort() { name = "최후의 호위"; nameEn = "Last Escort"; at = 1110f; }
            protected override void Lay(MusouDirector d)
            {
                var k = d.King;
                var f = d.FarDir;
                var l = Side(f);
                int tier = d.DarkTier(-1);
                int roomy = RoomierSide(k, l);
                (PieceType type, Vector2Int at, float delay)[] escorts =
                {
                    (PieceType.Rook, k + f * 5, 0f), (PieceType.Bishop, k + l * (roomy * 5), 4f), (PieceType.Rook, k - l * (roomy * 4) + f * 2, 8f),
                };
                foreach (var (type, at, delay) in escorts)
                {
                    Put(type, 0, at, delay);
                    foreach (var o in AroundEight) Put(PieceType.Pawn, tier, at + o, delay);
                }
            }
        }

        static bool IsMinor(EnemyBase e) => e.Type == PieceType.Knight || e.Type == PieceType.Bishop || e.Type == PieceType.Rook;

        /// <summary>폰 전열: a row of pawns along the far edge; done when four in five are taken.</summary>
        class PawnLine : MusouPattern
        {
            public PawnLine() { name = "폰 전열"; nameEn = "Pawn Line"; from = 0f; weight = 1.3f; }
            public override void Begin(MusouDirector d)
            {
                int n = Mathf.Min(14, 5 + Mathf.RoundToInt(d.Minutes * 0.75f));
                foreach (var s in d.EdgeRow(n)) Add(d.Spawn(PieceType.Pawn, d.RollTier(), s));
            }
            public override void Tick(MusouDirector d, float dt) { if (TakenShare >= 0.8f) Done = true; }
        }

        /// <summary>기병 습격: knights one after another; done when all are taken.</summary>
        class KnightRaid : MusouPattern
        {
            int left;
            float timer;
            public KnightRaid() { name = "기병 습격"; nameEn = "Knight Raid"; from = 0.67f; }
            public override void Begin(MusouDirector d) => left = Mathf.Min(4, 1 + Mathf.FloorToInt(d.Minutes / 4f));
            public override void Tick(MusouDirector d, float dt)
            {
                if (left > 0 && (timer -= dt) <= 0f)
                {
                    timer = 0.8f;
                    left--;
                    Add(d.SpawnNear(PieceType.Knight, d.RollTier(0.1f), 4, 8));
                }
                if (left == 0 && MineAlive == 0) Done = true;
            }
        }

        /// <summary>두 개의 성: two rooks, one dark; when the dark one falls, pawns pour out where it stood.</summary>
        class TwinRooks : MusouPattern
        {
            EnemyBase key;
            public TwinRooks() { name = "두 개의 성"; nameEn = "Twin Castles"; from = 1.67f; }
            public override void Begin(MusouDirector d)
            {
                var row = d.EdgeRow(8);
                if (row.Count < 2) { Done = true; return; }
                Add(d.Spawn(PieceType.Rook, d.RollTier(), row[0]));
                key = d.Spawn(PieceType.Rook, d.DarkTier(-1), row[row.Count - 1]);
                Add(key);
                if (key == null) Done = true;
            }
            public override void OnKill(MusouDirector d, EnemyBase e)
            {
                if (e != key) return;
                var at = BoardSlots.ToSquare(e.FlatPos);
                int n = 5 + Mathf.FloorToInt(d.Minutes / 2f);
                for (int i = 0; i < n; i++) d.SpawnAround(PieceType.Pawn, d.RollTier(), at);
                Done = true;
            }
        }

        /// <summary>폰 무더기: a heap of pawns from three edges in quick bursts; done when 70% are taken.</summary>
        class PawnHorde : MusouPattern
        {
            int bursts = 3, perBurst;
            float timer;
            public PawnHorde() { name = "폰 무더기"; nameEn = "Pawn Horde"; from = 2f; weight = 1.2f; }
            public override bool Fits(MusouDirector d) => d.PawnCount < 25;
            public override void Begin(MusouDirector d) => perBurst = Mathf.CeilToInt(Mathf.Min(40, 10 + 1.8f * d.Minutes) / bursts);
            public override void Tick(MusouDirector d, float dt)
            {
                if (bursts > 0 && (timer -= dt) <= 0f)
                {
                    timer = 0.7f;
                    bursts--;
                    foreach (var s in d.EdgeRow(perBurst)) Add(d.Spawn(PieceType.Pawn, d.RollTier(), s));
                }
                if (bursts == 0 && TakenShare >= 0.7f) Done = true;
            }
        }

        /// <summary>
        /// 폰 사이의 기물: with a crowd of pawns on the board, every 5 pawns taken bring a dark knight, then a dark
        /// bishop, then a dark rook.
        /// </summary>
        class HordeEscort : MusouPattern
        {
            static readonly PieceType[] Order = { PieceType.Knight, PieceType.Bishop, PieceType.Rook };
            int next, pawns;
            public HordeEscort() { name = "폰 사이의 기물"; nameEn = "Pieces Among Pawns"; from = 2.33f; weight = 1.5f; }
            public override bool Fits(MusouDirector d) => d.PawnCount >= 12;
            public override void Begin(MusouDirector d) { }
            public override void OnKill(MusouDirector d, EnemyBase e)
            {
                // Several kills in one frame can arrive after the last escort was called (Done is read next Tick).
                if (Done || e.Type != PieceType.Pawn || ++pawns % 5 != 0) return;
                Add(d.SpawnNear(Order[next], d.DarkTier(-1), 3, 7));
                if (++next >= Order.Length) Done = true;
            }
        }

        /// <summary>
        /// 궁정: the dark knight, bishop and rook on the board (set down if missing) hold court; while any of them stands,
        /// the strongest one left calls 2–4 pawns around itself every 6–8 seconds. Done when all three are taken. No queen
        /// comes any more: queens are the scheduled bosses only (5:00 / 10:00 / 15:00), so a random one can't collide with
        /// them (design doc v0.2 §7).
        /// </summary>
        class Court : MusouPattern
        {
            float timer = 3f;
            public Court() { name = "궁정"; nameEn = "The Court"; from = 3f; weight = 1.1f; }
            public override bool Fits(MusouDirector d) => d.EliteMinorCount >= 2 || d.Minutes >= 4f;
            public override void Begin(MusouDirector d)
            {
                bool hasN = false, hasB = false, hasR = false;
                foreach (var e in d.Living())
                {
                    if (e.EliteTier == 0 || !IsMinor(e) || mine.Count >= 3) continue;
                    if (e.Type == PieceType.Knight && !hasN) { hasN = true; Add(e); }
                    else if (e.Type == PieceType.Bishop && !hasB) { hasB = true; Add(e); }
                    else if (e.Type == PieceType.Rook && !hasR) { hasR = true; Add(e); }
                }
                if (!hasN) Add(d.SpawnNear(PieceType.Knight, d.DarkTier(-1)));
                if (!hasB) Add(d.SpawnNear(PieceType.Bishop, d.DarkTier(-1)));
                if (!hasR) Add(d.SpawnNear(PieceType.Rook, d.DarkTier(-1)));
                if (total == 0) Done = true;
            }
            public override void Tick(MusouDirector d, float dt)
            {
                EnemyBase caller = null;
                foreach (var e in mine)
                {
                    if (e == null || e.IsDead) continue;
                    if (caller == null || e.EliteTier > caller.EliteTier ||
                        (e.EliteTier == caller.EliteTier && BoardSlots.Priority(e.Type) > BoardSlots.Priority(caller.Type))) caller = e;
                }
                if (caller == null) { Done = true; return; }
                if ((timer -= dt) > 0f) return;
                timer = Random.Range(6f, 8f);
                int n = Random.Range(2, 5);
                var at = BoardSlots.ToSquare(caller.FlatPos);
                for (int i = 0; i < n; i++) d.SpawnAround(PieceType.Pawn, d.RollTier(), at);
            }
        }

        /// <summary>
        /// Shared plumbing of the playstyle patterns. Gimmick rooks are set at exact points and held by the pattern (no AI
        /// of their own; contact blows only while the pattern drives them with <see cref="EnemyBase.MoveFormation"/>); pawn
        /// guards hold posts until the King comes near; the pattern's own blows go through the normal hit pipeline (a
        /// roll's i-frames avoid them; no perfect dodge, as they come from gimmick rooks). Retiring crumbles the gimmick
        /// rooks (no kill, no reward), clears the warnings and hands every other piece back to the board.
        /// </summary>
        abstract class GimmickPattern : MusouPattern
        {
            readonly List<Telegraph> warnings = new List<Telegraph>();
            protected float age;
            bool retired;

            protected static PlayerController Player => GameManager.Instance.Player;
            protected static float Tile => GameManager.TileSize;
            protected static float Half => GameManager.PlayableHalf;

            /// <summary>A gimmick rook's footprint at the army's current size.</summary>
            protected static float BodyRadius(MusouDirector d) =>
                Tempo.GimmickBaseRadius * Mathf.Min(Tempo.EmpowerSizeCap, d.SizeMult) * Tempo.GimmickSize;

            protected static Vector3 OnBoard(Vector3 p) => new Vector3(Mathf.Clamp(p.x, -Half, Half), 0f, Mathf.Clamp(p.z, -Half, Half));

            /// <summary>The centre coordinate of the square line holding coordinate <paramref name="a"/> (either axis).</summary>
            protected static float SquareLine(float a)
            {
                int n = BoardSlots.Size;
                return (Mathf.Clamp(Mathf.FloorToInt(a / Tile + n * 0.5f), 0, n - 1) - (n - 1) * 0.5f) * Tile;
            }

            /// <summary>A gimmick rook at <paramref name="p"/>, health × <paramref name="health"/>, held still (null: the board is full).</summary>
            protected EnemyBase Gimmick(MusouDirector d, Vector3 p, float health = 1f)
            {
                p = OnBoard(p);
                var e = d.Spawn(PieceType.Rook, 0, BoardSlots.ToSquare(p), true);
                if (e == null) return null;
                e.transform.position = p;
                if (health != 1f) e.ScaleHealth(health);
                e.BeginFormationMotion();
                Add(e);
                return e;
            }

            /// <summary>A pawn guard at <paramref name="p"/>, holding its post (<see cref="HoldGuard"/>).</summary>
            protected EnemyBase Guard(MusouDirector d, Vector3 p)
            {
                p = OnBoard(p);
                var e = d.Spawn(PieceType.Pawn, d.RollTier(), BoardSlots.ToSquare(p));
                if (e == null) return null;
                e.transform.position = p;
                e.BeginFormationMotion();
                Add(e);
                return e;
            }

            /// <summary>Keeps a guard at its post until the King comes within <see cref="Tempo.GuardAggroSquares"/> (or it is
            /// struck, which releases it on its own): from then on it fights as usual.</summary>
            protected static void HoldGuard(EnemyBase g, Vector3 post, float dt)
            {
                if (g == null || g.IsDead) return;
                float aggro = Tempo.GuardAggroSquares * Tile;
                if ((Player.FlatPos - g.FlatPos).sqrMagnitude <= aggro * aggro) g.EndFormationMotion();
                else g.MoveFormation(OnBoard(post), Tempo.GuardSpeed, dt);
            }

            /// <summary>A pattern blow on the King: <see cref="Tempo.RookDashDamage"/> × <paramref name="mult"/> × the army's attack.</summary>
            protected static void Strike(MusouDirector d, EnemyBase source, float mult)
            {
                var p = Player;
                if (p == null || p.IsDead || source == null || source.IsDead) return;
                p.TakeHitFrom(source, Tempo.RookDashDamage * mult * d.DamageBoost, Tempo.ContactPoise);
            }

            /// <summary>A source fell: its guards are taken at once (their experience paid) in a burst where it stood.</summary>
            protected static void Rout(List<EnemyBase> guards, Vector3 at)
            {
                Vfx.GroundImpact(at, Tile, 1.3f);
                foreach (var g in guards)
                    if (g != null && !g.IsDead) g.TakeAuraDamage(g.Health + 1f, at);
            }

            /// <summary>A whole rank or file lit by a firing lane, from <paramref name="from"/> one <paramref name="step"/> at a time.</summary>
            protected static void LaneBlast(Vector2Int from, Vector2Int step)
            {
                for (var s = from; BoardSlots.OnBoard(s); s += step)
                    Effects.Shockwave(BoardSlots.Center(s), Tile * 0.45f, Vfx.Ember, 0.35f);
            }

            /// <summary>A gimmick rook leaves the board before the pattern ends (no kill, no reward).</summary>
            protected void Crumble(EnemyBase e)
            {
                mine.Remove(e);
                if (e != null && !e.IsDead) GameManager.Instance.VanishEnemy(e);
            }

            protected Telegraph Warn(Telegraph t)
            {
                warnings.Add(t);
                return t;
            }

            protected void Drop(ref Telegraph t)
            {
                if (t != null)
                {
                    warnings.Remove(t);
                    t.Release();
                }
                t = null;
            }

            public override void Retire()
            {
                if (retired) return;
                retired = true;
                foreach (var w in warnings) if (w != null) w.Release();
                warnings.Clear();
                foreach (var e in mine)
                {
                    if (e == null || e.IsDead) continue;
                    if (e.IsFormationGimmick) GameManager.Instance.VanishEnemy(e);
                    else e.EndFormationMotion();
                }
            }
        }

        /// <summary>
        /// 돌격 차선 (dodge): waves of gimmick rooks line up on a board edge with their whole ranks or files lit, then
        /// charge straight across at <see cref="Tempo.ChargeSpeed"/> and crumble on the far side. Every wave takes the
        /// King's own lane (charging from the far side of him) and leaves one lane beside him open; waves alternate ranks
        /// and files. A rook cut down before it charges takes its lane with it.
        /// </summary>
        class ChargeLanes : GimmickPattern
        {
            sealed class Lane
            {
                public EnemyBase rook;
                public Vector3 end;
                public Telegraph warning;
                public float fireAt, warnFor;
                public bool charging;
            }

            readonly List<Lane> lanes = new List<Lane>();
            int waves, wave;
            float share;
            Vector2Int first;
            public ChargeLanes() { name = "돌격 차선 · 불 꺼진 줄로 비켜서라"; nameEn = "Charge Lanes · Step into an unlit lane"; }
            public override bool PlacingSpawns => age < Tempo.Warning;

            public override void Begin(MusouDirector d)
            {
                bool late = d.Elapsed >= Tempo.LateAt;
                waves = late ? Tempo.LateChargeWaves : Tempo.ChargeWaves;
                share = late ? Tempo.LateChargeShare : Tempo.ChargeShare;
                first = d.FarDir;
                Wave(d, Tempo.Warning);
            }

            void Wave(MusouDirector d, float warnFor)
            {
                int n = BoardSlots.Size;
                var dir = wave % 2 == 0 ? first : new Vector2Int(-first.y, first.x);
                wave++;
                bool alongX = dir.x != 0;
                var k = d.King;
                int own = alongX ? k.y : k.x;
                int open = own + (Random.value < 0.5f ? 1 : -1);
                if (open < 0 || open >= n) open = own == 0 ? 1 : own - 1;
                var pool = new List<int>();
                for (int i = 0; i < n; i++) if (i != own && i != open) pool.Add(i);
                var chosen = new List<int> { own };
                int count = Mathf.Max(1, Mathf.RoundToInt(n * share));
                while (chosen.Count < count && pool.Count > 0)
                {
                    int j = Random.Range(0, pool.Count);
                    chosen.Add(pool[j]);
                    pool.RemoveAt(j);
                }
                var axis = new Vector3(dir.x, 0f, dir.y);
                var across = alongX ? Vector3.forward : Vector3.right;
                foreach (int lane in chosen)
                {
                    // The King's own lane charges from the far side of him (the longest look at it); the others either way.
                    int sign = lane == own ? (Vector3.Dot(d.KingPosition, axis) >= 0f ? 1 : -1) : (Random.value < 0.5f ? 1 : -1);
                    var v = axis * sign;
                    var line = across * ((lane - (n - 1) * 0.5f) * Tile);
                    var rook = Gimmick(d, line - v * Half);
                    if (rook == null) continue;
                    lanes.Add(new Lane
                    {
                        rook = rook, end = line + v * Half, fireAt = age + warnFor, warnFor = warnFor,
                        warning = Warn(Telegraph.Line(rook.FlatPos, v, Half * 2f, Tile, warnFor)),
                    });
                }
            }

            public override void Tick(MusouDirector d, float dt)
            {
                age += dt;
                if (wave < waves && age >= Tempo.Warning + wave * Tempo.ChargeEvery - Tempo.ChargeWarn) Wave(d, Tempo.ChargeWarn);
                float crossing = Half * 2f / Tempo.ChargeSpeed + 2f;
                for (int i = lanes.Count - 1; i >= 0; i--)
                {
                    var l = lanes[i];
                    if (l.rook == null || l.rook.IsDead)
                    {
                        Drop(ref l.warning);
                        lanes.RemoveAt(i);
                        continue;
                    }
                    if (!l.charging)
                    {
                        float left = l.fireAt - age;
                        if (left > 0f)
                        {
                            if (l.warning != null) l.warning.SetTiming(1f - left / l.warnFor, left);
                            continue;
                        }
                        Drop(ref l.warning);
                        l.charging = true;
                    }
                    l.rook.MoveFormation(l.end, Tempo.ChargeSpeed, dt);
                    if ((l.rook.FlatPos - l.end).sqrMagnitude < 0.04f || age >= l.fireAt + crossing)
                    {
                        Crumble(l.rook);
                        lanes.RemoveAt(i);
                    }
                }
                if ((wave >= waves && lanes.Count == 0) || age >= Tempo.MaxMotionTime) Done = true;
            }
        }

        /// <summary>
        /// 포대 (break the source while dodging): fortified cannon rooks ride the board edges — one on the edge across from
        /// the King, one on his roomier side, from <see cref="Tempo.LateAt"/> a third on the other side — each with pawn
        /// guards. A cannon reloads, slides along its edge after the King, locks onto its square, lights the whole rank or
        /// file and fires down it. Cutting a cannon down silences it and routs its guards (taken at once, experience paid);
        /// all cannons down ends the pattern early. After <see cref="Tempo.BatteryTime"/> the cannons crumble and the
        /// guards stay on the board.
        /// </summary>
        class Battery : GimmickPattern
        {
            sealed class Cannon
            {
                public EnemyBase rook;
                public Vector3 inward, along, last;
                public Vector2Int lane;
                public Telegraph warning;
                public float timer;
                public int phase;   // 0 reloading, 1 tracking the King, 2 aiming down the locked lane
                public bool fallen;
                public readonly List<EnemyBase> guards = new List<EnemyBase>();
                public readonly List<int> posts = new List<int>();
            }

            // Guard posts around a cannon, in squares: (into the board, along its edge).
            static readonly Vector2[] Posts =
            {
                new Vector2(0.7f, -1.2f), new Vector2(0.7f, 1.2f), new Vector2(1.6f, -0.9f), new Vector2(1.6f, 0.9f),
                new Vector2(2.4f, 0f), new Vector2(0.3f, -2f), new Vector2(0.3f, 2f),
            };

            readonly List<Cannon> cannons = new List<Cannon>();
            public Battery() { name = "포대 · 대포 룩을 베어 침묵시켜라"; nameEn = "Battery · Cut down the cannon Rooks"; }

            public override void Begin(MusouDirector d)
            {
                bool late = d.Elapsed >= Tempo.LateAt;
                int guards = late ? Tempo.LateGuards : Tempo.Guards;
                var far = d.FarDir;
                var farV = new Vector3(far.x, 0f, far.y);
                var sideV = new Vector3(-far.y, 0f, far.x);
                int roomy = Vector3.Dot(d.KingPosition, sideV) > 0f ? -1 : 1;
                Vector3[] inwards = { -farV, -sideV * roomy, sideV * roomy };
                int count = Mathf.Min(inwards.Length, late ? Tempo.LateCannons : Tempo.Cannons);
                for (int i = 0; i < count; i++)
                {
                    var c = new Cannon { inward = inwards[i], along = new Vector3(-inwards[i].z, 0f, inwards[i].x) };
                    // Set down a few squares off the King's line, toward the middle of its edge: the first shot needs tracking.
                    float a = Vector3.Dot(d.KingPosition, c.along);
                    a -= (a >= 0f ? 1f : -1f) * Tempo.BatteryOffsetSquares * Tile;
                    c.rook = Gimmick(d, Rail(c, a), Tempo.SourceHealth);
                    if (c.rook == null) continue;
                    c.last = c.rook.FlatPos;
                    // Reload first: the first lanes light up as the banner's count runs out, one cannon after another.
                    c.timer = Mathf.Max(0f, Tempo.Warning - Tempo.BatteryTrack) + i * Tempo.BatteryStagger;
                    for (int g = 0; g < guards && g < Posts.Length; g++)
                    {
                        var e = Guard(d, Post(c, g));
                        if (e == null) continue;
                        c.guards.Add(e);
                        c.posts.Add(g);
                    }
                    cannons.Add(c);
                }
                if (cannons.Count == 0) Done = true;
            }

            /// <summary>The point on the cannon's edge at coordinate <paramref name="a"/> along it (kept on the squares' lines).</summary>
            static Vector3 Rail(Cannon c, float a)
            {
                float lim = (BoardSlots.Size - 1) * 0.5f * Tile;
                return -c.inward * Half + c.along * Mathf.Clamp(a, -lim, lim);
            }

            static Vector3 Post(Cannon c, int i) => c.last + (c.inward * Posts[i].x + c.along * Posts[i].y) * Tile;

            static void Slide(Cannon c, float a, float dt)
            {
                c.rook.transform.position = Vector3.MoveTowards(c.rook.FlatPos, Rail(c, SquareLine(a)), Tempo.BatterySlide * dt);
            }

            public override void Tick(MusouDirector d, float dt)
            {
                age += dt;
                if (age >= Tempo.BatteryTime) { Done = true; return; }
                bool standing = false;
                foreach (var c in cannons)
                {
                    if (c.fallen) continue;
                    if (c.rook == null || c.rook.IsDead)
                    {
                        // Silenced: its guards break and are taken at once.
                        c.fallen = true;
                        Drop(ref c.warning);
                        Rout(c.guards, c.last);
                        continue;
                    }
                    standing = true;
                    c.last = c.rook.FlatPos;
                    for (int g = 0; g < c.guards.Count; g++) HoldGuard(c.guards[g], Post(c, c.posts[g]), dt);
                    c.timer -= dt;
                    switch (c.phase)
                    {
                        case 0:
                            if (c.timer > 0f) break;
                            c.phase = 1;
                            c.timer = Tempo.BatteryTrack;
                            break;
                        case 1:
                            Slide(c, Vector3.Dot(Player.FlatPos, c.along), dt);
                            if (c.timer > 0f) break;
                            c.phase = 2;
                            c.timer = Tempo.BatteryAim;
                            c.lane = BoardSlots.ToSquare(c.rook.FlatPos);
                            c.warning = Warn(Telegraph.Line(BoardSlots.Center(c.lane), c.inward, (BoardSlots.Size - 1) * Tile, Tile, Tempo.BatteryAim));
                            break;
                        default:
                            Slide(c, Vector3.Dot(BoardSlots.Center(c.lane), c.along), dt);
                            if (c.warning != null) c.warning.SetTiming(1f - c.timer / Tempo.BatteryAim, Mathf.Max(0f, c.timer));
                            if (c.timer > 0f) break;
                            Drop(ref c.warning);
                            var step = new Vector2Int(Mathf.RoundToInt(c.inward.x), Mathf.RoundToInt(c.inward.z));
                            var k = d.King;
                            if (step.x != 0 ? k.y == c.lane.y : k.x == c.lane.x) Strike(d, c.rook, Tempo.BatteryLaneDamage);
                            LaneBlast(c.lane, step);
                            Sfx.Play("PAT_CannonFire", c.rook.FlatPos);
                            Vfx.Dust(c.rook.FlatPos + c.inward * (Tile * 0.6f), 0.8f);
                            c.phase = 0;
                            c.timer = Tempo.BatteryReload;
                            break;
                    }
                }
                if (standing) return;
                GameManager.Instance.ShowBanner(Loc.T("포대 격파  ·  호위병이 무너졌다", "Battery Destroyed  ·  The guards have fallen"));
                Done = true;
            }
        }

        /// <summary>
        /// 포격 (keep moving, or break the source): a fortified spotter tower stands in the board corner farthest from the
        /// King with pawn guards; while it stands, shells fall on a square and its four neighbours, aimed where the King is
        /// heading (<see cref="Tempo.BombardLead"/>) with some scatter, faster as the run goes on. Taking the tower stops the
        /// shelling at once and routs its guards (taken, experience paid). After <see cref="Tempo.BombardTime"/> the tower
        /// crumbles and the guards stay on the board.
        /// </summary>
        class Bombardment : GimmickPattern
        {
            sealed class Shell
            {
                public Vector2Int square;
                public Telegraph warning;
                public float landAt;
            }

            // Guard posts around the tower, in squares into the board along x and z from its corner.
            static readonly Vector2[] Posts =
            {
                new Vector2(1.3f, 0f), new Vector2(0f, 1.3f), new Vector2(1.2f, 1.2f), new Vector2(2.3f, 0.7f),
                new Vector2(0.7f, 2.3f), new Vector2(2.2f, 2.2f), new Vector2(3.2f, 0f), new Vector2(0f, 3.2f),
            };

            readonly List<Shell> shells = new List<Shell>();
            readonly List<EnemyBase> guards = new List<EnemyBase>();
            readonly List<int> posts = new List<int>();
            EnemyBase tower;
            Vector3 towerAt, inX, inZ, lastKing, kingVelocity;
            float next, every;
            public Bombardment() { name = "포격 · 구석의 관측탑을 부숴라"; nameEn = "Bombardment · Smash the corner watchtower"; }

            public override void Begin(MusouDirector d)
            {
                int n = BoardSlots.Size - 1;
                var k = d.King;
                var corner = Vector2Int.zero;
                int best = -1;
                foreach (var c in new[] { new Vector2Int(0, 0), new Vector2Int(n, 0), new Vector2Int(0, n), new Vector2Int(n, n) })
                {
                    int far = BoardSlots.Chebyshev(c, k);
                    if (far <= best) continue;
                    best = far;
                    corner = c;
                }
                towerAt = BoardSlots.Center(corner);
                inX = new Vector3(corner.x == 0 ? 1f : -1f, 0f, 0f);
                inZ = new Vector3(0f, 0f, corner.y == 0 ? 1f : -1f);
                tower = Gimmick(d, towerAt, Tempo.SourceHealth);
                if (tower == null) { Done = true; return; }
                int count = (d.Elapsed >= Tempo.LateAt ? Tempo.LateGuards : Tempo.Guards) + 1;
                for (int g = 0; g < count && g < Posts.Length; g++)
                {
                    var e = Guard(d, Post(g));
                    if (e == null) continue;
                    guards.Add(e);
                    posts.Add(g);
                }
                every = Mathf.Lerp(Tempo.BombardEvery, Tempo.LateBombardEvery, d.Elapsed / MusouDirector.Duration);
                next = Mathf.Max(0f, Tempo.Warning - Tempo.BombardWarn);   // the first shell lands as the banner's count runs out
                lastKing = d.KingPosition;
            }

            Vector3 Post(int i) => towerAt + (inX * Posts[i].x + inZ * Posts[i].y) * Tile;

            /// <summary>Whether a blast at <paramref name="c"/> lights square <paramref name="s"/>: the rule
            /// <see cref="Telegraph.Area(Vector3, float, float)"/> lights its squares by.</summary>
            static bool Covers(Vector3 c, float radius, Vector2Int s)
            {
                Vector3 sc = BoardSlots.Center(s);
                float h = Tile * 0.5f, reach = radius * 0.85f;
                float dx = Mathf.Max(0f, Mathf.Abs(c.x - sc.x) - h), dz = Mathf.Max(0f, Mathf.Abs(c.z - sc.z) - h);
                return dx * dx + dz * dz <= reach * reach;
            }

            public override void Tick(MusouDirector d, float dt)
            {
                age += dt;
                var kp = d.KingPosition;
                if (dt > 0f) kingVelocity = Vector3.Lerp(kingVelocity, (kp - lastKing) / dt, 1f - Mathf.Exp(-4f * dt));
                lastKing = kp;
                if (tower == null || tower.IsDead)
                {
                    Rout(guards, towerAt);
                    GameManager.Instance.ShowBanner(Loc.T("관측탑 격파  ·  포격이 멎었다", "Watchtower Destroyed  ·  The shelling stops"));
                    Done = true;
                    return;
                }
                for (int g = 0; g < guards.Count; g++) HoldGuard(guards[g], Post(posts[g]), dt);
                float radius = Tempo.BombardRadiusSquares * Tile;
                if (age < Tempo.BombardTime && age >= next)
                {
                    next += every;
                    var scatter = Random.insideUnitCircle * (Tempo.BombardScatterSquares * Tile);
                    var sq = BoardSlots.ToSquare(kp + kingVelocity * Tempo.BombardLead + new Vector3(scatter.x, 0f, scatter.y));
                    shells.Add(new Shell
                    {
                        square = sq, landAt = age + Tempo.BombardWarn,
                        warning = Warn(Telegraph.Area(BoardSlots.Center(sq), radius, Tempo.BombardWarn)),
                    });
                    Sfx.Play("PAT_ShellIncoming", BoardSlots.Center(sq));   // over the warning, at the landing square
                }
                for (int i = shells.Count - 1; i >= 0; i--)
                {
                    var s = shells[i];
                    float left = s.landAt - age;
                    if (left > 0f)
                    {
                        if (s.warning != null) s.warning.SetTiming(1f - left / Tempo.BombardWarn, left);
                        continue;
                    }
                    Drop(ref s.warning);
                    var c = BoardSlots.Center(s.square);
                    if (Covers(c, radius, d.King)) Strike(d, tower, Tempo.BombardDamage);
                    Vfx.GroundImpact(c, radius, 0.7f, true, false);
                    shells.RemoveAt(i);
                }
                if (age >= Tempo.BombardTime && shells.Count == 0) Done = true;
            }
        }

        /// <summary>
        /// 균열 성벽 (punch through): a solid ring of gimmick rooks lands around the King (centred on him as the warning runs
        /// out, a square off the edge at most; where it runs off the board, the edge closes it) and creeps inward until its
        /// bodies touch, then the whole inside is lit and crushed. Its strong rooks are fortified; a marked segment of
        /// <see cref="Tempo.BreachWeak"/> gold-glowing rooks facing the open board is brittle — cut it and step out before
        /// the crush. Once the King stands outside, the ring crumbles.
        /// </summary>
        class BreachRing : GimmickPattern
        {
            static readonly Color Crack = new Color(1f, 0.72f, 0.25f) * 2f;
            readonly List<EnemyBase> rooks = new List<EnemyBase>();
            Vector3 center;
            float radius, closed, body, crushLeft = -1f, outside;
            int count, firstWeak;
            Telegraph warning;
            Vector2Int warnedAt = new Vector2Int(-1, -1);
            bool landed;
            public BreachRing() { name = "균열 성벽 · 금빛 룩을 깨고 빠져나가라"; nameEn = "Cracked Ring · Break the golden Rook to escape"; }
            public override bool PlacingSpawns => !landed;

            public override void Begin(MusouDirector d)
            {
                body = BodyRadius(d);
                radius = Tempo.BreachRadiusSquares * Tile;
                float spacing = body * 2f + Player.Radius * 2f * Tempo.BreachGap;
                count = Mathf.Max(8, Mathf.CeilToInt(2f * Mathf.PI * radius / spacing));
                closed = Mathf.Min(radius, count * (body * 2f + Tempo.SpacingMargin) / (2f * Mathf.PI));
                // The weak segment faces the open board (the King's longest way out).
                var far = d.FarDir;
                firstWeak = Mathf.RoundToInt(Mathf.Atan2(far.y, far.x) / (2f * Mathf.PI / count) - (Tempo.BreachWeak - 1) * 0.5f);
                Aim(d);
            }

            Vector3 Slot(int i, float r)
            {
                float a = i * 2f * Mathf.PI / count;
                return center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            }

            bool IsWeak(int i) => ((i - firstWeak) % count + count) % count < Tempo.BreachWeak;

            /// <summary>Centres the ring on the King (a square off the edge at most) and lays its warning out again.</summary>
            void Aim(MusouDirector d)
            {
                var k = d.King;
                if (k == warnedAt) return;
                warnedAt = k;
                float lim = Half - Tile;
                var p = d.KingPosition;
                center = new Vector3(Mathf.Clamp(p.x, -lim, lim), 0f, Mathf.Clamp(p.z, -lim, lim));
                var marks = new List<Vector2Int>();
                for (int i = 0; i < count; i++)
                {
                    var s = BoardSlots.ToSquare(OnBoard(Slot(i, radius)));
                    if (!marks.Contains(s)) marks.Add(s);
                }
                Drop(ref warning);
                warning = Warn(Telegraph.Squares(marks, Tempo.Warning, k));
            }

            /// <summary>Slots on the board first, then the ones the edge clamps, each only where it fits beside those set.</summary>
            void Land(MusouDirector d)
            {
                var placed = new List<Vector3>();
                float apart = body * 2f + Tempo.SpacingMargin;
                for (int i = 0; i < count; i++) rooks.Add(null);
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < count; i++)
                    {
                        var p = Slot(i, radius);
                        var at = OnBoard(p);
                        if (((at - p).sqrMagnitude < 0.0001f) != (pass == 0)) continue;
                        bool fits = true;
                        foreach (var q in placed) if ((q - at).sqrMagnitude < apart * apart) { fits = false; break; }
                        if (!fits) continue;
                        placed.Add(at);
                        rooks[i] = Gimmick(d, at, IsWeak(i) ? Tempo.BreachWeakHealth : Tempo.BreachStrongHealth);
                    }
            }

            public override void Tick(MusouDirector d, float dt)
            {
                age += dt;
                if (!landed)
                {
                    Aim(d);
                    if (warning != null) warning.SetTiming(Mathf.Clamp01(age / Tempo.Warning), Mathf.Max(0f, Tempo.Warning - age));
                    if (age < Tempo.Warning) return;
                    Drop(ref warning);
                    Land(d);
                    landed = true;
                }
                if (MineAlive == 0 || age >= Tempo.MaxMotionTime) { Done = true; return; }
                for (int i = 0; i < count; i++)
                    if (rooks[i] != null && !rooks[i].IsDead && IsWeak(i)) rooks[i].SetGlow(Crack);

                // Out through the breach (or never inside): the ring has nothing left to hold.
                float kd = (d.KingPosition - center).magnitude;
                outside = kd > radius + body ? outside + dt : 0f;
                if (outside >= Tempo.BreachOutside)
                {
                    GameManager.Instance.ShowBanner(Loc.T("포위 돌파", "Siege Broken"));
                    Done = true;
                    return;
                }

                if (crushLeft < 0f)
                {
                    radius = Mathf.Max(closed, radius - Tempo.BreachCloseSpeed * dt);
                    if (radius <= closed)
                    {
                        crushLeft = Tempo.BreachCrushWarn;
                        warning = Warn(Telegraph.Area(center, radius - body, Tempo.BreachCrushWarn));
                    }
                }
                else
                {
                    crushLeft -= dt;
                    if (warning != null) warning.SetTiming(1f - crushLeft / Tempo.BreachCrushWarn, Mathf.Max(0f, crushLeft));
                    if (crushLeft <= 0f)
                    {
                        Drop(ref warning);
                        EnemyBase by = null;
                        foreach (var e in rooks) if (e != null && !e.IsDead) { by = e; break; }
                        if (kd < radius - body * 0.5f) Strike(d, by, Tempo.BreachCrushDamage);
                        Vfx.GroundImpact(center, radius, 1.3f, true);
                        Done = true;
                        return;
                    }
                }
                for (int i = 0; i < count; i++)
                    if (rooks[i] != null && !rooks[i].IsDead) rooks[i].MoveFormation(OnBoard(Slot(i, radius)), Tempo.SlotSpeed, dt);
            }
        }

        /// <summary>A compact pawn mob appears on one warned side, then chases together with ordinary pawn AI.</summary>
        class PackedHorde : MusouPattern
        {
            readonly List<Vector3> positions = new List<Vector3>();
            Telegraph warning;
            float age;
            bool spawned;
            public PackedHorde() { name = "호드 · 무더기 돌격"; nameEn = "Horde · Mass Charge"; }
            public override bool PlacingSpawns => !spawned;

            public override void Begin(MusouDirector d)
            {
                int count = Mathf.Min(MusouDirector.MaxAlive - d.Alive, Mathf.RoundToInt(Mathf.Lerp(Tempo.HordeMin,
                    Tempo.HordeMax, Mathf.InverseLerp(Tempo.HordeFrom, Tempo.HordeFullAt, d.Elapsed))));
                var far = d.FarDir;
                var forward = new Vector3(far.x, 0f, far.y);
                var side = new Vector3(-far.y, 0f, far.x);
                float step = GameManager.TileSize * Tempo.HordePackingSquares;
                float edge = GameManager.PlayableHalf - step;
                var marks = new List<Vector2Int>();
                for (int i = 0; i < count; i++)
                {
                    var p = forward * (edge - i / Tempo.HordeColumns * step)
                        + side * ((i % Tempo.HordeColumns - (Tempo.HordeColumns - 1) * 0.5f) * step);
                    var jitter = Random.insideUnitCircle * (GameManager.TileSize * Tempo.HordeJitterSquares);
                    p += new Vector3(jitter.x, 0f, jitter.y);
                    positions.Add(p);
                    var sq = BoardSlots.ToSquare(p);
                    if (!marks.Contains(sq)) marks.Add(sq);
                }
                if (marks.Count > 0) warning = Telegraph.Squares(marks, Tempo.Warning, marks[0]);
                else Done = true;
            }

            public override void Tick(MusouDirector d, float dt)
            {
                age += dt;
                if (!spawned)
                {
                    if (warning != null) warning.SetTiming(Mathf.Clamp01(age / Tempo.Warning), Mathf.Max(0f, Tempo.Warning - age));
                    if (age < Tempo.Warning) return;
                    Retire();
                    for (int i = 0; i < positions.Count && !d.AtCapacity; i++)
                    {
                        int tier = d.Elapsed >= Tempo.HordeDarkAt && i % Tempo.HordeDarkEvery == 0 ? d.DarkTier() : 0;
                        var e = d.Spawn(PieceType.Pawn, tier, BoardSlots.ToSquare(positions[i]));
                        if (e != null) { e.transform.position = positions[i]; Add(e); }
                    }
                    spawned = true;
                    Done = true;
                }
            }

            public override void Retire()
            {
                if (warning != null) warning.Release();
                warning = null;
            }
        }

        /// <summary>정예: one to three strong dark pieces; done when all are taken.</summary>
        class EliteFew : MusouPattern
        {
            public EliteFew() { name = "정예"; nameEn = "Elites"; from = 4f; weight = 0.9f; }
            public override void Begin(MusouDirector d)
            {
                int n = Random.Range(1, 3 + d.Era / 2);
                for (int i = 0; i < n; i++)
                {
                    var t = Random.value < 0.4f ? PieceType.Rook : Random.value < 0.5f ? PieceType.Bishop : PieceType.Knight;
                    Add(d.SpawnNear(t, d.DarkTier(), 5, 9));
                }
            }
            public override void Tick(MusouDirector d, float dt) { if (MineAlive == 0) Done = true; }
        }

        /// <summary>대각 포화: bishops on the four diagonals around the King; done when all are taken.</summary>
        class BishopCorners : MusouPattern
        {
            public BishopCorners() { name = "대각 포화"; nameEn = "Diagonal Barrage"; from = 3.33f; weight = 0.8f; }
            public override void Begin(MusouDirector d)
            {
                var k = d.King;
                foreach (var dir in new[] { new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1) })
                    for (int r = 5; r >= 3; r--)
                    {
                        var s = k + dir * r;
                        if (!d.IsFree(s)) continue;
                        Add(d.Spawn(PieceType.Bishop, d.RollTier(0.15f), s));
                        break;
                    }
                if (total == 0) Done = true;
            }
            public override void Tick(MusouDirector d, float dt) { if (MineAlive == 0) Done = true; }
        }

        /// <summary>기병대: a stream of knights; done when four in five are taken.</summary>
        class KnightSwarm : MusouPattern
        {
            int left;
            float timer;
            public KnightSwarm() { name = "기병대"; nameEn = "Cavalry"; from = 6f; weight = 0.9f; }
            public override void Begin(MusouDirector d) => left = 6 + Mathf.FloorToInt(d.Minutes / 2.67f);
            public override void Tick(MusouDirector d, float dt)
            {
                if (left > 0 && (timer -= dt) <= 0f)
                {
                    timer = 1f;
                    left--;
                    Add(d.SpawnNear(PieceType.Knight, d.RollTier(), 4, 9));
                }
                if (left == 0 && TakenShare >= 0.8f) Done = true;
            }
        }

        /// <summary>흑색 물결: twenty seconds of pieces pouring in; done when it has ended and 60% are taken.</summary>
        class BlackTide : MusouPattern
        {
            float left = 20f, timer;
            public BlackTide() { name = "흑색 물결"; nameEn = "Black Tide"; from = 8f; weight = 0.8f; }
            public override void Begin(MusouDirector d) { }
            public override void Tick(MusouDirector d, float dt)
            {
                if (left > 0f)
                {
                    left -= dt;
                    if ((timer -= dt) <= 0f)
                    {
                        timer = Mathf.Max(0.3f, 1.2f - d.Minutes / 26.7f);
                        Add(d.SpawnNear(d.RollType(), d.RollTier(), 4, 9));
                    }
                    return;
                }
                if (TakenShare >= 0.6f) Done = true;
            }
        }

        /// <summary>다크 폰 벽: a wall of dark pawns along the far edge; done when four in five are taken.</summary>
        class DarkPawnWall : MusouPattern
        {
            public DarkPawnWall() { name = "다크 폰 벽"; nameEn = "Dark Pawn Wall"; from = 6.67f; weight = 0.9f; }
            public override void Begin(MusouDirector d)
            {
                int n = 8 + Mathf.Min(6, d.Era * 2);
                foreach (var s in d.EdgeRow(n)) Add(d.Spawn(PieceType.Pawn, d.DarkTier(Random.value < 0.3f ? 0 : -1), s));
            }
            public override void Tick(MusouDirector d, float dt) { if (TakenShare >= 0.8f) Done = true; }
        }

        /// <summary>구원군: the board nearly cleared — a mixed army comes to its aid; done when 70% are taken.</summary>
        class Relief : MusouPattern
        {
            public Relief() { name = "구원군"; nameEn = "Relief Force"; from = 5.33f; weight = 2f; }
            public override bool Fits(MusouDirector d) => d.Alive <= 3;
            public override void Begin(MusouDirector d)
            {
                int n = 8 + Mathf.RoundToInt(d.Minutes * 0.75f);
                for (int i = 0; i < n; i++) Add(d.SpawnNear(d.RollType(), d.RollTier(0.1f), 4, 9));
            }
            public override void Tick(MusouDirector d, float dt) { if (TakenShare >= 0.7f) Done = true; }
        }

        /// <summary>
        /// 보복: few pawns but a strong piece standing — when that piece falls, pawns pour out where it stood (five, more
        /// as time goes on).
        /// </summary>
        class Retaliation : MusouPattern
        {
            EnemyBase key;
            public Retaliation() { name = "보복"; nameEn = "Retaliation"; from = 1.33f; weight = 1.2f; }
            public override bool Fits(MusouDirector d) =>
                d.PawnCount <= 4 && d.RookOrBishopCount >= 1;
            public override void Begin(MusouDirector d)
            {
                foreach (var e in d.Living())
                    if ((e.Type == PieceType.Rook || e.Type == PieceType.Bishop) && (key == null || e.EliteTier > key.EliteTier)) key = e;
                if (key == null) Done = true;
            }
            public override void Tick(MusouDirector d, float dt) { if (key == null) Done = true; }
            public override void OnKill(MusouDirector d, EnemyBase e)
            {
                if (e != key) return;
                var at = BoardSlots.ToSquare(e.FlatPos);
                int n = 5 + Mathf.FloorToInt(d.Minutes / 2.67f);
                for (int i = 0; i < n; i++) d.SpawnAround(PieceType.Pawn, d.RollTier(), at);
                Done = true;
            }
        }
    }
}
