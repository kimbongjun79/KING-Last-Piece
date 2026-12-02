using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Pawn: foot soldier, outside the board-slot system. It walks straight at the King, stops about one square away,
    /// and while it waits for its turn circles him at that distance; then it thrusts along the nearest of the 8 chess
    /// directions toward him — fixed the moment the wind-up starts. Pawns have their own attack turns (two at a time),
    /// so they keep pressing while the bigger pieces take theirs. Slow wind-up: dangerous in numbers, punishable alone.
    /// Dark: a longer thrust from farther out, and a second thrust right after, re-aimed at the King.
    /// </summary>
    public class PawnEnemy : EnemyBase
    {
        const float Windup = 1.2f, Reach = 1.7f, Hold = 1.9f;
        const float DarkReach = 3.4f, DarkHold = 2.7f, FollowWindup = 0.6f;
        float circleSign;
        int thrustsLeft;

        protected override void Configure()
        {
            SetDisplayName("흑색 폰", "Black Pawn");
            SetHealth(Balance.D.pawn.health);
            SetRadius(0.45f);
            moveSpeed = 2.6f;
            circleSign = Random.value < 0.5f ? -1f : 1f;
        }

        protected override StaggerProfile CreateStaggerProfile() => Balance.Profile(Balance.D.pawn);
        protected override float NormalModeKingRatio => Balance.D.pawn.kingRatio;

        float HoldDistance => EliteTier >= 1 ? DarkHold : Hold;
        float ReachLength => EliteTier >= 1 ? DarkReach : Reach;

        protected override void Think(float dt)
        {
            Vector3 to = ToPlayer;
            float d = to.magnitude;
            float hold = HoldDistance;
            FaceTowards(to, 300f);

            if (d > hold + 0.3f)
            {
                // Close in, aiming for the point one square short of the King.
                MoveTowards(Player.FlatPos - to.normalized * hold, moveSpeed, dt);
                return;
            }

            if (CanAttackNow)
            {
                thrustsLeft = EliteTier >= 1 ? 1 : 0;
                Thrust(Windup, thrustsLeft > 0 ? 0.3f : 0.8f);
                cooldown = Random.Range(2.6f, 3.8f);
                return;
            }

            // Waiting for a turn: circle the King at about a square's distance (drift back out if crowded in).
            Vector3 rr = d > 0.01f ? -to / d : Vector3.back;
            Vector3 tangent = Vector3.Cross(Vector3.up, rr) * circleSign;
            Vector3 drift = rr * Mathf.Clamp(hold - d, -0.5f, 0.5f);
            MoveTowards(FlatPos + (tangent * 0.5f + drift) * 2f, moveSpeed * 0.45f, dt);
        }

        /// <summary>Thrust along the nearest of the 8 chess directions (straight or diagonal), fixed from here on.</summary>
        void Thrust(float windup, float recover)
        {
            Vector3 to = ToPlayer;
            BeginAttack(ThrustPlan(BoardSlots.Snap8(to), windup, recover, Mathf.Max(ReachLength, Mathf.Min(to.magnitude + 0.4f, ReachLength + 1.2f))));
        }

        AttackPlan ThrustPlan(Vector3 dir, float windup, float recover, float length) => new AttackPlan
        {
            // 0.3 s, eased in and out (EnemyBase): the thrust reaches the King ≈ 0.1 s after the wind-up [제안 - 개발 기본값].
            kind = AtkKind.Lunge, dir = dir, windup = windup, active = 0.3f, recover = recover,
            length = length, damage = 10f, poise = 15f, radius = 0.7f, trackUntil = 0f
        };

        protected override bool ContinueCombo()
        {
            if (thrustsLeft <= 0) return false;
            thrustsLeft--;
            Thrust(FollowWindup, 0.9f);
            cooldown = Mathf.Max(cooldown, Random.Range(2.2f, 3.2f));   // a breather after the pair
            return true;
        }
    }
}
