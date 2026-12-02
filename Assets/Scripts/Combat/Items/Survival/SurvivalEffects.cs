using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>Survival-tree palette: green readiness and protection, silver bursts, dim silver cooldowns.</summary>
    static class SurvivalFx
    {
        public static readonly Color Green = new Color(0.35f, 0.95f, 0.55f);
        public static readonly Color Silver = new Color(0.78f, 0.88f, 0.84f);
        public static readonly Color SilverDim = new Color(0.38f, 0.46f, 0.42f);
        public static readonly Color GreenFlash = new Color(0.65f, 1.8f, 0.95f);
        public static readonly Color SilverFlash = new Color(1.4f, 1.6f, 1.5f);

        /// <summary>A heal landing on <paramref name="p"/>: Gabriel's heal burst (<paramref name="prefab"/>) at his feet, following him, a green flash and the heal sound.</summary>
        public static void Heal(PlayerController p, string prefab, float scale)
        {
            ItemFx.Play(prefab, p.transform.position, null, scale * p.ModelScale, life: 1.2f, follow: p.transform);
            p.Flash(GreenFlash, 0.25f);
            Sfx.Play("PL_Heal", p.FlatPos);
        }
    }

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
        static string Label => Loc.T("스테일메이트", "Stalemate");
        bool used;

        public override bool OnLethalHit(float damage, EnemyBase from)
        {
            if (used) return false;
            used = true;
            var game = GameManager.Instance;
            P.GrantInvulnerability(Guard);
            P.Flash(SurvivalFx.GreenFlash, 0.5f);
            game.ShowBanner(Loc.T("스테일메이트!", "Stalemate!"));
            Sfx.Play("PL_PerfectDodge");
            game.HitStop(0.12f);
            game.Rig.Shake(0.5f);
            float radius = RadiusSquares * GameManager.TileSize;
            Vector3 c = P.FlatPos;
            ItemFx.Play("vfx_Shield_01", P.transform.position, SurvivalFx.Silver, life: 1.0f, follow: P.transform);
            ItemFx.Play("vfx_Shockwave_01", P.FlatPos, SurvivalFx.Silver, radius);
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
            color = SurvivalFx.Green;
            return !used;
        }
    }

    /// <summary>
    /// 흡혈 (king_heal, v0.4): every capture heals the King 3% of his maximum health — no cooldown, so a sweep through a
    /// crowd heals once per piece. A small green glint at his chest when it lands.
    /// </summary>
    public sealed class KingHeal : ItemEffect
    {
        public const string EffectId = "king_heal";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new KingHeal());

        const float Share = 0.03f;

        public override void OnKill(EnemyBase e, HitContext h)
        {
            if (P.IsDead || P.Health >= P.MaxHealth) return;
            P.Restore(P.MaxHealth * Share);
            ItemFx.Play("Sparks explode blue", P.transform.position + Vector3.up * 1.2f * P.ModelScale, SurvivalFx.Green,
                0.5f * P.ModelScale, follow: P.transform);
        }
    }

    /// <summary>
    /// 생명의 맥동 (life_pulse): a pulse charges over 10 s; once charged it waits for a wound, then heals the King 8% of his
    /// maximum health at once — a stored burst, never spent at full health [제안 - 개발 기본값]. Look: Gabriel's heal burst
    /// (<c>vfx_Heal_01</c>) at his feet.
    /// </summary>
    public sealed class LifePulse : ItemEffect
    {
        public const string EffectId = "life_pulse";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new LifePulse());

        const float ChargeTime = 10f, Share = 0.08f;
        static string Label => Loc.T("생명의 맥동", "Life Pulse");
        float charge;

        public override void Tick(float dt)
        {
            if (P.IsDead) return;
            if (charge < ChargeTime) { charge = Mathf.Min(ChargeTime, charge + dt); return; }
            if (P.Health >= P.MaxHealth) return;
            charge = 0f;
            P.Restore(P.MaxHealth * Share);
            SurvivalFx.Heal(P, "vfx_Heal_01", 1f);
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = charge / ChargeTime;
            label = Label;
            color = charge >= ChargeTime ? SurvivalFx.Green : SurvivalFx.SilverDim;
            return true;
        }
    }

    /// <summary>
    /// 승전가 (victory_hymn): every 무쌍 combo rank the King climbs to (D 50, C 100, B 200 … hits,
    /// <see cref="PlayerController.ComboTierAt"/>) heals him 15% of his maximum health [제안 - 개발 기본값]. A rank lost
    /// (a blow halves the combo, an idle combo drains) heals again when it is climbed back. Look: Gabriel's heal burst
    /// with its shockwave (<c>vfx_Heal_02</c>) at his feet.
    /// </summary>
    public sealed class VictoryHymn : ItemEffect
    {
        public const string EffectId = "victory_hymn";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new VictoryHymn());

        const float Share = 0.15f;
        int tier;

        public override void OnAcquire() => tier = PlayerController.ComboTier(P.ComboCounter);

        public override void Tick(float dt)
        {
            int t = PlayerController.ComboTier(P.ComboCounter);
            int climbed = t - tier;
            tier = t;
            if (climbed <= 0 || P.IsDead || P.Health >= P.MaxHealth) return;
            P.Restore(P.MaxHealth * Share * climbed);
            SurvivalFx.Heal(P, "vfx_Heal_02", 0.8f);
        }
    }

    /// <summary>
    /// 메테오! (meteor, v0.4): every 5 s it arms ([제안 - 개발 기본값]); the next direct blow that lands calls a meteor down on that spot. It
    /// strikes 0.6 s later: 120 × attack power derived damage (× (1 + damage)) to every piece within 2 m × attack range,
    /// scaled by <see cref="ItemExplosions"/>; the meteor itself grows with the attack range too. Look: Gabriel's meteor rain
    /// falling in, Hovl's ground AOE explosion where it lands.
    /// The 5 s count starts again once the meteor is called.
    /// </summary>
    public sealed class MeteorEffect : ItemEffect
    {
        public const string EffectId = "meteor";
        public const string SourceId = "meteor";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new MeteorEffect());

        const float ArmEvery = 5f, FallTime = 0.6f, Radius = 2f, BaseDamage = 120f, Stagger = 25f;
        // The rain prefab's meteors fly at (0, -30, -10) m/s at scale 1: they start this far from where they land.
        static readonly Vector3 FallFrom = new Vector3(0f, 30f, 10f) * FallTime;
        // Ground AOE explosion's crater is 8 m wide at scale 1.
        const float CraterRadius = 4f;
        static readonly Color Ember = new Color(1f, 0.55f, 0.2f);
        static string Label => Loc.T("메테오!", "Meteor!");

        float timer;
        bool armed;
        readonly List<(Vector3 at, float left)> falling = new List<(Vector3, float)>();
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        public override void Tick(float dt)
        {
            if (!armed)
            {
                timer += dt;
                if (timer >= ArmEvery)
                {
                    armed = true;
                    ItemFx.Play("Sparks explode red", P.transform.position + Vector3.up * 1.2f * P.ModelScale, Ember,
                        0.5f * P.ModelScale, follow: P.transform);
                }
            }
            for (int i = falling.Count - 1; i >= 0; i--)
            {
                var f = falling[i];
                f.left -= dt;
                if (f.left > 0f) { falling[i] = f; continue; }
                falling.RemoveAt(i);
                Land(f.at);
            }
        }

        public override void OnHit(HitContext h)
        {
            if (!armed || h.kind != DamageKind.Direct || h.target == null || h.sourceId == SourceId) return;
            armed = false;
            timer = 0f;
            Vector3 at = h.target.FlatPos;
            falling.Add((at, FallTime));
            float s = ItemExplosions.FxScale(P) * RangeScale;
            ItemFx.Play("vfx_MeteorRain_01", at + FallFrom * s, null, s, gap: 0f);
        }

        /// <summary>The attack range grows the meteor — its blast radius and its look — in full (at least half size).</summary>
        float RangeScale => Mathf.Max(0.5f, P.AttackRange);

        void Land(Vector3 at)
        {
            var g = GameManager.Instance;
            if (g == null || P.IsDead) return;
            float r = Radius * ItemExplosions.Radius(P) * RangeScale;
            if (ItemVfx.Enabled)
            {
                ItemFx.Play("Ground AOE explosion", at, null, r / CraterRadius * ItemExplosions.FxScale(P), life: 0.9f, gap: 0f);
                ItemExplosions.ExtraFx(P, at, r);
            }
            else Vfx.GroundImpact(at, r, 1f, ring: Ember);
            Sfx.Play("HIT_Heavy", at);
            Sfx.Play("IMP_Dust", at);
            g.Rig.Shake(0.3f);

            float damage = BaseDamage * P.EffectiveStats.attackPower * ItemExplosions.Damage(P);
            scratch.Clear();
            scratch.AddRange(g.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - at;
                if (to.magnitude > r + e.Radius) continue;
                P.DealDamage(e, damage, DamageKind.Derived, SourceId, to.sqrMagnitude > 0.01f ? to.normalized : P.transform.forward,
                    stagger: Stagger);
            }
        }

        public override void OnRemove()
        {
            falling.Clear();
            armed = false;
            timer = 0f;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = armed ? 1f : timer / ArmEvery;
            label = Label;
            color = armed ? Ember : SurvivalFx.SilverDim;
            return true;
        }
    }

    /// <summary>갬빗 (design doc §8): a blow is given up to a pawn — no damage — once every 60 seconds.</summary>
    public sealed class GambitEffect : ItemEffect
    {
        public const string EffectId = "gambit";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new GambitEffect());

        const float Recharge = 60f;
        static string Label => Loc.T("갬빗", "Gambit");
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
            P.Flash(SurvivalFx.SilverFlash, 0.25f);
            ItemFx.Play("vfx_Shield_01", P.transform.position, SurvivalFx.Green, 0.8f, life: 0.5f, follow: P.transform);
            Sfx.Play("HIT_Armor", P.transform.position + Vector3.up);
            game.ShowBanner(Loc.T("갬빗", "Gambit"));
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = 1f - cooldown / Recharge;
            label = Label;
            color = cooldown <= 0f ? SurvivalFx.Green : SurvivalFx.SilverDim;
            return true;
        }
    }
}
