using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>What kind of swing an attack is (sword waves fly differently from each).</summary>
    public enum SwingKind { Other, Whip, Cyclone, Meteor, Heavy, Gap }

    /// <summary>The King's current attack as the range tree sees it (one shared instance; see <see cref="RangeEffect.Current"/>).</summary>
    public sealed class Swing
    {
        /// <summary>Unique per attack (sword waves carry the id of the swing that sent them).</summary>
        public int id;
        public AttackDef def;
        public SwingKind kind;
        public bool heavy, gapCloser, active;
        /// <summary>폭풍의 왕관's finisher: the 3rd hit (the cyclone).</summary>
        public bool tempestCyclone;
        public int comboIndex, comboLength;
        public Vector3 direction;
        /// <summary>The attack's damage before stats (<see cref="PlayerController.CurrentAttackBaseDamage"/>) and reach factor.</summary>
        public float baseDamage, rangeMul;
        public int windowsFired;
        public int WindowCount => def != null && def.hits != null ? def.hits.Length : 0;
        public bool Completed => windowsFired >= WindowCount && WindowCount > 0;
        /// <summary>The swing's hit radius of window <paramref name="i"/> with the King's range.</summary>
        public float Radius(PlayerController p, int i = 0) =>
            WindowCount == 0 ? 0f : def.hits[Mathf.Clamp(i, 0, WindowCount - 1)].range * p.EffectiveStats.attackRange * rangeMul;
    }

    /// <summary>
    /// Base of the range tree's effects: one of them (the first held) drives the shared <see cref="Current"/> swing and
    /// dispatches <see cref="OnSwingStart"/>, <see cref="OnSwingWindow"/> (the frame a hit window opens) and
    /// <see cref="OnSwingEnd"/> to all of them. Subclasses use <see cref="Step"/> instead of Tick.
    /// </summary>
    public abstract class RangeEffect : ItemEffect
    {
        static readonly Swing current = new Swing();
        static int swingIds;
        /// <summary>The King's current (or last) attack.</summary>
        public static Swing Current => current;

        protected virtual void Step(float dt) { }
        protected virtual void OnSwingStart(Swing s) { }
        protected virtual void OnSwingWindow(Swing s, int window) { }
        protected virtual void OnSwingEnd(Swing s) { }

        bool Driver
        {
            get
            {
                var list = P.Hub.Effects;
                for (int i = 0; i < list.Count; i++) if (list[i] is RangeEffect) return list[i] == this;
                return false;
            }
        }

        public sealed override void OnAttackStart(AttackInfo a)
        {
            if (!Driver) return;
            if (current.active) EndSwing();
            current.id = ++swingIds;
            current.def = a.def;
            current.heavy = a.heavy;
            current.gapCloser = a.gapCloser;
            current.comboIndex = a.comboIndex;
            current.comboLength = a.comboLength;
            current.direction = a.direction;
            current.kind = Classify(a);
            current.tempestCyclone = current.kind == SwingKind.Cyclone && a.comboIndex == 2 && P.TempestFinisher;
            current.baseDamage = P.CurrentAttackBaseDamage;
            current.rangeMul = P.CurrentAttackRangeMul;
            current.windowsFired = 0;
            current.active = true;
            var list = P.Hub.Effects;
            for (int i = 0; i < list.Count; i++) if (list[i] is RangeEffect r) r.OnSwingStart(current);
        }

        public sealed override void OnAttackEnd(AttackInfo a)
        {
            if (Driver && current.active) EndSwing();
        }

        public sealed override void Tick(float dt)
        {
            if (Driver && current.active)
            {
                // The windows open on the attack's own clock (attack speed included); the frame one opens, effects react.
                if (P.CurrentAttack != current.def) EndSwing();
                else
                {
                    float t = P.StateTime;
                    while (current.active && current.windowsFired < current.WindowCount && t >= current.def.hits[current.windowsFired].start)
                    {
                        int w = current.windowsFired++;
                        var list = P.Hub.Effects;
                        for (int i = 0; i < list.Count; i++) if (list[i] is RangeEffect r) r.OnSwingWindow(current, w);
                    }
                }
            }
            Step(dt);
        }

        void EndSwing()
        {
            var list = P.Hub.Effects;
            for (int i = 0; i < list.Count; i++) if (list[i] is RangeEffect r) r.OnSwingEnd(current);
            current.active = false;
        }

        static SwingKind Classify(AttackInfo a)
        {
            if (a.heavy) return SwingKind.Heavy;
            if (a.gapCloser) return SwingKind.Gap;
            var hits = a.def != null ? a.def.hits : null;
            if (hits == null || hits.Length == 0) return SwingKind.Other;
            var w = hits[hits.Length - 1];
            if (w.impact) return SwingKind.Meteor;
            if (w.shape == HitShape.Circle && w.forward < 0.5f && w.range >= 2f) return SwingKind.Cyclone;
            return SwingKind.Whip;
        }

        /// <summary>The King's own blow of the current swing (not an item's).</summary>
        protected static bool IsSwingBlow(HitContext h) => h.sourceId == "light" || h.sourceId == "heavy" || h.sourceId == "gap";

        /// <summary>
        /// The attack range once every held effect has changed it (왕의 슈퍼 버섯's ×1.6 applies even when it is held after
        /// the effect asking).
        /// </summary>
        protected float FinalRange(PlayerStats s)
        {
            float r = s.attackRange;
            bool after = false;
            var list = P.Hub.Effects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == this) after = true;
                else if (after && list[i] is SuperMushroom) r *= SuperMushroom.RangeMult;
            }
            return r;
        }

        /// <summary>Whole 10% steps of range above 100% (the conversion items).</summary>
        protected static int RangeSteps(float range) => range <= 1f ? 0 : Mathf.FloorToInt((range - 1f) * 10f + 0.0001f);

        /// <summary>Pieces that can be struck right now (a copy: blows may kill while iterating).</summary>
        protected static List<EnemyBase> Pieces()
        {
            scratch.Clear();
            var g = GameManager.Instance;
            if (g != null)
                foreach (var e in g.Enemies)
                    if (e != null && !e.IsDead && e.Targetable) scratch.Add(e);
            return scratch;
        }
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        protected static GameManager Game => GameManager.Instance;
    }

    /// <summary>Registers every range-tree effect with the hub.</summary>
    static class RangeEffectRegistry
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            EffectHub.Register("ks_tempest", () => new TempestCrown());
            EffectHub.Register("x_caliber", () => new XCaliber());
            EffectHub.Register("sword_gale", () => new SwordGale());
            EffectHub.Register("great_wave", () => new GreatWave());
            EffectHub.Register("already_cut", () => new AlreadyCut());
            EffectHub.Register("bisect", () => new Bisect());
            EffectHub.Register("long_shot", () => new LongShot());
            EffectHub.Register("eye_of_storm", () => new EyeOfStorm());
            EffectHub.Register("super_mushroom", () => new SuperMushroom());
            EffectHub.Register("one_net", () => new OneNet());
            EffectHub.Register("strike", () => new StrikeEffect());
            EffectHub.Register("chain_blast", () => new ChainBlast());
            EffectHub.Register("black_hole", () => new BlackHole());
            EffectHub.Register("wide_pressure", () => new WidePressure());
            EffectHub.Register("gomu_arm", () => new GomuArm());
        }
    }

    // ==================================================================== keystone

    /// <summary>
    /// 폭풍의 왕관: the 3rd hit (the cyclone) ends the chain, ×1.8 range and ×1.6 damage (the controller's
    /// <see cref="PlayerController.TempestFinisher"/>; the 4th hit, the meteor, is gone). The cyclone throws sword waves
    /// in four directions (ahead, behind and to both sides — eight crowded the screen), and its end leaves a tornado
    /// drifting over the board (<see cref="TempestTornado"/>).
    /// </summary>
    public sealed class TempestCrown : RangeEffect
    {
        const int Waves = 4;
        static readonly string[] Labels = BuildLabels();

        static string[] BuildLabels()
        {
            var l = new string[TempestTornado.MaxAlive + 1];
            for (int i = 0; i < l.Length; i++) l[i] = $"회오리 {i}/{TempestTornado.MaxAlive}";
            return l;
        }

        public override void OnAcquire() => P.TempestFinisher = true;
        public override void OnRemove() => P.TempestFinisher = false;

        protected override void OnSwingWindow(Swing s, int window)
        {
            if (!s.tempestCyclone || window != s.WindowCount - 1) return;
            int parent = P.SwingHits;
            Vector3 fwd = P.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            for (int k = 0; k < Waves; k++)
            {
                Vector3 d = Quaternion.Euler(0f, k * (360f / Waves), 0f) * fwd;
                SwordWaves.Launch(P, P.FlatPos + d * 0.6f, d, s.baseDamage, "ks_tempest", 0f, 1f, s.id, parent);
            }
        }

        protected override void OnSwingEnd(Swing s)
        {
            if (!s.tempestCyclone || !s.Completed || P.IsDead) return;
            Vector3 fwd = P.transform.forward;
            fwd.y = 0f;
            TempestTornado.Spawn(P, P.FlatPos + fwd.normalized * 1.2f, fwd);
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            int n = Mathf.Clamp(TempestTornado.Alive, 0, TempestTornado.MaxAlive);
            fill01 = n / (float)TempestTornado.MaxAlive;
            label = Labels[n];
            color = RangeFx.Storm;
            return n > 0;
        }
    }

    // ==================================================================== sword wave sources

    /// <summary>엑스칼리버: the heavy's X cut sends two crossed sword waves ahead.</summary>
    public sealed class XCaliber : RangeEffect
    {
        protected override void OnSwingWindow(Swing s, int window)
        {
            if (s.kind != SwingKind.Heavy || window != s.WindowCount - 1) return;
            Vector3 fwd = P.transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            int parent = P.SwingHits;
            // The rush's own X: the same two diagonal blades (rolls 225° and 135°), flying on as one cross.
            SwordWaves.Launch(P, P.FlatPos + fwd * 0.8f, fwd, s.baseDamage, "x_caliber", 225f, 1.15f, s.id, parent);
            SwordWaves.Launch(P, P.FlatPos + fwd * 0.8f, fwd, s.baseDamage, "x_caliber", 135f, 1.15f, s.id, parent);
        }
    }

    /// <summary>
    /// 검풍: every light attack sends one sword wave the way it swung — a whip a lying crescent, the cyclone a wide arc
    /// ahead, the meteor a standing blade. With 폭풍의 왕관 the finisher cyclone throws only its four waves.
    /// </summary>
    public sealed class SwordGale : RangeEffect
    {
        protected override void OnSwingWindow(Swing s, int window)
        {
            if (s.heavy || s.gapCloser || window != s.WindowCount - 1) return;
            Vector3 fwd = P.transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            float roll = 0f, width = 1f;
            switch (s.kind)
            {
                case SwingKind.Cyclone:
                    if (s.tempestCyclone) return;
                    width = 1.45f;
                    break;
                case SwingKind.Meteor:
                    roll = 180f;
                    break;
            }
            SwordWaves.Launch(P, P.FlatPos + fwd * 0.6f, fwd, s.baseDamage, "sword_gale", roll, width, s.id, P.SwingHits);
        }
    }

    // ==================================================================== sword wave modifiers

    /// <summary>대검기: waves deal 80% of the attack instead of 50% and fly 30% farther (read by <see cref="SwordWaves"/>).</summary>
    public sealed class GreatWave : RangeEffect { }

    /// <summary>저격 검기: a wave grows as it flies — ×1.5 size and ×2 damage at the end of its reach (read by the wave).</summary>
    public sealed class LongShot : RangeEffect { }

    /// <summary>
    /// 넌 이미 베였다: a sword wave leaves a golden cut on what it strikes; a second after the first cut, each piece bursts
    /// for 40% of the wave damage per cut it carries (Derived), all at once.
    /// </summary>
    public sealed class AlreadyCut : RangeEffect
    {
        public const float Delay = 1f, Share = 0.4f;

        sealed class Marked
        {
            public EnemyBase e;
            public float damage, burstAt;
            public int marks;
            public Vector3 dir;
            public readonly List<CutMarkFx> fx = new List<CutMarkFx>();
        }
        readonly List<Marked> marked = new List<Marked>();
        int burstFrame = -1;

        /// <summary>A wave of <paramref name="waveDamage"/> (base, before stats) cut <paramref name="e"/>.</summary>
        public void Mark(EnemyBase e, float waveDamage, Vector3 dir, float roll)
        {
            Marked m = null;
            foreach (var x in marked) if (x.e == e) { m = x; break; }
            if (m == null)
            {
                m = new Marked { e = e, burstAt = Time.time + Delay, dir = dir };
                marked.Add(m);
            }
            m.marks++;
            m.damage += waveDamage * Share;
            if (m.fx.Count < RangeFx.Count(6)) m.fx.Add(CutMarkFx.Spawn(e.Visual, dir, roll, 0.7f + 0.22f * m.fx.Count));
            e.Flash(RangeFx.Tint(new Color(1.6f, 1.25f, 0.5f)), RangeFx.Life(0.06f));
        }

        protected override void Step(float dt)
        {
            for (int i = marked.Count - 1; i >= 0; i--)
            {
                var m = marked[i];
                if (m.e == null || m.e.IsDead) { Clear(m); marked.RemoveAt(i); continue; }
                if (Time.time < m.burstAt) continue;
                marked.RemoveAt(i);
                Burst(m);
            }
        }

        void Burst(Marked m)
        {
            Clear(m);
            var e = m.e;
            float dealt = P.DealDamage(e, m.damage, DamageKind.Derived, "already_cut", m.dir, stagger: 8f * m.marks);
            if (dealt <= 0f) return;
            Vector3 at = e.Visual.position + Vector3.up * 1.0f;
            // Every cut opens at once: the slash crosses the piece along each blade line, gold.
            Quaternion rot = Quaternion.LookRotation(m.dir.sqrMagnitude > 0.01f ? m.dir : Vector3.forward);
            Vfx.Slash(SlashFxKind.SlashA, at, rot, 0.9f + 0.1f * Mathf.Min(m.marks, 5), RangeFx.Gold,
                lifeScale: RangeFx.Life(1f), visualIntensity: RangeFx.Intensity);
            if (!RangeFx.Softened && m.marks > 1) Vfx.Slash(SlashFxKind.SlashBVertical, at, rot * Quaternion.Euler(0f, 0f, 135f), 1f, RangeFx.Gold);
            RangedFx.Burst(at, 1.6f, RangeFx.Tint(RangeFx.Gold), RangeFx.Life(0.2f));
            Effects.Sparks(at, RangeFx.Tint(RangeFx.Gold), RangeFx.Count(8 + 2 * m.marks), 6f);
            if (burstFrame != Time.frameCount)
            {
                // Once for the whole burst of cuts: the "slice" and a beat of stillness.
                burstFrame = Time.frameCount;
                Sfx.Play("ATK_Whip_1", at);
                Sfx.Play("HIT_Heavy", at);
                Game?.HitStop(0.05f);
            }
        }

        static void Clear(Marked m)
        {
            foreach (var f in m.fx) if (f != null) Object.Destroy(f.gameObject);
            m.fx.Clear();
        }

        public override void OnRemove()
        {
            foreach (var m in marked) Clear(m);
            marked.Clear();
        }
    }

    /// <summary>일도양단: a sword wave that strikes a piece at 20% health or less cuts it in two outright (not bosses).</summary>
    public sealed class Bisect : RangeEffect
    {
        public override void AfterCrit(HitContext h)
        {
            if (!SwordWaves.Striking || h.target == null || h.target != SwordWaves.BisectTarget) return;
            // Whatever it would deal, the blow takes the rest of the piece (a little room for factors applied after this).
            var s = P.EffectiveStats;
            float est = h.baseDamage * (h.kind == DamageKind.Derived ? 1f : s.attackPower) * (1f + s.damage) * h.multiplier * h.critMultiplier;
            float need = h.target.Health * 1.3f;
            if (est > 0f && est < need) h.critMultiplier *= need / est;
        }
    }

    // ==================================================================== swing effects

    /// <summary>
    /// 폭풍의 눈: during the cyclone the pull reaches twice its radius (pieces are drawn in toward the King) and blows land
    /// harder the nearer the centre (up to +50%).
    /// </summary>
    public sealed class EyeOfStorm : RangeEffect
    {
        public const float PullSpeed = 7f, CenterBonus = 0.5f;
        float radius;

        protected override void OnSwingStart(Swing s)
        {
            if (s.kind != SwingKind.Cyclone) return;
            radius = s.Radius(P);
            RangeFx.RingDecal(P.FlatPos, radius * 2f, RangeFx.Storm, 0.7f, shrink: true);
            RangeFx.Inflow(P.FlatPos, radius * 2f, 26, RangeFx.Storm, 0.7f);
        }

        protected override void Step(float dt)
        {
            var s = Current;
            if (!s.active || s.kind != SwingKind.Cyclone || radius <= 0f) return;
            Vector3 c = P.FlatPos;
            foreach (var e in Pieces())
            {
                if (e.IsBoss || e.IgnoresCollision) continue;
                Vector3 to = c - e.FlatPos;
                float d = to.magnitude;
                float stop = radius * 0.35f + e.Radius;
                if (d > radius * 2f + e.Radius || d <= stop) continue;
                e.transform.position += to / d * Mathf.Min(PullSpeed * dt, d - stop);
            }
        }

        public override void ModifyOutgoing(HitContext h)
        {
            var s = Current;
            if (h.sourceId != "light" || !s.active || s.kind != SwingKind.Cyclone || radius <= 0f || h.target == null) return;
            float d = (h.target.FlatPos - P.FlatPos).magnitude;
            h.multiplier *= 1f + CenterBonus * (1f - Mathf.Clamp01(d / radius));
        }
    }

    /// <summary>
    /// 왕의 슈퍼 버섯: attack range ×1.6 and the King grows (up to ×1.8, with the range); his body hurts every piece it
    /// bumps into (Direct). Attack speed −25% (the item's stat change). Heavy footsteps raise dust and shake the board;
    /// his shadow covers the board while he spins.
    /// </summary>
    public sealed class SuperMushroom : RangeEffect
    {
        public const float RangeMult = 1.6f, MaxScale = 1.8f, ContactDamage = 12f, ContactCooldown = 0.5f, GrowTime = 0.8f;
        float grown, stride;
        bool growing, landed;
        Vector3 lastPos;
        readonly Dictionary<EnemyBase, float> lastContact = new Dictionary<EnemyBase, float>();

        public override void OnAcquire()
        {
            grown = 0f;
            growing = false;
            landed = false;
            lastPos = P.FlatPos;
        }

        public override void ModifyStats(PlayerStats s)
        {
            s.attackRange *= RangeMult;
            float target = Mathf.Clamp(1f + (s.attackRange - 1f) * 0.8f, 1.3f, MaxScale);
            float g = grown * grown * (3f - 2f * grown);
            s.modelScale *= Mathf.Lerp(1f, target, g);
        }

        protected override void Step(float dt)
        {
            if (!growing)
            {
                growing = true;
                Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
                Effects.Sparks(P.transform.position + Vector3.up, RangeFx.Tint(RangeFx.Gold), RangeFx.Count(24), 5f);
            }
            if (grown < 1f)
            {
                grown = Mathf.Min(1f, grown + dt / GrowTime);
                if (grown >= 1f && !landed)
                {
                    // Fully grown: lands with a thump that ripples the board.
                    landed = true;
                    Sfx.Play("ATK_Stomp_Slam", P.FlatPos);
                    Vfx.Dust(P.FlatPos, 2.6f, RangeFx.Intensity);
                    BoardFx.Ripple(P.FlatPos, 7f, 0.6f * RangeFx.Intensity);
                    Game?.Rig.Shake(0.4f);
                }
            }
            Footsteps();
            Contact();
        }

        void Footsteps()
        {
            Vector3 pos = P.FlatPos, moved = pos - lastPos;
            lastPos = pos;
            float d = moved.magnitude;
            if (d > 1.5f || P.IsAttacking || P.IsDodging) return;   // a warp or a lunge is no step
            stride += d;
            float scale = P.ModelScale;
            if (stride < 1.4f * scale) return;
            stride = 0f;
            Vfx.StepDust(pos, -moved);
            Sfx.Play("PL_Step_Sprint", pos);
            BoardFx.Ripple(pos, 1.2f * scale, 0.18f * RangeFx.Intensity);
            Game?.Rig.Shake(0.06f * scale);
        }

        void Contact()
        {
            if (P.ModelScale < 1.2f || P.IsDead) return;
            Vector3 c = P.FlatPos;
            foreach (var e in Pieces())
            {
                Vector3 away = e.FlatPos - c;
                float d = away.magnitude;
                if (d > P.Radius + e.Radius + 0.15f) continue;
                if (lastContact.TryGetValue(e, out float at) && Time.time - at < ContactCooldown) continue;
                lastContact[e] = Time.time;
                away = d > 0.01f ? away / d : P.transform.forward;
                float dealt = P.DealDamage(e, ContactDamage * P.ModelScale, DamageKind.Direct, "super_mushroom", away, stagger: 10f);
                if (dealt <= 0f) continue;
                Vfx.Hit(e.Visual.position + Vector3.up - away * (e.Radius * 0.3f), away, true, e.Visual);
                Sfx.Play("HIT_Heavy", e.transform.position + Vector3.up);
                if (!e.IsDead && !e.IsBoss) e.Shove(away * 7f, 0.35f);
            }
            if (lastContact.Count > 64)
            {
                var stale = new List<EnemyBase>();
                foreach (var kv in lastContact) if (kv.Key == null || kv.Key.IsDead) stale.Add(kv.Key);
                foreach (var k in stale) lastContact.Remove(k);
            }
        }

        protected override void OnSwingStart(Swing s)
        {
            if (s.kind != SwingKind.Cyclone) return;
            ShadowDiscFx.Spawn(P.transform, s.Radius(P) * 1.05f, Mathf.Max(0.4f, s.def.duration / Mathf.Max(0.3f, P.EffectiveStats.attackSpeed)));
        }
    }

    /// <summary>일망타진: each piece one swing hits adds +4% to its blows (up to +60%), sword waves included.</summary>
    public sealed class OneNet : RangeEffect
    {
        public const float PerPiece = 0.04f;
        public const int MaxPieces = 15;

        public override void ModifyOutgoing(HitContext h)
        {
            int n = SwordWaves.Striking ? SwordWaves.StrikeHits : IsSwingBlow(h) ? h.swingHits : 0;
            if (n > 1) h.multiplier *= 1f + PerPiece * Mathf.Min(MaxPieces, n - 1);
        }
    }

    /// <summary>
    /// Pieces one swing (or the waves it sent) has hit, grouped by swing; shared by 스트라이크! and 연쇄 폭발.
    /// </summary>
    sealed class SwingGroups<T> where T : class, new()
    {
        readonly List<long> keys = new List<long>();
        readonly List<T> groups = new List<T>();

        /// <summary>The group of the blow being dealt now: its swing's (or its wave's), or null for a blow from neither.</summary>
        public T Of(HitContext h, PlayerController p)
        {
            long key;
            if (SwordWaves.Striking)
                key = SwordWaves.StrikeSwingId > 0 ? SwordWaves.StrikeSwingId : (1L << 40) + SwordWaves.StrikingWaveId;
            else if (h != null && (h.sourceId == "light" || h.sourceId == "heavy" || h.sourceId == "gap") && RangeEffect.Current.active)
                key = RangeEffect.Current.id;
            else return null;
            int i = keys.IndexOf(key);
            if (i >= 0) return groups[i];
            if (keys.Count >= 6) { keys.RemoveAt(0); groups.RemoveAt(0); }
            var g = new T();
            keys.Add(key);
            groups.Add(g);
            return g;
        }
    }

    /// <summary>스트라이크!: once a swing has hit five pieces, they (and any it hits after) are knocked far away and stunned 0.5 s.</summary>
    public sealed class StrikeEffect : RangeEffect
    {
        public const int Need = 5;
        public const float Push = 14f, Stun = 0.5f;

        sealed class Group
        {
            public readonly List<EnemyBase> hit = new List<EnemyBase>();
            public bool fired;
        }
        readonly SwingGroups<Group> groups = new SwingGroups<Group>();

        public override void OnHit(HitContext h)
        {
            var e = h.target;
            if (e == null) return;
            var g = groups.Of(h, P);
            if (g == null || g.hit.Contains(e)) return;
            g.hit.Add(e);
            if (g.fired) { Knock(e, h.direction); return; }
            if (g.hit.Count < Need) return;
            g.fired = true;
            Vector3 center = Vector3.zero;
            foreach (var x in g.hit) if (x != null) center += x.FlatPos;
            center /= g.hit.Count;
            foreach (var x in g.hit) Knock(x, h.direction);
            Sfx.Play("THR_SwingHit", center);
            Sfx.Play("HIT_Multi", center);
            Game?.Rig.Shake(0.3f);
            RangeFx.RingDecal(center, 3f, RangeFx.Gold, 0.45f);
            RangeTiers.ShowLabel(center + Vector3.up * 2.4f, "스트라이크!", RangeFx.Gold, 1.3f);
        }

        void Knock(EnemyBase e, Vector3 dir)
        {
            if (e == null || e.IsDead || e.IsBoss) return;
            Vector3 away = e.FlatPos - P.FlatPos;
            away = away.sqrMagnitude > 0.01f ? away.normalized : dir;
            dir.y = 0f;
            Vector3 push = (away * 0.75f + (dir.sqrMagnitude > 0.01f ? dir.normalized : away) * 0.25f).normalized * Push;
            e.Shove(push, Stun);
            Effects.Sparks(e.transform.position + Vector3.up * 0.8f, RangeFx.Tint(Vfx.Accent), RangeFx.Count(6), 5f);
        }
    }

    /// <summary>연쇄 폭발: once one swing has killed three pieces, every kill of it explodes — and what the blasts kill explodes in turn.</summary>
    public sealed class ChainBlast : RangeEffect
    {
        public const int Need = 3;
        public const float BaseRadius = 2.2f, Damage = 30f, Stagger = 12f, Step0 = 0.09f;

        sealed class Group
        {
            public readonly List<Vector3> kills = new List<Vector3>();
            public bool lit;
        }
        readonly SwingGroups<Group> groups = new SwingGroups<Group>();
        readonly List<(Vector3 at, float time)> queue = new List<(Vector3, float)>();
        int soundFrame = -1;

        public override void OnKill(EnemyBase e, HitContext h)
        {
            Vector3 at = e.FlatPos;
            if (h.sourceId == "chain_blast") { Queue(at, Step0); return; }   // the chain goes on
            var g = groups.Of(h, P);
            if (g == null) return;
            if (g.lit) { Queue(at, Step0 * 0.5f); return; }
            g.kills.Add(at);
            if (g.kills.Count < Need) return;
            g.lit = true;
            for (int i = 0; i < g.kills.Count; i++) Queue(g.kills[i], Step0 * (i + 1));
        }

        void Queue(Vector3 at, float delay) => queue.Add((at, Time.time + delay));

        protected override void Step(float dt)
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (Time.time < queue[i].time) continue;
                var at = queue[i].at;
                queue.RemoveAt(i);
                Explode(at);
            }
        }

        void Explode(Vector3 at)
        {
            float r = BaseRadius * Mathf.Max(0.5f, P.EffectiveStats.attackRange);
            Vfx.GroundImpact(at, r, 0.9f * RangeFx.Intensity, cracks: false, ring: RangeFx.Tint(Vfx.Ember));
            if (!RangeFx.Softened) Effects.Shockwave(at, r, Vfx.Ember, 0.35f);
            RangedFx.Burst(at + Vector3.up * 0.9f, r * 1.3f, RangeFx.Tint(new Color(1f, 0.55f, 0.2f)), RangeFx.Life(0.26f));
            Effects.Sparks(at + Vector3.up * 0.5f, RangeFx.Tint(Vfx.Ember), RangeFx.Count(14), 7f);
            if (soundFrame != Time.frameCount)
            {
                soundFrame = Time.frameCount;
                Sfx.Play("HIT_Heavy", at);
                Sfx.Play("IMP_Dust", at);
                Game?.Rig.Shake(0.22f);
            }
            foreach (var e in Pieces())
            {
                Vector3 to = e.FlatPos - at;
                if (to.magnitude > r + e.Radius) continue;
                P.DealDamage(e, Damage, DamageKind.Derived, "chain_blast", to.sqrMagnitude > 0.01f ? to.normalized : Vector3.forward, stagger: Stagger);
            }
        }
    }

    /// <summary>블랙홀: every swing draws the pieces around the King inward.</summary>
    public sealed class BlackHole : RangeEffect
    {
        public const float BaseRadius = 4f, Pull = 1.8f, PullTime = 0.2f;

        struct Pulling { public EnemyBase e; public Vector3 total; public float left; }
        readonly List<Pulling> pulls = new List<Pulling>();

        protected override void OnSwingStart(Swing s)
        {
            if (s.kind == SwingKind.Gap || s.kind == SwingKind.Other) return;
            float range = Mathf.Max(0.5f, P.EffectiveStats.attackRange);
            float r = BaseRadius * range;
            Vector3 c = P.FlatPos;
            pulls.Clear();
            foreach (var e in Pieces())
            {
                if (e.IsBoss || e.IgnoresCollision) continue;
                Vector3 to = c - e.FlatPos;
                float d = to.magnitude;
                if (d > r + e.Radius || d < 0.01f) continue;
                float want = Mathf.Min(Pull * range, d - (P.Radius + e.Radius + 0.3f));
                if (want <= 0.05f) continue;
                pulls.Add(new Pulling { e = e, total = to / d * want, left = PullTime });
            }
            RangeFx.RingDecal(c, r, RangeFx.Void, 0.32f, shrink: true);
            RangeFx.Inflow(c, r, 14, RangeFx.Void, 0.35f);
        }

        protected override void Step(float dt)
        {
            for (int i = pulls.Count - 1; i >= 0; i--)
            {
                var p = pulls[i];
                if (p.e == null || p.e.IsDead || p.e.IgnoresCollision) { pulls.RemoveAt(i); continue; }
                float step = Mathf.Min(dt, p.left);
                p.e.transform.position += p.total * (step / PullTime);
                p.left -= step;
                if (p.left <= 0f) pulls.RemoveAt(i);
                else pulls[i] = p;
            }
        }
    }

    /// <summary>광폭 검압: every 10% of attack range above 100% adds +3% attack power.</summary>
    public sealed class WidePressure : RangeEffect
    {
        public override void ModifyStats(PlayerStats s) => s.attackPower += 0.03f * RangeSteps(FinalRange(s));
    }

    /// <summary>고무고무 팔: every 10% of attack range above 100% adds +2% attack speed.</summary>
    public sealed class GomuArm : RangeEffect
    {
        public override void ModifyStats(PlayerStats s) => s.attackSpeed += 0.02f * RangeSteps(FinalRange(s));
    }
}
