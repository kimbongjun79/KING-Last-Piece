using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The speed tree's effects (design doc §4, 「연타 루트」): every blow is a resource. Registered with
    /// <see cref="EffectHub"/> here; their items in <c>ItemCatalog.Speed.cs</c>. Shared look and delayed blows:
    /// <see cref="SpeedFx"/>. The keystone (광속의 왕관) is in <c>LightspeedCrown.cs</c>.
    /// </summary>
    static class SpeedTree
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            EffectHub.Register("ks_lightspeed", () => new LightspeedCrown());
            EffectHub.Register("accel_gear", () => new AccelGear());
            EffectHub.Register("momentum", () => new MomentumEffect());
            EffectHub.Register("overdrive", () => new Overdrive());
            EffectHub.Register("waltz_step", () => new WaltzStep());
            EffectHub.Register("double_strike", () => new DoubleStrike());
            EffectHub.Register("hyakuretsu", () => new Hyakuretsu());
            EffectHub.Register("vampire_combo", () => new VampireCombo());
            EffectHub.Register("afterimage", () => new AfterimageEffect());
            EffectHub.Register("sonic_boom", () => new SonicBoom());
            EffectHub.Register("bullet_time", () => new BulletTime());
            EffectHub.Register("thousand_cuts", () => new ThousandCuts());
            AfterimageEffect.ResetStatics();
            EnemyBase.TimeScaleHook = null;
        }

        /// <summary>One of the King's own swings landing (light chain, gap-closer dash, heavy): what copies repeat.</summary>
        public static bool IsOwnBlow(HitContext h) =>
            h.kind == DamageKind.Direct && h.target != null && (h.sourceId == "light" || h.sourceId == "gap" || h.sourceId == "heavy");

        /// <summary>A blow that counts as a hit for stacks and gauges (the King's blows and their copies; not ticking or derived damage).</summary>
        public static bool CountsAsHit(HitContext h) => h.kind != DamageKind.Derived && !h.quiet;

        /// <summary>The base damage a copy of <paramref name="h"/> starts from (the heavy's multiplier included, as Copy blows skip it).</summary>
        public static float CopyBase(PlayerController p, HitContext h) => h.baseDamage * (h.isHeavy ? p.HeavyDamageMult : 1f);

        /// <summary>"name n" labels 0…max, made once (the HUD asks every GUI frame).</summary>
        public static string[] Labels(string name, int max)
        {
            var a = new string[max + 1];
            for (int i = 0; i <= max; i++) a[i] = name + " " + i;
            return a;
        }

        public static Vector3 Chest(PlayerController p) => p.transform.position + Vector3.up * 1.2f;
    }

    /// <summary>가속 기어: +3% attack speed per hit, up to 20; after 1 s without a hit, one stack falls every 0.5 s (none while 기세등등 is full).</summary>
    public sealed class AccelGear : ItemEffect
    {
        public const int MaxStacks = 20;
        const float PerStack = 0.03f, Grace = 1f, DecayEvery = 0.5f;
        static readonly string[] labels = SpeedTree.Labels("가속", MaxStacks);

        public int Stacks { get; private set; }
        float sinceHit = 99f, decay;

        public override void Tick(float dt)
        {
            sinceHit += dt;
            if (Stacks == 0) return;
            // With 기세등등 full the gear never winds down.
            var m = P.Hub.Get<MomentumEffect>();
            if (m != null && m.Stacks >= MomentumEffect.MaxStacks) { decay = 0f; return; }
            if (sinceHit < Grace) { decay = 0f; return; }
            decay += dt;
            while (decay >= DecayEvery && Stacks > 0)
            {
                decay -= DecayEvery;
                Stacks--;
            }
        }

        public override void OnHit(HitContext h)
        {
            if (!SpeedTree.CountsAsHit(h)) return;
            sinceHit = 0f;
            decay = 0f;
            if (Stacks >= MaxStacks) return;
            Stacks++;
            if (Stacks == MaxStacks)
            {
                // Top gear: a cyan burst off the King.
                Effects.Sparks(SpeedTree.Chest(P), SpeedFx.Cyan, 10, 6f);
                P.Flash(new Color(0.6f, 1.6f, 1.7f), 0.12f);
                Sfx.Play("SPD_GearMax", P.FlatPos);
            }
        }

        public override void ModifyStats(PlayerStats s) => s.attackSpeed += PerStack * Stacks;

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = Stacks / (float)MaxStacks;
            label = labels[Stacks];
            color = SpeedFx.Cyan;
            return Stacks > 0;
        }
    }

    /// <summary>기세등등: each capture +3% move speed and +2% damage, up to 10 (2 at a time while 가속 기어 is at 20); lost when hit.</summary>
    public sealed class MomentumEffect : ItemEffect
    {
        public const int MaxStacks = 10;
        const float MovePerStack = 0.03f, DamagePerStack = 0.02f;
        static readonly string[] labels = SpeedTree.Labels("기세", MaxStacks);
        static readonly Color Gold = new Color(1f, 0.78f, 0.3f);

        public int Stacks { get; private set; }

        public override void OnKill(EnemyBase e, HitContext h)
        {
            if (Stacks >= MaxStacks) return;
            var gear = P.Hub.Get<AccelGear>();
            int add = gear != null && gear.Stacks >= AccelGear.MaxStacks ? 2 : 1;
            Stacks = Mathf.Min(MaxStacks, Stacks + add);
            Effects.Sparks(SpeedTree.Chest(P), Gold, 3 + add * 2, 4f);
            if (Stacks == MaxStacks)
            {
                P.Flash(new Color(1.8f, 1.5f, 0.8f), 0.15f);
                Effects.Wave(P.FlatPos, 1.6f, Gold, 0.4f, 1);
                Sfx.Play("SPD_MomentumMax", P.FlatPos);
            }
        }

        public override void OnTakeHit(ref float damage, EnemyBase from)
        {
            if (damage <= 0f || Stacks == 0 || Hyakuretsu.Guarding(P)) return;
            Stacks = 0;
            Effects.Sparks(SpeedTree.Chest(P), new Color(0.45f, 0.42f, 0.4f), 8, 3f);
        }

        public override void ModifyStats(PlayerStats s)
        {
            s.moveSpeed += MovePerStack * Stacks;
            s.damage += DamagePerStack * Stacks;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = Stacks / (float)MaxStacks;
            label = labels[Stacks];
            color = Gold;
            return Stacks > 0;
        }
    }

    /// <summary>
    /// 오버드라이브: hits in a row fill a gauge (60 hits; it drains after 2 s without one). Full: 10 s of +100% attack speed
    /// in the Sandevistan look (grey world, green / magenta ghosts, damage numbers held back and released at the end); then
    /// the engine overheats — 3 s without attacks.
    /// </summary>
    public sealed class Overdrive : ItemEffect
    {
        enum Phase { Charging, Active, Overheat }

        const float HitsToFill = 60f, ActiveSeconds = 10f, OverheatSeconds = 3f, DrainDelay = 2f, DrainPerSecond = 0.15f;
        static readonly Color Charge = new Color(1f, 0.55f, 0.2f), Burn = new Color(0.35f, 1f, 0.55f), Heat = new Color(0.55f, 0.5f, 0.5f);
        const string ChargeLabel = "오버드라이브", ActiveLabel = "오버드라이브!", HeatLabel = "과열";

        Phase phase;
        float charge, timer, sinceHit, puff;

        public bool IsActive => phase == Phase.Active;

        public override void OnHit(HitContext h)
        {
            if (phase != Phase.Charging || !SpeedTree.CountsAsHit(h)) return;
            sinceHit = 0f;
            charge = Mathf.Min(1f, charge + 1f / HitsToFill);
            if (charge >= 1f) Ignite();
        }

        void Ignite()
        {
            phase = Phase.Active;
            timer = ActiveSeconds;
            charge = 0f;
            SpeedFx.Flash(0.7f);
            P.Flash(new Color(0.8f, 2f, 1f), 0.25f);
            Effects.Wave(P.FlatPos, 3.2f, Burn, 0.5f, 2);
            Effects.Sparks(SpeedTree.Chest(P), Burn, 18, 7f);
            var g = GameManager.Instance;
            if (g != null && g.Rig != null) g.Rig.Kick(0.45f);
            Sfx.Play("SPD_Overdrive_On", P.FlatPos);
        }

        public override void Tick(float dt)
        {
            switch (phase)
            {
                case Phase.Charging:
                    sinceHit += dt;
                    if (sinceHit > DrainDelay && charge > 0f) charge = Mathf.Max(0f, charge - DrainPerSecond * dt);
                    break;
                case Phase.Active:
                    timer -= dt;
                    SpeedFx.RequestSandevistan(1f);
                    SpeedFx.RequestGhosts(2);
                    Hud.HoldPopups = true;
                    if (timer <= 0f) Overheat();
                    break;
                case Phase.Overheat:
                    timer -= dt;
                    // Steam off the overheated engine.
                    puff -= dt;
                    if (puff <= 0f)
                    {
                        puff = 0.12f;
                        Effects.Sparks(SpeedTree.Chest(P) + Vector3.up * 0.3f, Random.value < 0.3f ? new Color(1f, 0.3f, 0.15f) : Heat, 2, 2.5f);
                    }
                    if (timer <= 0f)
                    {
                        phase = Phase.Charging;
                        charge = 0f;
                        sinceHit = 0f;
                    }
                    break;
            }
        }

        void Overheat()
        {
            phase = Phase.Overheat;
            timer = OverheatSeconds;
            Hud.HoldPopups = false;   // the held numbers burst out together
            P.LockAttacks(OverheatSeconds);
            SpeedFx.Flash(0.5f);
            P.Flash(new Color(1.6f, 0.4f, 0.25f), 0.3f);
            Effects.Sparks(SpeedTree.Chest(P), Heat, 14, 4f);
            Sfx.Play("SPD_Overdrive_Off", P.FlatPos);
        }

        public override void ModifyStats(PlayerStats s)
        {
            if (phase == Phase.Active) s.attackSpeed += 1f;
        }

        public override void OnRemove()
        {
            if (phase == Phase.Active) Hud.HoldPopups = false;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            switch (phase)
            {
                case Phase.Active: fill01 = timer / ActiveSeconds; label = ActiveLabel; color = Burn; return true;
                case Phase.Overheat: fill01 = timer / OverheatSeconds; label = HeatLabel; color = Heat; return true;
                default: fill01 = charge; label = ChargeLabel; color = Charge; return true;
            }
        }
    }

    /// <summary>3박자 왈츠: every third swing that lands, each piece it struck takes a fixed beat of damage (Derived) a moment later.</summary>
    public sealed class WaltzStep : ItemEffect
    {
        const float Damage = 10f, BeatDelay = 0.1f;
        static readonly Color Gold = new Color(1f, 0.85f, 0.4f);

        int beat;
        bool counted, onBeat;

        public override void OnAttackStart(AttackInfo a) => counted = false;

        public override void OnHit(HitContext h)
        {
            if (!SpeedTree.IsOwnBlow(h)) return;
            if (!counted)
            {
                counted = true;
                beat++;
                onBeat = beat % 3 == 0;
            }
            if (!onBeat) return;
            SpeedFx.Echo(P, h.target, Damage, DamageKind.Derived, "waltz_step", h.direction, BeatDelay, Gold);
            Effects.Wave(h.target.FlatPos, 1.1f + h.target.Radius, Gold, 0.35f, 1);
        }
    }

    /// <summary>더블 어택: each of the King's blows has a 10% chance to land once more (a Copy, a beat later).</summary>
    public sealed class DoubleStrike : ItemEffect
    {
        const float Chance = 0.1f, Delay = 0.08f;
        static readonly Color White = new Color(1.3f, 1.3f, 1.25f);

        public override void OnHit(HitContext h)
        {
            if (!SpeedTree.IsOwnBlow(h) || Random.value >= Chance) return;
            SpeedFx.Echo(P, h.target, SpeedTree.CopyBase(P, h), DamageKind.Copy, "double_strike", h.direction, Delay, White);
            Hud.ShowCount(h.target.transform.position + Vector3.up * 2.2f, "×2", White, 0.8f);
        }
    }

    /// <summary>
    /// 왕두백열권: the combo (<see cref="PlayerController.ComboCounter"/>, reset when the King stops hitting) pays out at 50 —
    /// a shockwave around the King; 100 — 1 s of invincibility with a flash; 200 — one cut across the whole board.
    /// </summary>
    public sealed class Hyakuretsu : ItemEffect
    {
        const float ShockDamage = 40f, ShockRadius = 4f, GuardSeconds = 1f, BoardDamage = 200f;
        static readonly Color Gold = new Color(1f, 0.82f, 0.35f);

        int lastCombo;
        bool did50, did100, did200;
        float guard, glint;
        readonly List<EnemyBase> scratch = new List<EnemyBase>();

        /// <summary>The 100-hit invincibility is running.</summary>
        public static bool Guarding(PlayerController p)
        {
            var h = p.Hub.Get<Hyakuretsu>();
            return h != null && h.guard > 0f;
        }

        public override void Tick(float dt)
        {
            int c = P.ComboCounter;
            if (c < lastCombo) did50 = did100 = did200 = false;   // the combo broke: every reward again
            lastCombo = c;
            if (!did50 && c >= 50) { did50 = true; Shockwave(); }
            if (!did100 && c >= 100) { did100 = true; Guard(); }
            if (!did200 && c >= 200) { did200 = true; BoardCut(); }

            if (guard > 0f)
            {
                guard -= dt;
                glint -= dt;
                if (glint <= 0f)
                {
                    glint = 0.1f;
                    P.Flash(new Color(1.7f, 1.6f, 1.2f), 0.08f);
                    Effects.Sparks(SpeedTree.Chest(P), Gold, 2, 3f);
                }
            }
        }

        public override void OnTakeHit(ref float damage, EnemyBase from)
        {
            if (guard <= 0f || damage <= 0f) return;
            damage = 0f;
            Effects.Sparks(SpeedTree.Chest(P), Gold, 8, 6f);
        }

        void Collect()
        {
            scratch.Clear();
            var g = GameManager.Instance;
            if (g == null) return;
            foreach (var e in g.Enemies)
                if (e != null && !e.IsDead && e.Targetable) scratch.Add(e);
        }

        /// <summary>50 hits: a golden shockwave around the King (Derived).</summary>
        void Shockwave()
        {
            float r = ShockRadius * P.EffectiveStats.attackRange;
            Vector3 c = P.FlatPos;
            Effects.Shockwave(c, r, Gold, 0.4f);
            Vfx.GroundImpact(c, r, 1.2f, cracks: false, ring: Gold);
            GameManager.Instance.Rig.Shake(0.35f);
            Sfx.Play("SPD_Combo50", c);
            Collect();
            foreach (var e in scratch)
            {
                Vector3 to = e.FlatPos - c;
                if (to.magnitude > r + e.Radius) continue;
                P.DealDamage(e, ShockDamage, DamageKind.Derived, "hyakuretsu", to.sqrMagnitude > 0.0001f ? to.normalized : P.transform.forward, true, 8f);
            }
        }

        /// <summary>100 hits: one second untouchable, in a white flash.</summary>
        void Guard()
        {
            guard = GuardSeconds;
            glint = 0f;
            SpeedFx.Flash(1f);
            P.Flash(new Color(2f, 2f, 1.8f), 0.3f);
            Effects.Sparks(SpeedTree.Chest(P), Color.white, 16, 7f);
            Sfx.Play("SPD_Combo100", P.FlatPos);
        }

        /// <summary>200 hits: one flash of a blade across the whole board — every piece on it is cut.</summary>
        void BoardCut()
        {
            var g = GameManager.Instance;
            Vector3 c = P.FlatPos;
            float span = GameManager.BoardHalf * 2f;
            Quaternion face = P.transform.rotation;
            Vfx.Slash(SlashFxKind.SlashB, c + Vector3.up * 1.2f, face, span * 0.45f, Vfx.Accent);
            Vfx.Slash(SlashFxKind.SlashB, c + Vector3.up * 1.0f, face * Quaternion.Euler(0f, 90f, 0f), span * 0.45f, Vfx.Accent, true);
            SpeedFx.Flash(1.4f);
            g.HitStop(0.12f);
            g.Rig.Shake(0.7f);
            g.Rig.Kick(0.6f);
            g.ShowBanner("왕두백열권!");
            Sfx.Play("SPD_Combo200");
            Collect();
            foreach (var e in scratch)
            {
                Vector3 to = e.FlatPos - c;
                Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : P.transform.forward;
                if (P.DealDamage(e, BoardDamage, DamageKind.Derived, "hyakuretsu", dir, true, 20f, true) <= 0f) continue;
                Vfx.Hit(e.Visual.position + Vector3.up, dir, true, e.Visual);
            }
        }
    }

    /// <summary>뱀파이어 연타: every 10th hit of the combo heals 2.</summary>
    public sealed class VampireCombo : ItemEffect
    {
        const float Heal = 2f;
        static readonly Color Blood = new Color(1f, 0.15f, 0.2f);

        public override void OnHit(HitContext h)
        {
            if (h.quiet || h.comboStep <= 0 || h.comboStep % 10 != 0) return;
            P.Restore(Heal);
            Effects.Sparks(h.target != null ? h.target.transform.position + Vector3.up : SpeedTree.Chest(P), Blood, 4, 3f);
            Effects.Sparks(SpeedTree.Chest(P), Blood, 3, 2f);
        }
    }

    /// <summary>
    /// 킹데비스탄: afterimages at attack speed 150 / 200 / 250% (1 / 2 / 3), one more per 50% above 300%. Each copies the
    /// King's blows at 30% (Copy), green and magenta, a few hundredths of a second behind him.
    /// Other effects may add images for a while (<see cref="Grant"/>) or scale the count (<see cref="BonusMult"/>, 더 킹덤).
    /// </summary>
    public sealed class AfterimageEffect : ItemEffect
    {
        const float CopyShare = 0.3f, Spacing = 0.05f;

        /// <summary>Multiplies the item's images (더 킹덤 sets 2 while time stands still).</summary>
        public static int BonusMult = 1;
        static int grantCount;
        static float grantUntil = -1f;

        internal static void ResetStatics()
        {
            BonusMult = 1;
            grantCount = 0;
            grantUntil = -1f;
        }

        /// <summary>Images from the item at <paramref name="attackSpeed"/> (1 = 100%).</summary>
        public static int TierCount(float attackSpeed)
        {
            if (attackSpeed < 1.5f) return 0;
            int n = attackSpeed >= 2.5f ? 3 : attackSpeed >= 2f ? 2 : 1;
            if (attackSpeed > 3f) n += Mathf.FloorToInt((attackSpeed - 3f) / 0.5f + 0.0001f);
            return n;
        }

        /// <summary>
        /// <paramref name="count"/> extra images for <paramref name="seconds"/> (King's clock), with or without the item.
        /// Refreshes rather than stacks: count = max(live count, count), expiry = max(live expiry, now + seconds).
        /// </summary>
        public static void Grant(PlayerController p, int count, float seconds)
        {
            if (count <= 0) return;
            float now = SpeedFx.KingClock;
            grantCount = now < grantUntil ? Mathf.Max(grantCount, count) : count;
            grantUntil = Mathf.Max(grantUntil, now + seconds);
        }

        /// <summary>Images active now (the item's × <see cref="BonusMult"/>, plus granted ones).</summary>
        public static int Count(PlayerController p)
        {
            if (p == null) return 0;
            int n = p.Has("afterimage") ? TierCount(p.EffectiveStats.attackSpeed) * Mathf.Max(1, BonusMult) : 0;
            if (SpeedFx.KingClock < grantUntil) n += grantCount;
            return n;
        }

        /// <summary>
        /// The images repeat the King's own blow <paramref name="h"/> (light, gap closer, heavy) at 30% each, one after the other.
        /// The item calls this itself; another effect granting images calls it only when the item isn't held.
        /// </summary>
        public static void Echo(PlayerController p, HitContext h)
        {
            if (p == null || !SpeedTree.IsOwnBlow(h)) return;
            int n = Count(p);
            if (n <= 0) return;
            float b = SpeedTree.CopyBase(p, h) * CopyShare;
            for (int i = 0; i < n; i++)
                SpeedFx.Echo(p, h.target, b, DamageKind.Copy, "afterimage", h.direction, Spacing * (i + 1),
                    i % 2 == 0 ? SpeedFx.GhostGreen : SpeedFx.GhostMagenta);
        }

        public override void OnHit(HitContext h) => Echo(P, h);

        public override void OnRemove()
        {
            BonusMult = 1;
            grantCount = 0;
            grantUntil = -1f;
        }
    }

    /// <summary>소닉 붐: at 300% attack speed and over, every swing bursts a sonic ring (size ∝ attack range, Derived damage).</summary>
    public sealed class SonicBoom : ItemEffect
    {
        const float Threshold = 3f, Radius = 2.6f, Damage = 10f;

        public override void OnAttackStart(AttackInfo a)
        {
            var s = P.EffectiveStats;
            if (s.attackSpeed < Threshold) return;
            SpeedFx.SonicRing(P, P.FlatPos, Radius * s.attackRange, Damage);
        }
    }

    /// <summary>
    /// 불릿 타임: the pieces around the King move and attack slower the faster he swings — −10% at 200%, −20% at 300%,
    /// at most −35% — and the world loses colour in proportion.
    /// </summary>
    public sealed class BulletTime : ItemEffect
    {
        const float Radius = 7f, MaxSlow = 0.35f;
        System.Func<EnemyBase, float> hook;
        float slow;

        /// <summary>Slow (0–0.35) at <paramref name="attackSpeed"/> (1 = 100%).</summary>
        public static float SlowAt(float attackSpeed) => Mathf.Clamp(0.1f * (attackSpeed - 1f), 0f, MaxSlow);

        public override void OnAcquire()
        {
            hook = Scale;
            EnemyBase.TimeScaleHook = hook;
        }

        public override void OnRemove()
        {
            if (EnemyBase.TimeScaleHook == hook) EnemyBase.TimeScaleHook = null;
        }

        float Scale(EnemyBase e)
        {
            if (slow <= 0f || P == null || P.IsDead) return 1f;
            Vector3 to = e.FlatPos - P.FlatPos;
            return to.sqrMagnitude <= Radius * Radius ? 1f - slow : 1f;
        }

        public override void Tick(float dt)
        {
            slow = SlowAt(P.EffectiveStats.attackSpeed);
            if (slow > 0f) SpeedFx.RequestSandevistan(0.45f * slow / MaxSlow);
        }
    }

    /// <summary>천 개의 상처: striking the same piece again (within 1.5 s) deals +8% per previous blow, up to +80%.</summary>
    public sealed class ThousandCuts : ItemEffect
    {
        const int MaxStacks = 10;
        const float PerStack = 0.08f, Window = 1.5f;
        static readonly Color Crimson = new Color(1f, 0.12f, 0.15f);

        struct Mark { public int stacks; public float last; }

        readonly Dictionary<EnemyBase, Mark> marks = new Dictionary<EnemyBase, Mark>();
        readonly List<EnemyBase> stale = new List<EnemyBase>();
        float sweep;

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.kind == DamageKind.Derived || h.target == null) return;
            if (marks.TryGetValue(h.target, out var m) && SpeedFx.KingClock - m.last <= Window && m.stacks > 0)
                h.multiplier *= 1f + PerStack * Mathf.Min(m.stacks, MaxStacks);
        }

        public override void OnHit(HitContext h)
        {
            if (!SpeedTree.CountsAsHit(h) || h.target == null || h.killed) return;
            float now = SpeedFx.KingClock;
            marks.TryGetValue(h.target, out var m);
            m.stacks = now - m.last > Window ? 1 : Mathf.Min(MaxStacks + 1, m.stacks + 1);
            m.last = now;
            marks[h.target] = m;
            // Fine cuts pile up on the piece: more red sparks the deeper the stack.
            int bonus = m.stacks - 1;
            if (bonus >= 3) Effects.Sparks(h.target.transform.position + Vector3.up * 1.1f, Crimson, 1 + bonus / 3, 4f);
            if (bonus >= MaxStacks) h.target.Flash(new Color(1.6f, 0.2f, 0.25f), 0.05f);
        }

        public override void Tick(float dt)
        {
            sweep -= dt;
            if (sweep > 0f || marks.Count == 0) return;
            sweep = 2f;
            float now = SpeedFx.KingClock;
            stale.Clear();
            foreach (var kv in marks)
                if (kv.Key == null || kv.Key.IsDead || now - kv.Value.last > Window) stale.Add(kv.Key);
            foreach (var e in stale) marks.Remove(e);
        }
    }
}
