using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Knight: bounds over to an L-square of the King in quick free leaps (straight at it, not square by square),
    /// then makes its real move — the leap onto the King's square, striking it and the four squares beside it.
    /// Dark: the landing strikes the whole block of nine squares (the diagonals too), and it has two separate patterns,
    /// never chained into each other. Escape (every 15 s at most): struck again and again, it leaps away to an L-square
    /// (deep violet flash) and straight back onto the King. Chase (every 12 s at most): when the King gets out of a
    /// capture (rolling or walking, not by a perfect dodge), it leaps once more onto where he is, then stands still for 3 s.
    /// </summary>
    public class KnightEnemy : EnemyBase
    {
        const float HopTime = 0.34f, HopReach = 4f, HopHeight = 0.9f;
        float hopTimer;
        bool hopping;
        Vector3 hopFrom, hopTo;
        float hopT;
        bool returnLeap;
        /// <summary>The current leap is a capture a miss can draw a chase from (the chase itself can't).</summary>
        bool canChase, chasing;
        /// <summary>The two Dark patterns come at most this often; after a chase the knight stands still a while.</summary>
        const float EscapeCooldown = 15f, ChaseCooldown = 12f, RestAfterChase = 3f;
        float escapeReadyAt, chaseReadyAt, restUntil;

        protected override void Configure()
        {
            SetDisplayName("흑색 나이트", "Black Knight");
            SetHealth(Balance.D.knight.health);
            SetRadius(0.5f);
            moveSpeed = 3f;
            hopTimer = Random.Range(0.1f, 0.4f);
        }

        protected override StaggerProfile CreateStaggerProfile() => Balance.Profile(Balance.D.knight);
        protected override float NormalModeKingRatio => Balance.D.knight.kingRatio;

        protected override void Think(float dt)
        {
            Vector3 to = ToPlayer;

            if (hopping)
            {
                hopT = Mathf.Min(1f, hopT + dt / HopTime);
                transform.position = Vector3.Lerp(hopFrom, hopTo, hopT);
                ModelLift = Mathf.Sin(hopT * Mathf.PI) * HopHeight;
                FaceTowards(to, 500f);
                if (hopT >= 1f) hopping = false;
                return;
            }

            UpdateSlot(BoardSlots.KnightSlots);
            FaceTowards(to, 400f);
            // Spent after a chase: it stands still (a long opening).
            if (Time.time < restUntil) return;

            // Struck again and again: out of reach to an L-square away from him, then the capture from there — whatever
            // its attack cooldown, but at most every EscapeCooldown seconds (blows taken meanwhile don't count).
            if (HabitToAnswer == KingHabit.Pressing)
            {
                if (Time.time < escapeReadyAt) Read.Consume(KingHabit.Pressing);
                else
                {
                    escapeReadyAt = Time.time + EscapeCooldown;
                    Vector2Int away = EscapeSquare();
                    returnLeap = true;
                    canChase = chasing = false;
                    BeginAdaptiveAttack(KingHabit.Pressing, new AttackPlan
                    {
                        kind = AtkKind.Leap, target = BoardSlots.Center(away), windup = 0.45f, active = 0.5f, recover = 0.15f,
                        damage = 0f, poise = 0f, radius = 0.5f, squares = new[] { away },
                    }, false);
                    cooldown = Random.Range(3.4f, 4.6f);
                    return;
                }
            }

            if (ReadyAtAttackSlot)
            {
                if (CanAttackNow)
                {
                    if (JointStrike.TryLead(this)) return;
                    // The knight's capture: jump from the L-square onto the King's square.
                    returnLeap = false;
                    Capture(1.05f, 0.9f);
                    cooldown = Random.Range(3.4f, 4.6f);
                }
                return;
            }

            if (!HasSlot) return;
            Vector3 target = BoardSlots.Center(SlotSquare);
            Vector3 d = target - FlatPos;
            if (d.magnitude < 0.6f)
            {
                MoveToSlot(Gait.Direct, moveSpeed, dt);   // settle onto the square
                return;
            }
            hopTimer -= dt;
            if (hopTimer > 0f) return;
            hopTimer = Random.Range(0.08f, 0.2f);
            hopFrom = FlatPos;
            hopTo = FlatPos + d.normalized * Mathf.Min(d.magnitude, HopReach);
            hopT = 0f;
            hopping = true;
            Sfx.Play("KNIGHT_Hop", transform.position);
        }

        /// <summary>The L-square (a knight's move from here) farthest from the King, for the leap away.</summary>
        Vector2Int EscapeSquare()
        {
            Vector2Int here = MySquare, best = here;
            int bestRing = -1;
            foreach (var o in BoardSlots.KnightSlots)
            {
                var s = here + o;
                if (!BoardSlots.OnBoard(s) || !BoardSlots.IsFreeFor(s, this)) continue;
                int ring = BoardSlots.Chebyshev(s, KingSquare);
                if (ring > bestRing) { bestRing = ring; best = s; }
            }
            return best;
        }

        /// <summary>The capture leap; a Dark knight chases a miss once, when its chase is ready.</summary>
        void Capture(float windup, float recover)
        {
            Leap(windup, recover);
            canChase = EliteTier >= 1 && Time.time >= chaseReadyAt;
            chasing = false;
        }

        /// <summary>Leap onto the King's square: a cross of squares, or (Dark) the block of nine.</summary>
        void Leap(float windup, float recover) => Leap(windup, recover, KingSquare);

        void Leap(float windup, float recover, Vector2Int land)
        {
            bool block = EliteTier >= 1;
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Leap, target = BoardSlots.Center(land), windup = windup, active = 0.55f, recover = recover,
                damage = 16f, poise = 35f, radius = block ? 2.4f : 1.5f, squares = block ? BlockOf(land, 1) : CrossOf(land),
            });
        }

        // Joint strike: the capture leap (no chase after it), onto the King's square or the neighbouring square whose
        // landing overlaps the partners' lines least — its squares still take the King's.
        const float CaptureWindup = 1.05f, LeapTime = 0.55f;
        protected override bool JointFree => Time.time >= restUntil;
        protected override bool JointInPlace => !hopping && ReadyAtAttackSlot;
        internal override float JointWindup => CaptureWindup * WindupScale;
        internal override float JointTravel => LeapTime;
        internal override void StartJoint(float windup, System.Collections.Generic.HashSet<Vector2Int> taken)
        {
            var king = KingSquare;
            bool block = EliteTier >= 1;
            Vector2Int best = king;
            int bestOverlap = int.MaxValue;
            foreach (var d in new[] { Vector2Int.zero, Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
            {
                var land = king + d;
                if (!BoardSlots.OnBoard(land)) continue;
                int overlap = 0;
                foreach (var s in block ? BlockOf(land, 1) : CrossOf(land)) if (taken.Contains(s)) overlap++;
                if (overlap < bestOverlap) { bestOverlap = overlap; best = land; }
            }
            returnLeap = false;
            canChase = chasing = false;
            Leap(windup / WindupScale, 0.9f, best);
            foreach (var s in block ? BlockOf(best, 1) : CrossOf(best)) taken.Add(s);
            cooldown = Random.Range(3.4f, 4.6f);
        }

        // The capture missed him (rolled or walked out): the chase follows quickly after the landing.
        protected override void OnAttackFinished()
        {
            if (ChaseNow) CutRecovery(0.3f);
        }

        bool ChaseNow => canChase && !chasing && !AttackLanded && !PerfectDodgedThisAttack;

        protected override bool ContinueCombo()
        {
            if (returnLeap)
            {
                // The leap back after the escape: its own pattern, no chase after it; the answer's opening follows.
                returnLeap = false;
                canChase = chasing = false;
                Leap(0.75f, 0.9f + AdaptRecover);
                return true;
            }
            if (ChaseNow)
            {
                // Once more, onto where he is now.
                canChase = false;
                chasing = true;
                chaseReadyAt = Time.time + ChaseCooldown;
                Leap(0.55f, 1.1f);
                return true;
            }
            if (chasing) restUntil = Time.time + RestAfterChase;
            canChase = chasing = false;
            return false;
        }
    }
}
