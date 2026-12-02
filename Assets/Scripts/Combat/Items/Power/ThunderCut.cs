using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 벽력일섬 (ks_thunder, heavy core, rework v0.4): the heavy charges in 0.24 / 0.72 s (min / full) and becomes a narrow
    /// 8 m lightning rush (lane half-width 0.38 m, 0.18 s) dealing 70% of the plain heavy. Every DIRECT heavy blow is a
    /// guaranteed crit, and a bolt from the sky strikes the piece as a separate Derived hit of 40% of that blow
    /// (sourceId <see cref="BoltSourceId"/>, fixed damage, never a crit — so 연쇄 번개 never fires off it).
    /// When a charged rush lands a hit, the King follows up on his own with 2 full-charge rushes, 0.25 s apart (each one
    /// 0.25 s after the previous cut), each aimed at the piece within the rush's reach that is FARTHEST from him; a follow-up
    /// with no piece in reach is skipped. The follow-ups never start another chain; a new charged heavy restarts it.
    /// Bullet mode (공전 탄환) never offers this core; if it is held anyway the volley replaces the rush (OrbitBullets reads
    /// <see cref="Key"/>, <see cref="ChargeFactor"/>, <see cref="ChainWindow"/>), the crits and bolts still apply to the
    /// volley's direct shots, and no automatic rush ever starts.
    /// The rush itself comes through <see cref="PlayerController.HeavyOverride"/>.
    /// </summary>
    public sealed class ThunderCut : ItemEffect
    {
        public const string Key = "ks_thunder";
        public const string BoltSourceId = "thunder_bolt";
        /// <summary>Charge-time factor on the base 1 / 3 s heavy (≈ 0.25 / 0.7 s).</summary>
        public const float ChargeFactor = 0.24f;
        /// <summary>Direct damage against the plain heavy.</summary>
        public const float DamageFactor = 0.7f;
        public const float Distance = 8f, LaneHalfWidth = 0.38f, DashSeconds = 0.18f;
        /// <summary>OrbitBullets' fast-core volley: seconds a hit leaves open for its next chained shot.</summary>
        public const float ChainWindow = 0.45f;
        /// <summary>The sky bolt's share of the direct blow it follows.</summary>
        public const float BoltShare = 0.4f;
        /// <summary>Automatic full-charge rushes after a charged rush hits, and the gap after each cut.</summary>
        const int AutoRushes = 2;
        const float AutoGap = 0.25f;
        /// <summary>How long a due follow-up may wait for the King to be free (a roll, a stagger) before the chain is dropped.</summary>
        const float AutoGrace = 0.5f;
        static readonly Color Bolt = new Color(0.62f, 0.86f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new ThunderCut());

        static readonly System.Func<float, AttackDef> rush = Rush;

        readonly RushWatch autoWatch = new RushWatch();
        AttackDef heavyDef;
        float crackle, autoAt = -1f;
        int autoLeft, strikesThisFrame, strikeFrame = -1;
        /// <summary>The charged rush under way may still start the chain (its first direct hit does).</summary>
        bool armed;
        /// <summary>This effect is starting one of its own rushes (its OnHeavyRelease comes inside the call).</summary>
        bool starting;

        bool Orbit => P.Has(OrbitBullets.EffectId);

        public override void OnAcquire() => P.HeavyOverride = rush;

        public override void OnRemove()
        {
            if (P.HeavyOverride == rush) P.HeavyOverride = null;
            StopChain();
        }

        public override void ModifyStats(PlayerStats s)
        {
            s.heavyChargeTimeMult *= ChargeFactor;
            s.heavyDamageMult *= DamageFactor;
        }

        /// <summary>
        /// The lightning rush at <paramref name="charge"/> (0–1): springs out, runs 8 m down a narrow lane in 0.18 s
        /// marking what it passes, and strikes them all at once with a short front cut. Damage grows with the charge
        /// (the item's 70% comes from <see cref="PlayerStats.heavyDamageMult"/>).
        /// </summary>
        static AttackDef Rush(float charge)
        {
            var b = Balance.D.player;
            charge = Mathf.Clamp01(charge);
            float damage = Mathf.Lerp(b.heavyDamage, b.heavyDamageMax, charge);
            const float launch = 0.04f;
            float cut = launch + DashSeconds;
            float duration = cut + 0.3f;
            return new AttackDef
            {
                name = "Thunder Flash Cut", duration = duration, cancelAt = cut + 0.16f, dodgeCancelAt = cut + 0.05f,
                cost = 0f, heavy = true, sfx = "ATK_Charge", lockFacing = true, pierce = true, oncePerTarget = true, charge = charge,
                pose = new PoseTrack()
                    .Key(0f, AttackStyles.RushCrouch)
                    .Key(launch, BodyPose.P(tilt: 52f, squash: 0.18f), Ease.Out)
                    .Key(cut - 0.03f, BodyPose.P(tilt: 48f, spin: -30f, squash: 0.1f), Ease.Linear)
                    .Key(cut + 0.04f, BodyPose.P(tilt: 60f, spin: 30f, squash: -0.12f), Ease.Out)
                    .Key(cut + 0.14f, BodyPose.P(tilt: -6f, lift: 0.08f, squash: 0.04f), Ease.Out)
                    .Key(duration, BodyPose.P(), Ease.InOut),
                hits = new[]
                {
                    // The lane: marks every piece the flash passes through.
                    new HitWindow { start = launch, end = cut, shape = HitShape.Circle, range = LaneHalfWidth, damage = damage, mark = true },
                    // The cut: everything marked plus a short reach ahead is struck at once.
                    new HitWindow
                    {
                        start = cut, end = cut + 0.05f, range = 1.4f, arc = 100f, frontOnly = true, damage = damage,
                        hitStop = Mathf.Lerp(0.06f, 0.1f, charge), ownHitStop = true,
                        shake = Mathf.Lerp(0.3f, 0.55f, charge), kick = Mathf.Lerp(0.4f, 0.7f, charge),
                        sparkRing = Mathf.RoundToInt(Mathf.Lerp(20f, 40f, charge)), sfx = "ATK_Whip_2",
                        slash = true, sweepFrom = -50f, sweepTo = 50f,
                    },
                },
                cues = new[]
                {
                    new FxCue { time = cut - 0.04f, kind = SlashFxKind.SlashBVertical, scale = 2f, height = 1.3f, roll = 180f, lifeScale = 0.8f, sfx = "ATK_Whip_1" },
                },
                moves = new[] { new MoveSeg(launch, cut, Distance, Ease.Out) },
            };
        }

        // ---------------------------------------------------------------- guaranteed crit and the sky bolt

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.isHeavy && h.kind == DamageKind.Direct && h.target != null) h.presetCrit = true;
        }

        public override void OnHit(HitContext h)
        {
            if (!h.isHeavy || h.kind != DamageKind.Direct || h.target == null || h.finalDamage <= 0f) return;
            SkyStrike(h.target);
            // The bolt is its own blow: fixed 40% of the direct hit (dead pieces simply don't take it).
            P.DealFixed(h.target, h.finalDamage * BoltShare, BoltSourceId, h.direction);
            if (!armed || Orbit) return;
            armed = false;
            autoLeft = AutoRushes;
            autoAt = Time.time + AutoGap;
        }

        /// <summary>The bolt from the sky onto the struck piece (its look; a few per frame at most).</summary>
        void SkyStrike(EnemyBase e)
        {
            if (strikeFrame != Time.frameCount) { strikeFrame = Time.frameCount; strikesThisFrame = 0; }
            if (strikesThisFrame++ >= 3) return;
            Vector3 at = e.Visual.position + Vector3.up * 1.1f;
            Vector3 sky = at + new Vector3(Random.Range(-0.8f, 0.8f), 6.5f, Random.Range(-0.8f, 0.8f));
            LightningFx.Arc(sky, at, 0.3f, 0.6f);
            LightningFx.Impact(at, 4, 9);
            e.Flash(new Color(1.2f, 1.6f, 2.2f), 0.08f);
            if (strikesThisFrame == 1)
            {
                Sfx.Play("HIT_Crit_3", at);
                Sfx.Play("IMP_CrackBurst", at);
            }
        }

        // ---------------------------------------------------------------- the automatic follow-up rushes

        public override void OnAttackStart(AttackInfo a)
        {
            if (a.heavy) heavyDef = a.def;
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            BoltLane(hv);
            if (Orbit) { StopChain(); return; }
            if (hv.followUp && starting)
            {
                // One of the chain's own rushes: the next one waits for this one's cut.
                autoWatch.Begin(heavyDef, hv);
                return;
            }
            // A new charged heavy (or another effect's rush) starts over: only a charged rush arms the chain.
            StopChain();
            armed = !hv.followUp;
        }

        public override void OnHeavyEnd(HeavyInfo hv)
        {
            armed = false;
            // The chain's rush was cut short before its cut (a roll, a stagger): the player took over.
            if (autoWatch.Active) StopChain();
        }

        void StopChain()
        {
            autoLeft = 0;
            autoAt = -1f;
            autoWatch.Cancel();
        }

        public override void Tick(float dt)
        {
            // Charging: the King crackles once the charge (melee or volley) is full; the lightning that hurts waits for the blow.
            var orbit = P.Hub.Get<OrbitBullets>();
            bool full = orbit != null ? orbit.IsCharging && orbit.Focus >= 1f : P.IsCharging && P.ChargeLevel >= 1f;
            if (full)
            {
                crackle -= dt;
                if (crackle <= 0f)
                {
                    crackle = 0.12f;
                    Vector3 c = P.transform.position + Vector3.up * 1.1f * P.ModelScale;
                    LightningFx.Arc(c + Random.insideUnitSphere * 0.3f, c + Random.onUnitSphere * 0.9f * P.ModelScale, 0.1f, 0.25f, false);
                }
            }

            if (autoWatch.Tick(P) && autoLeft > 0) autoAt = Time.time + AutoGap;
            if (autoLeft <= 0 || autoAt < 0f || Time.time < autoAt) return;
            if (Orbit || Time.time > autoAt + AutoGrace) { StopChain(); return; }
            if (!FarthestInReach(out Vector3 toward))
            {
                // Nothing in reach: this follow-up is skipped, the next one still gets its turn.
                autoLeft--;
                autoAt = autoLeft > 0 ? Time.time + AutoGap : -1f;
                return;
            }
            starting = true;
            bool started = P.StartHeavyRush(1f, toward);
            starting = false;
            if (!started) return;   // busy: retried until the grace runs out
            autoLeft--;
            autoAt = -1f;
            Sfx.Play("ATK_Whip_2", P.FlatPos);
        }

        /// <summary>The direction to the live piece within the full rush's reach that is farthest from the King.</summary>
        bool FarthestInReach(out Vector3 toward)
        {
            toward = Vector3.zero;
            var g = GameManager.Instance;
            if (g == null) return false;
            Vector3 from = P.FlatPos;
            float reach = Distance * P.RushLengthMult, best = -1f;
            foreach (var e in g.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - from;
                to.y = 0f;
                float d = to.magnitude;
                if (d > reach + e.Radius || d <= best || d < 0.05f) continue;
                best = d;
                toward = to;
            }
            return best >= 0f;
        }

        /// <summary>The bolt trail down the heavy's line (the rush lane, or the volley's line with 공전 탄환).</summary>
        void BoltLane(HeavyInfo hv)
        {
            Vector3 dir = hv.direction;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            dir.Normalize();
            var orbit = P.Hub.Get<OrbitBullets>();
            float reach = orbit != null ? orbit.AimReach : Distance * P.RushLengthMult;
            float h = 1.0f * P.ModelScale;
            Vector3 a = hv.from + Vector3.up * h;
            const int pieces = 3;
            for (int i = 0; i < pieces; i++)
            {
                Vector3 p0 = a + dir * (reach * i / pieces);
                Vector3 p1 = a + dir * (reach * (i + 1) / pieces);
                LightningFx.Arc(p0, p1, 0.26f, 0.42f, i == pieces - 1);
            }
            LightningFx.Impact(a + dir * reach, 3, 6);
            P.Flash(Bolt * 1.6f, 0.08f);
        }
    }
}
