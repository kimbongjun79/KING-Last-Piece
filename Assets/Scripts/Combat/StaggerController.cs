using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Stagger gauge for regular (non-boss) enemies. Bosses don't get this component (they keep their own poise).
    ///
    /// Classic (endless mode and the labs): hits flinch and fill the gauge. Attacking (super armor): no reaction, gauge
    /// still fills. Full gauge → Vulnerable: each hit pops the enemy up a little and cancels its action. Airborne: hits
    /// juggle it with shrinking, capped boosts. The gauge is frozen while Vulnerable/airborne and resets on get-up or
    /// timeout. When the guard recovers, hits fill no gauge for <see cref="StaggerProfile.recoveryImmunity"/> seconds, so
    /// a piece can't be broken again right away.
    ///
    /// Two-stage (<see cref="TwoStage"/>, the normal mode): a full gauge only <b>exposes</b> the piece ("취약": it keeps
    /// acting, hits push it back, damage taken is raised). A heavy attack or a counter on an exposed piece <b>breaks</b>
    /// it: that is the old Vulnerable (launched, juggled, stunned). An exposure nobody breaks times out and gives part of
    /// the posture back.
    /// </summary>
    [DisallowMultipleComponent]
    public class StaggerController : MonoBehaviour
    {
        public enum Reaction { None, Flinch, Launch, Push }

        public StaggerProfile Profile;
        /// <summary>Two-stage posture (see the class summary). Set by the piece when it is made.</summary>
        public bool TwoStage;
        public float Gauge { get; private set; }
        /// <summary>Stunned: a broken guard (classic) or a broken exposure (two-stage).</summary>
        public bool Vulnerable => vulnerableTimer > 0f;
        /// <summary>Two-stage only: posture is spent and the piece is open to a break.</summary>
        public bool Exposed => exposedTimer > 0f;
        /// <summary>Just recovered from a broken guard: hits fill no gauge for now.</summary>
        public bool Immune => immuneTimer > 0f;
        /// <summary>True for the hit that filled the gauge in the classic mode (used to play the "vulnerable" effect once).</summary>
        public bool JustBecameVulnerable { get; private set; }
        /// <summary>True for the hit that spent the posture in the two-stage mode.</summary>
        public bool JustBecameExposed { get; private set; }
        /// <summary>True for the hit that broke an exposed piece in the two-stage mode.</summary>
        public bool JustBroke { get; private set; }

        float decayTimer, vulnerableTimer, exposedTimer, immuneTimer;
        /// <summary>Seconds since the gauge last took posture damage (the fast refill waits for it).</summary>
        float quietTime;

        void ClearFlags()
        {
            JustBecameVulnerable = false;
            JustBecameExposed = false;
            JustBroke = false;
        }

        /// <param name="breaker">A heavy attack or a counter: it breaks an exposed piece (two-stage only).</param>
        public Reaction OnHit(float staggerDamage, bool superArmor, bool airborne, bool breaker = false)
        {
            ClearFlags();
            if (Vulnerable || airborne) return Reaction.Launch;  // gauge frozen; every hit launches
            if (TwoStage)
            {
                if (Exposed)
                {
                    if (!breaker) return Reaction.Push;
                    Break(Profile.stunDuration);
                    return Reaction.Launch;
                }
                if (!Immune) JustBecameExposed = Fill(staggerDamage);
                return superArmor ? Reaction.None : Reaction.Flinch;
            }
            if (!Immune && Fill(staggerDamage)) JustBecameVulnerable = true;
            return superArmor ? Reaction.None : Reaction.Flinch;
        }

        /// <summary>Fills the gauge without a hit reaction (e.g. a thrown piece crashing down). True if it broke (classic) or was exposed (two-stage).</summary>
        public bool Add(float staggerDamage)
        {
            ClearFlags();
            if (Vulnerable || Immune || Exposed) return false;
            bool filled = Fill(staggerDamage);
            if (TwoStage) JustBecameExposed = filled;
            else JustBecameVulnerable = filled;
            return filled;
        }

        /// <summary>Breaks the piece at once, exposed or not (the Stalemate's stun). Two-stage: the stunned state; classic: a full gauge.</summary>
        public void ForceBreak()
        {
            ClearFlags();
            if (Vulnerable) return;
            if (TwoStage)
            {
                Gauge = Profile.maxGauge;
                Break(Profile.stunDuration);
            }
            else if (Fill(Profile.maxGauge)) JustBecameVulnerable = true;
        }

        /// <summary>Adds to the gauge; true when that fills it (classic: the guard breaks; two-stage: the piece is exposed).</summary>
        bool Fill(float staggerDamage)
        {
            Gauge += staggerDamage;
            decayTimer = Profile.decayDelay;
            quietTime = 0f;
            if (Gauge < Profile.maxGauge) return false;
            Gauge = Profile.maxGauge;
            if (TwoStage) exposedTimer = Profile.exposedDuration;
            else vulnerableTimer = Profile.stunDuration;
            return true;
        }

        void Break(float stunSeconds)
        {
            exposedTimer = 0f;
            vulnerableTimer = Mathf.Max(0.05f, stunSeconds);
            JustBroke = true;
        }

        /// <summary>Back to normal (after getting up, or when Vulnerable times out).</summary>
        public void ResetGauge()
        {
            Gauge = 0f;
            vulnerableTimer = 0f;
            exposedTimer = 0f;
            decayTimer = 0f;
        }

        /// <summary>Advance timers. <paramref name="frozen"/> while airborne (or swung/thrown); <paramref name="holdRegen"/> stops the refill (mid-attack).</summary>
        public void Tick(float dt, bool frozen, bool holdRegen = false)
        {
            if (immuneTimer > 0f) immuneTimer -= dt;
            if (frozen) return;
            quietTime += dt;
            if (exposedTimer > 0f)
            {
                exposedTimer -= dt;
                if (exposedTimer <= 0f)
                {
                    // Nobody broke it: a part of the posture comes back (the gauge counts what is spent).
                    Gauge = Profile.maxGauge * (1f - Balance.D.twoStage.timeoutRestorePercent);
                    decayTimer = Profile.decayDelay;
                    quietTime = 0f;
                }
                return;
            }
            if (vulnerableTimer > 0f)
            {
                vulnerableTimer -= dt;
                if (vulnerableTimer <= 0f)
                {
                    // Out of the daze: a few seconds before the guard can be broken again.
                    ResetGauge();
                    immuneTimer = Profile.recoveryImmunity;
                }
                return;
            }
            if (holdRegen) return;
            // Slow refill after a short pause; left alone long enough, it refills very fast.
            if (decayTimer > 0f) decayTimer -= dt;
            else Gauge = Mathf.Max(0f, Gauge - (quietTime >= Profile.fastDelay ? Profile.fastDecayPerSecond : Profile.decayPerSecond) * dt);
        }
    }
}
