using UnityEngine;

namespace KingLastPiece
{
    // The power tree's charge-side items (design doc §5): 기 모으기, 오버차지, 기 저금통, 처형 장전, 슈퍼 아머.

    /// <summary>기 모으기: charge time −30%, a full-charge heavy deals +20%. Light gathers into the King while he charges.</summary>
    public sealed class ChargeUp : ItemEffect
    {
        public const string Key = "charge_up";
        const float ChargeTime = 0.7f, FullBonus = 1.2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new ChargeUp());

        bool fullRush;
        float gatherTimer;

        public override void ModifyStats(PlayerStats s) => s.heavyChargeTimeMult *= ChargeTime;

        public override void Tick(float dt)
        {
            if (!P.IsCharging) return;
            // Orbs of light drawn in toward the King (quicker as the charge fills).
            gatherTimer -= dt;
            if (gatherTimer > 0f) return;
            gatherTimer = Mathf.Lerp(0.12f, 0.05f, P.ChargeLevel);
            float s = P.ModelScale;
            Vector3 core = P.transform.position + Vector3.up * 1.1f * s;
            Vector3 from = core + Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * Random.Range(0.9f, 1.4f) * s
                           + Vector3.up * Random.Range(-0.6f, 0.6f) * s;
            PowerFx.Bolt(from, core, PowerFx.Tier(P.ChargeStep), 2, 0.05f, 0.12f);
        }

        public override void OnHeavyRelease(HeavyInfo hv) => fullRush = hv.full;
        public override void OnHeavyEnd(HeavyInfo hv) => fullRush = false;

        public override void ModifyOutgoing(HitContext h)
        {
            if (fullRush && h.isHeavy && h.kind == DamageKind.Direct) h.multiplier *= FullBonus;
        }
    }

    /// <summary>
    /// 오버차지: keep holding a full charge for 1 more second to overcharge — the rush deals ×1.5 and runs 50% farther,
    /// then the King reels for 0.4 s. Red lightning crackles around him and the screen edges darken while it holds.
    /// </summary>
    public sealed class Overcharge : ItemEffect
    {
        public const string Key = "overcharge";
        const float HoldPastFull = 1f, Damage = 1.5f, Dash = 1.5f, Stun = 0.4f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new Overcharge());

        float heldFull, crackleTimer;
        bool ready, rushing, inHeavy, stunPending;

        /// <summary>Overcharged now (charging past full, or the overcharged rush under way).</summary>
        public bool Active => ready || rushing;

        public override void ModifyStats(PlayerStats s)
        {
            if (ready || rushing) s.heavyDashMult *= Dash;
        }

        public override void Tick(float dt)
        {
            if (P.IsCharging)
            {
                if (P.ChargeLevel >= 1f)
                {
                    heldFull += dt;
                    if (!ready && heldFull >= HoldPastFull) Ignite();
                }
                else heldFull = 0f;
                PowerScreenFx.Overcharge(ready ? 1f : 0.35f * Mathf.Clamp01(heldFull / HoldPastFull));
                if (ready) Crackle(dt, 0.05f, 2);
            }
            else if (!rushing)
            {
                heldFull = 0f;
                ready = false;
            }
            if (rushing) Crackle(dt, 0.07f, 1);

            // The reel waits until the rush (and any follow-up rush) is over and the King is free.
            if (stunPending && !inHeavy && P.CanStartAction)
            {
                stunPending = false;
                Reel();
            }
        }

        void Ignite()
        {
            ready = true;
            Sfx.Play("STG_Vulnerable", P.FlatPos);
            P.Flash(PowerFx.Lightning * 1.6f, 0.12f);
            PowerFx.Crackle(P, 5);
            Effects.Shockwave(P.FlatPos, 1.8f * P.ModelScale, PowerFx.Lightning, 0.3f);
            GameManager.Instance.Rig.Shake(0.25f);
        }

        void Crackle(float dt, float every, int bolts)
        {
            crackleTimer -= dt;
            if (crackleTimer > 0f) return;
            crackleTimer = every;
            PowerFx.Crackle(P, bolts);
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            inHeavy = true;
            if (hv.followUp) return;
            rushing = ready;
            ready = false;
            heldFull = 0f;
            if (!rushing) return;
            PowerFx.Crackle(P, 6);
            Sfx.Play("STG_Break", P.FlatPos);
            GameManager.Instance.Rig.Kick(0.5f);
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (rushing && h.isHeavy && h.kind == DamageKind.Direct) h.multiplier *= Damage;
        }

        public override void OnHeavyEnd(HeavyInfo hv)
        {
            inHeavy = false;
            if (!rushing) return;
            rushing = false;
            stunPending = true;
            P.LockAttacks(Stun);
        }

        /// <summary>The price: the King staggers in place, smoking and crackling, unable to act.</summary>
        void Reel()
        {
            Sfx.Play("STG_Flinch", P.FlatPos);
            P.Flash(new Color(1.4f, 0.3f, 0.2f), 0.15f);
            Effects.Sparks(P.transform.position + Vector3.up * 1.4f * P.ModelScale, PowerFx.Lightning, 10, 4f);
            P.LockAttacks(Stun);
            P.BeginExternalAction(Stun, true, true, t =>
            {
                float k = Mathf.Clamp01(t / Stun);
                P.SetPose(BodyPose.P(tilt: -10f * Mathf.Sin(k * Mathf.PI), spin: Random.Range(-6f, 6f) * (1f - k), squash: -0.1f * (1f - k)));
                if (Random.value < 0.25f) PowerFx.Crackle(P, 1);
            });
        }
    }

    /// <summary>기 저금통: every light hit banks +5% for the next heavy (up to +100%); the heavy spends it all.</summary>
    public sealed class PowerBank : ItemEffect
    {
        public const string Key = "power_bank";
        const int MaxStacks = 20;
        const float PerStack = 0.05f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new PowerBank());

        static readonly string[] labels = new string[MaxStacks + 1];
        int stacks;
        float banked;

        public override void OnHit(HitContext h)
        {
            if (h.kind != DamageKind.Direct || h.isHeavy || (h.sourceId != "light" && h.sourceId != "gap") || stacks >= MaxStacks) return;
            stacks++;
            // A coin's clink of gold every fifth deposit; a ring when full.
            if (stacks % 5 == 0)
            {
                Effects.Sparks(P.transform.position + Vector3.up * 1.3f * P.ModelScale, PowerFx.TierGold, stacks >= MaxStacks ? 14 : 6, 3f);
                if (stacks >= MaxStacks)
                {
                    Effects.Shockwave(P.FlatPos, 1.4f * P.ModelScale, PowerFx.TierGold, 0.3f);
                    Sfx.Play("PL_Dodge_Recharge", P.FlatPos);
                }
            }
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            banked = stacks * PerStack;
            stacks = 0;
            if (banked <= 0f) return;
            // The bank breaks open: gold bursts off the King as the rush springs out.
            Effects.Sparks(P.transform.position + Vector3.up * P.ModelScale, PowerFx.TierGold, 6 + Mathf.RoundToInt(24f * banked), 7f);
            Effects.Shockwave(P.FlatPos, (1.2f + 1.3f * banked) * P.ModelScale, PowerFx.TierGold, 0.35f);
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (banked > 0f && h.isHeavy && h.kind == DamageKind.Direct) h.multiplier *= 1f + banked;
        }

        public override void OnHeavyEnd(HeavyInfo hv) => banked = 0f;

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = (float)stacks / MaxStacks;
            label = labels[stacks] ??= $"기 저금통 +{stacks * 5}%";
            color = PowerFx.TierGold;
            return true;
        }
    }

    /// <summary>처형 장전: a kill by the heavy loads the next heavy — its charge completes the moment it starts.</summary>
    public sealed class KillReload : ItemEffect
    {
        public const string Key = "kill_reload";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new KillReload());

        static readonly Color Loaded = new Color(1f, 0.45f, 0.18f);
        bool loaded;
        float glintTimer;

        public override void OnKill(EnemyBase e, HitContext h)
        {
            if (loaded || !h.isHeavy || h.kind != DamageKind.Direct) return;
            loaded = true;
            Sfx.Play("PL_Dodge_Recharge", P.FlatPos);
            Effects.Sparks(P.transform.position + Vector3.up * 1.2f * P.ModelScale, Loaded, 12, 5f);
        }

        public override void Tick(float dt)
        {
            if (!loaded) return;
            if (P.IsCharging && P.ChargeLevel < 1f)
            {
                loaded = false;
                P.CompleteCharge();
                // Chambered: the charge slams full at once.
                Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
                Effects.Shockwave(P.FlatPos, 2.2f * P.ModelScale, Loaded, 0.3f);
                Effects.Sparks(P.transform.position + Vector3.up * 1.2f * P.ModelScale, Loaded, 18, 6f);
                GameManager.Instance.Rig.Kick(0.3f);
                return;
            }
            // Loaded: a glint at the King's crown now and then.
            glintTimer -= dt;
            if (glintTimer > 0f) return;
            glintTimer = 0.3f;
            Effects.Sparks(P.transform.position + Vector3.up * 1.9f * P.ModelScale, Loaded, 2, 1.5f);
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = 1f;
            label = "처형 장전";
            color = Loaded;
            return loaded;
        }
    }

    /// <summary>슈퍼 아머: while charging the heavy the King takes 50% less damage and is neither shoved nor staggered.</summary>
    public sealed class SuperArmorItem : ItemEffect
    {
        public const string Key = "super_armor";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new SuperArmorItem());

        static readonly Color Steel = new Color(0.82f, 0.88f, 1f);
        float sheenTimer;

        public override void Tick(float dt)
        {
            if (!P.IsCharging) return;
            P.SuperArmor = true;
            // A steel sheen running up the King while he holds his ground.
            sheenTimer -= dt;
            if (sheenTimer > 0f) return;
            sheenTimer = 0.18f;
            Vector3 at = P.FlatPos + Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * 0.4f * P.ModelScale;
            PowerFx.Bolt(at + Vector3.up * 0.2f * P.ModelScale, at + Vector3.up * 1.9f * P.ModelScale, Steel, 1, 0f, 0.1f);
        }

        public override void OnTakeHit(ref float damage, EnemyBase from)
        {
            if (!P.IsCharging) return;
            damage *= 0.5f;
            Sfx.Play("HIT_Armor", P.transform.position + Vector3.up);
            P.Flash(Steel * 1.5f, 0.1f);
            Effects.Sparks(P.transform.position + Vector3.up * 1.2f * P.ModelScale, Steel, 14, 6f);
        }
    }
}
