using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Screen-wide looks of the heavy (design doc §5.2), as a URP global volume over the scene's own: the full-charge
    /// release's black-and-white freeze (<see cref="Monochrome"/>) and overcharge's darkened screen edges
    /// (<see cref="Overcharge"/>, refreshed every frame while it holds). Made on first use; runs on unscaled time.
    /// </summary>
    public class PowerScreenFx : MonoBehaviour
    {
        static PowerScreenFx instance;

        /// <summary>
        /// Screen-wide colour flashes (the crit's inverted frame, the full charge's black and white) share one budget: once
        /// one shows, none may for a while — on a crowded board they used to fire every few frames and strobe.
        /// </summary>
        static float screenFlashReadyAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => screenFlashReadyAt = 0f;

        /// <summary>True (and the budget spent for <paramref name="cooldown"/> real seconds) when a screen flash may show now.</summary>
        public static bool TryScreenFlash(float cooldown)
        {
            if (Time.unscaledTime < screenFlashReadyAt) return false;
            screenFlashReadyAt = Time.unscaledTime + cooldown;
            return true;
        }

        static PowerScreenFx Instance
        {
            get
            {
                if (instance == null) instance = new GameObject("Power Screen Fx").AddComponent<PowerScreenFx>();
                return instance;
            }
        }

        /// <summary>Drains the colour for <paramref name="seconds"/> (real time), snapping back at the end.</summary>
        public static void Monochrome(float seconds)
        {
            var fx = Instance;
            fx.monoUntil = Mathf.Max(fx.monoUntil, Time.unscaledTime + seconds);
        }

        /// <summary>Darkens the screen edges this frame at <paramref name="level"/> (0–1); call every frame while it holds.</summary>
        public static void Overcharge(float level)
        {
            var fx = Instance;
            fx.overTarget = Mathf.Max(fx.overTarget, Mathf.Clamp01(level));
        }

        Volume volume;
        VolumeProfile profile;
        ColorAdjustments color;
        Vignette vignette;
        Camera cameraSeen;
        float monoUntil, overTarget, over;

        void Awake()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Power Screen (runtime)";
            color = profile.Add<ColorAdjustments>(true);
            vignette = profile.Add<Vignette>(true);
            vignette.color.Override(Color.black);
            vignette.rounded.Override(false);
            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 110f;   // over the scene's volumes and the low-health one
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
            bool mono = Time.unscaledTime < monoUntil;
            over = Mathf.MoveTowards(over, overTarget, Time.unscaledDeltaTime * (overTarget > over ? 4f : 2.5f));
            overTarget = 0f;
            bool on = mono || over > 0.001f;
            volume.weight = on ? 1f : 0f;
            if (!on) return;
            EnsurePostProcessing();
            color.saturation.overrideState = mono;
            color.saturation.value = -100f;
            color.contrast.overrideState = mono;
            color.contrast.value = 35f;
            vignette.active = over > 0.001f;
            vignette.intensity.Override(Mathf.Lerp(0f, 0.55f, over) + 0.05f * over * Mathf.Sin(Time.unscaledTime * 30f));
            vignette.smoothness.Override(Mathf.Lerp(0.3f, 0.6f, over));
        }

        /// <summary>The volume only shows on a camera that renders post-processing.</summary>
        void EnsurePostProcessing()
        {
            var cam = Camera.main;
            if (cam == null || cam == cameraSeen) return;
            cameraSeen = cam;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }
    }
}
