using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Photoreal pass of a scene's image (play mode only; nothing on disk changes). It swaps in a runtime copy of the URP
    /// asset with a 64-step grading LUT, a 64-bit colour buffer (no banding in the dark gradients) and a
    /// 4096 main-light shadow map; turns on SMAA on the main camera; and lays a graded global volume over the scene's look.
    /// (HDR grading mode was tried and left out: the hall's lighting and the default profile's grading crushed to blue-black.)
    /// A colourist's LUT dropped at <c>Resources/Looks/&lt;name&gt;.png</c> (strip format 4096×64, matching the 64-step grading;
    /// import: uncompressed, no mip maps, linear) is applied on top.
    /// Leaving the scene (the component destroyed) puts the original pipeline asset back.
    /// The normal mode's hall uses <see cref="Hall"/>; the 무쌍 classroom <see cref="Classroom"/> (under MusouLook's grading).
    /// </summary>
    public sealed class RealismLook : MonoBehaviour
    {
        /// <summary>One look: the volume's grade and the LUT it looks for. All values [제안 - 개발 기본값].</summary>
        public struct Preset
        {
            public string lut;
            /// <summary>False: the scene's own grading owns colour, bloom, vignette and tonemapping (무쌍's MusouLook);
            /// this volume then adds only the film grain and the lens fringe.</summary>
            public bool grade;
            public float exposure, contrast, saturation, temperature, tint;
            public Color shadows, midtones, highlights;   // ShadowsMidtonesHighlights (w = brightness offset)
            public Color splitShadows, splitHighlights;
            public float bloomThreshold, bloomIntensity, bloomScatter;
            public float vignette, grain, aberration;
        }

        /// <summary>
        /// The normal mode's moonlit marble hall: the hall's exposure, a neutral white point (the hall's cool-violet cast
        /// pulled back toward natural marble), firmer contrast, a little less saturation, highlights rolled off and shadows
        /// only a touch cool; tighter bloom (only real light sources bloom), a soft vignette and fine grain.
        /// </summary>
        public static readonly Preset Hall = new Preset
        {
            lut = "HallLut", grade = true,
            exposure = 0.3f, contrast = 16f, saturation = -8f, temperature = 3f, tint = -4f,
            shadows = new Vector4(0.99f, 1f, 1.02f, -0.02f),
            midtones = new Vector4(1f, 1f, 1f, 0f),
            highlights = new Vector4(1f, 1f, 1f, -0.03f),
            splitShadows = new Color(0.5f, 0.5f, 0.5f), splitHighlights = new Color(0.5f, 0.5f, 0.5f),
            bloomThreshold = 1.15f, bloomIntensity = 0.4f, bloomScatter = 0.65f,
            vignette = 0.28f, grain = 0.12f, aberration = 0.02f,
        };

        /// <summary>
        /// 무쌍's sunset classroom: MusouLook keeps its time-of-day grading (sunset → night → blood → boss); this adds the
        /// sharper pipeline (SMAA, 64-step LUT, 64-bit colour, 4096 shadows), a fine grain and a faint lens fringe.
        /// </summary>
        public static readonly Preset Classroom = new Preset
        {
            lut = "ClassroomLut", grade = false, grain = 0.1f, aberration = 0.015f,
        };

        static RenderPipelineAsset original;
        static UniversalRenderPipelineAsset enhanced;
        static bool fromQuality;

        Volume volume;
        VolumeProfile profile;

        /// <summary>Adds (or refreshes) the look on <paramref name="host"/> for this scene.</summary>
        public static void Use(GameObject host, Preset preset)
        {
            if (!Application.isPlaying) return;
            var look = host.GetComponent<RealismLook>();
            if (look == null) look = host.AddComponent<RealismLook>();
            look.Apply(preset);
        }

        void Apply(Preset p)
        {
            UseEnhancedPipeline();
            var cam = Camera.main;
            var data = cam != null ? cam.GetUniversalAdditionalCameraData() : null;
            if (data != null)
            {
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.renderPostProcessing = true;
            }
            BuildVolume(p);
        }

        /// <summary>The runtime copy of the active URP asset with the realism settings (made once, reused across scenes).</summary>
        static void UseEnhancedPipeline()
        {
            if (enhanced != null && GraphicsSettings.currentRenderPipeline == enhanced) return;
            fromQuality = QualitySettings.renderPipeline != null;
            original = fromQuality ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline;
            if (original is not UniversalRenderPipelineAsset urp) return;
            if (enhanced == null)
            {
                enhanced = Instantiate(urp);
                enhanced.name = urp.name + " (Realism)";
                enhanced.hideFlags = HideFlags.DontSave;
                enhanced.colorGradingLutSize = 64;
                enhanced.hdrColorBufferPrecision = HDRColorBufferPrecision._64Bits;
                enhanced.mainLightShadowmapResolution = 4096;
            }
            enhanced.shadowDistance = urp.shadowDistance;   // a scene may have tuned it (ClassroomAmbience) before this swap
            if (fromQuality) QualitySettings.renderPipeline = enhanced;
            else GraphicsSettings.defaultRenderPipeline = enhanced;
        }

        static void RestorePipeline()
        {
            if (enhanced == null || original == null || GraphicsSettings.currentRenderPipeline != enhanced) return;
            if (fromQuality) QualitySettings.renderPipeline = original;
            else GraphicsSettings.defaultRenderPipeline = original;
        }

        /// <summary>The project's URP asset (the original under the runtime copy): what scene scripts read and tune.</summary>
        public static UniversalRenderPipelineAsset BaseAsset =>
            (enhanced != null && original != null && GraphicsSettings.currentRenderPipeline == enhanced
                ? original : GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;

        /// <summary>Sets the shadow distance on the project's URP asset and on the runtime copy alike.</summary>
        public static void SetShadowDistance(float distance)
        {
            var urp = BaseAsset;
            if (urp != null) urp.shadowDistance = distance;
            if (enhanced != null) enhanced.shadowDistance = distance;
        }

        void BuildVolume(Preset p)
        {
            if (volume == null)
            {
                var go = new GameObject("Realism Look");
                go.transform.SetParent(transform, false);
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 6f;   // over the scene's own look (the hall's is 5)
            }
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Realism Look (runtime)";
                profile.hideFlags = HideFlags.DontSave;
            }
            volume.sharedProfile = profile;

            var grain = Get<FilmGrain>();
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(p.grain);
            grain.response.Override(0.8f);
            Get<ChromaticAberration>().intensity.Override(p.aberration);
            if (p.grade) Grade(p);

            var lut = string.IsNullOrEmpty(p.lut) ? null : Resources.Load<Texture2D>("Looks/" + p.lut);
            var lookup = Get<ColorLookup>();
            lookup.active = lut != null;
            if (lut != null)
            {
                lookup.texture.Override(lut);
                lookup.contribution.Override(1f);
            }
        }

        T Get<T>() where T : VolumeComponent
        {
            if (!profile.TryGet(out T c)) c = profile.Add<T>(true);
            c.active = true;
            return c;
        }

        void Grade(Preset p)
        {
            Get<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var color = Get<ColorAdjustments>();
            color.postExposure.Override(p.exposure);
            color.contrast.Override(p.contrast);
            color.saturation.Override(p.saturation);
            color.colorFilter.Override(Color.white);
            var balance = Get<WhiteBalance>();
            balance.temperature.Override(p.temperature);
            balance.tint.Override(p.tint);
            var smh = Get<ShadowsMidtonesHighlights>();
            smh.shadows.Override(p.shadows);
            smh.midtones.Override(p.midtones);
            smh.highlights.Override(p.highlights);
            var split = Get<SplitToning>();
            split.shadows.Override(p.splitShadows);
            split.highlights.Override(p.splitHighlights);
            split.balance.Override(0f);
            var bloom = Get<Bloom>();
            bloom.threshold.Override(p.bloomThreshold);
            bloom.intensity.Override(p.bloomIntensity);
            bloom.scatter.Override(p.bloomScatter);
            bloom.highQualityFiltering.Override(true);
            var vignette = Get<Vignette>();
            vignette.intensity.Override(p.vignette);
            vignette.smoothness.Override(0.45f);
        }

        void OnDestroy()
        {
            RestorePipeline();
            if (profile != null) Destroy(profile);
        }
    }
}
