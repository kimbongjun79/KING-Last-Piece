using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 광속의 왕관 (keystone, design doc §3): attack speed ×2 and the light chain becomes the 12-hit compact chain
    /// (<see cref="AttackStylesFlurry"/>); the price: no heavy attack. The chain's step is shown by the HUD
    /// (<see cref="Hud.ChainStep"/>); the 12th hit flashes the screen and the King (its slam has its own hit-stop).
    /// </summary>
    public sealed class LightspeedCrown : ItemEffect
    {
        static readonly System.Func<AttackDef[]> chain = () => AttackStylesFlurry.Chain;
        const float IdleReset = 0.8f;

        float idle;
        bool finisherFlashed;

        public override void OnAcquire()
        {
            P.ComboOverride = chain;
            P.HeavyDisabled = true;
            Hud.ChainStep = 0;
            Hud.ChainLength = AttackStylesFlurry.Chain.Length;
            // Crowned: a cyan burst and a flash.
            SpeedFx.Flash(0.8f);
            P.Flash(new Color(0.7f, 1.8f, 2f), 0.3f);
            Effects.Wave(P.FlatPos, 3f, SpeedFx.Cyan, 0.5f, 2);
            Effects.Sparks(SpeedTree.Chest(P), SpeedFx.Cyan, 20, 7f);
        }

        public override void OnRemove()
        {
            if (P.ComboOverride == chain) P.ComboOverride = null;
            P.HeavyDisabled = false;
            Hud.ChainStep = 0;
        }

        /// <summary>×2 on top of every additive attack-speed bonus.</summary>
        public override void ModifyStatsLate(PlayerStats s) => s.attackSpeed *= 2f;

        public override void OnComboStep(int step, int length)
        {
            idle = 0f;
            finisherFlashed = false;
            Hud.ChainStep = step;
            Hud.ChainLength = length;
        }

        public override void Tick(float dt)
        {
            // The finisher's slam: a flash whether it lands or not (the hit-stop comes with a landed blow).
            var a = P.CurrentAttack;
            var fin = AttackStylesFlurry.Chain[AttackStylesFlurry.FinisherIndex];
            if (!finisherFlashed && a == fin && P.StateTime >= fin.FirstHit)
            {
                finisherFlashed = true;
                float r = fin.hits[0].range * P.EffectiveStats.attackRange;
                SpeedFx.Flash(0.9f);
                Hud.ChainFlashAt = Time.unscaledTime;
                HitFlashFx.Spawn(P.transform.position + Vector3.up * 0.6f, SpeedFx.Cyan, 2.4f);
                Effects.Shockwave(P.FlatPos, r, SpeedFx.Cyan, 0.35f);
                P.Flash(new Color(1.4f, 2f, 2.1f), 0.15f);
            }

            if (P.IsAttacking) idle = 0f;
            else if (Hud.ChainStep != 0)
            {
                idle += dt;
                if (idle >= IdleReset) Hud.ChainStep = 0;
            }
        }
    }
}
