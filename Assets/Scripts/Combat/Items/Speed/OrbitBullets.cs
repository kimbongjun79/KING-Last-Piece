using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 공전 탄환: ten orbiting shard rounds (twenty with 탄창 확장): light fires one at a time; heavy charges and releases a
    /// loaded volley. Bullet-mode variants of other items live here too: 검무's empowered 3rd light round, 오버 드라이브's
    /// ghost rounds, 대지 폭발's round explosions (<see cref="IssenCrown.OnVolleyRoundHit"/>), 100만 볼트's arcs and 도탄's shards.
    /// </summary>
    public sealed class OrbitBullets : ItemEffect, ILightAttackOverride
    {
        public const string EffectId = "orbit_bullets";
        /// <summary>The bullets' <see cref="HitContext.sourceId"/>.</summary>
        public const string SourceId = "orbit_bullets";

        public const int BaseCount = 10, MaxCount = BaseCount + OrbitMods.MagazineBonus;
        /// <summary>A round stops at the first piece it hits; only the 벽력일섬 lane shot (FastPierce) cuts through.</summary>
        public const int FastPierce = 4;
        // Legendary round and charged-volley damage tuning [제안 - 개발 기본값].
        public const float BaseDamage = 110f, FastPierceFalloff = 0.7f, Stagger = 10f;
        public const float FocusSeconds = 0.9f, VolleyMinDamageMult = 1.5f, VolleyMaxDamageMult = 2.5f;
        /// <summary>Seconds between light throws at 100% attack speed — clicking or holding, the same pace (development
        /// default: slow on purpose, the rounds are few and heavy).</summary>
        public const float ReloadSeconds = 0.6f, LightInterval = 0.5f;
        /// <summary>
        /// With 가속 (<see cref="AccelGear"/>) holding the light button winds the throws up: the interval
        /// shrinks from <see cref="LightInterval"/> by up to ×<see cref="RampMax"/>, reaching it after <see cref="RampSeconds"/>
        /// of firing at 100% attack speed (faster with more), never below <see cref="MinInterval"/>. Letting go resets it.
        /// </summary>
        public const float RampMax = 2.5f, RampSeconds = 1.5f, MinInterval = 0.08f;
        /// <summary>Volley rounds leave one after another, this many seconds apart (a 키네시스-style barrage).</summary>
        public const float VolleyStagger = 0.035f;
        /// <summary>
        /// A volley needs at least this many rounds loaded to start charging ([제안 - 개발 기본값]). Pressed with fewer, the
        /// heavy is refused; held on, it starts the moment the reload reaches this many. While charging the reload carries on
        /// and a new round can be seated in its turn.
        /// </summary>
        public const int MinVolley = 3;
        /// <summary>
        /// The charge seats the volley round by round: one at once, then one every <see cref="SeatSeconds"/> of charge
        /// (the charge-speed items shorten it), at most <see cref="VolleyCap"/>; the release throws only the seated rounds,
        /// the rest stay in orbit ([제안 - 개발 기본값]).
        /// </summary>
        public const int VolleyCap = 7;
        public const float SeatSeconds = 0.3f;
        /// <summary>Rounds seated in the volley so far (0 when not charging).</summary>
        public int Charged => IsCharging ? SeatedFor(chargeSeconds) : 0;
        int SeatedFor(float seconds) => Mathf.Min(VolleyCap, Loaded, 1 + Mathf.FloorToInt(seconds / SeatSeconds));
        public const float ReachSquares = 6f, SpeedSquares = 14f;
        static readonly SpeedTree.GaugeLabels labels = SpeedTree.Labels("탄환", "Rounds", MaxCount);

        public static bool Striking { get; private set; }
        public static bool StrikingHeavy { get; private set; }
        public static int StrikingVolley { get; private set; }
        static int volleys;
        /// <summary>The id of the volley just launched (read during the OnHeavyRelease its launch dispatches).</summary>
        public static int LastVolley => volleys;

        public int Loaded { get; private set; }
        /// <summary>Enough rounds loaded to start a volley (<see cref="MinVolley"/>).</summary>
        public bool VolleyReady => Loaded >= MinVolley;
        /// <summary>When a heavy press was last refused for too few rounds (the HUD and the rounds show it).</summary>
        public float RefusedAt { get; private set; } = -10f;
        public int Count => BaseCount + (P.Has(OrbitMods.MagazineKey) ? OrbitMods.MagazineBonus : 0);
        public bool Aiming => IsCharging;
        public bool IsCharging { get; private set; }
        public float Focus { get; private set; }
        public float ChargeSeconds => chargeSeconds;
        public void CompleteCharge()
        {
            if (!IsCharging) return;
            chargeSeconds = FastCore ? 0.7f : FocusSeconds;
            Focus = 1f;
        }
        public float Reach => ReachSquares * GameManager.TileSize * RangeScale;
        /// <summary>The volley's reach: the heavy's rush-length items stretch it like they stretch the rush.</summary>
        public float HeavyReach => Reach * P.HeavyDashLengthMult * (FastCore ? 1.4f : 1f);
        public float AimReach => IsCharging || followStep > 0 ? HeavyReach : Reach;
        /// <summary>The attack range: rounds grow with it (<see cref="SizeScale"/>) and their hit radius with it in full.</summary>
        public float RangeScale => Mathf.Max(0.5f, P.AttackRange);
        public float SizeScale => Mathf.Pow(RangeScale, 0.7f);
        /// <summary>
        /// How hard a round's effects hit (<see cref="OrbitShotFx"/>): √(its damage ÷ a plain round's <see cref="BaseDamage"/>) × its size
        /// (<see cref="SizeScale"/>), between 0.6 and 3. Rings, bursts, streaks, camera jolts and screen cracks grow with it.
        /// </summary>
        internal float Punch(float dealtDamage) => Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, dealtDamage) / BaseDamage) * SizeScale, 0.6f, 3f);
        /// <summary><see cref="Punch"/> of a round about to fly: its damage with the King's attack power and damage bonus
        /// (and the heavy multiplier) applied, crits left out.</summary>
        internal float LaunchPunch(float roundDamage, bool heavy)
        {
            var s = P.EffectiveStats;
            return Punch(roundDamage * Mathf.Max(0.1f, s.attackPower) * (1f + s.damage) * (heavy ? P.HeavyDamageMult / HeavyBaseMult : 1f));
        }
        /// <summary>How far the held light fire has wound up (0 = the first throws, 1 = the fastest).</summary>
        public float FireRamp { get; private set; }
        public float ReloadProgress => Mathf.Clamp01(reload / ReloadTime);
        public bool GravityShards => BlackHoleSkill.Held(P);
        public bool FastCore => P.Has(ThunderCut.Key);
        public bool LockedAim => P.LockTarget != null;
        /// <summary>How much attack speed shortens the reload (×speed^this; +100% speed ≈ 1.5× faster) [제안 - 개발 기본값]:
        /// the light fire already speeds up with it, so a slow reload left the build behind as speed items piled up.</summary>
        const float ReloadSpeedWeight = 0.6f;
        float ReloadTime => ReloadSeconds * (P.Has(OrbitMods.MagazineKey) ? 0.75f : 1f) /
            Mathf.Pow(Mathf.Max(0.1f, P.AttackSpeed), ReloadSpeedWeight);
        /// <summary>The 무쌍 base heavy cut (<see cref="PlayerStats.MusouHeavyDamage"/>; the item lab uses the 무쌍 base too).</summary>
        float HeavyBaseMult => GameManager.Instance != null && GameManager.Instance.MusouItems ? PlayerStats.MusouHeavyDamage : 1f;

        public override void ModifyOutgoing(HitContext h)
        {
            // Deliver applies the current heavy multiplier once, including the charge/overcharge item effects.
            // Cancel only the mode's base heavy cut for our direct volley rounds; other heavy attacks are unchanged.
            if (h.sourceId == SourceId && h.isHeavy && h.kind == DamageKind.Direct)
                h.multiplier /= HeavyBaseMult;
        }

        sealed class Volley
        {
            public int id, pending, count, hits, kills;
            public bool heavy, final, fast;
            public float damage;
            public Vector3 direction;
            public HeavyInfo info;
            public AttackInfo attack;
            public readonly Dictionary<EnemyBase, float> gravity = new Dictionary<EnemyBase, float>();
            /// <summary>Smart targeting: the damage already sent at each piece by this volley's thrown rounds.</summary>
            public readonly Dictionary<EnemyBase, float> claimed = new Dictionary<EnemyBase, float>();
        }
        readonly Dictionary<int, Volley> active = new Dictionary<int, Volley>();
        readonly Stack<Volley> spare = new Stack<Volley>();
        readonly List<EnemyBase> nearby = new List<EnemyBase>();
        struct PullImpulse
        {
            public EnemyBase target;
            public Vector3 center;
            public float left, perSecond;
        }
        readonly List<PullImpulse> pulling = new List<PullImpulse>();
        /// <summary>The shell-flake look of a struck piece (<see cref="PieceShards"/>): 1–5 pawn…queen.</summary>
        internal static int PieceLook(EnemyBase e) => e != null && e.Type <= PieceType.Queen ? (int)e.Type + 1 : 1;
        float reload, lightClock, chargeSeconds, followUntil, followMissAt, nextLightAt;
        int previousCount, followStep, chainVolleyId, tempestShots;
        bool lightHeld, heavyBlocked, queuedRelease, waitingForRounds;
        OrbitBulletsView view;

        public override void OnAcquire()
        {
            P.LightOverride = this;
            Loaded = previousCount = Count;
            view = OrbitBulletsView.Create(this);
        }

        /// <summary>Expanding the magazine grants its new rounds on the acquisition frame, not on the next update.</summary>
        internal void FillNewSlots()
        {
            int count = Count;
            for (int i = previousCount; i < count; i++)
            {
                view?.Pop(Loaded);
                Loaded++;
            }
            previousCount = count;
        }

        public override void OnRemove()
        {
            if (P.LightOverride == this) P.LightOverride = null;
            CancelCharge();
            lightHeld = false;
            pulling.Clear();
            active.Clear();
            if (view != null) Object.Destroy(view.gameObject);
            view = null;
        }
        public override void OnTakeHit(ref float damage, EnemyBase from) => CancelCharge();

        public override void Tick(float dt)
        {
            if (GravityShards) UpdatePull(dt);
            else if (pulling.Count > 0) pulling.Clear();
            FillNewSlots();
            int count = Count;
            Loaded = Mathf.Min(Loaded, count);
            if (followStep > 0 && Time.time > (followUntil > 0f ? followUntil : followMissAt)) followStep = 0;
            if (IsCharging && (!P.CanStartAction || P.AttacksLocked || BlackHoleSkill.Aiming)) CancelCharge();
            if (queuedRelease && IsCharging)
            {
                AdvanceCharge(dt);
                if (chargeSeconds >= (FastCore ? 0.25f : 0.4f))
                {
                    IsCharging = queuedRelease = false;
                    FireHeavy(false);
                }
            }
            // The reload carries on while charging (a new round can be seated in turn), not between a chain's follow-ups.
            if (followStep > 0 || Loaded >= count) return;
            reload += dt;
            float interval = ReloadTime;
            while (Loaded < count && reload >= interval)
            {
                reload -= interval;
                view?.Pop(Loaded++);
            }
            if (Loaded == count) reload = 0f;
        }

        void UpdatePull(float dt)
        {
            for (int i = pulling.Count - 1; i >= 0; i--)
            {
                var impulse = pulling[i];
                if (impulse.target == null || impulse.target.IsDead) { pulling.RemoveAt(i); continue; }
                float step = Mathf.Min(impulse.left, impulse.perSecond * dt);
                BlackHoleSkill.Nudge(impulse.target, impulse.center, step);
                impulse.left -= step;
                if (impulse.left <= 0f) pulling.RemoveAt(i);
                else pulling[i] = impulse;
            }
        }

        bool CanFire => P.CanStartAction && !P.InExternalAction && !P.AttacksLocked &&
            !BlackHoleSkill.Aiming && !BlackHoleSkill.SwallowLightUntilRelease;

        public void OnLightPressed()
        {
            lightHeld = CanFire;
            FireRamp = 0f;
            // A click fires at once only when the last throw's interval has passed; otherwise holding fires it as soon
            // as it has (clicking faster never beats the pace).
            if (lightHeld) { lightClock = 0f; if (Time.time >= nextLightAt) FireLight(); else lightClock = Interval() - (nextLightAt - Time.time); }
        }

        /// <summary>The current light interval (attack speed, and 가속's wind-up).</summary>
        float Interval()
        {
            float speed = Mathf.Max(0.1f, P.AttackSpeed);
            return Mathf.Max(MinInterval, LightInterval / (speed * Mathf.Lerp(1f, RampMax, FireRamp)));
        }

        public void OnLightHeld(float dt)
        {
            if (!lightHeld || !CanFire || IsCharging) return;
            if (P.Has(AccelGear.Key))
                FireRamp = Mathf.Clamp01(FireRamp + dt * Mathf.Max(0.1f, P.AttackSpeed) / RampSeconds);
            float interval = Interval();
            lightClock += dt;
            if (lightClock < interval) return;
            lightClock = Mathf.Min(lightClock - interval, interval);
            FireLight();
        }

        public void OnLightReleased(bool cancelled)
        {
            lightHeld = false;
            FireRamp = 0f;
        }

        void FireLight()
        {
            if (Loaded <= 0 || !CanFire || IsCharging) return;
            // 검무: every third light round is empowered.
            bool empowered = P.Has(TempestCrown.Key) && ++tempestShots % TempestCrown.RoundEvery == 0;
            Launch(1, false, 0f, false, empowered: empowered);
            nextLightAt = Time.time + Interval();
        }

        public void OnHeavyPressed()
        {
            waitingForRounds = false;
            heavyBlocked = !CanFire || Loaded <= 0 || (IsCharging && queuedRelease);
            if (heavyBlocked) return;
            if (followStep > 0 && followUntil > 0f && Time.time <= followUntil)
            {
                FireHeavy(true);
                heavyBlocked = true;
                return;
            }
            if (Loaded < MinVolley)
            {
                // Too few rounds for a volley: refused, but a held button starts it once the reload catches up.
                heavyBlocked = waitingForRounds = true;
                RefusedAt = Time.time;
                view?.Refused();
                Sfx.Play("ATK_NoStamina", P.FlatPos);
                return;
            }
            StartCharge();
        }

        void StartCharge()
        {
            followStep = 0;
            queuedRelease = false;
            IsCharging = true;
            chargeSeconds = 0f;
            Focus = 0f;
            Sfx.Play("ATK_Whip_2", P.FlatPos);
        }

        public void OnHeavyHeld(float dt)
        {
            if (waitingForRounds)
            {
                if (Loaded < MinVolley || !CanFire) return;
                waitingForRounds = heavyBlocked = false;
                StartCharge();
            }
            if (!IsCharging || queuedRelease) return;
            if (!CanFire) { CancelCharge(); return; }
            AdvanceCharge(dt);
        }

        void AdvanceCharge(float dt)
        {
            float full = FastCore ? 0.7f : FocusSeconds;
            float rate = P.HeavyChargeTimeMult / (FastCore ? ThunderCut.ChargeFactor : 1f);
            chargeSeconds += dt / Mathf.Max(0.05f, rate);
            Focus = Mathf.Clamp01(chargeSeconds / full);
        }

        public void OnHeavyReleased(bool cancelled)
        {
            waitingForRounds = false;
            if (heavyBlocked) { heavyBlocked = false; return; }
            if (cancelled || !CanFire) { CancelCharge(); return; }
            if (!IsCharging) return;
            if (chargeSeconds < (FastCore ? 0.25f : 0.4f)) { queuedRelease = true; return; }
            IsCharging = false;
            FireHeavy(false);
        }

        public void CancelCharge()
        {
            IsCharging = queuedRelease = false;
            chargeSeconds = Focus = 0f;
            followStep = 0;
            followUntil = -1f;
        }

        /// <summary>Where a round leaves the King: half a step in front of his chest along <paramref name="dir"/>.</summary>
        internal Vector3 MuzzleAt(Vector3 dir) => SpeedTree.Chest(P) + dir * (0.5f * P.ModelScale);

        /// <summary>The height the rounds fly at (chest height).</summary>
        public float ShotHeight => Mathf.Max(0.6f, P.ModelScale);

        /// <summary>
        /// Actual shot direction shared by light, heavy, the King's facing and the screen aim: straight ahead of the camera
        /// (its flat forward — the camera sits over the King's shoulder, so this is "where the view looks"), or toward the
        /// locked piece.
        /// </summary>
        public Vector3 AimDirection()
        {
            Vector3 dir = Vector3.zero;
            var rig = GameManager.Instance != null ? GameManager.Instance.Rig : null;
            if (P.LockTarget != null) dir = P.LockTarget.FlatPos - P.FlatPos;
            else if (rig != null) dir = rig.FlatForward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = P.transform.forward;
            dir.y = 0f;
            return dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
        }

        void FireHeavy(bool follow)
        {
            if (Loaded <= 0 || !CanFire) { followStep = 0; return; }
            bool fast = FastCore;
            int n = fast ? Mathf.Min(VolleyCap, followStep < 2 ? Mathf.Min(2, Loaded) : Loaded) : Mathf.Max(1, SeatedFor(chargeSeconds));
            bool last = !fast || followStep >= 2 || Loaded <= n;
            float fraction = fast ? (followStep == 1 ? 0.8f : followStep == 2 ? 0.6f : 1f) : 1f;
            float minFocus = fast ? 0.25f / 0.7f : 0.4f / FocusSeconds;
            float chargeMult = Mathf.Lerp(VolleyMinDamageMult, VolleyMaxDamageMult, Mathf.InverseLerp(minFocus, 1f, Focus));
            int shotId = Launch(n, true, fraction * chargeMult, last, follow);
            if (fast && !last)
            {
                followStep++;
                chainVolleyId = shotId;
                followUntil = -1f; // A hit, not the release, opens the follow-up window.
                followMissAt = Time.time + Reach / (SpeedSquares * GameManager.TileSize) + 0.4f;
            }
            else followStep = 0;
            if (last) Focus = 0f;
        }

        int Launch(int n, bool heavy, float multiplier, bool final, bool follow = false, bool empowered = false)
        {
            Vector3 dir = AimDirection();
            P.transform.rotation = Quaternion.LookRotation(dir);
            Loaded -= n;
            int id = ++volleys;
            bool fast = heavy && FastCore;
            float damage = BaseDamage * (heavy ? multiplier : 1f) * (empowered ? TempestCrown.RoundDamage : 1f);
            // 오버 드라이브: each afterimage adds one ghost round to the shot.
            int ghosts = LightspeedCrown.Count(P);
            Vector3 muzzle = MuzzleAt(dir);
            var volley = spare.Count > 0 ? spare.Pop() : new Volley();
            volley.id = id;
            volley.count = n;
            volley.pending = n + ghosts;
            volley.hits = volley.kills = 0;
            volley.heavy = heavy;
            volley.final = final;
            volley.fast = fast;
            volley.damage = damage;
            volley.direction = dir;
            active.Add(id, volley);
            if (heavy)
            {
                volley.info ??= new HeavyInfo();
                volley.info.charge = Focus;
                volley.info.chargeSeconds = chargeSeconds;
                volley.info.full = Focus >= 1f;
                volley.info.followUp = follow;
                volley.info.from = P.FlatPos;
                volley.info.direction = dir;
                volley.info.hitsLanded = volley.info.kills = 0;
                volley.attack ??= new AttackInfo();
                volley.attack.heavy = true;
                volley.attack.gapCloser = false;
                volley.attack.def = null;
                volley.attack.comboIndex = -1;
                volley.attack.charge = Focus;
                volley.attack.direction = dir;
                volley.attack.hitsLanded = volley.attack.kills = 0;
                P.Hub.OnAttackStart(volley.attack);
                P.Hub.OnHeavyRelease(volley.info);
            }
            float reach = heavy ? HeavyReach : Reach;
            bool full = heavy && Focus >= 1f;
            for (int i = 0; i < n; i++)
            {
                // A volley throws its seated rounds (the lowest slots, the half-ring); a light shot the newest one.
                int slot = heavy ? i : Loaded + i;
                // A light round whips round behind the King and is flung from the front; a volley's rounds leave one after
                // another from their places above him, the first carrying the shot's blast.
                OrbitBulletFx.Launch(this, muzzle, dir, 360f * i / n, damage, reach, id, heavy, fast,
                    from: view != null ? view.SlotPosition(slot) : (Vector3?)null,
                    muzzleRounds: i == 0 ? n : 0, full: full, delay: heavy ? i * VolleyStagger : 0f, empowered: empowered);
            }
            // The rounds left in orbit move down into the thrown ones' slots, keeping their places and orbits.
            if (heavy) view?.Consume(n, Count);
            // The ghost rounds leave a beat after the shot's last round, each at 30% of a round (Copy, never a crit).
            float after = heavy ? OrbitBulletFx.VolleyChamberSeconds + (n - 1) * VolleyStagger : OrbitBulletFx.SwingSeconds;
            float ghostDamage = damage * LightspeedCrown.GhostShare * (heavy ? P.HeavyDamageMult / HeavyBaseMult : 1f);
            for (int i = 0; i < ghosts; i++)
                OrbitBulletFx.Launch(this, muzzle, dir, 360f * (i + 1) / (ghosts + 1), ghostDamage, reach, id, false, false,
                    ghost: true, delay: after + LightspeedCrown.GhostSpacing * (i + 1));
            view?.Fired(dir, heavy ? n : 0, view != null ? (heavy ? OrbitBulletFx.VolleyChamberSeconds : OrbitBulletFx.SwingSeconds) : 0f);
            Sfx.Play("ATK_Whip_1", P.FlatPos);
            return id;
        }

        /// <summary>Half-angle (degrees) round the aim inside which a volley round picks its own piece ([제안 - 개발 기본값]).</summary>
        const float SmartCone = 60f;

        /// <summary>
        /// Smart targeting for a volley round at its throw: a piece in reach within <see cref="SmartCone"/> of the aim
        /// (closest to the aim line and the King first, the locked piece before all), preferring one no round of this volley
        /// has been sent at yet — so a crowd gets one round per piece — and never one the rounds already sent will kill
        /// (their expected damage, crits left out, covers its health), so the spare rounds fly on to other pieces. False:
        /// nothing to pick (the round flies down the aim line).
        /// </summary>
        internal bool PickVolleyTarget(int volleyId, float roundDamage, out EnemyBase target)
        {
            target = null;
            var game = GameManager.Instance;
            if (!active.TryGetValue(volleyId, out var v) || !v.heavy || game == null) return false;
            var s = P.EffectiveStats;
            float expected = roundDamage * Mathf.Max(0.1f, s.attackPower) * (1f + s.damage) * P.HeavyDamageMult / HeavyBaseMult;
            Vector3 king = P.FlatPos, aim = AimDirection();
            float reach = HeavyReach, bestScore = float.MaxValue;
            bool bestFresh = false;
            foreach (var e in game.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - king;
                float d = to.magnitude;
                if (d > reach + e.Radius) continue;
                float angle = d > 0.01f ? Vector3.Angle(aim, to) : 0f;
                if (angle > SmartCone) continue;
                v.claimed.TryGetValue(e, out float sent);
                if (sent >= e.Health) continue;   // already doomed: let this round find another
                bool fresh = sent <= 0f;
                float score = angle / SmartCone + 0.5f * d / reach - (e == P.LockTarget ? 1f : 0f);
                if (bestFresh && !fresh) continue;
                if (fresh == bestFresh && score >= bestScore) continue;
                target = e;
                bestScore = score;
                bestFresh = fresh;
            }
            if (target == null) return false;
            v.claimed.TryGetValue(target, out float already);
            v.claimed[target] = already + expected;
            return true;
        }

        internal float Strike(OrbitBulletFx b, EnemyBase e, float damage)
        {
            if (P == null || P.IsDead) return 0f;
            if (b.Bounce) return StrikeBounce(b, e, damage);
            if (!active.TryGetValue(b.Volley, out var v)) return 0f;
            Striking = true;
            StrikingVolley = b.Volley;
            StrikingHeavy = b.Heavy && !b.Ghost;
            float dealt;
            try {
                dealt = P.DealDamage(e, damage, b.Ghost ? DamageKind.Copy : DamageKind.Direct,
                    SourceId, b.Direction, allowCrit: !b.Ghost,
                    stagger: b.Ghost ? 0f : Stagger, isHeavy: StrikingHeavy);
            }
            finally { Striking = StrikingHeavy = false; }
            if (dealt <= 0f) return 0f;
            if (!b.Ghost)
            {
                v.hits++;
                if (e.IsDead) v.kills++;
                if (v.heavy && v.fast && !v.final && v.id == chainVolleyId &&
                    followStep > 0 && followUntil < 0f)
                    followUntil = Time.time + ThunderCut.ChainWindow;
                if (GravityShards) PullNearby(v, e.FlatPos);
                // 대지 폭발: every volley round that lands explodes.
                if (v.heavy && P.Has(IssenCrown.Key)) IssenCrown.OnVolleyRoundHit(P, e, dealt, e.FlatPos, b.Direction);
            }
            Vector3 at = e.Visual.position + Vector3.up;
            bool heavyHit = b.Heavy && !b.Ghost;
            // The volley's last round to land is its finisher.
            bool finisher = heavyHit && v.count > 1 && v.pending == 1;
            Vfx.Hit(at, b.Direction, b.Heavy, e.Visual);
            float punch = Punch(dealt);
            OrbitShotFx.Impact(e, at, b.Direction, heavyHit, finisher, PieceLook(e), punch);
            if (e.IsDead) OrbitShotFx.Kill(e, at, b.Direction, heavyHit, PieceLook(e), punch);
            Sfx.Play(e.IsBoss ? "HIT_Boss" : b.Heavy ? "HIT_Heavy" : "HIT_Light", at);
            return dealt;
        }

        /// <summary>
        /// 도탄: a shard flies off <paramref name="from"/> toward <paramref name="to"/> — a Copy blow of
        /// <paramref name="damage"/> that can crit and never ricochets again (it belongs to no volley).
        /// </summary>
        internal void LaunchRicochet(EnemyBase from, EnemyBase to, float damage)
        {
            if (from == null || to == null || damage <= 0f) return;
            Vector3 start = from.FlatPos, d = to.FlatPos - start;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist < 0.01f) return;
            OrbitBulletFx.Launch(this, start, d / dist, 0f, damage, dist + to.Radius + 0.5f, 0, false, false,
                bounce: true, skip: from);
            ItemFx.Play("Sparks explode white", from.Visual.position + Vector3.up, null, 0.45f, gap: 0.05f);
        }

        float StrikeBounce(OrbitBulletFx b, EnemyBase e, float damage)
        {
            float dealt = P.DealDamage(e, damage, DamageKind.Copy, Ricochet.Key, b.Direction);
            if (dealt <= 0f) return 0f;
            Vector3 at = e.Visual.position + Vector3.up;
            Vfx.Hit(at, b.Direction, false, e.Visual);
            ItemFx.Play("Sparks explode white", at, null, 0.5f, gap: 0.05f);
            if (e.IsDead) OrbitShotFx.Kill(e, at, b.Direction, false, PieceLook(e), Punch(dealt));
            Sfx.Play(e.IsBoss ? "HIT_Boss" : "HIT_Light", at);
            return dealt;
        }

        /// <summary>Charging the volley weighs the King down: he moves at this share of his speed while it builds.</summary>
        public const float ChargeMoveMult = 0.45f;

        public override void ModifyStatsLate(PlayerStats s)
        {
            if (IsCharging) s.moveSpeed *= ChargeMoveMult;
        }

        void PullNearby(Volley v, Vector3 center)
        {
            var g = GameManager.Instance;
            if (g == null) return;
            nearby.Clear();
            nearby.AddRange(g.Enemies);
            float radius = BlackHoleSkill.GravityRadius;
            foreach (var e in nearby)
            {
                if (e == null || e.IsDead || e.IsBoss || (e.FlatPos - center).sqrMagnitude > radius * radius) continue;
                v.gravity.TryGetValue(e, out float moved);
                float step = Mathf.Min(BlackHoleSkill.GravityStep, BlackHoleSkill.GravityVolleyCap - moved);
                if (step <= 0f) continue;
                pulling.Add(new PullImpulse { target = e, center = center,
                    left = step, perSecond = step / 0.15f });
                v.gravity[e] = moved + step;
            }
        }

        internal void ProjectileEnded(OrbitBulletFx b)
        {
            if (!active.TryGetValue(b.Volley, out var v) || --v.pending > 0) return;
            if (v.heavy)
            {
                v.info.hitsLanded = v.attack.hitsLanded = v.hits;
                v.info.kills = v.attack.kills = v.kills;
                P.Hub.OnHeavyEnd(v.info);
                P.Hub.OnAttackEnd(v.attack);
            }
            active.Remove(v.id);
            v.gravity.Clear();
            v.claimed.Clear();
            spare.Push(v);
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = (Loaded + ReloadProgress) / Count;
            label = labels[Loaded];
            color = OrbitShotFx.White;
            return true;
        }

    }

    /// <summary>
    /// 공전 탄환's look around the King (design doc v0.3 §4; thrown like 메이플스토리 키네시스's psychokinesis). The loaded
    /// rounds are black beads floating like little planets, each on its own tilted orbit, radius and speed (inner ones
    /// faster), casting a shadow on the board; held light fire spins them up as it winds up. A light shot whips a round
    /// from where it floats once round behind the King, faster and faster, and flings it from the front; the King takes the
    /// recoil when it flies. Charging lifts the loaded rounds into a half-ring above his head, across the aim, each with a
    /// soft light behind it; the charge's stages send rings out of the half-ring, and the release flings the rounds one
    /// after another from there. Rounds and orbits grow with the attack range. The camera frames the aim (a slight
    /// shoulder shift; a zoom-in while charging).
    /// </summary>
    public sealed class OrbitBulletsView : MonoBehaviour
    {
        const float OrbitRadius = 1.2f, OrbitHeight = 1.15f, Size = OrbitBulletFx.Size;
        const float BaseDegPerSec = 110f, PopSeconds = 0.24f;
        /// <summary>A round pointing along +Z, its top first (it spins about the flight axis).</summary>
        static readonly Quaternion HeadFirst = Quaternion.FromToRotation(Vector3.up, Vector3.forward);
        const float RecoilSeconds = 0.22f, VolleyRecoilSeconds = 0.38f;
        /// <summary>100만 볼트: one arc round a loaded round this often (round-robin over the loaded ones).</summary>
        const float VoltEvery = 0.02f;
        // Each slot's orbit (20 slots: 탄창 확장's ten join the outer shells): tilt (degrees), radius share, self-spin (degrees per second).
        static readonly float[] Tilt = { 14f, -22f, 8f, -12f, 26f, -6f, 18f, -28f, 4f, 20f, -16f, 10f, -24f, 6f, 30f, -10f, 16f, -20f, 2f, 24f };
        static readonly float[] RadiusShare = { 0.86f, 1.0f, 1.14f, 0.93f, 1.07f, 0.8f, 1.2f, 0.97f, 1.25f, 0.9f, 1.1f, 1.3f,
            1.35f, 1.18f, 1.42f, 1.28f, 1.48f, 1.22f, 1.38f, 1.52f };
        static readonly float[] SelfSpin = { 160f, -120f, 200f, -90f, 140f, -180f, 110f, -150f, 170f, -100f, 130f, -190f,
            150f, -130f, 190f, -110f, 120f, -170f, 180f, -140f };

        OrbitBullets fx;
        readonly Transform[] slots = new Transform[OrbitBullets.MaxCount];
        readonly MeshRenderer[] slotRenderers = new MeshRenderer[OrbitBullets.MaxCount];
        readonly TrailRenderer[] trails = new TrailRenderer[OrbitBullets.MaxCount];
        readonly Vector3[] slotAt = new Vector3[OrbitBullets.MaxCount];
        readonly float[] orbitAngle = new float[OrbitBullets.MaxCount], spinAngle = new float[OrbitBullets.MaxCount];
        readonly float[] popAt = new float[OrbitBullets.MaxCount];
        // The half-ring: each round's place on it (eased, so the others make room when a round joins) and whether it is in it.
        readonly float[] fanU = new float[OrbitBullets.MaxCount];
        readonly bool[] inFan = new bool[OrbitBullets.MaxCount];
        // Which of the authored orbits (Tilt/RadiusShare/SelfSpin) each slot flies; it moves with the round (Consume).
        readonly int[] orbitOf = new int[OrbitBullets.MaxCount];
        readonly Transform[] glows = new Transform[OrbitBullets.MaxCount];
        readonly MeshRenderer[] glowRenderers = new MeshRenderer[OrbitBullets.MaxCount];
        Material emptyMat, glowMat;
        // A dark violet energy haze round each loaded round (AC Little Enchant "Dark Lvl 1", copied as "Dark orb").
        readonly ItemFx.Held[] orbs = new ItemFx.Held[OrbitBullets.MaxCount];
        const string OrbPrefab = "Dark orb";
        /// <summary>The haze's size per round size (the authored glow wraps a 0.35 m ball) and colour [제안 - 개발 기본값].</summary>
        const float OrbPerRound = 1f / 0.35f;
        internal static readonly Color OrbHue = new Color(0.55f, 0.25f, 1f);
        // The volley's round-by-round seating (see LateUpdate) [제안 - 개발 기본값]: seconds a seated round takes to reach its
        // place, and how much faster the rounds still in orbit spin during a charge.
        const float SeatMove = 0.18f, OrbitRush = 2.5f;
        readonly bool[] seated = new bool[OrbitBullets.MaxCount];
        readonly float[] seatAt = new float[OrbitBullets.MaxCount];
        /// <summary>The volley's colour ramp, seat by seat: the combo-tinted white, through the rounds' violet, to hot magenta.</summary>
        static Color SeatColor(int k)
        {
            float u = Mathf.Clamp01((k - 1) / (float)(OrbitBullets.VolleyCap - 1));
            return u < 0.5f ? Color.Lerp(OrbitShotFx.RankWhite, OrbHue, u * 2f) : Color.Lerp(OrbHue, new Color(1f, 0.3f, 0.75f), u * 2f - 1f);
        }
        MaterialPropertyBlock glowBlock;
        float tighten, gestureAt = -1f, voltClock, refusedAt = -10f;
        int voltNext, stageCued;
        bool gestureHeave, posed;
        Vector3 recoil, pendingRecoil, fanCenter, fanAim = Vector3.forward;
        float fanRing = 1f;
        /// <summary>A refused volley (too few rounds): the loaded rounds shudder this long.</summary>
        const float RefuseSeconds = 0.3f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        internal static OrbitBulletsView Create(OrbitBullets fx)
        {
            var go = new GameObject("Orbit Bullets (item)");
            var v = go.AddComponent<OrbitBulletsView>();
            v.fx = fx;
            v.Build();
            return v;
        }

        void Build()
        {
            emptyMat = new Material(RangedFx.Streak);
            emptyMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.1f));
            for (int i = 0; i < slots.Length; i++)
            {
                var t = OrbitBulletFx.Round("Round " + i, transform, Size, true);
                var tr = t.gameObject.AddComponent<TrailRenderer>();
                OrbitBulletFx.StyleTrail(tr, 0.14f, Size * 0.55f, OrbitShotFx.FaintTrail);
                tr.emitting = false;
                slots[i] = t;
                slotRenderers[i] = t.GetComponent<MeshRenderer>();
                trails[i] = tr;
                popAt[i] = -1f;
                orbitAngle[i] = 360f * i / slots.Length;
                t.gameObject.SetActive(false);
                seatAt[i] = -1f;
                orbitOf[i] = i;
                glowRenderers[i] = Billboard("Round Glow " + i, null).GetComponent<MeshRenderer>();
                glows[i] = glowRenderers[i].transform;
            }
            glowMat = RangedFx.AdditiveMaterial("Orbit Round Glow", RangedFx.GlowTexture);
            foreach (var r in glowRenderers) r.sharedMaterial = glowMat;
        }

        Transform Billboard(string name, Material m)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            t.gameObject.SetActive(false);
            return t;
        }

        /// <summary>Slot <paramref name="i"/> was just reloaded: the fragment pops into its orbit with a white puff.</summary>
        internal void Pop(int i)
        {
            if (i < 0 || i >= popAt.Length) return;
            popAt[i] = Time.time;
            if (slots[i].gameObject.activeSelf) RangedFx.Burst(slotAt[i], 0.45f, OrbitShotFx.White, 0.12f);
        }

        /// <summary>
        /// A volley threw the lowest <paramref name="n"/> slots: every per-slot state among the first <paramref name="count"/>
        /// slots shifts down by <paramref name="n"/>, so the rounds left in orbit keep their places, orbits and spin, and
        /// the thrown slots (now empty) go to the end.
        /// </summary>
        internal void Consume(int n, int count)
        {
            count = Mathf.Min(count, slots.Length);
            if (n <= 0 || n >= count) return;
            Shift(slots, n, count); Shift(slotRenderers, n, count); Shift(trails, n, count); Shift(slotAt, n, count);
            Shift(orbitAngle, n, count); Shift(spinAngle, n, count); Shift(popAt, n, count); Shift(fanU, n, count);
            Shift(inFan, n, count); Shift(orbitOf, n, count); Shift(glows, n, count); Shift(glowRenderers, n, count);
            Shift(orbs, n, count); Shift(seated, n, count); Shift(seatAt, n, count);
        }

        static void Shift<T>(T[] a, int n, int count)
        {
            var head = new T[n];
            System.Array.Copy(a, head, n);
            System.Array.Copy(a, n, a, 0, count - n);
            System.Array.Copy(head, 0, a, count - n, n);
        }

        /// <summary>A volley was refused for too few rounds: the loaded rounds shudder and a dim puff rises from the chest.</summary>
        internal void Refused()
        {
            refusedAt = Time.time;
            var p = fx.P;
            if (p != null) RangedFx.Burst(SpeedTree.Chest(p), 0.5f, new Color(0.55f, 0.55f, 0.58f, 0.5f), 0.14f);
        }

        /// <summary>Where slot <paramref name="i"/>'s round is now (a shot leaves from there).</summary>
        internal Vector3 SlotPosition(int i) => slotAt[Mathf.Clamp(i, 0, slotAt.Length - 1)];

        /// <summary>
        /// A shot was released: its round needs <paramref name="chamber"/> seconds to reach the muzzle and fire. The King takes
        /// the recoil then (a short push back; deeper for a volley) and the orbits kick back against the shot.
        /// </summary>
        internal void Fired(Vector3 dir, int volleyRounds, float chamber)
        {
            for (int i = 0; i < slots.Length; i++) trails[i].Clear();
            pendingRecoil = -dir * (volleyRounds > 0 ? 0.25f + 0.02f * volleyRounds : 0.1f);
            gestureAt = Time.time + chamber;
            gestureHeave = volleyRounds > 0;
            if (volleyRounds <= 0) return;
            // The volley lets go: a wave bursts out of the half-ring along the shot, bigger for more rounds — ahead of the
            // King, so his body stays clear. It takes the combo rank's tint (OrbitShotFx.RankWhite).
            float big = 1f + 0.06f * volleyRounds;
            Vector3 front = fanCenter + Vector3.up * (0.45f * fanRing) + fanAim * (0.9f * fanRing);
            Color rank = OrbitShotFx.RankWhite;
            RangedFx.Burst(front, 0.9f * fanRing * big, rank, 0.12f);
            ShockRing.Spawn(front, fanAim, fanRing * 0.5f, fanRing * 2f * big, 0.3f, 0f, 0.36f, rank);
            ShockRing.Spawn(front + fanAim * (0.7f * fanRing), fanAim, fanRing * 0.4f, fanRing * 1.5f * big, 0.24f, 0.05f, 0.26f, rank);
        }

        void LateUpdate()
        {
            var p = fx != null ? fx.P : null;
            if (p == null) { Destroy(gameObject); return; }
            var game = GameManager.Instance;
            bool show = !p.IsDead && p.gameObject.activeInHierarchy;
            bool playing = show && game != null && game.State == GameManager.GameState.Playing && !game.Paused;
            float dt = Time.deltaTime;
            Vector3 king = p.transform.position;
            transform.position = king;
            var cam = game != null && game.Rig != null ? game.Rig.Cam : Camera.main;
            Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;

            bool charging = fx.IsCharging;
            float focus = charging ? fx.Focus : 0f;
            tighten = Mathf.MoveTowards(tighten, focus, dt * 5f);
            if (gestureAt >= 0f && Time.time >= gestureAt && pendingRecoil != Vector3.zero) { recoil += pendingRecoil; pendingRecoil = Vector3.zero; }
            recoil = Vector3.Lerp(recoil, Vector3.zero, 1f - Mathf.Exp(-12f * dt));
            float scale = p.ModelScale;
            Vector3 chest = king + Vector3.up * (OrbitHeight * scale) + recoil;
            int loaded = show ? fx.Loaded : 0;
            int count = Mathf.Max(1, fx.Count);
            bool gravity = fx.GravityShards;
            // Held light fire spins the orbits up as it winds up.
            float whirl = 1f + 1.5f * fx.FireRamp;
            float sizeScale = fx.SizeScale;
            // Charging lifts the loaded pieces into a fan above and behind the King, heads toward the aim (키네시스).
            Vector3 aim = tighten > 0f ? fx.AimDirection() : Vector3.forward;
            Vector3 aimRight = Vector3.Cross(Vector3.up, aim);
            float fanBlend = Mathf.SmoothStep(0f, 1f, tighten);
            fanRing = 1.05f * scale * Mathf.Sqrt(sizeScale);
            fanCenter = king + Vector3.up * (1.35f * scale) + aim * (0.15f * scale);
            if (tighten > 0f) fanAim = aim;
            // The volley seats round by round (OrbitBullets.Charged: one at once, then one every SeatSeconds, at most
            // VolleyCap): the lowest loaded slots leave their orbits for the half-ring one at a time, with a click and a
            // flare that grow and shift colour with each round; the rounds still in orbit spin faster meanwhile.
            int charged = show ? fx.Charged : 0;
            float power = charged / (float)OrbitBullets.VolleyCap;
            for (int i = 0; i < slots.Length; i++)
            {
                bool on = show && i < count;
                var t = slots[i];
                if (t.gameObject.activeSelf != on) { t.gameObject.SetActive(on); trails[i].Clear(); }
                if (!on) continue;
                bool ready = i < loaded;
                bool inVolley = charging && ready && i < charged;
                if (inVolley && seatAt[i] < 0f) seatAt[i] = Time.time;
                else if (!inVolley) { seatAt[i] = -1f; seated[i] = false; }
                // 0 = in its orbit, 1 = in its place on the half-ring. Charging: only the seated rounds go; otherwise the
                // ones that were in the ring ease back with the shared blend (a cancelled charge).
                float seat = inVolley ? Mathf.Clamp01((Time.time - seatAt[i]) / SeatMove) : 0f;
                float slotBlend = charging ? (inVolley ? Mathf.SmoothStep(0f, 1f, seat) : 0f) : inFan[i] ? fanBlend : 0f;
                Material material = !ready ? emptyMat : gravity ? OrbitBulletFx.GravityMaterial : OrbitBulletFx.RoundMaterial;
                if (slotRenderers[i].sharedMaterial != material) slotRenderers[i].sharedMaterial = material;
                var shadows = ready ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                if (slotRenderers[i].shadowCastingMode != shadows) slotRenderers[i].shadowCastingMode = shadows;
                bool streak = ready && slotBlend > 0.2f;
                if (trails[i].emitting != streak) trails[i].emitting = streak;

                // Kepler-ish: the inner orbits run faster. The pieces float upright, turning slowly and swaying. A slot's
                // orbit (orbitOf) stays with its round when the slots shift after a volley (Consume).
                int o = orbitOf[i];
                float share = RadiusShare[o];
                // Rounds waiting in orbit during a charge spin faster.
                float rush = charging && ready && !inVolley ? 1f + OrbitRush : 1f;
                orbitAngle[i] = Mathf.Repeat(orbitAngle[i] + BaseDegPerSec / (share * Mathf.Sqrt(share)) * whirl * rush * dt, 360f);
                float radius = OrbitRadius * share * scale * Mathf.Sqrt(sizeScale);
                Quaternion plane = Quaternion.Euler(0f, o * 137.5f, 0f) * Quaternion.Euler(Tilt[o], 0f, 0f);
                float a = orbitAngle[i] * Mathf.Deg2Rad;
                Vector3 at = chest + plane * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius * 0.88f);
                spinAngle[i] += SelfSpin[o] * whirl * rush * dt;
                float sway = Time.time * 1.2f + o * 1.7f;
                Quaternion turn = Quaternion.AngleAxis(spinAngle[i], Vector3.up) *
                    Quaternion.Euler(9f * Mathf.Sin(sway), 0f, 9f * Mathf.Cos(sway * 0.9f));
                if (ready && slotBlend > 0f)
                {
                    // The seated rounds take their places on a half-ring above the King's head, across the aim (a 키네시스
                    // crown of weapons, above the crosshair and out of the camera's way); they spin up about their aim. The
                    // places ease, so the ring opens up smoothly as each round joins it.
                    int inRing = charging ? Mathf.Max(1, charged) : Mathf.Max(1, loaded);
                    float half = (inRing - 1) * 0.5f;
                    float target = !charging ? fanU[i] : inRing > 1 ? Mathf.Clamp((i - half) / half, -1f, 1f) : 0f;
                    fanU[i] = inFan[i] ? Mathf.MoveTowards(fanU[i], target, dt * 5f) : target;
                    inFan[i] = true;
                    float arc = (90f - 72f * fanU[i]) * Mathf.Deg2Rad;
                    Vector3 fanAt = fanCenter + (aimRight * Mathf.Cos(arc) + Vector3.up * Mathf.Sin(arc)) * fanRing;
                    if (charged >= OrbitBullets.VolleyCap) fanAt += Random.insideUnitSphere * 0.012f;   // straining when full
                    Quaternion fanTurn = Quaternion.LookRotation(aim) * Quaternion.AngleAxis(spinAngle[i] * 4f, Vector3.forward) * HeadFirst;
                    at = Vector3.Lerp(at, fanAt, slotBlend);
                    turn = Quaternion.Slerp(turn, fanTurn, slotBlend);
                    if (inVolley && seat >= 1f && !seated[i])
                    {
                        // Seated: a click, and a flare and ring where it locks in — bigger and further along the colour
                        // ramp with each round of the volley.
                        seated[i] = true;
                        int k = i + 1;
                        Color c = SeatColor(k);
                        RangedFx.Burst(fanAt, (0.32f + 0.08f * k) * scale, c, 0.1f);
                        ShockRing.Spawn(fanAt, aim, 0.04f * scale, (0.26f + 0.06f * k) * scale, 0.14f + 0.01f * k, 0f, 0.3f, c);
                        Sfx.Play("ITM_OrbitSeat", fx.P.FlatPos, 0.5f * i);   // each round of the volley half a semitone higher
                    }
                }
                else inFan[i] = false;
                // A refused volley: the loaded rounds shudder for a moment.
                float refuse = Mathf.Clamp01(1f - (Time.time - refusedAt) / RefuseSeconds);
                if (ready && refuse > 0f) at += Random.insideUnitSphere * (0.05f * scale * refuse);
                slotAt[i] = at;
                t.SetPositionAndRotation(at, turn);
                float pop = popAt[i] < 0f ? 1f : Mathf.Clamp01((Time.time - popAt[i]) / PopSeconds);
                float grow = pop < 1f ? PoseTrack.Curve(Ease.OutBack, pop) : 1f;
                // The same size the round has once thrown (OrbitBulletFx.Launch), so nothing jumps at the release.
                float roundSize = Size * scale * sizeScale * (ready ? grow : 0.6f);
                t.localScale = Vector3.one * roundSize;
                UpdateGlow(i, inVolley && slotBlend > 0.05f, at, camFwd, roundSize, power, slotBlend, SeatColor(Mathf.Max(1, charged)));
                UpdateOrb(i, ready, slotBlend);
            }

            // 100만 볼트: small cyan arcs spin round the loaded rounds, a few at a time.
            if (playing && loaded > 0 && MillionVolt.Held(p))
            {
                voltClock = Mathf.Min(voltClock + dt, VoltEvery * 4f);
                float r = 0.24f * scale * Mathf.Sqrt(sizeScale);
                while (voltClock >= VoltEvery)
                {
                    voltClock -= VoltEvery;
                    int i = voltNext % loaded;
                    voltNext = i + 1;
                    MillionVolt.Spin(slotAt[i], r, Time.time * 900f + i * 47f);
                }
            }

            UpdateStages(playing && charging, charged, scale);
            UpdateBody(p, playing, charging, focus);

            if (playing && !BlackHoleSkill.Aiming && game.Rig != null) game.Rig.Aim(1f, tighten);
        }

        /// <summary>
        /// The King's body: when a round fires he takes its recoil — a short, small push back that settles (a deeper one for
        /// a volley) — and while charging he braces a little. Only while he is free to act (the controller's own poses —
        /// rolls, staggers — win otherwise); once done, his walking pose returns.
        /// </summary>
        void UpdateBody(PlayerController p, bool playing, bool charging, float focus)
        {
            if (!playing || !p.CanStartAction || p.InExternalAction)
            {
                posed = false;
                return;
            }
            float since = gestureAt < 0f ? -1f : Time.time - gestureAt;
            float len = gestureHeave ? VolleyRecoilSeconds : RecoilSeconds;
            BodyPose pose;
            if (since >= 0f && since < len)
            {
                // Snap back at the shot, then ease upright.
                float u = since / len;
                var kicked = gestureHeave ? BodyPose.P(tilt: -9f, squash: -0.06f) : BodyPose.P(tilt: -4f, squash: -0.025f);
                pose = u < 0.15f ? BodyPose.Lerp(default, kicked, PoseTrack.Curve(Ease.Out, u / 0.15f))
                    : BodyPose.Lerp(kicked, charging ? Brace(focus) : default, PoseTrack.Curve(Ease.InOut, (u - 0.15f) / 0.85f));
            }
            else if (charging) pose = Brace(focus);
            else
            {
                if (posed) p.SetPose(default);
                posed = false;
                return;
            }
            p.SetPose(pose);
            posed = true;
        }

        static BodyPose Brace(float focus) => BodyPose.P(tilt: -4f * focus, squash: -0.05f * focus);

        /// <summary>
        /// The haze round loaded round <paramref name="i"/> (follows it as its child; hidden while it is empty); it swirls
        /// faster as the volley gathers.
        /// </summary>
        void UpdateOrb(int i, bool ready, float fanBlend)
        {
            if (orbs[i] == null)
            {
                if (!ready) return;
                orbs[i] = ItemFx.Hold(OrbPrefab, slots[i], Vector3.zero);
                if (orbs[i] == null) return;
            }
            orbs[i].Visible = ready;
            // ItemFx plays every pack prefab with hierarchy scaling: the slot's own scale (the round's size) already applies.
            if (ready) orbs[i].Set(OrbHue, OrbPerRound, 1f + fanBlend);
        }

        /// <summary>
        /// A seated round's glow: a soft light behind it in the half-ring in the volley's current colour, growing and
        /// brightening round by round (<paramref name="power"/> = seated ÷ cap), throbbing once the volley is full.
        /// </summary>
        void UpdateGlow(int i, bool on, Vector3 at, Vector3 camFwd, float roundSize, float power, float fanBlend, Color tint)
        {
            var g = glows[i];
            if (g.gameObject.activeSelf != on) g.gameObject.SetActive(on);
            if (!on) return;
            float throb = power >= 1f ? 1f + 0.18f * Mathf.Sin(Time.time * 24f + i * 1.3f) : 1f;
            g.position = at - camFwd * 0.05f;
            g.rotation = Quaternion.LookRotation(camFwd);
            g.localScale = Vector3.one * roundSize * Mathf.Lerp(2.2f, 3.6f, power) * throb;
            glowBlock ??= new MaterialPropertyBlock();
            glowBlock.SetColor(BaseColorId, new Color(tint.r, tint.g, tint.b, (0.18f + 0.42f * power) * fanBlend));
            glowRenderers[i].SetPropertyBlock(glowBlock);
        }

        /// <summary>
        /// The heavy's look changes with every round seated: from the second one on, each sends a ring out of the half-ring
        /// along the aim, wider and further along the colour ramp (<see cref="SeatColor"/>), with a camera kick that grows;
        /// the last of the cap (<see cref="OrbitBullets.VolleyCap"/>) also sends a shockwave along the board.
        /// </summary>
        void UpdateStages(bool on, int charged, float scale)
        {
            if (!on) { stageCued = 0; return; }
            while (stageCued < charged)
            {
                stageCued++;
                if (stageCued < 2) continue;
                float s = 0.7f + 0.17f * stageCued;
                Color c = SeatColor(stageCued);
                ShockRing.Spawn(fanCenter, fanAim, fanRing * 0.5f, fanRing * 1.5f * s, 0.24f + 0.015f * stageCued, 0f, 0.18f + 0.03f * stageCued, c);
                bool full = stageCued >= OrbitBullets.VolleyCap;
                GameManager.Instance?.Rig?.Kick(full ? 0.12f : 0.012f * stageCued);
                if (!full) continue;
                ItemFx.Play("vfx_Shockwave_01", fx.P.FlatPos, c, 0.6f * scale, gap: 0.05f);
                Sfx.Play("PL_Dodge_Recharge", fx.P.FlatPos);
            }
        }

        void OnDestroy()
        {
            var p = fx != null ? fx.P : null;
            if (posed && p != null) p.SetPose(default);
            if (emptyMat != null) Destroy(emptyMat);
            if (glowMat != null) Destroy(glowMat);
        }
    }

    /// <summary>
    /// A black fragment fired down the aim line. A light round first whips round the King from where it floated — behind
    /// him, accelerating, drawing its arc — to the muzzle in front of his chest (<see cref="SwingSeconds"/>); then it fires
    /// — the muzzle blast, shock rings and recoil come at that instant — and leaves at its fastest, slowing to its cruising speed, top first and spinning
    /// like a rifled round, with a thin white trail of air and a shadow on the board. A round stops at the first piece it
    /// strikes; only the 벽력일섬 lane shot (<see cref="OrbitBullets.FastPierce"/>) and 검무's empowered round
    /// (<see cref="TempestCrown.RoundPierce"/>) cut through. Ghost rounds (오버 드라이브) are translucent white and leave a
    /// beat after the shot; ricochet shards (도탄) fly from one piece to the next. Neither spawns further shots.
    /// </summary>
    public sealed class OrbitBulletFx : MonoBehaviour
    {
        const float HelixRadius = 0.25f, HelixDegPerSec = 1080f, HelixGrowth = 1.2f, HitRadius = 0.3f;
        /// <summary>A round's size (× the King's scale × <see cref="OrbitBullets.SizeScale"/>): the same floating in its
        /// orbit or half-ring (<see cref="OrbitBulletsView"/>) and in flight.</summary>
        internal const float Size = 0.22f;
        /// <summary>A light round whips once round the King — out of its orbit, behind him — before it is released in front
        /// (<see cref="SwingSeconds"/>); a volley's rounds wait <see cref="VolleyChamberSeconds"/> in their half-ring.</summary>
        public const float SwingSeconds = 0.17f, VolleyChamberSeconds = 0.08f;
        /// <summary>Least sweep of the whip round the King (degrees): it always goes the long way, behind him.</summary>
        const float MinSwingDeg = 200f;
        const float RifleDegPerSec = 1500f, MuzzleBoost = 1.45f, BoostFade = 0.3f, DescendOver = 1.6f;
        /// <summary>Seconds between the rings riding with a flying round: at the muzzle, and once at cruising speed.</summary>
        const float RingEveryFast = 0.035f, RingEverySlow = 0.085f;
        /// <summary>A fragment flies top first: its up (+Y) turned onto the flight axis.</summary>
        static readonly Quaternion HeadFirst = Quaternion.FromToRotation(Vector3.up, Vector3.forward);
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        public Vector3 Direction { get; private set; }
        public int Volley { get; private set; }
        public bool Heavy { get; private set; }
        public bool Ghost { get; private set; }
        /// <summary>도탄's ricochet shard (belongs to no volley).</summary>
        public bool Bounce { get; private set; }
        /// <summary>검무's empowered light round.</summary>
        public bool Empowered { get; private set; }
        OrbitBullets owner;
        Vector3 origin, prevFlat, fanOffset;
        float phase, damage, reach, speed, travelled, radius, helixRadius, age, spin, chamber, axisY, size, aimReach, voltClock, ringClock;
        /// <summary>How hard this round's effects hit (<see cref="OrbitBullets.Punch"/>), fixed at launch.</summary>
        float punch = 1f;
        /// <summary>Flight trail prefab, its size per plain round and how many fly at once; the round's own violet haze
        /// (as in its orbit, <see cref="OrbitBulletsView"/>) rides with it [제안 - 개발 기본값].</summary>
        const string FlightTrail = "vfx_Projectile_02", FlightHaze = "Dark orb";
        const float TrailScale = 1.2f, HazePerRound = 1f / 0.35f;
        /// <summary>Most flying trails / hazes at once each: together they stay well inside ItemFx's 40 live effects.</summary>
        const int MaxFlightTrails = 12;
        float swingA0, swingA1, swingSweep, swingR0, swingR1, swingFromY;
        int hits, maxHits, muzzleRounds;
        bool ended, fired, fullShot, fan, swing, reaim, falloff;
        Transform model;
        TrailRenderer trail;
        readonly HashSet<EnemyBase> struck = new HashSet<EnemyBase>();
        // Afterimages: dark copies a few frames behind, fading out (only once fired).
        const int Ghosts = 3, History = 8;
        readonly Transform[] ghosts = new Transform[Ghosts];
        readonly Vector3[] pastAt = new Vector3[History];
        readonly Quaternion[] pastTurn = new Quaternion[History];
        int pastCount, pastHead;

        static Material gravityMat, ghostMat;
        static readonly Material[] afterMats = new Material[Ghosts];
        /// <summary>블랙홀 E held: the fragments turn into dark violet gravity glass.</summary>
        internal static Material GravityMaterial => gravityMat ??= MaterialLib.Get(new Color(0.03f, 0.02f, 0.05f), 0.95f, 0.6f, new Color(0.18f, 0.12f, 0.3f));
        static Material GhostMaterial => ghostMat ??= MaterialLib.Transparent(new Color(1f, 1f, 1f, 0.35f), new Color(0.6f, 0.6f, 0.6f));
        static Material AfterMaterial(int i) => afterMats[i] ??= MaterialLib.Transparent(new Color(0.04f, 0.04f, 0.05f, 0.42f - 0.13f * i));
        /// <summary>The rounds: plain black beads (a sphere ×<see cref="RoundDiameter"/>, so a round's size scales it).</summary>
        const float RoundDiameter = 1.25f;
        static Mesh roundMesh;
        static Material roundMat;
        internal static Mesh RoundMesh
        {
            get
            {
                if (roundMesh != null) return roundMesh;
                var probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var src = probe.GetComponent<MeshFilter>().sharedMesh;
                var v = src.vertices;
                for (int i = 0; i < v.Length; i++) v[i] *= RoundDiameter;
                roundMesh = new Mesh { name = "Orbit Round", vertices = v, normals = src.normals, uv = src.uv, triangles = src.triangles };
                roundMesh.RecalculateBounds();
                Object.Destroy(probe);
                return roundMesh;
            }
        }
        /// <summary>Glossy black glass: the board's lights glint on it.</summary>
        internal static Material RoundMaterial => roundMat ??= MaterialLib.Get(new Color(0.025f, 0.025f, 0.03f), 0.93f, 0.55f);

        /// <summary>A black round (<see cref="RoundMesh"/>, <see cref="RoundMaterial"/>); no collider.</summary>
        internal static Transform Round(string name, Transform parent, float size, bool shadows)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localScale = Vector3.one * size;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = RoundMesh;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = RoundMaterial;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = true;
            return t;
        }

        /// <summary>The weapon's trail look: a white streak of air, full at the head and gone at the tail.</summary>
        internal static void StyleTrail(TrailRenderer tr, float time, float width, Material m)
        {
            tr.time = time;
            tr.minVertexDistance = 0.03f;
            tr.widthMultiplier = width;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.3f, 0.6f), new Keyframe(1f, 0f));
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.45f, 0.35f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            tr.sharedMaterial = m;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
        }

        /// <param name="from">Where the round was floating. A light round whips from there round behind the King to the muzzle
        /// and is thrown; a volley's round is thrown straight from its place above the King, converging on the aim line.
        /// Null: it flies from the muzzle (ghost rounds after <paramref name="delay"/>, ricochet shards at once).</param>
        /// <param name="muzzleRounds">The rounds of this shot when this round carries its muzzle blast (one per shot), else 0.</param>
        /// <param name="delay">Extra seconds before the throw (a volley's rounds leave one after another; ghost rounds trail the shot).</param>
        /// <param name="empowered">검무's empowered round: bigger, piercing, its own muzzle burst (the damage comes in <paramref name="damage"/>).</param>
        /// <param name="skip">A piece the round never strikes (the one a ricochet shard bounces off).</param>
        internal static void Launch(OrbitBullets owner, Vector3 muzzle, Vector3 dir, float phase, float damage,
            float reach, int volley, bool heavy, bool fast, bool ghost = false, bool bounce = false,
            Vector3? from = null, int muzzleRounds = 0, bool full = false, float delay = 0f, bool empowered = false,
            EnemyBase skip = null)
        {
            var go = new GameObject(ghost ? "Orbit Ghost Shard" : bounce ? "Orbit Ricochet Shard" : "Orbit Shard");
            var b = go.AddComponent<OrbitBulletFx>();
            empowered &= !ghost && !bounce;
            bool hot = (heavy || empowered) && !ghost && !bounce;
            float grow = empowered ? TempestCrown.RoundSize : 1f;
            b.owner = owner;
            b.Volley = volley;
            b.Heavy = heavy;
            b.Ghost = ghost;
            b.Bounce = bounce;
            b.Empowered = empowered;
            bool lane = fast && !bounce && !ghost;
            b.maxHits = lane ? OrbitBullets.FastPierce : empowered ? 1 + TempestCrown.RoundPierce : 1;
            b.falloff = lane;
            if (skip != null) b.struck.Add(skip);
            // The attack range widens the hit in full and grows the round (SizeScale).
            b.radius = HitRadius * grow * owner.RangeScale;
            b.axisY = owner.ShotHeight;
            b.fan = heavy && from.HasValue;
            // A round held before its throw (whipped, waiting in the half-ring, or a ghost trailing the shot) re-aims when it
            // flies, so it goes down the aim line as it is at that moment and ends where the line ends.
            b.reaim = !bounce && (from.HasValue || delay > 0f);
            b.aimReach = reach;
            if (b.fan)
            {
                // Thrown from where it floats (carried along with the King until then), converging on the aim line's end.
                Vector3 f = from.Value;
                Vector3 end = owner.P.FlatPos + dir * reach;
                Vector3 flat = end - new Vector3(f.x, 0f, f.z);
                b.Direction = flat.sqrMagnitude > 0.01f ? flat.normalized : dir;
                b.origin = f;
                b.fanOffset = f - owner.P.FlatPos;
                b.helixRadius = 0f;
                b.chamber = VolleyChamberSeconds + delay;
                b.prevFlat = new Vector3(f.x, 0f, f.z);
            }
            else
            {
                b.Direction = dir;
                b.origin = new Vector3(muzzle.x, b.axisY, muzzle.z);
                b.helixRadius = heavy && !fast ? HelixRadius : 0f;
                b.chamber = from.HasValue ? SwingSeconds + delay : delay;
                if (from.HasValue)
                {
                    // The whip: from where it floats, round behind the King, to the muzzle in front of him.
                    Vector3 c = muzzle - dir * (0.5f * owner.P.ModelScale);
                    Vector3 rel = from.Value - new Vector3(c.x, 0f, c.z);
                    b.swingFromY = from.Value.y;
                    b.swingR0 = Mathf.Clamp(new Vector2(rel.x, rel.z).magnitude, 0.6f, 1.6f);
                    b.swingR1 = 0.5f * owner.P.ModelScale;
                    b.swingA0 = Mathf.Atan2(rel.z, rel.x);
                    b.swingA1 = Mathf.Atan2(dir.z, dir.x);
                    float a1 = b.swingA1;
                    // Go round the way that passes behind him (a1 + π), at least MinSwingDeg.
                    float ccw = Mathf.Repeat(a1 - b.swingA0, Mathf.PI * 2f);
                    float behind = Mathf.Repeat(a1 + Mathf.PI - b.swingA0, Mathf.PI * 2f);
                    float sweep = behind < ccw ? ccw : ccw - Mathf.PI * 2f;
                    if (Mathf.Abs(sweep) < MinSwingDeg * Mathf.Deg2Rad) sweep += Mathf.Sign(sweep) * Mathf.PI * 2f;
                    b.swingSweep = sweep;
                    b.swing = true;
                }
                b.prevFlat = new Vector3(muzzle.x, 0f, muzzle.z);
            }
            b.muzzleRounds = muzzleRounds;
            b.fullShot = full;
            b.phase = phase;
            b.spin = phase;
            b.damage = damage;
            b.punch = owner.LaunchPunch(damage, heavy);
            b.reach = reach;
            b.speed = OrbitBullets.SpeedSquares * GameManager.TileSize;
            go.transform.SetPositionAndRotation(from.HasValue ? from.Value : b.origin, Quaternion.LookRotation(b.Direction, Vector3.up));
            b.size = Size * owner.P.ModelScale * owner.SizeScale * grow * (ghost || bounce ? 0.8f : 1f);
            b.model = Round("Round", go.transform, b.size, !ghost);
            if (ghost) b.model.GetComponent<MeshRenderer>().sharedMaterial = GhostMaterial;
            else if (owner.GravityShards) b.model.GetComponent<MeshRenderer>().sharedMaterial = GravityMaterial;
            else
                ItemFx.Play(FlightHaze, go.transform.position, OrbitBulletsView.OrbHue, b.size * HazePerRound, life: 3f,
                    follow: go.transform, gap: 0f, cap: MaxFlightTrails);
            // A ghost round waiting to trail the shot stays unseen until it flies.
            if (ghost && b.chamber > 0f) b.model.gameObject.SetActive(false);
            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(go.transform, false);
            b.trail = trailGo.AddComponent<TrailRenderer>();
            // A harder round draws a wider, longer streak of air (the speed of it reads with its weight).
            float streak = Mathf.Sqrt(b.punch);
            StyleTrail(b.trail, (hot ? 0.22f : 0.15f) * Mathf.Min(1.6f, streak), b.size * (hot ? 0.9f : 0.65f) * Mathf.Min(1.8f, streak), OrbitShotFx.Trail);
            b.trail.emitting = b.swing;   // the whip round the King draws its arc; a held volley round shows none
            b.Pose(0f);
            if (b.chamber <= 0f) b.Fire();
        }

        /// <summary>
        /// The round is thrown: the trail starts (a whipped round's keeps its arc), the shot's carrier round sets off the blast
        /// (a volley's other rounds each give a small one), and the afterimages begin.
        /// </summary>
        void Fire()
        {
            fired = true;
            if (reaim) Reaim();
            if (!swing) trail.Clear();
            trail.emitting = true;
            // The pack trail (Gabriel Aguiar's projectile, copied as "vfx_Projectile_02"): a violet streak of energy behind
            // the round; it follows the round and fades out on its own once the round is gone. Not on ghost rounds.
            if (!Ghost)
                ItemFx.Play(FlightTrail, transform.position, null, TrailScale * size / Size, Quaternion.LookRotation(Direction),
                    life: 3f, follow: transform, gap: 0f, cap: MaxFlightTrails);

            if (muzzleRounds > 0) OrbitShotFx.Muzzle(transform.position, Direction, muzzleRounds, Heavy, fullShot, punch);
            else if (fan) OrbitShotFx.Throw(transform.position, Direction, punch);
            if (Empowered)
            {
                // 검무's empowered round: a blue slash bursts across the muzzle with white sparks.
                float s = owner.P.ModelScale;
                ItemFx.Play("AoE slash blue", transform.position, null, 0.9f * s, Quaternion.LookRotation(Direction), gap: 0.05f);
                ItemFx.Play("Sparks explode white", transform.position, null, 0.8f * s, gap: 0.05f);
                Sfx.Play("ATK_Whip_2", transform.position);
            }
            if (Ghost) { model.gameObject.SetActive(true); return; }
            var mesh = model.GetComponent<MeshFilter>().sharedMesh;
            for (int i = 0; i < Ghosts; i++)
            {
                var g = new GameObject("Afterimage " + i).transform;
                g.SetParent(transform, false);
                g.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterial = AfterMaterial(i);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                g.localScale = model.localScale;
                g.gameObject.SetActive(false);
                ghosts[i] = g;
            }
        }

        /// <summary>
        /// At the throw: the aim as it is now. A whipped round leaves the muzzle down the aim line and stops where the line
        /// ends; a volley's round flies from its place in the half-ring to that end point. (The HUD draws the same line:
        /// <see cref="OrbitBullets.AimDirection"/> from the King, <see cref="OrbitBullets.AimReach"/> long.)
        /// </summary>
        void Reaim()
        {
            var p = owner.P;
            Vector3 d = owner.AimDirection();
            Vector3 end = p.FlatPos + d * aimReach;
            if (fan)
            {
                origin = transform.position;
                // Smart targeting: a volley round picks its own piece (see OrbitBullets.PickVolleyTarget) and flies just
                // past it; with nothing to pick it goes down the aim line as before.
                float past = 0f;
                if (Heavy && !Ghost && owner.PickVolleyTarget(Volley, damage, out var target))
                {
                    end = target.FlatPos;
                    past = target.Radius + 1f;
                }
                Vector3 to = end - new Vector3(origin.x, 0f, origin.z);
                Direction = to.sqrMagnitude > 0.01f ? to.normalized : d;
                reach = Mathf.Max(0.5f, to.magnitude + past);
            }
            else
            {
                Vector3 m = owner.MuzzleAt(d);
                origin = new Vector3(m.x, axisY, m.z);
                Direction = d;
                reach = Mathf.Max(0.5f, (end - new Vector3(m.x, 0f, m.z)).magnitude);
                p.transform.rotation = Quaternion.LookRotation(d);
            }
            travelled = 0f;
            prevFlat = new Vector3(origin.x, 0f, origin.z);
            transform.rotation = Quaternion.LookRotation(Direction, Vector3.up);
        }

        void Update()
        {
            var p = owner != null ? owner.P : null;
            if (p == null || p.IsDead || p.LightOverride != owner) { End(false); return; }
            float dt = Time.deltaTime;
            if (dt <= 0f || GameManager.Instance == null || GameManager.Instance.Paused) return;
            age += dt;
            if (!fired)
            {
                // Before the throw: a light round whips round the King, a volley's round trembles in place; both spin up.
                Pose(dt);
                if (age < chamber) return;
                Fire();
            }
            // Fastest as it is flung, easing down to the cruising speed.
            float flight = age - chamber;
            float mul = Mathf.Lerp(MuzzleBoost, 1f, Mathf.Clamp01(flight / BoostFade));
            travelled += speed * mul * dt;
            Pose(dt);
            // 100만 볼트: a small cyan arc spins round the flying round.
            if (!Bounce && (voltClock -= dt) <= 0f && MillionVolt.Held(p))
            {
                voltClock = 0.06f;
                MillionVolt.Spin(model.position, size * 0.9f, age * 1400f);
            }
            // The shot's wave rides with the round: rings punch out round it as it flies, closest together as it leaves
            // the muzzle and spacing out as it slows (ghost rounds and ricochets draw none).
            if (!Ghost && !Bounce && (ringClock -= dt) <= 0f)
            {
                float boost = Mathf.Clamp01(flight / BoostFade);
                ringClock = Mathf.Lerp(RingEveryFast, RingEverySlow, boost) / Mathf.Clamp(Mathf.Sqrt(punch), 0.8f, 1.6f);
                bool hot = Heavy || Empowered;
                float r = size * (hot ? 1.1f : 0.85f);
                OrbitShotFx.FlightRing(model.position - Direction * (size * 0.6f), Direction, r, hot, punch);
            }

            Vector3 flatNow = new Vector3(transform.position.x, 0f, transform.position.z);
            if (Sweep(prevFlat, flatNow)) return;
            prevFlat = flatNow;

            float half = GameManager.PlayableHalf + 1f;
            if (travelled >= reach || Mathf.Abs(flatNow.x) > half || Mathf.Abs(flatNow.z) > half) End(true);
        }

        /// <summary>Places the round: held (pulled into the muzzle, or trembling where it floats), then on its flight line
        /// (a volley's rounds descending to chest height as they go), top first and spinning about it like a rifled round.</summary>
        void Pose(float dt)
        {
            Vector3 axis = origin + Direction * travelled;
            if (fan)
            {
                // Until the throw it rides along with the King in its place in the half-ring.
                if (!fired) axis = owner.P.FlatPos + fanOffset + Random.insideUnitSphere * (0.015f * size / Size);
                else axis.y = Mathf.Lerp(origin.y, axisY, Mathf.SmoothStep(0f, 1f, travelled / DescendOver));
                transform.position = axis;
            }
            else
            {
                float a = (phase + HelixDegPerSec * (travelled / speed)) * Mathf.Deg2Rad;
                float r = helixRadius * Mathf.Clamp01(travelled / HelixGrowth);
                Vector3 right = Vector3.Cross(Vector3.up, Direction);
                Vector3 at = axis + (right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * r;
                if (swing && !fired)
                {
                    // Accelerating round the King as he is now (it moves with him): slow off its orbit, fastest as it
                    // comes round to the front — where the aim points now, so the release lines up with the aim line.
                    float u = Mathf.Clamp01(age / Mathf.Max(0.01f, chamber));
                    float e = u * u;
                    Vector3 live = owner.AimDirection();
                    float drift = Mathf.DeltaAngle(swingA1 * Mathf.Rad2Deg, Mathf.Atan2(live.z, live.x) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    float ang = swingA0 + (swingSweep + drift) * e;
                    float rad = Mathf.Lerp(swingR0, swingR1, e);
                    at = owner.P.FlatPos + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * rad;
                    at.y = Mathf.Lerp(swingFromY, axisY, e);
                }
                transform.position = at;
            }
            float windUp = fired ? 1f : Mathf.Clamp01(age / Mathf.Max(0.01f, chamber));
            spin += RifleDegPerSec * windUp * dt;
            model.localRotation = Quaternion.AngleAxis(spin, Vector3.forward) * HeadFirst;
            if (!fired || ghosts[0] == null) return;
            // Record this frame, then set each afterimage 2, 4, 6 frames back.
            pastHead = (pastHead + 1) % History;
            pastAt[pastHead] = model.position;
            pastTurn[pastHead] = model.rotation;
            pastCount = Mathf.Min(pastCount + 1, History);
            for (int i = 0; i < Ghosts; i++)
            {
                int back = 2 * (i + 1);
                bool show = pastCount > back;
                if (ghosts[i].gameObject.activeSelf != show) ghosts[i].gameObject.SetActive(show);
                if (!show) continue;
                int k = (pastHead - back + History) % History;
                ghosts[i].SetPositionAndRotation(pastAt[k], pastTurn[k]);
            }
        }

        /// <summary>Strikes the pieces along this frame's path (no tunnelling at low frame rates). True when the bullet is spent.</summary>
        bool Sweep(Vector3 a, Vector3 b)
        {
            var game = GameManager.Instance;
            if (game == null) return false;
            scratch.Clear();
            scratch.AddRange(game.Enemies);
            Vector3 seg = b - a;
            float len2 = seg.sqrMagnitude;
            for (int attempt = 0; attempt < scratch.Count; attempt++)
            {
                EnemyBase nearest = null;
                float nearestT = float.PositiveInfinity;
                foreach (var e in scratch)
                {
                    if (e == null || e.IsDead || !e.Targetable || struck.Contains(e)) continue;
                    Vector3 c = e.FlatPos;
                    float t = len2 > 1e-6f ? Mathf.Clamp01(Vector3.Dot(c - a, seg) / len2) : 0f;
                    float reachR = radius + e.Radius;
                    if (t >= nearestT || (a + seg * t - c).sqrMagnitude > reachR * reachR) continue;
                    nearest = e;
                    nearestT = t;
                }
                if (nearest == null) break;
                struck.Add(nearest);
                float dealt = owner.Strike(this, nearest, damage * (hits == 0 || !falloff ? 1f : OrbitBullets.FastPierceFalloff));
                if (dealt <= 0f) continue;
                if (++hits >= maxHits)
                {
                    // It lodges in the piece for a beat, then shatters (the impact already flashed).
                    if (!Ghost) OrbitShotFx.Embed(model, nearest, model.position, Direction);
                    End(false);
                    return true;
                }
                if (owner == null || owner.P == null) return true;
            }
            return false;
        }

        void End(bool burst)
        {
            if (ended) return;
            ended = true;
            if (burst) RangedFx.Burst(transform.position, Heavy ? 0.8f : 0.55f, OrbitShotFx.White, 0.15f);
            if (trail != null)
            {
                trail.transform.SetParent(null, true);
                trail.emitting = false;
                trail.autodestruct = true;
                trail = null;
            }
            owner?.ProjectileEnded(this);
            Destroy(gameObject);
        }
    }
}
