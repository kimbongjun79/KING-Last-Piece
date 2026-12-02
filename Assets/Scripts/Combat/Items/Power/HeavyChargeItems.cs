using UnityEngine;

namespace KingLastPiece
{
    // The heavy route's charge-side items (design doc v0.3 §6): 기 모으기, 오버차지, 처형 장전. Each reads the melee charge
    // and, with 공전 탄환, the volley's own charge (OrbitBullets.IsCharging / Focus / CompleteCharge).

    /// <summary>기 모으기: charge time −30%, full-charge damage +20% (the rush, or the volley's shots).</summary>
    public sealed class ChargeUp : ItemEffect
    {
        public const string Key = "charge_up";
        const float ChargeTime = 0.7f, FullBonus = 1.2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new ChargeUp());

        bool fullRush;

        public override void ModifyStats(PlayerStats s) => s.heavyChargeTimeMult *= ChargeTime;
        public override void OnHeavyRelease(HeavyInfo hv) => fullRush = hv.full;
        public override void OnHeavyEnd(HeavyInfo hv) => fullRush = false;

        public override void ModifyOutgoing(HitContext h)
        {
            if (fullRush && h.isHeavy && h.kind == DamageKind.Direct) h.multiplier *= FullBonus;
        }
    }

    /// <summary>
    /// 오버차지: keep holding a full charge for 0.5 more seconds to overcharge — the heavy (rush or volley shot) deals ×1.8 and
    /// the rush runs 50% farther, then the King reels for 0.4 s. Heat, not electricity: the screen edges darken and red
    /// sparks spit from the King while it holds.
    /// </summary>
    public sealed class Overcharge : ItemEffect
    {
        public const string Key = "overcharge";
        const float HoldPastFull = 0.5f, Damage = 1.8f, Dash = 1.5f, Stun = 0.4f, SparkEvery = 0.22f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new Overcharge());

        float heldFull, spark;
        bool ready, rushing, inHeavy, stunPending;

        /// <summary>Overcharged now (charging past full, or the overcharged heavy under way).</summary>
        public bool Active => ready || rushing;

        /// <summary>The heavy is charging now, and at full charge: the melee charge, or 공전 탄환's volley charge.</summary>
        bool Charging(out bool full)
        {
            var orbit = P.Hub.Get<OrbitBullets>();
            if (orbit != null)
            {
                full = orbit.IsCharging && orbit.Focus >= 1f;
                return orbit.IsCharging;
            }
            full = P.IsCharging && P.ChargeLevel >= 1f;
            return P.IsCharging;
        }

        public override void ModifyStats(PlayerStats s)
        {
            if (ready || rushing) s.heavyDashMult *= Dash;
        }

        public override void Tick(float dt)
        {
            bool charging = Charging(out bool full);
            if (charging)
            {
                if (full)
                {
                    heldFull += dt;
                    if (!ready && heldFull >= HoldPastFull) Ignite();
                }
                else heldFull = 0f;
            }
            else if (!rushing)
            {
                heldFull = 0f;
                ready = false;
            }
            if (ready || rushing)
            {
                PowerScreenFx.Overcharge(1f);
                spark -= dt;
                if (spark <= 0f)
                {
                    spark = SparkEvery;
                    ItemFx.Play("Sparks explode red", P.transform.position + Vector3.up * 1.1f * P.ModelScale, PowerFx.Red,
                        P.ModelScale * 0.8f, gap: 0.05f);
                }
            }

            // The reel waits until the heavy (and any follow-up) is over and the King is free.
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
            ItemFx.Play("vfx_Shockwave_01", P.FlatPos, PowerFx.Red, 1.6f * P.ModelScale);
            P.Flash(PowerFx.Red * 1.6f, 0.15f);
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            inHeavy = true;
            if (hv.followUp) return;
            rushing = ready;
            ready = false;
            heldFull = 0f;
            if (!rushing) return;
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

        /// <summary>The price: the King staggers in place, unable to act.</summary>
        void Reel()
        {
            Sfx.Play("STG_Flinch", P.FlatPos);
            P.LockAttacks(Stun);
            P.BeginExternalAction(Stun, true, true, t =>
            {
                float k = Mathf.Clamp01(t / Stun);
                P.SetPose(BodyPose.P(tilt: -10f * Mathf.Sin(k * Mathf.PI), spin: Random.Range(-6f, 6f) * (1f - k), squash: -0.1f * (1f - k)));
            });
        }
    }

    /// <summary>
    /// 처형 장전 (kill_reload, rework v0.4): killing any piece — by any blow — loads the next heavy: its charge (melee or
    /// 공전 탄환's volley) completes the moment it starts. Spending the load starts a 3 s cooldown during which kills don't
    /// load again. A loaded charge cut short before its release (a roll, a stagger) keeps the load for the next one.
    /// The HUD gauge shows it loaded, cooling down, or waiting for a kill.
    /// </summary>
    public sealed class KillReload : ItemEffect
    {
        public const string Key = "kill_reload";
        const float Cooldown = 3f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new KillReload());

        static readonly Color Loaded = PowerFx.Orange;
        static readonly Color Waiting = new Color(0.55f, 0.24f, 0.08f);
        static readonly Color Cooling = new Color(0.4f, 0.36f, 0.34f);
        /// <summary>The next charge completes at once.</summary>
        bool loaded;
        /// <summary>The charge under way was completed by the load (not yet released).</summary>
        bool chambered;
        float readyAt;

        bool Ready => Time.time >= readyAt;

        public override void OnKill(EnemyBase e, HitContext h)
        {
            if (loaded || chambered || !Ready) return;
            loaded = true;
            ItemFx.Play("Sparks explode red", P.transform.position + Vector3.up * 1.1f * P.ModelScale,
                PowerFx.Red, P.ModelScale);
            Sfx.Play("PL_Dodge_Recharge", P.FlatPos);
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            // The loaded charge went off: the load is spent (its cooldown already runs).
            if (!hv.followUp) chambered = false;
        }

        public override void Tick(float dt)
        {
            var orbit = P.Hub.Get<OrbitBullets>();
            bool charging = orbit != null ? orbit.IsCharging : P.IsCharging;
            bool full = orbit != null ? orbit.Focus >= 1f : P.ChargeLevel >= 1f;
            // The loaded charge was cut short (a roll, a stagger) before its release: the load is kept for the next one.
            if (chambered && !charging)
            {
                chambered = false;
                loaded = true;
                readyAt = 0f;
            }
            if (!loaded || !charging || full) return;
            loaded = false;
            chambered = true;
            readyAt = Time.time + Cooldown;
            if (orbit != null) orbit.CompleteCharge();
            else P.CompleteCharge();
            // Chambered: the charge slams full at once.
            Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
            var g = GameManager.Instance;
            if (g != null && g.Rig != null) g.Rig.Kick(0.3f);
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            if (loaded || chambered)
            {
                fill01 = 1f;
                label = Loc.T("장전 완료", "Loaded");
                color = Loaded;
            }
            else if (!Ready)
            {
                fill01 = 1f - Mathf.Clamp01((readyAt - Time.time) / Cooldown);
                label = Loc.T("처형 장전", "Kill Reload");
                color = Cooling;
            }
            else
            {
                fill01 = 1f;
                label = Loc.T("처형 장전", "Kill Reload");
                color = Waiting;
            }
            return true;
        }
    }
}
