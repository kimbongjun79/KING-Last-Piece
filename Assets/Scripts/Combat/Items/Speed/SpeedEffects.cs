using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The speed route's effects (design doc v0.4 §14): 가속, 킹데비스탄 and the bullet-mode supports 100만 볼트 / 도탄.
    /// Registered with <see cref="EffectHub"/> here; their items in <c>ItemCatalog.Light.cs</c>.
    /// Shared look and delayed blows: <see cref="SpeedFx"/>. The core 오버 드라이브 is in <c>LightspeedCrown.cs</c>, 공전 탄환 in
    /// <c>OrbitBullets.cs</c> and 탄창 확장 in <c>OrbitMods.cs</c>.
    /// </summary>
    static class SpeedTree
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            EffectHub.Register(LightspeedCrown.Key, () => new LightspeedCrown());
            EffectHub.Register(AccelGear.Key, () => new AccelGear());
            EffectHub.Register(Overdrive.Key, () => new Overdrive());
            EffectHub.Register(MillionVolt.Key, () => new MillionVolt());
            EffectHub.Register(Ricochet.Key, () => new Ricochet());
            EffectHub.Register(OrbitBullets.EffectId, () => new OrbitBullets());
            EnemyBase.TimeScaleHook = null;
        }

        /// <summary>
        /// One of the King's own direct blows landing (light chain, gap-closer dash, heavy, or a 공전 탄환 round): what
        /// copies repeat. Ricochet shards, ghost rounds and every other copy are not Direct, so they never count.
        /// </summary>
        public static bool IsOwnBlow(HitContext h) =>
            h.kind == DamageKind.Direct && h.target != null &&
            (h.sourceId == "light" || h.sourceId == "gap" || h.sourceId == "heavy" || h.sourceId == OrbitBullets.SourceId);

        /// <summary>The base damage a copy of <paramref name="h"/> starts from (the heavy's multiplier included, as Copy blows skip it).</summary>
        public static float CopyBase(PlayerController p, HitContext h) => h.baseDamage * (h.isHeavy ? p.HeavyDamageMult : 1f);

        /// <summary>
        /// "name n" labels 0…max in Korean (<paramref name="ko"/>) and English (<paramref name="en"/>), made once (the HUD
        /// asks every GUI frame); indexing picks the chosen language's text.
        /// </summary>
        public static GaugeLabels Labels(string ko, string en, int max)
        {
            var k = new string[max + 1];
            var e = new string[max + 1];
            for (int i = 0; i <= max; i++) { k[i] = ko + " " + i; e[i] = en + " " + i; }
            return new GaugeLabels(k, e);
        }

        /// <summary>Prebuilt counter labels in both languages; <c>labels[n]</c> is the chosen language's (no allocation).</summary>
        public readonly struct GaugeLabels
        {
            readonly string[] ko, en;
            public GaugeLabels(string[] ko, string[] en) { this.ko = ko; this.en = en; }
            public string this[int i] => (Loc.En ? en : ko)[i];
        }

        public static Vector3 Chest(PlayerController p) => p.transform.position + Vector3.up * 1.2f;
    }

    /// <summary>
    /// 가속 (development defaults): each of the King's own direct hits adds +<see cref="PerStack"/> attack speed, up to
    /// <see cref="MaxStacks"/>; after <see cref="Grace"/> s without one a stack falls off every <see cref="DecayEvery"/> s.
    /// With 공전 탄환 it also winds the held light fire up (<see cref="OrbitBullets.RampMax"/>).
    /// Look (the Tazo pack's "L_Twist_sorsery" loop, copied as "Twist sorcery", <see cref="ItemFx"/>; the feet circle and rising arrows it had are
    /// now the combo rank's, <see cref="ComboAura"/>): from 5 stacks cyan wisps of energy twist up around the King,
    /// wider and faster at 10 and 15; reaching the top bursts blue sparks off him with a cyan flash; once hits stop and
    /// stacks start falling off the wisps slow and flicker grey.
    /// </summary>
    public sealed class AccelGear : ItemEffect
    {
        public const string Key = "accel_gear";
        public const int MaxStacks = 15;
        // Stacks fall off fast: after 0.6 s without a hit, one every 0.1 s (a full 15 gone in 1.5 s) [제안 - 개발 기본값].
        public const float PerStack = 0.03f, Grace = 0.6f, DecayEvery = 0.1f;
        static readonly SpeedTree.GaugeLabels labels = SpeedTree.Labels("가속", "Haste", MaxStacks);

        int stacks;
        float sinceHit, decay;
        ItemFx.Held aura;
        bool wasCooling;

        const string AuraPrefab = "Twist sorcery", TopPrefab = "Sparks explode blue";

        /// <summary>Stacks are falling off (no hit for <see cref="Grace"/> s).</summary>
        public bool Cooling => stacks > 0 && sinceHit >= Grace;

        public override void OnRemove()
        {
            aura?.Release();
            aura = null;
        }

        public override void OnHit(HitContext h)
        {
            if (!SpeedTree.IsOwnBlow(h)) return;
            sinceHit = 0f;
            decay = 0f;
            if (stacks >= MaxStacks) return;
            if (++stacks == MaxStacks) TopOut();
        }

        /// <summary>The top stack: one cyan flash on the King and a burst of blue sparks off him.</summary>
        void TopOut()
        {
            P.Flash(SpeedFx.CyanFlash, 0.2f);
            ItemFx.Play(TopPrefab, SpeedTree.Chest(P), SpeedFx.Cyan, 0.8f * P.ModelScale, life: 0.6f, follow: P.transform, gap: 0.5f);
            Sfx.Play("SPD_MomentumMax", P.FlatPos);
        }

        public override void Tick(float dt)
        {
            sinceHit += dt;
            if (stacks > 0 && sinceHit >= Grace)
            {
                decay += dt;
                if (decay >= DecayEvery) { decay -= DecayEvery; stacks--; }
            }
            ShowAura();
        }

        /// <summary>The aura: hidden under 5 stacks, one size and pace step per 5; grey and flickering while cooling.</summary>
        void ShowAura()
        {
            int tier = stacks / 5;
            if (aura == null)
            {
                if (tier == 0) return;
                aura = ItemFx.Hold(AuraPrefab, P.transform, Vector3.up * 1f);
                if (aura == null) return;
            }
            bool on = tier > 0 && !P.IsDead;
            aura.Visible = on;
            if (!on) return;
            // [제안 - 개발 기본값] sizes: the authored loop wraps a 2 m figure (its emission shape scales, not the motes).
            float size = (0.6f + 0.1f * tier) * P.ModelScale;
            bool cooling = Cooling;
            if (cooling)
            {
                bool lit = Mathf.Repeat(Time.time * 9f, 1f) < 0.5f;
                aura.Set(lit ? CoolGrey : CoolGrey * 0.45f, size, 0.5f);
            }
            else aura.Set(SpeedFx.Cyan, size, 0.8f + 0.35f * tier);
            // The particles already out keep their colour: swap them at once when it cools or heats again.
            if (cooling != wasCooling) aura.Restart();
            wasCooling = cooling;
        }

        public override void ModifyStats(PlayerStats s) => s.attackSpeed += PerStack * stacks;

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = stacks / (float)MaxStacks;
            label = labels[stacks];
            color = Cooling ? CoolGrey : SpeedFx.Cyan;
            return true;
        }

        internal static readonly Color CoolGrey = new Color(0.55f, 0.6f, 0.62f);
    }

    /// <summary>
    /// 킹데비스탄 (id overdrive): kills fill a gauge (<see cref="KillsToFill"/>). Full: <see cref="ActiveSeconds"/> s of
    /// +100% attack speed while every piece's whole clock — moves, wind-ups, attacks, cooldowns — runs at
    /// <see cref="EnemyClock"/> (<see cref="EnemyBase.TimeScaleHook"/>), in the Sandevistan look (grey world, cyan / magenta
    /// ghosts, damage numbers held back and released at the end); then <see cref="CooldownSeconds"/> s before kills count again.
    /// </summary>
    public sealed class Overdrive : ItemEffect
    {
        public const string Key = "overdrive";
        enum Phase { Charging, Active, Cooldown }

        public const int KillsToFill = 60;
        public const float ActiveSeconds = 10f, CooldownSeconds = 60f, EnemyClock = 0.1f;
        static string ActiveLabel => Loc.T("킹데비스탄!", "Kingdevistan!");
        static string CoolLabel => Loc.T("킹데비스탄 대기", "Kingdevistan CD");
        static readonly SpeedTree.GaugeLabels labels = SpeedTree.Labels("킹데비스탄", "Kingdevistan", KillsToFill);

        Phase phase;
        int kills;
        float timer;
        bool holdsPopups;
        System.Func<EnemyBase, float> hook;

        public override void OnAcquire() => hook = SlowPiece;

        static float SlowPiece(EnemyBase e) => EnemyClock;

        public override void OnKill(EnemyBase e, HitContext h)
        {
            if (phase != Phase.Charging) return;
            if (++kills >= KillsToFill) Ignite();
        }

        void Ignite()
        {
            phase = Phase.Active;
            timer = ActiveSeconds;
            kills = 0;
            EnemyBase.TimeScaleHook = hook;
            // The numbers dealt meanwhile stay hidden and burst out together at the end (unless something else holds them).
            holdsPopups = !Hud.HoldPopups;
            if (holdsPopups) Hud.HoldPopups = true;
            SpeedFx.Flash(0.7f);
            P.Flash(SpeedFx.MagentaFlash, 0.25f);
            var g = GameManager.Instance;
            if (g != null && g.Rig != null) g.Rig.Kick(0.45f);
            Sfx.Play("SPD_Overdrive_On", P.FlatPos);
        }

        public override void Tick(float dt)
        {
            switch (phase)
            {
                case Phase.Active:
                    timer -= dt;
                    EnemyBase.TimeScaleHook = hook;
                    SpeedFx.RequestSandevistan(1f);
                    SpeedFx.RequestGhosts(2);
                    if (timer <= 0f) CoolDown();
                    break;
                case Phase.Cooldown:
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        phase = Phase.Charging;
                        kills = 0;
                    }
                    break;
            }
        }

        void CoolDown()
        {
            phase = Phase.Cooldown;
            timer = CooldownSeconds;
            Release();
            SpeedFx.Flash(0.5f);
            P.Flash(SpeedFx.MagentaFlash, 0.3f);
            Sfx.Play("SPD_Overdrive_Off", P.FlatPos);
        }

        /// <summary>The pieces' clocks run free again and the held numbers burst out.</summary>
        void Release()
        {
            if (EnemyBase.TimeScaleHook == hook) EnemyBase.TimeScaleHook = null;
            if (holdsPopups) Hud.HoldPopups = false;
            holdsPopups = false;
        }

        public override void ModifyStats(PlayerStats s)
        {
            if (phase == Phase.Active) s.attackSpeed += 1f;
        }

        public override void OnRemove() => Release();

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            switch (phase)
            {
                case Phase.Active: fill01 = timer / ActiveSeconds; label = ActiveLabel; color = SpeedFx.Magenta; return true;
                case Phase.Cooldown: fill01 = 1f - timer / CooldownSeconds; label = CoolLabel; color = SpeedFx.MagentaDim; return true;
                default: fill01 = kills / (float)KillsToFill; label = labels[Mathf.Clamp(kills, 0, KillsToFill)]; color = SpeedFx.Cyan; return true;
            }
        }
    }

    /// <summary>
    /// 100만 볼트 (bullet mode): every loaded and flying 공전 탄환 round has a small cyan arc spinning round it
    /// (<see cref="Spin"/>, drawn by <see cref="OrbitBulletsView"/> and <see cref="OrbitBulletFx"/>); each round's direct hit
    /// strikes a bolt on the piece — a separate Derived hit of <see cref="Share"/> of the round's damage (sourceId
    /// <see cref="Key"/>).
    /// </summary>
    public sealed class MillionVolt : ItemEffect
    {
        public const string Key = "million_volt";
        public const float Share = 0.5f;
        /// <summary>Arcs left free for every other lightning (chain lightning, 벽력일섬) while the rounds crackle.</summary>
        const int ReserveArcs = 20;
        const int MaxBoltsPerFrame = 3;

        static int boltFrame = -1, boltsThisFrame;

        public static bool Held(PlayerController p) => p != null && p.Has(Key);

        public override void OnHit(HitContext h)
        {
            var e = h.target;
            if (e == null || h.kind != DamageKind.Direct || h.sourceId != OrbitBullets.SourceId || h.finalDamage <= 0f) return;
            Bolt(e);
            if (!e.IsDead) P.DealFixed(e, h.finalDamage * Share, Key, h.direction);
        }

        /// <summary>The bolt from the sky onto the struck piece (its look; a few per frame at most).</summary>
        static void Bolt(EnemyBase e)
        {
            if (boltFrame != Time.frameCount) { boltFrame = Time.frameCount; boltsThisFrame = 0; }
            if (boltsThisFrame++ >= MaxBoltsPerFrame) return;
            Vector3 at = e.Visual.position + Vector3.up * 1.1f;
            Vector3 sky = at + new Vector3(Random.Range(-0.6f, 0.6f), 5.5f, Random.Range(-0.6f, 0.6f));
            LightningFx.Arc(sky, at, 0.22f, 0.45f);
            LightningFx.Impact(at, 3, 6);
            e.Flash(new Color(0.9f, 1.6f, 2.2f), 0.06f);
            if (boltsThisFrame == 1) Sfx.Play("IMP_CrackBurst", at);
        }

        /// <summary>One short cyan arc round a round at <paramref name="center"/> (a chord of a circle of <paramref name="radius"/>
        /// starting at <paramref name="angle"/> degrees); dropped while the lightning pool is busy.</summary>
        public static void Spin(Vector3 center, float radius, float angle)
        {
            if (LightningFx.ArcsAlive >= LightningFx.MaxArcs - ReserveArcs) return;
            Vector3 a = center + Quaternion.AngleAxis(angle, Vector3.up) * new Vector3(radius, 0.25f * radius, 0f);
            Vector3 b = center + Quaternion.AngleAxis(angle + 120f, Vector3.up) * new Vector3(radius, -0.25f * radius, 0f);
            LightningFx.Arc(a, b, 0.08f, 0.16f, false);
        }
    }

    /// <summary>
    /// 도탄 (bullet mode): after a light or volley round lands, a shard ricochets off the piece to the nearest other piece
    /// within <see cref="Radius"/> m for <see cref="Share"/> of that hit — a Copy blow that can crit (sourceId
    /// <see cref="Key"/>). The shard never ricochets again.
    /// </summary>
    public sealed class Ricochet : ItemEffect
    {
        public const string Key = "ricochet";
        public const float Share = 0.3f, Radius = 4f;

        public override void OnHit(HitContext h)
        {
            var from = h.target;
            if (from == null || h.kind != DamageKind.Direct || h.sourceId != OrbitBullets.SourceId) return;
            var orbit = P.Hub.Get<OrbitBullets>();
            var to = orbit != null ? Nearest(from) : null;
            if (to == null) return;
            orbit.LaunchRicochet(from, to, SpeedTree.CopyBase(P, h) * Share);
        }

        static EnemyBase Nearest(EnemyBase from)
        {
            var g = GameManager.Instance;
            if (g == null) return null;
            EnemyBase best = null;
            float bestD = Radius * Radius;
            Vector3 c = from.FlatPos;
            foreach (var e in g.Enemies)
            {
                if (e == null || e == from || e.IsDead || !e.Targetable) continue;
                float d = (e.FlatPos - c).sqrMagnitude;
                if (d > bestD) continue;
                bestD = d;
                best = e;
            }
            return best;
        }
    }
}
