using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>How a hit's damage scales (design doc §1.3).</summary>
    public enum DamageKind
    {
        /// <summary>The King's own blows (light, heavy, throw, counters, E skills): base × attack power × (1 + damage).</summary>
        Direct,
        /// <summary>A copy of a direct blow (sword wave, afterimage, double strike, extra crits): scales like Direct.</summary>
        Copy,
        /// <summary>Independent damage an item makes (explosions, lightning, shockwaves): base × (1 + damage).</summary>
        Derived,
    }

    /// <summary>
    /// One blow going through <see cref="PlayerController"/>'s damage pipeline. Pooled: valid only during the hook it is
    /// passed to — copy what you need, never keep the reference.
    /// <para>Pipeline order: ModifyOutgoing → crit roll → AfterCrit → damage applied → popup → OnHit → OnKill.</para>
    /// </summary>
    public sealed class HitContext
    {
        public EnemyBase target;
        /// <summary>Damage before any stat (attack power, damage, crit, <see cref="multiplier"/>).</summary>
        public float baseDamage;
        public DamageKind kind;
        /// <summary>Who dealt it: "light", "heavy", "gap", "throw", "swing", "counter", "overcrit", or an effect id.</summary>
        public string sourceId;
        /// <summary>Where the blow lands (the target's position) and the direction it travels.</summary>
        public Vector3 position, direction;
        /// <summary>Where the blow comes from (the target reacts away from it).</summary>
        public Vector3 source;
        /// <summary>A heavy attack's blow (charged rush).</summary>
        public bool isHeavy;
        /// <summary>Light combo hit index (0-based), −1 for the heavy, −2 for anything else.</summary>
        public int attackIndex = -2;
        /// <summary><see cref="PlayerController.ComboCounter"/> when the blow landed (this blow included).</summary>
        public int comboStep;
        /// <summary>Pieces this swing had hit before this blow, plus this one (0 for blows outside an attack).</summary>
        public int swingHits;

        /// <summary>The blow may crit.</summary>
        public bool allowCrit = true;
        /// <summary>ModifyOutgoing: conditional crit chance and crit damage added for this blow only.</summary>
        public float critChanceBonus, critDamageBonus;
        /// <summary>ModifyOutgoing: extra damage factor (multiply into it: <c>h.multiplier *= 1.3f</c>).</summary>
        public float multiplier = 1f;
        /// <summary>The crit roll's result, and how many extra crits followed (data for the popup tier; 0 unless an effect sets it in AfterCrit).</summary>
        public bool isCrit;
        public int extraCrits;
        /// <summary>Crit damage factor applied (1 when not a crit). AfterCrit may change it.</summary>
        public float critMultiplier = 1f;
        /// <summary>The roll's chance used (crit chance + bonus; may exceed 1).</summary>
        public float critChance;

        /// <summary>Stagger (poise damage) before the crit/attack-power scaling; whether it may break an exposed target.</summary>
        public float stagger;
        public bool breaker;
        /// <summary>No popup sound, and not counted by <see cref="PlayerController.ComboCounter"/> (ticking damage).</summary>
        public bool quiet;

        /// <summary>Out: the damage dealt, whether it connected and whether it killed.</summary>
        public float finalDamage;
        public bool landed, killed;

        internal bool? presetCrit;
        /// <summary>An extra crit with final damage (PlayerController.DealExtraCrit): skips stats, effects and the roll.</summary>
        internal bool fixedCrit;

        internal void Reset()
        {
            target = null; baseDamage = 0f; kind = DamageKind.Direct; sourceId = null;
            position = direction = source = Vector3.zero;
            isHeavy = false; attackIndex = -2; comboStep = 0; swingHits = 0;
            allowCrit = true; critChanceBonus = critDamageBonus = 0f; multiplier = 1f;
            isCrit = false; extraCrits = 0; critMultiplier = 1f; critChance = 0f;
            stagger = 0f; breaker = false; quiet = false;
            finalDamage = 0f; landed = killed = false;
            presetCrit = null; fixedCrit = false;
        }
    }

    /// <summary>An attack of the King (light chain hit, gap-closer dash or heavy). Reused: valid during the hook only.</summary>
    public sealed class AttackInfo
    {
        public AttackDef def;
        public bool heavy, gapCloser;
        /// <summary>Light combo hit index (0-based; −1 for the gap closer and the heavy) and the chain's length.</summary>
        public int comboIndex, comboLength;
        /// <summary>The heavy's charge level 0–1 (0 for lights).</summary>
        public float charge;
        /// <summary>Facing when the attack started.</summary>
        public Vector3 direction;
        /// <summary>Pieces hit by this attack so far (complete at OnAttackEnd).</summary>
        public int hitsLanded, kills;
    }

    /// <summary>The charged heavy (Royal Rush Cut). Reused: valid during the hook only.</summary>
    public sealed class HeavyInfo
    {
        /// <summary>Charge level 0–1, seconds held, and whether the charge was full.</summary>
        public float charge, chargeSeconds;
        public bool full;
        /// <summary>A follow-up rush fired by an effect (<see cref="PlayerController.StartHeavyRush"/>), not a charged release.</summary>
        public bool followUp;
        /// <summary>Where the rush started and its direction.</summary>
        public Vector3 from, direction;
        /// <summary>Pieces the heavy hit and killed (complete at OnHeavyEnd).</summary>
        public int hitsLanded, kills;
    }

    /// <summary>
    /// Base of every item effect (one instance per held item, made by <see cref="EffectHub"/>'s factory). Override the hooks
    /// you need; all are called by <see cref="PlayerController"/>:
    /// <list type="bullet">
    /// <item><b>OnAcquire / OnRemove</b>: picked / dropped (an E skill replaced, a new run).</item>
    /// <item><b>Tick(dt)</b>: every playing frame (the King's delta time).</item>
    /// <item><b>ModifyStats(s)</b>: every frame on a fresh copy of the base stats (<see cref="PlayerController.EffectiveStats"/>);
    /// add or multiply attackSpeed, attackRange, heavyChargeTimeMult, heavyDamageMult, heavyDashMult, modelScale…</item>
    /// <item><b>ModifyOutgoing(h)</b>: before the crit roll; change h.multiplier, h.critChanceBonus, h.critDamageBonus, h.stagger.</item>
    /// <item><b>AfterCrit(h)</b>: after the crit roll, before damage; set h.extraCrits / h.critMultiplier.</item>
    /// <item><b>OnHit(h) / OnKill(e, h)</b>: after the blow landed (h.finalDamage, h.killed).</item>
    /// <item><b>OnAttackStart(a) / OnAttackEnd(a)</b>: every light, gap-closer and heavy attack.</item>
    /// <item><b>OnComboStep(step, length)</b>: a light chain hit started (1-based).</item>
    /// <item><b>OnHeavyRelease(hv) / OnHeavyEnd(hv)</b>: the charged rush fired / finished.</item>
    /// <item><b>OnDodge()</b>: a roll started.</item>
    /// <item><b>OnTakeHit(ref damage, from)</b>: a blow is about to hurt the King (after defense); lower damage, 0 ignores it. from may be null.</item>
    /// <item><b>HudGauge(out fill01, out label, out color)</b>: optional small HUD gauge (return true to show; Hud iterates <c>P.Hub.Effects</c>).</item>
    /// </list>
    /// Player flags an effect may raise in Tick: <see cref="PlayerController.SuperArmor"/> (no shove / stagger this frame).
    /// Damage from an effect goes through <see cref="PlayerController.DealDamage"/>.
    /// </summary>
    public abstract class ItemEffect
    {
        public PlayerController P { get; internal set; }
        /// <summary>The item id this effect was made for.</summary>
        public string Id { get; internal set; }

        public virtual void OnAcquire() { }
        public virtual void OnRemove() { }
        public virtual void Tick(float dt) { }
        public virtual void ModifyStats(PlayerStats s) { }
        /// <summary>After every effect's ModifyStats: multipliers that must apply on top of all additive bonuses (e.g. attack speed ×2).</summary>
        public virtual void ModifyStatsLate(PlayerStats s) { }
        public virtual void ModifyOutgoing(HitContext h) { }
        public virtual void AfterCrit(HitContext h) { }
        public virtual void OnHit(HitContext h) { }
        public virtual void OnKill(EnemyBase e, HitContext h) { }
        public virtual void OnAttackStart(AttackInfo a) { }
        public virtual void OnAttackEnd(AttackInfo a) { }
        public virtual void OnComboStep(int step, int length) { }
        public virtual void OnHeavyRelease(HeavyInfo hv) { }
        public virtual void OnHeavyEnd(HeavyInfo hv) { }
        public virtual void OnDodge() { }
        public virtual void OnTakeHit(ref float damage, EnemyBase from) { }
        /// <summary>
        /// The blow (after every OnTakeHit reduction) would kill the King: return true to save him — he is left at 1 health
        /// and the blow does nothing else. The first effect returning true wins (do its own FX, e.g. GrantInvulnerability).
        /// </summary>
        public virtual bool OnLethalHit(float damage, EnemyBase from) => false;

        /// <summary>
        /// A small HUD gauge for this effect (overdrive charge, power bank, crit combo…): return true and fill the values to
        /// show one; false (the default) shows nothing. Called by the HUD every GUI frame — no allocation.
        /// </summary>
        /// <param name="fill01">Gauge fill 0–1.</param>
        /// <param name="label">Short text (e.g. "오버드라이브" or "×7"); keep a cached string.</param>
        public virtual bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = 0f;
            label = null;
            color = Color.white;
            return false;
        }
    }

    /// <summary>
    /// The E skill slot's effect: input arrives through OnPressed / OnHeld / OnReleased (E key, pad Y) whenever the King
    /// can take input; check <see cref="PlayerController.CanStartAction"/> and <see cref="Ready"/> before starting, then
    /// <see cref="StartCooldown"/>. The cooldown runs down on its own.
    /// </summary>
    public abstract class ESkillEffect : ItemEffect
    {
        /// <summary>Seconds between uses.</summary>
        public abstract float Cooldown { get; }
        public float CooldownLeft { get; protected set; }
        public bool Ready => CooldownLeft <= 0f;
        /// <summary>0 just used → 1 ready.</summary>
        public float CooldownProgress => Cooldown <= 0f ? 1f : 1f - Mathf.Clamp01(CooldownLeft / Cooldown);
        protected void StartCooldown() => CooldownLeft = Cooldown;
        internal void TickCooldown(float dt) { if (CooldownLeft > 0f) CooldownLeft = Mathf.Max(0f, CooldownLeft - dt); }

        public virtual void OnPressed() { }
        public virtual void OnHeld(float dt) { }
        public virtual void OnReleased() { }
    }

    /// <summary>
    /// The King's held item effects (<see cref="PlayerController.Hub"/>) and the global factory registry. Each effect file
    /// registers itself:
    /// <code>
    /// [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    /// static void Reg() => EffectHub.Register("accel_gear", () => new AccelGear());
    /// </code>
    /// </summary>
    public sealed class EffectHub
    {
        static readonly Dictionary<string, Func<ItemEffect>> registry = new Dictionary<string, Func<ItemEffect>>();

        /// <summary>Registers (or replaces) the factory for <paramref name="effectId"/>.</summary>
        public static void Register(string effectId, Func<ItemEffect> make) => registry[effectId] = make;
        public static bool IsRegistered(string effectId) => effectId != null && registry.ContainsKey(effectId);

        readonly PlayerController player;
        readonly List<ItemEffect> effects = new List<ItemEffect>();
        public EffectHub(PlayerController player) => this.player = player;

        public int Count => effects.Count;
        public IReadOnlyList<ItemEffect> Effects => effects;

        /// <summary>The held E skill (one slot), or null.</summary>
        public ESkillEffect ESkill { get; private set; }

        /// <summary>Makes and adds the effect for <paramref name="effectId"/> (null when it isn't registered).</summary>
        public ItemEffect Add(string effectId)
        {
            if (!registry.TryGetValue(effectId, out var make)) { Debug.LogError($"EffectHub: no effect registered for '{effectId}'"); return null; }
            var fx = make();
            fx.P = player;
            fx.Id = effectId;
            effects.Add(fx);
            if (fx is ESkillEffect skill) ESkill = skill;
            fx.OnAcquire();
            return fx;
        }

        public bool Remove(string effectId)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].Id != effectId) continue;
                var fx = effects[i];
                effects.RemoveAt(i);
                if (fx == ESkill) ESkill = null;
                fx.OnRemove();
                return true;
            }
            return false;
        }

        public void Clear()
        {
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                var fx = effects[i];
                effects.RemoveAt(i);
                fx.OnRemove();
            }
            ESkill = null;
        }

        public bool Has(string effectId)
        {
            foreach (var fx in effects) if (fx.Id == effectId) return true;
            return false;
        }

        public ItemEffect Get(string effectId)
        {
            foreach (var fx in effects) if (fx.Id == effectId) return fx;
            return null;
        }

        public T Get<T>() where T : ItemEffect
        {
            foreach (var fx in effects) if (fx is T t) return t;
            return null;
        }

        // ---------------------------------------------------------------- dispatch (index loops: a hook may add or remove effects)

        internal void Tick(float dt)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] is ESkillEffect s) s.TickCooldown(dt);
                effects[i].Tick(dt);
            }
        }
        internal void ModifyStats(PlayerStats s) { for (int i = 0; i < effects.Count; i++) effects[i].ModifyStats(s); }
        internal void ModifyStatsLate(PlayerStats s) { for (int i = 0; i < effects.Count; i++) effects[i].ModifyStatsLate(s); }
        internal void ModifyOutgoing(HitContext h) { for (int i = 0; i < effects.Count; i++) effects[i].ModifyOutgoing(h); }
        internal void AfterCrit(HitContext h) { for (int i = 0; i < effects.Count; i++) effects[i].AfterCrit(h); }
        internal void OnHit(HitContext h) { for (int i = 0; i < effects.Count; i++) effects[i].OnHit(h); }
        internal void OnKill(EnemyBase e, HitContext h) { for (int i = 0; i < effects.Count; i++) effects[i].OnKill(e, h); }
        internal void OnAttackStart(AttackInfo a) { for (int i = 0; i < effects.Count; i++) effects[i].OnAttackStart(a); }
        internal void OnAttackEnd(AttackInfo a) { for (int i = 0; i < effects.Count; i++) effects[i].OnAttackEnd(a); }
        internal void OnComboStep(int step, int length) { for (int i = 0; i < effects.Count; i++) effects[i].OnComboStep(step, length); }
        internal void OnHeavyRelease(HeavyInfo hv) { for (int i = 0; i < effects.Count; i++) effects[i].OnHeavyRelease(hv); }
        internal void OnHeavyEnd(HeavyInfo hv) { for (int i = 0; i < effects.Count; i++) effects[i].OnHeavyEnd(hv); }
        internal void OnDodge() { for (int i = 0; i < effects.Count; i++) effects[i].OnDodge(); }
        internal void OnTakeHit(ref float damage, EnemyBase from) { for (int i = 0; i < effects.Count; i++) effects[i].OnTakeHit(ref damage, from); }
        internal bool OnLethalHit(float damage, EnemyBase from)
        {
            for (int i = 0; i < effects.Count; i++) if (effects[i].OnLethalHit(damage, from)) return true;
            return false;
        }
    }
}
