using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Rook: heavy, armored. Slides along ranks and files to the nearest square on the King's rank or file (2 squares
    /// out or more), then rams down that line. When the King steps next to it, it slams the squares around itself.
    /// Dark: the slam strikes two squares out (a 5×5 block, corners cut), and its rams come in chains of three. When the
    /// King gets out of a ram (rolling, or walking off its line), the rook stops level with where he was and at once
    /// winds up a ram his way; getting out again draws the third. The third may be a feint (30%): the very same ram
    /// warning, faintly violet, while phantoms from the squares beside it ram the lines either side of its own and it
    /// stays put — the King is safe where he is. The chain runs all its rams, landed or dodged (perfectly too); after it
    /// the rook stands still for 2.5 seconds.
    /// </summary>
    public class RookEnemy : EnemyBase
    {
        bool wasReady;
        const int ChainLength = 3;
        /// <summary>Seconds it stands still after a chain.</summary>
        const float ChainRest = 2.5f;

        protected override void Configure()
        {
            SetDisplayName("흑색 룩", "Black Rook");
            SetHealth(Balance.D.rook.health);
            SetRadius(0.55f);
            moveSpeed = 2.8f;
        }

        protected override StaggerProfile CreateStaggerProfile() => Balance.Profile(Balance.D.rook);
        protected override float NormalModeKingRatio => Balance.D.rook.kingRatio;

        protected override void Think(float dt)
        {
            Vector3 to = ToPlayer;
            FaceTowards(to, 240f);
            bool dark = EliteTier >= 1;
            // Spent after a chain: it stands still (a long opening).
            if (ChainResting) return;

            // Crowded: the King is close (a neighbouring square; two squares for a Dark rook) — hold ground and slam.
            if (dark ? BoardSlots.Chebyshev(MySquare, KingSquare) <= 2 && to.magnitude < 4.8f
                     : BoardSlots.Chebyshev(MySquare, KingSquare) <= 1 && to.magnitude < 2.6f)
            {
                if (!CanAttackNow) return;
                EndChain();
                BeginAttack(new AttackPlan
                {
                    kind = AtkKind.Slam, windup = dark ? 0.85f : 0.75f, active = 0.14f, recover = 1.0f,
                    damage = 22f, poise = 40f, radius = dark ? 4.6f : 2.6f, squares = dark ? BlockOf(MySquare, 2, true) : null,
                });
                cooldown = Random.Range(1.6f, 2.4f);
                return;
            }

            UpdateSlot(BoardSlots.RookSlots);
            bool ready = ReadyAtAttackSlot;
            if (ready && !wasReady) Sfx.Play("ROOK_Align", transform.position);
            wasReady = ready;

            if (ready)
            {
                if (CanAttackNow)
                {
                    if (JointStrike.TryLead(this)) return;
                    Vector3 dir = BoardSlots.LineDirection(MySquare, KingSquare);
                    cooldown = Random.Range(2f, 3f);
                    if (dark && ChainReady)
                    {
                        BeginChain(ChainLength, ChainRest);
                        ChainStep(dir, 0.75f);
                    }
                    else
                    {
                        EndChain();
                        Ram(dir, FullLine, 0.75f, 1.1f);
                    }
                }
                return;
            }
            MoveToSlot(Gait.Orthogonal, moveSpeed, dt);
        }

        void Ram(Vector3 dir, float length, float windup, float recover) => BeginAttack(new AttackPlan
        {
            kind = AtkKind.Dash, dir = dir, windup = windup, recover = recover,
            length = length, speed = 22f, damage = 22f, poise = 50f, radius = 0.9f
        });

        // Joint strike: one ram from its line (a Dark rook's chain left out), not when the King crowds it (that's the slam).
        const float RamWindup = 0.75f, RamSpeed = 22f;
        protected override bool JointFree => !ChainResting;
        protected override bool JointInPlace => ReadyAtAttackSlot && BoardSlots.Chebyshev(MySquare, KingSquare) > (EliteTier >= 1 ? 2 : 1);
        internal override float JointWindup => RamWindup * WindupScale;
        internal override float JointTravel => DashTravel(BoardSlots.LineDirection(MySquare, KingSquare), RamSpeed);
        internal override void StartJoint(float windup, System.Collections.Generic.HashSet<Vector2Int> taken)
        {
            EndChain();
            Ram(BoardSlots.LineDirection(MySquare, KingSquare), FullLine, windup / WindupScale, 1.1f);
            AddDashSquares(taken);
            cooldown = Random.Range(2f, 3f);
        }

        /// <summary>One step of a Dark chain: a ram along <paramref name="dir"/>; the last step may be the feint instead.</summary>
        void ChainStep(Vector3 dir, float windup)
        {
            bool last = ChainLastStep;
            float recover = last ? 1.3f : 1.1f;
            if (!last || Random.value >= ChainFeintChance)
            {
                Ram(dir, FullLine, windup, recover);
                return;
            }
            var s = StepOf(dir);
            PhantomCharges(new[] { MySquare + new Vector2Int(-s.y, s.x), MySquare + new Vector2Int(s.y, -s.x) },
                dir, windup, 22f, 22f, 50f, 0.9f);
            BeginFeint(dir, windup, recover, 0.9f, 22f);
        }

        protected override void OnKingDodged() => ChainKingDodged();
        protected override void OnWindup(float p) => ChainWindupEnd(p);
        protected override void OnAttackFinished() => ChainAttackFinished();

        protected override bool ContinueCombo()
        {
            if (!ChainNext()) return false;
            // His way: the straight line from here toward him.
            ChainStep(Snap4(ToPlayer), ChainWindup);
            return true;
        }
    }
}
