using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The scale of every item explosion (대지 폭발, 연쇄 폭발, 메테오!, …): damage, radius and look. All 1 (and no extra fx)
    /// unless the King holds 기다란 화약통, whose hidden effect makes them bigger and showier (design doc v0.4 §14.2).
    /// Callers multiply their own explosion's damage, radius and fx scale by these and call <see cref="ExtraFx"/> once
    /// per explosion.
    /// </summary>
    public static class ItemExplosions
    {
        /// <summary>기다란 화약통's item id (its effect only marks that it is held).</summary>
        public const string LongFuseId = "s_long_fuse";
        const float FuseDamage = 1.15f, FuseRadius = 1.15f, FuseFx = 1.25f;

        static bool Fuse(PlayerController p) => p != null && p.Has(LongFuseId);

        /// <summary>Damage multiplier for an item explosion of <paramref name="p"/>.</summary>
        public static float Damage(PlayerController p) => Fuse(p) ? FuseDamage : 1f;

        /// <summary>Radius multiplier for an item explosion of <paramref name="p"/>.</summary>
        public static float Radius(PlayerController p) => Fuse(p) ? FuseRadius : 1f;

        /// <summary>Scale multiplier for the explosion's fx.</summary>
        public static float FxScale(PlayerController p) => Fuse(p) ? FuseFx : 1f;

        /// <summary>The fuse's extra burst of yellow sparks at an explosion of <paramref name="radius"/> metres (nothing without it).</summary>
        public static void ExtraFx(PlayerController p, Vector3 at, float radius)
        {
            if (!Fuse(p)) return;
            ItemFx.Play("Sparks explode yellow", at + Vector3.up * 0.4f, null, Mathf.Max(0.6f, radius * 0.6f), gap: 0.03f);
        }
    }

    /// <summary>Registers the stat items' extra behaviours (<c>ItemCatalog.Stat.cs</c>).</summary>
    static class StatEffects
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            EffectHub.Register(CounterBoost.EffectId, () => new CounterBoost());
            EffectHub.Register(GaleSword.EffectId, () => new GaleSword());
            EffectHub.Register(IronHammer.EffectId, () => new IronHammer());
            EffectHub.Register(AlchemistScale.EffectId, () => new AlchemistScale());
            EffectHub.Register(ItemExplosions.LongFuseId, () => new LongFuse());
        }
    }

    /// <summary>카운터!: counter blows (the counter strike, the piece swing and the throw) deal +50%.</summary>
    public sealed class CounterBoost : ItemEffect
    {
        public const string EffectId = "s_counter";
        const float Mult = 1.5f;

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.sourceId == "counter" || h.sourceId == "swing" || h.sourceId == "throw") h.multiplier *= Mult;
        }
    }

    /// <summary>질풍검: 75% of the move-speed bonus is added to the attack speed (after every other bonus).</summary>
    public sealed class GaleSword : ItemEffect
    {
        public const string EffectId = "s_gale_sword";
        const float Share = 0.75f;

        public override void ModifyStatsLate(PlayerStats s) => s.attackSpeed += Share * Mathf.Max(0f, s.moveSpeed - 1f);
    }

    /// <summary>철갑 망치: +0.8% attack power for every point of defense (none from negative defense).</summary>
    public sealed class IronHammer : ItemEffect
    {
        public const string EffectId = "s_iron_hammer";
        const float PerDefense = 0.008f;

        public override void ModifyStatsLate(PlayerStats s) => s.attackPower += PerDefense * Mathf.Max(0f, s.defense);
    }

    /// <summary>연금술사의 저울: crit chance past 30% turns into crit damage, +2% for every 1%.</summary>
    public sealed class AlchemistScale : ItemEffect
    {
        public const string EffectId = "s_alchemist_scale";
        const float From = 0.3f, Share = 2f;

        public override void ModifyStatsLate(PlayerStats s) => s.critDamage += Share * Mathf.Max(0f, s.critChance - From);
    }

    /// <summary>기다란 화약통's hidden effect: holding it is the switch <see cref="ItemExplosions"/> reads.</summary>
    public sealed class LongFuse : ItemEffect { }
}
