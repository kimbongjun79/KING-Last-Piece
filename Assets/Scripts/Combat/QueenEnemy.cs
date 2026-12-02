using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The Black Queen (boss). Numbers of her patterns: balance sheet <c>queenPatterns</c>.
    /// <para>
    /// Picked by where the King is, never the same pattern twice in a row (random among the ones that fit): the check
    /// when he is within two squares (her eight lines end to end, then at once every other square); chasing charges when
    /// she stands on his line (four charges, each stopping a little past him and re-aimed at him); and wherever he is,
    /// checkmate (the eight lines through his square) and the rain of squares (three waves around him). At half health
    /// the two board-wide patterns join in, taking turns at most every
    /// 18 s: the purge (off the board, everything but two random squares) and the line sweep (off the board, its lines one
    /// after another, then its diagonals one after another); after either she leaps back in onto the King.
    /// </para>
    /// <para>
    /// The Dark queen (tier II) runs the same patterns, strengthened: a third step to the check (her lines again), five
    /// chasing charges and a slam where the last one stopped, four waves of rain (the last always on his square), a
    /// two-step purge (two neighbouring safe squares, then one of them struck too), a cross sweep (a rank and a file at
    /// once), and one more pattern among the rest, the fork: a leap onto his cross, then phantoms down both diagonals on
    /// his side.
    /// At half health she also calls pawns.
    /// </para>
    /// </summary>
    public class QueenEnemy : EnemyBase
    {
        int dashesLeft, rainLeft;
        /// <summary>The chasing charges end with a slam (Dark).</summary>
        bool dashFinisher;
        /// <summary>The chasing charges are under way; after them she stands still until <see cref="restUntil"/>.</summary>
        bool chasing;
        float restUntil;
        bool phase2;
        Vector3 purgeFrom, purgeTo;
        /// <summary>Off the board: the first wind-up of the pattern carries her out; later ones keep her hanging there.</summary>
        bool offLeaving;
        /// <summary>The steps still to come in the current pattern (check, purge, line sweep, fork).</summary>
        readonly Queue<System.Action> steps = new Queue<System.Action>();
        float lateReadyAt, unaligned;
        /// <summary>The queen's ordinary patterns: the next one is never the same as the last.</summary>
        enum Pattern { None, Check, Chase, Checkmate, Rain, Fork }
        Pattern lastPattern;
        readonly List<Pattern> choices = new List<Pattern>(5);
        bool lastLateWasPurge;
        const float HangLift = 2.2f;
        /// <summary>Width of the fork's phantom paths.</summary>
        const float PhantomRadius = 0.9f;

        static QueenPatternBalance Q => Balance.D.queenPatterns;
        bool Dark => EliteTier >= 1;

        protected override void Configure()
        {
            SetDisplayName("흑색 여왕", "Black Queen");
            IsBoss = true;
            SetHealth(Balance.D.queen.health);
            SetRadius(0.75f);
            SetModelScale(1.35f);
            moveSpeed = 3.2f;
            // Posture and stun time come from the balance sheet (its poise refills only slowly).
            maxPoise = Balance.D.queen.posture;
            staggerDuration = Balance.D.stun.bossSeconds;
        }
        protected override float NormalModeMultiplier => Balance.D.queen.scale;

        protected override void Think(float dt)
        {
            if (!phase2 && Health <= MaxHealth * Q.lateHealth)
            {
                phase2 = true;
                Sfx.Play("QUEEN_Phase2");
                Flash(new Color(2f, 0.2f, 0.1f), 0.4f);
                Effects.DarkWave(transform.position, 5f, 0.7f);
                Game.Rig.Shake(0.5f);
                if (Dark)
                {
                    // Two pawns in the classic game; in the endless mode more and stronger pieces as the bosses go on.
                    Sfx.Play("QUEEN_Summon", transform.position);
                    Game.ShowBanner(Game.IsEndless && Game.Round >= 20
                        ? Loc.T("여왕이 군대를 부른다", "The Queen calls her army")
                        : Loc.T("여왕이 폰을 부른다", "The Queen calls her Pawns"));
                    Game.SummonFor(this);
                }
                else Game.ShowBanner(Loc.T("여왕이 분노한다", "The Queen is enraged"));
                lateReadyAt = Time.time + 2f;
                cooldown = 1.2f;
                return;
            }

            // Spent after the chasing charges: she stands still (a long opening).
            if (Time.time < restUntil) return;

            Vector3 to = ToPlayer;
            FaceTowards(to, 360f);
            UpdateSlot(BoardSlots.QueenSlots);
            bool aligned = ReadyAtAttackSlot;
            unaligned = aligned ? 0f : unaligned + dt;

            if (cooldown <= 0f)
            {
                ResetPattern();
                int ring = BoardSlots.Chebyshev(MySquare, KingSquare);
                bool acted = true;
                if (phase2 && Time.time >= lateReadyAt)
                {
                    lateReadyAt = Time.time + Q.lateCooldown;
                    lastLateWasPurge = !lastLateWasPurge;
                    if (lastLateWasPurge) Purge();
                    else LineSweep();
                }
                else acted = PickPattern(ring, aligned);

                if (acted)
                {
                    unaligned = 0f;
                    cooldown = Random.Range(1.4f, 2.2f);
                    return;
                }
                cooldown = 0.35f;   // nothing fit yet: keep heading for a line and decide again shortly
            }

            if (!aligned) MoveToSlot(Gait.Direct, moveSpeed, dt);
        }

        void ResetPattern()
        {
            steps.Clear();
            dashesLeft = rainLeft = 0;
            dashFinisher = chasing = false;
        }

        /// <summary>
        /// An ordinary pattern for where the King is, never the one she just used (so she doesn't repeat her lines-then-board
        /// strike while he stays close): close (2 squares) her check, on her line the chasing charges, and anywhere the
        /// checkmate, the rain and (Dark) the fork; picked at random among the fitting ones. False: nothing fits yet.
        /// </summary>
        bool PickPattern(int ring, bool aligned)
        {
            bool far = unaligned >= 1.2f;
            choices.Clear();
            if (ring <= 2) choices.Add(Pattern.Check);
            if (aligned) choices.Add(Pattern.Chase);
            if (ring <= 2 || aligned || far)
            {
                choices.Add(Pattern.Checkmate);
                choices.Add(Pattern.Rain);
                if (Dark) choices.Add(Pattern.Fork);
            }
            choices.Remove(lastPattern);
            if (choices.Count == 0) return false;
            var pick = choices[Random.Range(0, choices.Count)];
            lastPattern = pick;
            switch (pick)
            {
                case Pattern.Check: Check(); break;
                case Pattern.Chase: ChasingDashes(); break;
                case Pattern.Checkmate: BeginAttack(CheckmatePlan()); break;
                case Pattern.Rain: RainOfSquares(); break;
                default: Fork(); break;
            }
            return true;
        }

        /// <summary>Lab: start one pattern now (0 check, 1 chasing charges, 2 rain, 3 purge, 4 line sweep, 5 fork, 6 checkmate).</summary>
        public void DebugSpecial(int which)
        {
            ResetPattern();
            switch (which)
            {
                case 0: Check(); break;
                case 1: ChasingDashes(); break;
                case 2: RainOfSquares(); break;
                case 3: Purge(); break;
                case 4: LineSweep(); break;
                case 5: Fork(); break;
                default: BeginAttack(CheckmatePlan()); break;
            }
            cooldown = 99f;
        }

        // ---------------------------------------------------------------- chasing charges

        /// <summary>Charges (sheet: four, Dark five), each stopping a little past the King and re-aimed at him; Dark: then a slam.</summary>
        void ChasingDashes()
        {
            dashesLeft = Mathf.Max(0, (Dark ? Q.darkDashCount : Q.dashCount) - 1);
            dashFinisher = Dark;
            chasing = true;
            BeginAttack(ChaseDashPlan(Q.dashWindup, BoardSlots.LineDirection(MySquare, KingSquare)));
        }

        AttackPlan ChaseDashPlan(float windup, Vector3 dir) => new AttackPlan
        {
            kind = AtkKind.Dash, dir = dir, windup = windup, recover = dashesLeft > 0 || dashFinisher ? 0.25f : 1.1f,
            length = Mathf.Max(3f, ToPlayer.magnitude + Q.dashOvershoot), speed = 24f, damage = Q.dashDamage, poise = 40f, radius = 1.0f
        };

        /// <summary>Dark: where the last charge stopped, a slam on the block of squares around her.</summary>
        AttackPlan DashSlamPlan()
        {
            int ring = Mathf.Max(1, Q.darkDashSlamRing);
            return new AttackPlan
            {
                kind = AtkKind.Slam, windup = Q.darkDashSlamWindup, active = 0.14f, recover = 1.1f,
                damage = Q.darkDashSlamDamage, poise = 50f, radius = (ring + 0.5f) * GameManager.TileSize,
                squares = BlockOf(MySquare, ring),
            };
        }

        // ---------------------------------------------------------------- rain, checkmate

        /// <summary>The rain: waves of random squares around the King (Dark: one more wave, the last always on his square).</summary>
        void RainOfSquares()
        {
            rainLeft = Mathf.Max(0, (Dark ? Q.darkRainWaves : Q.rainWaves) - 1);
            BeginAttack(RainWavePlan(Q.rainWindup));
        }

        AttackPlan RainWavePlan(float windup)
        {
            var king = KingSquare;
            var list = new List<Vector2Int>();
            foreach (var s in BlockOf(king, Mathf.Max(1, Q.rainRadius)))
                if (Random.value < Q.rainShare) list.Add(s);
            if (list.Count == 0 || (Dark && rainLeft == 0 && !list.Contains(king))) list.Add(king);
            return new AttackPlan
            {
                kind = AtkKind.Zone, target = BoardSlots.Center(king), windup = windup, active = 0.1f, recover = rainLeft > 0 ? 0.08f : 1.0f,
                damage = Q.rainDamage, poise = 30f, squares = list.ToArray(),
            };
        }

        /// <summary>The eight lines through the King's square: a knight's step takes him off all of them.</summary>
        AttackPlan CheckmatePlan()
        {
            Game.ShowBanner(Loc.T("체크메이트", "CHECKMATE"));
            return new AttackPlan
            {
                kind = AtkKind.Zone, target = BoardSlots.Center(KingSquare), windup = Q.checkmateWindup, active = 0.12f, recover = 1.0f,
                damage = Q.checkmateDamage, poise = 45f, squares = LinesOf(KingSquare, true, true),
            };
        }

        // ---------------------------------------------------------------- check

        /// <summary>Her eight lines end to end; at once after, every square not on them; Dark: then her lines again.</summary>
        void Check()
        {
            var me = MySquare;
            var lines = LinesOf(me, true, true);
            var onLine = new HashSet<Vector2Int>(lines);
            var rest = new List<Vector2Int>();
            for (int x = 0; x < BoardSlots.Size; x++)
            for (int y = 0; y < BoardSlots.Size; y++)
            {
                var s = new Vector2Int(x, y);
                if (!onLine.Contains(s)) rest.Add(s);
            }
            steps.Enqueue(() => BeginAttack(new AttackPlan
            {
                kind = AtkKind.Zone, target = BoardSlots.Center(me), windup = Q.checkSecondWindup, active = 0.12f,
                recover = Dark ? 0.05f : 1.2f, damage = Q.checkSecondDamage, poise = 45f, squares = rest.ToArray(),
            }));
            if (Dark) steps.Enqueue(() => CheckThird(lines));
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Zone, windup = Q.checkWindup, active = 0.12f, recover = 0.05f,
                damage = Q.checkDamage, poise = 45f, squares = lines,
            });
        }

        /// <summary>Dark check, third step: her eight lines again.</summary>
        void CheckThird(Vector2Int[] lines)
        {
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Zone, windup = Q.darkCheckThirdWindup, active = 0.12f, recover = 1.2f,
                damage = Q.darkCheckThirdDamage, poise = 45f, squares = lines,
            });
        }

        // ---------------------------------------------------------------- fork (Dark)

        /// <summary>Dark: a leap onto the King's cross, then phantoms down both diagonals on his side (<see cref="ForkPhantoms"/>).</summary>
        void Fork()
        {
            var land = KingSquare;
            Game.ShowBanner(Loc.T("포크", "Fork"));
            steps.Enqueue(ForkPhantoms);
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Leap, target = BoardSlots.Center(land), windup = Q.darkForkLeapWindup, active = 0.6f, recover = 0.05f,
                damage = Q.darkForkLeapDamage, poise = 45f, radius = 1.5f * GameManager.TileSize, squares = CrossOf(land),
            });
        }

        /// <summary>
        /// From where she landed, two phantoms down the two diagonals toward the side the King went (both lines lit, the
        /// phantoms strike): wherever he stepped out of the cross, one of them comes his way.
        /// </summary>
        void ForkPhantoms()
        {
            var me = MySquare;
            Vector3 rel = ToPlayer;
            int sx = rel.x >= 0f ? 1 : -1, sz = rel.z >= 0f ? 1 : -1;
            if (rel.sqrMagnitude < 0.01f)
            {
                sx = Random.value < 0.5f ? 1 : -1;
                sz = Random.value < 0.5f ? 1 : -1;
            }
            bool sideways = Mathf.Abs(rel.x) >= Mathf.Abs(rel.z);
            var a = sideways ? new Vector2Int(sx, 1) : new Vector2Int(1, sz);
            var b = sideways ? new Vector2Int(sx, -1) : new Vector2Int(-1, sz);
            Vector3 dirA = new Vector3(a.x, 0f, a.y).normalized, dirB = new Vector3(b.x, 0f, b.y).normalized;
            float windup = Q.darkForkWindup, speed = Q.darkForkSpeed;
            PhantomCharges(new[] { me }, dirA, windup, speed, Q.darkForkDamage, 40f, PhantomRadius);
            PhantomCharges(new[] { me }, dirB, windup, speed, Q.darkForkDamage, 40f, PhantomRadius);
            float reach = Mathf.Max(0f, Mathf.Max(Vector3.Dot(rel, dirA), Vector3.Dot(rel, dirB)));
            BeginPhantomZone(new AttackPlan { windup = windup, recover = 1.1f, squares = RaysOf(me, BoardSlots.Size, a, b) },
                reach, speed, false);
        }

        // ---------------------------------------------------------------- board-wide patterns (from half health)

        /// <summary>
        /// Off the board; everything but a few random squares (sheet: two), then back in onto the King. Dark: two
        /// neighbouring safe squares, and after a short wind-up one of them is struck too — step onto the other.
        /// </summary>
        void Purge()
        {
            LeaveBoard();
            var all = new List<Vector2Int>();
            for (int x = 0; x < BoardSlots.Size; x++)
            for (int y = 0; y < BoardSlots.Size; y++) all.Add(new Vector2Int(x, y));
            var safe = new List<Vector2Int>();
            if (Dark)
            {
                var first = all[Random.Range(0, all.Count)];
                var near = new List<Vector2Int>();
                foreach (var s in BlockOf(first, 1)) if (s != first) near.Add(s);
                safe.Add(first);
                safe.Add(near[Random.Range(0, near.Count)]);
            }
            else
            {
                var pool = new List<Vector2Int>(all);
                for (int i = 0; i < Q.purgeSafeSquares && pool.Count > 0; i++)
                {
                    int k = Random.Range(0, pool.Count);
                    safe.Add(pool[k]);
                    pool.RemoveAt(k);
                }
            }
            var strikes = all.FindAll(s => !safe.Contains(s));
            Game.ShowBanner(Loc.T("여왕의 숙청 — 하얀 칸으로!", "Queen's Purge — Get to a white square!"));
            if (Dark)
            {
                var keep = safe[Random.Range(0, safe.Count)];
                var second = all.FindAll(s => s != keep);
                steps.Enqueue(() => BeginAttack(new AttackPlan
                {
                    kind = AtkKind.Zone, windup = Q.darkPurgeShiftWindup, active = 0.15f, recover = 0.45f,
                    damage = Q.darkPurgeShiftDamage, poise = 60f, squares = second.ToArray(), safe = new[] { keep },
                }));
            }
            steps.Enqueue(() => BeginAttack(ReturnLeapPlan()));
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Zone, windup = Q.purgeWindup, active = 0.15f, recover = Dark ? 0.05f : 0.45f,
                damage = Q.purgeDamage, poise = 60f, squares = strikes.ToArray(), safe = safe.ToArray(),
            });
        }

        /// <summary>
        /// Off the board; the board's lines struck one after another from her side, then its diagonals one after another,
        /// then back in onto the King. Step onto a line just after it strikes. Dark: a rank and a file at once, from her
        /// corner (every square is struck twice: once by its file, once by its rank).
        /// </summary>
        void LineSweep()
        {
            LeaveBoard();
            int n = BoardSlots.Size;
            Vector3 side = purgeTo;
            bool alongX = Mathf.Abs(side.x) >= Mathf.Abs(side.z);
            bool fromHigh = alongX ? side.x > 0f : side.z > 0f;
            var lines = new List<Vector2Int[]>();
            if (Dark)
            {
                bool highX = purgeFrom.x > 0f, highZ = purgeFrom.z > 0f;
                for (int i = 0; i < n; i++)
                {
                    int cx = highX ? n - 1 - i : i, cz = highZ ? n - 1 - i : i;
                    var cross = new List<Vector2Int>();
                    for (int j = 0; j < n; j++)
                    {
                        cross.Add(new Vector2Int(cx, j));
                        if (j != cx) cross.Add(new Vector2Int(j, cz));
                    }
                    lines.Add(cross.ToArray());
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    int c = fromHigh ? n - 1 - i : i;
                    var line = new Vector2Int[n];
                    for (int j = 0; j < n; j++) line[j] = alongX ? new Vector2Int(c, j) : new Vector2Int(j, c);
                    lines.Add(line);
                }
            }
            var diagonals = new List<Vector2Int[]>();
            for (int i = 0; i < 2 * n - 1; i++)
            {
                int sum = fromHigh ? 2 * n - 2 - i : i;
                var line = new List<Vector2Int>();
                for (int x = 0; x < n; x++)
                {
                    int y = sum - x;
                    if (y >= 0 && y < n) line.Add(new Vector2Int(x, y));
                }
                diagonals.Add(line.ToArray());
            }

            Game.ShowBanner(Loc.T("여왕의 행진 — 지나간 줄로!", "Queen's March — Into the swept lines!"));
            for (int i = 1; i < lines.Count; i++)
            {
                var line = lines[i];
                steps.Enqueue(() => BeginAttack(SweepLinePlan(line, Q.sweepLineWindup)));
            }
            for (int i = 0; i < diagonals.Count; i++)
            {
                var line = diagonals[i];
                float windup = i == 0 ? Q.sweepStageGap : Q.sweepLineWindup;
                steps.Enqueue(() => BeginAttack(SweepLinePlan(line, windup)));
            }
            steps.Enqueue(() => BeginAttack(ReturnLeapPlan()));
            BeginAttack(SweepLinePlan(lines[0], Q.sweepLeadWindup));
        }

        AttackPlan SweepLinePlan(Vector2Int[] line, float windup) => new AttackPlan
        {
            kind = AtkKind.Zone, target = BoardSlots.Center(line[0]), windup = windup, active = 0.1f, recover = 0f,
            damage = Q.sweepDamage, poise = 30f, squares = line,
        };

        AttackPlan ReturnLeapPlan() => new AttackPlan
        {
            kind = AtkKind.Leap, target = BoardSlots.Center(KingSquare), windup = Q.returnLeapWindup, active = 0.6f, recover = 1.0f,
            damage = Q.returnLeapDamage, poise = 45f, radius = 2.2f, startLift = HangLift,
        };

        /// <summary>Out of reach beyond the nearest edge (the first wind-up carries her there).</summary>
        void LeaveBoard()
        {
            OffBoard = true;
            offLeaving = true;
            purgeFrom = FlatPos;
            float outside = GameManager.BoardHalf + 1.8f, h = GameManager.PlayableHalf;
            Vector3 p = FlatPos;
            purgeTo = Mathf.Abs(p.x) >= Mathf.Abs(p.z)
                ? new Vector3((p.x < 0f ? -1f : 1f) * outside, 0f, Mathf.Clamp(p.z, -h, h))
                : new Vector3(Mathf.Clamp(p.x, -h, h), 0f, (p.z < 0f ? -1f : 1f) * outside);
            BoardSlots.Release(this);
        }

        protected override void OnWindup(float p)
        {
            if (!OffBoard) return;
            if (offLeaving)
            {
                // The leap off the board in the first part of the wind-up, then she hangs in the air beyond its edge.
                float k = Mathf.Clamp01(p / 0.3f);
                transform.position = Vector3.Lerp(purgeFrom, purgeTo, PoseTrack.Curve(Ease.Out, k));
                ModelLift = Mathf.Sin(k * Mathf.PI) * 3.5f + k * HangLift;
                return;
            }
            // Still hanging beyond the edge between the steps of a board-wide pattern.
            transform.position = purgeTo;
            ModelLift = HangLift;
        }

        /// <summary>Normal mode: the least time (before the cooldown multiplier) between the end of one pattern and the next.</summary>
        const float PatternBreather = 1.2f;

        protected override bool ContinueCombo()
        {
            offLeaving = false;
            if (steps.Count > 0)
            {
                steps.Dequeue()();
                return true;
            }
            if (rainLeft > 0)
            {
                rainLeft--;
                BeginAttack(RainWavePlan(Q.rainFollowWindup));
                return true;
            }
            if (dashesLeft > 0)
            {
                dashesLeft--;
                // Re-aimed at him along the nearest of the 8 directions, stopping a little past him.
                BeginAttack(ChaseDashPlan(Q.dashFollowWindup, BoardSlots.Snap8(ToPlayer)));
                return true;
            }
            if (dashFinisher)
            {
                dashFinisher = false;
                BeginAttack(DashSlamPlan());
                return true;
            }
            if (chasing)
            {
                chasing = false;
                restUntil = Time.time + Q.dashRest;
            }
            // Normal mode: a breather after every pattern (her cooldown starts with the pattern and often runs out
            // during a long one) [제안 - 개발 기본값].
            if (!Game.IsEndless) cooldown = Mathf.Max(cooldown, PatternBreather);
            return false;
        }
    }
}
