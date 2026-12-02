using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The White King: fights with its own body (lean, spin, topple, stomp…) defined by an AttackStyle.
    /// Stamina-gated light/heavy attacks, charge-limited i-frame rolls with a perfect dodge (slow motion →
    /// Royal Throw counter), lock-on and healing flasks. All motion is procedural.
    /// </summary>
    public class PlayerController : Actor
    {
        enum State { Normal, Attack, Charge, Dodge, Heal, Stagger, Counter, External, Dead }
        public enum Buffered { None, Light, Heavy, Dodge, Heal }

        PlayerStats stats = PlayerStats.Classic();
        /// <summary>
        /// The King's base stats (start values + the stat items picked). Setting a fresh set (a new run) also forgets the
        /// items and their effects. Combat reads <see cref="EffectiveStats"/>.
        /// </summary>
        public PlayerStats Stats
        {
            get => stats;
            set
            {
                stats = value;
                Items.Clear();
                Hub.Clear();
                ComboOverride = null;
                HeavyOverride = null;
                LightOverride = null;
                lightOverrideHeld = lightSwallowed = false;
                orbitHeavyHeld = false;
                TempestFinisher = false;
                ChargeTint = null;
                ComboCounter = 0;
                attackLockUntil = 0f;
                RefreshStats();
            }
        }

        PlayerStats effective;            // null: no effects held, the base stats are the effective ones
        readonly PlayerStats effectiveBuffer = new PlayerStats();
        /// <summary>The stats in use this frame: <see cref="Stats"/> plus every held effect's <see cref="ItemEffect.ModifyStats"/>.</summary>
        public PlayerStats EffectiveStats => effective ?? stats;
        /// <summary>
        /// Attack speed and range as they act in play (<see cref="PlayerStats.Diminished"/> of the effective stats, refreshed
        /// every frame): timings, reaches and radii use these; the shown stat and the item tiers keep the linear values.
        /// </summary>
        public float AttackSpeed { get; private set; } = 1f;
        public float AttackRange { get; private set; } = 1f;

        EffectHub hub;
        /// <summary>The held items' effects (dispatches every hook).</summary>
        public EffectHub Hub => hub ??= new EffectHub(this);
        /// <summary>The held E skill, or null.</summary>
        public ESkillEffect ESkill => Hub.ESkill;

        /// <summary>Stamina gates attacks and sprinting (off in the 무쌍 mode).</summary>
        public bool UsesStamina => stats.usesStamina;
        /// <summary>Flasks can be drunk (off in the 무쌍 mode).</summary>
        public bool UsesFlasks => stats.usesFlasks;
        /// <summary>Nothing costs stamina: the lab switch, or a mode without stamina.</summary>
        bool FreeStamina => InfiniteStamina || !UsesStamina;
        public float MaxStamina => EffectiveStats.maxStamina;
        public int MaxFlasks => EffectiveStats.maxFlasks;
        public float HealAmount => EffectiveStats.healAmount;
        const float MoveSpeed = 5.2f, LockedMoveSpeed = 4.3f;
        const float SprintSpeed = 8.2f, SprintDrain = 14f, SprintRecoverAt = 20f;
        /// <summary>Light (combo) attacks cost only this fraction of their listed stamina.</summary>
        const float LightCostScale = 0.35f;
        // Auto-aim: only pieces within this range (scaled by the attack's reach) are considered.
        const float AssistMinRange = 2.5f, AssistMaxRange = 4.5f;
        // Gap closer: a target within this angle of the aim, and where to stop in front of it.
        const float GapAngle = 100f, GapInputAngle = 35f, GapStopDistance = 0.5f;
        // The dash aims past the contact point (a piece in the way stops it there anyway), so one stepping back is still caught.
        const float GapOvershoot = 1.3f;
        const float NormalDodgeDuration = 0.5f, NormalDodgeCancelAt = 0.4f;
        const float NormalIFrameEnd = 0.36f, NormalJustWindow = 0.14f;
        // Keep the original vulnerable recovery and cancel gaps after the longer Endless i-frame window.
        float DodgeDuration => NormalDodgeDuration + (IFrameEnd - NormalIFrameEnd);
        float DodgeCancelAt => NormalDodgeCancelAt + (IFrameEnd - NormalIFrameEnd);
        /// <summary>The roll's invincibility, from its start (enemy warnings time their "now" cue on it).</summary>
        public const float IFrameStart = 0.03f;
        public static float IFrameEnd => MusouEnemyTuning.Enabled
            ? IFrameStart + (NormalIFrameEnd - IFrameStart) * MusouEnemyTuning.DodgeInvulnerabilityMultiplier
            : NormalIFrameEnd;

        // Dodge charges replace stamina for rolling: a short burst of rolls, refilled quickly.
        public int MaxDodges => EffectiveStats.maxDodges;
        const float BaseDodgeRechargeTime = 1.5f, DodgeRechargeDelay = 0.5f;
        /// <summary>Seconds to refill one roll charge.</summary>
        public float DodgeRechargeTime => BaseDodgeRechargeTime / Mathf.Max(0.1f, EffectiveStats.dodgeRecharge);

        // Perfect dodge: an attack that lands (or misses by a hair) within this long after the roll starts.
        public static float JustWindow => NormalJustWindow *
            (MusouEnemyTuning.Enabled ? MusouEnemyTuning.PerfectDodgeMultiplier : 1f);
        public const float NearMissMargin = 0.35f;
        // An ordinary roll that took a blow on its i-frames (not a perfect dodge): a short guard once the roll ends, so the
        // next blow of a combo doesn't land at once.
        const float DodgeSuccessGuard = 0.2f;
        const float SlowScale = 0.25f, SlowDuration = 1.6f;

        // Royal Throw (counter after a perfect dodge): approach, swing the piece around twice, hurl it.
        const float CounterApproach = 0.12f, CounterRelease = 0.74f, CounterDuration = 1.0f;
        // All of the throw damage lands on impact, so the piece always gets to fly first.
        const float SwingRadius = 1.8f;
        const float HealDuration = 1.1f, HealAt = 0.6f;
        static float StaminaRegen => Balance.D.player.staminaRegen;
        static float StaminaDelay => Balance.D.player.staminaDelay;
        const float BufferWindow = 0.4f, LockRange = 20f;
        const float ModelHeight = PieceFactory.KingHeight;
        /// <summary>Rest height of the body's centre and the base's rim radius the body pose leans about (phantoms reuse them).</summary>
        public const float CenterHeight = 0.95f, BaseRadius = 0.42f;

        public float Stamina { get; private set; }
        public int Flasks { get; private set; }
        public EnemyBase LockTarget { get; private set; }
        // Resolved on first use, not in a field initializer: building the styles reads the balance sheet
        // (Resources.Load), which Unity forbids while the component is being constructed.
        AttackStyle style;
        public AttackStyle Style { get => style ??= AttackStyles.Default; set => style = value; }
        /// <summary>Training ground's heavy-cut comparison only: a heavy motion trial, without changing the shared attack style.</summary>
        public AttackDef HeavyMotionTrial { get; set; }
        /// <summary>Practice Arena's ranged boss-counter motion choice (0–3); gameplay uses the chosen second motion.</summary>
        public int BossRangedCounterVariant { get; set; } = 1;
        /// <summary>Practice Arena's close counter choice (0–3); the game uses the third (the in-place thrust).</summary>
        public int BossCloseCounterVariant { get; set; } = 2;
        public bool IsInvulnerable =>
            (state == State.Dodge && stateTime >= IFrameStart && stateTime <= IFrameEnd) || state == State.Counter ||
            perfectGuard > 0f || dodgeGuard > 0f || effectGuard > 0f;
        /// <summary>Seconds of invincibility granted by an item effect (King's clock).</summary>
        float effectGuard;
        /// <summary>Item effects: the King is invincible for <paramref name="seconds"/> (on his own clock; never shortens a running guard).</summary>
        public void GrantInvulnerability(float seconds) => effectGuard = Mathf.Max(effectGuard, seconds);
        /// <summary>Seconds of invincibility left from a perfect dodge (its whole slow motion).</summary>
        float perfectGuard;
        /// <summary>Seconds of invincibility left after an ordinary roll that took a blow; and whether this roll took one.</summary>
        float dodgeGuard;
        bool rollTookBlow;
        public int DodgeCharges { get; private set; }
        public float DodgeRechargeProgress => DodgeCharges >= MaxDodges ? 1f : Mathf.Clamp01(dodgeRecharge / DodgeRechargeTime);
        public int JustDodgeCount { get; private set; }
        public int ThrowCount { get; private set; }
        /// <summary>
        /// A perfect dodge happened and the dodged piece can still be grabbed (shown as a prompt). Two-stage posture: an
        /// exposed common piece gets the Royal Throw, every other target the close or ranged counter.
        /// </summary>
        public bool CounterReady => Game != null && Game.SlowMoActive && justTarget != null && justTarget.CanBeGrabbed;
        static bool IsThrowTarget(EnemyBase e) => !e.IsBoss && (!e.UsesTwoStage || e.IsExposed);
        public bool IsCountering => state == State.Counter;
        public bool IsSprinting { get; private set; }
        public Vector3 LastDodgeDirection { get; private set; }
        bool InputEnabled { get; set; } = true;
        public bool IsDodging => state == State.Dodge;
        public bool IsAttacking => state == State.Attack;
        public bool IsIdle => state == State.Normal;
        public AttackDef CurrentAttack => state == State.Attack ? atk : null;
        public float StateTime => stateTime;
        /// <summary>For automated tests: ignore damage.</summary>
        public bool GodMode { get; set; }
        /// <summary>Attack Lab: actions cost no stamina.</summary>
        public bool InfiniteStamina { get; set; }
        /// <summary>Movement injected by lab automation (world space, length ≤ 1); used instead of the stick when set.</summary>
        public Vector3 DebugMove { get; set; }
        public bool DebugSprint { get; set; }

        State state;
        float stateTime, staminaDelay;
        AttackDef atk;
        int comboIndex;
        bool hitStopUsed, atkUsesSlashFx;
        bool atkIsGapCloser;   // the dash covers an exact distance: no dynamism scaling of its root motion
        bool healed;
        GameObject healFx;   // looping healing aura, while the flask is being drunk
        HashSet<EnemyBase>[] hitSets = new HashSet<EnemyBase>[0];
        bool[] windowStarted = new bool[0];
        int[] sparksEmitted = new int[0];
        /// <summary>White sparks a spark-trail window throws off its crown over the whole window (whatever the frame rate or attack speed).</summary>
        const int SparkTrailCount = 60;
        readonly List<EnemyBase> scratch = new List<EnemyBase>();
        Vector3 dodgeDir, knockback;
        Buffered buffer;
        float bufferTimer, bobPhase;
        float prevMove;
        float dodgeRecharge, sprintBlend;
        bool sprintExhausted;
        bool justThisDodge;
        EnemyBase justTarget, counterTarget;
        /// <summary>The perfect dodge was of a Dark piece's phantom: the counter is the ranged one, however far the piece.</summary>
        bool justFromPhantom;
        Vector3 justBossBack;
        readonly List<EnemyBase> assistNearby = new List<EnemyBase>();
        readonly List<Vector3> assistCandidates = new List<Vector3>();
        Vector3 counterFrom, counterTo;
        float counterAngle0, counterSpin = 1f;  // spin: +1 clockwise, -1 counter-clockwise (random per throw)
        // Sound-event bookkeeping (footstep phase, edge-triggered warnings, lock changes).
        int lastStep;
        bool prevSprint, lowHpWarned, lowStaminaWarned, swingSfx;
        int inkArcs;   // ink arcs drawn so far along the Royal Throw swing
        EnemyBase prevLock;
        bool counterReleased;
        readonly HashSet<EnemyBase> counterHits = new HashSet<EnemyBase>();

        // Built once (in edit mode by the world bake, or at runtime) and kept in the scene.
        [SerializeField, HideInInspector] Transform body;

        protected override float DeltaTime => Game != null ? Game.PlayerDeltaTime : Time.deltaTime;
        [SerializeField, HideInInspector] TrailRenderer crownTrail, baseTrail;

        /// <summary>Builds the King's model and trails unless they are already there (baked into the scene).</summary>
        public void Build()
        {
            if (body == null)
            {
                body = new GameObject("Body").transform;
                body.SetParent(transform, false);

                var model = PieceFactory.BuildPlayerKing(body, ModelHeight);
                model.localPosition = new Vector3(0f, -CenterHeight, 0f);

                crownTrail = CreateTrail(new Vector3(0f, ModelHeight - CenterHeight - 0.05f, 0f), 0.42f, new Color(1f, 0.78f, 0.35f) * 3.5f);
                baseTrail = CreateTrail(new Vector3(0f, -CenterHeight + 0.15f, 0f), 0.22f, new Color(1f, 0.85f, 0.6f) * 1.5f);
            }
            // The white crown/base trails are retired (authored slashes replace them); the crown transform is still
            // used as an effect anchor, so only the rendering is switched off.
            crownTrail.enabled = baseTrail.enabled = false;

            Radius = 0.45f;
        }

        TrailRenderer CreateTrail(Vector3 localPos, float width, Color emission)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(body, false);
            go.transform.localPosition = localPos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.16f;
            tr.minVertexDistance = 0.04f;
            tr.widthMultiplier = width;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            tr.sharedMaterial = MaterialLib.Get(Color.black, 0f, 0f, emission);
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            return tr;
        }

        public void ResetForWave(Vector3 pos, float yaw)
        {
            body.gameObject.SetActive(true);   // shattered on death
            body.localPosition = Vector3.zero;
            crumbled = false;
            InitActor(EffectiveStats.maxHealth);
            Stamina = MaxStamina;
            effectGuard = 0f;
            Flasks = MaxFlasks;
            Enter(State.Normal);
            buffer = Buffered.None;
            LockTarget = null;
            DodgeCharges = MaxDodges;
            dodgeRecharge = 0f;
            justTarget = counterTarget = null;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            ApplyPose(default);
            crownTrail.emitting = baseTrail.emitting = false;
            crownTrail.Clear();
            baseTrail.Clear();
            SetGlow(Color.black);
        }

        float CostFactor => Mathf.Max(0f, 1f - EffectiveStats.attackCostCut);
        /// <summary>Stamina a light combo hit costs (for the stats screen).</summary>
        public float LightAttackCost => LightCostOf(Style ?? AttackStyles.Default, 0) * CostFactor;
        /// <summary>Stamina the charged heavy drains per second of charging (its release is free).</summary>
        public float HeavyChargeDrain => Balance.D.player.heavyChargeDrain * CostFactor;
        /// <summary>Stamina the heavy needs to start: enough for the minimum charge, or an uncharged heavy's whole cost.</summary>
        public float HeavyStartCost => ChargesHeavy ? HeavyChargeDrain * Balance.D.player.heavyChargeMin : HeavyCostOf(Style ?? AttackStyles.Default) * CostFactor;
        bool HeavyAffordable => FreeStamina || Stamina >= HeavyStartCost;
        /// <summary>The heavy button charges (held) — the style has a charged heavy and no motion trial replaces it.</summary>
        bool ChargesHeavy => (Style ?? AttackStyles.Default).chargedHeavy != null && HeavyMotionTrial == null;

        /// <summary>Rolls a critical hit: true with <see cref="PlayerStats.critChance"/>; <paramref name="mult"/> is the damage factor.</summary>
        // Stagger (guard damage) per attack and the combat numbers below come from the balance sheet (Balance.cs,
        // Resources/Balance/combat_balance.json). Only the default style (Royal Ensemble) is on the sheet; the other lab
        // styles keep their own listed numbers.
        static float StaggerHeavyAt(float charge) => Mathf.Lerp(Balance.D.player.heavyPosture, Balance.D.player.heavyPostureMax, Mathf.Clamp01(charge));
        static float StaggerLightEarly => Balance.D.player.lightPosture[0];
        static float StaggerCounterSwing => Balance.D.counter.throwSwingPosture;
        static float StaggerCounterThrow => Balance.D.counter.throwLandingPosture;
        static float ThrowLandingDamage => Balance.D.counter.throwLandingDamage;
        static float SwingHitDamage => Balance.D.counter.throwSwingDamage;
        float atkStagger;   // per hit window of the current attack (per piece, for an attack that strikes each piece once)
        float atkBalanceDamage = 1f;   // sheet damage of the current attack / the damage its windows list
        int comboResume = -1;   // light hit a dodge interrupted: the next light attack within the keep time continues after it
        float comboResumeUntil;

        static bool IsOnSheet(AttackStyle s) => ReferenceEquals(s, AttackStyles.Default);

        static float LightCostOf(AttackStyle s, int hit)
        {
            if (!IsOnSheet(s)) return s.lights[Mathf.Clamp(hit, 0, s.lights.Length - 1)].cost * LightCostScale;
            var cost = Balance.D.player.lightCost;
            return cost[Mathf.Clamp(hit, 0, cost.Length - 1)];
        }

        float HeavyCostOf(AttackStyle s) => (HeavyMotionTrial ?? s.heavy).cost;

        /// <summary>Posture damage of combo hit <paramref name="i"/> of <paramref name="count"/>: the sheet's list by hit, else first / second-last / last.</summary>
        static float ComboStagger(int i, int count)
        {
            var p = Balance.D.player.lightPosture;
            if (count == p.Length) return p[Mathf.Clamp(i, 0, p.Length - 1)];
            return i >= count - 1 ? p[p.Length - 1] : i == count - 2 && count >= 3 ? p[p.Length - 2] : p[0];
        }

        /// <summary>
        /// Scale that makes the current attack's windows add up to the sheet's damage (1 for styles off the sheet, and for
        /// the charged heavy, whose windows already list the sheet's damage for its charge).
        /// </summary>
        float BalancedDamageScale(AttackStyle style, bool heavy)
        {
            // An effect's own chain (ComboOverride) lists its own damage.
            if (!IsOnSheet(style) || atkIsGapCloser || atk.oncePerTarget || (!heavy && Lights(style) != style.lights)) return 1f;
            var d = Balance.D.player.lightDamage;
            float target = heavy ? Balance.D.player.heavyDamage : d[Mathf.Clamp(comboIndex, 0, d.Length - 1)];
            float listed = 0f;
            foreach (var h in atk.hits) listed += h.damage;
            return listed > 0f ? target / listed : 1f;
        }

        /// <summary>Critical hits stagger twice as much; attack power above 100% adds a little (+15% per +100%).</summary>
        float StaggerScale(bool crit) => (1f + 0.15f * Mathf.Max(0f, EffectiveStats.attackPower - 1f)) * EffectiveStats.staggerPower * (crit ? 2f : 1f);

        /// <summary>A crit roll ahead of the blow (the Royal Throw rolls at release, the damage lands later).</summary>
        bool RollCrit() => Random.value < EffectiveStats.critChance;

        /// <summary>The thrown piece crashes down: the throw's landing damage (crit rolled at release).</summary>
        void ThrowLanded(EnemyBase piece, Vector3 from, bool crit)
        {
            if (piece == null || piece.IsDead) return;
            Vector3 dir = piece.FlatPos - new Vector3(from.x, 0f, from.z);
            var h = RentHit(piece, ThrowLandingDamage, DamageKind.Direct, "throw", dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward);
            h.source = from;
            h.presetCrit = crit;
            Deliver(h);
            ReturnHit(h);
        }

        /// <summary>Regains health (life steal, healing on a capture), up to the maximum.</summary>
        public void Restore(float hp)
        {
            if (IsDead || hp <= 0f) return;
            Health = Mathf.Min(MaxHealth, Health + hp);
        }

        /// <summary>Items picked this run, in order.</summary>
        public readonly List<Item> Items = new List<Item>();

        /// <summary>Holds the item effect <paramref name="effectId"/>.</summary>
        public bool Has(string effectId) => Hub.Has(effectId);

        // ---------------------------------------------------------------- effective stats

        /// <summary>
        /// Rebuilds <see cref="EffectiveStats"/> (base stats + every effect's ModifyStats + the 무쌍 combo bonus; crit
        /// damage never below 120%) and applies the model scale. With no effects and no combo bonus the base stats are used.
        /// </summary>
        void RefreshStats()
        {
            float combo = ComboBonus;
            if (Hub.Count == 0 && combo <= 0f) effective = null;
            else
            {
                stats.CopyTo(effectiveBuffer);
                Hub.ModifyStats(effectiveBuffer);
                Hub.ModifyStatsLate(effectiveBuffer);
                // 무쌍 combo tiers: more power, speed and experience on top of everything else, and a share of that as
                // attack range and movement speed.
                effectiveBuffer.attackPower *= 1f + combo;
                effectiveBuffer.attackSpeed *= 1f + combo;
                effectiveBuffer.xpGain *= 1f + combo;
                effectiveBuffer.attackRange *= 1f + combo * ComboReachShare;
                effectiveBuffer.moveSpeed *= 1f + combo * ComboMoveShare;
                effectiveBuffer.critDamage = Mathf.Max(1.2f, effectiveBuffer.critDamage);
                effective = effectiveBuffer;
            }
            // The applied attack speed and range (diminishing above 100%).
            AttackSpeed = PlayerStats.Diminished(EffectiveStats.attackSpeed);
            AttackRange = PlayerStats.Diminished(EffectiveStats.attackRange);
            // The root keeps its own scale; the model scale multiplies it (only touched once an effect changes it).
            float scale = Mathf.Max(0.1f, EffectiveStats.modelScale);
            if (!Mathf.Approximately(appliedModelScale, scale))
            {
                transform.localScale *= scale / appliedModelScale;
                appliedModelScale = scale;
                Radius = BodyRadius * scale;
            }
            // An effect that changes the maximum health keeps the current health within it.
            if (!Mathf.Approximately(MaxHealth, EffectiveStats.maxHealth) && !IsDead && MaxHealth > 0f && Hub.Count > 0)
            {
                MaxHealth = EffectiveStats.maxHealth;
                Health = Mathf.Min(Health, MaxHealth);
            }
        }

        const float BodyRadius = 0.45f;
        float appliedModelScale = 1f;
        /// <summary>The King's model scale (an effect sets it through <see cref="PlayerStats.modelScale"/>).</summary>
        public float ModelScale => EffectiveStats.modelScale;
        /// <summary>Charged heavy multipliers from effects: charge seconds, direct damage, rush length.</summary>
        public float HeavyChargeTimeMult => EffectiveStats.heavyChargeTimeMult;
        public float HeavyDamageMult => EffectiveStats.heavyDamageMult;
        public float HeavyDashLengthMult => EffectiveStats.heavyDashMult;
        /// <summary>How far the charged rush goes × its listed distance: the item multiplier, and in the 무쌍 mode the attack range (§1.2).</summary>
        public float RushLengthMult => HeavyDashLengthMult * (Game != null && Game.IsEndless ? AttackRange : 1f);

        /// <summary>The 3rd light hit (cyclone) is the chain's finisher: wider, harder, no 4th hit (검무 keystone sets it).</summary>
        public bool TempestFinisher { get; set; }
        /// <summary>Pieces the current attack has hit so far.</summary>
        public int SwingHits => atkSwingHits;
        /// <summary>
        /// The current attack's damage before stats (its windows summed; an attack striking each piece once: its biggest
        /// window); 0 when not attacking.
        /// </summary>
        public float CurrentAttackBaseDamage
        {
            get
            {
                if (state != State.Attack || atk == null) return 0f;
                float t = 0f;
                foreach (var w in atk.hits) t = atk.oncePerTarget ? Mathf.Max(t, WindowBaseDamage(w)) : t + WindowBaseDamage(w);
                return t;
            }
        }
        /// <summary>The current attack's own reach factor (the 검무 cyclone ×2), 1 when not attacking.</summary>
        public float CurrentAttackRangeMul => state == State.Attack ? atkRangeMul : 1f;

        Color slashTint;
        int slashTintPriority, slashTintFrame = -1;
        /// <summary>
        /// Tints the King's authored attack slashes this frame (the highest priority wins; equal priority: the later call).
        /// Only lasts for the frame it is called in: call it every frame from an effect's Tick or a MonoBehaviour running
        /// before the King (e.g. [DefaultExecutionOrder(-50)]).
        /// </summary>
        public void TintSlashes(Color color, int priority)
        {
            if (slashTintFrame == Time.frameCount && priority < slashTintPriority) return;
            slashTint = color;
            slashTintPriority = priority;
            slashTintFrame = Time.frameCount;
        }
        Color? SlashTint => slashTintFrame == Time.frameCount ? slashTint : (Color?)null;
        /// <summary>
        /// The default attack look's accent (accent-coloured slashes, the strike's spark ring and trail, the rush's marks and
        /// iai cuts): <see cref="Vfx.Accent"/>, in the 무쌍 mode washed toward the combo rank colour
        /// (<see cref="ComboAura.RankTinted"/>) while no item recolours the swing — no <see cref="SlashTint"/>, and a heavy
        /// core's own rush (<see cref="HeavyOverride"/>) keeps the plain accent.
        /// </summary>
        Color SwingAccent => SlashTint.HasValue || (atk != null && atk.heavy && HeavyOverride != null)
            ? Vfx.Accent : ComboAura.RankTinted(this, Vfx.Accent);

        // ---------------------------------------------------------------- extension points for item effects

        /// <summary>Replaces the light chain (e.g. Over Drive's six-hit chain): returns the chain to use, or null for the style's own.</summary>
        public System.Func<AttackDef[]> ComboOverride { get; set; }
        /// <summary>
        /// The light button taken over by an item (null: the melee chain). While set, light presses never queue a melee
        /// attack (a press while <see cref="CounterReady"/> still counters); the override gets the button's press / hold /
        /// release instead (see <see cref="ILightAttackOverride"/>). Reset on a new run.
        /// </summary>
        public ILightAttackOverride LightOverride { get; set; }
        bool lightOverrideHeld;   // the override saw the button go down and has not had its release yet
        bool orbitHeavyHeld;
        bool lightSwallowed;      // this press went to the counter: the override ignores it until the button comes up
        /// <summary>A light chain hit started: 1-based step and the chain's length.</summary>
        public event System.Action<int, int> OnComboStep;

        /// <summary>
        /// Consecutive hits. Normal mode: back to 0 after <see cref="ComboTimeout"/> seconds without one, or when the King
        /// takes damage. 무쌍: drains fast once idle that long, and a blow halves it (see <see cref="BreakCombo"/>).
        /// </summary>
        public int ComboCounter { get; private set; }
        public const float ComboTimeout = 2.5f;
        // 무쌍 combo drain once idle past ComboTimeout, hits per second: base + share × current combo
        // (≈ 2.5 s from 5,000 to nothing, ≈ 1 s from 50) [제안 - 개발 기본값].
        const float ComboDrainBase = 30f, ComboDrainShare = 2.5f;
        // 무쌍: a blow halves the combo; from ComboHitFloorFrom on it drops to ComboHitFloor [제안 - 개발 기본값].
        const int ComboHitFloorFrom = 5000, ComboHitFloor = 2500;
        /// <summary>무쌍: combo hits a heavy blow that takes its piece counts for.</summary>
        const int HeavyKillCombo = 2;
        float lastComboHitAt, comboDrain;
        /// <summary>Seconds since the last hit that counted for the combo.</summary>
        public float SinceComboHit => Time.time - lastComboHitAt;

        /// <summary>
        /// A blow taken: the normal mode breaks the combo; 무쌍 halves it, and from <see cref="ComboHitFloorFrom"/> on it
        /// drops to <see cref="ComboHitFloor"/>.
        /// </summary>
        void BreakCombo()
        {
            if (Game == null || !Game.IsEndless) { ComboCounter = 0; return; }
            ComboCounter = ComboCounter >= ComboHitFloorFrom ? ComboHitFloor : ComboCounter / 2;
        }
        ComboAura comboAura;

        /// <summary>
        /// 무쌍 combo tiers (development defaults): the hit count each tier starts at, and its bonus — attack power, attack
        /// speed and experience gain all ×(1 + bonus); attack range ×(1 + bonus × <see cref="ComboReachShare"/>) and
        /// movement speed ×(1 + bonus × <see cref="ComboMoveShare"/>). The steps grow with the tier so long combos pay more.
        /// </summary>
        // The first rank comes at 50 hits (not 20) [제안 - 개발 기본값].
        public static readonly int[] ComboTierAt = { 50, 100, 200, 350, 500, 1000, 2000, 3500, 5000 };
        public static readonly float[] ComboTierBonus = { 0.02f, 0.04f, 0.06f, 0.09f, 0.12f, 0.16f, 0.21f, 0.27f, 0.35f };
        /// <summary>Shares of the combo bonus given as attack range and movement speed (SSS: +17.5% each) [제안 - 개발 기본값].</summary>
        public const float ComboReachShare = 0.5f, ComboMoveShare = 0.5f;
        /// <summary>Combo tier: 0 below the first threshold, then 1…<see cref="ComboTierAt"/>.Length.</summary>
        public static int ComboTier(int combo)
        {
            int t = 0;
            while (t < ComboTierAt.Length && combo >= ComboTierAt[t]) t++;
            return t;
        }
        /// <summary>The combo's attack power / attack speed / experience bonus in use now (0.04 = +4%); 0 outside the 무쌍 mode.</summary>
        public float ComboBonus
        {
            get
            {
                if (Game == null || !Game.IsEndless) return 0f;
                int t = ComboTier(ComboCounter);
                return t > 0 ? ComboTierBonus[t - 1] : 0f;
            }
        }

        float attackLockUntil;
        /// <summary>No light or heavy attack can start for <paramref name="seconds"/> (game time).</summary>
        public void LockAttacks(float seconds) => attackLockUntil = Mathf.Max(attackLockUntil, Time.time + seconds);
        public bool AttacksLocked => Time.time < attackLockUntil;

        /// <summary>The light chain in use (an effect's override, or the style's own).</summary>
        AttackDef[] Lights(AttackStyle style)
        {
            var over = ComboOverride?.Invoke();
            return over != null && over.Length > 0 ? over : style.lights;
        }

        /// <summary>The King is free to start something (idle, or attacking — the new action cancels it).</summary>
        public bool CanStartAction => !IsDead && Game != null && Game.State == GameManager.GameState.Playing && !Game.Paused &&
                                      (state == State.Normal || state == State.Attack);

        // External actions (E skills): the King runs an effect's own motion for a while.
        float externalDuration;
        bool externalLockMove, externalLockAttack;
        System.Action<float> externalTick;
        System.Action externalEnd;
        public bool InExternalAction => state == State.External;

        /// <summary>
        /// Starts an effect-driven action (E skills) for <paramref name="duration"/> seconds: <paramref name="tick"/> gets the
        /// seconds elapsed every frame (pose the body with <see cref="SetPose"/>, move <c>transform</c> yourself when
        /// <paramref name="lockMove"/>). Without lockMove the King walks and a roll cancels it; without lockAttack a light
        /// or heavy press cancels it. <paramref name="onEnd"/> runs however it ends (time up, cancelled, hit, death).
        /// </summary>
        public void BeginExternalAction(float duration, bool lockMove, bool lockAttack, System.Action<float> tick, System.Action onEnd = null)
        {
            if (state == State.External) EndExternalAction();
            buffer = Buffered.None;
            externalDuration = duration;
            externalLockMove = lockMove;
            externalLockAttack = lockAttack;
            externalTick = tick;
            externalEnd = onEnd;
            ApplyPose(default);
            Enter(State.External);
        }

        /// <summary>Ends the running external action now (back to idle).</summary>
        public void EndExternalAction()
        {
            if (state != State.External) return;
            ApplyPose(default);
            Enter(State.Normal);
        }

        /// <summary>Poses the King's body (for external actions).</summary>
        public void SetPose(BodyPose pose) => ApplyPose(pose);

        void FinishExternal()
        {
            var end = externalEnd;
            externalTick = null;
            externalEnd = null;
            end?.Invoke();
        }

        void UpdateExternal(float dt)
        {
            externalTick?.Invoke(stateTime);
            if (state != State.External) return;   // the tick ended it
            if (!externalLockMove)
            {
                if (buffer == Buffered.Dodge && DodgeCharges > 0) { EndExternalAction(); TryAct(); return; }
                Vector3 dir = InputDirection();
                transform.position += dir * (MoveSpeed * EffectiveStats.moveSpeed * dt);
                if (LockTarget != null) FaceTowards(LockTarget.FlatPos - FlatPos, 720f);
                else if (dir.sqrMagnitude > 0.01f) FaceTowards(dir, 720f);
            }
            if (!externalLockAttack && (buffer == Buffered.Light || buffer == Buffered.Heavy)) { EndExternalAction(); TryAct(); return; }
            if (stateTime >= externalDuration) EndExternalAction();
        }

        // ---------------------------------------------------------------- damage pipeline

        readonly Stack<HitContext> hitPool = new Stack<HitContext>();

        HitContext RentHit(EnemyBase e, float baseDamage, DamageKind kind, string sourceId, Vector3 dir)
        {
            var h = hitPool.Count > 0 ? hitPool.Pop() : new HitContext();
            h.Reset();
            h.target = e;
            h.baseDamage = baseDamage;
            h.kind = kind;
            h.sourceId = sourceId;
            h.direction = dir;
            h.position = e != null ? e.transform.position : FlatPos;
            h.source = transform.position;
            return h;
        }

        void ReturnHit(HitContext h)
        {
            h.target = null;
            hitPool.Push(h);
        }

        /// <summary>
        /// Every blow of the King goes through here: effects' ModifyOutgoing, the damage formula (Direct / Copy: base ×
        /// attack power × (1 + damage); Derived: base × (1 + damage); × the heavy multiplier on heavy direct blows), the crit
        /// roll, AfterCrit, the blow itself, the damage number, the combo counter, then OnHit / OnKill.
        /// </summary>
        bool Deliver(HitContext h)
        {
            var e = h.target;
            if (e == null || e.IsDead) return false;
            if (h.fixedDamage)
            {
                // A fixed blow bypasses outgoing stats, effects and the crit roll.
                h.isCrit = false;
                h.critMultiplier = 1f;
                h.finalDamage = h.baseDamage;
            }
            else
            {
                var s = EffectiveStats;
                Hub.ModifyOutgoing(h);
                float mult = (h.kind == DamageKind.Derived ? 1f : s.attackPower) * (1f + s.damage) * h.multiplier;
                if (h.isHeavy && h.kind == DamageKind.Direct) mult *= s.heavyDamageMult;
                h.critChance = s.critChance + h.critChanceBonus;
                h.isCrit = h.presetCrit ?? (h.allowCrit && Random.value < h.critChance);
                h.critMultiplier = h.isCrit ? s.critDamage + h.critDamageBonus : 1f;
                Hub.AfterCrit(h);
                h.finalDamage = h.baseDamage * mult * h.critMultiplier;
            }
            if (h.finalDamage <= 0f) return false;
            float stagger = h.stagger * StaggerScale(h.isCrit);
            bool priorityPosture = h.kind == DamageKind.Direct &&
                (h.isHeavy || h.sourceId == "counter" || h.sourceId == "swing" || h.sourceId == "throw");
            if (!e.TakeHit(h.finalDamage, stagger, h.source, h.breaker, priorityPosture)) return false;
            h.landed = true;
            h.killed = e.IsDead;
            Game.ReportDamage(e, h.finalDamage, h.isCrit ? 1 + h.extraCrits : 0, h.kind, h.quiet);
            if (!h.quiet)
            {
                // 무쌍: a heavy blow that takes the piece counts twice for the combo [제안 - 개발 기본값].
                ComboCounter += h.isHeavy && h.killed && Game != null && Game.IsEndless ? HeavyKillCombo : 1;
                lastComboHitAt = Time.time;
            }
            h.comboStep = ComboCounter;
            Hub.OnHit(h);
            if (h.killed) Hub.OnKill(e, h);
            return true;
        }


        /// <summary>
        /// Fixed damage: exactly <paramref name="damage"/> (no attack power / damage / multiplier, no ModifyOutgoing, never a
        /// crit), Derived, counts as a combo hit and runs OnHit / OnKill. Returns the damage dealt (0: it didn't connect).
        /// </summary>
        public float DealFixed(EnemyBase e, float damage, string sourceId, Vector3 dir)
        {
            var h = RentHit(e, damage, DamageKind.Derived, sourceId, dir);
            h.fixedDamage = true;
            if (e != null && dir.sqrMagnitude > 0.0001f) h.source = e.transform.position - dir.normalized;
            float dealt = Deliver(h) ? h.finalDamage : 0f;
            ReturnHit(h);
            return dealt;
        }

        /// <summary>
        /// Damage from an item effect (or anything outside the King's own attacks), through the full pipeline (effects,
        /// crit, popup, OnHit / OnKill). No hit effects are drawn: the caller shows its own. Returns the damage dealt (0: it
        /// didn't connect).
        /// </summary>
        /// <param name="stagger">Poise damage before scaling (0: none).</param>
        /// <param name="quiet">No popup sound and not counted as a combo hit (ticking damage).</param>
        /// <param name="isHeavy">Marks a direct projectile volley as one heavy blow for core and heavy-item hooks.</param>
        public float DealDamage(EnemyBase e, float baseDamage, DamageKind kind, string sourceId, Vector3 dir, bool allowCrit = true,
            float stagger = 0f, bool breaker = false, bool quiet = false, bool isHeavy = false)
        {
            var h = RentHit(e, baseDamage, kind, sourceId, dir);
            h.allowCrit = allowCrit;
            h.stagger = stagger;
            h.breaker = breaker;
            h.quiet = quiet;
            h.isHeavy = isHeavy;
            if (e != null && dir.sqrMagnitude > 0.0001f) h.source = e.transform.position - dir.normalized;
            float dealt = Deliver(h) ? h.finalDamage : 0f;
            ReturnHit(h);
            return dealt;
        }

        /// <summary>Hooks for item effects: per frame (stats, effects, combo counter timeout, health regeneration).</summary>
        void UpdateItemEffects(float dt)
        {
            SuperArmor = false;   // effects raise it again in their Tick while it applies
            if (Hub.Count > 0) Hub.Tick(dt);
            if (heldBlows.Count > 0) UpdateHeldBlows();
            // Charging a heavy (or a 공전 탄환 volley) holds the combo's idle timer where it is: it neither runs out nor drains.
            bool comboHeld = ComboCounter > 0 && (IsCharging || (LightOverride is OrbitBullets volley && volley.IsCharging));
            if (comboHeld) lastComboHitAt += Time.deltaTime;
            if (!comboHeld && ComboCounter > 0 && Time.time - lastComboHitAt > ComboTimeout)
            {
                if (Game == null || !Game.IsEndless) ComboCounter = 0;
                else
                {
                    // 무쌍: an idle combo drains fast instead of vanishing at once (a hit stops the drain).
                    comboDrain += (ComboDrainBase + ComboDrainShare * ComboCounter) * dt;
                    int lose = Mathf.FloorToInt(comboDrain);
                    if (lose > 0) { comboDrain -= lose; ComboCounter = Mathf.Max(0, ComboCounter - lose); }
                }
            }
            else comboDrain = 0f;
            (comboAura ??= new ComboAura(this)).Tick();   // the combo rank's look (무쌍 only)
            // Health regeneration, paused for a few seconds after a blow.
            float regen = EffectiveStats.healthRegen;
            if (regen > 0f && Time.time - lastHurtAt >= RegenPauseAfterHit) Restore(regen * dt);
        }

        /// <summary>Seconds health regeneration waits after the King is hurt.</summary>
        public const float RegenPauseAfterHit = 3f;
        float lastHurtAt = float.NegativeInfinity;

        /// <summary>
        /// Super armor this frame: blows still hurt but never shove or stagger the King (his action goes on). Cleared every
        /// frame before the effects tick — an effect sets it in <see cref="ItemEffect.Tick"/> while it applies (e.g.
        /// <c>P.SuperArmor = P.IsCharging;</c>); lower the damage in <see cref="ItemEffect.OnTakeHit"/>.
        /// </summary>
        public bool SuperArmor { get; set; }

        // Attack / heavy hook data (reused: valid during the hook only).
        readonly AttackInfo attackInfo = new AttackInfo();
        readonly HeavyInfo heavyInfo = new HeavyInfo();
        bool attackHooked, heavyHooked;
        int atkSwingHits;   // pieces the current attack has hit

        void EndAttackHooks()
        {
            if (!attackHooked) return;
            attackHooked = false;
            Hub.OnAttackEnd(attackInfo);
            if (!heavyHooked) return;
            heavyHooked = false;
            Hub.OnHeavyEnd(heavyInfo);
        }

        /// <summary>
        /// A counter's blow outside the attack windows, through the pipeline (Direct): from <paramref name="source"/>, with
        /// the given base damage and stagger. False when it didn't connect.
        /// </summary>
        bool Blow(EnemyBase e, float baseDamage, string sourceId, Vector3 source, float stagger, bool breaker = false)
        {
            Vector3 dir = e.FlatPos - new Vector3(source.x, 0f, source.z);
            var h = RentHit(e, baseDamage, DamageKind.Direct, sourceId, dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward);
            h.source = source;
            h.stagger = stagger;
            h.breaker = breaker;
            h.swingHits = atkSwingHits;
            bool landed = Deliver(h);
            ReturnHit(h);
            return landed;
        }

        // ---------------------------------------------------------------- cyclone finisher (검무)

        // TempestFinisher: the 3rd light hit (the cyclone) becomes the finisher: range +100%, damage ×2.5, at twice its stamina; no 4th hit.
        const int WhirlHit = 2;
        const float WhirlRange = 2f, WhirlDamage = 2.5f, WhirlCost = 2f;
        // The Tempest cyclone is drawn out: a slow wind-up, then the spin a little slower than usual.
        const float WhirlWindupTempo = 0.4f, WhirlSpinTempo = 0.8f;
        float WhirlTempo => stateTime < atk.FirstHit ? WhirlWindupTempo : WhirlSpinTempo;
        bool atkWhirl;
        float atkRangeMul = 1f, atkDamageMul = 1f;   // the current attack's reach and damage factors

        /// <summary>Light hits in the combo before it starts over (an effect's chain override; the Tempest ends it at the cyclone).</summary>
        int ComboLength(AttackStyle style)
        {
            var lights = Lights(style);
            if (lights != style.lights) return lights.Length;
            return TempestFinisher && style.lights.Length > WhirlHit + 1 ? WhirlHit + 1 : style.lights.Length;
        }

        /// <summary>
        /// A layered storm; endless mode compresses its visual reach and opacity independently of the hit area.
        /// Normal mode retains the authored presentation.
        /// </summary>
        void WhirlFx(HitWindow w, float reach)
        {
            float r = w.range * reach;
            Vector3 c = FlatPos;
            Quaternion face = transform.rotation;
            Vfx.Slash(SlashFxKind.AoeA, c + Vector3.up * 0.9f, face, 1.05f * reach);
            Vfx.Slash(SlashFxKind.AoeA, c + Vector3.up * 1.3f, face * Quaternion.Euler(0f, 90f, 0f), 0.9f * reach, null, true);
            float spin = Random.value * 360f;
            for (int k = 0; k < 3; k++)
            {
                Quaternion rot = Quaternion.Euler(0f, spin + k * 120f, 0f);
                Vfx.Slash(k % 2 == 0 ? SlashFxKind.SlashB : SlashFxKind.SlashA, c + rot * Vector3.forward * (r * 0.45f) + Vector3.up * 0.9f,
                    rot, 1.4f * reach, null, k % 2 == 1);
            }
            Vfx.Dust(c, r);
            if (!RangeFx.Softened) Effects.Shockwave(c, r, Vfx.Accent, 0.35f);
            Game.Rig.Shake(0.45f);
        }

        /// <summary>
        /// The cyclone's second window: three more big slashes low over the board between the first ones, left lying
        /// on the squares as blade marks.
        /// </summary>
        void WhirlGroundFx(HitWindow w, float reach)
        {
            float r = w.range * reach;
            Vector3 c = FlatPos;
            float spin = transform.eulerAngles.y + 60f;
            for (int k = 0; k < 3; k++)
            {
                Quaternion rot = Quaternion.Euler(0f, spin + k * 120f, 0f);
                Vfx.Slash(k % 2 == 0 ? SlashFxKind.SlashA : SlashFxKind.SlashB, c + rot * Vector3.forward * (r * 0.5f) + Vector3.up * 0.25f,
                    rot, 1.4f * reach, null, k % 2 == 0);
            }
        }
        /// <summary>
        /// An item, kept for good: its stat gains apply right away (more health heals, a new flask or roll is ready, more
        /// stamina fills up; a drawback that lowers the maximum health cuts the health down with it) and its effect starts.
        /// A new E skill replaces the held one.
        /// </summary>
        public void ApplyItem(Item item)
        {
            if (item.kind == ItemKind.ESkill)
                for (int i = Items.Count - 1; i >= 0; i--)
                {
                    if (Items[i].kind != ItemKind.ESkill) continue;
                    if (Items[i].effectId != null) Hub.Remove(Items[i].effectId);
                    Items.RemoveAt(i);
                }
            int flasksBefore = MaxFlasks, dodgesBefore = MaxDodges;
            float staminaBefore = MaxStamina;
            Upgrades.Apply(Stats, item);
            Items.Add(item);
            if (item.effectId != null && !Hub.Has(item.effectId)) Hub.Add(item.effectId);
            RefreshStats();
            float hpGain = EffectiveStats.maxHealth - MaxHealth;
            MaxHealth = EffectiveStats.maxHealth;
            Health = hpGain > 0f ? Mathf.Min(MaxHealth, Health + hpGain) : Mathf.Min(MaxHealth, Health);
            Flasks = Mathf.Min(MaxFlasks, Flasks + Mathf.Max(0, MaxFlasks - flasksBefore));
            DodgeCharges = Mathf.Min(MaxDodges, DodgeCharges + Mathf.Max(0, MaxDodges - dodgesBefore));
            Stamina = MaxStamina > staminaBefore ? MaxStamina : Mathf.Min(Stamina, MaxStamina);
            // Potions handed over by the item (회복약 획득), up to what the belt holds.
            foreach (var fx in item.effects)
                if (fx.kind == UpgradeKind.Flask && fx.amount > 0f) Flasks = Mathf.Min(MaxFlasks, Flasks + Mathf.RoundToInt(fx.amount));
        }
        /// <summary>무쌍 level-up: health back to full and stamina full (the maximum health doesn't grow).</summary>
        public void OnLevelUp()
        {
            Restore(MaxHealth);
            Stamina = MaxStamina;
        }

        /// <summary>
        /// Between waves: one flask back and full stamina. No health back as such — but with every flask slot already
        /// full, the flask that would have come back is drunk at once (its heal amount restored).
        /// </summary>
        public void Rest()
        {
            if (Flasks >= MaxFlasks && Health < MaxHealth)
            {
                Restore(HealAmount);
                Effects.Sparks(transform.position + Vector3.up, HealGreen, 18, 3f);
                Sfx.Play("PL_Heal", FlatPos);
            }
            Flasks = Mathf.Min(MaxFlasks, Flasks + 1);
            Stamina = MaxStamina;
            LockTarget = null;
            Flash(new Color(1f, 0.8f, 0.3f) * 1.5f, 0.4f);
        }

        /// <summary>Between rounds: warp back to the starting square (with a little sparkle at both ends).</summary>
        public void ReturnToStart(Vector3 pos, float yaw)
        {
            var gold = new Color(1f, 0.85f, 0.45f);
            Sfx.Play("PL_ReturnToStart", transform.position);
            Effects.Sparks(transform.position + Vector3.up, gold, 14, 3f);
            transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), Quaternion.Euler(0f, yaw, 0f));
            if (!IsDead) Enter(State.Normal);
            ApplyPose(default);
            crownTrail.emitting = baseTrail.emitting = false;
            crownTrail.Clear();
            baseTrail.Clear();
            LockTarget = null;
            // Set down on e1 like a piece: the same ripple the black pieces make, in white.
            Effects.Wave(FlatPos, 2.4f, Color.white);
            Effects.Sparks(transform.position + Vector3.up, gold, 14, 3f);
        }

        /// <summary>Lab: start over from <paramref name="s"/> (items forgotten), full health, stamina, flasks and rolls.</summary>
        public void ResetStatsForLab(PlayerStats s)
        {
            Stats = s;
            InitActor(s.maxHealth);
            Stamina = MaxStamina;
            Flasks = MaxFlasks;
            DodgeCharges = MaxDodges;
            effectGuard = 0f;
        }

        /// <summary>Full health and every flask back (the normal mode's next round; lab refills).</summary>
        public void RestoreHealthAndFlasks()
        {
            Health = MaxHealth;
            Flasks = MaxFlasks;
        }

        /// <summary>Queue an action as if the button had been pressed (used by the Attack Lab automation).</summary>
        /// <param name="held">Re-queued by a held button (no "denied" feedback sound for those).</param>
        public void Press(Buffered action, bool held = false)
        {
            // The heavy without stamina for its minimum charge is refused outright: not queued to start once stamina comes
            // back, and a held button doesn't start it either until it is pressed again.
            if (action == Buffered.Heavy && !HeavyAffordable)
            {
                if (!held) Sfx.Play("ATK_NoStamina");
                heavyRefused = true;
                return;
            }
            if (!held)
            {
                // Denied presses get their own feedback sound.
                if (action == Buffered.Light && !FreeStamina && Stamina < 1f && !CounterReady) Sfx.Play("ATK_NoStamina");
                if (action == Buffered.Dodge && DodgeCharges <= 0) Sfx.Play("PL_Dodge_Empty");
                if (action == Buffered.Heal && Flasks <= 0) Sfx.Play("PL_Heal_Empty");
            }
            buffer = action;
            bufferTimer = BufferWindow;
        }

        /// <summary>A heavy press was refused for stamina: the held button stays ignored until it comes up.</summary>
        bool heavyRefused;

        void ApplyPose(BodyPose p) => p.Apply(body, CenterHeight, BaseRadius);

        void Update()
        {
            float dt = Time.deltaTime;
            // The perfect dodge's guard runs on the King's own clock (slow motion doesn't stretch it).
            if (perfectGuard > 0f) perfectGuard -= Game != null ? Game.PlayerDeltaTime : dt;
            if (effectGuard > 0f) effectGuard -= Game != null ? Game.PlayerDeltaTime : dt;
            if (dodgeGuard > 0f) dodgeGuard -= dt;
            if (state == State.Dead)
            {
                stateTime += dt;
                UpdateDeath();
                CancelLightOverride();
                CancelOrbitHeavy();
                return;
            }
            if (Game == null) return;
            // After a round is cleared the King finishes whatever he was doing (input ignored) instead of freezing.
            bool roundOver = Game.State == GameManager.GameState.WaveClear;
            if (Game.State != GameManager.GameState.Playing && !roundOver)
            {
                // Whatever started (or resumes) play — a click on the title, a menu button — is not an attack.
                attackHeldOver = true;
                CancelLightOverride();
                CancelOrbitHeavy();
                return;
            }
            InputEnabled = !roundOver;

            dt = DeltaTime;
            RefreshStats();
            if (!UsesStamina) Stamina = MaxStamina;   // the 무쌍 mode has no stamina: always full, never spent
            if (InputEnabled) ReadInput(dt);
            else { buffer = Buffered.None; LockTarget = null; CancelLightOverride(); CancelOrbitHeavy(); }
            // Attack speed plays ordinary attacks and the rush's wind-up/cut/recovery faster. The rush lane
            // uses movement speed instead, so attack speed cannot change its velocity or previewed distance.
            float atkDt = state == State.Attack ? dt * AttackSpeed * (atkWhirl ? WhirlTempo : 1f) : dt;
            if (state == State.Attack && atk.pierce)
            {
                float previous = stateTime;
                stateTime = AdvanceRushTime(dt);
                atkDt = stateTime - previous;
            }
            else stateTime += atkDt;
            UpdateStamina(dt);
            UpdateDodgeCharges(dt);
            UpdateLockTarget();
            if (!roundOver)
            {
                UpdateItemEffects(dt);
            }
            if (justTarget != null && !Game.SlowMoActive) justTarget = null;
            UpdateWarnings();

            switch (state)
            {
                case State.Normal: UpdateNormal(dt); break;
                case State.Attack: UpdateAttack(atkDt); break;
                case State.Charge: UpdateCharge(dt); break;
                case State.Dodge: UpdateDodge(dt); break;
                case State.Heal: UpdateHeal(dt); break;
                case State.Stagger: UpdateStagger(dt); break;
                case State.Counter: UpdateCounter(dt); break;
                case State.External: UpdateExternal(dt); break;
            }

            if (state != State.Normal) IsSprinting = false;
            if (state != State.Attack && state != State.Counter) crownTrail.emitting = baseTrail.emitting = false;
            ClampToBoard();
        }

        // ---------------------------------------------------------------- input

        /// <summary>An attack button was down when play started: ignored until released (see <see cref="ReadInput"/>).</summary>
        bool attackHeldOver = true;

        void ReadInput(float dt)
        {
            // An attack button still down from before play started (or resumed from the pause menu) is ignored until it is let go.
            if (Game.Paused) attackHeldOver = true;
            if (attackHeldOver)
                attackHeldOver = GameInput.LightAttack || GameInput.HeavyAttack || GameInput.LightHeld || GameInput.HeavyHeld;
            var orbit = LightOverride as OrbitBullets;
            var lightOver = LightOverride;
            if (lightOver != null) UpdateLightOverride(lightOver, dt);
            else lightOverrideHeld = lightSwallowed = false;
            if (orbit != null) UpdateOrbitHeavy(orbit, dt);
            else orbitHeavyHeld = false;
            if (!attackHeldOver)
            {
                if (GameInput.LightAttack && lightOver == null) Press(Buffered.Light);
                if (GameInput.HeavyAttack && orbit == null) Press(Buffered.Heavy);
            }
            if (GameInput.Dodge) Press(Buffered.Dodge);
            if (GameInput.Heal && UsesFlasks) Press(Buffered.Heal);
            // E skill slot: the held skill reads its button (it checks whether it can start).
            var skill = ESkill;
            if (skill != null)
            {
                if (GameInput.ESkillPressed) skill.OnPressed();
                if (GameInput.ESkillHeld) skill.OnHeld(dt);
                if (GameInput.ESkillReleased) skill.OnReleased();
            }
            // Holding an attack button keeps re-queuing it, so the combo continues at each cancel point.
            if (!GameInput.HeavyHeld) heavyRefused = false;
            if (buffer == Buffered.None && !attackHeldOver)
            {
                if (GameInput.LightHeld && lightOver == null) Press(Buffered.Light, true);
                else if (GameInput.HeavyHeld && orbit == null && !heavyRefused) Press(Buffered.Heavy, true);
            }
            if (GameInput.LockOn) ToggleLock();

            bufferTimer -= dt;
            if (bufferTimer <= 0f) buffer = Buffered.None;
        }

        void UpdateOrbitHeavy(OrbitBullets orbit, float dt)
        {
            bool live = !Game.Paused && !attackHeldOver && InputEnabled;
            if (!live || !GameInput.HeavyHeld)
            {
                if (!orbitHeavyHeld) return;
                orbitHeavyHeld = false;
                orbit.OnHeavyReleased(!live);
                return;
            }
            if (!orbitHeavyHeld)
            {
                orbitHeavyHeld = true;
                orbit.OnHeavyPressed();
            }
            orbit.OnHeavyHeld(dt);
        }

        void CancelOrbitHeavy()
        {
            orbitHeavyHeld = false;
            (LightOverride as OrbitBullets)?.OnHeavyReleased(true);
        }

        /// <summary>
        /// The light button for <see cref="LightOverride"/>: press / hold / release follow <see cref="GameInput.LightHeld"/>.
        /// A press while a counter is ready goes to the counter instead (ignored by the override until let go). Paused or
        /// held over from before play, a held button is released as cancelled.
        /// </summary>
        void UpdateLightOverride(ILightAttackOverride over, float dt)
        {
            bool live = !Game.Paused && !attackHeldOver;
            if (!live || !GameInput.LightHeld)
            {
                lightSwallowed = false;
                if (!lightOverrideHeld) return;
                lightOverrideHeld = false;
                over.OnLightReleased(!live);
                return;
            }
            if (lightOverrideHeld) { over.OnLightHeld(dt); return; }
            if (lightSwallowed) return;
            if (CounterReady)
            {
                lightSwallowed = true;
                Press(Buffered.Light);
                return;
            }
            lightOverrideHeld = true;
            over.OnLightPressed();
            over.OnLightHeld(dt);
        }

        /// <summary>Input stopped (death, menus, round over): a held override button is released as cancelled.</summary>
        void CancelLightOverride()
        {
            lightSwallowed = false;
            if (!lightOverrideHeld) return;
            lightOverrideHeld = false;
            LightOverride?.OnLightReleased(true);
        }

        bool TryAct()
        {
            switch (buffer)
            {
                case Buffered.Light:
                    if (CounterReady) { StartCounter(); return true; }
                    // The light button belongs to an item (only its counter press reaches here): no melee swing.
                    if (AttacksLocked || LightOverride != null) { buffer = Buffered.None; return false; }
                    if (!FreeStamina && Stamina < 1f) return false;
                    StartAttack(false);
                    return true;
                case Buffered.Heavy:
                    if (LightOverride is OrbitBullets || AttacksLocked)
                    {
                        buffer = Buffered.None;
                        return false;
                    }
                    // The heavy needs stamina up front: enough for the minimum charge (charged heavy) or its whole cost.
                    // Short of it the press is dropped, never kept to start once stamina comes back.
                    if (!HeavyAffordable) { buffer = Buffered.None; return false; }
                    if (ChargesHeavy) StartCharge();
                    else StartAttack(true);
                    return true;
                case Buffered.Dodge:
                    if (DodgeCharges <= 0) return false;
                    StartDodge();
                    return true;
                case Buffered.Heal:
                    if (Flasks <= 0 || !UsesFlasks) { buffer = Buffered.None; return false; }
                    StartHeal();
                    return true;
            }
            return false;
        }

        void Consume(float cost)
        {
            buffer = Buffered.None;
            if (!FreeStamina) Stamina = Mathf.Max(0f, Stamina - cost);
            staminaDelay = StaminaDelay;
        }

        /// <summary>Edge-triggered sounds: lock-on changes, low health, low stamina.</summary>
        void UpdateWarnings()
        {
            if (LockTarget != prevLock)
            {
                Sfx.Play(LockTarget == null ? "UI_LockOff" : prevLock == null ? "UI_LockOn" : "UI_LockSwitch");
                prevLock = LockTarget;
            }
            bool lowHp = Health < MaxHealth * 0.3f;
            if (lowHp && !lowHpWarned) Sfx.Play("PL_LowHP_Loop");
            else if (!lowHp && lowHpWarned) Sfx.Stop("PL_LowHP_Loop");
            lowHpWarned = lowHp;
            bool lowSt = UsesStamina && Stamina < MaxStamina * 0.25f;
            if (lowSt && !lowStaminaWarned) Sfx.Play("UI_StaminaLow");
            lowStaminaWarned = lowSt;
        }

        void UpdateDodgeCharges(float dt)
        {
            if (DodgeCharges >= MaxDodges) { dodgeRecharge = 0f; return; }
            dodgeRecharge += dt;
            if (dodgeRecharge >= DodgeRechargeTime)
            {
                DodgeCharges++;
                dodgeRecharge = 0f;
                Sfx.Play("PL_Dodge_Recharge");
            }
        }

        void UpdateStamina(float dt)
        {
            if (state == State.Attack || state == State.Dodge || state == State.Charge) return;
            if (staminaDelay > 0f) { staminaDelay -= dt; return; }
            float rate = (state == State.Heal ? StaminaRegen * 0.5f : StaminaRegen) * EffectiveStats.staminaRegen;
            Stamina = Mathf.Min(MaxStamina, Stamina + rate * dt);
        }

        Vector3 InputDirection()
        {
            if (!InputEnabled) return Vector3.zero;
            if (DebugMove.sqrMagnitude > 0.0001f) return DebugMove;
            Vector2 mi = GameInput.Move;
            var rig = Game.Rig;
            return rig.FlatRight * mi.x + rig.FlatForward * mi.y;
        }

        // ---------------------------------------------------------------- lock-on

        /// <summary>Lock onto a specific piece (used by the Attack Lab automation).</summary>
        public void LockOn(EnemyBase target) => LockTarget = target;

        void ToggleLock()
        {
            if (LockTarget != null) { LockTarget = null; return; }
            LockTarget = FindLockTarget(true);
        }

        void UpdateLockTarget()
        {
            if (LockTarget == null) return;
            if (LockTarget.IsDead || (LockTarget.FlatPos - FlatPos).magnitude > LockRange * 1.3f)
                LockTarget = FindLockTarget(false);
        }

        EnemyBase FindLockTarget(bool preferView)
        {
            EnemyBase best = null;
            float bestScore = float.MaxValue;
            Vector3 camFwd = Game.Rig.FlatForward;
            foreach (var e in Game.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - FlatPos;
                float d = to.magnitude;
                if (d > LockRange) continue;
                float score = d + (preferView ? Vector3.Angle(camFwd, to) * 0.08f : 0f);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        // ---------------------------------------------------------------- states

        void Enter(State s)
        {
            if (state == State.Heal && s != State.Heal)
            {
                Vfx.Release(healFx);
                healFx = null;
            }
            if (state == State.Charge && s != State.Charge) EndChargeFx();
            if (s == State.Dodge || s == State.Stagger || s == State.Dead || s == State.External)
                (LightOverride as OrbitBullets)?.CancelCharge();
            // Out of a roll that took a blow on its i-frames: the short guard.
            if (state == State.Dodge && s != State.Dodge && rollTookBlow) dodgeGuard = DodgeSuccessGuard;
            if (s == State.Dodge) rollTookBlow = false;
            if (s == State.Stagger || s == State.Counter || s == State.Dead) comboResume = -1;
            if (state == State.Attack && s != State.Attack) EndAttackHooks();
            if (state == State.Counter && s != State.Counter) StopSwingSfx();
            bool endExternal = state == State.External && s != State.External;
            state = s;
            stateTime = 0f;
            if (endExternal) FinishExternal();
        }

        /// <summary>The Royal Throw's swing loop ends (the release, or the counter cut short).</summary>
        void StopSwingSfx()
        {
            if (!swingSfx) return;
            swingSfx = false;
            Sfx.Stop("THR_Swing_Loop");
        }

        void UpdateNormal(float dt)
        {
            if (TryAct()) return;

            Vector3 dir = InputDirection();
            float m = dir.magnitude;
            // Sprint: hold Shift / L3 while moving. Drains stamina; stops when it runs out.
            IsSprinting = (GameInput.SprintHeld || DebugSprint) && m > 0.3f && Stamina > 0f && (!sprintExhausted || Stamina > SprintRecoverAt);
            if (IsSprinting)
            {
                sprintExhausted = false;
                if (!FreeStamina) Stamina = Mathf.Max(0f, Stamina - SprintDrain * dt);
                staminaDelay = StaminaDelay * 0.5f;
                if (Stamina <= 0f) sprintExhausted = true;
            }

            float speed = (IsSprinting ? SprintSpeed : LockTarget != null ? LockedMoveSpeed : MoveSpeed) * EffectiveStats.moveSpeed;
            transform.position += dir * (speed * dt);

            // Sprinting breaks the lock-on facing, like souls games.
            // With 공전 탄환 the King keeps facing his aim (the camera's forward, or the locked piece) and strafes.
            if (LightOverride is OrbitBullets orbitAim && !IsSprinting) FaceTowards(orbitAim.AimDirection(), 900f);
            else if (LockTarget != null && !IsSprinting) FaceTowards(LockTarget.FlatPos - FlatPos, 900f);
            else if (dir.sqrMagnitude > 0.01f) FaceTowards(dir, IsSprinting ? 900f : 720f);

            // Chess-piece hop while walking, leaning into the movement (bigger, faster hops when sprinting).
            float run = IsSprinting ? 1f : 0f;
            sprintBlend = Mathf.Lerp(sprintBlend, run, 1f - Mathf.Exp(-8f * dt));
            prevMove = Mathf.Lerp(prevMove, m, 1f - Mathf.Exp(-10f * dt));
            bobPhase += dt * Mathf.Lerp(10f, 15f, sprintBlend) * m;
            // A footstep each time the hop touches down; a whoosh when a sprint starts.
            int step = Mathf.FloorToInt(bobPhase / Mathf.PI);
            if (m > 0.05f && step != lastStep)
            {
                Sfx.Play(IsSprinting ? "PL_Step_Sprint" : "PL_Step", FlatPos);
                // Sprinting: every footstep kicks up a puff of dust behind the King.
                if (IsSprinting) Vfx.StepDust(FlatPos, -dir);
            }
            lastStep = step;
            if (IsSprinting && !prevSprint) Sfx.Play("PL_Sprint_Start", FlatPos);
            prevSprint = IsSprinting;
            float hop = m > 0.05f ? Mathf.Abs(Mathf.Sin(bobPhase)) * Mathf.Lerp(0.12f, 0.22f, sprintBlend) : 0f;
            float heading = 0f;
            if (m > 0.05f) heading = Vector3.SignedAngle(transform.forward, dir, Vector3.up);
            ApplyPose(BodyPose.P(tilt: Mathf.Lerp(7f, 18f, sprintBlend) * prevMove, heading: heading, lift: hop));
            // Walking: a few grains of dust at the feet (sprinting adds the footstep puffs above).
            if (m > 0.05f && Random.value < 0.25f)
                Effects.Sparks(FlatPos + Vector3.up * 0.05f, new Color(0.6f, 0.55f, 0.5f), 1, 2f);
        }

        /// <param name="charged">The charged heavy built for its release (already aimed while charging).</param>
        void StartAttack(bool heavy, AttackDef charged = null)
        {
            var style = Style ?? AttackStyles.Default;
            bool chain = state == State.Attack && !atk.heavy && !heavy;
            // After a dodge (still rolling, or within the keep time after it) the interrupted combo carries on.
            bool resume = !chain && !heavy && comboResume >= 0 && Balance.D.player.comboKeepSeconds > 0f && Time.time <= comboResumeUntil;
            // The attack this one cuts short (a chained light hit) has ended.
            if (state == State.Attack) EndAttackHooks();
            bool aimed = charged != null;   // the charged heavy was aimed while charging
            EnemyBase gapTarget = null;
            atkIsGapCloser = false;
            if (heavy)
            {
                atk = charged ?? HeavyMotionTrial ?? style.heavy;
                rushTintStep = charged != null ? chargeStep : 0;
            }
            else if (!chain && !resume && style.gapCloser != null && TryFindGapTarget(style, out gapTarget, out float gap))
            {
                // Mid range: dash in first; the combo continues with hit 1 (index -1 + 1 = 0).
                comboIndex = -1;
                atk = style.gapCloser(gap + GapOvershoot);
                atkIsGapCloser = true;
            }
            else
            {
                comboIndex = chain ? (comboIndex + 1) % ComboLength(style) : resume ? (comboResume + 1) % ComboLength(style) : 0;
                atk = Lights(style)[comboIndex];
            }
            comboResume = -1;
            // Stagger this attack deals, spread over its hit windows (an attack striking each piece once deals it whole).
            // A charged heavy's grows a little with the charge (its damage grows far more).
            float charge = !heavy || charged == null ? 0f : ChargeLevel;
            float stagger = heavy ? StaggerHeavyAt(charge) : atkIsGapCloser ? StaggerLightEarly : ComboStagger(comboIndex, ComboLength(style));
            atkStagger = atk.oncePerTarget ? stagger : stagger / Mathf.Max(1, atk.hits.Length);
            atkBalanceDamage = BalancedDamageScale(style, heavy);
            atkWhirl = !heavy && !atkIsGapCloser && comboIndex == WhirlHit && TempestFinisher && style.lights.Length > WhirlHit;
            atkRangeMul = atkWhirl ? WhirlRange : 1f;
            atkDamageMul = atkWhirl ? WhirlDamage : 1f;
            // The charged heavy paid while charging: its release is free.
            Consume(heavy ? (charged != null ? 0f : HeavyCostOf(style) * CostFactor)
                          : (atkIsGapCloser ? atk.cost * LightCostScale : LightCostOf(style, comboIndex)) * CostFactor * (atkWhirl ? WhirlCost : 1f));
            atkUsesSlashFx = FxLibrary.Instance != null &&
                (System.Array.Exists(atk.hits, h => h.fx != SlashFxKind.None) ||
                 (atk.heavy && atk.cues != null && System.Array.Exists(atk.cues, c => c.kind != SlashFxKind.None)));
            hitStopUsed = false;
            ownStops = 0;
            rushMarked.Clear();

            if (hitSets.Length < atk.hits.Length)
            {
                hitSets = new HashSet<EnemyBase>[atk.hits.Length];
                windowStarted = new bool[atk.hits.Length];
                sparksEmitted = new int[atk.hits.Length];
            }
            for (int i = 0; i < hitSets.Length; i++)
            {
                hitSets[i] ??= new HashSet<EnemyBase>();
                hitSets[i].Clear();
                windowStarted[i] = false;
                sparksEmitted[i] = 0;
            }
            Enter(State.Attack);
            Sfx.Play(atk.sfx, FlatPos);
            if (!aimed)
            {
                Vector3 dir = InputDirection();
                // Facing: the gap-closer's target, then the lock-on target, then the player's own input direction. Only with
                // no input does auto-aim pick the direction that hits the most nearby pieces (far away it does nothing).
                bool steering = dir.sqrMagnitude > 0.01f;
                if (gapTarget != null) dir = gapTarget.FlatPos - FlatPos;
                else if (LockTarget != null) dir = LockTarget.FlatPos - FlatPos;
                else if (!steering && TryFindAssistDirection(transform.forward, out var best)) dir = best;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z));
            }
            if (atk.pierce) RushLaunchFx();
            BeginAttackHooks(style, heavy, charge, charged != null);
        }

        /// <summary>Item hooks for a starting attack: OnAttackStart, OnComboStep (light chain hits), OnHeavyRelease.</summary>
        void BeginAttackHooks(AttackStyle style, bool heavy, float charge, bool charged)
        {
            atkSwingHits = 0;
            attackInfo.def = atk;
            attackInfo.heavy = heavy;
            attackInfo.gapCloser = atkIsGapCloser;
            attackInfo.comboIndex = heavy || atkIsGapCloser ? -1 : comboIndex;
            attackInfo.comboLength = ComboLength(style);
            attackInfo.charge = charge;
            attackInfo.direction = transform.forward;
            attackInfo.hitsLanded = attackInfo.kills = 0;
            attackHooked = true;
            if (heavy)
            {
                heavyInfo.charge = charge;
                heavyInfo.chargeSeconds = charged ? chargeTime : 0f;
                heavyInfo.full = charged && chargeTime >= ChargeMax;
                heavyInfo.followUp = heavyFollowUp;
                heavyFollowUp = false;
                heavyInfo.from = FlatPos;
                heavyInfo.direction = transform.forward;
                heavyInfo.hitsLanded = heavyInfo.kills = 0;
                heavyHooked = true;
            }
            if (Hub.Count > 0) Hub.OnAttackStart(attackInfo);
            if (!heavy && !atkIsGapCloser)
            {
                OnComboStep?.Invoke(comboIndex + 1, attackInfo.comboLength);
                if (Hub.Count > 0) Hub.OnComboStep(comboIndex + 1, attackInfo.comboLength);
            }
            if (heavy && Hub.Count > 0) Hub.OnHeavyRelease(heavyInfo);
        }

        // ---------------------------------------------------------------- charged heavy (Royal Rush Cut)
        // Hold to charge (stamina drains, the King plants and aims), release to rush. Released before the minimum charge,
        // it fires as soon as the minimum is reached; running out of stamina fires what is charged (or fizzles below the
        // minimum). A ground preview shows the dash lane and the X cut at its end as the charge grows.

        /// <summary>Lab automation: holds the heavy button down while set (charging continues).</summary>
        public bool DebugHeavyHeld { get; set; }
        public bool IsCharging => state == State.Charge;
        /// <summary>Rolling, or rushing through pieces: the King's body doesn't collide with them.</summary>
        public bool PassesThroughPieces => state == State.Dodge || (state == State.Attack && atk.pierce && stateTime <= atk.LastHit);

        float chargeTime;
        bool chargeLetGo;   // the button came up: fire as soon as the minimum charge is reached
        int chargeStep;     // feedback steps reached: 1 minimum, 2 half, 3 full
        float chargeSparkTimer;
        RushPreviewFx rushPreview;
        /// <summary>Pieces the rush passed through, struck all at once when its cut lands.</summary>
        readonly List<EnemyBase> rushMarked = new List<EnemyBase>();
        int ownStops;   // bit per hit window that already had its own hit-stop
        /// <summary>Advance the authored rush clock at attack speed outside the lane, movement speed inside it.
        /// Splitting frames at the move boundaries preserves the full dash distance even when either stat is high.</summary>
        float AdvanceRushTime(float dt)
        {
            var move = atk.moves[0]; // The piercing rush has one authored lane, shared with its mark window.
            float t = stateTime, attackRate = AttackSpeed;
            if (t < move.start)
            {
                float untilStart = (move.start - t) / attackRate;
                if (dt <= untilStart) return t + dt * attackRate;
                t = move.start;
                dt -= untilStart;
            }
            if (t < move.end)
            {
                float untilEnd = (move.end - t) / EffectiveStats.moveSpeed;
                if (dt <= untilEnd) return t + dt * EffectiveStats.moveSpeed;
                t = move.end;
                dt -= untilEnd;
            }
            return t + dt * attackRate;
        }

        static float ChargeMin => Mathf.Max(0f, Balance.D.player.heavyChargeMin);
        static float ChargeMax => Mathf.Max(ChargeMin + 0.01f, Balance.D.player.heavyChargeMax);
        /// <summary>무쌍: the heavy charges ×attackSpeed^this faster [제안 - 개발 기본값] (+100% speed ≈ 1.6× faster).</summary>
        const float MusouChargeSpeedWeight = 0.7f;
        /// <summary>The heavy's charge level: 0 at the minimum charge, 1 full.</summary>
        public float ChargeLevel => Mathf.Clamp01((chargeTime - ChargeMin) / (ChargeMax - ChargeMin));
        /// <summary>Charge feedback step reached: 0 below the minimum, 1 minimum, 2 half, 3 full.</summary>
        public int ChargeStep => chargeStep;
        /// <summary>Charge held so far, in charge-time units (base seconds; items scale how fast it fills).</summary>
        public float ChargeSeconds => chargeTime;

        /// <summary>While charging: the charge is full at once (its feedback fires next frame).</summary>
        public void CompleteCharge()
        {
            if (state == State.Charge) chargeTime = ChargeMax;
        }

        /// <summary>
        /// Fires the charged rush at once at <paramref name="charge"/> (0–1) without charging (a follow-up rush). False when
        /// the King can't act, the heavy is locked, or the style has no charged heavy. Its HeavyInfo has followUp set.
        /// </summary>
        /// <param name="toward">Board direction to rush along; zero aims like a charge (the camera, or the locked piece).</param>
        public bool StartHeavyRush(float charge, Vector3 toward = default)
        {
            if (!CanStartAction || AttacksLocked || !ChargesHeavy) return false;
            charge = Mathf.Clamp01(charge);
            toward.y = 0f;
            if (toward.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(toward);
            else AimCharge();
            chargeTime = Mathf.Lerp(ChargeMin, ChargeMax, charge);
            chargeStep = charge >= 1f ? 3 : charge >= 0.5f ? 2 : 1;
            heavyFollowUp = true;
            var build = HeavyOverride ?? (Style ?? AttackStyles.Default).chargedHeavy;
            StartAttack(true, build(charge));
            return true;
        }
        bool heavyFollowUp;
        /// <summary>An equipped heavy core's rush motion; null uses the current attack style.</summary>
        public System.Func<float, AttackDef> HeavyOverride { get; set; }

        /// <summary>
        /// Replaces the charge / rush accent colour (body glow, sparks, step flashes, launch burst, rush streaks) by charge
        /// step 0–3 (§5.2 white → gold → red). Null: the usual gold. Reset on a new run.
        /// </summary>
        public System.Func<int, Color> ChargeTint { get; set; }
        Color ChargeAccent(int step) => ChargeTint != null ? ChargeTint(step) : Vfx.Accent;
        int rushTintStep;   // the charge step the current rush was released at

        void StartCharge()
        {
            buffer = Buffered.None;
            staminaDelay = StaminaDelay;
            chargeTime = chargeSparkTimer = 0f;
            chargeLetGo = false;
            chargeStep = 0;
            Enter(State.Charge);
            Sfx.Play("ATK_Stomp_Charge", FlatPos);
            AimCharge();
            if (rushPreview == null) rushPreview = RushPreviewFx.Create();
            UpdateRushPreview();
        }

        /// <summary>
        /// While charging the King faces where the camera looks (the mouse / right stick turn it); the move keys don't turn
        /// him. Locked on, the camera and the aim follow the target.
        /// </summary>
        void AimCharge()
        {
            Vector3 dir = LockTarget != null ? LockTarget.FlatPos - FlatPos : Game.Rig.FlatForward;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(dir);
        }

        void UpdateCharge(float dt)
        {
            // Paused: nothing moves, and the freed cursor would read as the button coming up.
            if (Game.Paused) return;
            // A roll cancels the charge (what it drained stays spent); the held button's re-queued heavy is this charge.
            if (buffer == Buffered.Dodge && TryAct()) return;
            if (buffer == Buffered.Heavy) buffer = Buffered.None;
            if (!InputEnabled)
            {
                ApplyPose(default);
                Enter(State.Normal);
                return;
            }
            if (!GameInput.HeavyHeld && !DebugHeavyHeld) chargeLetGo = true;

            // Planted and aimed by the camera only (see AimCharge).
            AimCharge();

            // Stamina drains until the charge is full. The charge only starts with stamina for the minimum, so the minimum
            // always completes (rounding can't fizzle it); past it, running dry fires what is charged. The charge runs on
            // real seconds; an item's charge-time multiplier speeds it up or slows it down, and in the 무쌍 mode the attack
            // speed shortens it too (the many attack-speed items would otherwise leave the heavy build behind).
            bool dry = false;
            if (chargeTime < ChargeMax)
            {
                float rate = 1f / Mathf.Max(0.05f, HeavyChargeTimeMult);
                if (GameManager.Instance != null && GameManager.Instance.MusouItems)
                    rate *= Mathf.Pow(Mathf.Max(0.1f, AttackSpeed), MusouChargeSpeedWeight);
                float step = Mathf.Min(dt * rate, ChargeMax - chargeTime);
                float cost = HeavyChargeDrain * step;
                if (!FreeStamina)
                {
                    if (cost > Stamina && chargeTime >= ChargeMin)
                    {
                        step *= Stamina / cost;
                        dry = true;
                    }
                    Stamina = Mathf.Max(0f, Stamina - cost);
                }
                chargeTime += step;
                staminaDelay = StaminaDelay;
            }

            int reached = chargeTime >= ChargeMax ? 3 : chargeTime >= (ChargeMin + ChargeMax) * 0.5f ? 2 : chargeTime >= ChargeMin ? 1 : 0;
            if (reached > chargeStep)
            {
                chargeStep = reached;
                ChargeStepFx(reached);
            }
            ChargeBodyFx(dt);
            UpdateRushPreview();

            if (chargeTime >= ChargeMin && (chargeLetGo || dry))
            {
                var build = HeavyOverride ?? (Style ?? AttackStyles.Default).chargedHeavy;
                StartAttack(true, build != null ? build(ChargeLevel) : null);
            }
        }

        /// <summary>Coiling crouch that shivers harder as the charge fills; the King glows brighter, sparks rise at the base.</summary>
        void ChargeBodyFx(float dt)
        {
            // Coils in quickly (the minimum charge is longer than the crouch), then holds it.
            float coil = PoseTrack.Curve(Ease.Out, chargeTime / Mathf.Clamp(ChargeMin, 0.01f, 0.35f));
            BodyPose p = BodyPose.Lerp(default, AttackStyles.RushCrouch, coil);
            float shiver = chargeStep >= 3 ? 1f : chargeStep == 2 ? 0.45f : 0f;
            p.tilt += Random.Range(-2f, 2f) * shiver;
            p.spin = Random.Range(-3f, 3f) * shiver;
            ApplyPose(p);

            float level = chargeStep > 0 ? ChargeLevel : 0f;
            float pulse = chargeStep >= 3 ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 22f) : 1f;
            SetGlow(ChargeAccent(chargeStep) * ((0.08f + 0.5f * coil * (0.3f + level)) * pulse));

            chargeSparkTimer -= dt;
            if (chargeSparkTimer > 0f) return;
            chargeSparkTimer = chargeStep >= 3 ? 0.04f : 0.09f;
            Vector3 around = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * Random.Range(0.35f, 0.8f);
            Effects.Sparks(FlatPos + around + Vector3.up * 0.1f, ChargeAccent(chargeStep), chargeStep >= 3 ? 2 : 1, 2.5f + 2f * level);
        }

        /// <summary>
        /// Feedback as the charge passes the minimum (it can fire), the half and the full charge.
        /// 무쌍: rippling shockwaves instead of the flat disc - one, two, then three rings, each step wider.
        /// </summary>
        void ChargeStepFx(int step)
        {
            Sfx.Play("PL_Dodge_Recharge", FlatPos);
            Flash(ChargeAccent(step) * (1f + 0.4f * step), 0.08f);
            bool ripples = ItemVfx.Enabled;
            if (ripples) StartCoroutine(ChargeRipples(step));
            else Effects.Shockwave(FlatPos, 0.8f + 0.5f * step, ChargeAccent(step), 0.25f);
            if (step < 3) return;
            Sfx.Play("IMP_BoardRipple", FlatPos);
            // Full charge: the white pressure burst (the normal look's white wave); 무쌍 draws it with the pack ring.
            if (ripples) ItemFx.Play("vfx_Shockwave_01", FlatPos, Color.white, FullChargeBoomSize * AttackRange, gap: 0f);
            else Effects.Wave(FlatPos, 2.6f, Color.white, 0.5f);
            Effects.Sparks(transform.position + Vector3.up * 1.4f, ChargeAccent(step), 16, 5f);
            Game.Rig.Kick(0.15f);
        }

        // Charge ripples (무쌍): seconds between rings, ring size at the first step and per further step, growth of each
        // following ring, how far their tint is washed toward white (the dark charge red vanished on the board), and the
        // full charge's white burst. All sizes are × the King's attack range. [제안 - 개발 기본값]
        const float ChargeRippleGap = 0.1f, ChargeRippleSize = 1.1f, ChargeRippleStep = 0.45f, ChargeRippleSpread = 0.3f;
        const float ChargeRippleWhite = 0.45f, FullChargeBoomSize = 2.6f;
        /// <summary>Size of the rush's launch ring (무쌍) at no charge and the extra at full charge, × attack range.</summary>
        const float LaunchRingSize = 0.7f, LaunchRingCharge = 0.4f;

        /// <summary>
        /// As many shockwave rings as the charge step, a tenth of a second apart, each wider than the last; their size
        /// follows the King's attack range.
        /// </summary>
        System.Collections.IEnumerator ChargeRipples(int step)
        {
            Color tint = Color.Lerp(ChargeAccent(step), Color.white, ChargeRippleWhite);
            float size = (ChargeRippleSize + ChargeRippleStep * (step - 1)) * AttackRange;
            for (int i = 0; i < step; i++)
            {
                ItemFx.Play("vfx_Shockwave_01", FlatPos, tint, size * (1f + ChargeRippleSpread * i), gap: 0.03f);
                if (i + 1 < step) yield return new WaitForSeconds(ChargeRippleGap);
            }
        }

        /// <summary>Lane and cut the rush would make if released now (clamped to the board edge, where the King stops).</summary>
        void UpdateRushPreview()
        {
            if (rushPreview == null) return;
            var b = Balance.D.player;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            float reach = AttackRange;
            rushPreview.Show(FlatPos, fwd,
                BoardLimited(FlatPos, fwd, AttackStyles.RushDistance(ChargeLevel) * RushLengthMult),
                BoardLimited(FlatPos, fwd, AttackStyles.RushDistance(1f) * RushLengthMult),
                b.heavyPathWidth * reach, b.heavyRange * reach, b.heavyArc, ChargeMin > 0f ? chargeTime / ChargeMin : 1f, ChargeLevel,
                chargeStep >= 3);
        }

        /// <summary>How far the King gets along <paramref name="dir"/> before the board edge stops him (at most <paramref name="distance"/>).</summary>
        static float BoardLimited(Vector3 from, Vector3 dir, float distance)
        {
            float h = GameManager.PlayableHalf, t = distance;
            if (dir.x > 0.0001f) t = Mathf.Min(t, (h - from.x) / dir.x);
            else if (dir.x < -0.0001f) t = Mathf.Min(t, (-h - from.x) / dir.x);
            if (dir.z > 0.0001f) t = Mathf.Min(t, (h - from.z) / dir.z);
            else if (dir.z < -0.0001f) t = Mathf.Min(t, (-h - from.z) / dir.z);
            return Mathf.Max(0f, t);
        }

        void EndChargeFx()
        {
            if (rushPreview != null) rushPreview.Hide();
            SetGlow(Color.black);
        }

        /// <summary>The rush springs out: a burst at the feet, a flash, and the view widening for the speed.</summary>
        void RushLaunchFx()
        {
            float c = atk.charge;
            Flash(ChargeAccent(rushTintStep) * 1.8f, 0.1f);
            // 무쌍: one shockwave ring at the feet instead of the flat disc.
            if (ItemVfx.Enabled)
                ItemFx.Play("vfx_Shockwave_01", FlatPos, ChargeAccent(rushTintStep),
                    (LaunchRingSize + LaunchRingCharge * c) * AttackRange, gap: 0.03f);
            else Effects.Shockwave(FlatPos, 1.4f + c, ChargeAccent(rushTintStep), 0.3f);
            Vfx.StepDust(FlatPos, -transform.forward);
            Effects.Sparks(FlatPos + Vector3.up * 0.15f, ChargeAccent(rushTintStep), 8 + Mathf.RoundToInt(10f * c), 6f);
            Game.Rig.Surge(0.55f + 0.45f * c);
        }

        /// <summary>How far the rush's wind streaks are washed from the charge colour toward white in the 무쌍 mode.</summary>
        const float RushStreakPale = 0.5f;

        /// <summary>While the rush moves: wind streaks around the path, a cut line on the board, dense afterimages, a wide view.</summary>
        void RushTrailFx(Vector3 from, Vector3 to, float dt)
        {
            Afterimages(dt, 0.02f, HeavyGhost);
            Game.Rig.Surge(0.55f + 0.45f * atk.charge);
            Vector3 step = to - from;
            float moved = step.magnitude;
            if (moved < 0.01f) return;
            Vector3 dir = step / moved;
            Quaternion along = Quaternion.LookRotation(dir);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            // 무쌍: the tier colour washed most of the way to white, so the streaks read as pale red wind, not solid red bars.
            Color accent = ChargeAccent(rushTintStep);
            var streak = ItemVfx.Enabled
                ? MaterialLib.Emissive(Color.Lerp(accent, Color.white, RushStreakPale), 1.6f)
                : MaterialLib.Emissive(accent, 2.5f);
            int streaks = 2 + Mathf.RoundToInt(2f * atk.charge);
            for (int k = 0; k < streaks; k++)
            {
                float off = Random.Range(0.45f, 1.3f) * (Random.value < 0.5f ? -1f : 1f);
                Vector3 at = Vector3.Lerp(from, to, Random.value) + side * off + Vector3.up * Random.Range(0.25f, 2.1f);
                PieceFactory.FxPart(PrimitiveType.Cube, null, at, new Vector3(0.035f, 0.035f, Mathf.Max(0.7f, moved * 2.2f)), streak, along.eulerAngles)
                    .gameObject.AddComponent<FadeSink>().life = 0.16f;
            }
            // The blade's line on the board: a thin ivory scar along the dash that fades a moment later.
            var scar = MaterialLib.Transparent(new Color(0.97f, 0.96f, 0.93f, 0.6f), new Color(0.5f, 0.5f, 0.48f));
            PieceFactory.FxPart(PrimitiveType.Cube, null, (from + to) * 0.5f + Vector3.up * 0.04f, new Vector3(0.14f, 0.01f, moved + 0.05f), scar, along.eulerAngles)
                .gameObject.AddComponent<FadeSink>().life = 0.55f;
        }

        /// <summary>
        /// A piece is in "mid range" when combo hit 1 can't reach anything from here, but one is within the style's
        /// gap-closer range (the lock-on target, or the closest one roughly in the aimed direction).
        /// </summary>
        bool TryFindGapTarget(AttackStyle style, out EnemyBase target, out float gap)
        {
            target = null;
            gap = 0f;
            var first = Lights(style)[0];
            Vector3 input = InputDirection();
            Vector3 preferred = input.sqrMagnitude > 0.01f ? input : transform.forward;
            float best = float.MaxValue;
            foreach (var e in Game.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - FlatPos;
                float d = to.magnitude;
                if (d < 0.01f) return false;
                if (first.WouldHit(FlatPos, to, e.FlatPos, e.Radius, AttackRange, Motion)) return false;  // hit 1 already reaches someone
                // The dash reach shrinks and grows with the attack range, like the hits themselves.
                if (d > style.gapCloserMaxRange * AttackRange + e.Radius) continue;
                // With input, only dash at a piece roughly where the player is pointing.
                float limit = input.sqrMagnitude > 0.01f ? GapInputAngle : GapAngle;
                if (LockTarget != null ? e != LockTarget : Vector3.Angle(preferred, to) > limit) continue;
                if (d < best) { best = d; target = e; }
            }
            if (target == null) return false;
            gap = best - (Radius + target.Radius + GapStopDistance);
            if (gap > 0.5f) return true;
            target = null;
            return false;
        }

        /// <summary>
        /// Picks the facing that makes the current attack hit the most pieces in assist range.
        /// Candidates: toward each nearby piece and between every pair of them; the player's own aim
        /// only breaks ties. Returns false when nothing is close enough to assist.
        /// </summary>
        bool TryFindAssistDirection(Vector3 preferred, out Vector3 best)
        {
            best = Vector3.zero;
            float range = Mathf.Clamp(atk.Reach * AttackRange + 0.6f, AssistMinRange, AssistMaxRange);
            assistNearby.Clear();
            foreach (var e in Game.Enemies)
                if (e != null && !e.IsDead && e.Targetable && (e.FlatPos - FlatPos).magnitude <= range + e.Radius)
                    assistNearby.Add(e);
            if (assistNearby.Count == 0) return false;

            assistCandidates.Clear();
            preferred.y = 0f;
            for (int i = 0; i < assistNearby.Count; i++)
            {
                Vector3 a = (assistNearby[i].FlatPos - FlatPos).normalized;
                assistCandidates.Add(a);
                for (int j = i + 1; j < assistNearby.Count; j++)
                {
                    Vector3 mid = a + (assistNearby[j].FlatPos - FlatPos).normalized;
                    if (mid.sqrMagnitude > 0.01f) assistCandidates.Add(mid.normalized);
                }
            }

            int bestHits = 0;
            float bestScore = float.MinValue;
            foreach (var c in assistCandidates)
            {
                if (c.sqrMagnitude < 0.01f) continue;
                int hits = 0;
                float off = 0f;
                foreach (var e in Game.Enemies)
                    if (e != null && !e.IsDead && e.Targetable && atk.WouldHit(FlatPos, c, e.FlatPos, e.Radius, AttackRange, Motion))
                    {
                        hits++;
                        off += Vector3.Angle(c, e.FlatPos - FlatPos);
                    }
                // Most pieces first; then the facing most centred on the pieces it hits (so a lone piece is faced
                // squarely), with the player's own aim only as a faint tie-break.
                float score = hits * 1000f - (hits > 0 ? off / hits : 0f) - 0.02f * Vector3.Angle(c, preferred);
                if (score > bestScore) { bestScore = score; bestHits = hits; best = c; }
            }

            if (bestHits == 0)
            {
                // Close but out of this attack's reach: still turn to the nearest piece.
                EnemyBase nearest = null;
                float nd = float.MaxValue;
                foreach (var e in assistNearby)
                {
                    float d = (e.FlatPos - FlatPos).magnitude;
                    if (d < nd) { nd = d; nearest = e; }
                }
                best = (nearest.FlatPos - FlatPos).normalized;
            }
            return true;
        }

        /// <summary>A piece right in front of the King stops the attack's forward lunge.</summary>
        bool LungeBlocked()
        {
            foreach (var e in Game.Enemies)
            {
                if (e == null || e.IsDead || e.IgnoresCollision) continue;
                Vector3 to = e.FlatPos - FlatPos;
                if (to.magnitude < Radius + e.Radius + 0.3f && Vector3.Angle(transform.forward, to) < 50f) return true;
            }
            return false;
        }

        /// <summary>
        /// Attack motion multiplier: 1 = the motion as tuned (dynamism 120%). The endless King's dynamism runs 80–140% with
        /// his attack power, speed and range, i.e. ×0.67 … ×1.17 on the lean, hop, squash, lunge and camera kick.
        /// </summary>
        public float Motion => EffectiveStats.Dynamism / 1.2f;

        /// <summary>The pose with its lean, lift and squash scaled (full turns — spins, flips — stay whole).</summary>
        static BodyPose Dynamic(BodyPose p, float k)
        {
            p.tilt *= k;
            p.lift *= k;
            p.squash *= k;
            return p;
        }

        // Afterimages while rolling and during the heavy: cold white for the roll, warm white for the heavy.
        static readonly Color DodgeGhost = new Color(1.1f, 1.2f, 1.45f, 0.55f), HeavyGhost = new Color(1.45f, 1.25f, 0.95f, 0.45f);
        float ghostTimer;

        void Afterimages(float dt, float every, Color color)
        {
            ghostTimer -= dt;
            if (ghostTimer > 0f) return;
            ghostTimer = every;
            AfterimageFx.Snapshot(body, color);
        }

        void UpdateAttack(float dt)
        {
            if (atk.heavy && !atk.pierce) Afterimages(dt, 0.06f, HeavyGhost);
            float t = stateTime, prevT = t - dt;

            // Keep tracking the best direction during the wind-up (enemies move).
            if (t < atk.FirstHit)
            {
                if (LockTarget != null) FaceTowards(LockTarget.FlatPos - FlatPos, 540f);
                // Leaping attacks (meteor, stomp) commit to the facing they started with: no auto-aim turning in the air.
                // Steering with the stick also keeps the facing the player chose.
                else if (!atk.lockFacing && InputDirection().sqrMagnitude <= 0.01f && TryFindAssistDirection(transform.forward, out var best)) FaceTowards(best, 720f);
            }

            // The cross-cut keeps its early emergency dodge, but its landing has a brief committed recovery.
            if (buffer == Buffered.Dodge && atk.CanDodgeCancel(t) && TryAct()) return;

            // Root motion from move segments (stronger / weaker with the motion's dynamism). The gap-closer and the rush
            // cover exact distances; the rush goes through pieces instead of stopping at them.
            float dyn = Motion, reach = AttackRange * atkRangeMul;
            // The heavy rush covers its exact distance (× the rush-length multiplier: items, and the range in the 무쌍 mode).
            float lunge = atk.pierce ? (atk.heavy ? RushLengthMult : 1f) : atkIsGapCloser ? 1f : dyn;
            Vector3 sweptFrom = FlatPos;
            bool blocked = !atk.pierce && LungeBlocked();
            if (!blocked)
            {
                foreach (var m in atk.moves)
                {
                    float a = PoseTrack.Curve(m.ease, (prevT - m.start) / (m.end - m.start));
                    float b = PoseTrack.Curve(m.ease, (t - m.start) / (m.end - m.start));
                    transform.position += transform.forward * (m.distance * lunge * (b - a));
                }
            }
            if (atk.pierce)
            {
                ClampToBoard();
                if (t <= atk.LastHit || (FlatPos - sweptFrom).sqrMagnitude > 0.0001f)
                    RushTrailFx(sweptFrom, FlatPos, DeltaTime);
                else Afterimages(DeltaTime, 0.06f, HeavyGhost);
            }

            BodyPose authoredPose = atk.pose.Eval(t), pose = Dynamic(authoredPose, dyn);
            // A head-first landing needs the same contact angle and squash at every dynamism level.
            if (atk.hits.Length > 0 && atk.hits[0].impactAtHead)
            {
                pose.tilt = authoredPose.tilt;
                pose.squash = authoredPose.squash;
            }
            ApplyPose(pose);

            // Slash visuals grow with the true reach (the attack range), at full opacity, like the hit areas.
            if (atk.cues != null)
                foreach (var cue in atk.cues)
                    if (prevT < cue.time && t >= cue.time)
                    {
                        Sfx.Play(cue.sfx, FlatPos);
                        float vis = cue.maxReach > 0f ? Mathf.Min(reach, cue.maxReach) : reach;
                        Vfx.Slash(cue.kind, transform.position + Vector3.up * cue.height, transform.rotation * Quaternion.Euler(0f, cue.yaw, cue.roll),
                            cue.scale * vis, SlashTint ?? (cue.gold ? SwingAccent : (Color?)null), cue.mirror,
                            cue.lifeScale > 0f ? cue.lifeScale : 1f);
                    }

            bool trail = t >= atk.FirstHit - 0.07f && t <= atk.LastHit + 0.03f;
            // An authored slash replaces the crown trail for this attack.
            crownTrail.emitting = trail && !atkUsesSlashFx;
            baseTrail.emitting = trail && atk.heavy;

            for (int i = 0; i < atk.hits.Length; i++)
            {
                var w = atk.hits[i];
                if (t < w.start || (t > w.end + 0.02f && (!atk.pierce || prevT > w.end))) continue;
                if (!windowStarted[i])
                {
                    windowStarted[i] = true;
                    Vector3 hitCenter = FlatPos + transform.forward * (w.forward * reach);
                    Vector3 impactCenter = w.impactAtHead ? crownTrail.transform.position : hitCenter;
                    impactCenter.y = 0f;
                    float impactRadius = (w.impactRadius > 0f ? w.impactRadius : w.range) * reach;
                    Sfx.Play(w.sfx, impactCenter);
                    if (w.fx != SlashFxKind.None)
                        Vfx.Slash(w.fx, transform.position + Vector3.up * w.fxHeight, transform.rotation * Quaternion.Euler(0f, w.fxYaw, 0f),
                            w.fxScale * reach, SlashTint ?? (w.fxGold ? SwingAccent : (Color?)null), w.fxFlip);
                    // Ground range marker (translucent black/white arc) shows the attack's real reach: the same centre and
                    // radius DoHits uses, sweeping over the window's real duration (attack speed plays it faster).
                    if (w.slash)
                        SlashFx.Spawn(hitCenter, transform.forward, w.range * reach * 0.82f,
                            w.sweepFrom, w.sweepTo, (w.end - w.start) / Mathf.Max(0.1f, AttackSpeed), new Color(1f, 0.82f, 0.45f));
                    if (w.rangeFill) RangeFill(w.range * reach, reach);
                    if (w.kick > 0f) Game.Rig.Kick(w.kick * dyn);
                    if (w.dust) Vfx.Dust(impactCenter, impactRadius);
                    // White sparks (the combo rank's tint in 무쌍) thrown up all around the strike area.
                    if (w.sparkRing > 0)
                    {
                        Color sparkTint = SwingAccent;
                        for (int k = 0; k < w.sparkRing; k++)
                        {
                            Vector3 around = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * (impactRadius * Random.Range(0.2f, 0.95f));
                            Effects.Sparks(impactCenter + around + Vector3.up * 0.2f, sparkTint, 1, 6f);
                        }
                    }
                    if (w.impact)
                    {
                        // The heavy's slam ripples the board and lifts dust, but leaves no cracks.
                        Vfx.GroundImpact(impactCenter, impactRadius, atk.heavy ? 1.4f : 1f, cracks: !atk.heavy);
                        Game.Rig.Shake(w.shake * dyn);
                    }
                    // Cyclone finisher (TempestFinisher): the 3rd hit's first window opens with a storm of NamuFX slashes over the whole reach.
                    if (atkWhirl) { if (i == 0) WhirlFx(w, reach); else WhirlGroundFx(w, reach); }
                    // The rush's iai: everything it passed through is struck the moment its cut lands.
                    if (!w.mark && rushMarked.Count > 0) StrikeMarked(w, i);
                }
                // Marking stops when the window ends (a later window strikes what was marked).
                if (w.mark && t > w.end && prevT > w.end) continue;
                if (w.sparkTrail)
                {
                    // Spread evenly over the window: the same shower at any frame rate or attack speed.
                    float wp = Mathf.Clamp01((t - w.start) / Mathf.Max(0.001f, w.end - w.start));
                    int owed = Mathf.RoundToInt(wp * SparkTrailCount) - sparksEmitted[i];
                    if (owed > 0)
                    {
                        Effects.Sparks(crownTrail.transform.position, SwingAccent, owed, 6f);
                        sparksEmitted[i] += owed;
                    }
                }
                DoHits(w, i, atk.oncePerTarget ? hitSets[0] : hitSets[i], Mathf.Clamp01((t - w.start) / Mathf.Max(0.001f, w.end - w.start)), sweptFrom);
            }

            if (t >= atk.cancelAt && TryAct()) return;
            if (t >= atk.duration)
            {
                ApplyPose(default);
                Enter(State.Normal);
            }
        }

        /// <summary>NamuFX Slash_B laid flat: its arc radius per unit of scale (the whip: range 2.8 at scale 1.7).</summary>
        const float FlatSlashRadiusPerScale = 1.65f;
        /// <summary>Range-filling sweeps a grown attack range adds at most (one per this much range past the cap).</summary>
        const int RangeFillMaxLayers = 3;
        const float RangeFillRangeStep = 0.5f, RangeFillHeight = 0.3f;

        /// <summary>
        /// A grown attack range (무쌍 range items): the window's own slash stays near the King (<see cref="FxCue.maxReach"/>),
        /// and low sweeps laid on the board fill the reach out to its real edge (<paramref name="radius"/>), so the effect
        /// covers the area that is actually struck instead of floating far out as thin arcs. Nothing at the normal range.
        /// </summary>
        void RangeFill(float radius, float reach)
        {
            float cap = AttackStyles.RushXMaxReach;
            if (reach <= cap) return;
            int layers = Mathf.Clamp(Mathf.CeilToInt((reach - cap) / RangeFillRangeStep), 1, RangeFillMaxLayers);
            float inner = radius * (cap / reach), outer = radius * 0.95f;
            Color tint = SlashTint ?? SwingAccent;
            for (int k = 1; k <= layers; k++)
            {
                float r = Mathf.Lerp(inner, outer, k / (float)layers);
                Vfx.Slash(SlashFxKind.SlashB, transform.position + Vector3.up * RangeFillHeight, transform.rotation,
                    r / FlatSlashRadiusPerScale, tint, mirror: (k & 1) == 0, lifeScale: 1.1f);
            }
        }

        /// <param name="sweptFrom">Where the King stood before this frame's root motion (a marking window sweeps the whole way).</param>
        void DoHits(HitWindow w, int index, HashSet<EnemyBase> already, float progress, Vector3 sweptFrom)
        {
            int hitCount = 0;
            // Attack range scales the reach (and how far ahead the hit is centred); the pipeline the damage.
            float range = w.range * AttackRange * atkRangeMul, damage = WindowBaseDamage(w);
            Vector3 center = FlatPos + transform.forward * (w.forward * AttackRange * atkRangeMul);
            scratch.Clear();
            scratch.AddRange(Game.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || already.Contains(e)) continue;
                if (w.mark)
                {
                    // Swept along this frame's path, so a fast dash can't skip over a piece between frames.
                    if (DistanceToSegment(e.FlatPos, sweptFrom, FlatPos) > range + e.Radius) continue;
                    already.Add(e);
                    MarkPiece(e);
                    continue;
                }
                if (!w.Covers(FlatPos, center, transform.forward, e.FlatPos, e.Radius, range, progress)) continue;
                already.Add(e);
                if (Strike(e, w, damage, (e.FlatPos - FlatPos).normalized)) hitCount++;
            }
            Landed(w, index, hitCount, center);
        }

        /// <summary>A window's damage before the King's stats (the pipeline applies attack power, damage and crit).</summary>
        float WindowBaseDamage(HitWindow w) => w.damage * atkDamageMul * atkBalanceDamage;

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float u = len2 > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2) : 0f;
            return (p - (a + ab * u)).magnitude;
        }

        /// <summary>One blow of the current attack on <paramref name="e"/>; false when it didn't connect.</summary>
        /// <param name="baseDamage">The window's damage before stats (<see cref="WindowBaseDamage"/>).</param>
        /// <param name="hitDir">Direction the blow travels through the piece (its burst and flash face it).</param>
        bool Strike(EnemyBase e, HitWindow w, float baseDamage, Vector3 hitDir)
        {
            var h = RentHit(e, baseDamage, DamageKind.Direct, atk.heavy ? "heavy" : atkIsGapCloser ? "gap" : "light", hitDir);
            h.isHeavy = atk.heavy;
            h.attackIndex = atk.heavy ? -1 : atkIsGapCloser ? -2 : comboIndex;
            h.swingHits = atkSwingHits + 1;
            h.stagger = atkStagger;
            h.breaker = atk.heavy;
            bool landed = Deliver(h);
            bool killed = h.killed;
            ReturnHit(h);
            if (!landed) return false;
            atkSwingHits++;
            attackInfo.hitsLanded++;
            if (killed) attackInfo.kills++;
            if (atk.heavy)
            {
                heavyInfo.hitsLanded++;
                if (killed) heavyInfo.kills++;
            }
            // The hit flash/burst sits just inside the struck piece's near side (not out at its radius).
            Vfx.Hit(e.Visual.position + Vector3.up * 1.0f - hitDir * (e.Radius * 0.3f), hitDir, atk.heavy, e.Visual);
            Sfx.Play(e.IsBoss ? "HIT_Boss" : atk.heavy ? "HIT_Heavy" : "HIT_Light", e.transform.position + Vector3.up);
            if (w.launch && !e.UsesTwoStage) e.ForceLaunch(transform.position);   // two-stage: only a break launches
            return true;
        }

        /// <summary>A piece the rush passes through: a white flash and a spit of sparks now, the blow when the cut lands.</summary>
        void MarkPiece(EnemyBase e)
        {
            rushMarked.Add(e);
            Vector3 at = e.Visual.position + Vector3.up * 1.0f;
            e.Flash(new Color(1.8f, 1.8f, 1.7f), 0.07f);
            Effects.Sparks(at, SwingAccent, 6, 6f);
            Vfx.Burst(SlashFxKind.SlashC, at, Quaternion.LookRotation(transform.forward), 0.55f, Vfx.Ivory, "flare");
            Game.Rig.Shake(0.12f);
        }

        /// <summary>The rush's iai: every piece it passed through takes the cut at once, each split by a slash along the dash.</summary>
        void StrikeMarked(HitWindow w, int index)
        {
            float damage = WindowBaseDamage(w);
            int hitCount = 0;
            Color cutTint = SwingAccent;
            foreach (var e in rushMarked)
            {
                if (e == null || e.IsDead) continue;
                Vector3 at = e.Visual.position + Vector3.up * 1.0f;
                Vfx.SlashFollowing(SlashFxKind.SlashD, at, Quaternion.LookRotation(transform.forward) * Quaternion.Euler(0f, 0f, Random.Range(-40f, 40f)),
                    1.3f / 3f, cutTint, e.Visual, Random.value < 0.5f);
                if (Strike(e, w, damage, transform.forward)) hitCount++;
            }
            rushMarked.Clear();
            Landed(w, index, hitCount, FlatPos);
        }

        void Landed(HitWindow w, int index, int hitCount, Vector3 center)
        {
            if (hitCount == 0) return;
            if (hitCount >= 3) Sfx.Play("HIT_Multi", center);
            // One hit-stop per attack (sweeps hit pieces on successive frames and would otherwise stutter); a window with its
            // own hit-stop gets one of its own, once.
            int bit = 1 << Mathf.Min(index, 30);
            if (w.ownHitStop ? (ownStops & bit) == 0 : !hitStopUsed) Game.HitStop(w.hitStop);
            if (w.ownHitStop) ownStops |= bit;
            else hitStopUsed = true;
            if (!w.impact) Game.Rig.Shake(w.shake);
        }

        void StartDodge()
        {
            buffer = Buffered.None;
            DodgeCharges--;
            dodgeRecharge = -DodgeRechargeDelay;
            justThisDodge = false;
            Vector3 dir = AutoDodgeDirection(InputDirection());
            bool backstep = dir.sqrMagnitude <= 0.01f;
            dodgeDir = backstep ? -transform.forward : dir.normalized;
            LastDodgeDirection = dodgeDir;
            Sfx.Play("PL_Dodge", FlatPos);
            if (!backstep) transform.rotation = Quaternion.LookRotation(dodgeDir);
            // A dodge out of a light attack remembers the combo hit; the next light attack can continue it.
            var comboStyle = Style ?? AttackStyles.Default;
            if (state == State.Attack && !atk.heavy && !atkIsGapCloser && comboIndex >= 0)
                comboResume = comboIndex < ComboLength(comboStyle) - 1 ? comboIndex : -1;
            else if (!(state == State.Normal && comboResume >= 0 && Time.time <= comboResumeUntil)) comboResume = -1;
            comboResumeUntil = float.PositiveInfinity;   // the keep time starts when the roll ends
            Enter(State.Dodge);
            if (Hub.Count > 0) Hub.OnDodge();
        }

        /// <summary>
        /// Steers the roll out of the most imminent attack aimed at the King:
        /// across a dash/lunge line (perpendicular to its path), or out of a leap/slam circle.
        /// Free input that already escapes is kept; no input rolls along the escape instead of backstepping.
        /// </summary>
        Vector3 AutoDodgeDirection(Vector3 input)
        {
            bool hasInput = input.sqrMagnitude > 0.01f;
            Vector3 escape = Vector3.zero;
            bool isLine = false;
            float soonest = float.MaxValue;
            foreach (var e in Game.Enemies)
            {
                if (e == null || !e.TryGetThreat(FlatPos, Radius, out var esc, out var line, out var tti)) continue;
                if (tti < soonest) { soonest = tti; escape = esc; isLine = line; }
            }
            if (escape == Vector3.zero) return input;

            if (isLine)
            {
                // Pick the side the player leans toward; otherwise stay on our side, unless that side is the board edge.
                float lean = hasInput ? Vector3.Dot(input.normalized, escape) : 0f;
                if (lean < -0.1f) escape = -escape;
                else if (Mathf.Abs(lean) <= 0.1f && !InsideBoard(FlatPos + escape * 2.5f)) escape = -escape;
                // Input clearly sideways already escapes the line; keep it.
                if (hasInput && Mathf.Abs(Vector3.Dot(input.normalized, escape)) >= 0.7f) return input;
                return escape;
            }

            // Circle: keep input unless it points back into the blast.
            if (hasInput && Vector3.Dot(input.normalized, escape) >= 0.2f) return input;
            return escape;
        }

        static bool InsideBoard(Vector3 p) =>
            Mathf.Abs(p.x) <= GameManager.PlayableHalf && Mathf.Abs(p.z) <= GameManager.PlayableHalf;

        void UpdateDodge(float dt)
        {
            Afterimages(dt, 0.045f, DodgeGhost);
            float p = Mathf.Clamp01(stateTime / DodgeDuration);
            bool backstep = Vector3.Dot(dodgeDir, transform.forward) < -0.5f;
            float speed = Mathf.Lerp(backstep ? 9f : 13f, 2f, p);
            transform.position += dodgeDir * (speed * dt);

            if (backstep) ApplyPose(BodyPose.P(tilt: -15f * Mathf.Sin(p * Mathf.PI)));
            else ApplyPose(BodyPose.P(flip: 360f * PoseTrack.Curve(Ease.Out, p), lift: -0.35f * Mathf.Sin(p * Mathf.PI), squash: -0.1f * Mathf.Sin(p * Mathf.PI)));

            // After a perfect dodge the roll can be cancelled almost immediately into the Royal Throw.
            float cancelAt = CounterReady ? 0.1f : DodgeCancelAt;
            if (stateTime >= cancelAt && (buffer == Buffered.Light || buffer == Buffered.Heavy) && TryAct()) return;
            if (p >= 1f)
            {
                if (!backstep) Sfx.Play("PL_Land", FlatPos);
                ApplyPose(default);
                comboResumeUntil = Time.time + Balance.D.player.comboKeepSeconds;
                Enter(State.Normal);
            }
        }

        void StartHeal()
        {
            buffer = Buffered.None;
            Flasks--;
            Game.ReportFlask();
            healed = false;
            Enter(State.Heal);
            // Tazo FX healing aura while drinking (falls back to the old gold sparks when the pack isn't there).
            healFx = Vfx.Attach(FxLibrary.Instance != null ? FxLibrary.Instance.recoverHold : null, transform, Vector3.up * 0.35f, 0.8f, 1.1f);   // played at 1.1× speed
            SetGlow((healFx != null ? HealGreen : new Color(0.9f, 0.6f, 0.15f)) * 0.6f);
        }

        static readonly Color HealGreen = new Color(0.45f, 1f, 0.35f);

        void UpdateHeal(float dt)
        {
            Vector3 dir = InputDirection();
            transform.position += dir * (MoveSpeed * 0.3f * dt);
            if (LockTarget != null) FaceTowards(LockTarget.FlatPos - FlatPos, 360f);
            ApplyPose(BodyPose.P(tilt: -8f * Mathf.Sin(Mathf.Clamp01(stateTime / HealDuration) * Mathf.PI)));

            if (!healed && stateTime >= HealAt)
            {
                healed = true;
                Health = Mathf.Min(MaxHealth, Health + HealAmount);
                Sfx.Play("PL_Heal", FlatPos);
                if (healFx != null) Flash(HealGreen * 1.6f, 0.25f);
                else
                {
                    Flash(new Color(1f, 0.8f, 0.3f) * 2f, 0.25f);
                    Effects.Sparks(transform.position + Vector3.up * 1.2f, new Color(1f, 0.8f, 0.3f), 14, 3f);
                    Vfx.Slash(SlashFxKind.SlashD, transform.position + Vector3.up * 0.3f, transform.rotation, 0.9f, new Color(1f, 0.8f, 0.4f));
                }
            }
            if (stateTime >= HealDuration)
            {
                SetGlow(Color.black);
                Enter(State.Normal);
            }
        }

        void UpdateStagger(float dt)
        {
            transform.position += knockback * dt;
            knockback = Vector3.Lerp(knockback, Vector3.zero, 1f - Mathf.Exp(-8f * dt));
            float p = Mathf.Clamp01(stateTime / 0.4f);
            // Lean away from the blow (whichever way the King faces), then spring back.
            float heading = Vector3.SignedAngle(transform.forward, hitAway, Vector3.up);
            ApplyPose(BodyPose.P(tilt: 24f * Mathf.Sin(p * Mathf.PI), heading: heading));
            if (stateTime >= 0.4f)
            {
                ApplyPose(default);
                Enter(State.Normal);
            }
        }

        // ---------------------------------------------------------------- perfect dodge

        bool InJustWindowAgainst(EnemyBase attacker) => state == State.Dodge && stateTime <= JustWindowAgainst(attacker);

        /// <summary>A pawn's thrust is quick and comes from all around: its perfect-dodge window is this much wider
        /// [제안 - 개발 기본값].</summary>
        public const float PawnJustWindowScale = 1.5f;
        /// <summary>The perfect-dodge window against <paramref name="attacker"/> (a pawn's is wider).</summary>
        public static float JustWindowAgainst(EnemyBase attacker) =>
            JustWindow * (attacker != null && attacker.Type == PieceType.Pawn ? PawnJustWindowScale : 1f);

        /// <summary>A roll's auto-steer carries the King out of a pawn's thrust before it arrives: a pass this close still
        /// counts as rolled through (a perfect dodge in its window) [제안 - 개발 기본값].</summary>
        public const float PawnNearMissMargin = 1.1f;
        /// <summary>How close a blow that missed must have come to count as a near miss (a perfect dodge in the window).</summary>
        public static float NearMissMarginAgainst(EnemyBase attacker) =>
            attacker != null && attacker.Type == PieceType.Pawn ? PawnNearMissMargin : NearMissMargin;

        /// <summary>
        /// A pawn's blow is held this long before it lands [제안 - 개발 기본값]: a roll pressed inside it still counts as a
        /// perfect dodge (a slightly late press), otherwise the blow lands as usual at its end. 0.07 s so a press up to
        /// ~0.05 s late is caught at any frame rate (the press is read on the next frame).
        /// </summary>
        public const float LateDodgeGrace = 0.07f;
        struct HeldBlow { public EnemyBase attacker; public float damage, poise, at; public bool phantom; }
        readonly List<HeldBlow> heldBlows = new List<HeldBlow>(4);
        bool landingHeldBlow;

        /// <summary>Lands or forgives the pawn blows held by <see cref="LateDodgeGrace"/> (per frame).</summary>
        void UpdateHeldBlows()
        {
            for (int i = heldBlows.Count - 1; i >= 0; i--)
            {
                var b = heldBlows[i];
                if (b.attacker == null || IsDead) { heldBlows.RemoveAt(i); continue; }
                // Rolled (or pressed the roll, which starts this frame) after the blow arrived: forgiven as a perfect dodge.
                bool rolled = state == State.Dodge && stateTime <= Time.time - b.at + 0.0001f;
                bool rolling = state == State.Normal && buffer == Buffered.Dodge && DodgeCharges > 0;
                if (rolled || rolling)
                {
                    heldBlows.RemoveAt(i);
                    TriggerJustDodge(b.attacker, b.phantom);
                    continue;
                }
                if (Time.time - b.at < LateDodgeGrace) continue;
                heldBlows.RemoveAt(i);
                landingHeldBlow = true;
                TakeHitFrom(b.attacker, b.damage, b.poise, b.phantom);
                landingHeldBlow = false;
            }
        }

        /// <summary>
        /// An enemy attack reached the King. Handles perfect dodges before normal damage. <paramref name="phantom"/>: the
        /// blow is a Dark piece's phantom (a perfect dodge of it answers with the ranged counter on that piece).
        /// </summary>
        public bool TakeHitFrom(EnemyBase attacker, float damage, float poiseDamage, bool phantom = false)
        {
            // A gimmick rook's slow push can't be perfect-dodged (the roll's i-frames still avoid it).
            if (InJustWindowAgainst(attacker) && IsInvulnerable && !attacker.IsFormationGimmick)
            {
                TriggerJustDodge(attacker, phantom);
                return false;
            }
            // A pawn's blow on a King who isn't rolling waits a moment for a late roll (see LateDodgeGrace).
            if (!landingHeldBlow && attacker.Type == PieceType.Pawn && state != State.Dodge && !IsInvulnerable && !IsDead)
            {
                heldBlows.Add(new HeldBlow { attacker = attacker, damage = damage, poise = poiseDamage, at = Time.time, phantom = phantom });
                return true;
            }
            // An ordinary roll taking the blow on its i-frames earns the short guard once it ends.
            if (state == State.Dodge && IsInvulnerable && perfectGuard <= 0f) rollTookBlow = true;
            pendingAttacker = attacker;
            // All enemy strikes, including phantoms and bosses, enter here after their outgoing damage multipliers.
            if (MusouEnemyTuning.Enabled)
            {
                damage *= MusouEnemyTuning.DamageMultiplier;
                if (IsCharging || (state == State.Attack && atk != null && atk.heavy) ||
                    (LightOverride is OrbitBullets volley && volley.IsCharging))
                    damage *= MusouEnemyTuning.ChargingDamageMultiplier;
            }
            bool hit = TakeHit(damage, poiseDamage, attacker.transform.position);
            pendingAttacker = null;
            return hit;
        }

        /// <summary>The piece whose blow is being taken (for <see cref="ItemEffect.OnTakeHit"/>; null for blows without one).</summary>
        EnemyBase pendingAttacker;
        /// <summary>The piece whose blow last hurt the King (null: none yet, or a blow without one) — the run log's cause of death.</summary>
        public EnemyBase LastAttacker { get; private set; }

        /// <summary>Lab: a perfect dodge as if <paramref name="attacker"/>'s blow had just been rolled through.</summary>
        public void DebugPerfectDodge(EnemyBase attacker)
        {
            justThisDodge = false;
            TriggerJustDodge(attacker);
        }

        /// <summary>Ends the guard and unspent counter when its owned slow motion ends or is replaced.</summary>
        public void CancelPendingPerfectDodge()
        {
            if (Game == null || !Game.IsEndless) return;
            perfectGuard = 0f;
            justTarget = null;
            justFromPhantom = false;
        }

        /// <summary>An enemy attack (or a phantom of it) narrowly missed the King.</summary>
        public void NotifyNearMiss(EnemyBase attacker, bool phantom = false)
        {
            if (InJustWindowAgainst(attacker)) TriggerJustDodge(attacker, phantom);
        }

        void TriggerJustDodge(EnemyBase attacker, bool phantom = false)
        {
            if (justThisDodge || IsDead) return;
            justThisDodge = true;
            bool keepFirst = Game.IsEndless && Game.PerfectDodgeSlowMoActive;
            if (!keepFirst)
            {
                justTarget = attacker;
                justFromPhantom = phantom;
                justBossBack = -attacker.transform.forward;
                justBossBack.y = 0f;
                if (justBossBack.sqrMagnitude > 0.01f) justBossBack.Normalize();
            }
            JustDodgeCount++;
            // Reward: half the stamina bar back.
            Stamina = Mathf.Min(MaxStamina, Stamina + MaxStamina * 0.5f);
            Sfx.Play("PL_PerfectDodge");
            DodgeCharges = Mathf.Min(MaxDodges, DodgeCharges + 1);
            // Further perfect dodges refund the roll, but never extend the first counter window.
            if (keepFirst) return;
            // Invincible for the whole slow motion: nothing that follows the dodged blow can land in the meantime.
            perfectGuard = SlowDuration;
            if (Game.IsEndless) Game.StartPerfectDodgeSlowMo(SlowScale, SlowDuration);
            else Game.SlowMo(SlowScale, SlowDuration);
            Game.Rig.Kick(0.45f);
            // No burst effects (wind ring, shockwave, sparks): slow motion, the screen tint and a cool flash on the King
            // carry the moment.
            Flash(new Color(0.6f, 1.2f, 2.2f), 0.25f);
        }

        // ---------------------------------------------------------------- royal throw (counter)

        // Bosses cannot be grabbed: a distant perfect dodge sends one wave, a close dodge orbits their attack's opposite side.
        bool lastBossCounterRanged;   // the counter that was started (its wave can land after the counter motion has ended)
        /// <summary>Close counter while the boss's edge is within the sheet's fraction of the King's attack reach, else ranged.</summary>
        bool BossCounterIsRanged(float distance, float bossRadius, float kingRadius)
        {
            var first = (Style ?? AttackStyles.Default).lights[0];
            float reach = (first.hits.Length > 0 ? first.hits[0].range : 2.4f) * AttackRange;
            return distance - bossRadius - kingRadius > reach * Balance.D.counter.closeRangeRatio;
        }
        bool bossCounter, bossRangedCounter, bossWaveReleased, closeStruck, closeEchoDone;
        float closeStartAngle, closeStartDistance, closeRadius;
        Vector3 closeBack, closeCenter, closeEchoPos;
        Quaternion closeEchoRot;
        const float CloseInkScale = 3f, CloseEchoDelay = 0.1f;
        BossCounterMotion rangedCounterMotion;
        BossCloseCounterMotion closeCounterMotion;

        void StartCounter()
        {
            buffer = Buffered.None;
            counterTarget = justTarget;
            justTarget = null;
            bool phantom = justFromPhantom;
            justFromPhantom = false;
            // Royal Throw for a common piece that can be thrown; the close / ranged strike for bosses and the rest. A
            // phantom's perfect dodge always answers with the ranged strike on its piece.
            bossCounter = phantom || !IsThrowTarget(counterTarget);
            if (bossCounter)
            {
                closeStruck = false;
                bossWaveReleased = false;
                LockTarget = counterTarget;
                Vector3 toQ = counterTarget.FlatPos - FlatPos;
                if (toQ.sqrMagnitude < 0.01f) toQ = transform.forward;
                bossRangedCounter = lastBossCounterRanged = phantom || BossCounterIsRanged(toQ.magnitude, counterTarget.Radius, Radius);
                rangedCounterMotion = bossRangedCounter
                    ? AttackStyles.RangedCounters[Mathf.Clamp(BossRangedCounterVariant, 0, AttackStyles.RangedCounters.Length - 1)]
                    : null;
                counterFrom = FlatPos;
                if (!bossRangedCounter)
                {
                    closeCounterMotion = AttackStyles.CloseCounters[Mathf.Clamp(BossCloseCounterVariant, 0, AttackStyles.CloseCounters.Length - 1)];
                    closeBack = justBossBack;
                    if (closeBack.sqrMagnitude < 0.01f)
                    {
                        closeBack = -counterTarget.transform.forward;
                        closeBack.y = 0f;
                        if (closeBack.sqrMagnitude < 0.01f) closeBack = -toQ.normalized;
                        else closeBack.Normalize();
                    }
                    Vector3 fromBoss = counterFrom - counterTarget.FlatPos;
                    if (fromBoss.sqrMagnitude < 0.01f) fromBoss = -closeBack;
                    closeStartAngle = Vector3.SignedAngle(closeBack, fromBoss, Vector3.up);
                    closeRadius = counterTarget.Radius + Radius + 0.14f;
                    closeStartDistance = Mathf.Max(closeRadius, fromBoss.magnitude);
                    closeCenter = counterTarget.FlatPos;
                }
                transform.rotation = Quaternion.LookRotation(toQ);
                Sfx.Play(bossRangedCounter ? "ATK_Stomp_Charge" : "PL_Dodge", FlatPos);
                // The counter gathers: the perfect dodge's blue flash on the King and a blue square under his feet.
                Flash(new Color(0.6f, 1.2f, 2.2f), 0.25f);
                SquareRingFx.Spawn(FlatPos, 1.2f, Vfx.Counter, 0.3f, 45f);
                ghostTimer = 0f;
                Enter(State.Counter);
                return;
            }
            counterTarget.BeginGrab();
            counterReleased = false;
            counterHits.Clear();
            counterHits.Add(counterTarget);
            LockTarget = counterTarget;

            Vector3 to = counterTarget.FlatPos - FlatPos;
            if (to.sqrMagnitude < 0.01f) to = transform.forward;
            counterFrom = FlatPos;
            counterTo = counterTarget.FlatPos - to.normalized * SwingRadius;
            counterAngle0 = Vector3.SignedAngle(Vector3.forward, to, Vector3.up);
            counterSpin = Random.value < 0.5f ? 1f : -1f;
            swingSfx = false;
            inkArcs = 0;
            Sfx.Play("THR_Grab", counterTarget.FlatPos);
            transform.rotation = Quaternion.LookRotation(to);
            Enter(State.Counter);
        }

        /// <summary>Cast one sword wave from the selected body motion; keep the King in place at long range.</summary>
        void UpdateBossRangedCounter()
        {
            if (counterTarget == null || counterTarget.IsDead || !counterTarget.Targetable)
            {
                Game.EndSlowMo();
                LockTarget = counterTarget = null;
                bossCounter = bossRangedCounter = false;
                rangedCounterMotion = null;
                ApplyPose(default);
                Enter(State.Normal);
                return;
            }

            float t = stateTime;
            Vector3 toward = counterTarget.FlatPos - FlatPos;
            if (toward.sqrMagnitude > 0.01f) FaceTowards(toward, 900f);
            ApplyPose(rangedCounterMotion.pose.Eval(t));
            crownTrail.emitting = false;
            if (!bossWaveReleased && t >= rangedCounterMotion.release)
            {
                bossWaveReleased = true;
                Game.EndSlowMo();
                var slash = transform.rotation * Quaternion.Euler(0f, 0f, rangedCounterMotion.slashRoll);
                // The body's own slash in the counter's blue with an ink slash (its own colours) over it; then the flying ink wave.
                Vfx.Slash(rangedCounterMotion.slash, crownTrail.transform.position, slash, 1.7f, Vfx.Counter);
                Vfx.Slash(SlashFxKind.Ink, crownTrail.transform.position, slash, 2.0f);   // ink keeps its own colours
                SwordWaveFx.SpawnBossCounter(this, counterTarget, FlatPos + transform.forward * 0.7f);
                Sfx.Play("THR_Release", FlatPos);
                Game.Rig.Kick(0.65f);
            }
            if (t < rangedCounterMotion.duration) return;
            LockTarget = counterTarget = null;
            bossCounter = bossRangedCounter = false;
            rangedCounterMotion = null;
            ApplyPose(default);
            Enter(State.Normal);
        }

        /// <summary>
        /// A counter's blow on one piece (the dodged one, or another caught in the counter's area). An exposed boss is
        /// broken by it. <paramref name="feedback"/>: the counter impact (<see cref="CounterImpact"/>, once per counter, for the dodged piece).
        /// </summary>
        public void BossCounterStrike(EnemyBase boss, Vector3 at, bool feedback = true)
        {
            if (boss == null || boss.IsDead) return;
            var counter = lastBossCounterRanged ? Balance.D.counter.bossRanged : Balance.D.counter.bossClose;
            // An exposed boss: the counter breaks its posture (a fixed, higher damage); otherwise it chips the posture.
            bool breaks = boss.IsExposed;
            float damage = breaks ? Balance.D.counter.bossVulnerableDamage : counter.damage;
            if (!Blow(boss, damage, "counter", at, counter.posturePercent * boss.PostureMax, breaks)) return;
            Vector3 from = (boss.FlatPos - FlatPos).normalized;
            Vector3 hitPos = boss.Visual.position + Vector3.up * 1.4f - from * (boss.Radius * 0.3f);
            Vfx.Hit(hitPos, from, true, boss.Visual);
            Sfx.Play(boss.IsBoss ? "HIT_Boss" : "HIT_Heavy", boss.transform.position + Vector3.up);
            if (!feedback) return;
            CounterImpact(boss, hitPos, breaks);
        }

        /// <summary>The counter's afterimages: the perfect dodge's cool blue, see-through.</summary>
        static readonly Color CounterGhost = new Color(0.7f, 1.1f, 1.8f, 0.55f);

        /// <summary>
        /// The counter's blow on the dodged piece, in the perfect dodge's blue: a double flare, sparks, a shockwave, a ripple
        /// and a diamond on the board, and (ranged) an ink X where the wave lands. No screen flash or flash on the boss — its
        /// own struck flash shows the hit. A posture break adds its own shatter (<c>EnemyBase.PostureBreakBurst</c>), whose
        /// hit-stop comes first and stands.
        /// </summary>
        void CounterImpact(EnemyBase boss, Vector3 hitPos, bool breaks)
        {
            Game.HitStop(0.15f);
            Game.Rig.Shake(breaks ? 0.75f : 0.65f);
            Game.Rig.Kick(0.8f);
            Sfx.Play(breaks ? "CTR_Break" : "CTR_Impact");
            RangedFx.Burst(hitPos, breaks ? 4.5f : 4f, Vfx.Counter, 0.3f);
            RangedFx.Burst(hitPos, 2f, Color.white, 0.14f);
            Effects.Sparks(hitPos, Vfx.Counter, breaks ? 36 : 28, breaks ? 10f : 8.5f);
            Effects.Shockwave(boss.FlatPos, boss.Radius + 2.6f, Vfx.Counter, 0.4f);
            Effects.Wave(boss.FlatPos, boss.Radius + 4.5f, Vfx.Counter, 0.7f, 2);
            SquareRingFx.Spawn(boss.FlatPos, boss.Radius + 1.6f, Vfx.Counter, 0.5f, 45f);
            if (!lastBossCounterRanged) return;
            // Ranged: the ink wave lands as an ink X across the boss.
            Vector3 along = boss.FlatPos - FlatPos;
            var face = Quaternion.LookRotation(along.sqrMagnitude > 0.01f ? along : transform.forward);
            Vfx.Slash(SlashFxKind.Ink, hitPos, face * Quaternion.Euler(0f, 0f, 45f), 2.4f);
            Vfx.Slash(SlashFxKind.Ink, hitPos, face * Quaternion.Euler(0f, 0f, -45f), 2.4f, null, mirror: true);
        }

        /// <summary>The close counter's slash also strikes every other piece in its arc in front of the King.</summary>
        void CloseCounterArea(EnemyBase primary)
        {
            var c = Balance.D.counter;
            float radius = c.closeAreaRadius * AttackRange;
            foreach (var e in Game.Enemies.ToArray())
            {
                if (e == null || e == primary || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - FlatPos;
                float d = to.magnitude;
                if (d > radius + e.Radius) continue;
                if (d > 0.4f && Vector3.Angle(transform.forward, to) > c.closeAreaArc * 0.5f) continue;
                BossCounterStrike(e, transform.position, false);
            }
        }

        /// <summary>Close boss counter: one approach, then a single heavy slash on the boss — no stray waves.</summary>
        void UpdateBossCloseCounter()
        {
            if (!closeStruck && (counterTarget == null || counterTarget.IsDead || !counterTarget.Targetable))
            {
                Game.EndSlowMo();
                LockTarget = counterTarget = null;
                bossCounter = false;
                closeCounterMotion = null;
                crownTrail.emitting = false;
                ApplyPose(default);
                Enter(State.Normal);
                return;
            }

            float t = stateTime;
            var motion = closeCounterMotion;
            // The path is anchored where the target stood when the counter began: a piece that keeps moving (a bishop's
            // charge) is not chased across the board. Only the facing follows it, so the blow still points at it.
            Vector3 center = closeCenter;
            float moveProgress = motion.moveEnd > 0f ? t / motion.moveEnd : 1f;
            transform.position = center + motion.Offset(closeBack, closeStartAngle, closeStartDistance, closeRadius, moveProgress);
            Vector3 toward = (!closeStruck && counterTarget != null ? counterTarget.FlatPos : center) - FlatPos;
            if (toward.sqrMagnitude > 0.01f) FaceTowards(toward, 1200f);
            ApplyPose(motion.pose.Eval(t));
            crownTrail.emitting = t < motion.strike + 0.08f;

            if (!closeStruck && t >= motion.strike)
            {
                closeStruck = true;
                Game.EndSlowMo();
                var slash = transform.rotation * Quaternion.Euler(0f, 0f, motion.slashRoll);
                // A4 "ink flash and echo": one big ink slash now, then (CloseEchoDelay later) a thinner blue slash of the
                // motion's own kind along the same path.
                Vfx.Slash(SlashFxKind.Ink, crownTrail.transform.position, slash, CloseInkScale);   // ink keeps its own colours
                closeEchoPos = crownTrail.transform.position;
                closeEchoRot = slash;
                closeEchoDone = false;
                BossCounterStrike(counterTarget, transform.position);
                CloseCounterArea(counterTarget);
                Sfx.Play("THR_Release", FlatPos);
                Vfx.GroundImpact(FlatPos, 2.2f, 1f);
                Game.Rig.Kick(1f);
            }
            if (closeStruck && !closeEchoDone && t >= motion.strike + CloseEchoDelay)
            {
                closeEchoDone = true;
                Vfx.Slash(motion.slash, closeEchoPos, closeEchoRot, motion.slashScale * 0.8f, Vfx.Counter, lifeScale: 1.3f);
            }
            if (t < motion.duration) return;
            LockTarget = counterTarget = null;
            bossCounter = false;
            closeCounterMotion = null;
            crownTrail.emitting = false;
            ApplyPose(default);
            Enter(State.Normal);
        }

        void UpdateCounter(float dt)
        {
            float t = stateTime;
            if (bossCounter)
            {
                // Blue afterimages until the blow lands (the wave's release for the ranged counter).
                if (!(bossRangedCounter ? bossWaveReleased : closeStruck)) Afterimages(dt, 0.045f, CounterGhost);
                if (bossRangedCounter) UpdateBossRangedCounter();
                else UpdateBossCloseCounter();
                return;
            }
            if (counterTarget == null || (counterTarget.IsDead && !counterReleased))
            {
                Game.EndSlowMo();
                ApplyPose(default);
                Enter(State.Normal);
                return;
            }

            if (t < CounterApproach)
            {
                // Lunge next to the piece and pick it up.
                float p = PoseTrack.Curve(Ease.Out, t / CounterApproach);
                transform.position = Vector3.Lerp(counterFrom, counterTo, p);
                Vector3 outward = counterTarget.FlatPos - FlatPos;
                counterTarget.SetGrabbedPose(counterTarget.FlatPos, outward, 75f * p, 0.7f * p);
                ApplyPose(BodyPose.P(tilt: 20f * p, squash: -0.12f * p));
                crownTrail.emitting = false;
            }
            else if (t < CounterRelease)
            {
                // Swing the piece around twice, accelerating, hitting everything it sweeps through.
                if (!swingSfx) { swingSfx = true; Sfx.Play("THR_Swing_Loop", FlatPos); }
                float p = (t - CounterApproach) / (CounterRelease - CounterApproach);
                float angle = counterAngle0 + counterSpin * 720f * Mathf.Pow(p, 1.7f);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Vector3 piecePos = FlatPos + dir * SwingRadius;
                counterTarget.SetGrabbedPose(piecePos, dir, 75f, 0.7f + 0.3f * Mathf.Sin(p * Mathf.PI));
                transform.rotation = Quaternion.LookRotation(dir);
                ApplyPose(BodyPose.P(tilt: -18f, squash: -0.06f));
                crownTrail.emitting = true;

                // Ink arcs trace the swing: one per half turn, each sweeping the half the piece is about to cross
                // (a NamuFX slash sweeps right → front → left of its facing, i.e. anticlockwise; mirrored for clockwise).
                float turned = Mathf.Abs(angle - counterAngle0);
                while (inkArcs < 4 && turned >= inkArcs * 180f)
                {
                    float mid = counterAngle0 + counterSpin * (inkArcs * 180f + 90f);
                    Vfx.Slash(SlashFxKind.Ink, FlatPos + Vector3.up * 1.0f, Quaternion.Euler(0f, mid, 0f), 1.5f, null, mirror: counterSpin > 0f);
                    inkArcs++;
                }

                if (Random.value < 0.6f)
                    Effects.Sparks(piecePos + Vector3.up * 1.2f, Vfx.Counter, 2, 4f);

                foreach (var e in Game.Enemies)
                {
                    if (e == null || e.IsDead || counterHits.Contains(e)) continue;
                    if ((e.FlatPos - piecePos).magnitude > counterTarget.Radius + e.Radius + 0.5f) continue;
                    counterHits.Add(e);
                    if (Blow(e, SwingHitDamage, "swing", piecePos, StaggerCounterSwing))
                    {
                        Sfx.Play("THR_SwingHit", e.transform.position + Vector3.up);
                        Effects.Sparks(e.transform.position + Vector3.up, Vfx.Counter, 14, 6f);
                        Game.Rig.Shake(0.3f);
                    }
                }
            }
            else
            {
                if (!counterReleased)
                {
                    // Hurl it outward.
                    counterReleased = true;
                    ThrowCount++;
                    StopSwingSfx();
                    Sfx.Play("THR_Release", FlatPos);
                    Sfx.Play("THR_Fly", counterTarget.transform.position + Vector3.up);
                    Vector3 dir = counterTarget.FlatPos - FlatPos;
                    Game.EndSlowMo();
                    // The landing damage can crit too (rolled now — the crash's stagger follows it — dealt when it lands).
                    bool crit = RollCrit();
                    counterTarget.Launch(dir, 17f, 7f, 0f, crit, StaggerCounterThrow * StaggerScale(crit), (piece, from) => ThrowLanded(piece, from, crit));
                    Game.HitStop(0.12f);
                    Game.Rig.Kick(1f);
                    Game.Rig.Shake(0.5f);
                    Effects.Shockwave(FlatPos, 2.2f, Vfx.Counter, 0.4f);
                    LockTarget = null;
                }
                float p = Mathf.Clamp01((t - CounterRelease) / (CounterDuration - CounterRelease));
                ApplyPose(BodyPose.Lerp(BodyPose.P(tilt: 28f), default, PoseTrack.Curve(Ease.OutBack, p)));
                crownTrail.emitting = false;
                if (t >= CounterDuration)
                {
                    counterTarget = null;
                    ApplyPose(default);
                    Enter(State.Normal);
                }
            }
        }

        // ---------------------------------------------------------------- death

        Vector3 hitAway = Vector3.back;   // direction of the last blow (the King leans and slides that way)
        const float CrackTime = 0.14f;
        Vector3 deathAway;
        float deathForce = 1f;
        bool crumbled;

        /// <summary>Like the black pieces: a brief shudder, then the King shatters (white inside) along the killing blow.</summary>
        void UpdateDeath()
        {
            if (crumbled) return;
            if (stateTime < CrackTime)
            {
                body.localPosition = new Vector3(Random.Range(-0.05f, 0.05f), 0f, Random.Range(-0.05f, 0.05f));
                return;
            }
            crumbled = true;
            body.localPosition = Vector3.zero;
            Crumble.Spawn(body.GetComponentsInChildren<MeshRenderer>(), deathAway, new Color(0.93f, 0.91f, 0.86f), deathForce);
            body.gameObject.SetActive(false);
            Game.Rig.Shake(0.5f);
        }

        // ---------------------------------------------------------------- damage

        public override bool TakeHit(float damage, float poiseDamage, Vector3 source)
        {
            if (IsDead || IsInvulnerable || GodMode || Game.State != GameManager.GameState.Playing) return false;

            float taken = EffectiveStats.DamageTaken(damage);
            // Item effects may lower the blow; brought to nothing it is ignored.
            if (Hub.Count > 0)
            {
                Hub.OnTakeHit(ref taken, pendingAttacker);
                if (taken <= 0f) return true;
            }
            taken = Mathf.Min(Health, taken);
            // Item effects may save the King from a lethal blow (Stalemate…): left at 1 health, nothing else happens.
            if (taken >= Health && Hub.Count > 0 && Hub.OnLethalHit(taken, pendingAttacker))
            {
                Health = 1f;
                lastHurtAt = Time.time;
                BreakCombo();   // a blow taken breaks the combo
                return true;
            }
            Health -= taken;
            if (taken > 0f)
            {
                lastHurtAt = Time.time;   // health regeneration pauses after a blow
                BreakCombo();             // and the combo breaks
                LastAttacker = pendingAttacker;
            }
            Game.ReportPlayerDamage(taken);
            Flash(new Color(2f, 0.1f, 0.05f), 0.15f);
            SetGlow(Color.black);
            Game.HitStop(0.08f);
            Game.Rig.Shake(0.35f);
            Effects.Sparks(transform.position + Vector3.up * 1.2f, new Color(1f, 0.2f, 0.1f), 12, 5f);

            Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            away.Normalize();

            if (Health <= 0f)
            {
                Health = 0f;
                IsDead = true;
                LockTarget = null;
                Sfx.Play("PL_Death");
                Sfx.Stop("PL_LowHP_Loop");
                transform.rotation = Quaternion.LookRotation(-away);
                deathAway = away;
                deathForce = Mathf.Clamp(damage / 18f, 0.8f, 2.5f);
                crumbled = false;
                Enter(State.Dead);
                Game.OnPlayerDied();
            }
            else if (SuperArmor)
            {
                // Super armor (an item effect): the blow hurts but neither shoves nor staggers; whatever he does goes on.
                Sfx.Play(damage >= 24f ? "PL_Hurt_Heavy" : "PL_Hurt", FlatPos);
            }
            else
            {
                hitAway = away;
                knockback = away * (5.5f + poiseDamage * 0.08f);   // shoved away from the blow
                Sfx.Play(damage >= 24f ? "PL_Hurt_Heavy" : "PL_Hurt", FlatPos);
                Enter(State.Stagger);
            }
            return true;
        }
    }

    /// <summary>
    /// An item that takes over the light attack button (<see cref="PlayerController.LightOverride"/>). Called from the
    /// King's input read, before the effects tick, only while play takes input. Check
    /// <see cref="PlayerController.CanStartAction"/> / <see cref="PlayerController.AttacksLocked"/> yourself.
    /// </summary>
    public interface ILightAttackOverride
    {
        /// <summary>The button went down (followed by <see cref="OnLightHeld"/> the same frame).</summary>
        void OnLightPressed();
        /// <summary>Every frame the button stays down, the press frame included.</summary>
        void OnLightHeld(float dt);
        /// <summary>
        /// The button came up (<paramref name="cancelled"/> false), or input stopped while it was down — pause, menus, round
        /// over, death (true: don't fire).
        /// </summary>
        void OnLightReleased(bool cancelled);
    }
}
