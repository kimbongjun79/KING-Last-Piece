using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 히어로 랜딩 (E skill, design doc §9): press E to take aim - the landing marker follows the view (the screen centre
    /// on the board, or the locked piece; at most 6 squares) while the charge builds (up to 1 s) - then a click (light
    /// attack) or E again leaps there and slams down: a shockwave of 400 → 800 by the charge over 2.5 squares × the
    /// attack range; cooldown 45 s. Dodge or the heavy button cancels the aim (no cooldown spent). The heavy-route items apply to its
    /// charge: 기 모으기 (charge −30%, full charge +20% damage) and 오버차지 (aiming 0.5 s past full: ×1.8 damage, +50%
    /// leap distance, 0.4 s recovery after).
    /// Look: the landing shadow grows while charging, white → gold → red glow, 0.1 s hit-stop on landing, the struck
    /// squares bounce up and settle and a ripple runs over the whole board.
    /// </summary>
    public sealed class HeroLandingSkill : ESkillEffect
    {
        public const string EffectId = "e_hero_landing";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new HeroLandingSkill());

        const float BaseCharge = 1f, ChargeUpTime = 0.7f, ChargeUpFullBonus = 1.2f;
        const float OverchargeHold = 0.5f, OverchargeDamage = 1.8f, OverchargeReach = 1.5f, OverchargeRecovery = 0.4f;
        const float MinDamage = 400f, MaxDamage = 800f, RadiusSquares = 2.5f, MaxLeapSquares = 6f;
        const float LeapTimeMin = 0.45f, LeapTimePerReach = 0.2f, Recovery = 0.3f, SlamStagger = 60f;
        const float ShadowMin = 0.35f, ShadowMax = 1.3f, RimEvery = 0.45f, ChargeLimit = 30f;
        /// <summary>[제안 - 개발 기본값] Darkness of the landing shadow (the normal-mode disc's alpha).</summary>
        const float ShadowDarkness = 0.55f;
        const int HitFx = 8;

        static readonly Color Gold = new Color(1f, 0.78f, 0.3f);
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        public override float Cooldown => 45f;

        // Charge
        bool charging, fullFeedback;
        float chargeSeconds, rimTimer;
        Vector3 target;
        Transform shadow, area;
        RushPreviewFx targetMarker;
        GroundMarker shadowMarker;
        static Material shadowMat, areaMat, areaOverMat;

        // Leap
        bool leaping, landed, overcharged;
        float level, leapTime, height;
        Vector3 leapFrom, leapTo;

        GameManager Game => GameManager.Instance;
        float ChargeTime => BaseCharge * (P.Has("charge_up") ? ChargeUpTime : 1f);
        float SlamRadius => RadiusSquares * GameManager.TileSize * P.AttackRange;
        bool CanOvercharge => P.Has("overcharge");

        public override void OnPressed()
        {
            // Aiming already: E again confirms.
            if (charging) { Release(); return; }
            if (leaping || !P.CanStartAction || !Ready) return;
            charging = true;
            fullFeedback = false;
            chargeSeconds = 0f;
            rimTimer = 0f;
            P.BeginExternalAction(ChargeLimit, true, true, ChargeTick, ChargeEnd);
            Sfx.Play("ATK_Stomp_Charge", P.FlatPos);
            ShowMarker();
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
                ItemVfx.Shockwave(P.FlatPos, 1.6f, Gold, 0.3f);
                Game.Rig.Kick(0.15f);
            }

            // Confirm with a click (E again is OnPressed); dodge or the heavy button backs out without spending it.
            if (GameInput.LightAttack) { Release(); return; }
            if (GameInput.Dodge || GameInput.HeavyAttack)
            {
                Sfx.Play("UI_Back", P.FlatPos);
                P.EndExternalAction();
            }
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
            ItemVfx.Shockwave(leapFrom, 1.2f + level, Vfx.Accent, 0.3f);
            Game.Rig.Surge(0.5f);
        }

        void LeapTick(float t)
        {
            if (!leaping) return;
            float p = Mathf.Clamp01(t / leapTime);
            if (!landed)
            {
                if (targetMarker != null) UpdateMarker(level, overcharged);
                // Rise fast, hang, then drop hard: the flat path eases in and out, the height is a parabola.
                float s = p * p * (3f - 2f * p);
                P.transform.position = Vector3.Lerp(leapFrom, leapTo, s);
                P.SetPose(BodyPose.P(tilt: 18f * Mathf.Sin(p * Mathf.PI), flip: 360f * s, lift: height * 4f * p * (1f - p)));
                // The shadow tightens as he comes down.
                PlaceShadow(Mathf.Lerp(ShadowMax, ShadowMin, p), overcharged);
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
            if (ItemVfx.Enabled)
                ItemVfx.Blast(c, r, overcharged ? Vfx.Ember : Vfx.Accent, 0.45f);
            else
            {
                Effects.Shockwave(c, r, overcharged ? Vfx.Ember : Vfx.Accent, 0.45f);
                Effects.Sparks(c + Vector3.up * 0.3f, overcharged ? Vfx.Ember : Vfx.Accent, 24, 9f);
            }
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
            if (Game.MusouItems)
            {
                if (targetMarker == null) targetMarker = RushPreviewFx.Create();
                // 무쌍: a soft shadow pool with a lit rim instead of the flat black disc.
                if (shadowMarker == null) shadowMarker = GroundMarker.Create("Hero Landing Shadow");
            }
            else if (area == null) area = Disc("Hero Landing Area", areaMat);
            if (shadow == null && shadowMarker == null) shadow = Disc("Hero Landing Shadow", shadowMat);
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
            if (shadow == null && shadowMarker == null) return;
            float r = SlamRadius;
            if (targetMarker != null) targetMarker.ShowTarget(target, r, lv, over);
            if (area != null)
            {
                area.position = new Vector3(target.x, 0.035f, target.z);
                area.localScale = new Vector3(r * 2f, 0.005f, r * 2f);
                var mr = area.GetComponent<Renderer>();
                if (mr != null) mr.sharedMaterial = over ? areaOverMat : areaMat;
            }
            PlaceShadow(Mathf.Lerp(ShadowMin, ShadowMax, lv), over);

            rimTimer -= Game.PlayerDeltaTime;
            if (rimTimer <= 0f)
            {
                rimTimer = RimEvery;
                ItemVfx.Shockwave(target, r, over ? Vfx.Ember : Vfx.Accent, 0.35f);
            }
        }

        /// <summary>The landing shadow at the target, <paramref name="r"/> m in radius (rim gold, ember when overcharged).</summary>
        void PlaceShadow(float r, bool over)
        {
            if (shadowMarker != null) shadowMarker.ShowShadow(target, r, over ? Vfx.Ember : Gold, ShadowDarkness, 0f);
            if (shadow == null) return;
            shadow.position = new Vector3(target.x, 0.045f, target.z);
            shadow.localScale = new Vector3(r * 2f, 0.005f, r * 2f);
        }

        void HideMarker()
        {
            if (targetMarker != null) Object.Destroy(targetMarker.gameObject);
            targetMarker = null;
            if (area != null) Object.Destroy(area.gameObject);
            if (shadow != null) Object.Destroy(shadow.gameObject);
            if (shadowMarker != null) Object.Destroy(shadowMarker.gameObject);
            area = shadow = null;
            shadowMarker = null;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            float time = ChargeTime;
            bool full = chargeSeconds >= time;
            float over = full && CanOvercharge ? Mathf.Clamp01((chargeSeconds - time) / OverchargeHold) : 0f;
            fill01 = over > 0f ? over : Mathf.Clamp01(chargeSeconds / time);
            label = over > 0f ? Loc.T("오버차지", "Overcharge") : Loc.T("히어로 랜딩", "Hero Landing");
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
