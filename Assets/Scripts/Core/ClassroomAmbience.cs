using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Sunset from the classroom's window wall and the ceiling fluorescent panels light the board through baked
    /// Rectangle area lights (ClassroomAreaLights); this component sets the ambient, fog, sky and sun fill, and dresses
    /// the panels' emissive faces so the board's reflection probe captures their rectangular shape.
    /// Applied by the editor before baking the probe and again at runtime after the hall's camera setup.
    /// </summary>
    public class ClassroomAmbience : MonoBehaviour
    {
        [Header("Realtime sun (shadows of the moving pieces)")]
        // A soft warm sunset: the deep orange tired the eyes and drowned the attack warnings, near-white lost the mood.
        public Color sunColor = new Color(1f, 0.82f, 0.66f);
        public float sunIntensity = 0.65f;
        [Tooltip("Low light entering through the front windows (+Z wall) toward the King, travelling toward -Z.")]
        public Vector3 sunAngles = new Vector3(18f, 176f, 0f);
        [Range(0f, 1f)] public float shadowStrength = 0.72f;
        [Tooltip("Shadow depth / normal biases (flat squares side by side streak without them).")]
        public float shadowDepthBias = 1f, shadowNormalBias = 1.2f;
        [Tooltip("Shadow distance in this scene: only the battlefield needs shadows.")]
        public float shadowDistance = 90f;

        [Header("Ceiling fluorescent panels")]
        [Tooltip("Shared emissive diffuser material, saved by the look pass for the baked classroom.")]
        public Material fixtureDiffuser;

        [Header("Room")]
        [Tooltip("Sky seen through the windows (3D Skybox ▸ 05-Green Fields, SDR).")]
        public Material skybox;
        public Color ambient = new Color(0.32f, 0.30f, 0.28f);
        public Color sky = new Color(0.80f, 0.72f, 0.64f);
        public Color fog = new Color(0.62f, 0.55f, 0.50f);
        public float fogStart = 250f, fogEnd = 1600f;
        [Tooltip("The room is ~360 m across and the trees further out.")]
        public float farClip = 2500f;
        [Tooltip("Smoothness of the board's marble squares (the same polish as the normal mode's hall).")]
        [Range(0f, 1f)] public float boardSmoothness = 0.85f;
        [Tooltip("Strength of the board's reflection of the room. Above the normal mode's 1: the squares show no direct-light " +
                 "highlight here (CalmTheBoard), so the window and panel glow in the reflection is the board's only sheen.")]
        [Range(0f, 2f)] public float boardSheen = 1.5f;

        float savedShadowDistance = -1f;
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        const string NoDirectSpecular = "_SPECULARHIGHLIGHTS_OFF";
        // The authored Resources/Materials/KLP_BoardNoDirectSpec keeps the Lit + normal map + emission variant in player builds.
        readonly Dictionary<Material, Material> boardMaterials = new Dictionary<Material, Material>();

        void Start()
        {
            ClassroomBlockout.Dress(transform);
            Apply();
        }
        public void Apply()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                // The piece lights' directional (black pieces only) is not the sun.
                if (l.type == LightType.Directional && l.GetComponentInParent<PieceLights>() == null)
                {
                    // The realtime sun is only the shadow caster for the moving pieces (area lights cannot be
                    // realtime in URP): it comes through the front windows, the same way as the baked window light.
                    l.transform.rotation = Quaternion.Euler(sunAngles);
                    l.color = sunColor;
                    l.intensity = sunIntensity;
                    l.shadows = LightShadows.Soft;
                    l.shadowStrength = shadowStrength;
                    l.shadowBias = shadowDepthBias;
                    l.shadowNormalBias = shadowNormalBias;
                    var data = l.GetComponent<UniversalAdditionalLightData>();
                    if (data == null) data = l.gameObject.AddComponent<UniversalAdditionalLightData>();
                    data.usePipelineSettings = false;
                    RenderSettings.sun = l;
                }
                else if (l.name == "Brazier Light") l.enabled = false;
            }
            IlluminatePanels();
            var pieceLights = GetComponent<PieceLights>();
            if (pieceLights == null) pieceLights = gameObject.AddComponent<PieceLights>();
            pieceLights.Apply();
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
            if (Application.isPlaying && RealismLook.BaseAsset is UniversalRenderPipelineAsset urp)
            {
                if (savedShadowDistance < 0f) savedShadowDistance = urp.shadowDistance;
                RealismLook.SetShadowDistance(shadowDistance);
            }
            var probe = FindProbe();
            if (probe != null) probe.intensity = boardSheen;
            if (Application.isPlaying) CalmTheBoard();
        }

        /// <summary>The board's own reflection probe (on the arena, not in the classroom).</summary>
        static ReflectionProbe FindProbe()
        {
            var board = FindFirstObjectByType<ArenaBoard>();
            var t = board != null ? board.transform.Find("Board Reflection Probe") : null;
            return t != null ? t.GetComponent<ReflectionProbe>() : null;
        }

        // The ceiling panels' light comes from baked Rectangle area lights (made by ClassroomAreaLights in the editor;
        // URP has no realtime area lights). A downward-facing emissive diffuser gives the board probe the rectangle shape.
        void IlluminatePanels()
        {
            var room = transform.Find("Room");
            var panels = room != null ? room.Find("LED Panels") : null;
            if (panels == null) return;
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
            }
        }

        /// <summary>
        /// The board's squares stop casting shadows on one another (pieces still shade the board).
        /// Runtime-only copies suppress direct-light specular while retaining the original smoothness, baked light
        /// and environment reflections. New squares created by <see cref="ArenaBoard.Resize"/> reuse the same copies.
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
                if (Application.isPlaying)
                {
                    var source = r.sharedMaterial;
                    if (source != null && !source.IsKeywordEnabled(NoDirectSpecular))
                    {
                        if (!boardMaterials.TryGetValue(source, out var finish))
                        {
                            finish = new Material(source) { name = source.name + " (no direct specular)", hideFlags = HideFlags.DontSave };
                            finish.SetFloat("_SpecularHighlights", 0f);
                            finish.EnableKeyword(NoDirectSpecular);
                            boardMaterials.Add(source, finish);
                        }
                        r.sharedMaterial = finish;
                    }
                }
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(SmoothnessId, boardSmoothness);
                r.SetPropertyBlock(mpb);
            }
        }

        void OnDestroy()
        {
            foreach (var material in boardMaterials.Values)
                if (material != null)
                {
                    if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
                }
            boardMaterials.Clear();
            if (savedShadowDistance >= 0f) RealismLook.SetShadowDistance(savedShadowDistance);
        }
    }
}
