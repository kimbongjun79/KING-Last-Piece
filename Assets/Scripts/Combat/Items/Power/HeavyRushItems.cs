using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Double Heavy (double_dash): after a FULL-charge heavy — a melee rush or an orbit-bullet volley
    /// shot — the next heavy whose charge starts within 2 s charges 90% faster (charge time ×0.1) and its direct blows deal
    /// ×0.5. Each such quick heavy re-opens the 2 s window, so they can be strung together. The window opens at the heavy's
    /// release and is refreshed when it ends.
    /// </summary>
    public sealed class DoubleDash : ItemEffect
    {
        public const string Key = "double_dash";
        const float Window = 2f, ChargeTime = 0.1f, Damage = 0.5f;
        static readonly Color Hot = PowerFx.Orange;
        static readonly Color Idle = new Color(0.5f, 0.3f, 0.15f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new DoubleDash());

        float windowUntil = -1f;
        /// <summary>A charge (melee or volley) is under way, as seen last frame.</summary>
        bool charging;
        /// <summary>The charge under way started inside the window: it runs fast.</summary>
        bool fastCharge;
        /// <summary>The melee heavy under way came from a fast charge: its blows deal ×0.5.</summary>
        bool fastHeavy;
        /// <summary>Recent 공전 탄환 volleys fired from a fast charge (ids, a small ring): their rounds deal ×0.5.</summary>
        readonly int[] fastVolleys = { -1, -1, -1, -1, -1, -1, -1, -1 };
        int fastVolleyHead;

        bool WindowOpen => Time.time <= windowUntil;
        bool Orbit => P.Has(OrbitBullets.EffectId);

        bool Charging()
        {
            var orbit = P.Hub.Get<OrbitBullets>();
            return orbit != null ? orbit.IsCharging : P.IsCharging;
        }

        public override void ModifyStats(PlayerStats s)
        {
            // Before a charge starts the open window already applies, so its first frame is fast too.
            if (fastCharge || (!charging && WindowOpen)) s.heavyChargeTimeMult *= ChargeTime;
        }

        public override void Tick(float dt)
        {
            bool now = Charging();
            if (now && !charging) fastCharge = WindowOpen;
            // Released (OnHeavyRelease already took it) or cut short (a roll): the quick charge is gone either way.
            if (!now) fastCharge = false;
            charging = now;
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            bool fast = fastCharge && !hv.followUp;
            fastCharge = false;
            if (Orbit)
            {
                if (fast)
                {
                    fastVolleys[fastVolleyHead] = OrbitBullets.LastVolley;
                    fastVolleyHead = (fastVolleyHead + 1) % fastVolleys.Length;
                }
            }
            else fastHeavy = fast;
            if (hv.full || fast) windowUntil = Time.time + Window;
        }

        public override void OnHeavyEnd(HeavyInfo hv)
        {
            bool fast = !Orbit && fastHeavy;
            if (!Orbit) fastHeavy = false;
            if (hv.full || fast) windowUntil = Mathf.Max(windowUntil, Time.time + Window);
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (!h.isHeavy || h.kind != DamageKind.Direct) return;
            bool fast = h.sourceId == OrbitBullets.SourceId && OrbitBullets.Striking
                ? FastVolley(OrbitBullets.StrikingVolley)
                : fastHeavy;
            if (fast) h.multiplier *= Damage;
        }

        bool FastVolley(int id)
        {
            for (int i = 0; i < fastVolleys.Length; i++)
                if (fastVolleys[i] == id) return true;
            return false;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = fastCharge ? 1f : Mathf.Clamp01((windowUntil - Time.time) / Window);
            label = Loc.T("더블 강타", "Double Strike");
            color = fastCharge ? Hot : Color.Lerp(Idle, Hot, 0.6f);
            return fastCharge || WindowOpen;
        }

        public override void OnRemove()
        {
            windowUntil = -1f;
            charging = fastCharge = fastHeavy = false;
        }
    }
}
