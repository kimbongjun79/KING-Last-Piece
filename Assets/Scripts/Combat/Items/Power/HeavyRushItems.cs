using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    // The power tree's rush-side items (design doc §5): 왕실 꼬치, 더블 대시, 여진, 지진 착지.

    /// <summary>왕실 꼬치: each piece the heavy has already cut through adds +10% to the next one it strikes.</summary>
    public sealed class RoyalSkewer : ItemEffect
    {
        public const string Key = "royal_skewer";
        const float PerPiece = 0.1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new RoyalSkewer());

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.isHeavy && h.kind == DamageKind.Direct && h.swingHits > 1) h.multiplier *= 1f + PerPiece * (h.swingHits - 1);
        }

        public override void OnHit(HitContext h)
        {
            if (!h.isHeavy || h.kind != DamageKind.Direct || h.swingHits < 2 || h.target == null) return;
            // Skewered: gold sparks, more with every piece on the skewer.
            Effects.Sparks(h.target.transform.position + Vector3.up, PowerFx.TierGold, Mathf.Min(24, 3 + 2 * h.swingHits), 6f);
        }
    }

    /// <summary>
    /// 더블 대시: within 0.5 s of a heavy hit, pressing heavy again rushes again at once (no charge, 50% damage), up to
    /// twice after a charged rush.
    /// </summary>
    public sealed class DoubleDash : ItemEffect
    {
        public const string Key = "double_dash";
        const float Window = 0.5f, Damage = 0.5f;
        const int MaxFollowUps = 2;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new DoubleDash());

        float windowUntil = -1f, charge;
        int followUps;
        bool inFollowUp;

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            if (!hv.followUp)
            {
                followUps = 0;
                charge = hv.charge;
            }
            inFollowUp = hv.followUp;
            windowUntil = -1f;
        }

        public override void OnHeavyEnd(HeavyInfo hv) => inFollowUp = false;

        public override void OnHit(HitContext h)
        {
            if (!h.isHeavy || h.kind != DamageKind.Direct || followUps >= MaxFollowUps) return;
            if (windowUntil < 0f)
            {
                // The window opens: a quick double ring at the King's feet.
                Effects.Shockwave(P.FlatPos, 1.1f * P.ModelScale, PowerFx.TierGold, 0.18f);
                Effects.Shockwave(P.FlatPos, 1.6f * P.ModelScale, PowerFx.TierGold, 0.26f);
            }
            windowUntil = Time.time + Window;
        }

        public override void Tick(float dt)
        {
            if (windowUntil < 0f) return;
            if (Time.time > windowUntil) { windowUntil = -1f; return; }
            if (!GameInput.HeavyAttack || !P.StartHeavyRush(charge)) return;
            followUps++;
            windowUntil = -1f;
            Sfx.Play("ATK_Whip_2", P.FlatPos);
            P.Flash(PowerFx.TierGold * 1.5f, 0.1f);
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (inFollowUp && h.isHeavy && h.kind == DamageKind.Direct) h.multiplier *= Damage;
        }
    }

    /// <summary>
    /// 여진: 0.6 s after the rush's cut, a second cut runs down the whole lane (derived damage, 60% of the heavy's) — the
    /// moment the cut pieces collapse.
    /// </summary>
    public sealed class Aftershock : ItemEffect
    {
        public const string Key = "aftershock";
        const float Delay = 0.6f, Share = 0.6f, Stagger = 15f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new Aftershock());

        sealed class Cut
        {
            public Vector3 from, to;
            public float charge, baseDamage, at;
        }

        readonly RushWatch watch = new RushWatch();
        readonly List<Cut> pending = new List<Cut>();
        readonly List<EnemyBase> scratch = new List<EnemyBase>();
        AttackDef def;
        Cut current;

        public override void OnAttackStart(AttackInfo a)
        {
            if (a.heavy) def = a.def;
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            watch.Begin(def, hv);
            current = new Cut { from = hv.from, charge = hv.charge };
        }

        public override void OnHit(HitContext h)
        {
            if (current != null && h.isHeavy && h.kind == DamageKind.Direct) current.baseDamage = Mathf.Max(current.baseDamage, h.baseDamage);
        }

        public override void OnHeavyEnd(HeavyInfo hv)
        {
            watch.Cancel();
            current = null;
        }

        public override void Tick(float dt)
        {
            if (watch.Tick(dt, P) && current != null)
            {
                current.to = P.FlatPos;
                current.at = Time.time + Delay;
                pending.Add(current);
            }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (Time.time < pending[i].at) continue;
                var c = pending[i];
                pending.RemoveAt(i);
                Strike(c);
            }
        }

        void Strike(Cut c)
        {
            var b = Balance.D.player;
            float baseDamage = c.baseDamage > 0f ? c.baseDamage : Mathf.Lerp(b.heavyDamage, b.heavyDamageMax, c.charge);
            float damage = Share * baseDamage * P.HeavyDamageMult;
            float half = PowerFx.LaneHalfWidth(P);
            Vector3 lane = c.to - c.from;
            Vector3 dir = lane.sqrMagnitude > 0.001f ? lane.normalized : P.transform.forward;

            // The second cut: a white-gold line flashes down the lane, a slash on every piece in it.
            float len = lane.magnitude;
            if (len > 0.1f)
            {
                var line = PieceFactory.Part(PrimitiveType.Cube, null, (c.from + c.to) * 0.5f + Vector3.up * 0.9f,
                    new Vector3(0.06f, 0.06f, len + 1f), MaterialLib.Emissive(PowerFx.TierGold, 5f), Quaternion.LookRotation(dir).eulerAngles);
                line.gameObject.AddComponent<FadeSink>().life = 0.25f;
            }
            Sfx.Play("ATK_Whip_2", c.to);
            GameManager.Instance.Rig.Shake(0.3f);

            scratch.Clear();
            scratch.AddRange(GameManager.Instance.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                if (DistanceToSegment(e.FlatPos, c.from, c.to) > half + e.Radius) continue;
                Vector3 at = e.Visual.position + Vector3.up;
                if (P.DealDamage(e, damage, DamageKind.Derived, Key, dir, true, Stagger) <= 0f) continue;
                Vfx.SlashFollowing(SlashFxKind.SlashD, at, Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, Random.Range(-40f, 40f)),
                    0.45f, PowerFx.TierGold, e.Visual, Random.value < 0.5f);
                Sfx.Play("HIT_Heavy", at);
            }
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float u = len2 > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2) : 0f;
            return (p - (a + ab * u)).magnitude;
        }
    }

    /// <summary>지진 착지: where the rush stops, the board quakes — a shockwave (derived damage) with a radius ∝ attack range.</summary>
    public sealed class QuakeLanding : ItemEffect
    {
        public const string Key = "quake_landing";
        const float Radius = 2.4f, DamageMin = 40f, DamageMax = 100f, Stagger = 25f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new QuakeLanding());

        static readonly Color QuakeTint = new Color(1f, 0.82f, 0.5f);
        readonly RushWatch watch = new RushWatch();
        readonly List<EnemyBase> scratch = new List<EnemyBase>();
        AttackDef def;

        public override void OnAttackStart(AttackInfo a)
        {
            if (a.heavy) def = a.def;
        }

        public override void OnHeavyRelease(HeavyInfo hv) => watch.Begin(def, hv);
        public override void OnHeavyEnd(HeavyInfo hv) => watch.Cancel();

        public override void Tick(float dt)
        {
            if (watch.Tick(dt, P)) Quake(P.FlatPos, watch.Charge);
        }

        void Quake(Vector3 center, float charge)
        {
            float r = Radius * P.EffectiveStats.attackRange;
            float damage = Mathf.Lerp(DamageMin, DamageMax, charge);
            Vfx.GroundImpact(center, r, 1.6f, cracks: true, ring: QuakeTint);
            Effects.Shockwave(center, r, QuakeTint, 0.45f);
            Effects.Wave(center, r * 1.15f, Color.white, 0.5f);
            Vfx.Dust(center, r * 0.8f);
            Sfx.Play("ATK_Meteor_Slam", center);
            GameManager.Instance.Rig.Shake(0.5f);
            GameManager.Instance.Rig.Kick(0.35f);

            scratch.Clear();
            scratch.AddRange(GameManager.Instance.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - center;
                if (to.magnitude > r + e.Radius) continue;
                Vector3 dir = to.sqrMagnitude > 0.001f ? to.normalized : P.transform.forward;
                P.DealDamage(e, damage, DamageKind.Derived, Key, dir, true, Stagger);
            }
        }
    }
}
