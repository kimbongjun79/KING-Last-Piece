using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Bishop: glides along diagonals to the nearest square on one of the King's diagonals (from 2 squares out up to the
    /// far edge), then charges down that diagonal through the King's square to the board edge.
    /// Dark: its charges come in chains of two, like the rook's. When the King gets out of the first (rolling, or
    /// walking off its diagonal), the bishop stops level with where he was and at once winds up a charge down the
    /// diagonal his way. The second may be a feint (30%): the very same charge warning, faintly violet, while phantoms
    /// from the squares beside it charge the diagonals either side of its own and it stays put — the King is safe where
    /// he is. The chain runs all its charges, landed or dodged (perfectly too); after it the bishop stands still for 2 seconds. And
    /// (outside Endless, only once it is the last piece on the board, at most every 25 s) it charges up on its square for
    /// 3.2 seconds and strikes every square of its colour — one straight step onto the other colour clears it.
    /// </summary>
    public class BishopEnemy : EnemyBase
    {
        bool wasReady;
        const int ChainLength = 2;
        /// <summary>Seconds it stands still after a chain.</summary>
        const float ChainRest = 2f;
        /// <summary>The colour strike comes at most this often.</summary>
        const float ColourCooldown = 25f;
        float colourReadyAt;

        protected override void Configure()
        {
            SetDisplayName("흑색 비숍", "Black Bishop");
            SetHealth(Balance.D.bishop.health);
            SetRadius(0.45f);
            moveSpeed = 3.4f;
        }

        protected override StaggerProfile CreateStaggerProfile() => Balance.Profile(Balance.D.bishop);
        protected override float NormalModeKingRatio => Balance.D.bishop.kingRatio;

        protected override void Think(float dt)
        {
            UpdateSlot(BoardSlots.BishopSlots);
            FaceTowards(ToPlayer, 360f);
            // Spent after a chain: it stands still (a long opening).
            if (ChainResting) return;

            bool ready = ReadyAtAttackSlot;
            if (ready && !wasReady) Sfx.Play("BISHOP_Align", transform.position);
            wasReady = ready;

            if (ready)
            {
                if (CanAttackNow)
                {
                    if (JointStrike.TryLead(this)) return;
                    cooldown = Random.Range(3.0f, 4.0f);
                    Vector3 dir = BoardSlots.LineDirection(MySquare, KingSquare);
                    bool dark = EliteTier >= 1;
                    // The board-wide colour strike is a last stand: only with no other piece left on the board.
                    if (dark && !Game.IsEndless && Game.EnemyCount(GameManager.EnemyCountKind.Alive) <= 1 &&
                        Time.time >= colourReadyAt && Random.value < 0.25f)
                    {
                        colourReadyAt = Time.time + ColourCooldown;
                        EndChain();
                        ColourStrike();
                        return;
                    }
                    if (dark && ChainReady)
                    {
                        BeginChain(ChainLength, ChainRest);
                        ChainStep(dir, 0.9f);
                        return;
                    }
                    EndChain();
                    Charge(dir, FullLine, 0.9f, 0.85f);
                }
                return;
            }
            MoveToSlot(Gait.Diagonal, moveSpeed, dt);
        }

        /// <summary>A long charge on its square (3.2 s), then every square of its colour at once.</summary>
        void ColourStrike()
        {
            var me = MySquare;
            int colour = (me.x + me.y) & 1;
            var squares = new System.Collections.Generic.List<Vector2Int>();
            for (int x = 0; x < BoardSlots.Size; x++)
            for (int y = 0; y < BoardSlots.Size; y++)
                if (((x + y) & 1) == colour) squares.Add(new Vector2Int(x, y));
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Zone, windup = 3.2f, active = 0.15f, recover = 1.4f,
                damage = 16f, poise = 35f, squares = squares.ToArray(),
            });
        }

        void Charge(Vector3 dir, float length, float windup, float recover) => BeginAttack(ChargePlan(dir, length, windup, recover));

        AttackPlan ChargePlan(Vector3 dir, float length, float windup, float recover) => new AttackPlan
        {
            kind = AtkKind.Dash, dir = dir, windup = windup, recover = recover,
            length = length, speed = 20f, damage = 16f, poise = 30f, radius = 0.75f
        };

        // Joint strike: one charge down its diagonal (a Dark bishop's chain left out).
        const float ChargeWindup = 0.9f, ChargeSpeed = 20f;
        protected override bool JointFree => !ChainResting;
        protected override bool JointInPlace => ReadyAtAttackSlot;
        internal override float JointWindup => ChargeWindup * WindupScale;
        internal override float JointTravel => DashTravel(BoardSlots.LineDirection(MySquare, KingSquare), ChargeSpeed);
        internal override void StartJoint(float windup, System.Collections.Generic.HashSet<Vector2Int> taken)
        {
            EndChain();
            Charge(BoardSlots.LineDirection(MySquare, KingSquare), FullLine, windup / WindupScale, 0.85f);
            AddDashSquares(taken);
            cooldown = Random.Range(3.0f, 4.0f);
        }

        /// <summary>One step of a Dark chain: a charge along <paramref name="dir"/>; the last step may be the feint instead.</summary>
        void ChainStep(Vector3 dir, float windup)
        {
            bool last = ChainLastStep;
            float recover = last ? 1.3f : 1.1f;
            if (!last || Random.value >= ChainFeintChance)
            {
                Charge(dir, FullLine, windup, recover);
                return;
            }
            var step = StepOf(dir);
            PhantomCharges(new[] { MySquare + new Vector2Int(step.x, 0), MySquare + new Vector2Int(0, step.y) },
                dir, windup, 20f, 16f, 30f, 0.75f);
            BeginFeint(dir, windup, recover, 0.75f, 20f);
        }

        protected override void OnKingDodged() => ChainKingDodged();
        protected override void OnWindup(float p) => ChainWindupEnd(p);
        protected override void OnAttackFinished() => ChainAttackFinished();

        protected override bool ContinueCombo()
        {
            if (!ChainNext()) return false;
            // His way: the diagonal from here toward him.
            Vector3 to = ToPlayer;
            ChainStep(new Vector3(to.x >= 0f ? 1f : -1f, 0f, to.z >= 0f ? 1f : -1f), ChainWindup);
            return true;
        }
    }
}
