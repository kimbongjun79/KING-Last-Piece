using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 스테일메이트 (design doc §8): once a run, a lethal blow leaves the King at 1 health; he is invincible for 2 s and
    /// every piece within 2 squares is stunned.
    /// </summary>
    public sealed class StalemateEffect : ItemEffect
    {
        public const string EffectId = "stalemate";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new StalemateEffect());

        const float Guard = 2f, RadiusSquares = 2f;
        const string Label = "스테일메이트";
        bool used;

        public override bool OnLethalHit(float damage, EnemyBase from)
        {
            if (used) return false;
            used = true;
            var game = GameManager.Instance;
            P.GrantInvulnerability(Guard);
            P.Flash(new Color(1.6f, 1.5f, 1.2f), 0.5f);
            game.ShowBanner("스테일메이트!");
            Sfx.Play("PL_PerfectDodge");
            game.HitStop(0.12f);
            game.Rig.Shake(0.5f);
            float radius = RadiusSquares * GameManager.TileSize;
            Vector3 c = P.FlatPos;
            Effects.Shockwave(c, radius, Vfx.Accent, 0.5f);
            Effects.Sparks(P.transform.position + Vector3.up, Vfx.Accent, 30, 7f);
            foreach (var e in game.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                if ((e.FlatPos - c).magnitude <= radius + e.Radius) e.AddStagger(9999f, P.transform.position, true);
            }
            return true;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            // Shown while the save is still there.
            fill01 = 1f;
            label = Label;
            color = Vfx.Accent;
            return !used;
        }
    }

    /// <summary>
    /// 벼랑 끝 전술 (design doc §8, the old Martyr's Crown): every blow of the King deals up to +50% as his health runs
    /// out; at 30% health or less the blows he takes hurt 20% less.
    /// </summary>
    public sealed class BrinkEffect : ItemEffect
    {
        public const string EffectId = "brink";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new BrinkEffect());

        const float MaxBonus = 0.5f, GuardBelow = 0.3f, GuardFactor = 0.8f;
        static readonly string[] labels = BuildLabels();

        static string[] BuildLabels()
        {
            var l = new string[51];
            for (int i = 0; i <= 50; i++) l[i] = $"벼랑 끝 +{i}%";
            return l;
        }

        float HealthShare => P.MaxHealth > 0f ? Mathf.Clamp01(P.Health / P.MaxHealth) : 1f;
        float Bonus => MaxBonus * (1f - HealthShare);

        public override void ModifyOutgoing(HitContext h) => h.multiplier *= 1f + Bonus;

        public override void OnTakeHit(ref float damage, EnemyBase from)
        {
            if (P.Health <= P.MaxHealth * GuardBelow) damage *= GuardFactor;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            float b = Bonus;
            fill01 = b / MaxBonus;
            label = labels[Mathf.Clamp(Mathf.RoundToInt(b * 100f), 0, 50)];
            color = HealthShare <= GuardBelow ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.7f, 0.4f);
            return b > 0.005f;
        }
    }

    /// <summary>갬빗 (design doc §8): a blow is given up to a pawn — no damage — once every 60 seconds.</summary>
    public sealed class GambitEffect : ItemEffect
    {
        public const string EffectId = "gambit";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new GambitEffect());

        const float Recharge = 60f;
        const string Label = "갬빗";
        float cooldown;

        public override void Tick(float dt)
        {
            if (cooldown > 0f) cooldown = Mathf.Max(0f, cooldown - dt);
        }

        public override void OnTakeHit(ref float damage, EnemyBase from)
        {
            if (cooldown > 0f || damage <= 0f) return;
            damage = 0f;
            cooldown = Recharge;
            var game = GameManager.Instance;
            P.Flash(new Color(1.4f, 1.4f, 1.3f), 0.25f);
            Sfx.Play("HIT_Armor", P.transform.position + Vector3.up);
            Effects.Shockwave(P.FlatPos, 1.6f, Vfx.Accent, 0.35f);
            Effects.Sparks(P.transform.position + Vector3.up, Vfx.Accent, 14, 5f);
            game.ShowBanner("갬빗");
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = 1f - cooldown / Recharge;
            label = Label;
            color = cooldown <= 0f ? Vfx.Accent : new Color(0.6f, 0.6f, 0.6f);
            return true;
        }
    }
}
