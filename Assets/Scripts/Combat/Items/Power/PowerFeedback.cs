using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The 무쌍 mode's power feel, on every blow of the King (design doc §5.1) and on the charged heavy (§5.2). Not an item:
    /// <see cref="PowerFeedbackDriver"/> keeps it in the hub during endless runs only (normal mode never has it).
    /// <list type="bullet">
    /// <item>Hit-stop (once per attack), camera shake and knockback grow with the blow's damage (log scale: 10 → 1000).</item>
    /// <item>A kill with a large overkill shatters the piece and throws the rubble far.</item>
    /// <item>A blow of 500+: a short world slow motion and a crack decal on the board.</item>
    /// <item>Charge colour tiers (orange → red → crimson) with a sound per step; a full-charge release freezes the screen in
    /// black and white for 0.1 s.</item>
    /// </list>
    /// </summary>
    public sealed class PowerFeedback : ItemEffect
    {
        public const string EffectId = "power_feedback";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new PowerFeedback());

        // ---------------------------------------------------------------- tuning
        /// <summary>Damage at which the feedback starts growing, and where it is at its largest (log scale between).</summary>
        const float FeelMin = 10f, FeelMax = 1000f;
        const float StopMin = 0.04f, StopMax = 0.15f;
        const float ShakeMin = 0.06f, ShakeMax = 0.7f;
        const float KnockMin = 0.08f, KnockMax = 1.3f;
        /// <summary>Over Drive's six-hit chain keeps its hit-stops this short.</summary>
        const string LightspeedKey = "ks_lightspeed";
        const float LightspeedStop = 0.01f;
        /// <summary>A blow this big slows the world and cracks the board.</summary>
        public const float MegaHit = 500f;
        /// <summary>Overkill (damage beyond the remaining health) of at least this share of the piece's max health shatters it.</summary>
        const float ShatterOverkill = 1f;
        /// <summary>A piece the heavy kills holds its collapse this long (the death presentation's timing).</summary>
        const float HeavyCollapseDelay = 0.36f;
        /// <summary>Real seconds before the full-charge black and white may show again.</summary>
        const float MonoCooldown = 1.5f;

        /// <summary>0 at <see cref="FeelMin"/> damage … 1 at <see cref="FeelMax"/>.</summary>
        public static float Feel(float damage) => Mathf.Clamp01(Mathf.Log10(Mathf.Max(1f, damage) / FeelMin) / Mathf.Log10(FeelMax / FeelMin));

        readonly Dictionary<HitContext, float> healthBefore = new Dictionary<HitContext, float>();
        bool stopUsed;            // this attack already had its hit-stop
        float looseStopReadyAt;   // hit-stop pacing for blows outside an attack (effects, counters)
        float megaReadyAt;
        int prevChargeStep;

        public override void OnAcquire() => P.ChargeTint = PowerFx.TierFunc;

        public override void OnRemove()
        {
            if (P != null && P.ChargeTint == PowerFx.TierFunc) P.ChargeTint = null;
        }

        public override void Tick(float dt)
        {
            // Charge step sounds (the controller's step flash already wears the tier colour).
            int step = P.IsCharging ? P.ChargeStep : 0;
            if (step > prevChargeStep && step >= 2) Sfx.Play(step >= 3 ? "IMP_GroundCrack" : "ATK_Stomp_Charge", P.FlatPos);
            prevChargeStep = step;
        }

        public override void OnAttackStart(AttackInfo a) => stopUsed = false;

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            // Full charge: the world holds still in black and white for an instant, then the cut (the colour drain at most
            // every MonoCooldown seconds, shared with the crit's inverted frame; the stop and the sound every time).
            if (hv.full && !hv.followUp)
            {
                if (PowerScreenFx.TryScreenFlash(MonoCooldown)) PowerScreenFx.Monochrome(0.1f);
                GameManager.Instance.ExtendHitStop(0.1f);
                Sfx.Play("IMP_BoardRipple", P.FlatPos);
            }
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.target != null) healthBefore[h] = h.target.Health;
        }

        public override void OnHit(HitContext h)
        {
            if (h.quiet) return;

            var game = GameManager.Instance;
            float t = Feel(h.finalDamage);
            // Hit-stop (the King's own blows): one per attack (a sweep hits pieces on successive frames), paced outside one.
            bool inAttack = h.attackIndex != -2 || h.isHeavy || h.sourceId == "gap";
            if (h.kind == DamageKind.Direct && (inAttack ? !stopUsed : Time.time >= looseStopReadyAt))
            {
                if (inAttack) stopUsed = true;
                else looseStopReadyAt = Time.time + 0.25f;
                float stop = Mathf.Lerp(StopMin, StopMax, t);
                // Over Drive's fast hits stop only briefly.
                bool lightspeed = h.attackIndex >= 0 && P.Has(LightspeedKey);
                game.HitStop(lightspeed ? LightspeedStop : stop);
            }
            game.Rig.Shake(Mathf.Lerp(ShakeMin, ShakeMax, t));
            if (!h.killed && h.target != null) h.target.Knock(h.source, Mathf.Lerp(KnockMin, KnockMax, t));

            if (h.finalDamage >= MegaHit && Time.unscaledTime >= megaReadyAt)
            {
                megaReadyAt = Time.unscaledTime + 0.8f;
                if (!game.SlowMoActive) game.SlowMo(0.3f, 0.1f);
                float size = Mathf.Lerp(2.6f, 4.6f, Mathf.Clamp01((h.finalDamage - MegaHit) / 1500f));
                CrackDecalFx.Spawn(h.position, size, 1f);
                game.Rig.Kick(0.7f);
            }
        }

        public override void OnKill(EnemyBase e, HitContext h)
        {
            // A piece the heavy kills holds its collapse for a beat.
            if (h.isHeavy) e.DeathDelay = Mathf.Max(e.DeathDelay, HeavyCollapseDelay);
            if (!healthBefore.TryGetValue(h, out float before) || e.MaxHealth <= 0f) return;
            float overkill = (h.finalDamage - before) / e.MaxHealth;
            if (overkill < ShatterOverkill) return;
            // Shattered: the rubble bursts and flies off along the blow.
            e.DeathForce = Mathf.Clamp(3f + 1.2f * overkill, 3.5f, 6.5f);
            Vector3 at = e.transform.position + Vector3.up;
            Effects.Sparks(at, PowerFx.Orange, 22, 9f);
            ItemVfx.Shockwave(e.FlatPos, e.Radius + 1.4f, PowerFx.Orange, 0.3f);
            Sfx.Play("STG_Break", at);
        }
    }
}
