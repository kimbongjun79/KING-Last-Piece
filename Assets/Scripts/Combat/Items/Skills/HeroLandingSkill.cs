using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 히어로 랜딩 (E skill, design doc §9): hold E to charge (up to 1 s), let go to leap to the aimed point (the screen
    /// centre on the board, or the locked piece; at most 6 squares) and slam down: a shockwave of 400 → 800 by the charge
    /// over 2.5 squares × the attack range. The heavy-route items apply to its charge: 기 모으기 (charge −30%, full charge
    /// +20% damage) and 오버차지 (holding 1 s past full: ×1.5 damage, +50% leap distance, 0.4 s recovery after).
    /// Look: the landing shadow grows while charging, white → gold → red glow, 0.1 s hit-stop on landing, the struck
    /// squares bounce up and settle and a ripple runs over the whole board.
    /// </summary>
    public sealed class HeroLandingSkill : ESkillEffect
    {
        public const string EffectId = "e_hero_landing";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new HeroLandingSkill());

        const float BaseCharge = 1f, ChargeUpTime = 0.7f, ChargeUpFullBonus = 1.2f;
        const float OverchargeHold = 1f, OverchargeDamage = 1.5f, OverchargeReach = 1.5f, OverchargeRecovery = 0.4f;
        const float MinDamage = 400f, MaxDamage = 800f, RadiusSquares = 2.5f, MaxLeapSquares = 6f;
        const float LeapTimeMin = 0.45f, LeapTimePerReach = 0.2f, Recovery = 0.3f, SlamStagger = 60f;
        const float ShadowMin = 0.35f, ShadowMax = 1.3f, RimEvery = 0.45f, ChargeLimit = 30f;
        const int HitFx = 8;

        static readonly Color Gold = new Color(1f, 0.78f, 0.3f);
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        public override float Cooldown => 10f;

        // Charge
        bool charging, fullFeedback;
        float chargeSeconds, rimTimer, sparkTimer;
        Vector3 target;
        Transform shadow, area;
        static Material shadowMat, areaMat, areaOverMat;

        // Leap
        bool leaping, landed, overcharged;
        float level, leapTime, height;
        Vector3 leapFrom, leapTo;

        GameManager Game => GameManager.Instance;
        float ChargeTime => BaseCharge * (P.Has("charge_up") ? ChargeUpTime : 1f);
        float SlamRadius => RadiusSquares * GameManager.TileSize * P.EffectiveStats.attackRange;
        bool CanOvercharge => P.Has("overcharge");

        public override void OnPressed()
        {
            if (charging || leaping || !P.CanStartAction || !Ready) return;
            charging = true;
            fullFeedback = false;
            chargeSeconds = 0f;
            rimTimer = sparkTimer = 0f;
            P.BeginExternalAction(ChargeLimit, true, true, ChargeTick, ChargeEnd);
            Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
            ShowMarker();
        }

        public override void OnReleased()
        {
            if (charging) Release();
        }

        void ChargeTick(float t)
        {
            if (!charging) return;
            chargeSeconds = t;
            float time = ChargeTime;
            float lv = Mathf.Clamp01(t / time);
            bool full = t >= time;
            float over = full && CanOvercharge ? Mathf.Clamp01((t - time) / OverchargeHold) : 0f;
            float reachMult = over >= 1f ? OverchargeReach : 1f;

            target = AimPoint(MaxLeapSquares * GameManager.TileSize * reachMult);
            Vector3 to = target - P.FlatPos;
            if (to.sqrMagnitude > 0.01f) P.transform.rotation = Quaternion.LookRotation(to.normalized);

            // Crouch, coiling harder with the charge; glow white → gold (full) → red (overcharging).
            P.SetPose(BodyPose.P(tilt: -6f * lv, squash: -0.18f * lv, lift: -0.08f * lv));
            Color glow = over > 0f ? Color.Lerp(Gold, Vfx.Ember, over) : Color.Lerp(Vfx.Accent, Gold, full ? 1f : lv * 0.5f);
            float pulse = full ? 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 24f) : 1f;
            P.SetGlow(glow * ((0.1f + 0.5f * lv + 0.4f * over) * pulse));
            UpdateMarker(lv, over > 0f);

            if (full && !fullFeedback)
            {
                fullFeedback = true;
                Sfx.Play("PL_Dodge_Recharge", P.FlatPos);
                P.Flash(Gold * 1.5f, 0.1f);
                Effects.Shockwave(P.FlatPos, 1.6f, Gold, 0.3f);
                Effects.Sparks(P.transform.position + Vector3.up * 1.4f, Gold, 14, 5f);
                Game.Rig.Kick(0.15f);
            }
            sparkTimer -= Game.PlayerDeltaTime;
            if (sparkTimer <= 0f)
            {
                sparkTimer = over > 0f ? 0.05f : 0.12f;
                Vector3 around = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * Random.Range(0.35f, 0.8f);
                Effects.Sparks(P.FlatPos + around + Vector3.up * 0.1f, glow, over > 0f ? 3 : 1, 2.5f + 3f * lv);
                if (over > 0f) RangedFx.Bolt(P.transform.position + Vector3.up * Random.Range(0.4f, 2f), P.FlatPos + around * 2f, 0.12f);
            }

            if (!GameInput.ESkillHeld || over >= 1f) Release();
        }

        /// <summary>The charge ended without a release (hit, or the round ended).</summary>
        void ChargeEnd()
        {
            if (!charging) return;
            charging = false;
            HideMarker();
            P.SetGlow(Color.black);
            P.SetPose(default);
        }

        /// <summary>Screen centre on the board (or the locked piece), within <paramref name="maxDistance"/> and the board.</summary>
        Vector3 AimPoint(float maxDistance)
        {
            Vector3 from = P.FlatPos;
            Vector3 point;
            var rig = Game.Rig;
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

        void Release()
        {
            float time = ChargeTime;
            bool full = chargeSeconds >= time;
            overcharged = full && CanOvercharge && chargeSeconds - time >= OverchargeHold;
            level = Mathf.Clamp01(chargeSeconds / time);
            charging = false;
            StartCooldown();

            leapFrom = P.FlatPos;
            leapTo = target;
            float reach = (leapTo - leapFrom).magnitude / (MaxLeapSquares * GameManager.TileSize);
            leapTime = LeapTimeMin + LeapTimePerReach * reach;
            height = 2f + 2.5f * level + (overcharged ? 1f : 0f);
            leaping = true;
            landed = false;
            float recovery = Recovery + (overcharged ? OverchargeRecovery : 0f);
            P.BeginExternalAction(leapTime + recovery, true, true, LeapTick, LeapEnd);
            P.GrantInvulnerability(leapTime);
            // The landing shadow stays where he will come down.
            UpdateMarker(level, overcharged);

            Sfx.Play("ATK_Stomp_Jump", leapFrom);
            Vfx.StepDust(leapFrom, -P.transform.forward);
            Effects.Shockwave(leapFrom, 1.2f + level, Vfx.Accent, 0.3f);
            Game.Rig.Surge(0.5f);
        }

        void LeapTick(float t)
        {
            if (!leaping) return;
            float p = Mathf.Clamp01(t / leapTime);
            if (!landed)
            {
                // Rise fast, hang, then drop hard: the flat path eases in and out, the height is a parabola.
                float s = p * p * (3f - 2f * p);
                P.transform.position = Vector3.Lerp(leapFrom, leapTo, s);
                P.SetPose(BodyPose.P(tilt: 18f * Mathf.Sin(p * Mathf.PI), flip: 360f * s, lift: height * 4f * p * (1f - p)));
                if (shadow != null)
                {
                    // The shadow tightens as he comes down.
                    float r = Mathf.Lerp(ShadowMax, ShadowMin, p);
                    shadow.localScale = new Vector3(r * 2f, 0.005f, r * 2f);
                }
                if (p >= 1f) Land();
                return;
            }
            // One knee down, then rising from the landing.
            float rec = Mathf.Clamp01((t - leapTime) / Mathf.Max(0.01f, Recovery));
            P.SetPose(BodyPose.Lerp(BodyPose.P(tilt: 16f, squash: -0.22f, lift: -0.15f), default, rec * rec));
        }

        void Land()
        {
            landed = true;
            HideMarker();
            P.SetGlow(Color.black);
            Vector3 c = leapTo;
            P.transform.position = c;
            float r = SlamRadius;
            float damage = Mathf.Lerp(MinDamage, MaxDamage, level);
            if (level >= 1f && P.Has("charge_up")) damage *= ChargeUpFullBonus;
            if (overcharged) damage *= OverchargeDamage;

            scratch.Clear();
            scratch.AddRange(Game.Enemies);
            int fx = 0;
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - c;
                if (to.magnitude > r + e.Radius) continue;
                Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : P.transform.forward;
                if (P.DealDamage(e, damage, DamageKind.Direct, EffectId, dir, true, SlamStagger, true) <= 0f) continue;
                if (fx++ < HitFx) Vfx.Hit(e.Visual.position + Vector3.up, dir, true, e.Visual);
                if (!e.IsDead && !e.IsBoss) e.ForceLaunch(c);
            }

            Sfx.Play("ATK_Stomp_Slam", c);
            Game.HitStop(0.1f);
            Game.Rig.Shake(0.8f);
            Game.Rig.Kick(0.6f);
            Vfx.GroundImpact(c, r, 1.5f);
            Vfx.Dust(c, r);
            CrackDecalFx.Spawn(c, r * 1.2f, 1f);
            Effects.Shockwave(c, r, overcharged ? Vfx.Ember : Vfx.Accent, 0.45f);
            Effects.Sparks(c + Vector3.up * 0.3f, overcharged ? Vfx.Ember : Vfx.Accent, 24, 9f);
            // The struck squares bounce up and settle; a gentler wave runs over the whole board.
            BoardFx.Ripple(c, r, 1.6f);
            BoardFx.Ripple(c, GameManager.BoardHalf * 2.5f, 0.5f);
        }

        void LeapEnd()
        {
            if (!leaping) return;
            leaping = false;
            if (!landed) HideMarker();
            P.SetGlow(Color.black);
            P.SetPose(default);
        }

        // ---------------------------------------------------------------- landing marker

        void ShowMarker()
        {
            if (shadowMat == null) shadowMat = MaterialLib.Transparent(new Color(0f, 0f, 0f, 0.55f));
            if (areaMat == null) areaMat = MaterialLib.Transparent(new Color(1f, 0.97f, 0.9f, 0.12f), Vfx.Accent * 0.25f);
            if (areaOverMat == null) areaOverMat = MaterialLib.Transparent(new Color(1f, 0.3f, 0.1f, 0.16f), Vfx.Ember * 0.4f);
            if (area == null) area = Disc("Hero Landing Area", areaMat);
            if (shadow == null) shadow = Disc("Hero Landing Shadow", shadowMat);
        }

        static Transform Disc(string name, Material mat)
        {
            var t = PieceFactory.Part(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(1f, 0.005f, 1f), mat);
            t.name = name;
            var mr = t.GetComponent<Renderer>();
            if (mr != null) { mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; }
            return t;
        }

        void UpdateMarker(float lv, bool over)
        {
            if (area == null || shadow == null) return;
            float r = SlamRadius;
            area.position = new Vector3(target.x, 0.035f, target.z);
            area.localScale = new Vector3(r * 2f, 0.005f, r * 2f);
            var mr = area.GetComponent<Renderer>();
            if (mr != null) mr.sharedMaterial = over ? areaOverMat : areaMat;
            float s = Mathf.Lerp(ShadowMin, ShadowMax, lv);
            shadow.position = new Vector3(target.x, 0.045f, target.z);
            shadow.localScale = new Vector3(s * 2f, 0.005f, s * 2f);

            rimTimer -= Game.PlayerDeltaTime;
            if (rimTimer <= 0f)
            {
                rimTimer = RimEvery;
                Effects.Shockwave(target, r, over ? Vfx.Ember : Vfx.Accent, 0.35f);
            }
        }

        void HideMarker()
        {
            if (area != null) Object.Destroy(area.gameObject);
            if (shadow != null) Object.Destroy(shadow.gameObject);
            area = shadow = null;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            float time = ChargeTime;
            bool full = chargeSeconds >= time;
            float over = full && CanOvercharge ? Mathf.Clamp01((chargeSeconds - time) / OverchargeHold) : 0f;
            fill01 = over > 0f ? over : Mathf.Clamp01(chargeSeconds / time);
            label = over > 0f ? "오버차지" : "히어로 랜딩";
            color = over > 0f ? Vfx.Ember : full ? Gold : Vfx.Accent;
            return charging;
        }

        public override void OnRemove()
        {
            HideMarker();
            if ((charging || leaping) && P != null && P.InExternalAction) P.EndExternalAction();
            charging = leaping = false;
        }
    }
}
