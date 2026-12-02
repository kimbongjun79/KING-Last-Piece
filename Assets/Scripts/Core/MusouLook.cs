using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace KingLastPiece
{
    /// <summary>Owned, runtime-only grading and window atmosphere; never changes a shared profile or renderer.</summary>
    public sealed class MusouLook : MonoBehaviour
    {
        // All art controls live here. Packed RGB constants keep the palette quick to edit.
        const string EndlessScene = "EndlessMode", WindowLightName = "Window Area Light (sunset)";
        const string DustShaderPath = "Shaders/DustMote";
        const float VolumePriority = 50f, TransitionSeconds = 4f, PhaseMinutes = 5f;
        const float Saturation = 12f, Contrast = 18f, BossContrast = 30f, Exposure = 0.2f;
        const float BloomThreshold = 1f, BloomIntensity = 1.2f, BloomScatter = 0.55f;
        const float SunsetTemperature = 10f, DuskTemperature = -4f, NightTemperature = -14f;
        const float BloodTemperature = 5f, BossTemperature = 8f, SplitBalance = -10f;
        const float VignetteIntensity = 0.2f, BossVignetteIntensity = 0.28f;
        const uint SunsetFilter = 0xFFF3E5, DuskFilter = 0xEEE5FF, NightFilter = 0xDAE6FF;
        const uint BloodFilter = 0xFFE0DB, BossFilter = 0xFFD1C7;
        const uint SunsetShadow = 0x6B898A, DuskShadow = 0x77728E, NightShadow = 0x626F8C;
        const uint BloodShadow = 0x82666E, BossShadow = 0x69565E;
        const uint SunsetHighlight = 0xB89A78, DuskHighlight = 0xAA8CAD, NightHighlight = 0x8C9BB5;
        const uint BloodHighlight = 0xBA8578, BossHighlight = 0xC67E6A;
        const uint SunsetEdge = 0x151C23, DuskEdge = 0x20172E, NightEdge = 0x0D172C;
        const uint BloodEdge = 0x300E16, BossEdge = 0x240609;
        const uint SunShaftColor = 0xFFD4A0, MoonShaftColor = 0xB0CFFF;
        const int ShaftCount = 3, DustMaxPerShaft = 28, DustSeed = 4187;
        const float WindowSpacing = 45f, WindowInset = 2f, ShaftEndSpacing = 14f;
        const float ShaftEndHeight = 0.8f, ShaftEndZ = -12f, ShaftStartWidth = 3f, ShaftEndWidth = 10f;
        const float ShaftAlpha = 0.055f, MoonShaftWeight = 0.12f, BreathDepth = 0.12f, BreathPeriod = 18f;
        const float DustEmission = 1.2f, DustLifetime = 20f, DustSpeed = 0.12f;
        const float DustSizeMin = 0.035f, DustSizeMax = 0.075f, DustAlpha = 0.55f;
        const float DustBoxWidth = 10f, DustBoxHeight = 8f, DustBoxLengthFraction = 0.8f;
        const float DustFadeInFraction = 0.2f, DustFadeOutFraction = 0.8f;

        static MusouLook instance;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        GameObject ownedRoot;
        VolumeProfile profile;
        ColorAdjustments grading;
        WhiteBalance whiteBalance;
        SplitToning split;
        Vignette vignette;
        Material shaftMaterial, dustMaterial;
        readonly Transform[] shafts = new Transform[ShaftCount];
        readonly Mesh[] meshes = new Mesh[ShaftCount];
        UniversalAdditionalCameraData cameraData;
        AntialiasingMode savedAA;
        AntialiasingQuality savedQuality;
        Camera boundCamera;
        bool addedCameraData;
        float phase, bossWeight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("Musou Look");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MusouLook>();
        }

        void OnEnable() { SceneManager.activeSceneChanged += SceneChanged; }
        void OnDisable() { SceneManager.activeSceneChanged -= SceneChanged; Release(); }
        void OnApplicationQuit() { Release(); }
        void SceneChanged(Scene previous, Scene next) { Release(); }

        void LateUpdate()
        {
            var game = GameManager.Instance;
            if (game == null || !game.IsEndless || SceneManager.GetActiveScene().name != EndlessScene)
            {
                if (ownedRoot != null || cameraData != null) Release();
                return;
            }
            if (ownedRoot == null) CreateLook(game.gameObject.layer);
            var camera = Camera.main;
            if (camera != boundCamera) BindCamera(camera);

            bool title = game.State == GameManager.GameState.Title;
            if (title) { phase = 0f; bossWeight = 0f; }
            else if (game.State == GameManager.GameState.Playing && game.Director != null)
            {
                // A five-minute palette interval is continuous; upgrades/pause retain the current palette.
                float target = Mathf.Clamp(game.Director.Minutes / PhaseMinutes - 1f, 0f, 3f);
                phase = Mathf.MoveTowards(phase, target, Time.unscaledDeltaTime / TransitionSeconds);
                bossWeight = Mathf.MoveTowards(bossWeight, game.Director.Megatron != null ? 1f : 0f,
                    Time.unscaledDeltaTime / TransitionSeconds);
            }
            ApplyPalette();
            UpdateAtmosphere(camera);
        }

        void CreateLook(int layer)
        {
            ownedRoot = new GameObject("Musou Look (runtime only)") { layer = layer };
            ownedRoot.transform.SetParent(transform, false);
            var volume = ownedRoot.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = VolumePriority;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            volume.sharedProfile = profile;
            grading = profile.Add<ColorAdjustments>();
            grading.saturation.Override(Saturation);
            grading.contrast.Override(Contrast);
            grading.postExposure.Override(Exposure);
            grading.colorFilter.Override(Rgb(SunsetFilter));
            whiteBalance = profile.Add<WhiteBalance>();
            whiteBalance.temperature.Override(SunsetTemperature);
            split = profile.Add<SplitToning>();
            split.shadows.Override(Rgb(SunsetShadow));
            split.highlights.Override(Rgb(SunsetHighlight));
            split.balance.Override(SplitBalance);
            vignette = profile.Add<Vignette>();
            vignette.color.Override(Rgb(SunsetEdge));
            vignette.intensity.Override(VignetteIntensity);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(BloomThreshold);
            bloom.intensity.Override(BloomIntensity);
            bloom.scatter.Override(BloomScatter);
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            CreateAtmosphere();
            // The sharper pipeline and fine grain under this grading (removed with ownedRoot, which restores the pipeline).
            RealismLook.Use(ownedRoot, RealismLook.Classroom);
        }

        void BindCamera(Camera camera)
        {
            RestoreCamera();
            boundCamera = camera;
            if (camera == null) return;
            cameraData = camera.GetComponent<UniversalAdditionalCameraData>();
            addedCameraData = cameraData == null;
            if (addedCameraData) cameraData = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            savedAA = cameraData.antialiasing;
            savedQuality = cameraData.antialiasingQuality;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;
        }

        void RestoreCamera()
        {
            if (cameraData != null)
            {
                cameraData.antialiasing = savedAA;
                cameraData.antialiasingQuality = savedQuality;
                if (addedCameraData) Destroy(cameraData);
            }
            cameraData = null;
            boundCamera = null;
            addedCameraData = false;
        }

        static Color Rgb(uint rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
        Color Palette(uint sunset, uint dusk, uint night, uint blood, uint boss)
        {
            Color a, b;
            float t;
            if (phase < 1f) { a = Rgb(sunset); b = Rgb(dusk); t = phase; }
            else if (phase < 2f) { a = Rgb(dusk); b = Rgb(night); t = phase - 1f; }
            else { a = Rgb(night); b = Rgb(blood); t = phase - 2f; }
            return Color.Lerp(Color.Lerp(a, b, Mathf.SmoothStep(0f, 1f, t)), Rgb(boss), bossWeight);
        }

        void ApplyPalette()
        {
            grading.colorFilter.value = Palette(SunsetFilter, DuskFilter, NightFilter, BloodFilter, BossFilter);
            grading.contrast.value = Mathf.Lerp(Contrast, BossContrast, bossWeight);
            split.shadows.value = Palette(SunsetShadow, DuskShadow, NightShadow, BloodShadow, BossShadow);
            split.highlights.value = Palette(SunsetHighlight, DuskHighlight, NightHighlight, BloodHighlight, BossHighlight);
            vignette.color.value = Palette(SunsetEdge, DuskEdge, NightEdge, BloodEdge, BossEdge);
            vignette.intensity.value = Mathf.Lerp(VignetteIntensity, BossVignetteIntensity, bossWeight);
            float temperature = phase < 1f ? Mathf.Lerp(SunsetTemperature, DuskTemperature, phase) :
                phase < 2f ? Mathf.Lerp(DuskTemperature, NightTemperature, phase - 1f) :
                Mathf.Lerp(NightTemperature, BloodTemperature, phase - 2f);
            whiteBalance.temperature.value = Mathf.Lerp(temperature, BossTemperature, bossWeight);
        }

        void CreateAtmosphere()
        {
            // Anchor to the actual sunset fixture on the +Z glass wall, not an assumed room scale.
            Light window = null;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.gameObject.scene == SceneManager.GetActiveScene() && light.name == WindowLightName)
                { window = light; break; }
            if (window == null) return;
            var shader = Resources.Load<Shader>(DustShaderPath);
            if (shader == null) return;
            shaftMaterial = new Material(shader) { name = "Musou window shafts (runtime)", hideFlags = HideFlags.HideAndDontSave };
            dustMaterial = new Material(shader) { name = "Musou dust (runtime)", hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < ShaftCount; i++)
            {
                float offset = i - (ShaftCount - 1) * 0.5f;
                Vector3 start = window.transform.position + new Vector3(offset * WindowSpacing, 0f, -WindowInset);
                Vector3 end = new Vector3(offset * ShaftEndSpacing, ShaftEndHeight, ShaftEndZ);
                float length = Vector3.Distance(start, end);
                var go = new GameObject("Window shaft " + i);
                go.transform.SetParent(ownedRoot.transform, false);
                go.transform.position = start;
                go.transform.rotation = Quaternion.LookRotation(end - start);
                shafts[i] = go.transform;
                var mesh = new Mesh { name = "Soft window shaft", hideFlags = HideFlags.HideAndDontSave };
                mesh.vertices = new[] { new Vector3(-ShaftStartWidth, 0f, 0f), new Vector3(ShaftStartWidth, 0f, 0f),
                    new Vector3(-ShaftEndWidth, 0f, length), new Vector3(ShaftEndWidth, 0f, length) };
                mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                mesh.RecalculateBounds();
                meshes[i] = mesh;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = shaftMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                CreateDust(i, start, end, length);
            }
        }

        void CreateDust(int index, Vector3 start, Vector3 end, float length)
        {
            var go = new GameObject("Window dust " + index);
            go.transform.SetParent(ownedRoot.transform, false);
            go.transform.position = (start + end) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(end - start);
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed = false;
            particles.randomSeed = (uint)(DustSeed + index);
            var main = particles.main;
            main.maxParticles = DustMaxPerShaft;
            main.startLifetime = DustLifetime;
            main.startSpeed = DustSpeed;
            main.startSize = new ParticleSystem.MinMaxCurve(DustSizeMin, DustSizeMax);
            main.startColor = new Color(1f, 1f, 1f, DustAlpha);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true;
            main.prewarm = true;
            main.duration = DustLifetime;
            main.playOnAwake = false;
            var emission = particles.emission;
            emission.rateOverTime = DustEmission;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(DustBoxWidth, DustBoxHeight, length * DustBoxLengthFraction);
            var color = particles.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, DustFadeInFraction),
                    new GradientAlphaKey(1f, DustFadeOutFraction), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = dustMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            particles.Play();
        }

        void UpdateAtmosphere(Camera camera)
        {
            if (shaftMaterial == null) return;
            float night = Mathf.SmoothStep(0f, 1f, phase);
            Color tint = Color.Lerp(Rgb(SunShaftColor), Rgb(MoonShaftColor), night);
            float weight = Mathf.Lerp(1f, MoonShaftWeight, night) * (1f - bossWeight);
            float breath = 1f - BreathDepth + BreathDepth * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI / BreathPeriod)));
            tint.a = ShaftAlpha * weight * breath;
            shaftMaterial.SetColor(ColorId, tint);
            tint.a = weight;
            dustMaterial.SetColor(ColorId, tint);
            if (camera == null) return;
            for (int i = 0; i < ShaftCount; i++)
            {
                var shaft = shafts[i];
                if (shaft == null) continue;
                Vector3 direction = shaft.forward;
                Vector3 across = Vector3.Cross(direction, camera.transform.position - shaft.position);
                if (across.sqrMagnitude > 0.001f)
                    shaft.rotation = Quaternion.LookRotation(direction, Vector3.Cross(direction, across));
            }
        }

        void Release()
        {
            RestoreCamera();
            if (ownedRoot != null) { ownedRoot.SetActive(false); Destroy(ownedRoot); }
            ownedRoot = null;
            if (profile != null)
            {
                foreach (var component in profile.components) Destroy(component);
                Destroy(profile);
            }
            profile = null;
            if (shaftMaterial != null) Destroy(shaftMaterial);
            if (dustMaterial != null) Destroy(dustMaterial);
            shaftMaterial = dustMaterial = null;
            for (int i = 0; i < ShaftCount; i++)
            {
                if (meshes[i] != null) Destroy(meshes[i]);
                meshes[i] = null;
                shafts[i] = null;
            }
            phase = bossWeight = 0f;
        }
    }
}
