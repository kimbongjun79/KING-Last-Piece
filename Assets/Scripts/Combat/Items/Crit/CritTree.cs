using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Base of the crit tree's effects (design doc §7). Final crit chance =
    /// (base 5% + stat items) × 도박사의 왕관 + conditional bonuses: the doubled part lives in the stats
    /// (<see cref="GamblerCrown"/>), every bonus of this tree is added per blow as <see cref="HitContext.critChanceBonus"/>
    /// (never doubled). 초월 치명 (<see cref="OverCrit"/>) tells the others about extra crits through
    /// <see cref="OnExtraCritsRolled"/> and <see cref="OnExtraCrit"/>.
    /// </summary>
    public abstract class CritEffect : ItemEffect
    {
        /// <summary>A bonus that holds for every blow right now (shown in the stats; drives the trail tier).</summary>
        public virtual float StandingCritBonus => 0f;

        /// <summary>A bonus for this blow only (its target's health, stacks on it…).</summary>
        public virtual float TargetCritBonus(HitContext h) => 0f;

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.sourceId == OverCrit.SourceId) return;
            h.critChanceBonus += StandingCritBonus + TargetCritBonus(h);
        }

        /// <summary>초월 치명 rolled <paramref name="count"/> (≥1) extra crits off one crit blow (before any of them lands).</summary>
        public virtual void OnExtraCritsRolled(int count) { }

        /// <summary>
        /// One extra crit went off (<paramref name="index"/> 1 = the first extra). It fires even when its target died to an
        /// earlier one (then <paramref name="target"/> is null and <paramref name="dealt"/> 0) — the triggers still happen
        /// where it was.
        /// </summary>
        /// <param name="sourceBase">The crit blow's base damage (before stats), for effects that scale off it.</param>
        public virtual void OnExtraCrit(EnemyBase target, Vector3 at, Vector3 dir, int index, float dealt, float sourceBase) { }
    }

    /// <summary>Crit tree helpers shared by the effects, the world effects and the HUD.</summary>
    public static class CritTree
    {
        /// <summary>
        /// The King's crit chance as shown (stats incl. 도박사의 왕관 ×2, plus standing bonuses: 명경지수, 치명 콤보, 날쌘 눈,
        /// 예리함). Per-target bonuses (약점 간파, 처형자의 직감) are not in it.
        /// </summary>
        public static float DisplayCritChance(PlayerController p)
        {
            if (p == null) return 0f;
            float c = p.EffectiveStats.critChance;
            var fx = p.Hub.Effects;
            for (int i = 0; i < fx.Count; i++)
                if (fx[i] is CritEffect ce) c += ce.StandingCritBonus;
            return c;
        }

        /// <summary>Tells every crit effect the King holds that a blow rolled <paramref name="count"/> extra crits.</summary>
        internal static void ExtraCritsRolled(PlayerController p, int count)
        {
            var fx = p.Hub.Effects;
            for (int i = 0; i < fx.Count; i++)
                if (fx[i] is CritEffect ce) ce.OnExtraCritsRolled(count);
        }

        /// <summary>Tells every crit effect the King holds that one extra crit went off.</summary>
        internal static void ExtraCrit(PlayerController p, EnemyBase target, Vector3 at, Vector3 dir, int index, float dealt, float sourceBase)
        {
            var fx = p.Hub.Effects;
            for (int i = 0; i < fx.Count; i++)
                if (fx[i] is CritEffect ce) ce.OnExtraCrit(target, at, dir, index, dealt, sourceBase);
        }
    }
}
