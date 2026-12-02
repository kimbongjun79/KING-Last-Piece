using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Earth Explosion (ks_issen, heavy core; the mechanic and look of LoL Arena's 대지 각성): the charge is heavier — the
    /// minimum takes ×1.2 and the full charge ×1.5 the base time — and every heavy direct blow deals ×2. A dash heavy tears
    /// a glowing crack into the board along its whole path (<see cref="EarthwakeTrailFx"/>); <see cref="FuseSeconds"/>
    /// after the cut the whole trail goes off at once: every piece within <see cref="TrailRadius"/> m of the path, or within
    /// <see cref="EndRadius"/> m of its end (the bigger eruption), takes one blow of <see cref="TrailShare"/> of the heavy's
    /// hit. With 공전 탄환 every round of the volley that strikes a piece explodes there (25% of that round's hit, radius
    /// 1.5 m; OrbitBullets calls <see cref="OnVolleyRoundHit"/>).
    /// Every radius grows with the attack range (× max(0.5, attack range)) and the look with it. Every explosion is its own
    /// fixed Derived blow (never a crit), scaled by <see cref="ItemExplosions"/>.
    /// "The heavy's hit" is the strongest direct blow the rush landed, or — if it struck nothing — what its blow would deal
    /// (the charge's base × attack power × damage × the heavy multiplier × 2).
    /// </summary>
    public sealed class IssenCrown : ItemEffect
    {
        public const string Key = "ks_issen";
        public const float HeavyDamage = 2f;
        /// <summary>Charge-time factors of the minimum charge and of the full charge.</summary>
        const float ChargeMinFactor = 1.2f, ChargeMaxFactor = 1.5f;
        /// <summary>OrbitBullets' volley: base seconds before a released charge may fire (its minimum) — full at <see cref="OrbitBullets.FocusSeconds"/>.</summary>
        const float VolleyMinSeconds = 0.4f;
        /// <summary>[제안 - 개발 기본값] The trail's blow (share of the heavy's hit, once per piece), its half-width and the end's radius (m, before the range scale), and its fuse (s).</summary>
        public const float TrailShare = 1.1f, TrailRadius = 1.5f, EndRadius = 3f, FuseSeconds = 0.75f;
        public const float VolleyShare = 0.25f, VolleyRadius = 1.5f;
        /// <summary>Metres between two recorded points of the rush's path.</summary>
        const float PathSample = 0.45f;
        static readonly Color Ember = new Color(1f, 0.42f, 0.12f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new IssenCrown());

        /// <summary>One dash heavy's trail: its path, damage record and look.</summary>
        sealed class Trail
        {
            public readonly List<Vector3> path = new List<Vector3>();
            public float best, nominal, width, endRadius, detonateAt;
            /// <summary>The rush has reached its cut: the fuse burns.</summary>
            public bool armed;
            public EarthwakeTrailFx fx;
            public float Hit => best > 0f ? best : nominal;
        }

        readonly RushWatch watch = new RushWatch();
        readonly List<Trail> burning = new List<Trail>();
        readonly Stack<Trail> spare = new Stack<Trail>();
        readonly List<EnemyBase> scratch = new List<EnemyBase>();
        AttackDef def;
        /// <summary>The latest rush's trail (drawn while it runs, then burning) until it goes off.</summary>
        Trail current;

        bool Orbit => P.Has(OrbitBullets.EffectId);

        /// <summary>Every explosion radius: × 기다란 화약통's and × the attack range (at least half size).</summary>
        float RadiusScale => ItemExplosions.Radius(P) * Mathf.Max(0.5f, P.AttackRange);

        // ---------------------------------------------------------------- the heavier charge, the ×2 blow

        public override void ModifyStats(PlayerStats s) => s.heavyChargeTimeMult *= ChargeTimeFactor();

        /// <summary>
        /// The charge fills at ×1.2 time up to the minimum, then slower so the full charge lands at ×1.5 overall: the melee
        /// charge (base 1 / 3 s → 1.2 / 4.5 s) or, with 공전 탄환, the volley's (0.4 / 0.9 s → 0.48 / 1.35 s).
        /// </summary>
        float ChargeTimeFactor()
        {
            float min, max, held;
            var orbit = P.Hub.Get<OrbitBullets>();
            if (orbit != null)
            {
                min = VolleyMinSeconds;
                max = OrbitBullets.FocusSeconds;
                held = orbit.ChargeSeconds;
            }
            else
            {
                var b = Balance.D.player;
                min = Mathf.Max(0f, b.heavyChargeMin);
                max = Mathf.Max(min + 0.01f, b.heavyChargeMax);
                held = P.ChargeSeconds;
            }
            if (held < min) return ChargeMinFactor;
            return (ChargeMaxFactor * max - ChargeMinFactor * min) / (max - min);
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.isHeavy && h.kind == DamageKind.Direct) h.multiplier *= HeavyDamage;
        }

        // ---------------------------------------------------------------- the dash heavy's trail

        public override void OnAttackStart(AttackInfo a)
        {
            if (a.heavy) def = a.def;
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            if (Orbit) return;
            if (current != null && !current.armed) Fizzle(current);
            var t = spare.Count > 0 ? spare.Pop() : new Trail();
            Vector3 from = hv.from;
            from.y = 0f;
            t.path.Clear();
            t.path.Add(from);
            t.best = 0f;
            t.nominal = NominalHeavy(hv.charge);
            t.armed = false;
            float scale = RadiusScale;
            t.width = TrailRadius * scale;
            t.endRadius = EndRadius * scale;
            t.fx = EarthwakeTrailFx.Spawn(from, t.width);
            current = t;
            watch.Begin(def, hv);
            Sfx.Play("ATK_Whip_1", hv.from);
        }

        public override void OnHit(HitContext h)
        {
            // The cut's blows set the hit the trail deals when it goes off.
            if (current == null || !h.isHeavy || h.kind != DamageKind.Direct || h.sourceId == OrbitBullets.SourceId) return;
            current.best = Mathf.Max(current.best, h.finalDamage);
        }

        public override void OnHeavyEnd(HeavyInfo hv)
        {
            // Cut short before the cut: the crack fades without going off.
            watch.Cancel();
            if (current != null && !current.armed) Fizzle(current);
        }

        public override void Tick(float dt)
        {
            if (current != null && !current.armed)
            {
                if (watch.Tick(P)) Arm(current, watch.VisualEnd);
                else if (watch.Active) Extend(current, P.FlatPos);
            }
            for (int i = 0; i < burning.Count;)
            {
                var t = burning[i];
                if (Time.time < t.detonateAt) { i++; continue; }
                burning.RemoveAt(i);
                Detonate(t);
            }
        }

        /// <summary>The rush has run on to <paramref name="head"/>: the path (one point every <see cref="PathSample"/> m) and the crack follow.</summary>
        void Extend(Trail t, Vector3 head)
        {
            head.y = 0f;
            Vector3 last = t.path[t.path.Count - 1];
            Vector3 to = head - last;
            float d = to.magnitude;
            if (d >= PathSample)
            {
                Vector3 step = to / d * PathSample;
                for (; d >= PathSample; d -= PathSample)
                {
                    last += step;
                    t.path.Add(last);
                    if (t.fx != null) t.fx.Add(last);
                }
            }
            if (t.fx != null) t.fx.SetTip(head);
        }

        /// <summary>The cut landed at <paramref name="end"/>: the path ends there and the fuse starts burning.</summary>
        void Arm(Trail t, Vector3 end)
        {
            end.y = 0f;
            Extend(t, end);
            Vector3 last = t.path[t.path.Count - 1];
            if ((end - last).sqrMagnitude > 0.0004f)
            {
                t.path.Add(end);
                if (t.fx != null) t.fx.Add(end, false);
            }
            t.armed = true;
            t.detonateAt = Time.time + FuseSeconds;
            if (t.fx != null) t.fx.Arm(FuseSeconds);
            burning.Add(t);
            Sfx.Play("IMP_GroundCrack", Vector3.Lerp(t.path[0], end, 0.5f));
        }

        void Fizzle(Trail t)
        {
            if (t.fx != null) t.fx.Fizzle();
            t.fx = null;
            if (current == t) current = null;
            spare.Push(t);
        }

        /// <summary>
        /// The whole trail goes off at once: every piece within its half-width of the path, or within the end's radius of
        /// its end, takes one blow of <see cref="TrailShare"/> of the heavy's hit (fixed, Derived, × <see cref="ItemExplosions"/>).
        /// </summary>
        void Detonate(Trail t)
        {
            if (current == t) current = null;
            var path = t.path;
            Vector3 end = path[path.Count - 1];
            Vector3 lane = end - path[0];
            Vector3 fallback = lane.sqrMagnitude > 0.001f ? lane.normalized : P.transform.forward;
            if (t.fx != null) t.fx.Detonate(path, t.endRadius, P);
            t.fx = null;
            float amount = t.Hit * TrailShare * ItemExplosions.Damage(P);
            var g = GameManager.Instance;
            if (g != null && amount > 0f)
            {
                scratch.Clear();
                scratch.AddRange(g.Enemies);
                foreach (var e in scratch)
                {
                    if (e == null || e.IsDead || !e.Targetable) continue;
                    Vector3 at = e.FlatPos;
                    Vector3 off = at - Closest(path, at);
                    Vector3 fromEnd = at - end;
                    bool inStrip = off.magnitude <= t.width + e.Radius;
                    if (!inStrip && fromEnd.magnitude > t.endRadius + e.Radius) continue;
                    Vector3 push = inStrip ? off : fromEnd;
                    P.DealFixed(e, amount, Key, push.sqrMagnitude > 0.001f ? push.normalized : fallback);
                }
            }
            spare.Push(t);
        }

        /// <summary>The point of the polyline <paramref name="path"/> nearest to <paramref name="p"/> (flat).</summary>
        static Vector3 Closest(List<Vector3> path, Vector3 p)
        {
            Vector3 best = path[0];
            float bestSq = (p - best).sqrMagnitude;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = path[i - 1], ab = path[i] - a;
                float len = ab.sqrMagnitude;
                float k = len > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len) : 0f;
                Vector3 c = a + ab * k;
                float sq = (p - c).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>What this heavy's direct blow deals before a crit (with this core's ×2), at <paramref name="charge"/>.</summary>
        float NominalHeavy(float charge)
        {
            var b = Balance.D.player;
            var s = P.EffectiveStats;
            return Mathf.Lerp(b.heavyDamage, b.heavyDamageMax, charge) * s.attackPower * (1f + s.damage) * s.heavyDamageMult * HeavyDamage;
        }

        // ---------------------------------------------------------------- 공전 탄환's volley

        /// <summary>
        /// A round of 공전 탄환's heavy volley struck <paramref name="target"/> for <paramref name="dealt"/> (called by
        /// OrbitBullets for every non-ghost heavy round that lands while this core is held): it explodes at
        /// <paramref name="at"/> for 25% of that hit, radius 1.5 m × the attack range.
        /// </summary>
        public static void OnVolleyRoundHit(PlayerController p, EnemyBase target, float dealt, Vector3 at, Vector3 dir)
        {
            if (p == null || dealt <= 0f) return;
            var self = p.Hub.Get<IssenCrown>();
            if (self == null) return;
            if (target != null) at = target.FlatPos;
            self.Explode(at, dealt * VolleyShare, VolleyRadius, dir);
        }

        /// <summary>
        /// One point explosion at <paramref name="center"/>: <paramref name="damage"/> (fixed, Derived) to every piece within
        /// <paramref name="radius"/> × <see cref="RadiusScale"/>, damage scaled by <see cref="ItemExplosions"/>.
        /// </summary>
        void Explode(Vector3 center, float damage, float radius, Vector3 fallbackDir)
        {
            center.y = 0f;
            float r = radius * RadiusScale;
            float amount = damage * ItemExplosions.Damage(P);
            ExplosionFx(center, r);
            var g = GameManager.Instance;
            if (g == null || amount <= 0f) return;
            Vector3 fallback = fallbackDir.sqrMagnitude > 0.001f ? fallbackDir.normalized : P.transform.forward;
            scratch.Clear();
            scratch.AddRange(g.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - center;
                to.y = 0f;
                if (to.magnitude > r + e.Radius) continue;
                P.DealFixed(e, amount, Key, to.sqrMagnitude > 0.001f ? to.normalized : fallback);
            }
        }

        /// <summary>A volley round's explosion: an ember fire burst <paramref name="r"/> m wide.</summary>
        void ExplosionFx(Vector3 center, float r)
        {
            if (ItemVfx.Enabled)
                ItemFx.Play("vfx_Explosion_02", center, Ember, r * 0.6f * ItemExplosions.FxScale(P), gap: 0.02f);
            else
            {
                Vfx.GroundImpact(center, r, 0.8f, cracks: false, ring: Ember);
                Effects.Sparks(center + Vector3.up * 0.4f, Ember, 10, 6f);
            }
            ItemExplosions.ExtraFx(P, center, r);
            Sfx.Play("IMP_CrackBurst", center);
            var g = GameManager.Instance;
            if (g != null && g.Rig != null) g.Rig.Shake(0.2f);
        }

        public override void OnRemove()
        {
            watch.Cancel();
            if (current != null && !current.armed) Fizzle(current);
            foreach (var t in burning)
            {
                if (t.fx != null) t.fx.Fizzle();
                t.fx = null;
                spare.Push(t);
            }
            burning.Clear();
            current = null;
        }
    }
}
