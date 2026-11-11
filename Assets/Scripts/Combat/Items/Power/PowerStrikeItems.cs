using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    // The power tree's general items (design doc §5): 느리고 무겁게, 선빵필승.

    /// <summary>
    /// 느리고 무겁게: attack speed ×0.5; the attack speed given up (in %p) is added to attack power and to damage each.
    /// Its weight shows through the power feedback (bigger hits stop, shake and shove harder).
    /// </summary>
    public sealed class SlowHeavy : ItemEffect
    {
        public const string Key = "slow_heavy";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new SlowHeavy());

        public override void ModifyStats(PlayerStats s)
        {
            float before = s.attackSpeed;
            s.attackSpeed = before * 0.5f;
            float lost = before - s.attackSpeed;
            s.attackPower += lost;
            s.damage += lost;
        }
    }

    /// <summary>선빵필승: +30% damage on a piece with more than half its health left; its first blow cracks it with a white burst.</summary>
    public sealed class FirstStrike : ItemEffect
    {
        public const string Key = "first_strike";
        const float Bonus = 1.3f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new FirstStrike());

        readonly HashSet<HitContext> opening = new HashSet<HitContext>();

        public override void ModifyOutgoing(HitContext h)
        {
            opening.Remove(h);
            var e = h.target;
            if (e == null || e.MaxHealth <= 0f || e.Health <= 0.5f * e.MaxHealth) return;
            h.multiplier *= Bonus;
            if (e.Health >= e.MaxHealth) opening.Add(h);
        }

        public override void OnHit(HitContext h)
        {
            if (!opening.Remove(h) || h.target == null) return;
            // The opening blow: a white crack-burst on the untouched piece.
            Vector3 at = h.target.Visual.position + Vector3.up * 1.1f;
            Effects.Sparks(at, Color.white, 8, 7f);
            Vfx.Burst(SlashFxKind.SlashC, at, Quaternion.LookRotation(h.direction.sqrMagnitude > 0.001f ? h.direction : Vector3.forward), 0.4f, Color.white, "flare");
        }
    }
}
