using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 치명 폭주 (crit_frenzy, rare): one blow that sets off two or more extra crits → crit damage +50% for three seconds.
    /// While it lasts the screen edges glow red-gold (<see cref="EdgeGlow"/>, drawn by the HUD).
    /// </summary>
    public sealed class CritFrenzy : CritEffect
    {
        public const string Id_ = "crit_frenzy";
        const int NeedExtras = 2;
        const float Duration = 3f, Bonus = 0.5f, GlowFade = 0.3f;
        static readonly Color Gauge = new Color(1f, 0.4f, 0.15f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new CritFrenzy());

        float left;

        /// <summary>The frenzy's screen-edge glow for the King's held frenzy: 1 while it lasts, fading out over its last 0.3 s.</summary>
        public static float EdgeGlow(PlayerController p)
        {
            var f = p != null ? p.Hub.Get<CritFrenzy>() : null;
            return f != null && f.left > 0f ? Mathf.Clamp01(f.left / GlowFade) : 0f;
        }

        public override void OnExtraCritsRolled(int count)
        {
            if (count < NeedExtras) return;
            if (left <= 0f)
            {
                P.Flash(new Color(1.6f, 0.7f, 0.25f), 0.25f);
                Effects.Sparks(P.transform.position + Vector3.up * 1.2f, new Color(1f, 0.45f, 0.12f), 14, 5f);
                Sfx.Play("HIT_CritFrenzy", P.FlatPos);
            }
            left = Duration;
        }

        public override void ModifyStats(PlayerStats s)
        {
            if (left > 0f) s.critDamage += Bonus;
        }

        public override void Tick(float dt)
        {
            if (left > 0f) left -= dt;
        }

        public override void OnRemove() => left = 0f;

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = Mathf.Clamp01(left / Duration);
            label = "치명 폭주";
            color = Gauge;
            return left > 0f;
        }
    }

    /// <summary>
    /// 연쇄 번개 (chain_lightning, epic): every crit and every extra crit sends lightning leaping from the struck piece to the
    /// nearest other piece and on from there (two jumps), each bolt 60% of the crit blow's base damage as derived damage
    /// (never crits). Ported from the classic special.
    /// </summary>
    public sealed class ChainLightning : CritEffect
    {
        public const string Id_ = "chain_lightning";
        public const string SourceId = "chain_lightning";
        const float Range = 5f, Share = 0.6f, Stagger = 8f;
        const int Jumps = 2;
        // Burst limiter (many crits in one sweep): up to Bucket chains at once, refilling Refill per second.
        const float Bucket = 8f, Refill = 16f;
        static readonly Color Spark = new Color(0.75f, 0.88f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new ChainLightning());

        readonly HashSet<EnemyBase> struck = new HashSet<EnemyBase>();
        float tokens = Bucket;

        public override void Tick(float dt) => tokens = Mathf.Min(Bucket, tokens + Refill * dt);

        public override void OnHit(HitContext h)
        {
            if (!h.isCrit || h.sourceId == OverCrit.SourceId || h.sourceId == SourceId) return;
            Chain(h.target, h.target != null ? h.target.transform.position : h.position, h.baseDamage);
        }

        public override void OnExtraCrit(EnemyBase target, Vector3 at, Vector3 dir, int index, float dealt, float sourceBase) =>
            Chain(target, at, sourceBase);

        void Chain(EnemyBase from, Vector3 at, float baseDamage)
        {
            if (tokens < 1f || baseDamage <= 0f) return;
            tokens -= 1f;
            var g = GameManager.Instance;
            if (g == null) return;
            struck.Clear();
            if (from != null) struck.Add(from);
            Vector3 cur = new Vector3(at.x, 0f, at.z);
            Vector3 a = from != null ? from.Visual.position + Vector3.up * 1.1f : cur + Vector3.up * 1.1f;
            float damage = baseDamage * Share;
            bool any = false;
            for (int j = 0; j < Jumps; j++)
            {
                EnemyBase next = null;
                float best = float.MaxValue;
                foreach (var e in g.Enemies)
                {
                    if (e == null || e.IsDead || !e.Targetable || struck.Contains(e)) continue;
                    float d = (e.FlatPos - cur).magnitude;
                    if (d < best && d <= Range + e.Radius) { best = d; next = e; }
                }
                if (next == null) break;
                struck.Add(next);
                Vector3 b = next.Visual.position + Vector3.up * 1.1f;
                RangedFx.Bolt(a, b);
                RangedFx.Burst(b, 1.5f, Spark, 0.24f);
                if (j == 0) RangedFx.Burst(a, 1.2f, Spark, 0.2f);
                Vector3 dir = next.FlatPos - cur;
                if (P.DealDamage(next, damage, DamageKind.Derived, SourceId, dir, allowCrit: false, stagger: Stagger) > 0f)
                    Effects.Sparks(b, Spark, 5, 5f);
                any = true;
                cur = next.FlatPos;
                a = b;
            }
            if (any) Sfx.Play("HIT_Armor", at + Vector3.up);
        }
    }

    /// <summary>
    /// 섬광 연격 (flash_combo, epic): an extra crit gives attack speed +50% for 0.5 s and one afterimage (킹데비스탄's
    /// attacking ghost, 30% copies) for as long.
    /// </summary>
    public sealed class FlashCombo : CritEffect
    {
        public const string Id_ = "flash_combo";
        const float Duration = 0.5f, Speed = 0.5f;
        static readonly Color Gauge = new Color(1f, 0.95f, 0.75f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new FlashCombo());

        float left;

        public override void OnExtraCrit(EnemyBase target, Vector3 at, Vector3 dir, int index, float dealt, float sourceBase)
        {
            if (left <= 0f)
            {
                // The flash: a white blink on the King and a pale flare at his crown.
                P.Flash(new Color(1.7f, 1.7f, 1.6f), 0.08f);
                RangedFx.Burst(P.transform.position + Vector3.up * 1.6f, 1.6f, Color.white, 0.16f);
            }
            left = Duration;
            AfterimageEffect.Grant(P, 1, Duration);
        }

        public override void ModifyStats(PlayerStats s)
        {
            if (left > 0f) s.attackSpeed += Speed;
        }

        public override void Tick(float dt)
        {
            if (left > 0f) left -= dt;
        }

        // The ghost copies the King's own blows; 킹데비스탄 echoes them itself when held.
        public override void OnHit(HitContext h)
        {
            if (!P.Has("afterimage")) AfterimageEffect.Echo(P, h);
        }

        public override void OnRemove() => left = 0f;

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = Mathf.Clamp01(left / Duration);
            label = "섬광 연격";
            color = Gauge;
            return left > 0f;
        }
    }

    /// <summary>
    /// 균열 폭발 (crack_burst, epic): every extra crit bursts out of a golden crack where it struck — derived damage to
    /// every piece around (radius ∝ attack range, damage ∝ crit damage). Its crits make no extra crits.
    /// </summary>
    public sealed class CrackBurst : CritEffect
    {
        public const string Id_ = "crack_burst";
        public const string SourceId = "crack_burst";
        const float BaseRadius = 1.6f, BaseDamage = 12f, Stagger = 10f;
        static readonly Color Gold = new Color(1f, 0.78f, 0.3f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new CrackBurst());

        readonly List<EnemyBase> inside = new List<EnemyBase>();

        public override void OnExtraCrit(EnemyBase target, Vector3 at, Vector3 dir, int index, float dealt, float sourceBase)
        {
            var g = GameManager.Instance;
            if (g == null) return;
            var s = P.EffectiveStats;
            float r = BaseRadius * s.attackRange;
            float damage = BaseDamage * s.critDamage;
            Vector3 c = new Vector3(at.x, 0f, at.z);

            CritWorldFx.Burst(c, r, Gold);
            Sfx.Play("IMP_CrackBurst", c);

            inside.Clear();
            foreach (var e in g.Enemies)
                if (e != null && !e.IsDead && e.Targetable && (e.FlatPos - c).magnitude <= r + e.Radius) inside.Add(e);
            foreach (var e in inside)
            {
                Vector3 away = e.FlatPos - c;
                if (away.sqrMagnitude < 0.0001f) away = dir;
                P.DealDamage(e, damage, DamageKind.Derived, SourceId, away, stagger: Stagger);
            }
        }
    }
}
