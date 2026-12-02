using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>What kind of swing an attack is (sword waves fly differently from each).</summary>
    public enum SwingKind { Other, Whip, Cyclone, Meteor, Heavy, Gap }

    /// <summary>The King's current attack as the range tree sees it (one shared instance; see <see cref="RangeEffect.Current"/>).</summary>
    public sealed class Swing
    {
        public AttackDef def;
        public SwingKind kind;
        public bool heavy, gapCloser, active;
        /// <summary>검무's finisher: the 3rd hit (the cyclone).</summary>
        public bool tempestCyclone;
        public int comboIndex, comboLength;
        public Vector3 direction;
        /// <summary>The attack's damage before stats (<see cref="PlayerController.CurrentAttackBaseDamage"/>) and reach factor.</summary>
        public float baseDamage, rangeMul;
        public int windowsFired;
        public int WindowCount => def != null && def.hits != null ? def.hits.Length : 0;
        /// <summary>The swing's hit radius of window <paramref name="i"/> with the King's range.</summary>
        public float Radius(PlayerController p, int i = 0) =>
            WindowCount == 0 ? 0f : def.hits[Mathf.Clamp(i, 0, WindowCount - 1)].range * p.AttackRange * rangeMul;
    }

    /// <summary>
    /// Base of the range tree's effects: one of them (the first held) drives the shared <see cref="Current"/> swing and
    /// dispatches <see cref="OnSwingStart"/>, <see cref="OnSwingWindow"/> (the frame a hit window opens) and
    /// <see cref="OnSwingEnd"/> to all of them. Subclasses use <see cref="Step"/> instead of Tick.
    /// </summary>
    public abstract class RangeEffect : ItemEffect
    {
        static readonly Swing current = new Swing();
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

    /// <summary>Registers every wide-strike effect with the hub.</summary>
    static class RangeEffectRegistry
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            EffectHub.Register(TempestCrown.Key, () => new TempestCrown());
            EffectHub.Register(SuperMushroom.Key, () => new SuperMushroom());
            EffectHub.Register(ChainBlast.Key, () => new ChainBlast());
        }
    }

    // ==================================================================== core

    /// <summary>
    /// 검무 (light core, wide strikes): attack speed ×1.15 and light blows ×1.35; the 3rd hit (the cyclone) ends the chain
    /// with range ×2 and damage ×2.5 (the controller's <see cref="PlayerController.TempestFinisher"/>; no 4th hit) and
    /// throws sword waves in four directions. Bullet mode (공전 탄환): every <see cref="RoundEvery"/>th light round is
    /// empowered — damage ×<see cref="RoundDamage"/>, size ×<see cref="RoundSize"/>, passes through
    /// <see cref="RoundPierce"/> pieces, its own muzzle burst (<see cref="OrbitBullets"/> fires it).
    /// </summary>
    public sealed class TempestCrown : RangeEffect
    {
        public const string Key = "ks_tempest";
        const int Waves = 4;
        const float SpeedMult = 1.15f, LightDamage = 1.35f;
        /// <summary>Bullet mode: the empowered light round.</summary>
        public const int RoundEvery = 3, RoundPierce = 3;
        public const float RoundDamage = 2.5f, RoundSize = 1.6f;

        public override void OnAcquire() => P.TempestFinisher = true;
        public override void OnRemove() => P.TempestFinisher = false;

        public override void ModifyStatsLate(PlayerStats s) => s.attackSpeed *= SpeedMult;

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.kind == DamageKind.Direct && !h.isHeavy && h.sourceId == "light") h.multiplier *= LightDamage;
        }

        protected override void OnSwingWindow(Swing s, int window)
        {
            if (!s.tempestCyclone || window != s.WindowCount - 1) return;
            Vector3 fwd = P.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            for (int k = 0; k < Waves; k++)
            {
                Vector3 d = Quaternion.Euler(0f, k * (360f / Waves), 0f) * fwd;
                SwordWaves.Fire(P, P.FlatPos + d * 0.6f, d, s.baseDamage, Key);
            }
        }
    }

    // ==================================================================== supports

    /// <summary>
    /// 왕의 슈퍼 버섯: the King is a giant for good — ×<see cref="Scale"/> in size, growing in over
    /// <see cref="GrowTime"/> s with a landing thump. Its stats (health, defense, range, power, one roll less) are the
    /// item's catalog deltas. Heavy footsteps raise dust and ripple the board; his shadow covers the board while he spins.
    /// </summary>
    public sealed class SuperMushroom : RangeEffect
    {
        public const string Key = "super_mushroom";
        public const float Scale = 1.4f, GrowTime = 0.6f;

        float grown, stride;
        bool landed;
        Vector3 lastPos;

        public override void OnAcquire()
        {
            lastPos = P.FlatPos;
            Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
            ItemFx.Play("Sparks explode red", SpeedTree.Chest(P), RangeFx.White, 1.2f * P.ModelScale);
        }

        public override void ModifyStats(PlayerStats s)
        {
            if (grown <= 0f) return;
            float g = grown * grown * (3f - 2f * grown);
            s.modelScale *= Mathf.Lerp(1f, Scale, g);
        }

        protected override void Step(float dt)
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
            Footsteps();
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
            Game?.Rig.Shake(0.03f * scale);
        }

        protected override void OnSwingStart(Swing s)
        {
            if (s.kind != SwingKind.Cyclone) return;
            ShadowDiscFx.Spawn(P.transform, s.Radius(P) * 1.05f, Mathf.Max(0.4f, s.def.duration / Mathf.Max(0.3f, P.AttackSpeed)));
        }
    }

    /// <summary>
    /// 연쇄 폭발: every kill explodes at the corpse a beat later — <see cref="MaxHealthShare"/> of its maximum health as derived damage within
    /// <see cref="BaseRadius"/> m, both scaled by <see cref="ItemExplosions"/>. Kills by the blasts themselves never
    /// explode again (no recursion).
    /// </summary>
    public sealed class ChainBlast : RangeEffect
    {
        public const string Key = "chain_blast";
        public const float BaseRadius = 2f, MaxHealthShare = 0.15f, Stagger = 12f, Delay = 0.09f;

        readonly List<(Vector3 at, float time, float damage)> queue = new List<(Vector3, float, float)>();
        int soundFrame = -1;

        public override void OnKill(EnemyBase e, HitContext h)
        {
            if (h.sourceId == Key) return;   // a blast's kill never chains
            queue.Add((e.FlatPos, Time.time + Delay, e.MaxHealth * MaxHealthShare));
        }

        protected override void Step(float dt)
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (Time.time < queue[i].time) continue;
                var at = queue[i].at;
                float damage = queue[i].damage;
                queue.RemoveAt(i);
                Explode(at, damage);
            }
        }

        void Explode(Vector3 at, float baseDamage)
        {
            float r = BaseRadius * ItemExplosions.Radius(P);
            float fx = ItemExplosions.FxScale(P);
            if (ItemVfx.Enabled)
            {
                // A crisp burst of white sparks over a ring (no hazy flare cloud).
                ItemFx.Play("Sparks explode white", at + Vector3.up * 0.3f, null, r * 0.9f * fx, gap: 0.04f);
                ItemFx.Play("vfx_Shockwave_01", at, RangeFx.White, r * fx, gap: 0.04f);
            }
            else
            {
                Vfx.GroundImpact(at, r, 0.9f * RangeFx.Intensity, cracks: false, ring: RangeFx.Tint(RangeFx.Ice));
                Effects.Shockwave(at, r, RangeFx.Ice, 0.35f);
                RangedFx.Burst(at + Vector3.up * 0.9f, r * 1.3f, RangeFx.Tint(RangeFx.White), RangeFx.Life(0.26f));
            }
            ItemExplosions.ExtraFx(P, at, r);
            if (soundFrame != Time.frameCount)
            {
                soundFrame = Time.frameCount;
                Sfx.Play("HIT_Heavy", at);
                Sfx.Play("IMP_Dust", at);
                Game?.Rig.Shake(0.22f);
            }
            float damage = baseDamage * ItemExplosions.Damage(P);
            foreach (var e in Pieces())
            {
                Vector3 to = e.FlatPos - at;
                if (to.magnitude > r + e.Radius) continue;
                P.DealDamage(e, damage, DamageKind.Derived, Key, to.sqrMagnitude > 0.01f ? to.normalized : Vector3.forward, stagger: Stagger);
            }
        }
    }
}
