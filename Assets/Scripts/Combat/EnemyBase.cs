using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Black piece AI base: telegraphed attacks (wind-up → active → recovery), poise/stagger,
    /// spawn drop-in and "captured" topple on death. Subclasses only decide what to do in Think().
    /// </summary>
    public abstract class EnemyBase : Actor
    {
        protected enum EState { Spawning, Move, Windup, Attack, Recover, Stagger, Airborne, Getup, Grabbed, Launched, Dead }
        /// <summary>Zone: a set of board squares struck all at once at the end of the active phase (lines, rains, the board).</summary>
        protected enum AtkKind { Lunge, Dash, Leap, Slam, Zone }

        protected struct AttackPlan
        {
            public AtkKind kind;
            public Vector3 dir, target;
            public float windup, active, recover;
            public float length, speed, damage, poise, radius;
            public float trackUntil;
            /// <summary>Squares a leap, slam or zone strikes (null: a leap/slam strikes the circle of <see cref="radius"/>).</summary>
            public Vector2Int[] squares;
            /// <summary>Zone only: squares left safe (shown outlined in white; the whole-board attack).</summary>
            public Vector2Int[] safe;
            /// <summary>Leap only: height the piece starts from (leaping back in from the air).</summary>
            public float startLift;
        }

        public PieceType Type { get; private set; }
        /// <summary>The piece's model (lifts, tilts and flies with it; hit effects follow this).</summary>
        public Transform Visual => model != null ? model : transform;
        /// <summary>The piece's name in the chosen language, with its Dark tier (rebuilt only when the language changes).</summary>
        public string DisplayName
        {
            get
            {
                if (displayName == null || displayNameVersion != Loc.Version)
                {
                    displayName = BuildDisplayName();
                    displayNameVersion = Loc.Version;
                }
                return displayName;
            }
        }
        string nameKo = "Pawn", nameEn = "Pawn", displayName;
        int displayNameVersion;
        /// <summary>The Dark mark on the name: 0 none, −1 "다크" alone, n &gt; 0 "다크" with n I's.</summary>
        int nameDark;

        /// <summary>Sets the piece's base name in both languages (in <see cref="Configure"/>).</summary>
        protected void SetDisplayName(string ko, string en)
        {
            nameKo = ko;
            nameEn = en;
            displayName = null;
        }

        string BuildDisplayName()
        {
            if (nameDark == 0) return Loc.T(nameKo, nameEn);
            if (Loc.En) return nameDark > 0 ? $"{nameEn}  ·  Dark {new string('I', nameDark)}" : $"{nameEn}  ·  Dark";
            return nameDark > 0 ? $"{nameKo}  ·  다크 {new string('I', nameDark)}" : $"{nameKo}  ·  다크";
        }

        public bool IsBoss { get; protected set; }
        public float LastHitTime { get; private set; } = -100f;
        public bool Targetable => state != EState.Spawning && !IsDead && !OffBoard;
        /// <summary>Gone off the board (the queen's whole-board attack): out of reach, not kept on the board.</summary>
        protected bool OffBoard { get; set; }
        public bool IsOffBoard => OffBoard;
        /// <summary>Kind of the current (or last) attack and how many squares it strikes, for lab logs.</summary>
        public int AttacksStarted { get; private set; }
        public virtual string AttackLabel => plan.squares != null ? $"{plan.kind}[{plan.squares.Length}]" : plan.kind.ToString();
        public bool IsAttacking => state == EState.Windup || state == EState.Attack;
        public float WindupProgress => state == EState.Windup ? Mathf.Clamp01(stateTime / Mathf.Max(0.01f, plan.windup)) : 0f;

        /// <summary>
        /// Seconds until the current attack reaches the King (∞ when not attacking): the end of the active phase for leaps,
        /// slams, square strikes and feints; for charges and thrusts the moment they cover the distance to him (a thrust
        /// eases out, so it gets there sooner than its average speed says). Enemy warnings and the perfect dodge are timed on it.
        /// </summary>
        public virtual float TimeToImpact
        {
            get
            {
                if (state != EState.Windup && state != EState.Attack) return float.PositiveInfinity;
                float untilRelease = state == EState.Windup ? Mathf.Max(0f, plan.windup - stateTime) : 0f;
                float sinceRelease = state == EState.Attack ? stateTime : 0f;
                bool travels = (plan.kind == AtkKind.Dash || plan.kind == AtkKind.Lunge) && plan.length >= 0.5f;
                float hitAt = plan.active;
                if (travels && Player != null)
                {
                    float reach = Vector3.Dot(Player.FlatPos - atkStart, plan.dir) - plan.radius - Player.Radius;
                    float e = Mathf.Clamp01(reach / Mathf.Max(0.01f, plan.length));
                    // A lunge eases in and out (smoothstep): the inverse gives the moment it reaches the King.
                    float p = plan.kind == AtkKind.Lunge ? 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * e) / 3f) : e;
                    hitAt = p * plan.active;
                }
                return untilRelease + Mathf.Max(0f, hitAt - sinceRelease);
            }
        }
        /// <summary>Direction of the current attack (dashes/lunges travel along it).</summary>
        public Vector3 AttackDirection => plan.dir;

        /// <summary>
        /// If this piece's wind-up/attack is about to hit <paramref name="playerPos"/>, gives the way out:
        /// perpendicular to a dash/lunge line (<paramref name="isLine"/>), or radially out of a leap/slam circle.
        /// Used to auto-steer the King's roll.
        /// </summary>
        public bool TryGetThreat(Vector3 playerPos, float playerRadius, out Vector3 escape, out bool isLine, out float timeToImpact)
        {
            const float Margin = 1.2f, MaxLead = 0.9f;
            escape = Vector3.zero;
            isLine = false;
            timeToImpact = TimeToImpact;
            if (IsDead || (state != EState.Windup && state != EState.Attack) || timeToImpact > MaxLead) return false;
            playerPos.y = 0f;

            if (plan.kind == AtkKind.Dash || plan.kind == AtkKind.Lunge)
            {
                Vector3 d = plan.dir;
                float s = Mathf.Clamp(Vector3.Dot(playerPos - atkStart, d), 0f, plan.length + plan.radius);
                Vector3 off = playerPos - (atkStart + d * s);
                off.y = 0f;
                if (off.magnitude > plan.radius + playerRadius + Margin) return false;
                Vector3 perp = Vector3.Cross(Vector3.up, d);
                float side = Vector3.Dot(off, perp);
                escape = perp * (Mathf.Abs(side) > 0.05f ? Mathf.Sign(side) : 1f);
                isLine = true;
                return true;
            }

            if (plan.squares != null)
            {
                // Square strikes: out toward the nearest square the attack leaves alone.
                if (SquaresGap(plan.squares, playerPos) > playerRadius + Margin) return false;
                escape = SafeDirection(plan.squares, playerPos);
                return true;
            }

            Vector3 center = plan.kind == AtkKind.Leap ? plan.target : atkStart;
            Vector3 radial = playerPos - new Vector3(center.x, 0f, center.z);
            float edge = radial.magnitude - plan.radius;
            if (edge > playerRadius + Margin) return false;
            escape = radial.sqrMagnitude > 0.01f ? radial.normalized : (playerPos - FlatPos).normalized;
            if (escape.sqrMagnitude < 0.01f) escape = -transform.forward;
            return true;
        }

        public virtual bool IgnoresCollision =>
            IsDead || OffBoard || state == EState.Spawning || state == EState.Grabbed || state == EState.Launched || state == EState.Airborne ||
            (state == EState.Attack && (plan.kind == AtkKind.Leap || plan.kind == AtkKind.Dash));

        protected EState state;
        protected float stateTime, cooldown;
        /// <summary>Only Endless non-boss pieces get longer pauses; movement and active hit timing stay unchanged.</summary>
        bool EndlessNonBoss => Game != null && Game.IsEndless && !IsBoss;
        float AttackCooldownMultiplier => EndlessNonBoss ? 1.4f : Game != null && !Game.IsEndless ? NormalCooldown(Type) * NormalCrowdCooldown * (EliteTier > 0 ? NormalDarkCooldown : 1f) : 1f;
        /// <summary>Normal mode: Dark pieces (chains, slams, escapes) rest this much longer still [제안 - 개발 기본값].</summary>
        const float NormalDarkCooldown = 1.1f;
        /// <summary>
        /// Normal mode: every piece rests longer between attacks so the King gets breathing room, each kind by its own
        /// share so their rhythms drift apart instead of lining up [제안 - 개발 기본값].
        /// </summary>
        static float NormalCooldown(PieceType t) => t switch
        {
            PieceType.Pawn => 1.15f,
            PieceType.Knight => 1.25f,
            PieceType.Bishop => 1.30f,
            PieceType.Rook => 1.35f,
            PieceType.Queen => 1.25f,
            _ => 1f,
        };
        /// <summary>
        /// Normal mode: with more pieces on the board each one waits longer (+25% per other living piece, at most +50%),
        /// so the rounds with three pieces leave about as many openings as the ones with two [제안 - 개발 기본값].
        /// </summary>
        float NormalCrowdCooldown => IsBoss ? 1f : 1f + 0.25f * Mathf.Clamp(Game.EnemyCount(GameManager.EnemyCountKind.Alive) - 1, 0, 2);
        float ChargeRepeatMultiplier => EndlessNonBoss ? 2.2f : 1f;
        bool formationMotion;
        float formationHitAt, formationDamage;
        public bool IsFormationGimmick { get; private set; }
        /// <summary>Not moved by anything the King does (blows, item pushes and pulls, launches, grabs): the gimmick rooks
        /// of the moving 무쌍 patterns. Their own formation motion and the piece-vs-piece separation still move them.</summary>
        public bool ImmovableByPlayer => IsFormationGimmick;

        /// <summary>Gimmick rooks (the moving 무쌍 patterns): pawn rewards, cap-exempt; blows don't release them, and they
        /// crumble when their pattern ends (<see cref="MusouPatterns"/>).</summary>
        public void ConfigureFormationGimmick(float contactDamage)
        {
            if (!EndlessNonBoss || Type != PieceType.Rook) return;
            IsFormationGimmick = true;
            Game?.InvalidateEnemyCounts();
            // A pawn's health × GimmickHealth: the rooks' own 무쌍 health bonus (MusouDirector.TypeHealth) is taken back out.
            ScaleHealth(Balance.D.pawn.health * MusouPatterns.Tempo.GimmickHealth /
                        (Balance.D.rook.health * MusouDirector.TypeHealth(PieceType.Rook)));
            Grow(MusouPatterns.Tempo.GimmickSize);
            formationDamage = contactDamage;
        }

        /// <summary>Temporarily lets an Endless formation steer this piece without starting attacks.</summary>
        public bool BeginFormationMotion()
        {
            if (!MusouEnemyTuning.Enabled || (Type != PieceType.Pawn && !IsFormationGimmick) || IsDead ||
                (state != EState.Spawning && state != EState.Move)) return false;
            formationMotion = true;
            formationHitAt = 0f;
            readyFrame = -10;
            return true;
        }

        /// <summary>Returns false once hit or released; spawning and hit reactions keep their own motion.</summary>
        public bool MoveFormation(Vector3 target, float speed, float dt)
        {
            if (!formationMotion || !MusouEnemyTuning.Enabled || IsDead) return false;
            if (state == EState.Move && !IsVulnerable && Time.time >= hitFreezeUntil)
            {
                MoveTowards(ClampPoint(target), speed, dt);
                if (IsFormationGimmick)
                {
                    // No wind-up glow on the gimmick rooks (their slow push reads by itself).
                    float reach = Radius + Player.Radius + MusouPatterns.Tempo.ContactTolerance;
                    if (!Player.IsDead && Time.time >= formationHitAt && (Player.FlatPos - FlatPos).sqrMagnitude <= reach * reach)
                    {
                        // The normal damage pipeline handles dodge windows and shoves away from this piece.
                        if (Player.TakeHitFrom(this, formationDamage, MusouPatterns.Tempo.ContactPoise))
                            formationHitAt = Time.time + MusouPatterns.Tempo.ContactRepeat;
                    }
                }
            }
            return true;
        }

        public void EndFormationMotion()
        {
            if (formationMotion) SetGlow(Color.black);
            formationMotion = false;
        }
        protected float moveSpeed = 2.5f, maxPoise = 25f, poise, staggerDuration = 1.1f;
        protected bool hyperArmor;
        /// <summary>How far a blow pushes the piece back while it walks (a colossus doesn't budge).</summary>
        protected float hitShove = 0.25f;
        protected AttackPlan plan;
        protected PlayerController Player => Game != null ? Game.Player : null;
        protected bool moving;
        /// <summary>Raise the model this frame (e.g. a hop); the highest request wins.</summary>
        protected float ModelLift { set => modelY = Mathf.Max(modelY, value); }

        Transform model;
        readonly System.Collections.Generic.List<Renderer> modelRenderers = new System.Collections.Generic.List<Renderer>();
        Vector3 modelBaseScale;
        Telegraph telegraph;
        Vector3 atkStart;
        bool atkHit, landed;
        float poiseRegenTimer, hopPhase, modelY, squash = 1f;
        /// <summary>Seconds since the boss's poise last took damage (its fast refill waits for it).</summary>
        float poiseQuiet;
        Quaternion modelTilt = Quaternion.identity, vulnWobble = Quaternion.identity;
        StaggerController stagger;
        float currentStagger, airHeight, airVy;
        int airHits;
        bool wasMoving;  // for the slide sound when a piece starts moving
        float modelHeight = 1.5f;
        float baseRadius = 0.4f;     // model base radius: a tilted piece pivots on its rim
        float lastHitDamage;         // the killing blow sets how hard the rubble flies
        // Fighting-game hit reel: the top snaps back (and twists) on each hit, then springs upright.
        float reelPitch, reelPitchVel, reelYaw, reelYawVel;
        readonly System.Collections.Generic.HashSet<EnemyBase> shoved = new System.Collections.Generic.HashSet<EnemyBase>();
        Vector3 flinchPush, airKnock;
        static readonly Color WindupGlow = new Color(1.6f, 0.12f, 0.04f);
        /// <summary>
        /// Flashes in a deep crimson — darker and cooler than the bright orange-red wind-up glow, so a struck or broken
        /// piece never reads as one about to attack, and still stands out against the white hit effects.
        /// Struck: a faint crimson pulse. Guard broken (Vulnerable): the full crimson flash right after it.
        /// </summary>
        static readonly Color HitFlash = new Color(0.5f, 0.02f, 0.06f);
        static readonly Color VulnerableFlash = new Color(1.15f, 0.03f, 0.12f);

        public void Setup(PieceType type, Transform modelRoot)
        {
            Type = type;
            model = modelRoot;
            Configure();
            model.GetComponentsInChildren(modelRenderers);
            // The normal mode sizes the pieces against the King (who keeps his size): model and body, before anything
            // measures them. A height ratio to the King when the piece has one, else a plain multiplier.
            float pieceScale = Game != null && Game.CurrentMode == GameManager.Mode.Game && ScalesWithBoard ? NormalModeScale() : 1f;
            if (!Mathf.Approximately(pieceScale, 1f))
            {
                model.localScale *= pieceScale;
                Radius *= pieceScale;
            }
            if (!IsBoss)
            {
                stagger = gameObject.AddComponent<StaggerController>();
                stagger.Profile = CreateStaggerProfile();
                stagger.TwoStage = TwoStage;
            }
            modelBaseScale = model.localScale;
            if (modelRenderers.Count > 0)
            {
                var b = modelRenderers[0].bounds;
                foreach (var r in modelRenderers) b.Encapsulate(r.bounds);
                modelHeight = b.size.y;
                baseRadius = Mathf.Max(0.15f, Mathf.Min(b.extents.x, b.extents.z) * 0.85f);
            }
            InitActor(MaxHealth);
            if (HasDamageFx && TwoStage) damageFx = PieceDamageFx.Attach(this, model);
            poise = maxPoise;
            state = EState.Spawning;
            stateTime = 0f;
            cooldown = Random.Range(0.8f, 1.6f);
        }

        /// <summary>Normal mode: the piece's height as a share of the King's (0 = use <see cref="NormalModeMultiplier"/>).</summary>
        protected virtual float NormalModeKingRatio => 0f;
        /// <summary>Normal mode: a plain size multiplier, for pieces without a height ratio.</summary>
        protected virtual float NormalModeMultiplier => 1f;

        float NormalModeScale()
        {
            float ratio = NormalModeKingRatio;
            if (ratio <= 0f) return NormalModeMultiplier;
            if (modelRenderers.Count == 0) return 1f;
            var b = modelRenderers[0].bounds;
            foreach (var r in modelRenderers) b.Encapsulate(r.bounds);
            return b.size.y > 0.01f ? ratio * PieceFactory.KingHeight / b.size.y : 1f;
        }

        /// <summary>Set MaxHealth, Radius, DisplayName, speeds, poise and model scale.</summary>
        protected abstract void Configure();

        /// <summary>Movement / attack selection while in the Move state.</summary>
        protected abstract void Think(float dt);

        /// <summary>Called when an attack's recovery ends. Return true if another attack was started (combo).</summary>
        protected virtual bool ContinueCombo() => false;

        /// <summary>Stagger tuning for regular enemies (bosses don't use the stagger system).</summary>
        protected virtual StaggerProfile CreateStaggerProfile() => StaggerProfile.Create(40f, 2.5f, Balance.D.stun.pieceSeconds, 7f, 0.35f);

        /// <summary>Silver cracks and chipped shell on the model (two-stage posture only). Models built from many parts opt out.</summary>
        protected virtual bool HasDamageFx => true;
        /// <summary>Grows with the normal mode's piece scale (the colossus is assembled from parts in its own space and keeps its size).</summary>
        protected virtual bool ScalesWithBoard => true;
        /// <summary>Two-stage: posture doesn't refill while the piece winds up or strikes (it cannot catch its breath mid-attack).</summary>
        bool RegenHeld => TwoStage && Balance.D.twoStage.noRegenWhileAttacking && (state == EState.Windup || state == EState.Attack);
        PieceDamageFx damageFx;

        public bool IsVulnerable => stagger != null && stagger.Vulnerable;
        /// <summary>Maximum posture: the common pieces' gauge, or the boss's poise.</summary>
        public float PostureMax => stagger != null ? stagger.Profile.maxGauge : maxPoise;
        /// <summary>Stunned: a broken guard, or the boss knocked out of its poise.</summary>
        public bool IsStunned => IsVulnerable || bossStunned;
        /// <summary>Two-stage posture (exposed, then broken) is on for pieces in this game mode (see the balance sheet).</summary>
        bool MusouBoss => Game != null && Game.IsEndless && IsBoss;
        bool TwoStage => Game != null && (Balance.TwoStageOn(Game.CurrentMode) || MusouBoss);
        public bool UsesTwoStage => TwoStage;
        /// <summary>Two-stage: posture spent, open to a break (a heavy attack or a counter).</summary>
        public bool IsExposed => stagger != null ? stagger.Exposed : bossExposedTimer > 0f;
        public bool ShowsPosture => TwoStage && !IsDead;
        /// <summary>Real time of the last posture break (the HUD shatters the posture bar from here).</summary>
        public float PostureBrokeAt { get; private set; } = -10f;
        /// <summary>Real time the posture was last spent (the HUD's exposed mark pops in from here).</summary>
        public float ExposedAt { get; private set; } = -10f;
        /// <summary>Posture left, 0–1, for the HUD bar.</summary>
        public float PostureRemaining => stagger != null
            ? Mathf.Clamp01(1f - stagger.Gauge / Mathf.Max(1f, stagger.Profile.maxGauge))
            : Mathf.Clamp01(poise / Mathf.Max(1f, maxPoise));

        // development default: ordinary/item hits share at most 4% posture in any one-second window.
        public const float MusouBossOrdinaryPostureFraction = 0.04f;
        public const float MusouBossOrdinaryPostureWindow = 1f; // development default
        float ordinaryPostureWindowEnds, ordinaryPostureSpent;

        float LimitOrdinaryPosture(float amount, bool priority)
        {
            if (!MusouBoss || priority || amount <= 0f) return amount;
            if (Time.time >= ordinaryPostureWindowEnds)
            {
                // A fresh one-second window: ordinary blows may drain the fraction again (so ~4% per second of attacking).
                ordinaryPostureSpent = 0f;
                ordinaryPostureWindowEnds = Time.time + MusouBossOrdinaryPostureWindow;
            }
            float allowed = Mathf.Min(amount, Mathf.Max(0f,
                maxPoise * MusouBossOrdinaryPostureFraction - ordinaryPostureSpent));
            ordinaryPostureSpent += allowed;
            return allowed;
        }

        /// <summary>
        /// 무쌍 bosses: every blow's damage also drains this many times its share of the maximum health from the posture
        /// (share of the maximum posture) [제안 - 개발 기본값]. The bosses' health grows with the run and the King's damage
        /// with his build, while their posture and his stagger don't: without this the health ran out before the posture.
        /// At 3 the posture is spent by the time a third of the health is gone (sooner with the blows' own stagger).
        /// </summary>
        public const float MusouBossPostureLead = 3f;

        float LinkedPosture(float damage) =>
            MusouBoss && damage > 0f ? damage / Mathf.Max(1f, MaxHealth) * maxPoise * MusouBossPostureLead : 0f;
        public bool IsAirborne => state == EState.Airborne;
        public float AirHeight => state == EState.Airborne ? Mathf.Max(0f, airHeight) : 0f;
        /// <summary>One-letter state code for lab timelines.</summary>
        public char StateCode => state switch
        {
            EState.Move => 'm', EState.Windup => 'w', EState.Attack => 'a', EState.Recover => 'r',
            EState.Stagger => 's', EState.Airborne => 'U', EState.Getup => 'g', EState.Dead => 'x', _ => '.',
        };

        protected void SetHealth(float hp) => MaxHealth = hp;
        protected void SetRadius(float r) => Radius = r;
        protected void SetModelScale(float s) => model.localScale = Vector3.one * s;

        // ---------------------------------------------------------------- empowered ("dark") pieces

        /// <summary>
        /// 0 = a normal piece; 1–2 = an empowered ("Dark") piece wrapped in a black aura. Every Dark piece uses its Dark
        /// patterns (see each piece); the tier only sets the strength, and only the 무쌍 mode uses tier 2 for the common
        /// pieces (the normal mode and the training ground have one Dark piece; their Dark queen is tier 2).
        /// </summary>
        public int EliteTier { get; private set; }
        public const int MaxEliteTier = 2;

        // Per tier (index 0 = normal): health, damage, stagger resistance and attack tempo (wind-up/recovery time — barely
        // faster: attack speed grows very little). Size and move speed follow the total health boost (see Empower).
        static readonly float[] EliteHealth = { 1f, 1.7f, 2.8f };
        static readonly float[] EliteDamage = { 1f, 1.3f, 1.65f };
        static readonly float[] EliteStagger = { 1f, 1.7f, 2.6f };
        static readonly float[] EliteTempo = { 1f, 0.96f, 0.92f };

        float damageMult = 1f, tempo = 1f;
        GameObject aura;
        float auraOpacity = 1f;

        /// <summary>무쌍 bosses: health ×<paramref name="mult"/> on top of their strength (set when they come on the board).</summary>
        public void ScaleHealth(float mult)
        {
            MaxHealth *= Mathf.Max(0.01f, mult);
            Health = MaxHealth;
        }

        /// <summary>무쌍 bosses: their blows ×<paramref name="mult"/> on top of their strength (set when they come on the board).</summary>
        public void ScaleDamage(float mult) => damageMult *= Mathf.Max(0f, mult);

        /// <summary>
        /// Makes this piece an empowered piece of the given tier (0 leaves it normal), with the 무쌍 mode's strength of
        /// the time on top: <paramref name="healthMult"/>, <paramref name="damageMult"/> and <paramref name="sizeMult"/>
        /// (the size steps up only every few strength updates). Call right after spawning.
        /// </summary>
        public void Empower(int tier, float healthMult = 1f, float staggerMult = 1f, float damageMult = 1f, float sizeMult = 1f)
        {
            int t = Mathf.Clamp(tier, 0, MaxEliteTier);
            // There is one Dark queen: tier II (her full set of attacks) wherever she is called.
            if (Type == PieceType.Queen && t > 0) t = MaxEliteTier;
            EliteTier = t;
            Game?.InvalidateEnemyCounts();
            MaxHealth *= EliteHealth[t] * healthMult;
            Health = MaxHealth;
            this.damageMult = EliteDamage[t] * damageMult;
            tempo = EliteTempo[t];
            // Dark pieces are bigger and faster by their tier (Dark II ≈ 22% bigger, 13% faster); the 무쌍 mode's
            // size steps come on top.
            float boost = EliteHealth[t] - 1f;
            moveSpeed *= Mathf.Min(1.4f, 1f + 0.07f * boost);
            Grow(Mathf.Min(1.6f, (1f + 0.12f * boost) * sizeMult));
            float st = EliteStagger[t] * staggerMult;
            maxPoise *= st;
            poise = maxPoise;
            if (stagger != null)
            {
                stagger.Profile.maxGauge *= st;
                stagger.Profile.decayPerSecond *= st;
                stagger.Profile.fastDecayPerSecond *= st;
            }
            if (t == 0) return;
            // The normal mode and the training ground have one Dark piece, and the queen has one everywhere; the 무쌍 mode
            // keeps the two tiers of the other pieces.
            nameDark = Game != null && Game.CurrentMode == GameManager.Mode.Endless && Type != PieceType.Queen ? t : -1;
            displayName = null;
            aura = EliteAura.Attach(model, Type, reusable: PooledModel != null);
        }

        /// <summary>Scales the piece: model, body radius and the measurements used for tilting and bars.</summary>
        void Grow(float s)
        {
            if (Mathf.Abs(s - 1f) < 0.001f) return;
            modelBaseScale *= s;
            model.localScale = modelBaseScale;
            Radius *= s;
            modelHeight *= s;
            baseRadius *= s;
        }

        /// <summary>Dark pieces: the King's habits against this piece, answered by its adaptive attacks.</summary>
        protected readonly KingRead Read = new KingRead();

        /// <summary>Deep violet, a darker shade of the Dark aura's ember: "it has read you".</summary>
        static readonly Color ReadColor = new Color(0.38f, 0.1f, 0.75f);
        /// <summary>Every adaptive attack warns this much longer and leaves the piece open this much longer.</summary>
        protected const float AdaptWindup = 0.25f, AdaptRecover = 0.6f;

        /// <summary>
        /// The habit to answer now: Dark pieces only, and only when their turn to strike has come (asks
        /// <see cref="CanAttackNow"/> only if there is a habit to answer).
        /// </summary>
        protected KingHabit HabitToAnswer => EliteTier > 0 && Read.Habit != KingHabit.None ? Read.Habit : KingHabit.None;

        /// <summary>
        /// Starts an attack that answers <paramref name="habit"/>: the piece flashes violet and a violet ring spreads at its
        /// foot, it winds up <see cref="AdaptWindup"/> longer, and (when <paramref name="opening"/>) recovers
        /// <see cref="AdaptRecover"/> longer — a multi-leg answer leaves the opening for its last leg. The habit is
        /// forgotten until the King shows it again.
        /// </summary>
        protected void BeginAdaptiveAttack(KingHabit habit, AttackPlan p, bool opening = true)
        {
            Read.Consume(habit);
            p.windup += AdaptWindup;
            if (opening) p.recover += AdaptRecover;
            BeginAttack(p);
            Flash(ReadColor, 0.45f);
            Effects.Wave(FlatPos, 1.6f, ReadColor);
        }

        // ---------------------------------------------------------------- the King's rolls against this piece's attack

        bool kingWasDodging;
        int justDodgesAtStart;
        /// <summary>The King rolled while the current (or last) attack wound up or struck.</summary>
        protected bool DodgedThisAttack { get; private set; }
        /// <summary>One of those rolls was a perfect dodge (slow motion, counter).</summary>
        protected bool PerfectDodgedThisAttack => Player != null && Player.JustDodgeCount > justDodgesAtStart;
        /// <summary>Called the frame the King starts a roll while this piece winds up or strikes.</summary>
        protected virtual void OnKingDodged() { }
        /// <summary>The current attack is a charge still under way (winding up or running).</summary>
        protected bool Charging => plan.kind == AtkKind.Dash && (state == EState.Windup || state == EState.Attack);
        /// <summary>Shortens the recovery of the current attack (the next one follows at once).</summary>
        protected void CutRecovery(float recover) => plan.recover = Mathf.Min(plan.recover, recover * tempo);
        /// <summary>The current (or last) attack struck the King.</summary>
        protected bool AttackLanded => atkHit;
        /// <summary>Called when an attack's active part ends, before its recovery (it is known whether it landed).</summary>
        protected virtual void OnAttackFinished() { }

        /// <summary>
        /// Ends the current charge <paramref name="along"/> from where it started: it keeps its speed and stops there
        /// (never behind where it already is).
        /// </summary>
        protected void CutDash(float along)
        {
            if (!Charging || plan.length < 0.5f) return;   // not a feint, which stays put
            float speed = plan.length / Mathf.Max(0.01f, plan.active);
            float travelled = state == EState.Attack ? Vector3.Dot(FlatPos - atkStart, plan.dir) : 0f;
            // At least level with him (rounded up to a square's centre), so it still passes him — a sidestep at the
            // right moment is a near miss, a perfect dodge — and never behind where it already is.
            along = OnSquare(Mathf.Max(along, travelled), plan.length, true);
            along = Mathf.Clamp(along, Mathf.Min(0.3f, plan.length), plan.length);
            plan.length = along;
            plan.active = Mathf.Max(0.05f, along / Mathf.Max(0.01f, speed));
            if (telegraph != null) telegraph.SetLine(atkStart, plan.dir, along + plan.radius, plan.radius * 2f);
        }

        /// <summary>One square's step along <paramref name="dir"/> (one of the 8 chess directions).</summary>
        static float SquareStep(Vector3 dir) =>
            GameManager.TileSize * (Mathf.Abs(dir.x) > 0.1f && Mathf.Abs(dir.z) > 0.1f ? 1.41421356f : 1f);

        /// <summary>
        /// The length along the current charge nearest to <paramref name="length"/> (or, <paramref name="atLeast"/>, the
        /// first not short of it) that ends on a square's centre, at least one square and no more than
        /// <paramref name="max"/> (unchanged if not even one square fits).
        /// </summary>
        float OnSquare(float length, float max, bool atLeast = false)
        {
            float step = SquareStep(plan.dir);
            // How far the start already is past its own square's centre, along the charge.
            float offset = Vector3.Dot(atkStart - BoardSlots.Center(BoardSlots.ToSquare(atkStart)), plan.dir);
            int most = Mathf.FloorToInt((max + offset + 0.01f) / step);
            if (most < 1) return length;
            float squares = (length + offset) / step;
            int n = Mathf.Clamp(atLeast ? Mathf.CeilToInt(squares - 0.01f) : Mathf.RoundToInt(squares), 1, most);
            return n * step - offset;
        }

        /// <summary>The nearest of the 4 straight directions (a rook's) to <paramref name="v"/>.</summary>
        protected static Vector3 Snap4(Vector3 v) =>
            Mathf.Abs(v.x) >= Mathf.Abs(v.z) ? new Vector3(Mathf.Sign(v.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z));

        /// <summary>
        /// Phantoms of this piece charge from <paramref name="from"/> along <paramref name="dir"/> to the board's edge, with
        /// no warning of their own (the feint shows the piece's usual one); this piece's damage and tempo apply.
        /// </summary>
        protected void PhantomCharges(Vector2Int[] from, Vector3 dir, float windup, float speed, float damage, float poise, float radius)
        {
            windup *= MusouEnemyTuning.WarningMultiplier(this);
            if (MusouEnemyTuning.Enabled) radius *= MusouEnemyTuning.HitAreaMultiplier;
            bool shortDash = MusouEnemyTuning.ShortDash(this);
            if (shortDash) speed *= MusouEnemyTuning.DashSpeedMultiplier;
            foreach (var s in from)
            {
                if (!BoardSlots.OnBoard(s)) continue;
                Vector3 start = BoardSlots.Center(s);
                float length = DistanceToEdge(start, dir);
                if (MusouEnemyTuning.ShortReach(this)) length = ReachToward(start, dir, length);
                if (length < 0.5f) continue;
                PhantomCharge.Spawn(this, model, start, dir, length, windup * tempo, speed, damage * damageMult, poise, radius);
            }
        }

        /// <summary>The faint violet mixed into a feint's warning — its only difference from the real charge's.</summary>
        static readonly Color FeintTint = new Color(0.3f, 0.04f, 0.5f);
        const float FeintTintAmount = 0.22f;

        /// <summary>
        /// A feint: the piece winds up exactly as for a charge along <paramref name="dir"/> and shows that charge's line
        /// (faintly violet), but stays put and strikes nothing — its phantoms do the striking. Its "attack" lasts until the
        /// phantoms (at <paramref name="speed"/>) come level with the King, so the warning's cues land when they do.
        /// </summary>
        protected void BeginFeint(Vector3 dir, float windup, float recover, float radius, float speed)
        {
            BeginAttack(new AttackPlan
            {
                kind = AtkKind.Dash, dir = dir, windup = windup, recover = recover,
                length = 0.01f, speed = speed, damage = 0f, poise = 0f, radius = 0f,
            });
            if (MusouEnemyTuning.Enabled) radius *= MusouEnemyTuning.HitAreaMultiplier;
            if (MusouEnemyTuning.ShortDash(this)) speed *= MusouEnemyTuning.DashSpeedMultiplier;
            float reach = Player != null ? Vector3.Dot(Player.FlatPos - atkStart, plan.dir) : 0f;
            plan.active = Mathf.Max(0.12f, reach / Mathf.Max(1f, speed));
            ClearTelegraph();
            float length = DistanceToEdge(atkStart, plan.dir);
            if (MusouEnemyTuning.ShortReach(this)) length = ReachToward(atkStart, plan.dir, length);
            telegraph = Telegraph.Line(atkStart, plan.dir, length + radius, radius * 2f, plan.windup);
            telegraph.Tint(FeintTint, FeintTintAmount);
        }

        /// <summary>
        /// How far a rook's or bishop's charge (or its phantom's) from <paramref name="start"/> runs: <see
        /// cref="MusouEnemyTuning.DashDistanceMultiplier"/> of the way to the board's edge, but always past the King's
        /// position along it by <see cref="MusouEnemyTuning.ChargeOvershootSquares"/> squares (a King standing still is
        /// never short of its reach), and never off the board (<paramref name="edge"/>).
        /// </summary>
        float ReachToward(Vector3 start, Vector3 dir, float edge)
        {
            float toKing = Player != null ? Vector3.Dot(Player.FlatPos - start, dir) : 0f;
            float pastKing = toKing + MusouEnemyTuning.ChargeOvershootSquares * SquareStep(dir);
            return Mathf.Min(edge, Mathf.Max(edge * MusouEnemyTuning.DashDistanceMultiplier, pastKing));
        }

        /// <summary>
        /// A square strike whose blow is struck by phantoms instead (a feint's or a fork's): it shows <paramref name="zone"/>'s
        /// squares (faintly violet when <paramref name="feint"/>) but strikes nothing itself, and its "attack" lasts until the
        /// phantoms, setting off at its end at <paramref name="speed"/>, have run <paramref name="phantomReach"/> metres to
        /// the King — so the warning's cues land when they do. Spawn the phantoms with the same wind-up.
        /// </summary>
        protected void BeginPhantomZone(AttackPlan zone, float phantomReach, float speed, bool feint)
        {
            zone.kind = AtkKind.Zone;
            zone.damage = 0f;
            zone.poise = 0f;
            zone.active = Mathf.Max(0.12f, phantomReach / Mathf.Max(1f, speed));
            BeginAttack(zone);
            if (feint && telegraph != null) telegraph.Tint(FeintTint, FeintTintAmount);
        }

        // ---------------------------------------------------------------- Dark charge chains (rook, bishop)
        // A chain of charges: when the King gets out of one (rolling, or walking off its line), the charge stops level with
        // where he was and the next is wound up at once, his way. It runs all its charges whether they land or are dodged
        // (perfectly too); its last charge may be a feint instead (the usual warning, faintly violet, while phantoms charge
        // the lines either side). After a chain the piece stands still for a while: the long opening.

        protected const float ChainFeintChance = 0.3f;
        // Passed to both the real charge and its phantom feint, so their warnings stay synchronized.
        protected float ChainWindup => 0.55f * ChargeRepeatMultiplier;
        int chainLeft;
        bool chaining;
        float chainRest, chainRestUntil, chainReadyAt;

        /// <summary>
        /// Seconds from one Dark chain's start to the next (normal mode and the training ground; 무쌍 keeps chaining every
        /// turn); the turns between are single attacks, the ones a joint strike can take. [제안 - 개발 기본값]
        /// </summary>
        protected const float ChainCooldown = 12f;
        /// <summary>Spent after a chain: the piece stands still.</summary>
        protected bool ChainResting => Time.time < chainRestUntil;
        /// <summary>A Dark chain may start this turn (else the turn is a single attack).</summary>
        protected bool ChainReady => Game.IsEndless || Time.time >= chainReadyAt;
        /// <summary>The coming chain step is the last one (the one that may be a feint).</summary>
        protected bool ChainLastStep => chainLeft == 0;
        bool ChainGoesOn => chaining && chainLeft > 0;

        /// <summary>Starts a chain of <paramref name="charges"/> charges (call before its first step); after it the piece stands still <paramref name="rest"/> seconds.</summary>
        protected void BeginChain(int charges, float rest)
        {
            if (MusouEnemyTuning.ShortDash(this))
                charges = Mathf.Max(1, charges - MusouEnemyTuning.ChainReduction);
            chaining = true;
            chainRest = rest;
            if (!Game.IsEndless) chainReadyAt = Time.time + ChainCooldown;
            chainLeft = Mathf.Max(0, charges - 1);
        }

        /// <summary>Another kind of attack: no chain under way.</summary>
        protected void EndChain()
        {
            chaining = false;
            chainLeft = 0;
        }

        /// <summary>From <see cref="OnKingDodged"/>: rolled out of, the charge stops level with where the King was.</summary>
        protected void ChainKingDodged()
        {
            if (chaining && Charging) CutDash(Vector3.Dot(Player.FlatPos - AttackOrigin, AttackDirection));
        }

        /// <summary>From <see cref="OnWindup"/>: walked off its line during the wind-up, the charge runs only as far as level with him.</summary>
        protected void ChainWindupEnd(float p)
        {
            if (!chaining || p < 1f || !Charging || plan.length < 0.5f) return;
            Vector3 off = Player.FlatPos - AttackOrigin;
            float along = Vector3.Dot(off, AttackDirection);
            float side = (off - AttackDirection * along).magnitude;
            if (side > plan.radius + Player.Radius) CutDash(along);
        }

        /// <summary>From <see cref="OnAttackFinished"/>: the next step follows at once.</summary>
        protected void ChainAttackFinished()
        {
            if (ChainGoesOn) CutRecovery(0.15f * ChargeRepeatMultiplier);
        }

        /// <summary>From <see cref="ContinueCombo"/>: true when the chain goes on (start its next step); false when it ends (the rest begins).</summary>
        protected bool ChainNext()
        {
            if (!ChainGoesOn)
            {
                if (chaining) chainRestUntil = Time.time + chainRest;
                EndChain();
                return false;
            }
            chainLeft--;
            return true;
        }

        /// <summary>
        /// Scales a piece's own clock (moves, wind-ups, attacks, cooldowns; 1 = normal), e.g. Overdrive slowing
        /// the pieces around the King. Null: every piece runs at normal speed.
        /// </summary>
        public static System.Func<EnemyBase, float> TimeScaleHook;

        protected virtual void Update()
        {
            float dt = Time.deltaTime * (TimeScaleHook != null ? TimeScaleHook(this) : 1f);
            stateTime += dt;

            if (state == EState.Dead) { AnimateDeath(); return; }
            if (state == EState.Spawning) { AnimateSpawn(); return; }
            if (Game == null || Game.State != GameManager.GameState.Playing || Player == null) return;
            if (Time.time < hitFreezeUntil)
            {
                // Struck: the piece alone holds still and shudders along the blow; its reaction plays out afterwards.
                float left = (hitFreezeUntil - Time.time) / Mathf.Max(0.01f, hitFreezeLength);
                float shudder = Mathf.Sin(Time.time * 95f) * 0.06f * left;
                model.localPosition = hitFreezeBase + hitFreezeDir * shudder;
                stateTime -= dt;   // its wind-ups and attacks wait out the freeze
                return;
            }

            cooldown -= dt / AttackCooldownMultiplier;
            if (EliteTier > 0) Read.Tick(dt, LastHitTime);
            // The King rolling while this piece winds up or strikes.
            bool kingDodging = Player.IsDodging;
            if (kingDodging && !kingWasDodging && IsAttacking)
            {
                DodgedThisAttack = true;
                OnKingDodged();
            }
            kingWasDodging = kingDodging;
            moving = false;
            modelY = 0f;
            squash = 1f;
            modelTilt = Quaternion.identity;
            vulnWobble = Quaternion.identity;

            if (stagger != null)
            {
                // The broken guard's timer runs while the piece stands dazed or lies on the board, not while it flies.
                // The exposure holds while the piece is swung and thrown (the Royal Throw can still break it).
                stagger.Tick(dt, state == EState.Airborne || state == EState.Grabbed || state == EState.Launched, RegenHeld);
                if (stagger.Vulnerable && state != EState.Airborne) AnimateVulnerable(dt);
            }
            else
            {
                if (stunImmunity > 0f) stunImmunity -= dt;
                var sb = Balance.D.boss;
                poiseQuiet += dt;
                if (bossExposedTimer > 0f)
                {
                    bossExposedTimer -= dt;
                    if (bossExposedTimer <= 0f)
                    {
                        // Nobody broke it: a part of the poise comes back.
                        poise = maxPoise * Balance.D.twoStage.timeoutRestorePercent;
                        PoiseTaken();
                    }
                }
                else if (RegenHeld) { }   // no refill while it winds up or strikes
                else if (poiseRegenTimer > 0f) poiseRegenTimer -= dt;
                // Slowly (slower still as its health runs down); left alone long enough, very fast.
                else poise = Mathf.Min(maxPoise, poise + maxPoise * dt * (poiseQuiet >= sb.postureFastAfterSeconds
                    ? sb.postureFastPercentPerSecond
                    : sb.postureRegenPercentPerSecond * Balance.BossRegenMultiplier(Health / Mathf.Max(1f, MaxHealth))));
            }
            if (vulnerableLoop && !IsExposed && !IsStunned) StopVulnerableLoop();   // the daze is over

            switch (state)
            {
                // Guard broken: no attacks, no moving — it stands there dazed until the gauge recovers.
                case EState.Move: if (!IsVulnerable && !formationMotion) Think(dt); break;
                case EState.Windup: UpdateWindup(); break;
                case EState.Attack: UpdateAttack(); break;
                case EState.Recover:
                    modelTilt = Quaternion.Euler(Mathf.Lerp(12f, 0f, stateTime / Mathf.Max(0.01f, plan.recover)), 0f, 0f);
                    if (stateTime >= plan.recover)
                    {
                        SetGlow(Color.black);
                        if (!ContinueCombo()) Enter(EState.Move);
                    }
                    break;
                case EState.Grabbed:
                    modelY = grabLift;
                    modelTilt = Quaternion.Euler(grabTilt, 0f, 0f);
                    break;
                case EState.Launched:
                    UpdateLaunched(dt);
                    break;
                case EState.Stagger:
                    if (!ImmovableByPlayer) transform.position += flinchPush * dt;
                    flinchPush = Vector3.Lerp(flinchPush, Vector3.zero, 1f - Mathf.Exp(-10f * dt));
                    modelTilt = FallTilt(20f * Mathf.Sin(Mathf.Clamp01(stateTime / currentStagger) * Mathf.PI));
                    if (stateTime >= currentStagger)
                    {
                        Enter(EState.Move);
                        cooldown = Mathf.Max(cooldown, 0.5f);
                    }
                    break;
                case EState.Airborne:
                    UpdateAirborne(dt);
                    break;
                case EState.Getup:
                    UpdateGetup();
                    break;
            }

            // An exposed piece hit by a non-breaking blow slides back a little.
            if (exposedPush.sqrMagnitude > 0.0001f)
            {
                if (state != EState.Airborne && state != EState.Grabbed && state != EState.Launched) transform.position += exposedPush * dt;
                exposedPush = Vector3.Lerp(exposedPush, Vector3.zero, 1f - Mathf.Exp(-10f * dt));
            }

            // While winding up and striking, the black aura steps back so the red wind-up glow on the piece reads clearly.
            if (aura != null)
            {
                float target = state == EState.Windup || state == EState.Attack ? 0.12f : 1f;
                float next = Mathf.MoveTowards(auraOpacity, target, dt * 5f);
                if (next != auraOpacity) EliteAura.SetOpacity(aura, auraOpacity = next);
            }

            if (moving && !wasMoving) Sfx.Play("EN_Move_Slide", transform.position);
            wasMoving = moving;
            if (moving)
            {
                hopPhase += dt * 9f;
                modelY = Mathf.Max(modelY, Mathf.Abs(Mathf.Sin(hopPhase)) * 0.14f);
            }

            UpdateReel(dt);
            modelTilt *= FallTilt(reelPitch) * Quaternion.Euler(0f, reelYaw, 0f);
            // A tilted piece pivots on its base rim: lift it so it never sinks into the board.
            float tilt = Quaternion.Angle(Quaternion.identity, modelTilt);
            modelY += baseRadius * Mathf.Sin(Mathf.Min(tilt, 90f) * Mathf.Deg2Rad);

            model.localPosition = new Vector3(0f, modelY, 0f);
            model.localRotation = modelTilt * vulnWobble;
            model.localScale = new Vector3(modelBaseScale.x / Mathf.Sqrt(squash), modelBaseScale.y * squash, modelBaseScale.z / Mathf.Sqrt(squash));
            UpdateDizzy();
            if (!OffBoard) ClampToBoard();
        }

        protected void Enter(EState s)
        {
            // The boss comes out of a stun (however it ends): a few seconds before its poise can be broken again.
            if (bossStunned && state == EState.Stagger && s != EState.Stagger)
            {
                bossStunned = false;
                stunImmunity = BossStunImmunity;
            }
            state = s;
            stateTime = 0f;
        }

        // ---------------------------------------------------------------- helpers

        protected Vector3 ToPlayer => Player.FlatPos - FlatPos;
        protected float DistToPlayer => ToPlayer.magnitude;

        /// <summary>Limits how many pieces press the attack at once (the boss ignores this).</summary>
        // Fair turns: among the pieces ready to strike, the one that has waited longest goes first.
        float readySince = float.MaxValue;
        int readyFrame = -10;
        /// <summary>When this piece started waiting for its turn to strike (∞ when it isn't waiting right now).</summary>
        public float ReadySince => Time.frameCount - readyFrame <= 1 ? readySince : float.MaxValue;

        /// <summary>
        /// Ready to attack: off cooldown, and (the boss excepted) fewer than two pieces already attacking and no other
        /// piece has been waiting longer. Ask only when actually in position — asking starts the wait.
        /// </summary>
        protected bool CanAttackNow
        {
            get
            {
                if (cooldown > 0f) { readyFrame = -10; return false; }
                if (Time.frameCount - readyFrame > 1) readySince = Time.time;
                readyFrame = Time.frameCount;
                return IsBoss || (Game.ActiveAttackers(this) < 2 && Game.IsNextInLine(this));
            }
        }

        // ---------------------------------------------------------------- joint strike (JointStrike)

        /// <summary>Can join a joint strike now: idle, in place for its single attack, its own turn due within the sync window.</summary>
        internal bool JointReady => JointCandidate && cooldown <= JointStrike.SyncWindow && JointInPlace;
        /// <summary>Could come to a joint strike shortly: idle (not attacking, staggered or resting after a chain).</summary>
        internal bool JointCandidate => state == EState.Move && !IsVulnerable && !IsDead && JointFree;
        /// <summary>Not resting after a chain or a chase (knights, bishops and rooks say when; others never join).</summary>
        protected virtual bool JointFree => false;
        /// <summary>In place for its single attack (knights, bishops and rooks say when).</summary>
        protected virtual bool JointInPlace => false;
        /// <summary>Its single attack's own wind-up as shown (seconds), and from the wind-up's end to the blow reaching the King.</summary>
        internal virtual float JointWindup => 1f;
        internal virtual float JointTravel => 0f;
        /// <summary>
        /// Starts its single attack with a wind-up of <paramref name="windup"/> seconds as shown, adding the squares it
        /// strikes to <paramref name="taken"/> (the partners after it keep clear of them where they can).
        /// </summary>
        internal virtual void StartJoint(float windup, System.Collections.Generic.HashSet<Vector2Int> taken) { }
        /// <summary>What <see cref="BeginAttack"/> multiplies a wind-up by (the Dark tempo, the 무쌍 warning stretch).</summary>
        protected float WindupScale => tempo * MusouEnemyTuning.WarningMultiplier(this);
        /// <summary>Seconds a charge along <paramref name="dir"/> at <paramref name="speed"/> takes to come level with the King.</summary>
        protected float DashTravel(Vector3 dir, float speed)
        {
            if (MusouEnemyTuning.ShortDash(this)) speed *= MusouEnemyTuning.DashSpeedMultiplier;
            return Mathf.Max(0f, Vector3.Dot(Player.FlatPos - FlatPos, dir)) / Mathf.Max(1f, speed);
        }
        /// <summary>Adds the squares the charge just started crosses (its own square excluded) to <paramref name="taken"/>.</summary>
        protected void AddDashSquares(System.Collections.Generic.HashSet<Vector2Int> taken)
        {
            float step = SquareStep(plan.dir);
            for (float d = step; d <= plan.length + 0.01f; d += step)
            {
                var s = BoardSlots.ToSquare(atkStart + plan.dir * d);
                if (BoardSlots.OnBoard(s)) taken.Add(s);
            }
        }

        // Slowed (the King's Black Aurora): walking speed scaled down until the slow runs out.
        float slowFactor = 1f, slowUntil;

        /// <summary>Walks at <paramref name="factor"/> of its speed for the next <paramref name="duration"/> seconds.</summary>
        public void Slow(float factor, float duration)
        {
            slowFactor = factor;
            slowUntil = Time.time + duration;
        }

        /// <summary>
        /// Damage over time (the King's Black Aurora): health only — no flinch, no stagger, no knockback, no reel.
        /// True if it captured the piece.
        /// </summary>
        public bool TakeAuraDamage(float damage, Vector3 source)
        {
            if (IsDead || OffBoard || state == EState.Spawning || damage <= 0f) return false;
            if (!IsFormationGimmick) EndFormationMotion();
            Health -= damage;
            if (Health > 0f)
            {
                // A 무쌍 boss's posture follows its health here too (see LinkedPosture).
                if (MusouBoss && !PoiseLocked && bossExposedTimer <= 0f)
                {
                    float drain = LinkedPosture(damage);
                    if (drain > 0f)
                    {
                        poise -= drain;
                        PoiseTaken();
                        if (poise <= 0f) BossExpose(source);
                    }
                }
                return false;
            }
            Health = 0f;
            Die(source);
            return true;
        }

        protected void MoveTowards(Vector3 target, float speed, float dt)
        {
            if (Time.time < slowUntil) speed *= slowFactor;
            target.y = 0f;
            Vector3 d = target - FlatPos;
            float dist = d.magnitude;
            if (dist < 0.05f) return;
            float step = Mathf.Min(dist, speed * dt);
            transform.position += d / dist * step;
            moving = true;
        }

        /// <summary>Dash length meaning "no range limit": BeginAttack cuts it at the board edge.</summary>
        protected const float FullLine = 100f;

        protected static float DistanceToEdge(Vector3 from, Vector3 dir)
        {
            float h = GameManager.PlayableHalf;
            float t = 100f;
            if (Mathf.Abs(dir.x) > 1e-4f) t = Mathf.Min(t, ((dir.x > 0f ? h : -h) - from.x) / dir.x);
            if (Mathf.Abs(dir.z) > 1e-4f) t = Mathf.Min(t, ((dir.z > 0f ? h : -h) - from.z) / dir.z);
            return Mathf.Max(0f, t);
        }

        protected static Vector3 ClampPoint(Vector3 p)
        {
            float h = GameManager.PlayableHalf;
            return new Vector3(Mathf.Clamp(p.x, -h, h), 0f, Mathf.Clamp(p.z, -h, h));
        }

        // ---------------------------------------------------------------- board slots (see BoardSlots)

        /// <summary>How a piece travels to its square: straight, along ranks/files (rook), or along diagonals (bishop).</summary>
        protected enum Gait { Direct, Orthogonal, Diagonal }

        int slotVersion = -1;
        float slotRecheck;

        protected bool HasSlot => BoardSlots.TryGet(this, out _);
        /// <summary>True when the reserved square is one the piece attacks from (false: a waiting square).</summary>
        protected bool SlotIsAttack { get; private set; }
        protected Vector2Int SlotSquare => BoardSlots.TryGet(this, out var s) ? s : MySquare;
        protected Vector2Int MySquare => BoardSlots.ToSquare(FlatPos);
        protected Vector2Int KingSquare => BoardSlots.KingSquare;
        protected bool AtSlot => HasSlot && (BoardSlots.Center(SlotSquare) - FlatPos).magnitude < 0.25f;
        protected bool ReadyAtAttackSlot => AtSlot && SlotIsAttack;
        /// <summary>Holds a square it attacks from (for the slot view).</summary>
        public bool HoldsAttackSlot => HasSlot && SlotIsAttack;

        /// <summary>
        /// Keeps this piece's reserved square: the nearest free square its <paramref name="pattern"/> (offsets from the
        /// King's square) attacks from — taking it from a lower-priority piece if need be — or, when those are all
        /// taken, a waiting square 2–3 squares out, re-checked
        /// often so a freed slot is taken over. <paramref name="penalty"/> adds a cost per offset.
        /// </summary>
        protected void UpdateSlot(Vector2Int[] pattern, System.Func<Vector2Int, float> penalty = null)
        {
            slotRecheck -= Time.deltaTime;
            bool waiting = HasSlot && !SlotIsAttack;
            if (slotVersion == BoardSlots.Version && HasSlot && !(waiting && slotRecheck <= 0f)) return;
            slotVersion = BoardSlots.Version;
            slotRecheck = 0.3f;
            var king = KingSquare;

            // Keep the current attack square while it still is one.
            if (HasSlot && SlotIsAttack && System.Array.IndexOf(pattern, SlotSquare - king) >= 0) return;

            Vector2Int best = default;
            float bestCost = float.MaxValue;
            foreach (var o in pattern)
            {
                var s = king + o;
                if (!BoardSlots.OnBoard(s) || !BoardSlots.CanTake(s, this, out bool bumps)) continue;
                float cost = (BoardSlots.Center(s) - FlatPos).magnitude + (penalty != null ? penalty(o) : 0f) + (bumps ? 1.5f : 0f);
                if (cost < bestCost) { bestCost = cost; best = s; }
            }
            if (bestCost < float.MaxValue)
            {
                BoardSlots.Reserve(this, best);
                SlotIsAttack = true;
                return;
            }

            // Every attack square is taken: wait close by (2–3 squares out), as near to where we are as possible.
            // Clip the scan to the only possible waiting rings, preserving x/y tie order.
            int minX = Mathf.Max(0, king.x - 3), maxX = Mathf.Min(BoardSlots.Size - 1, king.x + 3);
            int minY = Mathf.Max(0, king.y - 3), maxY = Mathf.Min(BoardSlots.Size - 1, king.y + 3);
            for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                var s = new Vector2Int(x, y);
                int ring = BoardSlots.Chebyshev(s, king);
                if (ring < 2 || ring > 3 || !BoardSlots.IsFreeFor(s, this)) continue;
                float cost = (BoardSlots.Center(s) - FlatPos).magnitude;
                if (cost < bestCost) { bestCost = cost; best = s; }
            }
            if (bestCost < float.MaxValue) BoardSlots.Reserve(this, best);
            else BoardSlots.Release(this);
            SlotIsAttack = false;
        }

        /// <summary>Travels toward the reserved square in this piece's gait.</summary>
        protected void MoveToSlot(Gait gait, float speed, float dt)
        {
            if (!HasSlot) return;
            Vector3 target = BoardSlots.Center(SlotSquare);
            Vector3 d = target - FlatPos;
            bool both = Mathf.Abs(d.x) > 0.05f && Mathf.Abs(d.z) > 0.05f;
            if (gait == Gait.Orthogonal && both)
                target = FlatPos + new Vector3(d.x, 0f, 0f);                       // along the rank first, then the file
            else if (gait == Gait.Diagonal && both)
            {
                float step = Mathf.Min(Mathf.Abs(d.x), Mathf.Abs(d.z));
                target = FlatPos + new Vector3(Mathf.Sign(d.x) * step, 0f, Mathf.Sign(d.z) * step);   // along the diagonal
            }
            else if (gait == Gait.Direct && DetourAroundKing) target = AroundKing(target);
            if (DetourAroundKing) target = AroundPieces(target);
            MoveTowards(target, speed, dt);
        }

        /// <summary>
        /// Another piece standing in the way: step around it on the side away from the King instead of shoving into
        /// it (and getting pushed back). Once past it, the piece heads for its target again.
        /// </summary>
        Vector3 AroundPieces(Vector3 target)
        {
            Vector3 pos = FlatPos, to = target - pos;
            float len = to.magnitude;
            if (len < 0.05f || Game == null) return target;
            Vector3 dir = to / len;
            EnemyBase block = null;
            float nearest = float.MaxValue;
            foreach (var o in Game.Enemies)
            {
                if (o == null || o == this || o.IsDead || o.IgnoresCollision) continue;
                Vector3 rel = o.FlatPos - pos;
                float along = Vector3.Dot(rel, dir);
                if (along <= 0.05f || along > Mathf.Min(len + 0.3f, 2.5f)) continue;
                float across = Mathf.Abs(Vector3.Cross(dir, rel).y);
                if (across > Radius + o.Radius + 0.25f) continue;
                if (along < nearest) { nearest = along; block = o; }
            }
            if (block == null) return target;

            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float clear = Radius + block.Radius + 0.45f;
            Vector3 a = block.FlatPos + side * clear, b = block.FlatPos - side * clear;
            Vector3 king = Player != null ? Player.FlatPos : pos;
            return (a - king).sqrMagnitude >= (b - king).sqrMagnitude ? a : b;   // the side farther from the King
        }

        /// <summary>
        /// Walking to a square on the far side of the King: instead of cutting straight through him, curve around him
        /// (keeping about <see cref="KingClearance"/> away) on the side the target lies on.
        /// </summary>
        Vector3 AroundKing(Vector3 target)
        {
            if (Player == null) return target;
            Vector3 k = Player.FlatPos, pos = FlatPos, to = target - pos;
            float len2 = to.sqrMagnitude;
            if (len2 < 0.01f) return target;
            float t = Mathf.Clamp01(Vector3.Dot(k - pos, to) / len2);
            Vector3 closest = pos + to * t;
            if (t <= 0.02f || t >= 0.98f || (closest - k).magnitude >= KingClearance) return target;

            Vector3 radial = pos - k;
            radial.y = 0f;
            if (radial.sqrMagnitude < 0.01f) radial = -to;
            Vector3 r = radial.normalized;
            // Go round on the side the target is on.
            float side = Mathf.Sign(Vector3.Cross(r, target - k).y);
            if (side == 0f) side = 1f;
            Vector3 tangent = Vector3.Cross(Vector3.up, r) * side;
            // Hold the orbit radius: drift out when too close, in when too far.
            float push = Mathf.Clamp((KingClearance + 0.2f - radial.magnitude) * 1.5f, -0.6f, 1.2f);
            return pos + (tangent + r * push).normalized * 1.5f;
        }

        const float KingClearance = 1.7f;
        /// <summary>Lab switch for A/B checks of the detour (on in the game).</summary>
        public static bool DetourAroundKing = true;

        // ---------------------------------------------------------------- attacks

        protected void BeginAttack(AttackPlan p)
        {
            AttacksStarted++;
            shoved.Clear();
            readyFrame = -10;
            DodgedThisAttack = false;
            justDodgesAtStart = Player != null ? Player.JustDodgeCount : 0;
            ClearTelegraph();
            plan = p;
            // Empowered pieces hit harder and strike a touch sooner.
            plan.damage *= damageMult;
            plan.windup *= tempo;
            plan.recover *= tempo;
            plan.windup *= MusouEnemyTuning.WarningMultiplier(this);
            if (MusouEnemyTuning.Enabled)
            {
                plan.radius *= MusouEnemyTuning.HitAreaMultiplier;
                if (plan.kind == AtkKind.Lunge) plan.length *= MusouEnemyTuning.HitAreaMultiplier;
                if (MusouEnemyTuning.ShortDash(this) && plan.kind == AtkKind.Dash)
                    plan.speed *= MusouEnemyTuning.DashSpeedMultiplier;
            }
            atkStart = FlatPos;
            atkHit = false;
            landed = false;
            plan.dir.y = 0f;
            if (plan.dir.sqrMagnitude < 0.001f) plan.dir = transform.forward;
            plan.dir.Normalize();

            switch (plan.kind)
            {
                case AtkKind.Lunge:
                case AtkKind.Dash:
                    float edge = DistanceToEdge(atkStart, plan.dir);
                    plan.length = Mathf.Min(plan.length, edge);
                    // Rooks and bishops stop short of the edge but always run past the King (see ReachToward).
                    bool shortReach = plan.kind == AtkKind.Dash && MusouEnemyTuning.ShortReach(this);
                    if (shortReach) plan.length = Mathf.Min(plan.length, ReachToward(atkStart, plan.dir, edge));
                    // A charge ends on a square's centre (the next one of a chain sets off from a square, as a chess piece);
                    // a shortened one rounds up, so it never stops before the point it was given.
                    if (plan.kind == AtkKind.Dash && plan.length >= 0.5f) plan.length = OnSquare(plan.length, edge, shortReach);
                    if (plan.kind == AtkKind.Dash) plan.active = Mathf.Max(0.12f, plan.length / Mathf.Max(1f, plan.speed));
                    // Pawns keep the classic strip; the line pieces light the board squares along their charge.
                    telegraph = Type == PieceType.Pawn
                        ? Telegraph.Strip(atkStart, plan.dir, plan.length + plan.radius, plan.radius * 2f, plan.windup)
                        : Telegraph.Line(atkStart, plan.dir, plan.length + plan.radius, plan.radius * 2f, plan.windup);
                    break;
                case AtkKind.Leap:
                    plan.target = ClampPoint(plan.target);
                    // Knights show their L route and a ghost on the landing square; the queen just the landing area.
                    telegraph = Type == PieceType.Knight
                        ? Telegraph.Leap(atkStart, plan.target, plan.windup, model, plan.squares)
                        : plan.squares != null ? Telegraph.Squares(plan.squares, plan.windup, BoardSlots.ToSquare(plan.target))
                        : Telegraph.Area(plan.target, plan.radius, plan.windup);
                    break;
                case AtkKind.Slam:
                    telegraph = plan.squares != null
                        ? Telegraph.Squares(plan.squares, plan.windup, MySquare)
                        : Telegraph.Area(atkStart, plan.radius, plan.windup, atkStart);
                    break;
                case AtkKind.Zone:
                    // Lines fill outward from the attacker; the whole-board attack shows its safe squares outlined.
                    telegraph = plan.safe != null
                        ? Telegraph.Purge(plan.squares, plan.safe, plan.windup)
                        : Telegraph.Squares(plan.squares, plan.windup, plan.target.sqrMagnitude > 0f ? BoardSlots.ToSquare(plan.target) : MySquare);
                    break;
            }
            // A piece that warns square by square itself (a sweep) takes the board's warning off.
            if (DrawsOwnTelegraph) ClearTelegraph();
            Enter(EState.Windup);
            Sfx.Play("EN_Windup", transform.position);
            Sfx.Play("EN_Telegraph", plan.kind == AtkKind.Leap ? plan.target : atkStart);
            if (Type == PieceType.Queen && (plan.kind == AtkKind.Slam || plan.kind == AtkKind.Zone)) Sfx.Play("QUEEN_Check_Windup", transform.position);
        }

        /// <summary>
        /// True while the current slam / zone attack lands on its squares by itself during the active phase (the piece
        /// hits the King and flashes the squares as it reaches them) instead of all at once at its end.
        /// </summary>
        protected virtual bool StrikesItself => false;

        /// <summary>True while the current attack draws its own square warnings (none of the usual all-at-once one).</summary>
        protected virtual bool DrawsOwnTelegraph => false;

        /// <summary>Called every wind-up frame with its progress (0–1): lets a piece move while it winds up.</summary>
        protected virtual void OnWindup(float p) { }

        /// <summary>Where the current attack started (a charge that comes back heads here).</summary>
        protected Vector3 AttackOrigin => atkStart;

        // ---------------------------------------------------------------- square sets for the square attacks

        static readonly Vector2Int[] Orthogonal = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        static readonly Vector2Int[] Diagonal = { new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1) };

        /// <summary>A square and its four straight neighbours (the knight's landing).</summary>
        protected static Vector2Int[] CrossOf(Vector2Int c)
        {
            var list = new System.Collections.Generic.List<Vector2Int> { c };
            foreach (var o in Orthogonal) if (BoardSlots.OnBoard(c + o)) list.Add(c + o);
            return list.ToArray();
        }

        /// <summary>The squares up to <paramref name="r"/> away from <paramref name="c"/> (a block), its corners cut if asked.</summary>
        protected static Vector2Int[] BlockOf(Vector2Int c, int r, bool cutCorners = false)
        {
            var list = new System.Collections.Generic.List<Vector2Int> { c };
            for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
            {
                if ((x == 0 && y == 0) || (cutCorners && r > 1 && Mathf.Abs(x) == r && Mathf.Abs(y) == r)) continue;
                var s = c + new Vector2Int(x, y);
                if (BoardSlots.OnBoard(s)) list.Add(s);
            }
            return list.ToArray();
        }

        /// <summary>Every square on the rank and file (<paramref name="straight"/>) and/or the diagonals through <paramref name="c"/>.</summary>
        protected static Vector2Int[] LinesOf(Vector2Int c, bool straight, bool diagonal)
        {
            var list = new System.Collections.Generic.List<Vector2Int> { c };
            void Walk(Vector2Int[] dirs)
            {
                foreach (var d in dirs)
                    for (var s = c + d; BoardSlots.OnBoard(s); s += d) list.Add(s);
            }
            if (straight) Walk(Orthogonal);
            if (diagonal) Walk(Diagonal);
            return list.ToArray();
        }

        /// <summary>One square step along the nearest of the 8 chess directions to <paramref name="dir"/>.</summary>
        protected static Vector2Int StepOf(Vector3 dir)
        {
            Vector3 s = BoardSlots.Snap8(dir);
            return new Vector2Int(Mathf.RoundToInt(s.x), Mathf.RoundToInt(s.z));
        }

        /// <summary>The squares up to <paramref name="reach"/> steps out from <paramref name="c"/> along each of <paramref name="steps"/>.</summary>
        protected static Vector2Int[] RaysOf(Vector2Int c, int reach, params Vector2Int[] steps)
        {
            var list = new System.Collections.Generic.List<Vector2Int> { c };
            foreach (var d in steps)
                for (int k = 1; k <= reach && BoardSlots.OnBoard(c + d * k); k++) list.Add(c + d * k);
            return list.ToArray();
        }

        /// <summary>The four diagonal steps (a bishop's moves).</summary>
        protected static Vector2Int[] DiagonalSteps => Diagonal;

        /// <summary>Distance from a point to the nearest of the squares (0 inside one).</summary>
        float SquaresGap(Vector2Int[] squares, Vector3 p)
        {
            float h = GameManager.TileSize * 0.5f, best = float.MaxValue;
            // Board-square warnings remain conservative; the actual footprint is inset inside each warned tile.
            if (MusouEnemyTuning.Enabled) h *= MusouEnemyTuning.HitAreaMultiplier;
            foreach (var s in squares)
            {
                Vector3 c = BoardSlots.Center(s);
                float dx = Mathf.Max(0f, Mathf.Abs(p.x - c.x) - h), dz = Mathf.Max(0f, Mathf.Abs(p.z - c.z) - h);
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>Direction from a point to the nearest square not in the set.</summary>
        static Vector3 SafeDirection(Vector2Int[] squares, Vector3 p)
        {
            var hit = new System.Collections.Generic.HashSet<Vector2Int>(squares);
            Vector3 best = Vector3.zero;
            float bestD = float.MaxValue;
            for (int x = 0; x < BoardSlots.Size; x++)
            for (int y = 0; y < BoardSlots.Size; y++)
            {
                var s = new Vector2Int(x, y);
                if (hit.Contains(s)) continue;
                Vector3 d = BoardSlots.Center(s) - p;
                d.y = 0f;
                if (d.sqrMagnitude < bestD) { bestD = d.sqrMagnitude; best = d; }
            }
            return best.sqrMagnitude > 0.0001f ? best.normalized : Vector3.forward;
        }

        // Sound ids (Docs/Sound/sounds.json) for this piece's attack release and landing (a boss may pick its own).
        protected virtual string ReleaseSfx => (Type, plan.kind) switch
        {
            (PieceType.Pawn, _) => "PAWN_Thrust",
            (PieceType.Knight, AtkKind.Leap) => "KNIGHT_Leap",
            (PieceType.Bishop, _) => "BISHOP_Charge",
            (PieceType.Rook, AtkKind.Dash) => "ROOK_Ram",
            (PieceType.Queen, AtkKind.Dash) => "QUEEN_Dash",
            (PieceType.Queen, AtkKind.Leap) => "QUEEN_Leap",
            _ => null,
        };

        protected virtual string LandSfx => (Type, plan.kind) switch
        {
            (PieceType.Knight, AtkKind.Leap) => "KNIGHT_Land",
            (PieceType.Queen, AtkKind.Leap) => "QUEEN_Land",
            (PieceType.Rook, AtkKind.Slam) => "ROOK_Slam",
            (PieceType.Queen, AtkKind.Slam) => "QUEEN_Check_Slam",
            (PieceType.Queen, AtkKind.Zone) => "QUEEN_Check_Slam",
            (_, AtkKind.Zone) => "ROOK_Slam",
            _ => null,
        };

        void UpdateWindup()
        {
            float p = Mathf.Clamp01(stateTime / plan.windup);

            if (plan.kind == AtkKind.Lunge && p < plan.trackUntil)
            {
                Vector3 to = ToPlayer;
                if (to.sqrMagnitude > 0.01f) plan.dir = to.normalized;
                telegraph.SetLine(atkStart, plan.dir, plan.length + plan.radius, plan.radius * 2f);
            }

            Vector3 faceDir = plan.kind == AtkKind.Leap ? plan.target - FlatPos : plan.dir;
            if (plan.kind != AtkKind.Slam && plan.kind != AtkKind.Zone) FaceTowards(faceDir, 720f);
            else FaceTowards(ToPlayer, 200f);

            SyncTelegraph();
            // Ramp a red glow, then a bright "glint" for the perfect dodge's window before the attack lands.
            SyncGlow(p);

            switch (plan.kind)
            {
                case AtkKind.Slam:
                case AtkKind.Zone:
                    modelY = Mathf.Sin(p * Mathf.PI * 0.5f) * 1.2f;
                    break;
                case AtkKind.Leap when plan.startLift > 0f:
                    modelY = plan.startLift;
                    break;
                case AtkKind.Leap:
                    squash = 1f - 0.18f * p;
                    break;
                default:
                    modelTilt = Quaternion.Euler(-14f * p, 0f, 0f);
                    squash = 1f - 0.08f * p;
                    break;
            }
            OnWindup(p);

            if (p >= 1f)
            {
                // The warning stays up until the attack reaches the King (see UpdateAttack).
                Enter(EState.Attack);
                // The piece leaves its square (a slam or square strike stays put): free the slot for the others.
                if (plan.kind != AtkKind.Slam && plan.kind != AtkKind.Zone) BoardSlots.Release(this);
                Sfx.Play(ReleaseSfx, transform.position);
            }
        }

        void UpdateAttack()
        {
            float t = stateTime;
            float p = Mathf.Clamp01(t / plan.active);

            switch (plan.kind)
            {
                case AtkKind.Lunge:
                case AtkKind.Dash:
                {
                    // A lunge (the pawn's thrust) gathers, darts and settles (smoothstep), so its reach is readable.
                    float e = plan.kind == AtkKind.Lunge ? p * p * (3f - 2f * p) : p;
                    transform.position = atkStart + plan.dir * (plan.length * e);
                    modelTilt = Quaternion.Euler(16f, 0f, 0f);
                    TryHitPlayer(FlatPos, plan.radius);
                    if (Type == PieceType.Rook && plan.kind == AtkKind.Dash) ShovePawns();
                    if (plan.kind == AtkKind.Dash && Random.value < 0.5f)
                        Effects.Sparks(transform.position + Vector3.up * 0.1f, new Color(0.6f, 0.1f, 0.05f), 1, 2f);
                    if (p >= 1f) FinishAttack();
                    break;
                }
                case AtkKind.Leap:
                    if (t < plan.active)
                    {
                        transform.position = Vector3.Lerp(atkStart, plan.target, p);
                        modelY = Mathf.Lerp(plan.startLift, 0f, p) + Mathf.Sin(p * Mathf.PI) * 2.8f;
                        modelTilt = Quaternion.Euler(Mathf.Lerp(-25f, 25f, p), 0f, 0f);
                    }
                    else
                    {
                        if (!landed)
                        {
                            landed = true;
                            OffBoard = false;   // back on the board
                            transform.position = plan.target;
                            Sfx.Play(LandSfx, plan.target);
                            // A landing (knight, queen): a black square ring at the centre and a flare on each struck
                            // square; a knight's leaves no cracks.
                            bool knight = Type == PieceType.Knight;
                            Vfx.GroundImpact(plan.target, plan.radius, 0.9f, hostile: true, cracks: !knight, ring: ImpactRing,
                                ringSize: ImpactRingSize(plan.target));
                            if (plan.squares != null) SquareImpacts(plan.squares, 0.6f);
                            Game.Rig.Shake(0.25f);
                        }
                        squash = 0.8f;
                        TryHitPlayer(plan.target, plan.radius);
                        if (t >= plan.active + 0.08f) FinishAttack();
                    }
                    break;
                case AtkKind.Slam:
                case AtkKind.Zone:
                    modelY = Mathf.Lerp(1.2f, 0f, p * p);
                    if (p >= 1f)
                    {
                        // A piece that strikes its squares itself during the active phase (a sweeping arm) only ends it here.
                        if (StrikesItself)
                        {
                            if (t >= plan.active + 0.1f) FinishAttack();
                            break;
                        }
                        // A phantom zone (no damage of its own) only ends: its phantoms do the striking.
                        if (!landed && plan.damage > 0f)
                        {
                            if (plan.kind == AtkKind.Slam)
                                Vfx.GroundImpact(atkStart, plan.radius, 1.1f, hostile: true, ring: ImpactRing, ringSize: ImpactRingSize(atkStart));
                            if (plan.squares != null) SquareImpacts(plan.squares, plan.kind == AtkKind.Zone ? 1f : 0.6f);
                            Sfx.Play(LandSfx, atkStart);
                            Game.Rig.Shake(plan.safe != null ? 0.8f : 0.4f);
                        }
                        landed = true;
                        squash = 0.75f;
                        TryHitPlayer(atkStart, plan.radius);
                        if (t >= plan.active + 0.1f) FinishAttack();
                    }
                    break;
            }

            // The warning stays up until the attack reaches the King (or is over), then goes.
            if (state != EState.Attack || TimeToImpact <= 0f) ClearTelegraph();
            else
            {
                SyncTelegraph();
                SyncGlow(1f);
            }
        }

        /// <summary>The warning's fill (full when the attack lands) and its white cues, timed on <see cref="TimeToImpact"/>.</summary>
        void SyncTelegraph()
        {
            if (telegraph == null) return;
            float tti = TimeToImpact;
            if (float.IsInfinity(tti)) return;
            float elapsed = state == EState.Windup ? stateTime : plan.windup + stateTime;
            telegraph.SetTiming(elapsed / Mathf.Max(0.01f, elapsed + tti), tti);
        }

        /// <summary>
        /// The big ring at the centre of a landing or slam: the knight's, queen's and rook's in the colour of the dark ripple
        /// a piece makes when set down (the Chess Megatron, made as a pawn, keeps the default ember).
        /// </summary>
        Color? ImpactRing => Type == PieceType.Knight || Type == PieceType.Queen || Type == PieceType.Rook ? Effects.Onyx : (Color?)null;

        /// <summary>
        /// Half-width of that ring: it outlines the attack's reach — the struck squares' outer edge around
        /// <paramref name="center"/> (a cross or block of squares), or the attack's radius when it strikes no squares.
        /// </summary>
        float ImpactRingSize(Vector3 center)
        {
            if (plan.squares == null || plan.squares.Length == 0) return plan.radius;
            float half = 0f;
            foreach (var s in plan.squares)
            {
                Vector3 d = BoardSlots.Center(s) - center;
                half = Mathf.Max(half, Mathf.Abs(d.x), Mathf.Abs(d.z));
            }
            return half + GameManager.TileSize * 0.5f;
        }

        /// <summary>The piece's red wind-up glow (<paramref name="windupProgress"/>), with a bright glint for the perfect dodge's window.</summary>
        void SyncGlow(float windupProgress)
        {
            float tti = TimeToImpact;
            bool now = tti >= Telegraph.PerfectFrom && tti <= PlayerController.JustWindowAgainst(this) + Telegraph.ReactionLead;
            SetGlow(now ? WindupGlow * 0.9f : WindupGlow * (Mathf.Clamp01(windupProgress) * 0.6f));
        }

        /// <summary>Each struck square flares (a square ring and embers). Nothing is left where the King stands.</summary>
        void SquareImpacts(Vector2Int[] squares, float strength)
        {
            float tile = GameManager.TileSize;
            foreach (var s in squares)
            {
                Vector3 c = BoardSlots.Center(s);
                SquareRingFx.Spawn(c, tile * 0.55f, Vfx.Ember, 0.35f, 0f);
                if (squares.Length <= 24 || Random.value < 24f / squares.Length)
                    Effects.Sparks(c + Vector3.up * 0.15f, new Color(0.7f, 0.12f, 0.05f), Mathf.RoundToInt(4 * strength) + 1, 3f);
            }
        }

        void FinishAttack()
        {
            // A rook ram that ran all the way into the board's edge (not a feint, which stays put).
            if (Type == PieceType.Rook && plan.kind == AtkKind.Dash && plan.length > 0.5f && DistanceToEdge(FlatPos, plan.dir) < 0.5f)
                Sfx.Play("ROOK_WallHit", transform.position);
            SetGlow(Color.black);
            Enter(EState.Recover);
            OnAttackFinished();
        }

        void TryHitPlayer(Vector3 center, float radius)
        {
            // Feints, phantom zones and a knight's escape strike nothing (and give no perfect dodge).
            if (atkHit || plan.damage <= 0f || Player == null || Player.IsDead) return;
            Vector3 d = Player.FlatPos - new Vector3(center.x, 0f, center.z);
            // Gap between the King's centre and the strike's edge (a knight's landing, a zone: the squares it strikes).
            bool bySquares = plan.squares != null && plan.kind != AtkKind.Lunge && plan.kind != AtkKind.Dash;
            float gap = bySquares ? SquaresGap(plan.squares, Player.FlatPos) : d.magnitude - radius;
            if (gap <= Player.Radius) atkHit = Player.TakeHitFrom(this, plan.damage, plan.poise);
            // A near miss still counts for a perfect dodge (rolling out of the hit at the last moment).
            else if (gap <= Player.Radius + PlayerController.NearMissMarginAgainst(this)) Player.NotifyNearMiss(this);
        }

        void ClearTelegraph()
        {
            if (telegraph != null) telegraph.Release();
            telegraph = null;
        }

        // ---------------------------------------------------------------- grab / throw (King's Royal Throw)

        float grabTilt, grabLift, launchHeight, launchVy, launchSpin, launchDamage;
        bool launchCrit;   // the landing damage is a critical hit (shown as one)
        float launchStagger;   // stagger dealt when it crashes down (the Royal Throw)
        System.Action<EnemyBase, Vector3> launchLand;   // the thrower deals the landing damage itself (piece, blow source)
        Vector3 launchVelocity;
        bool wallHit;
        readonly System.Collections.Generic.HashSet<EnemyBase> launchHits = new System.Collections.Generic.HashSet<EnemyBase>();

        public bool CanBeGrabbed => !IsDead && !OffBoard && state != EState.Spawning && state != EState.Launched;

        public void BeginGrab()
        {
            if (ImmovableByPlayer) return;
            BoardSlots.Release(this);
            ClearTelegraph();
            SetGlow(Color.black);
            grabTilt = 0f;
            grabLift = 0f;
            Enter(EState.Grabbed);
        }

        /// <summary>Called every frame by the King while swinging this piece around.</summary>
        public void SetGrabbedPose(Vector3 position, Vector3 outward, float tilt, float lift)
        {
            transform.position = new Vector3(position.x, 0f, position.z);
            outward.y = 0f;
            if (outward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(outward);
            grabTilt = tilt;
            grabLift = lift;
        }

        /// <summary>Throws the piece: it flies, bowls over other pieces, slams walls and takes damage on landing.</summary>
        /// <param name="onLand">The thrower's own landing blow (piece, source), used instead of <paramref name="landingDamage"/>.</param>
        public void Launch(Vector3 direction, float speed, float upSpeed, float landingDamage, bool critical = false, float landingStagger = 0f,
            System.Action<EnemyBase, Vector3> onLand = null)
        {
            if (ImmovableByPlayer) return;
            launchStagger = landingStagger;
            launchLand = onLand;
            direction.y = 0f;
            launchVelocity = direction.normalized * speed;
            launchHeight = Mathf.Max(grabLift, 0.3f);
            launchVy = upSpeed;
            launchDamage = landingDamage;
            launchCrit = critical;
            launchSpin = grabTilt;
            wallHit = false;
            launchHits.Clear();
            launchHits.Add(this);
            if (launchVelocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(launchVelocity);
            Enter(EState.Launched);
        }

        void UpdateLaunched(float dt)
        {
            Vector3 p = transform.position + launchVelocity * dt;
            float h = GameManager.PlayableHalf;
            if (!wallHit && (Mathf.Abs(p.x) > h || Mathf.Abs(p.z) > h))
            {
                // The board's barrier: the piece strikes it, the barrier ripples where it was hit and throws the piece back a little.
                wallHit = true;
                bool xSide = Mathf.Abs(p.x) - h >= Mathf.Abs(p.z) - h;
                Vector3 inward = xSide ? new Vector3(-Mathf.Sign(p.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(p.z));
                p = new Vector3(Mathf.Clamp(p.x, -h, h), p.y, Mathf.Clamp(p.z, -h, h));
                float edge = Mathf.Min(GameManager.BoardHalf, h + Radius * 0.6f);
                Vector3 contact = xSide ? new Vector3(-inward.x * edge, 0f, p.z) : new Vector3(p.x, 0f, -inward.z * edge);
                float into = Mathf.Abs(Vector3.Dot(launchVelocity, inward));
                Vector3 along = launchVelocity + inward * Vector3.Dot(launchVelocity, -inward);   // the part parallel to the edge
                launchVelocity = inward * (into * 0.22f) + (along - inward * Vector3.Dot(along, inward)) * 0.3f;
                launchVy = Mathf.Max(launchVy, 1.5f);   // a small hop off the barrier before it drops
                BarrierFx.Spawn(contact + Vector3.up * launchHeight, inward, Mathf.Clamp(into / 17f, 0.7f, 1.2f));
                Sfx.Play("IMP_BoardRipple", contact);
                Sfx.Play("HIT_Armor", contact + Vector3.up * launchHeight);
                Game.Rig.Shake(0.35f);
            }
            transform.position = p;

            launchHeight += launchVy * dt;
            launchVy -= 24f * dt;
            launchSpin += 900f * dt;
            modelY = Mathf.Max(0f, launchHeight);
            modelTilt = Quaternion.Euler(launchSpin, 0f, 0f);

            // Bowl over any piece in the flight path.
            foreach (var e in Game.Enemies)
            {
                if (e == null || e.IsDead || launchHits.Contains(e)) continue;
                if ((e.FlatPos - FlatPos).magnitude > Radius + e.Radius + 0.4f) continue;
                launchHits.Add(e);
                // In 무쌍, a thrown piece is a counter: its collision bypasses the ordinary posture budget.
                if (e.TakeHit(22f, 45f, transform.position, Game.IsEndless, Game.IsEndless))
                {
                    Game.ReportDamage(e, 22f);
                    Sfx.Play("HIT_Heavy", e.transform.position + Vector3.up);
                    Effects.Sparks(e.transform.position + Vector3.up, Vfx.Accent, 12, 6f);
                    Game.Rig.Shake(0.25f);
                }
            }

            if (launchHeight <= 0f && launchVy < 0f)
            {
                modelY = 0f;
                // A piece that slammed into the edge just drops: no cracks in the board there.
                Vfx.GroundImpact(FlatPos, 2f, 1f, cracks: !wallHit);
                AimFallAwayFromKing();
                Sfx.Play("THR_Land", transform.position);
                Game.Rig.Shake(0.4f);
                // Crash down and lie on the board before getting up (damage only, no stagger reaction).
                Enter(EState.Getup);
                Vector3 crashFrom = transform.position - launchVelocity;
                if (launchLand != null)
                {
                    var land = launchLand;
                    launchLand = null;
                    land(this, crashFrom);
                }
                else if (TakeHit(launchDamage, 0f, crashFrom)) Game.ReportDamage(this, launchDamage, launchCrit);
                // The crash is the Royal Throw's counter blow: it breaks a piece that was exposed.
                if (!IsDead && launchStagger > 0f) AddStagger(launchStagger, transform.position - launchVelocity, false, true);
            }
        }

        // ---------------------------------------------------------------- damage / death

        public override bool TakeHit(float damage, float poiseDamage, Vector3 source) => TakeHit(damage, poiseDamage, source, false);

        /// <param name="breaker">A heavy attack or a counter: in the two-stage posture it breaks an exposed target.</param>
        public bool TakeHit(float damage, float poiseDamage, Vector3 source, bool breaker, bool priorityPosture = false)
        {
            if (IsDead || OffBoard || state == EState.Spawning) return false;
            if (!IsFormationGimmick) EndFormationMotion();

            if (IsExposed) damage *= Balance.D.twoStage.vulnerableDamageMultiplier;
            else if (TwoStage && IsStunned) damage *= Balance.D.twoStage.stunnedDamageMultiplier;
            hitFrame = Time.frameCount;
            Health -= damage;
            LastHitTime = Time.time;
            Flash(HitFlash, 0.1f);
            lastHitDamage = damage;

            if (Health <= 0f)
            {
                Health = 0f;
                Die(source);
                return true;
            }

            // Being swung, thrown or getting up: damage only, no reaction. The gimmick rooks of the 무쌍 patterns never react
            // either (no reel, flinch, posture or stagger: only the hit flash and cracks show).
            if (state == EState.Grabbed || state == EState.Launched || state == EState.Getup || IsFormationGimmick) return true;

            // Airborne (or about to be popped up): a big snap-back and twist; on the ground a smaller one.
            Reel(state == EState.Airborne || (stagger != null && stagger.Vulnerable) ? 1f : 0.55f);

            if (stagger != null)
            {
                // Super armor from wind-up through the end of the hit; recovery is unarmored (punish window) — except the
                // short pause between the charges of a chain, which runs on to its end whatever the King does.
                bool superArmor = state == EState.Windup || state == EState.Attack || (state == EState.Recover && ChainGoesOn);
                var reaction = stagger.OnHit(poiseDamage, superArmor, state == EState.Airborne, breaker);
                if (stagger.JustBroke) { BreakStun(source, true); return true; }
                if (stagger.JustBecameExposed) { VulnerableBurst(); damageFx?.Expose(source); }   // exposed: it keeps acting, only the signal shows
                else if (stagger.JustBecameVulnerable) BreakGuard();
                else if (superArmor && reaction == StaggerController.Reaction.None) Sfx.Play("HIT_Armor", transform.position + Vector3.up);
                if (reaction == StaggerController.Reaction.Launch) LaunchUp(source);
                else if (reaction == StaggerController.Reaction.Flinch) Flinch(source, stagger.Profile.flinchDuration);
                else if (reaction == StaggerController.Reaction.Push) PushBack(source);
                return true;
            }

            if (TwoStage)
            {
                // 무쌍 bosses: the posture drains at least PostureLead × as fast as the health (a share of the blow's damage),
                // so it always breaks before the health runs out, however strong the King's build.
                float drain = Mathf.Max(LimitOrdinaryPosture(poiseDamage, priorityPosture), LinkedPosture(damage));
                BossHit(drain, source, breaker);
                return true;
            }

            // Bosses: classic poise (separate from the stagger system), untouched while stunned and just after.
            if (!PoiseLocked)
            {
                poise -= poiseDamage;
                PoiseTaken();
            }
            bool armored = hyperArmor && (state == EState.Attack || state == EState.Windup);
            if (poise <= 0f && !armored)
            {
                BossStun(source);
                Effects.Sparks(transform.position + Vector3.up * 1.5f, new Color(1f, 0.9f, 0.4f), 8, 3f);
            }
            else if (state == EState.Move)
            {
                Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
                if (away.sqrMagnitude > 0.001f && !ImmovableByPlayer) transform.position += away.normalized * hitShove;
            }
            return true;
        }

        // ---------------------------------------------------------------- stagger reactions

        static readonly Color VulnerableColor = new Color(1f, 0.98f, 0.94f);
        const float AirGravity = 22f, GetupLie = 0.45f, GetupRise = 0.4f, ForcedLaunchLie = 0.9f;
        // Launch / juggle tuning: a Vulnerable hit pops the piece a little, the heavy launcher sends it high, and air hits
        // keep it up with shrinking boosts (capped) plus a brief hover so the combo can follow.
        const float VulnerablePopScale = 0.6f, ForcedLaunchScale = 1.15f;
        const float JuggleLift = 4.6f, JuggleFalloff = 0.85f, JuggleCeiling = 2.6f, JuggleHover = 0.12f;
        static int MaxJuggleHits => Balance.D.juggle.maxHits;
        float airHover;  // seconds of reduced gravity after a juggle hit
        float bonusLie;  // extra time lying down after a forced launch

        /// <summary>Cancels whatever the piece was doing (attack, telegraph, glow) — frees its attack token too.</summary>
        void CancelAction()
        {
            ClearTelegraph();
            SetGlow(Color.black);
        }

        void Flinch(Vector3 source, float duration)
        {
            AimFallAwayFromKing();
            Sfx.Play(IsBoss ? "QUEEN_Stagger" : "STG_Flinch", transform.position);
            CancelAction();
            currentStagger = duration;
            Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
            flinchPush = away.sqrMagnitude > 0.001f && !ImmovableByPlayer ? away.normalized * 2.5f : Vector3.zero;
            Enter(EState.Stagger);
        }

        /// <summary>
        /// Heavy launcher: pops a non-boss piece into the air whatever its gauge or armor, and keeps it down a while longer
        /// after it lands (neutralized). Bosses shrug it off.
        /// </summary>
        public void ForceLaunch(Vector3 source)
        {
            if (stagger == null || IsDead) return;
            if (state == EState.Spawning || state == EState.Grabbed || state == EState.Launched) return;
            bonusLie = ForcedLaunchLie;
            if (state != EState.Airborne) LaunchUp(source, true);
        }

        /// <summary>
        /// Knock the piece into the air. A Vulnerable piece only pops up a little; the heavy launcher sends it high.
        /// Hits while airborne juggle it: each one gives a small, shrinking lift (and a gentle hover at the top) so the
        /// piece stays up a bit longer, up to <see cref="MaxJuggleHits"/> boosts — after that it just falls.
        /// </summary>
        void LaunchUp(Vector3 source, bool forced = false)
        {
            if (ImmovableByPlayer) return;
            AimFallAwayFromKing();
            CancelAction();
            bool alreadyAirborne = state == EState.Airborne;
            Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
            if (!alreadyAirborne)
            {
                airHits = 0;
                Sfx.Play(forced ? "STG_Launch" : "STG_Pop", transform.position);
                airHeight = 0f;
                airHover = 0f;
                airVy = stagger.Profile.launchForce * (forced ? ForcedLaunchScale : VulnerablePopScale);
                airKnock = away.sqrMagnitude > 0.001f ? away.normalized * (forced ? 2.2f : 1.4f) : Vector3.zero;
            }
            else if (airHits < MaxJuggleHits)
            {
                Sfx.Play("STG_Juggle", transform.position + Vector3.up * (airHeight + 0.8f));
                // Juggle: a small boost that shrinks per hit and lifts less the higher the piece already is.
                float height = Mathf.Clamp01(1f - airHeight / JuggleCeiling);
                float boost = JuggleLift * Mathf.Pow(JuggleFalloff, airHits) * (0.35f + 0.65f * height);
                airVy = Mathf.Max(airVy, boost);
                airHover = JuggleHover;
                airKnock = away.sqrMagnitude > 0.001f ? away.normalized * 0.5f : Vector3.zero;  // stay in reach
            }
            airHits++;
            Enter(EState.Airborne);
            Effects.Sparks(transform.position + Vector3.up * (airHeight + 1f), VulnerableColor, 10, 5f);
            if (!alreadyAirborne)
            {
                GroundDiamond(forced ? 1.2f : 0.8f, 0.3f);
                // A blow already plays its own hit effect: the launch slash only marks launches without one.
                if (!StruckThisFrame)
                    Vfx.Slash(SlashFxKind.SlashBVertical, transform.position + Vector3.up * 0.8f, Quaternion.LookRotation(airKnock.sqrMagnitude > 0.01f ? airKnock : transform.forward),
                        forced ? 1.1f : 0.75f, Vfx.Accent);
            }
        }

        void UpdateAirborne(float dt)
        {
            airHeight += airVy * dt;
            // Brief hover after a juggle hit: gravity eases off so the piece hangs at the top of its pop.
            float gravity = airHover > 0f ? AirGravity * 0.35f : AirGravity;
            airHover -= dt;
            airVy -= gravity * dt;
            transform.position += airKnock * dt;
            airKnock = Vector3.Lerp(airKnock, Vector3.zero, 1f - Mathf.Exp(-2f * dt));
            modelY = Mathf.Max(0f, airHeight);
            // Tumble backwards while in the air.
            modelTilt = FallTilt(Mathf.Clamp(25f + 40f * airHits - airVy * 4f, 0f, 110f));

            if (airHeight <= 0f && airVy < 0f)
            {
                modelY = 0f;
                GroundDiamond(1.4f, 0.35f);
                Sfx.Play("STG_AirLand", transform.position);
                Effects.Sparks(transform.position + Vector3.up * 0.2f, new Color(0.6f, 0.55f, 0.5f), 8, 3f);
                Enter(EState.Getup);
            }
        }

        // Falls, reels and knock-downs always tip the piece away from the King: tilting about this axis (in the piece's
        // own space, set when it is struck) moves the top away from him.
        Vector3 fallAxis = Vector3.left;

        void AimFallAwayFromKing()
        {
            Vector3 away = Player != null ? FlatPos - Player.FlatPos : -transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
            Vector3 local = transform.InverseTransformDirection(away.normalized);
            local.y = 0f;
            if (local.sqrMagnitude < 0.0001f) local = Vector3.back;
            fallAxis = Vector3.Cross(Vector3.up, local.normalized);
        }

        /// <summary>Tilts the top <paramref name="degrees"/> away from the King (see <see cref="AimFallAwayFromKing"/>).</summary>
        Quaternion FallTilt(float degrees) => Quaternion.AngleAxis(degrees, fallAxis);

        // One hit, one set of effects: a heavy that also breaks the guard and launches would otherwise stack them.
        int hitFrame = -1, diamondFrame = -1;
        bool StruckThisFrame => hitFrame == Time.frameCount;

        /// <summary>Expanding hollow white diamond on the board under the piece (at most one per frame).</summary>
        void GroundDiamond(float radius, float duration)
        {
            if (diamondFrame == Time.frameCount) return;
            diamondFrame = Time.frameCount;
            SquareRingFx.Spawn(FlatPos, radius, VulnerableColor, duration, 45f);
        }

        /// <summary>Kicks the hit reel: the top snaps back away from the King and twists (stronger in the air).</summary>
        void Reel(float strength)
        {
            AimFallAwayFromKing();
            reelPitchVel += 950f * strength;
            reelYawVel += Random.Range(-1f, 1f) * 800f * strength;
        }

        /// <summary>An extra hit reel from an effect (a heavy projectile's impact): the top snaps back away from the King.</summary>
        public void HitReel(float strength)
        {
            if (!IsDead && strength > 0f) Reel(strength);
        }

        float hitFreezeUntil, hitFreezeLength;
        Vector3 hitFreezeBase, hitFreezeDir;

        /// <summary>
        /// A local hit-stop (the world keeps going): this piece alone holds still for <paramref name="seconds"/>, shuddering
        /// along <paramref name="direction"/>; its knockback and reel play out when it lets go. Ignored while dead or spawning.
        /// </summary>
        public void HitFreeze(float seconds, Vector3 direction)
        {
            if (IsDead || state == EState.Spawning || seconds <= 0f) return;
            if (Time.time >= hitFreezeUntil) hitFreezeBase = model.localPosition;
            hitFreezeLength = seconds;
            hitFreezeUntil = Mathf.Max(hitFreezeUntil, Time.time + seconds);
            Vector3 local = transform.InverseTransformDirection(new Vector3(direction.x, 0f, direction.z));
            hitFreezeDir = local.sqrMagnitude > 1e-6f ? local.normalized : Vector3.forward;
        }

        /// <summary>Damped springs that bring the reel back upright.</summary>
        void UpdateReel(float dt)
        {
            const float Stiffness = 260f, Damping = 19f;
            dt = Mathf.Min(dt, 0.05f);
            reelPitchVel += (-Stiffness * reelPitch - Damping * reelPitchVel) * dt;
            reelPitch += reelPitchVel * dt;
            reelYawVel += (-Stiffness * reelYaw - Damping * reelYawVel) * dt;
            reelYaw += reelYawVel * dt;
        }

        /// <summary>
        /// A rook's ram shoulders pawns out of its way: any pawn just ahead on the line is knocked aside (to the side
        /// it stands on) and the rook keeps charging.
        /// </summary>
        void ShovePawns()
        {
            Vector3 side = Vector3.Cross(Vector3.up, plan.dir);
            foreach (var e in Game.Enemies)
            {
                if (e == null || e == this || e.GetType() != typeof(PawnEnemy) || shoved.Contains(e)) continue;
                Vector3 rel = e.FlatPos - FlatPos;
                float along = Vector3.Dot(rel, plan.dir), across = Vector3.Dot(rel, side);
                if (along < -0.3f || along > Radius + e.Radius + 1.2f || Mathf.Abs(across) > plan.radius + e.Radius + 0.3f) continue;
                shoved.Add(e);
                float s = Mathf.Abs(across) > 0.05f ? Mathf.Sign(across) : (Random.value < 0.5f ? -1f : 1f);
                e.Shove(side * (s * 16f) + plan.dir * 3f);
            }
        }

        /// <summary>Knocked aside (by a charging rook, an item's knock-back): cancels what it was doing and slides off with a stagger.</summary>
        /// <param name="stagger">Seconds it stays staggered.</param>
        public void Shove(Vector3 push, float stagger = 0.45f)
        {
            if (IsDead || ImmovableByPlayer || state == EState.Spawning || state == EState.Grabbed || state == EState.Launched ||
                state == EState.Airborne || state == EState.Getup) return;
            CancelAction();
            BoardSlots.Release(this);
            AimFallAwayFromKing();
            flinchPush = push;
            currentStagger = stagger;
            Enter(EState.Stagger);
            Reel(0.8f);
            Effects.Sparks(transform.position + Vector3.up * 0.6f, new Color(0.6f, 0.55f, 0.5f), 8, 4f);
            Sfx.Play("STG_Flinch", transform.position);
        }

        /// <summary>
        /// Lie on the board, then spring back up like a jump (the piece pops off the floor while it swings upright and
        /// lands with a squash). Getting up resets the gauge.
        /// </summary>
        void UpdateGetup()
        {
            float lieTime = GetupLie + bonusLie;
            // Knocked down with the guard broken: it stays down until the gauge recovers, then gets up.
            if (IsVulnerable && stateTime > lieTime) stateTime = lieTime;
            float t = stateTime;
            if (t >= lieTime && t - Time.deltaTime < lieTime) Sfx.Play("STG_Getup", transform.position);
            if (t < lieTime)
            {
                modelTilt = FallTilt(85f);
            }
            else
            {
                float p = Mathf.Clamp01((t - lieTime) / GetupRise);
                float upright = PoseTrack.Curve(Ease.Out, Mathf.Clamp01(p / 0.6f));
                modelTilt = FallTilt(85f * (1f - upright));
                modelY = Mathf.Sin(p * Mathf.PI) * 0.75f;
                if (p > 0.8f) squash = Mathf.Lerp(0.8f, 1f, (p - 0.8f) / 0.2f);
            }
            if (t >= lieTime + GetupRise)
            {
                bonusLie = 0f;
                stagger?.ResetGauge();
                airHits = 0;
                Enter(EState.Move);
                cooldown = Mathf.Max(cooldown, 0.6f);
            }
        }

        /// <summary>The guard just broke: whatever it was doing (even mid-attack) stops, and the burst shows it.</summary>
        void BreakGuard()
        {
            if (state == EState.Windup || state == EState.Attack || state == EState.Recover)
            {
                CancelAction();
                Enter(EState.Move);
            }
            VulnerableBurst();
        }

        /// <summary>The gauge just filled: hidden gauge, so make Vulnerable obvious with a burst.</summary>
        void VulnerableBurst()
        {
            ExposedAt = Time.unscaledTime;
            Sfx.Play("STG_Vulnerable", transform.position + Vector3.up * modelHeight);
            StartVulnerableLoop();
            FlashAfter(VulnerableFlash, 0.2f);   // after the struck flash, so both read
            GroundDiamond(1.6f, 0.35f);
            // Always shown, even on top of the hit effect: it is the guard-break signal.
            Vfx.Burst(SlashFxKind.SlashC, transform.position + Vector3.up * (modelHeight + 0.2f), Quaternion.identity, 0.9f, VulnerableColor, "flare", "spark");
            Effects.Sparks(transform.position + Vector3.up * 2f, VulnerableColor, 16, 4f);
            Game.Rig.Shake(0.15f);
        }

        /// <summary>STG_Vulnerable_Loop over the piece while it is exposed or stunned (stopped when that ends, or it dies).</summary>
        bool vulnerableLoop;

        void StartVulnerableLoop()
        {
            if (vulnerableLoop) return;
            vulnerableLoop = true;
            Sfx.Play("STG_Vulnerable_Loop", transform.position + Vector3.up * modelHeight);
        }

        void StopVulnerableLoop()
        {
            if (!vulnerableLoop) return;
            vulnerableLoop = false;
            Sfx.Stop("STG_Vulnerable_Loop", transform.position);
        }

        /// <summary>While Vulnerable: dizzy wobble (the swirl over the head is the Dizzy effect, see UpdateDizzy).</summary>
        void AnimateVulnerable(float dt)
        {
            float w = Time.time * 9f;
            vulnWobble = Quaternion.Euler(Mathf.Sin(w) * 7f, 0f, Mathf.Cos(w) * 7f);
        }

        /// <summary>
        /// Adds stagger without a hit reaction — the Royal Throw's crash landing. Regular pieces fill their gauge (and
        /// break into Vulnerable when it's full; two-stage: they are only exposed); the boss loses poise and staggers when
        /// it's gone. <paramref name="breaks"/> stuns the target outright (the Stalemate).
        /// </summary>
        /// <param name="breaker">A counter's blow: it breaks an exposed piece (two-stage), with the break damage.</param>
        public void AddStagger(float amount, Vector3 source, bool breaks = false, bool breaker = false)
        {
            if (IsDead || amount <= 0f) return;
            if (stagger != null)
            {
                if (breaker && stagger.Exposed)
                {
                    stagger.ForceBreak();
                    if (stagger.JustBroke) BreakStun(source, true);
                    return;
                }
                if (breaks)
                {
                    stagger.ForceBreak();
                    if (stagger.JustBroke) BreakStun(source, false);
                    else if (stagger.JustBecameVulnerable) BreakGuard();
                    return;
                }
                if (stagger.Add(amount))
                {
                    if (stagger.JustBecameExposed) { VulnerableBurst(); damageFx?.Expose(source); }
                    else BreakGuard();
                }
                return;
            }
            if (PoiseLocked) return;
            if (TwoStage)
            {
                // Item force-stuns cannot skip the boss's two stages in 무쌍; their drain shares the ordinary budget.
                if (breaks && !MusouBoss) { BossBreak(source, false); return; }
                if (MusouBoss && breaker && bossExposedTimer > 0f) { BossHit(amount, source, true); return; }
                if (bossExposedTimer > 0f) return;
                poise -= LimitOrdinaryPosture(amount, breaker);
                PoiseTaken();
                if (poise <= 0f) BossExpose(source);
                return;
            }
            poise -= amount;
            PoiseTaken();
            if (poise > 0f) return;
            BossStun(source);
        }

        /// <summary>The boss's poise took damage: its refill waits again, and the fast refill waits longer still.</summary>
        void PoiseTaken()
        {
            poiseRegenTimer = Balance.D.boss.postureRegenDelaySeconds;
            poiseQuiet = 0f;
        }

        // Boss stun: while stunned and for a few seconds after, its poise can't be worn down (no stun-locking).
        static float BossStunImmunity => Balance.D.boss.stunImmunitySeconds;
        bool bossStunned;
        float stunImmunity;
        bool PoiseLocked => bossStunned || stunImmunity > 0f;

        void BossStun(Vector3 source)
        {
            poise = maxPoise;
            bossExposedTimer = 0f;
            bossStunned = true;
            Flinch(source, staggerDuration);
        }

        // ---------------------------------------------------------------- two-stage posture (exposed → broken)

        float bossExposedTimer;   // seconds the boss stays open to a break
        Vector3 exposedPush;

        /// <summary>A hit that doesn't break an exposed target slides it back (a colossus doesn't budge).</summary>
        void PushBack(Vector3 source)
        {
            float distance = IsBoss ? hitShove : Balance.D.twoStage.pushDistance;
            Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
            if (distance <= 0f || away.sqrMagnitude < 0.001f || ImmovableByPlayer) return;
            exposedPush = away.normalized * (distance * 10f);   // it decays at e^(-10t): the speed is ten times the distance
        }

        /// <summary>
        /// An item effect's shove: slides the piece <paramref name="distance"/> away from <paramref name="source"/> (on top of
        /// any slide it already has; it decays like the exposed push). Bosses move a third as far.
        /// </summary>
        public void Knock(Vector3 source, float distance)
        {
            if (IsDead || distance <= 0f || ImmovableByPlayer) return;
            Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
            if (away.sqrMagnitude < 0.001f) return;
            exposedPush += away.normalized * (distance * (IsBoss ? 0.33f : 1f) * 10f);
        }

        /// <summary>The exposure was broken: the one-off break damage lands and the piece is launched high and kept down.</summary>
        void BreakStun(Vector3 source, bool withDamage)
        {
            if (withDamage) BreakDamage(source);
            if (IsDead) return;
            bonusLie = ForcedLaunchLie;
            LaunchUp(source, true);
            PostureBreakBurst(source);
            StartVulnerableLoop();
        }

        static readonly Color BreakSilver = new Color(0.85f, 0.92f, 1f);

        /// <summary>
        /// The posture shatters: chunks of the shell burst off the struck side (<see cref="PieceDamageFx.Chip"/>, with its
        /// glint, trails and dust), a silver shockwave and a wide diamond spread under the piece, and the HUD bar breaks apart
        /// (<see cref="PostureBrokeAt"/>). No extra flash on the piece: its own struck flash shows the hit.
        /// </summary>
        void PostureBreakBurst(Vector3 source)
        {
            PostureBrokeAt = Time.unscaledTime;
            Vector3 chest = transform.position + Vector3.up * (modelHeight * 0.75f);
            Sfx.Play("STG_Break", chest);
            // A piece already chipped as far as it goes (or without readable meshes) still bursts silver.
            if (damageFx == null || !damageFx.Chip(source)) Effects.Sparks(chest, BreakSilver, 20, 6f);
            Effects.Shockwave(FlatPos, Radius + 2.2f, BreakSilver, 0.4f);
            GroundDiamond(Radius + 1.4f, 0.5f);
            // Lands before the breaking blow's own hit-stop (which then stands aside): longer than any heavy's 0.12 s.
            Game.HitStop(0.16f);
            Game.Rig.Shake(0.55f);
        }

        /// <summary>The break's fixed damage: a share of the target's maximum health, whatever its armor or multipliers.</summary>
        void BreakDamage(Vector3 source)
        {
            float amount = MaxHealth * (IsBoss ? Balance.D.breakDamage.bossPercent : Balance.D.breakDamage.piecePercent);
            if (amount <= 0f) return;
            Health -= amount;
            lastHitDamage += amount;
            Game.ReportDamage(this, amount, true);
            if (Health > 0f) return;
            Health = 0f;
            Die(source);
        }

        void BossExpose(Vector3 source)
        {
            poise = 0f;
            bossExposedTimer = Balance.D.twoStage.bossVulnerableSeconds;
            damageFx?.Expose(source);
            VulnerableBurst();
        }

        void BossHit(float poiseDamage, Vector3 source, bool breaker)
        {
            if (PoiseLocked) return;
            if (bossExposedTimer > 0f)
            {
                bool armored = hyperArmor && (state == EState.Attack || state == EState.Windup);
                if (breaker && !armored) BossBreak(source, true);
                else PushBack(source);
                return;
            }
            poise -= poiseDamage;
            PoiseTaken();
            if (poise <= 0f) BossExpose(source);
            else if (state == EState.Move)
            {
                Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
                if (away.sqrMagnitude > 0.001f && !ImmovableByPlayer) transform.position += away.normalized * hitShove;
            }
        }

        void BossBreak(Vector3 source, bool withDamage)
        {
            bossExposedTimer = 0f;
            if (MusouBoss) Game.Director?.RewardBossPostureBreak(this);
            if (withDamage) BreakDamage(source);
            if (IsDead) return;
            BossStun(source);
            PostureBreakBurst(source);
        }

        GameObject dizzy;
        float dizzySize = 0.42f;
        // The prefab's swirl sits 1.02 units above its root: put the root so the swirl circles just over the head.
        Vector3 DizzyOffset => Vector3.up * (model.localPosition.y + modelHeight + 0.3f - 1.02f * dizzySize);

        /// <summary>
        /// Tazo FX "L_Dizzy" swirling over the head, recoloured black, while the guard is broken: a regular piece's
        /// Vulnerable, the boss's stagger.
        /// </summary>
        void UpdateDizzy()
        {
            bool on = !IsDead && (stagger != null ? stagger.Vulnerable : IsBoss && state == EState.Stagger);
            if (on && dizzy == null)
            {
                var lib = FxLibrary.Instance;
                dizzySize = Mathf.Clamp(Radius / 0.45f, 0.8f, 2f) * 0.42f;
                dizzy = Vfx.Attach(lib != null ? lib.dizzy : null, transform, DizzyOffset, dizzySize);
                if (dizzy != null && lib != null) EliteAura.Blacken(dizzy, lib.dizzySource, lib.dizzyBlack, 1.4f);
            }
            else if (!on && dizzy != null)
            {
                Vfx.Release(dizzy, 0.4f);
                dizzy = null;
            }
            // Rides on the piece's head as it pops up, juggles and wobbles.
            if (dizzy != null) dizzy.transform.localPosition = DizzyOffset;
        }

        void Die(Vector3 source)
        {
            IsDead = true;
            StopVulnerableLoop();
            if (Game != null) Game.ReportKill(this);
            if (aura != null) EliteAura.Release(aura);
            aura = null;
            if (dizzy != null) Destroy(dizzy);
            BoardSlots.Release(this);
            ClearTelegraph();
            SetGlow(Color.black);
            Vector3 away = FlatPos - new Vector3(source.x, 0f, source.z);
            if (away.sqrMagnitude < 0.001f) away = -transform.forward;
            deathAway = away.normalized;
            crumbled = false;
            Enter(EState.Dead);
            Flash(HitFlash * 1.2f, CrackTime);
            Sfx.Play("EN_Death_Crack", transform.position);
            if (IsBoss) Sfx.Play("QUEEN_Death", transform.position);
            Effects.Sparks(transform.position + Vector3.up, new Color(0.4f, 0.4f, 0.45f), 18, 6f);
        }

        const float CrackTime = 0.14f;
        Vector3 deathAway;
        bool crumbled;

        /// <summary>
        /// Set by the King's item effects while the killing blow resolves (before the piece crumbles): extra seconds it stands
        /// cracking before it collapses (the heavy's delayed collapse), and the rubble's force (0: from the killing blow; above
        /// 2.5 it shatters and flies).
        /// </summary>
        public float DeathDelay { get; set; }
        public float DeathForce { get; set; }

        /// <summary>Captured: the piece cracks (shudder + flash), then collapses into rubble like a castle wall.</summary>
        void AnimateDeath()
        {
            float t = stateTime;
            if (!crumbled)
            {
                if (t < CrackTime + DeathDelay)
                {
                    model.localPosition = new Vector3(Random.Range(-0.05f, 0.05f), model.localPosition.y, Random.Range(-0.05f, 0.05f));
                    return;
                }
                crumbled = true;
                // Rubble flies off along the killing blow; harder blows throw it farther. Black inside.
                // Refresh into reused storage: multipart bosses can add or remove renderers after setup.
                if (damageFx != null) damageFx.BodyRenderers(modelRenderers);
                else model.GetComponentsInChildren(modelRenderers);
                Crumble.Spawn(modelRenderers, deathAway, new Color(0.02f, 0.02f, 0.025f),
                    DeathForce > 0f ? DeathForce : Mathf.Clamp(lastHitDamage / 18f, 0.8f, 2.5f));
                Sfx.Play("EN_Crumble", transform.position);
                Sfx.Play("EN_Debris", transform.position);
                model.gameObject.SetActive(false);
                Game.Rig.Shake(IsBoss ? 0.6f : 0.2f);
            }
            if (t > CrackTime + DeathDelay + 0.3f) Despawn();
        }

        /// <summary>
        /// 무쌍 pieces: the model came from <see cref="PieceModelPool"/> and goes back to it when the piece is taken off the
        /// board (see <see cref="Despawn"/>). Null for every other piece.
        /// </summary>
        internal PieceModelPool.Entry PooledModel { get; set; }

        /// <summary>
        /// Takes the piece off the board for good (where it used to be destroyed): the piece is destroyed; a pooled model
        /// (and the Dark aura on it) is put away for reuse first instead of going with it.
        /// </summary>
        public void Despawn()
        {
            var pooled = PooledModel;
            PooledModel = null;
            StopVulnerableLoop();
            if (pooled != null)
            {
                if (aura != null) EliteAura.Release(aura);
                aura = null;
                PieceModelPool.Release(pooled);
            }
            Destroy(gameObject);
        }

        void AnimateSpawn()
        {
            const float dur = 0.6f;
            float p = Mathf.Clamp01(stateTime / dur);
            model.localPosition = new Vector3(0f, (1f - p * p) * 6f, 0f);
            if (p >= 1f)
            {
                model.localPosition = Vector3.zero;
                Effects.DarkWave(transform.position, 2.4f);
                Sfx.Play("EN_Spawn", transform.position);
                if (IsBoss) Sfx.Play("QUEEN_Intro");
                Vfx.Dust(transform.position, 1.1f);  // set down on the board like a chess move
                if (MusouEnemyTuning.Enabled)
                    cooldown = Mathf.Max(cooldown, MusouEnemyTuning.FirstAttackDelay);
                Enter(EState.Move);
            }
        }

        protected virtual void OnDestroy()
        {
            Game?.InvalidateEnemyCounts();
            ClearTelegraph();
            BoardSlots.Release(this);
        }
    }
}
