using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 블랙홀 (E skill, design doc v0.3 §3; the old third-hit 블랙홀 item reworked, same id and icon): press E to aim — a dark
    /// ring follows the view (the screen centre on the board, or the locked piece; at most 6 squares) while the King keeps
    /// walking — then a click or E again opens it there; the heavy button or a roll backs out (no cooldown spent). For 3 s
    /// a black lens and a smoke whirl (the 3D <see cref="BlackHoleCinematicFx"/>) hold the spot: pieces within 2 squares are
    /// drawn toward its centre (bosses only take the damage), 20 damage every 0.5 s (never a crit, so never 연쇄 번개),
    /// and at the end an 80 damage shock over the inner square. One at a time; cooldown 60 s.
    /// Hidden pairings: 공전 탄환's rounds turn into gravity shards that tug pieces on every direct hit (OrbitBullets reads
    /// <see cref="Held"/>, <see cref="Nudge"/> and the Gravity constants); 연쇄 번개 links the pieces held in a live hole
    /// first (<see cref="TryGetActive"/>).
    /// </summary>
    public sealed class BlackHoleSkill : ESkillEffect
    {
        public const string EffectId = "black_hole";

        // 공전 탄환's gravity shards (design doc §3): pull radius, pull per hit, most one piece moves per volley.
        public const float GravityRadius = 1.2f, GravityStep = 0.35f, GravityVolleyCap = 1f;

        const float AimSquares = 6f, RadiusSquares = 2f, CoreSquares = 1f;
        const float Duration = 3f, TickEvery = 0.5f, TickDamage = 20f, EndDamage = 80f;
        const float PullSpeed = 3.5f, TickStagger = 3f, EndStagger = 30f, AimLimit = 30f;
        static readonly Color Ring = new Color(0.35f, 0.22f, 0.55f);
        /// <summary>[제안 - 개발 기본값] 무쌍 aim marker: its HDR violet and how much of the magic-circle artwork it shows.</summary>
        static readonly Color AimViolet = new Color(0.75f, 0.42f, 1.5f);
        const float AimRune = 0.65f;
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg()
        {
            EffectHub.Register(EffectId, () => new BlackHoleSkill());
            Aiming = SwallowLightUntilRelease = false;
            live = null;
        }

        /// <summary>A black hole is being aimed (공전 탄환 holds its fire and drops a charge).</summary>
        public static bool Aiming { get; private set; }
        /// <summary>The click that opened the hole is still held: the light button does nothing until it is let go.</summary>
        public static bool SwallowLightUntilRelease { get; private set; }

        static BlackHoleSkill live;

        /// <summary>The E slot holds 블랙홀 (공전 탄환's rounds become gravity shards).</summary>
        public static bool Held(PlayerController p) => p != null && p.Hub.ESkill is BlackHoleSkill;

        /// <summary>A hole is open now: its centre and pull radius.</summary>
        public static bool TryGetActive(out Vector3 center, out float radius)
        {
            if (live != null && live.open)
            {
                center = live.center;
                radius = live.Radius;
                return true;
            }
            center = Vector3.zero;
            radius = 0f;
            return false;
        }

        /// <summary>
        /// Moves <paramref name="e"/> up to <paramref name="meters"/> toward <paramref name="center"/> on the board (never past
        /// it). Bosses, pieces out of the collision world and the gimmick rooks (<see cref="EnemyBase.ImmovableByPlayer"/>) are not moved.
        /// </summary>
        public static void Nudge(EnemyBase e, Vector3 center, float meters)
        {
            if (e == null || e.IsDead || e.IsBoss || e.IgnoresCollision || e.ImmovableByPlayer || meters <= 0f) return;
            Vector3 to = center - e.FlatPos;
            to.y = 0f;
            float d = to.magnitude;
            float room = d - e.Radius * 0.5f;
            if (room <= 0.01f) return;
            e.transform.position += to / d * Mathf.Min(meters, room);
        }

        public override float Cooldown => 16f;

        /// <summary>The attack range grows the hole — its pull, its end shock and its look — in full (at least half size).</summary>
        float RangeScale => P != null ? Mathf.Max(0.5f, P.AttackRange) : 1f;
        float Radius => RadiusSquares * GameManager.TileSize * RangeScale;
        GameManager Game => GameManager.Instance;

        // Aim
        bool aiming;
        Vector3 target;
        Transform ring;
        GroundMarker marker;
        static Material ringMat;

        // The hole
        bool open;
        Vector3 center;
        float age, tickTimer;
        BlackHoleCinematicFx fx;

        public override void OnPressed()
        {
            if (aiming) { Confirm(); return; }
            if (open || !P.CanStartAction || !Ready) return;
            aiming = Aiming = true;
            target = AimPoint();
            // The King keeps walking (a roll ends the aim); light and heavy presses stay with the skill.
            P.BeginExternalAction(AimLimit, false, true, AimTick, AimEnd);
            Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
            ShowRing();
        }

        void AimTick(float t)
        {
            if (!aiming) return;
            target = AimPoint();
            UpdateRing();
            // Confirm with a click (E again is OnPressed); the heavy button or a roll backs out without spending it.
            if (GameInput.LightAttack) { SwallowLightUntilRelease = true; Confirm(); return; }
            if (GameInput.HeavyAttack || GameInput.Dodge) Cancel();
        }

        /// <summary>The aim ended without opening (cancelled, hit, a roll, the round over): nothing is spent.</summary>
        void AimEnd()
        {
            if (!aiming) return;
            aiming = Aiming = false;
            HideRing();
        }

        void Cancel()
        {
            Sfx.Play("UI_Back", P.FlatPos);
            P.EndExternalAction();
        }

        void Confirm()
        {
            Vector3 at = target;
            aiming = Aiming = false;
            HideRing();
            if (P.InExternalAction) P.EndExternalAction();
            StartCooldown();
            Open(at);
        }

        void Open(Vector3 at)
        {
            if (live != null && live != this) live.Close(false);
            live = this;
            open = true;
            center = at;
            age = 0f;
            tickTimer = TickEvery;
            fx = BlackHoleCinematicFx.Spawn(center, Radius, Duration);
            Sfx.Play("ATK_Stomp_Slam", center);
            Sfx.Play("IMP_BoardRipple", center);
            BoardFx.Ripple(center, Radius, 0.6f);
            var g = Game;
            if (g != null && g.Rig != null) g.Rig.Kick(0.35f);
        }

        public override void Tick(float dt)
        {
            if (SwallowLightUntilRelease && !GameInput.LightHeld) SwallowLightUntilRelease = false;
            if (!open) return;
            age += dt;
            Pull(dt);
            tickTimer -= dt;
            while (open && tickTimer <= 0f)
            {
                tickTimer += TickEvery;
                Strike(Radius, TickDamage, TickStagger, true);
            }
            if (open && age >= Duration) Close(true);
        }

        /// <summary>Pieces within the radius slide toward the centre (bosses stay put).</summary>
        void Pull(float dt)
        {
            var g = Game;
            if (g == null) return;
            float r = Radius;
            foreach (var e in g.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                if ((e.FlatPos - center).magnitude > r + e.Radius) continue;
                Nudge(e, center, PullSpeed * dt);
            }
        }

        /// <summary>
        /// <paramref name="damage"/> to every piece within <paramref name="radius"/> of the centre (the skill's own blows: no
        /// crit, so no crit triggers).
        /// </summary>
        void Strike(float radius, float damage, float stagger, bool quiet)
        {
            var g = Game;
            if (g == null) return;
            scratch.Clear();
            scratch.AddRange(g.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - center;
                if (to.magnitude > radius + e.Radius) continue;
                Vector3 dir = to.sqrMagnitude > 0.001f ? -to.normalized : P.transform.forward;
                P.DealDamage(e, damage, DamageKind.Direct, EffectId, dir, allowCrit: false, stagger: stagger, quiet: quiet);
            }
        }

        /// <summary>The hole closes: with <paramref name="shock"/>, the inner square takes the final 80.</summary>
        void Close(bool shock)
        {
            if (!open) return;
            open = false;
            if (live == this) live = null;
            if (fx != null) fx.Collapse();
            fx = null;
            if (!shock) return;
            float r = CoreSquares * GameManager.TileSize * RangeScale;
            Strike(r, EndDamage, EndStagger, false);
            // The hole's own collapse (BlackHoleCinematicFx) is the burst. The pack's implosion and flat shockwave were dropped
            // here: their big glow quads met the board and cut a hard straight line across it. On the board only the soft
            // ground-marker ring (GroundMarker shader, feathered edge) spreads out, with the dust.
            Effects.Shockwave(center, r, Ring, 0.35f);
            Vfx.Dust(center, r);
            Sfx.Play("ATK_Meteor_Slam", center);
            var g = Game;
            if (g != null && g.Rig != null) g.Rig.Shake(0.45f);
        }

        // ---------------------------------------------------------------- aim

        /// <summary>Screen centre on the board (or the locked piece), within 6 squares and the board.</summary>
        Vector3 AimPoint()
        {
            float maxDistance = AimSquares * GameManager.TileSize;
            Vector3 from = P.FlatPos;
            Vector3 point;
            var rig = Game != null ? Game.Rig : null;
            if (P.LockTarget != null) point = P.LockTarget.FlatPos;
            else
            {
                var cam = rig != null ? rig.Cam : Camera.main;
                Ray ray = cam != null ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(from, P.transform.forward);
                if (ray.direction.y < -0.01f) point = ray.origin + ray.direction * (-ray.origin.y / ray.direction.y);
                else point = from + (rig != null ? rig.FlatForward : P.transform.forward) * maxDistance;
            }
            Vector3 offset = point - from;
            offset.y = 0f;
            offset = Vector3.ClampMagnitude(offset, maxDistance);
            float h = GameManager.PlayableHalf;
            Vector3 p = from + offset;
            return new Vector3(Mathf.Clamp(p.x, -h, h), 0f, Mathf.Clamp(p.z, -h, h));
        }

        void ShowRing()
        {
            // 무쌍: a violet rune circle whose rim is the pull radius, its ripples drawn inward; normal mode keeps the disc.
            if (ItemVfx.Enabled)
            {
                if (marker == null) marker = GroundMarker.Create("Black Hole Aim");
                if (marker != null) { UpdateRing(); return; }
            }
            if (ringMat == null) ringMat = MaterialLib.Transparent(new Color(0.08f, 0.04f, 0.12f, 0.45f), Ring * 0.6f);
            if (ring != null) return;
            ring = PieceFactory.Part(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(1f, 0.005f, 1f), ringMat);
            ring.name = "Black Hole Aim";
            var mr = ring.GetComponent<Renderer>();
            if (mr != null) { mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; }
            UpdateRing();
        }

        void UpdateRing()
        {
            float r = Radius;
            if (marker != null) marker.ShowAim(target, r, AimViolet, AimRune, -1f);
            if (ring == null) return;
            float pulse = 1f + 0.04f * Mathf.Sin(Time.unscaledTime * 8f);
            ring.position = new Vector3(target.x, 0.04f, target.z);
            ring.localScale = new Vector3(r * 2f * pulse, 0.005f, r * 2f * pulse);
        }

        void HideRing()
        {
            if (ring != null) Object.Destroy(ring.gameObject);
            if (marker != null) Object.Destroy(marker.gameObject);
            ring = null;
            marker = null;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = open ? 1f - Mathf.Clamp01(age / Duration) : 1f;
            label = Loc.T("블랙홀", "Black Hole");
            color = Ring * 1.6f;
            return open || aiming;
        }

        public override void OnRemove()
        {
            if (aiming && P != null && P.InExternalAction) P.EndExternalAction();
            aiming = false;
            if (Aiming) Aiming = false;
            SwallowLightUntilRelease = false;
            HideRing();
            if (open)
            {
                open = false;
                if (fx != null) fx.Collapse();
                fx = null;
            }
            if (live == this) live = null;
        }
    }
}
