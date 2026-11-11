using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>명경지수 (clear_mind, epic): two seconds without being hurt → crit chance +50%.</summary>
    public sealed class ClearMind : CritEffect
    {
        public const string Id_ = "clear_mind";
        const float Calm = 2f, Bonus = 0.5f;
        static readonly Color Ready = new Color(0.65f, 0.9f, 1f), Waiting = new Color(0.35f, 0.45f, 0.55f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new ClearMind());

        float calm;

        bool Active => calm >= Calm;
        public override float StandingCritBonus => Active ? Bonus : 0f;

        public override void Tick(float dt)
        {
            bool was = Active;
            calm += dt;
            // Settling into calm: a pale ripple round the King.
            if (!was && Active) Effects.Wave(P.FlatPos, 1.4f, Ready, 0.45f, 1);
        }

        public override void OnTakeHit(ref float damage, EnemyBase from)
        {
            if (damage > 0f) calm = 0f;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = Mathf.Clamp01(calm / Calm);
            label = "명경지수";
            color = Active ? Ready : Waiting;
            return true;
        }
    }

    /// <summary>약점 간파 (weak_point, rare): every blow on a piece adds +10% crit chance against that piece (up to +100%).</summary>
    public sealed class WeakPoint : CritEffect
    {
        public const string Id_ = "weak_point";
        const int MaxStacks = 10;
        const float PerStack = 0.1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new WeakPoint());

        readonly Dictionary<EnemyBase, int> stacks = new Dictionary<EnemyBase, int>();
        readonly List<EnemyBase> gone = new List<EnemyBase>();
        float sweep;

        public override float TargetCritBonus(HitContext h) =>
            h.target != null && stacks.TryGetValue(h.target, out int n) ? n * PerStack : 0f;

        public override void OnHit(HitContext h)
        {
            if (h.sourceId == OverCrit.SourceId || h.quiet || h.target == null || h.killed) return;
            stacks.TryGetValue(h.target, out int n);
            if (n < MaxStacks) stacks[h.target] = n + 1;
        }

        public override void OnKill(EnemyBase e, HitContext h) => stacks.Remove(e);

        public override void Tick(float dt)
        {
            sweep += dt;
            if (sweep < 1f) return;
            sweep = 0f;
            gone.Clear();
            foreach (var kv in stacks) if (kv.Key == null || kv.Key.IsDead) gone.Add(kv.Key);
            foreach (var e in gone) stacks.Remove(e);
        }

        public override void OnRemove() => stacks.Clear();
    }

    /// <summary>처형자의 직감 (executioner, rare): +40% crit chance against pieces at half health or less.</summary>
    public sealed class Executioner : CritEffect
    {
        public const string Id_ = "executioner";
        const float Threshold = 0.5f, Bonus = 0.4f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new Executioner());

        public override float TargetCritBonus(HitContext h)
        {
            var e = h.target;
            return e != null && e.MaxHealth > 0f && e.Health <= e.MaxHealth * Threshold ? Bonus : 0f;
        }
    }

    /// <summary>날쌘 눈 (quick_eye, common, conversion): +1% crit chance for every 10% attack speed.</summary>
    public sealed class QuickEye : CritEffect
    {
        public const string Id_ = "quick_eye";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new QuickEye());

        public override float StandingCritBonus => Mathf.Floor(P.EffectiveStats.attackSpeed * 10f + 0.0001f) * 0.01f;
    }

    /// <summary>예리함 (keen_edge, rare, conversion): half of the attack power over 100% is added as crit chance.</summary>
    public sealed class KeenEdge : CritEffect
    {
        public const string Id_ = "keen_edge";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new KeenEdge());

        public override float StandingCritBonus => Mathf.Max(0f, P.EffectiveStats.attackPower - 1f) * 0.5f;
    }

    /// <summary>
    /// 치명 콤보 (crit_combo, epic): every extra crit adds +10% crit chance (up to +100%); two seconds without an extra
    /// crit and it's gone.
    /// </summary>
    public sealed class CritCombo : CritEffect
    {
        public const string Id_ = "crit_combo";
        const int MaxStacks = 10;
        const float PerStack = 0.1f, Hold = 2f;
        static readonly Color Gauge = new Color(1f, 0.62f, 0.2f);
        static readonly string[] Labels = BuildLabels();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new CritCombo());

        static string[] BuildLabels()
        {
            var l = new string[MaxStacks + 1];
            for (int i = 0; i <= MaxStacks; i++) l[i] = $"치명 콤보 +{i * 10}%";
            return l;
        }

        int stacks;
        float left;

        public override float StandingCritBonus => stacks * PerStack;

        public override void OnExtraCrit(EnemyBase target, Vector3 at, Vector3 dir, int index, float dealt, float sourceBase)
        {
            if (stacks < MaxStacks) stacks++;
            left = Hold;
        }

        public override void Tick(float dt)
        {
            if (stacks == 0) return;
            left -= dt;
            if (left <= 0f) stacks = 0;
        }

        public override void OnRemove() => stacks = 0;

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = (float)stacks / MaxStacks;
            label = Labels[stacks];
            color = Gauge;
            return stacks > 0;
        }
    }
}
