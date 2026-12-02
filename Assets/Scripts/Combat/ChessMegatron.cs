using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 체스메가트론 (boss): a colossus built of black pawns only, three squares by three, standing on four legs — the King
    /// can walk under it (only its feet block him). Every attack strikes whole squares, shown on the board before they
    /// land. Below half health it promotes (a crown of pawns grows on its head): its attacks strike wider and it gains a
    /// two-armed sweep, a queen's lines and a storm of thrown pawns. The body is procedural (ChessMegatron.Rig).
    /// <list type="bullet">
    /// <item>Facing: the boss settles onto a square and squares up to one of the four board directions before most
    /// attacks, so "ahead" and "beside" are board squares. It only attacks what is roughly in front of it — slipping to
    /// its side or behind buys time while it turns.</item>
    /// <item>Reading it: big attacks hold their raised pose for a random moment (the telegraph keeps filling); the smash
    /// re-aims its second fist at where the King is by then; staying under its body for 1.5 s makes it sit down on him;
    /// now and then it leaps to the middle and sweeps the whole board with both arms (only under its body is safe).</item>
    /// </list>
    /// </summary>
    public partial class ChessMegatron : EnemyBase
    {
        public enum Pattern { Charge, Smash, Sweep, Drop, Sit, Wheel, Promotion, DoubleSweep, QueenLines, Storm, PawnWall, Prison }

        public static float MaxHp => Balance.D.megatron.health;
        protected override bool HasDamageFx => false;
        protected override bool ScalesWithBoard => false;
        const float TurnSpeed = 70f;
        /// <summary>The King under the body this long (its 3×3 squares) makes it sit down on him.</summary>
        const float UnderLimit = 1.5f;
        /// <summary>It attacks what is within this angle of its facing (otherwise it turns first).</summary>
        const float FrontAngle = 75f;

        Pattern current;
        int step;           // which hit of a multi-hit pattern (smash 2–3, sweep 1–2, wheel 2, storm 4, pawn wall 4–5, prison 2)
        int side = 1;       // +1 right, −1 left (in the attack's board frame)
        bool phase2;
        float underTime;    // seconds the King has stood under the body
        /// <summary>The wheel (leap to the middle, sweep the whole board) is a big move: not before this time.</summary>
        float nextWheelAt;
        readonly List<(Pattern p, int step)> queue = new List<(Pattern, int)>();

        // The board frame of the current attack: centre square, forward and right (one of the four board directions).
        Vector2Int center, fwd, right;
        /// <summary>Where the smash's fist comes down (the King's square when it was aimed).</summary>
        Vector2Int smashTarget;
        bool settle, lockFacing, reaim;
        Vector3 settleFrom, settleTo, advanceTo;
        Quaternion settleFromRot, lockRot;
        int advance;        // squares the charge carries the body forward
        /// <summary>Seconds the raised pose takes in the current wind-up (the rest of the wind-up is the hold).</summary>
        float raiseTime;
        /// <summary>Pawn wall: the line ahead its near row stands on (squares from the centre), its gap (squares to the right) and how many shoves follow the rise.</summary>
        int wallRow, wallGap, wallShoves;
        /// <summary>Stalemate prison: the King's square it closes round, and the ring's pawns while they stand (they block him).</summary>
        Vector2Int prisonTarget;
        readonly List<Vector2Int> prisonWall = new List<Vector2Int>();
        float prisonUntil;
        /// <summary>The pawns of the current wall or prison step have risen (at the strike).</summary>
        bool pawnsRisen;

        public bool Phase2 => phase2;
        public Pattern CurrentPattern => current;
        public float UnderTime => underTime;
        /// <summary>Lab: no thinking (stands still).</summary>
        public bool DebugHold { get; set; }
        /// <summary>Lab: walks and turns but never attacks.</summary>
        public bool DebugNoAttack { get; set; }

        /// <summary>
        /// The colossus is laid out on 2 m squares (its 3×3 body, its reach): it grows with the board's squares, so it
        /// stands on and strikes the same squares in every mode (normal and 무쌍 2.6 m squares, training ground 2 m).
        /// </summary>
        static float BodyScale => GameManager.TileSize / GameManager.BaseTileSize;

        protected override void Configure()
        {
            SetDisplayName("체스메가트론", "Chess Megatron");
            IsBoss = true;
            SetHealth(MaxHp);
            transform.localScale = Vector3.one * BodyScale;
            SetRadius(2.75f * BodyScale);
            moveSpeed = 1.5f * BodyScale;
            maxPoise = Balance.D.megatron.posture;
            staggerDuration = Balance.D.stun.bossSeconds;
            hitShove = 0f;
            nextWheelAt = Time.time + 12f;
            BuildRig();
        }

        /// <summary>The body doesn't shove the King (he can go under it): only its feet do (see PushKingOffFeet).</summary>
        public override bool IgnoresCollision => true;

        public override string AttackLabel => step > 0 ? $"{current}+{step}" : current.ToString();

        protected override string ReleaseSfx => current switch
        {
            Pattern.Drop => "QUEEN_Leap",
            Pattern.Charge => "ROOK_Ram",
            Pattern.Wheel => step == 0 ? "QUEEN_Leap" : "ROOK_Ram",
            Pattern.Sweep => "BISHOP_Charge",
            Pattern.DoubleSweep => "BISHOP_Charge",
            Pattern.Storm => "THR_Release",
            _ => null,
        };

        /// <summary>
        /// Attacks that travel — the wheel's turn, the sweeps' arms, the charge's body — strike each square (and the King)
        /// as the arm or the body actually reaches it, not all at once: each square has its own moment (see PlanPasses).
        /// </summary>
        bool Swept => (current == Pattern.Wheel && step == 1) || current == Pattern.Sweep || current == Pattern.DoubleSweep || current == Pattern.Charge;
        protected override bool StrikesItself => Swept;

        protected override string LandSfx => current switch
        {
            Pattern.Drop => "QUEEN_Land",
            Pattern.Charge => "ROOK_WallHit",
            Pattern.Wheel => step == 0 ? "QUEEN_Land" : null,
            Pattern.Sit => "QUEEN_Check_Slam",
            Pattern.Sweep => "HIT_Heavy",
            Pattern.DoubleSweep => "HIT_Heavy",
            Pattern.Storm => "ROOK_Slam",
            _ => "QUEEN_Check_Slam",
        };

        // ---------------------------------------------------------------- thinking

        protected override void Think(float dt)
        {
            if (DebugHold) return;
            Vector3 to = ToPlayer;
            float d = to.magnitude;
            if (!DebugNoAttack)
            {
                if (!phase2 && Health <= MaxHealth * 0.5f) { StartPattern(Pattern.Promotion); return; }
                // Camping under the body: it sits down on him, whatever else it was about to do.
                if (underTime >= UnderLimit) { StartPattern(Pattern.Sit); return; }
            }

            FaceTowards(to, TurnSpeed);
            bool inFront = Vector3.Angle(transform.forward, to) <= FrontAngle;

            if (cooldown <= 0f && !DebugNoAttack)
            {
                // Now and then the big move: leap to the middle and sweep the whole board.
                if (Time.time >= nextWheelAt && underTime <= 0f && Random.value < 0.3f) { StartPattern(Pattern.Wheel); return; }
                if (d > 9f * BodyScale)
                {
                    // From afar: shut him in (the stalemate prison), crash down on him, or (promoted) throw pawns.
                    if (Random.value < 0.3f) { StartPattern(Pattern.Prison); return; }
                    if (Random.value < (phase2 ? 0.35f : 0.55f)) { StartPattern(Pattern.Drop); return; }
                    if (phase2 && Random.value < 0.5f) { StartPattern(Pattern.Storm); return; }
                }
                else if (d <= 7.4f * BodyScale && inFront && underTime <= 0f)
                {
                    StartPattern(PickFront());
                    return;
                }
                cooldown = 0.3f;   // nothing fits yet: keep turning / walking and decide again shortly
            }

            if (d > 6.2f * BodyScale) MoveTowards(Player.FlatPos - to / Mathf.Max(0.01f, d) * 5.2f * BodyScale, moveSpeed, dt);
        }

        Pattern PickFront()
        {
            float charge = 3f, smash = 3f, sweep = 3f, wall = 2.5f;
            float dbl = phase2 ? 3f : 0f, lines = phase2 ? 2f : 0f, storm = phase2 ? 1.2f : 0f;
            float r = Random.value * (charge + smash + sweep + wall + dbl + lines + storm);
            if ((r -= charge) < 0f) return Pattern.Charge;
            if ((r -= smash) < 0f) return Pattern.Smash;
            if ((r -= sweep) < 0f) return Pattern.Sweep;
            if ((r -= wall) < 0f) return Pattern.PawnWall;
            if ((r -= dbl) < 0f) return Pattern.DoubleSweep;
            if ((r -= lines) < 0f) return Pattern.QueenLines;
            return Pattern.Storm;
        }

        protected override bool ContinueCombo()
        {
            if (queue.Count > 0)
            {
                var next = queue[0];
                queue.RemoveAt(0);
                StartPattern(next.p, next.step);
                return true;
            }
            // [제안 - 개발 기본값] Promoted, the gaps between its combos shrink (was 0.5–1.1 s).
            cooldown = phase2 ? Random.Range(0.35f, 0.8f) : Random.Range(0.9f, 1.6f);
            return false;
        }

        // ---------------------------------------------------------------- the board frame

        static int Dot(Vector2Int a, Vector2Int b) => a.x * b.x + a.y * b.y;

        static Vector2Int Orth(Vector2Int v) =>
            Mathf.Abs(v.x) >= Mathf.Abs(v.y) ? new Vector2Int(v.x >= 0 ? 1 : -1, 0) : new Vector2Int(0, v.y >= 0 ? 1 : -1);

        static Vector2Int Orth(Vector3 v) =>
            Mathf.Abs(v.x) >= Mathf.Abs(v.z) ? new Vector2Int(v.x >= 0f ? 1 : -1, 0) : new Vector2Int(0, v.z >= 0f ? 1 : -1);

        /// <summary>A square the whole 3×3 body fits around.</summary>
        static Vector2Int ClampCenter(Vector2Int s) =>
            new Vector2Int(Mathf.Clamp(s.x, 1, BoardSlots.Size - 2), Mathf.Clamp(s.y, 1, BoardSlots.Size - 2));

        /// <summary>Sets the attack frame facing the King: centre square, forward toward him, right; and his offset.</summary>
        void FrameToKing(out Vector2Int rel)
        {
            center = ClampCenter(MySquare);
            rel = KingSquare - center;
            fwd = rel == Vector2Int.zero ? Orth(transform.forward) : Orth(rel);
            right = new Vector2Int(fwd.y, -fwd.x);
        }

        /// <summary>Sets the attack frame along the body's own facing (snapped to the board).</summary>
        void FrameAlongBody()
        {
            center = ClampCenter(MySquare);
            fwd = Orth(transform.forward);
            right = new Vector2Int(fwd.y, -fwd.x);
        }

        /// <summary>A square <paramref name="a"/> ahead and <paramref name="b"/> to the right of the centre.</summary>
        Vector2Int S(int a, int b) => center + fwd * a + right * b;

        /// <summary>The squares <paramref name="a0"/>..<paramref name="a1"/> ahead by <paramref name="b0"/>..<paramref name="b1"/> to the right.</summary>
        List<Vector2Int> Rect(int a0, int a1, int b0, int b1)
        {
            var list = new List<Vector2Int>();
            for (int a = a0; a <= a1; a++)
            for (int b = b0; b <= b1; b++) list.Add(S(a, b));
            return list;
        }

        static Vector2Int[] Clip(IEnumerable<Vector2Int> squares)
        {
            var list = new List<Vector2Int>();
            foreach (var s in squares)
                if (BoardSlots.OnBoard(s) && !list.Contains(s)) list.Add(s);
            return list.ToArray();
        }

        Vector2Int[] Ring(Vector2Int c, int r)
        {
            var list = new List<Vector2Int>();
            for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
                if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) == r) list.Add(c + new Vector2Int(x, y));
            return Clip(list);
        }

        /// <summary>A square and its four straight neighbours.</summary>
        static List<Vector2Int> Plus(Vector2Int c) =>
            new List<Vector2Int> { c, c + Vector2Int.up, c + Vector2Int.down, c + Vector2Int.left, c + Vector2Int.right };

        bool FitsAt(Vector2Int c) => c.x >= 1 && c.y >= 1 && c.x <= BoardSlots.Size - 2 && c.y <= BoardSlots.Size - 2;

        // ---------------------------------------------------------------- patterns

        float WindupScale => phase2 ? 0.85f : 1f;

        void StartPattern(Pattern p, int stepIndex = 0)
        {
            current = p;
            step = stepIndex;
            if (stepIndex == 0) queue.Clear();
            float wf = WindupScale;
            settle = lockFacing = reaim = pawnsRisen = false;
            advance = 0;
            AttackPlan plan;

            switch (p)
            {
                case Pattern.Charge:
                {
                    // Head down, arms flung out wide like a plough, then a charge three squares ahead (four once promoted)
                    // through a five-square lane: the body's three plus a fist's square on each side.
                    // [제안 - 개발 기본값] lane 5 wide × 4 rows (2P 5 rows, 4 squares' charge); was 3 wide × 3 (4).
                    FrameToKing(out _);
                    raiseTime = 1.2f * wf;
                    float hold = Random.Range(0f, 0.5f);
                    var squares = Rect(2, phase2 ? 6 : 5, -2, 2);
                    advance = phase2 ? 4 : 3;
                    while (advance > 0 && !FitsAt(center + fwd * advance)) advance--;
                    bool follow = phase2 && Random.value < 0.5f;
                    if (follow) queue.Add((Pattern.Smash, 0));
                    plan = Zone(raiseTime + hold, phase2 ? 0.44f : 0.36f, follow ? 0.3f : 1.3f, 32f, 60f, squares, S(2, 0));
                    settle = lockFacing = true;
                    break;
                }

                case Pattern.Smash:
                {
                    // A fist raised high, then hammered onto the King's square; the second fist re-aims at where he is then.
                    // Promoted, a third: both fists together, overhead, onto a five-by-five block round his square.
                    // [제안 - 개발 기본값] 3×3 per fist (was the 5-square cross); promoted, the first fist adds the cross's
                    // tips (13 squares) and the third strikes 5×5 (was 3×3 + tips) after a longer, higher wind-up.
                    FrameToKing(out var rel);
                    if (stepIndex == 0)
                    {
                        int b = Dot(rel, right);
                        side = b != 0 ? (b > 0 ? 1 : -1) : (Random.value < 0.5f ? -1 : 1);
                        queue.Insert(0, (Pattern.Smash, 1));
                        if (phase2) queue.Insert(1, (Pattern.Smash, 2));
                        settle = true;
                    }
                    else
                    {
                        side = -side;   // the other fist
                        reaim = true;   // turn toward his new square during the short wind-up
                    }
                    lockFacing = true;
                    smashTarget = KingSquare;
                    if (stepIndex == 2)
                    {
                        raiseTime = 1.15f * wf;
                        plan = Zone(raiseTime + Random.Range(0f, 0.3f), 0.2f, 1.6f, 32f, 60f, BlockOf(smashTarget, 2), smashTarget);
                        break;
                    }
                    raiseTime = (stepIndex == 0 ? 1.0f : 0.75f) * wf;
                    float hold = Random.Range(0f, stepIndex == 0 ? 0.5f : 0.45f);
                    var squares = new List<Vector2Int>(BlockOf(smashTarget, 1));
                    if (phase2 && stepIndex == 0)
                        squares.AddRange(new[] { smashTarget + new Vector2Int(2, 0), smashTarget + new Vector2Int(-2, 0), smashTarget + new Vector2Int(0, 2), smashTarget + new Vector2Int(0, -2) });
                    bool more = stepIndex == 0 || phase2;
                    plan = Zone(raiseTime + hold, 0.14f, more ? 0.22f : 1.2f, 26f, 45f, squares, smashTarget);
                    break;
                }

                case Pattern.Sweep:
                {
                    // One arm drawn far out to the side and back, then swept low across the front, the body lunging after
                    // it. Promoted, half the time the other arm sweeps straight back the other way (the frame kept).
                    // [제안 - 개발 기본값] 3 rows × 7 (2P 4 rows × 7); was 2 × 5 (3 × 5).
                    if (stepIndex == 0)
                    {
                        FrameToKing(out var rel);
                        int b = Dot(rel, right);
                        side = b != 0 ? (b > 0 ? 1 : -1) : (Random.value < 0.5f ? -1 : 1);
                        if (phase2 && Random.value < 0.5f) queue.Insert(0, (Pattern.Sweep, 1));
                        raiseTime = 1.1f * wf;
                    }
                    else
                    {
                        side = -side;   // the other arm, from the other side
                        raiseTime = 0.7f * wf;
                    }
                    bool more = queue.Count > 0 && queue[0].p == Pattern.Sweep;
                    float hold = Random.Range(0f, stepIndex == 0 ? 0.35f : 0.2f);
                    plan = Zone(raiseTime + hold, 0.36f, more ? 0.25f : 1.0f, 26f, 45f, Rect(2, phase2 ? 5 : 4, -3, 3), S(2, side * 3));
                    settle = lockFacing = true;
                    break;
                }

                case Pattern.DoubleSweep:
                {
                    // Promoted: both arms drawn back past the shoulders, then swept in together from behind the sides to
                    // the front — wider than the sweep. Safe: under the body, behind it, or far out.
                    // [제안 - 개발 기본값] 4 rows × 9 in front + 3 × 3 beside each flank (54 squares); was 3 × 7 + 2 × 2 each side.
                    FrameToKing(out _);
                    raiseTime = 0.85f;
                    var squares = Rect(2, 5, -4, 4);
                    squares.AddRange(Rect(-1, 1, 2, 4));
                    squares.AddRange(Rect(-1, 1, -4, -2));
                    plan = Zone(raiseTime, 0.32f, 1.1f, 28f, 50f, squares, S(2, 0));
                    settle = lockFacing = true;
                    break;
                }

                case Pattern.Drop:
                {
                    // A deep crouch, a high leap onto the King's square and both fists slammed out as it lands: the 5×5
                    // round its landing square (its corners spared until promoted).
                    // Promoted, half the time both arms sweep out the moment it lands: get far away, or under the body.
                    // [제안 - 개발 기본값] 5×5 less corners (2P full 5×5); was 3×3 (2P + cross tips).
                    var target = ClampCenter(KingSquare);
                    raiseTime = 1.35f * wf;
                    var squares = BlockOf(target, 2, cutCorners: !phase2);
                    bool sweepAfter = phase2 && Random.value < 0.5f;
                    if (sweepAfter) queue.Add((Pattern.DoubleSweep, 0));
                    plan = new AttackPlan
                    {
                        kind = AtkKind.Leap, target = BoardSlots.Center(target), windup = raiseTime, active = 0.8f, recover = sweepAfter ? 0.15f : 1.7f,
                        damage = Balance.D.megatronLeapDamage, poise = 70f, radius = 2.5f * GameManager.TileSize, squares = Clip(squares),
                    };
                    break;
                }

                case Pattern.Sit:
                {
                    // The King has camped under it: it rises onto its toes, arms spread wide, then sits down hard on the
                    // squares under and round the body, all at once, its fists slammed down on the outer ring.
                    // [제안 - 개발 기본값] 5×5 + the middle of each side one farther (37; was 25), promoted 7×7 (49; was 37),
                    // with a longer rise (1.4 s, was 1.0 s) to run or roll out.
                    FrameAlongBody();
                    underTime = 0f;
                    raiseTime = 1.4f * wf;
                    var squares = new List<Vector2Int>(BlockOf(center, phase2 ? 3 : 2));
                    if (!phase2)
                        for (int k = -1; k <= 1; k++)
                            squares.AddRange(new[] { S(3, k), S(-3, k), S(k, 3), S(k, -3) });
                    plan = Zone(raiseTime, 0.25f, 1.6f, 30f, 60f, squares, center);
                    settle = lockFacing = true;
                    break;
                }

                case Pattern.Wheel:
                {
                    if (stepIndex == 0)
                    {
                        // The big move: a leap to the middle of the board (landing on whatever is there)...
                        var mid = MiddleSquare();
                        raiseTime = 1.0f * wf;
                        queue.Insert(0, (Pattern.Wheel, 1));
                        nextWheelAt = Time.time + 20f;
                        plan = new AttackPlan
                        {
                            kind = AtkKind.Leap, target = BoardSlots.Center(mid), windup = raiseTime, active = 0.9f, recover = 0.25f,
                            damage = 20f, poise = 40f, radius = 1.5f * GameManager.TileSize, squares = Clip(BlockOf(mid, 1)),
                        };
                        break;
                    }
                    // ...then both arms flung out, a slow turn sweeping the whole board but the squares under the body.
                    // Each square (and the King) is struck as an arm reaches it.
                    FrameAlongBody();
                    raiseTime = 1.2f * wf;
                    var all = new List<Vector2Int>();
                    for (int x = 0; x < BoardSlots.Size; x++)
                    for (int y = 0; y < BoardSlots.Size; y++)
                    {
                        var sq = new Vector2Int(x, y);
                        if (BoardSlots.Chebyshev(sq, center) >= 2) all.Add(sq);
                    }
                    plan = Zone(raiseTime, phase2 ? 2.5f : 3.0f, 1.6f, 26f, 45f, all, center);
                    lockFacing = true;
                    break;
                }

                case Pattern.Promotion:
                {
                    phase2 = true;
                    FrameAlongBody();
                    raiseTime = 2.0f;
                    Game.ShowBanner(Loc.T("체스메가트론 — 프로모션", "Chess Megatron — Promotion"));
                    Sfx.Play("QUEEN_Phase2");
                    Effects.DarkWave(transform.position, 6f, 0.9f, 3);
                    plan = Zone(raiseTime, 0.15f, 1.2f, 16f, 80f, Ring(center, 2), S(2, 0));
                    settle = lockFacing = true;
                    break;
                }

                case Pattern.QueenLines:
                {
                    // Both fists clasped high overhead, brought down on the square in front: the queen's lines burst out —
                    // its rank and file three squares wide (the body's width), its diagonals one. Safe: a knight's move off.
                    // [제안 - 개발 기본값] rank and file 3 wide (were 1 wide).
                    FrameToKing(out _);
                    raiseTime = 1.3f * wf;
                    float hold = Random.Range(0f, 0.5f);
                    var squares = new List<Vector2Int>(LinesOf(center, false, true));
                    for (int k = -BoardSlots.Size; k <= BoardSlots.Size; k++)
                    for (int w = -1; w <= 1; w++)
                    {
                        squares.Add(center + new Vector2Int(k, w));
                        squares.Add(center + new Vector2Int(w, k));
                    }
                    squares.RemoveAll(s => BoardSlots.Chebyshev(s, center) < 2);
                    plan = Zone(raiseTime + hold, 0.15f, 1.3f, 30f, 55f, squares, S(2, 0));
                    settle = lockFacing = true;
                    break;
                }

                case Pattern.PawnWall:
                {
                    // Fists driven into the board, then heaved up: a wall of pawns two lines thick rises across the whole
                    // board in front of it, then is shoved one line toward the King each beat (three beats, four promoted).
                    // Every wall leaves one gap through both its lines, which moves at most one square from beat to beat:
                    // step through it (the lines behind the wall are safe).
                    // [제안 - 개발 기본값] 2 lines thick (was 1), 4 shoves once promoted (was 3).
                    if (stepIndex == 0)
                    {
                        FrameToKing(out var rel);
                        wallRow = 2;
                        int b = Mathf.Clamp(Dot(rel, right), -BoardSlots.Size, BoardSlots.Size);
                        // The first gap off his own file, so he has to move to find it.
                        wallGap = b + (Random.value < 0.5f ? -2 : 2);
                        wallShoves = phase2 ? 4 : 3;
                        for (int k = 1; k <= wallShoves; k++) queue.Add((Pattern.PawnWall, k));
                        settle = true;
                        raiseTime = 1.0f * wf;
                    }
                    else
                    {
                        wallRow++;
                        wallGap += Random.Range(-1, 2);
                        raiseTime = 0.7f * wf;
                    }
                    lockFacing = true;
                    var line = new List<Vector2Int>();
                    for (int row = wallRow; row <= wallRow + 1; row++)
                    for (int b = -BoardSlots.Size; b <= BoardSlots.Size; b++)
                        if (BoardSlots.OnBoard(S(row, b))) line.Add(S(row, b));
                    // Keep the gap on the board.
                    int lo = int.MaxValue, hi = int.MinValue;
                    foreach (var s in line) { int b = Dot(s - center, right); lo = Mathf.Min(lo, b); hi = Mathf.Max(hi, b); }
                    if (line.Count > 0) wallGap = Mathf.Clamp(wallGap, lo, hi);
                    line.Remove(S(wallRow, wallGap));
                    line.Remove(S(wallRow + 1, wallGap));
                    plan = Zone(raiseTime, stepIndex == 0 ? 0.2f : 0.12f, stepIndex < wallShoves ? 0.05f : 1.3f, 22f, 40f, line, S(wallRow, wallGap));
                    break;
                }

                case Pattern.Prison:
                {
                    if (stepIndex == 0)
                    {
                        // Arms flung wide, then clapped in: pawns rise on the ring three squares round the King, all but one
                        // (the way out), and stand there as walls...
                        // [제안 - 개발 기본값] ring radius 3 (was 2); the smash inside it 5×5 (was 3×3).
                        FrameToKing(out _);
                        prisonTarget = KingSquare;
                        var ring = new List<Vector2Int>(Ring(prisonTarget, 3));
                        var exit = ring.Count > 0 ? ring[Random.Range(0, ring.Count)] : prisonTarget;
                        ring.Remove(exit);
                        queue.Insert(0, (Pattern.Prison, 1));
                        raiseTime = 1.1f * wf;
                        plan = Zone(raiseTime + Random.Range(0f, 0.3f), 0.2f, 0.05f, 16f, 30f, ring, prisonTarget);
                        settle = lockFacing = true;
                        break;
                    }
                    // ...then both fists, overhead, crash down on everything inside the ring (the exit square is safe).
                    lockFacing = true;
                    smashTarget = prisonTarget;
                    raiseTime = 1.6f * wf;
                    plan = Zone(raiseTime, 0.2f, 1.4f, 30f, 55f, BlockOf(prisonTarget, 2), prisonTarget);
                    break;
                }

                default: // Storm
                {
                    // Pawns plucked off its back and hurled at the King, four throws with alternate hands: each strikes his
                    // square and its cross, and a scatter over the 7×7 round him — always leaving one diagonal neighbour free.
                    // [제안 - 개발 기본값] cross + 30% of 7×7 (was his square + 30% of 5×5), 4 throws (was 3).
                    if (stepIndex == 0)
                    {
                        FrameToKing(out _);
                        for (int k = 1; k <= 3; k++) queue.Insert(k - 1, (Pattern.Storm, k));
                        side = Random.value < 0.5f ? -1 : 1;
                        settle = true;
                    }
                    else side = -side;   // throws with alternate hands
                    raiseTime = (stepIndex == 0 ? 0.9f : 0.55f) * wf;
                    var king = KingSquare;
                    var diagonals = new List<Vector2Int>();
                    foreach (var d in new[] { new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1) })
                        if (BoardSlots.OnBoard(king + d)) diagonals.Add(king + d);
                    var free = diagonals.Count > 0 ? diagonals[Random.Range(0, diagonals.Count)] : king;
                    var squares = Plus(king);
                    for (int x = -3; x <= 3; x++)
                    for (int y = -3; y <= 3; y++)
                    {
                        var s = king + new Vector2Int(x, y);
                        if (Mathf.Abs(x) + Mathf.Abs(y) > 1 && s != free && Random.value < 0.3f) squares.Add(s);
                    }
                    squares.RemoveAll(s => BoardSlots.Chebyshev(s, center) < 2);
                    if (squares.Count == 0) squares.Add(S(3, 0));
                    plan = Zone(raiseTime, 0.55f, stepIndex < 3 ? 0.08f : 1.2f, 20f, 30f, squares, king);
                    break;
                }
            }

            BeginAttack(plan);
            settleFrom = FlatPos;
            settleFromRot = transform.rotation;
            settleTo = settle ? BoardSlots.Center(center) : FlatPos;
            lockRot = Quaternion.LookRotation(new Vector3(fwd.x, 0f, fwd.y));
            if (!settle && lockFacing && !reaim) settleFromRot = lockRot;
            advanceTo = settleTo + new Vector3(fwd.x, 0f, fwd.y) * (GameManager.TileSize * advance);
            cooldown = 99f;   // the chain decides when it ends (ContinueCombo)
            if (Swept) PlanPasses();
            else ClearPasses();
        }

        AttackPlan Zone(float windup, float active, float recover, float damage, float poise, IEnumerable<Vector2Int> squares, Vector2Int focus) =>
            new AttackPlan
            {
                kind = AtkKind.Zone, windup = windup, active = active, recover = recover, damage = damage, poise = poise,
                squares = Clip(squares), target = BoardSlots.Center(focus),
            };

        // ---------------------------------------------------------------- per frame

        EState prevState = EState.Spawning;

        protected override void Update()
        {
            base.Update();
            if (state == EState.Stagger || state == EState.Dead)
            {
                queue.Clear();
                prisonWall.Clear();
            }

            if (!IsDead && state != EState.Spawning)
            {
                bool attacking = state == EState.Windup || state == EState.Attack || state == EState.Recover;
                if (state == EState.Windup && (settle || lockFacing))
                {
                    // Settle onto the square and square up to the board direction early in the wind-up.
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(stateTime / Mathf.Max(0.01f, plan.windup * 0.35f)));
                    if (settle) transform.position = Vector3.Lerp(settleFrom, settleTo, k);
                    if (lockFacing) transform.rotation = Quaternion.Slerp(settleFromRot, lockRot, k);
                }
                else if (attacking && lockFacing) transform.rotation = lockRot;

                // The charge carries the body forward.
                if (advance > 0 && current == Pattern.Charge)
                {
                    if (state == EState.Attack)
                        transform.position = Vector3.Lerp(settleTo, advanceTo, PoseTrack.Curve(Ease.InOut, Mathf.Clamp01(stateTime / plan.active)));
                    else if (state == EState.Recover) transform.position = advanceTo;
                }

                // The whole 3×3 body stays on the board.
                float h = GameManager.BoardHalf - GameManager.TileSize * 1.5f;
                var p = transform.position;
                transform.position = new Vector3(Mathf.Clamp(p.x, -h, h), p.y, Mathf.Clamp(p.z, -h, h));

                // The King under the body (its 3×3 squares): the clock toward the wheel.
                bool under = Player != null && !Player.IsDead && BoardSlots.Chebyshev(KingSquare, ClampCenter(MySquare)) <= 1;
                underTime = under ? underTime + Time.deltaTime : 0f;

                if (prevState == EState.Spawning) Landed();
            }

            TickPasses();
            // The wheel's swing loop sounds only while its turn sweeps (stunned, killed or done: it stops).
            if (wheelLoop && !(current == Pattern.Wheel && step == 1 && state == EState.Attack && !IsDead)) StopWheelLoop();
            TickPawnWalls();
            TickRig(Time.deltaTime);
            PushKingOffFeet();
            prevState = state;
        }

        // ---------------------------------------------------------------- the wheel's sweep

        /// <summary>
        /// The upper body's turn during the wheel's sweep at progress <paramref name="a"/> (0–1): exactly one full turn at
        /// a steady pace, then it stops. With the arms straight out to both sides, every square is swept twice.
        /// </summary>
        public const float WheelFrom = 0f, WheelTurn = 360f;

        static float WheelYaw(float a) => WheelFrom + WheelTurn * Mathf.Clamp01(a);

        /// <summary>The middle of the board for the 3×3 body: the nearest of the four central squares.</summary>
        Vector2Int MiddleSquare()
        {
            int lo = BoardSlots.Size / 2 - 1, hi = BoardSlots.Size / 2;
            Vector2Int best = new Vector2Int(lo, lo);
            float bestD = float.MaxValue;
            foreach (var c in new[] { new Vector2Int(lo, lo), new Vector2Int(lo, hi), new Vector2Int(hi, lo), new Vector2Int(hi, hi) })
            {
                float d = (BoardSlots.Center(c) - FlatPos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        /// <summary>The arms stick straight out to the sides: their angles off the body's facing.</summary>
        static readonly float[] ArmAngles = { 90f, -90f };

        /// <summary>The wheel's square warnings light this long before an arm reaches them (its turn is long).</summary>
        const float WarnLead = 0.8f;

        /// <summary>An arm (or the charging body) passing over one square: when (seconds from the wind-up's start) and its warning.</summary>
        class Pass
        {
            public Vector2Int square;
            public float time;
            public Telegraph warning;
            public bool done;
        }

        readonly List<Pass> passes = new List<Pass>();
        float wheelPrevYaw, nextHitAt;
        /// <summary>The wheel's looping swing sound is playing.</summary>
        bool wheelLoop;

        void StopWheelLoop()
        {
            wheelLoop = false;
            Sfx.Stop("THR_Swing_Loop", transform.position);
        }

        protected override bool DrawsOwnTelegraph => Swept;

        /// <summary>Seconds of the current swept attack so far, from the start of its wind-up.</summary>
        float SweptNow => state == EState.Windup ? stateTime : plan.windup + stateTime;

        /// <summary>
        /// A swept attack (wheel, sweeps, charge): seconds until the pass over the King's square — the moment that square
        /// is struck, its warning full and its white cue timed on (∞ when nothing is coming his way).
        /// </summary>
        public override float TimeToImpact
        {
            get
            {
                if (!Swept || (state != EState.Windup && state != EState.Attack)) return base.TimeToImpact;
                if (Player == null || Player.IsDead) return float.PositiveInfinity;
                float now = SweptNow, best = float.PositiveInfinity;
                foreach (var pass in passes)
                {
                    if (pass.done || pass.time - now >= best) continue;
                    if (SquaresGap(new[] { pass.square }, Player.FlatPos) <= Player.Radius) best = Mathf.Max(0f, pass.time - now);
                }
                return best;
            }
        }

        /// <summary>
        /// A swept attack, square by square: each square's warning fills toward the moment the arm (or body) reaches it —
        /// the sweeps' and the charge's all light up as the wind-up starts, the wheel's <see cref="WarnLead"/> s ahead —
        /// and turns white for the perfect dodge's window of that moment; when it is reached the square flares and goes out,
        /// and the King is hit if he stands on it (once per attack; the wheel's two arms can each catch him).
        /// </summary>
        void TickPasses()
        {
            bool sweeping = !IsDead && Swept && (state == EState.Windup || state == EState.Attack);
            if (!sweeping)
            {
                ClearPasses();
                return;
            }
            bool wheel = current == Pattern.Wheel;
            float now = SweptNow;
            wheelPrevYaw = wheel && state == EState.Attack ? WheelYaw(stateTime / Mathf.Max(0.01f, plan.active)) : 0f;
            if (wheel && state == EState.Attack && prevState != EState.Attack)
            {
                Sfx.Play("THR_Swing_Loop", transform.position);
                wheelLoop = true;
            }

            bool struck = false;
            foreach (var pass in passes)
            {
                if (pass.done) continue;
                float from = wheel ? pass.time - WarnLead : 0f, lead = pass.time - from;
                if (pass.warning == null && now >= from)
                    pass.warning = Telegraph.Squares(new[] { pass.square }, lead, pass.square);
                if (pass.warning != null) pass.warning.SetTiming((now - from) / Mathf.Max(0.01f, lead), pass.time - now);
                if (state != EState.Attack || now < pass.time) continue;

                // The arm (or the body) is over the square now.
                pass.done = true;
                if (pass.warning != null) pass.warning.Release();
                pass.warning = null;
                Vector3 c = BoardSlots.Center(pass.square);
                SquareRingFx.Spawn(c, GameManager.TileSize * 0.55f, Vfx.Ember, 0.35f, 0f);
                Effects.Sparks(c + Vector3.up * 0.4f, new Color(0.7f, 0.12f, 0.05f), 3, 3f);
                struck = true;

                if (Player == null || Player.IsDead || Time.time < nextHitAt) continue;
                float gap = SquaresGap(new[] { pass.square }, Player.FlatPos);
                if (gap <= Player.Radius)
                {
                    if (Player.TakeHitFrom(this, plan.damage, plan.poise))
                    {
                        nextHitAt = wheel ? Time.time + 0.5f : float.PositiveInfinity;
                        Sfx.Play("HIT_Heavy", Player.transform.position + Vector3.up);
                    }
                }
                else if (gap <= Player.Radius + PlayerController.NearMissMargin) Player.NotifyNearMiss(this);
            }
            if (struck) Game.Rig.Shake(wheel ? 0.06f : 0.12f);
        }

        /// <summary>
        /// When the arm (or body) reaches each struck square, in the frame the body settles into (<see cref="settleTo"/>,
        /// <see cref="lockRot"/>): the wheel's arms by the turn's steady pace; the sweeps' fists along the very curve the rig
        /// drives them on (<see cref="SweepHand"/>); the charge's front edge as the body runs forward. Called as the attack starts.
        /// </summary>
        void PlanPasses()
        {
            ClearPasses();
            nextHitAt = 0f;
            if (plan.squares == null) return;
            var inv = Quaternion.Inverse(lockRot);
            foreach (var sq in plan.squares)
            {
                Vector3 l = inv * (BoardSlots.Center(sq) - settleTo);
                float phi = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg;
                if (current == Pattern.Wheel)
                {
                    foreach (float arm in ArmAngles)
                    {
                        float turn = Mathf.Repeat(phi - (WheelFrom + arm), 360f);
                        passes.Add(new Pass { square = sq, time = plan.windup + plan.active * turn / WheelTurn });
                    }
                    continue;
                }
                float a = current == Pattern.Charge ? ChargeReach(l.z / GameManager.TileSize) : SweepReach(phi);
                passes.Add(new Pass { square = sq, time = plan.windup + plan.active * a });
            }
        }

        /// <summary>
        /// The sweep's progress (0–1 of its active part) when a fist first comes round to angle <paramref name="phi"/>
        /// (degrees off the facing): the earlier of the two fists for the double sweep.
        /// </summary>
        float SweepReach(float phi)
        {
            bool both = current == Pattern.DoubleSweep;
            const int Samples = 48;
            float best = 1f;
            for (int i = 0; i < 2; i++)
            {
                int sd = Side(i);
                if (!both && sd != side) continue;
                // The fist swings from its own side (+sd) across to the other: the first sample at or past phi.
                float prev = 0f;
                for (int k = 0; k <= Samples; k++)
                {
                    float a = k / (float)Samples;
                    Vector3 h = SweepHand(sd, both, a);
                    float ang = Mathf.Atan2(h.x, h.z) * Mathf.Rad2Deg;
                    if (sd * ang <= sd * phi)
                    {
                        // Between the previous sample and this one.
                        float hit = k == 0 ? 0f : Mathf.Lerp(prev, a, 0.5f);
                        best = Mathf.Min(best, hit);
                        break;
                    }
                    prev = a;
                }
            }
            return best;
        }

        /// <summary>
        /// The charge's progress (0–1) when the body's front edge (1.5 squares ahead of its middle) reaches the near edge
        /// of a square <paramref name="ahead"/> squares in front of where it set off (squares it cannot reach: at the end).
        /// </summary>
        float ChargeReach(float ahead)
        {
            float need = ahead - 2f;
            if (need <= 0f) return 0f;
            if (advance <= 0 || need >= advance) return 1f;
            float target = need / advance, lo = 0f, hi = 1f;
            for (int k = 0; k < 20; k++)
            {
                float mid = (lo + hi) * 0.5f;
                if (PoseTrack.Curve(Ease.InOut, mid) < target) lo = mid; else hi = mid;
            }
            return hi;
        }

        static float SquaresGap(Vector2Int[] squares, Vector3 p)
        {
            if (squares == null) return float.MaxValue;
            float h = GameManager.TileSize * 0.5f, best = float.MaxValue;
            foreach (var s in squares)
            {
                Vector3 c = BoardSlots.Center(s);
                float dx = Mathf.Max(0f, Mathf.Abs(p.x - c.x) - h), dz = Mathf.Max(0f, Mathf.Abs(p.z - c.z) - h);
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
            return Mathf.Sqrt(best);
        }

        void ClearPasses()
        {
            foreach (var pass in passes) if (pass.warning != null) pass.warning.Release();
            passes.Clear();
        }

        protected override void OnDestroy()
        {
            ClearPasses();
            if (wheelLoop) StopWheelLoop();
            foreach (var p in wallPawns) if (p != null) p.Sink();
            base.OnDestroy();
        }

        readonly List<WallPawn> wallPawns = new List<WallPawn>();

        /// <summary>
        /// The pawn wall's and the prison's pawns burst up as their squares are struck (the end of the strike: the fists'
        /// heave or clap). A wall's pawns sink after a moment; the prison's stand — and the King cannot walk or roll through
        /// them — until its smash has landed.
        /// </summary>
        void TickPawnWalls()
        {
            bool wallStep = current == Pattern.PawnWall || (current == Pattern.Prison && step == 0);
            if (!IsDead && wallStep && state == EState.Attack && !pawnsRisen && stateTime >= plan.active && plan.squares != null)
            {
                pawnsRisen = true;
                bool prison = current == Pattern.Prison;
                if (prison) prisonWall.Clear();
                foreach (var s in plan.squares)
                {
                    var p = WallPawn.Raise(s, prison ? float.PositiveInfinity : 0.45f);
                    if (!prison) continue;
                    wallPawns.Add(p);
                    prisonWall.Add(s);
                }
                Sfx.Play("ROOK_Slam", BoardSlots.Center(plan.squares.Length > 0 ? plan.squares[0] : MySquare));
            }

            // The prison stands through its smash and a moment after.
            bool standing = !IsDead && current == Pattern.Prison && (step == 0 || state != EState.Recover || stateTime < 0.2f)
                && state != EState.Stagger && state != EState.Move;
            if (!standing && (prisonWall.Count > 0 || wallPawns.Count > 0))
            {
                foreach (var p in wallPawns) if (p != null) p.Sink();
                wallPawns.Clear();
                prisonWall.Clear();
            }
            if (prisonWall.Count == 0 || Player == null || Player.IsDead) return;

            // Walls: the King is kept out of the ring's squares (pushed back out the nearest side).
            float h = GameManager.TileSize * 0.5f + Player.Radius;
            foreach (var s in prisonWall)
            {
                Vector3 d = Player.FlatPos - BoardSlots.Center(s);
                float px = h - Mathf.Abs(d.x), pz = h - Mathf.Abs(d.z);
                if (px <= 0f || pz <= 0f) continue;
                Player.transform.position += px < pz ? new Vector3(Mathf.Sign(d.x) * px, 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z) * pz);
            }
        }

        /// <summary>The King walks under the body but not through its feet (rolls and the heavy rush pass through, like every body).</summary>
        void PushKingOffFeet()
        {
            if (IsDead || Player == null || Player.IsDead || Player.PassesThroughPieces || state == EState.Spawning) return;
            const float FootRadius = 0.65f;
            for (int l = 0; l < 4; l++)
            {
                if (FootLifted(l)) continue;
                Vector3 d = Player.FlatPos - FootGround(l);
                float min = FootRadius + Player.Radius, dist = d.magnitude;
                if (dist >= min) continue;
                Vector3 n = dist > 0.001f ? d / dist : -transform.forward;
                Player.transform.position += n * (min - dist);
            }
        }

        /// <summary>Dropped onto the board: the whole hall shakes.</summary>
        void Landed()
        {
            Vfx.GroundImpact(FlatPos, 4f, 1.4f, hostile: true);
            Vfx.Dust(FlatPos, 4f);
            Sfx.Play("ROOK_Slam", transform.position);
            Game.Rig.Shake(0.7f);
        }

        public override bool TakeHit(float damage, float poiseDamage, Vector3 source)
        {
            bool hit = base.TakeHit(damage, poiseDamage, source);
            if (hit && !IsDead) RigImpulse(source, damage);
            return hit;
        }

        // ---------------------------------------------------------------- lab hooks

        public static readonly Pattern[] AllPatterns =
        {
            Pattern.Charge, Pattern.Smash, Pattern.Sweep, Pattern.Drop, Pattern.Sit, Pattern.Wheel,
            Pattern.Promotion, Pattern.DoubleSweep, Pattern.QueenLines, Pattern.Storm, Pattern.PawnWall, Pattern.Prison,
        };

        /// <summary>Lab: start a pattern now (its follow-ups included), whatever the AI would pick.</summary>
        public void DebugPattern(Pattern p, int sideHint = 0)
        {
            if (IsDead || state == EState.Spawning) return;
            if (sideHint != 0) side = sideHint;
            StartPattern(p);
        }

        /// <summary>Lab: the upper body's turn in the wheel's spin as of this frame (arms at ±90° from it).</summary>
        public float DebugWheelYaw => wheelPrevYaw;
        /// <summary>Lab: square warnings lit right now (arms on their way to them).</summary>
        public int DebugWheelPending
        {
            get
            {
                int n = 0;
                foreach (var pass in passes) if (pass.warning != null) n++;
                return n;
            }
        }

        /// <summary>Lab: the squares the current (or last) attack strikes.</summary>
        public Vector2Int[] DebugSquares => plan.squares;

        /// <summary>Lab: straight to the promoted second phase (half health, crown grown).</summary>
        public void DebugPhase2()
        {
            phase2 = true;
            Health = Mathf.Min(Health, MaxHealth * 0.5f);
            crownGrown = 1f;
        }

        /// <summary>Lab: put the body on a square facing a board direction, feet planted, idle.</summary>
        public void DebugPlace(Vector2Int square, Vector2Int facing)
        {
            queue.Clear();
            Enter(EState.Move);
            SetGlow(Color.black);
            underTime = 0f;
            transform.SetPositionAndRotation(BoardSlots.Center(ClampCenter(square)), Quaternion.LookRotation(new Vector3(facing.x, 0f, facing.y)));
            ResetRigPose();
            cooldown = 0.5f;
        }
    }
}
