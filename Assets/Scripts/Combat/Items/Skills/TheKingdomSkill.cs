using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// 더 킹덤 (E skill, design doc §9): time stops for 1.5 s (+0.3 s for every 100% of attack speed beyond 100%) — the
    /// world almost frozen (time scale ≈ 0) while the King moves on his own clock. Every blow dealt to a piece during the
    /// stop is counted; at the release each piece takes that much once more (the stopped damage lands ×2) and every piece
    /// on screen takes 150; the damage numbers held back during the stop burst out together with them. With 킹데비스탄
    /// the afterimages are doubled meanwhile. Look and sound: the world turns monochrome, a clock ticks, and the release
    /// breaks the screen like glass as the colour comes back.
    /// </summary>
    public sealed class TheKingdomSkill : ESkillEffect
    {
        public const string EffectId = "e_the_kingdom";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg()
        {
            EffectHub.Register(EffectId, () => new TheKingdomSkill());
            Active = false;
        }

        const float BaseDuration = 1.5f, PerAttackSpeed = 0.3f, FreezeScale = 0.02f;
        const float ReleaseDamage = 150f, BurstStagger = 20f, ReleaseStagger = 20f, TickSoundEvery = 0.5f;

        /// <summary>Time is stopped by the King right now (the HUD skips its slow-motion tint; effects may read it).</summary>
        public static bool Active { get; private set; }
        /// <summary>Seconds of the stop left (real time).</summary>
        public static float Remaining { get; private set; }

        public override float Cooldown => 25f;

        float duration, tickSoundTimer;
        bool holdsPopups;   // this stop holds the HUD's damage numbers back (not already held by another effect)
        readonly Dictionary<EnemyBase, float> stored = new Dictionary<EnemyBase, float>();
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();
        const string GaugeLabel = "더 킹덤";

        GameManager Game => GameManager.Instance;

        /// <summary>Length of the stop for the King's current attack speed.</summary>
        float StopDuration => BaseDuration + PerAttackSpeed * Mathf.Max(0f, P.EffectiveStats.attackSpeed - 1f);

        public override void OnPressed()
        {
            if (Active || !P.CanStartAction || !Ready) return;
            StartCooldown();
            duration = Remaining = StopDuration;
            tickSoundTimer = 0f;
            stored.Clear();
            Active = true;
            Game.SlowMo(FreezeScale, duration);
            AfterimageEffect.BonusMult = 2;
            Hud.SuppressSlowMoTint = true;
            // The numbers dealt while time stands still stay hidden, then burst out together at the release.
            holdsPopups = !Hud.HoldPopups;
            Hud.HoldPopups = true;
            KingdomScreenFx.Begin();

            Game.ShowBanner("더 킹덤!");
            Sfx.Play("SKL_Kingdom_Start");
            P.Flash(new Color(1.6f, 1.5f, 1.2f), 0.3f);
            Effects.Wave(P.FlatPos, GameManager.BoardHalf * 1.5f, Color.white, 0.6f, 3);
            Game.Rig.Kick(0.4f);
        }

        public override void Tick(float dt)
        {
            if (!Active) return;
            // The King's clock (real time while the world is stopped).
            Remaining -= dt;
            tickSoundTimer -= dt;
            if (tickSoundTimer <= 0f)
            {
                tickSoundTimer = TickSoundEvery;
                Sfx.Play("SKL_Kingdom_Tick");
            }
            if (Remaining <= 0f || P.IsDead) Release();
            // Another slow motion (or a level-up screen) ran the world's slow timer out: time stays stopped.
            else if (!Game.SlowMoActive) Game.SlowMo(FreezeScale, Remaining);
        }

        public override void OnHit(HitContext h)
        {
            if (!Active || h.sourceId == EffectId || h.target == null) return;
            stored.TryGetValue(h.target, out float sum);
            stored[h.target] = sum + h.finalDamage;
        }

        /// <summary>Time moves again: the stored damage lands once more, then every piece on screen takes the release blow.</summary>
        void Release()
        {
            Active = false;
            Remaining = 0f;
            AfterimageEffect.BonusMult = 1;
            Hud.SuppressSlowMoTint = false;
            if (Game.SlowMoActive) Game.EndSlowMo();
            KingdomScreenFx.Shatter();
            Sfx.Play("SKL_Kingdom_Shatter");
            Game.HitStop(0.08f);
            Game.Rig.Shake(0.6f);
            Game.Rig.Kick(0.5f);
            if (P.IsDead) { stored.Clear(); ReleasePopups(); return; }

            // Stored damage was already multiplied by every stat: as Derived damage only (1 + damage) is applied again,
            // so it is divided out here; no second crit.
            float derived = 1f + P.EffectiveStats.damage;
            Vector3 king = P.FlatPos;
            foreach (var kv in stored)
            {
                var e = kv.Key;
                if (e == null || e.IsDead || kv.Value <= 0f) continue;
                Vector3 dir = e.FlatPos - king;
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : P.transform.forward;
                if (P.DealDamage(e, kv.Value / Mathf.Max(0.01f, derived), DamageKind.Derived, EffectId, dir, false, BurstStagger) <= 0f) continue;
                Vfx.Hit(e.Visual.position + Vector3.up, dir, true, e.Visual);
                RangedFx.Burst(e.Visual.position + Vector3.up, 2.2f, Color.white, 0.25f);
            }
            stored.Clear();

            var cam = Game.Rig != null ? Game.Rig.Cam : Camera.main;
            scratch.Clear();
            scratch.AddRange(Game.Enemies);
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable || !OnScreen(cam, e)) continue;
                Vector3 dir = e.FlatPos - king;
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : P.transform.forward;
                if (P.DealDamage(e, ReleaseDamage, DamageKind.Direct, EffectId, dir, true, ReleaseStagger) <= 0f) continue;
                Effects.Sparks(e.transform.position + Vector3.up, Color.white, 8, 6f);
            }
            Effects.Shockwave(king, GameManager.BoardHalf, Color.white, 0.5f);
            BoardFx.Ripple(king, GameManager.BoardHalf * 2f, 0.6f);
            ReleasePopups();
        }

        void ReleasePopups()
        {
            if (holdsPopups) Hud.HoldPopups = false;
            holdsPopups = false;
        }

        static bool OnScreen(Camera cam, EnemyBase e)
        {
            if (cam == null) return true;
            Vector3 v = cam.WorldToViewportPoint(e.transform.position + Vector3.up);
            return v.z > 0f && v.x >= 0f && v.x <= 1f && v.y >= 0f && v.y <= 1f;
        }

        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            fill01 = duration > 0f ? Mathf.Clamp01(Remaining / duration) : 0f;
            label = GaugeLabel;
            color = new Color(0.85f, 0.85f, 0.85f);
            return Active;
        }

        public override void OnRemove()
        {
            if (!Active) return;
            Active = false;
            Remaining = 0f;
            AfterimageEffect.BonusMult = 1;
            Hud.SuppressSlowMoTint = false;
            stored.Clear();
            ReleasePopups();
            var g = Game;
            if (g != null && g.SlowMoActive) g.EndSlowMo();
            KingdomScreenFx.Shatter();
        }
    }

    /// <summary>
    /// 더 킹덤's screen: a global URP volume (above the scene's and the low-health one) drains every colour and darkens
    /// the edges while time is stopped; at the release the screen cracks like glass (white lines from the centre), flashes
    /// and the colour floods back. Runs on unscaled time.
    /// </summary>
    public class KingdomScreenFx : MonoBehaviour
    {
        const float FadeIn = 0.15f, FadeOut = 0.35f, CrackLife = 0.45f;
        const int Cracks = 14;

        static KingdomScreenFx instance;
        Volume volume;
        VolumeProfile profile;
        ColorAdjustments color;
        Vignette vignette;
        ChromaticAberration aberration;
        float level, shatterAt = -10f;
        bool stopped;
        readonly Vector2[] crackDirs = new Vector2[Cracks];
        readonly float[] crackLengths = new float[Cracks];
        static Texture2D pixel;

        static KingdomScreenFx Get()
        {
            if (instance == null) instance = new GameObject("The Kingdom Screen").AddComponent<KingdomScreenFx>();
            return instance;
        }

        public static void Begin()
        {
            var fx = Get();
            fx.stopped = true;
            fx.EnsurePostProcessing();
        }

        public static void Shatter()
        {
            if (instance == null) return;
            instance.stopped = false;
            instance.shatterAt = Time.unscaledTime;
            for (int i = 0; i < Cracks; i++)
            {
                float a = (i + Random.Range(-0.35f, 0.35f)) / Cracks * Mathf.PI * 2f;
                instance.crackDirs[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                instance.crackLengths[i] = Random.Range(0.35f, 0.75f);
            }
        }

        void Awake()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "The Kingdom (runtime)";
            color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(-100f);
            color.contrast.Override(25f);
            vignette = profile.Add<Vignette>(true);
            vignette.color.Override(Color.black);
            vignette.intensity.Override(0.38f);
            vignette.smoothness.Override(0.6f);
            aberration = profile.Add<ChromaticAberration>(true);
            aberration.intensity.Override(0f);

            volume = new GameObject("The Kingdom Volume").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.priority = 120f;
            volume.sharedProfile = profile;
            volume.weight = 0f;
        }

        void OnDestroy()
        {
            if (profile != null) Destroy(profile);
            if (instance == this) instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            level = stopped ? Mathf.MoveTowards(level, 1f, dt / FadeIn) : Mathf.MoveTowards(level, 0f, dt / FadeOut);
            volume.weight = level;
            float since = Time.unscaledTime - shatterAt;
            float burst = since < FadeOut ? 1f - since / FadeOut : 0f;
            // The release: a white flash and a split of colour as the glass breaks.
            color.postExposure.Override(1.2f * burst);
            aberration.intensity.Override(stopped ? 0.15f : 0.9f * burst);
        }

        void EnsurePostProcessing()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }

        void OnGUI()
        {
            float since = Time.unscaledTime - shatterAt;
            if (since > CrackLife || Event.current.type != EventType.Repaint) return;
            if (pixel == null) { pixel = new Texture2D(1, 1); pixel.SetPixel(0, 0, Color.white); pixel.Apply(); }
            float a = 1f - since / CrackLife;
            Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float scale = Mathf.Max(Screen.width, Screen.height) * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(since / 0.08f));
            var old = GUI.color;
            var oldMatrix = GUI.matrix;
            for (int i = 0; i < Cracks; i++)
            {
                // Each crack: two jagged segments out from the centre.
                Vector2 d = crackDirs[i];
                Vector2 bend = new Vector2(-d.y, d.x) * (0.12f * ((i & 1) == 0 ? 1f : -1f));
                Vector2 mid = c + (d * 0.45f) * crackLengths[i] * scale;
                Vector2 end = c + (d + bend) * crackLengths[i] * scale;
                GUI.color = new Color(1f, 1f, 1f, 0.85f * a);
                Line(c + d * 18f, mid, 2.5f);
                Line(mid, end, 1.5f);
                GUI.matrix = oldMatrix;
            }
            GUI.color = new Color(1f, 1f, 1f, 0.35f * a * a);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), pixel);
            GUI.color = old;
            GUI.matrix = oldMatrix;
        }

        static void Line(Vector2 a, Vector2 b, float width)
        {
            Vector2 d = b - a;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, d.magnitude, width), pixel);
            GUI.matrix = m;
        }
    }
}
