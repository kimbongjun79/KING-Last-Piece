using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 도박사의 왕관 (keystone): the base crit chance — the starting 5% plus every stat item's crit chance, i.e. the King's
    /// own <see cref="PlayerController.Stats"/> — counts twice; conditional bonuses (명경지수, 약점 간파, 처형자의 직감,
    /// 치명 콤보, conversions) are added on top undoubled. Price: every blow that isn't a crit deals half damage.
    /// </summary>
    public sealed class GamblerCrown : ItemEffect
    {
        public const string Id_ = "ks_gambler";
        const float NonCritFactor = 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new GamblerCrown());

        // The base stats hold exactly "5% + stat items", whatever order the effects modify the copy in.
        public override void ModifyStats(PlayerStats s) => s.critChance += P.Stats.critChance;

        public override void AfterCrit(HitContext h)
        {
            if (!h.isCrit) h.critMultiplier *= NonCritFactor;
        }
    }
}
