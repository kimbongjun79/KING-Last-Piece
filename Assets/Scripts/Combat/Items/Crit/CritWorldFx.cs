using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// The crit tree's world effects in the 무쌍 mode (design doc §7.1); the damage numbers themselves are the HUD's (by
    /// popup crit tier). Lives on its own object, made at start-up, and does nothing outside the 무쌍 mode.
    /// <list type="bullet">
    /// <item>Every crit (any source, read from the new damage popups): a short white-gold flash, a golden crack bursting
    /// from the struck point, a 0.03 s hit-stop, a clear "챙".</item>
    /// <item>Extra crits (<see cref="OverCrit"/>): the crack grows (×2 orange), the piece blinks red (×3), and from the
    /// third extra a burst of glass shards — with a 0.05 s inverted black-and-white frame at most every
    /// <see cref="InvertCooldown"/> s (shared with the heavy's black and white, <see cref="PowerScreenFx.TryScreenFlash"/>);
    /// the hit-stop grows 0.02 s per extra, at most 0.08 s.</item>
    /// <item>Attack slash colour by crit chance: 100–200% orange, 200–300% red, 300%+ purple.</item>
    /// <item>치명 폭주's screen-edge glow (<see cref="Hud.EdgeGlow"/>) and the stats tab's crit chance (<see cref="Hud.CritChanceDisplay"/>).</item>
    /// </list>
    /// </summary>
    [DefaultExecutionOrder(-50)]   // before the King: the slash tint must be set before he swings this frame
    public sealed class CritWorldFx : MonoBehaviour
    {
        const float BaseHitStop = 0.03f, HitStopPerExtra = 0.02f, MaxHitStop = 0.08f, InvertTime = 0.05f;
        /// <summary>Real seconds before the inverted frame may show again (×4+ crits between keep their shards and sound).</summary>
        const float InvertCooldown = 4f;
        const int SlashPriority = 10;   // + tier (11–13): above the speed tiers

        public static readonly Color Gold = new Color(1f, 0.8f, 0.3f);
        public static readonly Color Orange = new Color(1f, 0.5f, 0.12f);
        public static readonly Color Red = new Color(1f, 0.16f, 0.12f);
        public static readonly Color Purple = new Color(0.72f, 0.3f, 1f);

        static CritWorldFx instance;
        static float pendingHitStop, invertLeft, hitStopReadyAt;
        /// <summary>Real seconds after a crit hit-stop before the next may start (crits every frame would never let time run).</summary>
        const float HitStopGap = 0.15f;
        // Effect budgets (many crits in one sweep): tokens spent per heavy effect, refilled per second.
        static float crackTokens, impactTokens, airTokens;
        const float CrackCap = 5f, CrackRefill = 8f, ImpactCap = 4f, ImpactRefill = 8f, AirCap = 10f, AirRefill = 30f;

        int seenEvents;
        Volume volume;
        VolumeProfile profile;
        Camera cameraSeen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            pendingHitStop = invertLeft = hitStopReadyAt = 0f;
            crackTokens = CrackCap;
            impactTokens = ImpactCap;
            airTokens = AirCap;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Hud.CritChanceDisplay = CritTree.DisplayCritChance;
            if (instance != null) return;
            var go = new GameObject("Crit World Fx");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CritWorldFx>();
        }

        static bool Endless
        {
            get
            {
                var g = GameManager.Instance;
                return g != null && g.IsEndless && g.Player != null;
            }
        }

        // ---------------------------------------------------------------- calls from the crit effects

        /// <summary>A crit blow rolled <paramref name="count"/> extra crits: its hit-stop grows to match.</summary>
        public static void ExtraCritsRolled(int count) =>
            pendingHitStop = Mathf.Max(pendingHitStop, Mathf.Min(MaxHitStop, BaseHitStop + HitStopPerExtra * count));

        /// <summary>One extra crit went off (<paramref name="index"/> 1 = ×2). <paramref name="target"/> is null when it found no piece.</summary>
        public static void ExtraCrit(EnemyBase target, Vector3 at, Vector3 dir, int index, bool killed)
        {
            Color c = TierColor(index + 1);
            Vector3 hit = target != null ? target.Visual.position + Vector3.up * 1.1f : new Vector3(at.x, 1.1f, at.z);
            HitFlashFx.Spawn(hit, Color.Lerp(c, Color.white, 0.5f), 0.9f + 0.25f * index);
            AirCrack(hit, c, 0.8f + 0.35f * index, index + 1);
            if (Spend(ref crackTokens)) CrackFx.Spawn(new Vector3(at.x, 0f, at.z), 0.6f + 0.35f * index, 0.6f, c);
            switch (index)
            {
                case 1:
                    Sfx.Play("HIT_Crit_2", hit);
                    break;
                case 2:
                    Sfx.Play("HIT_Crit_3", hit);
                    if (target != null) target.Flash(new Color(1.9f, 0.25f, 0.2f), 0.12f);
                    break;
                default:
                    Sfx.Play("HIT_CritGlass", hit);
                    if (PowerScreenFx.TryScreenFlash(InvertCooldown)) invertLeft = InvertTime;
                    // Shattered glass: violet and white shards fly off the piece.
                    Effects.Sparks(hit, Purple, killed ? 18 : 10, 7f);
                    Effects.Sparks(hit, Color.white, killed ? 10 : 6, 8f);
                    RangedFx.Burst(hit, 2.2f, Purple, 0.2f);
                    if (target != null) target.Flash(new Color(1.6f, 1.2f, 2f), 0.08f);
                    break;
            }
        }

        /// <summary>균열 폭발's burst: a golden crack in the board, a ring and a flare.</summary>
        public static void Burst(Vector3 center, float radius, Color color)
        {
            center.y = 0f;
            if (Spend(ref impactTokens)) Vfx.GroundImpact(center, radius, 0.7f, cracks: false, ring: color);
            else Effects.Shockwave(center, radius, color, 0.3f);
            if (Spend(ref crackTokens)) CrackFx.Spawn(center, radius * 0.6f, 0.8f, color);
            RangedFx.Burst(center + Vector3.up * 0.8f, 1.4f + radius * 0.6f, color, 0.22f);
            Effects.Sparks(center + Vector3.up * 0.5f, color, 8, 6f);
        }

        // ---------------------------------------------------------------- per frame

        void Update()
        {
            if (!Endless) return;
            var p = GameManager.Instance.Player;
            int tier = TrailTier(CritTree.DisplayCritChance(p));
            if (tier > 0) p.TintSlashes(TierColor(tier + 1), SlashPriority + tier);
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            crackTokens = Mathf.Min(CrackCap, crackTokens + CrackRefill * dt);
            impactTokens = Mathf.Min(ImpactCap, impactTokens + ImpactRefill * dt);
            airTokens = Mathf.Min(AirCap, airTokens + AirRefill * dt);

            var g = GameManager.Instance;
            if (g == null || !Endless)
            {
                if (g != null) seenEvents = g.DamageEvents;
                pendingHitStop = invertLeft = 0f;
                SetInvert(false);
                return;
            }

            NewCrits(g);
            if (pendingHitStop > 0f)
            {
                // After the swing's own hit-stop was asked for this frame: only ever lengthens it.
                if (Time.unscaledTime >= hitStopReadyAt)
                {
                    g.ExtendHitStop(pendingHitStop);
                    hitStopReadyAt = Time.unscaledTime + pendingHitStop + HitStopGap;
                }
                pendingHitStop = 0f;
            }
            Hud.EdgeGlow = CritFrenzy.EdgeGlow(g.Player);

            if (invertLeft > 0f) invertLeft -= dt;
            SetInvert(invertLeft > 0f && !g.Paused);
        }

        /// <summary>The plain crits among this frame's new damage numbers (extra crits draw their own, see <see cref="ExtraCrit"/>).</summary>
        void NewCrits(GameManager g)
        {
            int fresh = g.DamageEvents - seenEvents;
            seenEvents = g.DamageEvents;
            if (fresh <= 0) return;
            var list = g.Popups;
            bool any = false;
            for (int i = Mathf.Max(0, list.Count - fresh); i < list.Count; i++)
            {
                var pop = list[i];
                if (pop.critTier != 1) continue;
                any = true;
                // The popup floats above the piece: its hit point is lower down.
                Vector3 ground = new Vector3(pop.position.x, 0f, pop.position.z);
                Vector3 hit = ground + Vector3.up * 1.1f;
                HitFlashFx.Spawn(hit, new Color(1f, 0.95f, 0.8f), 0.8f);
                AirCrack(hit, Gold, 0.7f, 1);
                Sfx.Play("HIT_Crit", hit);
            }
            if (any) pendingHitStop = Mathf.Max(pendingHitStop, BaseHitStop);
        }

        static bool Spend(ref float tokens)
        {
            if (tokens < 1f) return false;
            tokens -= 1f;
            return true;
        }

        /// <summary>Slash colour tier for a crit chance: 0 below 100%, 1 orange, 2 red, 3 purple (300%+).</summary>
        static int TrailTier(float chance) => chance >= 3f ? 3 : chance >= 2f ? 2 : chance >= 1f ? 1 : 0;

        /// <summary>Colour of a crit tier: 1 gold, 2 orange, 3 red, 4+ purple (the HUD's numbers use the same steps).</summary>
        public static Color TierColor(int critTier) =>
            critTier <= 1 ? Gold : critTier == 2 ? Orange : critTier == 3 ? Red : Purple;

        static void AirCrack(Vector3 at, Color color, float size, int tier)
        {
            if (!Spend(ref airTokens)) return;
            CritCrackFx.Spawn(at, color, size, tier);
        }

        // ---------------------------------------------------------------- the inverted frame (URP post-processing)

        void SetInvert(bool on)
        {
            if (!on)
            {
                if (volume != null) volume.weight = 0f;
                return;
            }
            if (volume == null) BuildVolume();
            volume.weight = 1f;
            var cam = Camera.main;
            if (cam != null && cam != cameraSeen)
            {
                cameraSeen = cam;
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = true;
            }
        }

        /// <summary>A negative, colourless frame: every channel mixed to its own negative, lifted by 1 (1 − c), then grey.</summary>
        void BuildVolume()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Crit Invert (runtime)";
            var mix = profile.Add<ChannelMixer>(true);
            mix.redOutRedIn.Override(-100f);
            mix.greenOutGreenIn.Override(-100f);
            mix.blueOutBlueIn.Override(-100f);
            var lgg = profile.Add<LiftGammaGain>(true);
            lgg.lift.Override(new Vector4(1f, 1f, 1f, 1f));
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(-100f);
            color.contrast.Override(40f);

            var go = new GameObject("Crit Invert Volume");
            go.transform.SetParent(transform, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 120f;   // over the scene's and the low-health volume
            volume.sharedProfile = profile;
            volume.weight = 0f;
        }

        void OnDestroy()
        {
            if (profile != null) Destroy(profile);
            if (instance == this) instance = null;
        }
    }

    /// <summary>
    /// A golden crack bursting across the struck point, facing the camera: jagged rays that shoot out, hold a moment and
    /// thin away. Higher tiers are bigger and branch more. Runs on real time so it grows through the hit-stop.
    /// </summary>
    public sealed class CritCrackFx : MonoBehaviour
    {
        const float Grow = 0.06f, Hold = 0.12f, Fade = 0.22f;
        readonly List<Transform> parts = new List<Transform>();
        readonly List<Vector3> scales = new List<Vector3>();
        readonly List<float> delays = new List<float>();
        float t;

        public static void Spawn(Vector3 at, Color color, float size, int tier)
        {
            var cam = Camera.main;
            var go = new GameObject("CritCrack");
            go.transform.position = at;
            if (cam != null) go.transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            var fx = go.AddComponent<CritCrackFx>();
            var mat = MaterialLib.Emissive(color, 6f);
            int rays = 5 + Mathf.Min(tier, 4);
            float spin = Random.value * 360f;
            for (int i = 0; i < rays; i++)
            {
                float angle = spin + i * 360f / rays + Random.Range(-15f, 15f);
                fx.Ray(angle, size * Random.Range(0.6f, 1.05f), 0.05f + 0.012f * tier, 3, mat, tier >= 2);
            }
        }

        void Ray(float angle, float length, float width, int segments, Material mat, bool fork)
        {
            Vector2 p = Vector2.zero;
            float seg = length / segments;
            for (int s = 0; s < segments; s++)
            {
                angle += Random.Range(-30f, 30f);
                Vector2 d = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                Vector2 q = p + d * seg;
                Vector2 mid = (p + q) * 0.5f;
                float w = Mathf.Lerp(width, width * 0.3f, (float)s / segments);
                var part = PieceFactory.Part(PrimitiveType.Cube, transform, Vector3.zero, Vector3.one, mat);
                part.localPosition = new Vector3(mid.x, mid.y, 0f);
                part.localRotation = Quaternion.Euler(0f, 0f, angle);
                var scale = new Vector3(seg * 1.08f, w, w * 0.5f);
                part.localScale = new Vector3(0f, scale.y, scale.z);
                part.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                parts.Add(part);
                scales.Add(scale);
                delays.Add((float)s / segments);
                if (fork && s == 1 && Random.value < 0.6f)
                    Ray(angle + (Random.value < 0.5f ? -1f : 1f) * Random.Range(30f, 50f), length * 0.35f, w * 0.7f, 1, mat, false);
                p = q;
            }
        }

        void Update()
        {
            t += Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
            float thin = 1f - Mathf.Clamp01((t - Grow - Hold) / Fade);
            for (int i = 0; i < parts.Count; i++)
            {
                float grow = Mathf.Clamp01((t / Grow - delays[i]) * 2f);
                var s = scales[i];
                parts[i].localScale = new Vector3(s.x * grow, s.y * thin, s.z);
            }
            if (t >= Grow + Hold + Fade) Destroy(gameObject);
        }
    }
}
