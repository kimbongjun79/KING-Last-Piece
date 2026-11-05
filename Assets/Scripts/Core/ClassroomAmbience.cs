using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Sunset from the classroom's window wall lights and shades the board. The ceiling panels supply a separate
    /// cool fill; their emissive rectangles, not URP's unsupported realtime area lights, appear in the board probe.
    /// Applied by the editor before baking the probe and again at runtime after the hall's camera setup.
    /// </summary>
    public class ClassroomAmbience : MonoBehaviour
    {
        [Header("Sunset through the windows (+Z)")]
        public Color sunColor = new Color(1f, 0.72f, 0.48f);
        public float sunIntensity = 0.18f;
        [Tooltip("A soft, shadowless lift in the same direction as the sunset.")]
        public Vector3 sunAngles = new Vector3(14f, 4f, 0f);

        [Header("Sunset (main light, casts long piece shadows)")]
        public Light shadowLight;
        public Color shadowLightColor = new Color(1f, 0.68f, 0.43f);
        public float shadowLightIntensity = 1.35f;
        [Tooltip("Low light from the window wall (+Z), grazing the battlefield.")]
        public Vector3 shadowLightAngles = new Vector3(14f, 4f, 0f);
        [Range(0f, 1f)] public float shadowStrength = 0.72f;
        [Tooltip("Shadow depth / normal biases (flat squares side by side streak without them).")]
        public float shadowDepthBias = 1f, shadowNormalBias = 1.2f;
        [Tooltip("Shadow distance in this scene: only the battlefield needs shadows.")]
        public float shadowDistance = 90f;

        [Header("Ceiling fluorescent panels")]
        public Color fixtureColor = new Color(0.78f, 0.88f, 1f);
        public float fixtureIntensity = 700f;
        public float fixtureRange = 205f;
        [Range(1f, 179f)] public float fixtureSpotAngle = 100f;
        [Tooltip("Shared emissive diffuser material, saved by the look pass for the baked classroom.")]
        public Material fixtureDiffuser;

        [Header("Room")]
        [Tooltip("Sky seen through the windows (3D Skybox ▸ 05-Green Fields, SDR).")]
        public Material skybox;
        public Color ambient = new Color(0.32f, 0.28f, 0.28f);
        public Color sky = new Color(0.77f, 0.62f, 0.55f);
        public Color fog = new Color(0.59f, 0.49f, 0.46f);
        public float fogStart = 250f, fogEnd = 1600f;
        [Tooltip("The room is ~360 m across and the trees further out.")]
        public float farClip = 2500f;
        [Tooltip("Polished board squares reflect the emissive ceiling panels in the baked probe.")]
        public float boardSmoothness = 0.58f;

        float savedShadowDistance = -1f;
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Start()
        {
            ClassroomBlockout.Dress(transform);
            Apply();
        }
        public void Apply()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l == shadowLight) continue;
                if (l.type == LightType.Directional)
                {
                    l.transform.rotation = Quaternion.Euler(sunAngles);
                    l.color = sunColor;
                    l.intensity = sunIntensity;
                    l.shadows = LightShadows.None;
                }
                else if (l.name == "Brazier Light") l.enabled = false;
            }
            if (shadowLight != null)
            {
                shadowLight.gameObject.name = "Sunset (window light)";
                shadowLight.type = LightType.Directional;
                shadowLight.transform.rotation = Quaternion.Euler(shadowLightAngles);
                shadowLight.color = shadowLightColor;
                shadowLight.intensity = shadowLightIntensity;
                shadowLight.shadows = LightShadows.Soft;
                shadowLight.shadowStrength = shadowStrength;
                var data = shadowLight.GetComponent<UniversalAdditionalLightData>();
                if (data == null) data = shadowLight.gameObject.AddComponent<UniversalAdditionalLightData>();
                data.usePipelineSettings = false;
                shadowLight.shadowBias = shadowDepthBias;
                shadowLight.shadowNormalBias = shadowNormalBias;
                RenderSettings.sun = shadowLight;   // URP's main light casts the sunset shadows
            }
            IlluminatePanels();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            if (skybox != null) RenderSettings.skybox = skybox;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = sky;
                cam.clearFlags = skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                cam.farClipPlane = farClip;
            }
            if (Application.isPlaying && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                if (savedShadowDistance < 0f) savedShadowDistance = urp.shadowDistance;
                urp.shadowDistance = shadowDistance;
            }
            if (Application.isPlaying) CalmTheBoard();
        }

        // Spots light the room; a downward-facing emissive diffuser gives the baked probe rectangular highlights.
        // URP does not support realtime area/rectangle lights, so the spots must not stand in for their reflected shape.
        void IlluminatePanels()
        {
            var room = transform.Find("Room");
            var panels = room != null ? room.Find("LED Panels") : null;
            if (panels == null) return;
            Vector3 target = transform.TransformPoint(new Vector3(0f, 0.8f, 0f));
            var diffuserMaterial = fixtureDiffuser;
            if (diffuserMaterial == null && Application.isPlaying)
                diffuserMaterial = MaterialLib.Emissive(new Color(0.86f, 0.94f, 1f), 3.5f);
            var block = new MaterialPropertyBlock();
            foreach (Transform panel in panels)
            {
                bool found = false;
                Bounds bounds = default;
                foreach (var renderer in panel.GetComponentsInChildren<Renderer>())
                {
                    if (renderer.name == "Fluorescent Diffuser") continue;
                    if (!found) { bounds = renderer.bounds; found = true; }
                    else bounds.Encapsulate(renderer.bounds);
                    // The imported fixture shares one material between its housing and luminous face; suppress
                    // housing emission per renderer without changing its original asset or any other scene props.
                    renderer.GetPropertyBlock(block);
                    block.SetColor(EmissionId, Color.black);
                    renderer.SetPropertyBlock(block);
                }
                if (!found) continue;

                var diffuser = panel.Find("Fluorescent Diffuser");
                if (diffuserMaterial != null)
                {
                    if (diffuser == null)
                    {
                        diffuser = PieceFactory.Part(PrimitiveType.Quad, panel, Vector3.zero, Vector3.one, diffuserMaterial);
                        diffuser.name = "Fluorescent Diffuser";
                        diffuser.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    var face = diffuser.GetComponent<Renderer>();
                    if (face.sharedMaterial != diffuserMaterial) face.sharedMaterial = diffuserMaterial;
                    diffuser.position = new Vector3(bounds.center.x, bounds.min.y - 0.03f, bounds.center.z);
                    diffuser.rotation = Quaternion.Euler(90f, 0f, 0f);
                    diffuser.localScale = new Vector3(bounds.size.x * 0.85f / panel.lossyScale.x,
                        bounds.size.z * 0.85f / panel.lossyScale.z, 1f);
                }

                var holder = panel.Find("Fluorescent Light");
                if (holder == null)
                {
                    holder = new GameObject("Fluorescent Light").transform;
                    holder.SetParent(panel, false);
                }
                var light = holder.GetComponent<Light>();
                if (light == null) light = holder.gameObject.AddComponent<Light>();
                light.type = LightType.Spot;
                light.transform.position = new Vector3(bounds.center.x, bounds.min.y - ClassroomBlockout.M(0.015f), bounds.center.z);
                light.transform.rotation = Quaternion.LookRotation(target - light.transform.position);
                light.color = fixtureColor;
                light.intensity = fixtureIntensity;
                light.range = fixtureRange;
                light.spotAngle = fixtureSpotAngle;
                light.innerSpotAngle = 65f;
                light.shadows = LightShadows.None;
                light.enabled = true;
            }
        }

        /// <summary>
        /// The board's squares stop casting shadows on one another (pieces still shade the board);
        /// their finish is set per renderer so shared materials keep the hall's polish.
        /// </summary>
        public void CalmTheBoard()
        {
            var board = FindFirstObjectByType<ArenaBoard>();
            if (board == null) return;
            var squares = board.squares[0] != null ? board.squares[0].parent : null;
            if (squares == null) return;
            var mpb = new MaterialPropertyBlock();
            foreach (var r in board.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(transform)) continue;   // the classroom itself
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r.transform.parent != squares) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(SmoothnessId, boardSmoothness);
                r.SetPropertyBlock(mpb);
            }
        }

        void OnDestroy()
        {
            if (savedShadowDistance >= 0f && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.shadowDistance = savedShadowDistance;
        }
    }
}
