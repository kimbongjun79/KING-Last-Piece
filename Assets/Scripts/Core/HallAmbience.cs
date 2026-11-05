using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Cool moonlight and a soft rim reveal both armies without a stage hotspot in the board.
    /// Dim red lights at the gem towers reach the outer squares; blue-gray distance fog
    /// hides the hall beyond the arena while leaving the attack squares readable.
    /// Added by the look pass (so the scene view shows it) and applied again at start.
    /// </summary>
    [ExecuteAlways]
    public class HallAmbience : MonoBehaviour
    {
        [Header("Moonlight (main light, soft shadows)")]
        public Color moonColor = new Color(0.62f, 0.76f, 1f);
        public float moonIntensity = 1.1f;
        public Vector3 moonAngles = new Vector3(62f, -28f, 0f);
        [Range(0f, 1f)] public float moonShadowStrength = 0.55f;

        [Header("Rim light behind the black army (cold, no shadows)")]
        public Color rimColor = new Color(0.60f, 0.74f, 0.97f);
        public float rimIntensity = 155f;

        [Header("King's light")]
        public Color kingColor = new Color(0.75f, 0.86f, 1f);
        public float kingIntensity = 3.2f, kingRange = 7f, kingHeight = 3.2f;

        [Header("Gem towers (faint red spill at the board edges)")]
        public Color gemColor = new Color(1f, 0.07f, 0.10f);
        public float gemIntensity = 3f, gemRange = 10.5f, gemHeight = 5.5f;

        [Header("Hall")]
        public Color ambient = new Color(0.25f, 0.28f, 0.36f);
        public Color fog = new Color(0.045f, 0.065f, 0.10f);
        public float fogStart = 20f, fogEnd = 43f;
        [Tooltip("Post-processing look of the hall (made by the look pass; built in memory if missing).")]
        public VolumeProfile profile;

        Light king;

        /// <summary>The hall's light on the arena (added if the scene has none yet).</summary>
        public static HallAmbience Ensure(Transform arena)
        {
            var h = arena.GetComponent<HallAmbience>();
            if (h == null) h = arena.gameObject.AddComponent<HallAmbience>();
            else h.Apply();
            return h;
        }

        void OnEnable() => Apply();

        void LateUpdate()
        {
            // The King's light follows him.
            if (king == null || !Application.isPlaying) return;
            var g = GameManager.Instance;
            if (g != null && g.Player != null) king.transform.position = g.Player.FlatPos + Vector3.up * kingHeight;
        }

        public void Apply()
        {
            Light moon = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional && moon == null) moon = l;
                else if (l.name == "Brazier Light") l.enabled = false;   // the brazier bowls are gone: the gems glow instead
            }
            if (moon != null)
            {
                moon.transform.rotation = Quaternion.Euler(moonAngles);
                moon.color = moonColor;
                moon.intensity = moonIntensity;
                moon.shadows = LightShadows.Soft;
                moon.shadowStrength = moonShadowStrength;
                moon.shadowBias = 1f;
                moon.shadowNormalBias = 1.2f;
                RenderSettings.sun = moon;
            }

            // The former warm stage spotlight made a fluorescent-looking hotspot in the polished marble.
            var oldStage = transform.Find("Stage Light");
            if (oldStage != null)
            {
                if (Application.isPlaying) Destroy(oldStage.gameObject);
                else DestroyImmediate(oldStage.gameObject);
            }

            // Broad, shadowless fill lifts the far ranks without a warm reflection or a centered spot.
            var rim = Child("Rim Light", LightType.Spot);
            rim.transform.position = new Vector3(0f, 7f, 17f);
            rim.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1.2f, 0f) - rim.transform.position);
            rim.spotAngle = 95f;
            rim.innerSpotAngle = 50f;
            rim.range = 40f;
            rim.color = rimColor;
            rim.intensity = rimIntensity;
            rim.shadows = LightShadows.None;

            king = Child("King Light", LightType.Point);
            king.range = kingRange;
            king.color = kingColor;
            king.intensity = kingIntensity;
            king.shadows = LightShadows.None;

            GemLights();

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = fog;
                var data = cam.GetComponent<UniversalAdditionalCameraData>();
                if (data != null) data.renderPostProcessing = true;
            }
            Look();
        }

        /// <summary>Reuse one light per tower; the short reach catches nearby edges, not the center 15 units away.</summary>
        void GemLights()
        {
            var pillars = transform.Find("Pillars");
            if (pillars == null) return;
            foreach (Transform pillar in pillars)
            {
                var tower = pillar.Find("Gem Tower");
                if (tower == null) continue;
                var t = pillar.Find("Gem Light");
                var light = t != null ? t.GetComponent<Light>() : null;
                if (light == null)
                {
                    light = t != null ? t.gameObject.AddComponent<Light>() : new GameObject("Gem Light").AddComponent<Light>();
                }
                if (light.transform.parent != pillar) light.transform.SetParent(pillar, true);
                light.transform.SetPositionAndRotation(tower.position + Vector3.up * gemHeight, Quaternion.identity);
                light.gameObject.SetActive(true);
                light.enabled = true;
                light.type = LightType.Point;
                light.color = gemColor;
                light.intensity = gemIntensity;
                light.range = gemRange;
                light.shadows = LightShadows.None;
            }
        }

        Light Child(string name, LightType type)
        {
            var t = transform.Find(name);
            var l = t != null ? t.GetComponent<Light>() : null;
            if (l == null)
            {
                l = new GameObject(name).AddComponent<Light>();
                l.transform.SetParent(transform, false);
            }
            l.type = type;
            return l;
        }

        /// <summary>The hall's post-processing, on its own global volume (above the scene's default one).</summary>
        void Look()
        {
            if (profile == null && !Application.isPlaying) return;   // the look pass gives it its profile asset
            var t = transform.Find("Hall Look");
            var volume = t != null ? t.GetComponent<Volume>() : null;
            if (volume == null)
            {
                volume = new GameObject("Hall Look").AddComponent<Volume>();
                volume.transform.SetParent(transform, false);
            }
            volume.isGlobal = true;
            volume.priority = 5f;
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Hall Look (runtime)";
                Fill(profile);
            }
            volume.sharedProfile = profile;
        }

        /// <summary>Bloom on the glows, a heavy vignette, deeper contrast, ACES, and a soft blur beyond the fight.</summary>
        public static void Fill(VolumeProfile p)
        {
            T Get<T>() where T : VolumeComponent
            {
                if (!p.TryGet(out T c)) c = p.Add<T>(true);
                c.active = true;
                return c;
            }
            var bloom = Get<Bloom>();
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.55f);
            var vignette = Get<Vignette>();
            vignette.intensity.Override(0.42f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(Color.black);
            var color = Get<ColorAdjustments>();
            color.postExposure.Override(-0.1f);
            color.contrast.Override(18f);
            color.saturation.Override(-8f);
            color.colorFilter.Override(new Color(0.96f, 0.95f, 1f));
            var tone = Get<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);
            var dof = Get<DepthOfField>();
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(26f);
            dof.gaussianEnd.Override(60f);
            dof.gaussianMaxRadius.Override(1.2f);
        }
    }
}
