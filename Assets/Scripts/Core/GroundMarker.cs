using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 ground markers, drawn analytically on one flat quad by the GroundMarker shader (Resources/Shaders) in place of
    /// the plain single-colour discs. Every marker's rim sits exactly on the radius it is given (the real area).
    /// <list type="bullet">
    /// <item>Aim (<see cref="ShowAim"/>): crisp rim over a dark underlay, a turning rune band (procedural glyphs plus the
    /// Hovl "Magic circle 2" artwork when asked), ripples running out or in, a fill rising from a clear centre.</item>
    /// <item>Burst (<see cref="Burst"/>): a pooled one-shot expanding shock ring with a soft trailing gradient, debris
    /// streaks, an optional scorch, and the true radius outlined as the wave reaches it.</item>
    /// <item>Shadow (<see cref="ShowShadow"/>): a soft dark pool with a lit rim, optionally two sweeping arms.</item>
    /// </list>
    /// One shared material; each marker's values go through its own property block (no per-frame allocation).
    /// Persistent markers (aim, shadow) are owned by their caller, which destroys them; bursts park themselves.
    /// </summary>
    public sealed class GroundMarker : MonoBehaviour
    {
        const float Height = 0.042f;
        const int PoolCap = 24;
        /// <summary>[제안 - 개발 기본값] Seconds a burst's outline (and scorch) stays after its wave, without and with scorch.</summary>
        const float Tail = 0.25f, ScorchTail = 0.5f;
        /// <summary>[제안 - 개발 기본값] Slight HDR lift of a burst's tint: kept low so the ring never blooms out to white.</summary>
        const float BurstGlow = 1.1f;
        /// <summary>[제안 - 개발 기본값] What a white (or near-white) burst is drawn in: a slightly warm off-white.</summary>
        static readonly Color WarmWhite = new Color(0.92f, 0.86f, 0.76f);

        static readonly int ColorId = Shader.PropertyToID("_Color"), RadiusId = Shader.PropertyToID("_Radius");
        static readonly int ExtentId = Shader.PropertyToID("_Extent"), ModeId = Shader.PropertyToID("_Mode");
        static readonly int PhaseId = Shader.PropertyToID("_Phase"), ProgressId = Shader.PropertyToID("_Progress");
        static readonly int LingerId = Shader.PropertyToID("_Linger"), SeedId = Shader.PropertyToID("_Seed");
        static readonly int RuneId = Shader.PropertyToID("_Rune"), FlowId = Shader.PropertyToID("_Flow");
        static readonly int ScorchId = Shader.PropertyToID("_Scorch"), SpinId = Shader.PropertyToID("_Spin");
        static readonly int RuneTexId = Shader.PropertyToID("_RuneTex"), MainTexId = Shader.PropertyToID("_MainTex");

        static Material material;
        static Mesh quad;
        static bool unavailable;

        MeshRenderer view;
        MaterialPropertyBlock block;
        float phase;
        // A burst's clock (persistent markers leave it off).
        bool burst;
        float age, wave, life;

        /// <summary>A hidden persistent marker named <paramref name="name"/>, or null when the shader isn't there.</summary>
        public static GroundMarker Create(string name)
        {
            if (!Ready()) return null;
            var m = Build(name);
            m.gameObject.SetActive(false);
            return m;
        }

        /// <summary>
        /// A shock ring expanding to <paramref name="radius"/> over <paramref name="duration"/> s (the wave's timing; its
        /// outline lingers a moment after). <paramref name="scorch"/> leaves a charred patch with debris under it. False
        /// when the shader isn't there (the caller keeps its old effect).
        /// </summary>
        public static bool Burst(Vector3 center, float radius, Color color, float duration, bool scorch = false)
        {
            if (radius <= 0.01f || !Ready()) return false;
            var m = EffectPool<GroundMarker>.Take();
            if (m == null) m = Build("Ground Burst");
            else m.gameObject.SetActive(true);
            m.burst = true;
            m.age = 0f;
            m.wave = Mathf.Max(0.05f, duration);
            m.life = m.wave + (scorch ? ScorchTail : Tail);
            m.Place(center, radius);
            var b = m.block;
            b.SetFloat(ModeId, 1f);
            if (color.r > 0.9f && color.g > 0.9f && color.b > 0.9f) color = WarmWhite;
            b.SetColor(ColorId, new Color(color.r * BurstGlow, color.g * BurstGlow, color.b * BurstGlow, 1f));
            b.SetFloat(SeedId, Random.value * 97f);
            b.SetFloat(ScorchId, scorch ? 1f : 0f);
            b.SetFloat(RuneId, 0f);
            b.SetFloat(SpinId, 0f);
            m.Tick();
            return true;
        }

        /// <summary>
        /// Shows the aim marker at <paramref name="center"/> with its rim at <paramref name="radius"/> (call every frame
        /// while aiming). <paramref name="rune"/> 0–1 blends in the magic-circle artwork; <paramref name="flow"/> +1 runs
        /// the ripples outward, −1 draws them in.
        /// </summary>
        public void ShowAim(Vector3 center, float radius, Color color, float rune, float flow)
        {
            Place(center, radius);
            phase += Time.unscaledDeltaTime;
            block.SetFloat(ModeId, 0f);
            block.SetColor(ColorId, color);
            block.SetFloat(PhaseId, phase);
            block.SetFloat(RuneId, Mathf.Clamp01(rune));
            block.SetFloat(FlowId, flow);
            view.SetPropertyBlock(block);
        }

        /// <summary>
        /// Shows a soft shadow of <paramref name="radius"/> (call every frame): <paramref name="darkness"/> 0–1, its rim lit
        /// in <paramref name="rim"/>; <paramref name="spin"/> 0–1 adds two sweeping arms.
        /// </summary>
        public void ShowShadow(Vector3 center, float radius, Color rim, float darkness, float spin)
        {
            Place(center, radius);
            phase += Time.unscaledDeltaTime;
            block.SetFloat(ModeId, 2f);
            block.SetColor(ColorId, new Color(rim.r, rim.g, rim.b, Mathf.Clamp01(darkness)));
            block.SetFloat(PhaseId, phase);
            block.SetFloat(SpinId, Mathf.Clamp01(spin));
            view.SetPropertyBlock(block);
        }

        public void Hide() => gameObject.SetActive(false);

        void Place(Vector3 center, float radius)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            radius = Mathf.Max(0.01f, radius);
            // Room around the rim for its glow and anti-aliasing.
            float extent = radius * 1.06f + 0.3f;
            transform.SetPositionAndRotation(new Vector3(center.x, Height, center.z), Quaternion.identity);
            transform.localScale = new Vector3(extent, 1f, extent);
            block.SetFloat(RadiusId, radius);
            block.SetFloat(ExtentId, extent);
        }

        void Update()
        {
            if (!burst) return;
            age += Time.deltaTime;
            Tick();
            if (age >= life && !EffectPool<GroundMarker>.Park(this, PoolCap)) Destroy(gameObject);
        }

        void Tick()
        {
            block.SetFloat(ProgressId, Mathf.Clamp01(age / wave));
            // The outline and scorch start cooling off late in the wave and are gone at the end of the tail.
            float from = wave * 0.6f;
            block.SetFloat(LingerId, Mathf.Clamp01((age - from) / Mathf.Max(0.01f, life - from)));
            view.SetPropertyBlock(block);
        }

        static GroundMarker Build(string name)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var m = go.AddComponent<GroundMarker>();
            m.view = go.AddComponent<MeshRenderer>();
            m.view.sharedMaterial = material;
            m.view.shadowCastingMode = ShadowCastingMode.Off;
            m.view.receiveShadows = false;
            m.view.lightProbeUsage = LightProbeUsage.Off;
            m.view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            m.block = new MaterialPropertyBlock();
            return m;
        }

        static bool Ready()
        {
            if (material != null) return true;
            if (unavailable) return false;
            var shader = Resources.Load<Shader>("Shaders/GroundMarker");
            if (shader == null || !shader.isSupported)
            {
                unavailable = true;
                return false;
            }
            material = new Material(shader) { name = "Ground Marker", hideFlags = HideFlags.HideAndDontSave };
            var rune = RuneTexture();
            if (rune != null) material.SetTexture(RuneTexId, rune);
            if (quad == null)
            {
                // Unit square on the board (uv −1…1); the shader scales uv by the marker's extent into metres.
                quad = new Mesh { name = "Ground Marker", hideFlags = HideFlags.HideAndDontSave };
                quad.vertices = new[] { new Vector3(-1f, 0f, -1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, -1f) };
                quad.uv = new[] { new Vector2(-1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f) };
                quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quad.RecalculateBounds();
            }
            return true;
        }

        /// <summary>The Hovl "Magic circle 2" artwork, taken from the copy of its prefab in Resources/ItemFx (null without it).</summary>
        static Texture RuneTexture()
        {
            var prefab = Resources.Load<GameObject>("ItemFx/Prefabs/Magic circle 2");
            if (prefab == null) return null;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null || !m.HasProperty(MainTexId)) continue;
                var t = m.GetTexture(MainTexId);
                if (t != null && t.name == "MagicCircle2") return t;
            }
            return null;
        }
    }
}
