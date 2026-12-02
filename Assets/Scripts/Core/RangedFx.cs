using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Materials for the ranged special items' effects, built from Tazo FX images: unlit additive copies of the Dark
    /// aura's URP particle material (black in the image adds nothing, so the pack's black-backed flares work as they are).
    /// </summary>
    public static class RangedFx
    {
        static Material flash, streak, white;

        static Material Template()
        {
            var lib = FxLibrary.Instance;
            return lib != null && lib.eliteAuraBlack != null && lib.eliteAuraBlack.Length > 0 ? lib.eliteAuraBlack[0] : null;
        }

        static Texture2D Tex(int i)
        {
            var lib = FxLibrary.Instance;
            return lib != null && lib.rangedTextures != null && i < lib.rangedTextures.Length ? lib.rangedTextures[i] : null;
        }

        /// <summary>An additive particle material (the elite aura's URP particle shader) showing <paramref name="tex"/>.</summary>
        internal static Material AdditiveMaterial(string name, Texture2D tex) => Additive(name, tex);

        static Material Additive(string name, Texture2D tex)
        {
            var template = Template();
            if (template == null) return MaterialLib.Emissive(Color.white, 3f);
            var m = new Material(template) { name = name };
            m.SetTexture("_BaseMap", tex != null ? tex : Texture2D.whiteTexture);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Blend", 2f);   // additive
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            return m;
        }

        /// <summary>A star flare (Center_x_shock), additive.</summary>
        public static Material Flash => flash ??= Additive("Ranged Flash", Tex(0));
        /// <summary>A soft horizontal energy streak (Energy_Line_03), additive.</summary>
        public static Material Streak => streak ??= Additive("Ranged Streak", Tex(1));

        /// <summary>Plain white, alpha-blended and unlit (pure white on the board whatever the light).</summary>
        public static Material White
        {
            get
            {
                if (white != null) return white;
                var template = Template();
                if (template == null) return white = MaterialLib.Emissive(Color.white, 2f);
                white = new Material(template) { name = "Ranged White" };
                white.SetTexture("_BaseMap", Texture2D.whiteTexture);
                white.SetColor("_BaseColor", Color.white);
                return white;
            }
        }

        static Texture2D ringTex, glowTex;
        /// <summary>Where <see cref="RingTexture"/>'s bright band sits, as a share of the quad's half-size.</summary>
        public const float RingBand = 0.8f;

        /// <summary>
        /// A soft shock ring (white, alpha only): a thin bright band at <see cref="RingBand"/> inside a wide faint halo,
        /// with a faint fill toward the centre and nothing at the edge.
        /// </summary>
        public static Texture2D RingTexture => ringTex ??= Radial("Soft Ring", 128, d =>
        {
            float band = Mathf.Exp(-Sq((d - RingBand) / 0.03f));
            float halo = 0.35f * Mathf.Exp(-Sq((d - RingBand + 0.04f) / 0.11f));
            float fill = 0.07f * Mathf.SmoothStep(0.15f, RingBand, d);
            return (band + halo + fill) * (1f - Mathf.SmoothStep(0.9f, 1f, d));
        });

        /// <summary>A soft round glow (white, alpha only): full at the centre, falling off smoothly to nothing at the edge.</summary>
        public static Texture2D GlowTexture => glowTex ??= Radial("Soft Glow", 64, d =>
        {
            float k = Mathf.Clamp01(1f - d);
            return k * k * (0.55f + 0.45f * k);
        });

        static float Sq(float x) => x * x;

        static Texture2D Radial(string name, int size, System.Func<float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                    byte a = (byte)(Mathf.Clamp01(alpha(Mathf.Sqrt(dx * dx + dy * dy))) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Mesh quad;
        /// <summary>A unit quad facing -Z with white vertex colours (the particle shader multiplies by them).</summary>
        public static Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "Ranged Quad" };
                quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
                quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                quad.RecalculateNormals();
                quad.RecalculateBounds();
                return quad;
            }
        }

        /// <summary>A flare that pops and fades at <paramref name="pos"/>, facing the camera.</summary>
        public static void Burst(Vector3 pos, float size, Color color, float life = 0.22f)
        {
            var go = new GameObject("Flare");
            go.transform.position = pos;
            var f = go.AddComponent<FlareFx>();
            f.size = size;
            f.color = color;
            f.life = life;
        }
    }

    /// <summary>A camera-facing flare that pops up to size and fades.</summary>
    public class FlareFx : MonoBehaviour
    {
        public float size = 1f, life = 0.22f;
        public Color color = Color.white;
        Material mat;
        float t;

        void Start()
        {
            gameObject.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
            var r = gameObject.AddComponent<MeshRenderer>();
            mat = new Material(RangedFx.Flash);
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            transform.Rotate(0f, 0f, Random.value * 360f, Space.Self);
            LateUpdate();
        }

        void LateUpdate()
        {
            if (mat == null) return;
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / life);
            var cam = Camera.main;
            if (cam != null)
            {
                float roll = transform.localEulerAngles.z;
                transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up) * Quaternion.Euler(0f, 0f, roll);
            }
            transform.localScale = Vector3.one * size * Mathf.Lerp(0.4f, 1f, PoseTrack.Curve(Ease.Out, Mathf.Clamp01(p * 3f)));
            mat.SetColor("_BaseColor", new Color(color.r, color.g, color.b, 1f - p));
            if (p >= 1f) Destroy(gameObject);
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }

    /// <summary>
    /// The boss counter's ranged wave: a NamuFX ink slash flying at the dodged boss (fresh ink slashes keep riding along
    /// with it, its sparks in the counter's blue), leaving ink marks behind every <see cref="InkMarkEvery"/> seconds and
    /// cutting every piece on its way. Without the NamuFX pack it falls back to a white crescent with a glowing streak.
    /// (<see cref="BuildCrescent"/> is shared with the 무쌍 sword waves.)
    /// </summary>
    public class SwordWaveFx : MonoBehaviour
    {
        const float Speed = 13f, HalfWidth = 1.3f, SlashEvery = 0.11f, SlashScale = 1.5f;
        const float InkMarkEvery = 0.07f, InkMarkScale = 1.1f;
        static Mesh crescent;

        PlayerController owner;
        EnemyBase counterTarget;
        Vector3 dir;
        float reach, size = 1f, travelled, sparkTimer, slashTimer = SlashEvery, inkMarkTimer;
        bool namu;
        Material coreMat, glowMat;
        readonly HashSet<EnemyBase> struck = new HashSet<EnemyBase>();

        /// <summary>A single homing sword wave for a boss counter; only the dodged boss ends it.</summary>
        public static void SpawnBossCounter(PlayerController owner, EnemyBase target, Vector3 from)
        {
            if (owner == null || target == null || target.IsDead) return;
            Vector3 dir = target.FlatPos - from;
            if (dir.sqrMagnitude < 0.01f) return;
            var go = new GameObject("Boss Counter Wave");
            go.transform.position = new Vector3(from.x, 0.9f, from.z);
            dir.y = 0f;
            go.transform.rotation = Quaternion.LookRotation(dir.normalized);
            var w = go.AddComponent<SwordWaveFx>();
            w.owner = owner;
            w.dir = dir.normalized;
            w.reach = GameManager.BoardHalf * 2.7f;
            w.size = 1.25f;
            w.counterTarget = target;
            w.Build();
        }

        void Build()
        {
            namu = Slash();
            if (namu) return;
            crescent ??= BuildCrescent(24);
            coreMat = new Material(RangedFx.White);
            glowMat = new Material(RangedFx.Streak);
            Layer("Core", coreMat, new Vector3(1f, 1f, 1f), 0.02f);
            Layer("Glow", glowMat, new Vector3(1.25f, 1f, 1.6f), 0f);
            transform.localScale = Vector3.one * HalfWidth * size;
        }

        /// <summary>
        /// NamuFX ink slashes riding along with the wave: the slash and its mirror image laid over each other, so the
        /// lopsided arc reads as a symmetric crescent (the ink keeps its own colours).
        /// </summary>
        bool Slash()
        {
            bool ok = Vfx.SlashFollowing(SlashFxKind.Ink, transform.position, transform.rotation, SlashScale * size, null, transform);
            if (ok) Vfx.SlashFollowing(SlashFxKind.Ink, transform.position, transform.rotation, SlashScale * size, null, transform, true);
            return ok;
        }

        void Layer(string name, Material m, Vector3 scale, float lift)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            t.localScale = scale;
            t.localPosition = Vector3.up * lift;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = crescent;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void Update()
        {
            if (owner == null || counterTarget == null || counterTarget.IsDead || !counterTarget.Targetable) { Destroy(gameObject); return; }
            Vector3 toward = counterTarget.FlatPos - new Vector3(transform.position.x, 0f, transform.position.z);
            if (toward.sqrMagnitude > 0.01f)
            {
                dir = toward.normalized;
                transform.rotation = Quaternion.LookRotation(dir);
            }
            float step = Speed * Time.deltaTime;
            travelled += step;
            transform.position += dir * step;
            float p = Mathf.Clamp01(travelled / reach);
            // Grows a little as it flies; fades over the last third.
            transform.localScale = Vector3.one * HalfWidth * size * Mathf.Lerp(0.8f, 1.2f, p);
            float a = p < 0.66f ? 1f : 1f - (p - 0.66f) / 0.34f;
            if (namu)
            {
                slashTimer -= Time.deltaTime;
                if (slashTimer <= 0f && p < 0.7f) { slashTimer = SlashEvery; Slash(); }
                // Ink marks left hanging along the path (not riding along), tilted and flipped at random.
                inkMarkTimer -= Time.deltaTime;
                if (inkMarkTimer <= 0f)
                {
                    inkMarkTimer = InkMarkEvery;
                    var roll = Quaternion.Euler(0f, 0f, Random.Range(-35f, 35f));
                    Vfx.Slash(SlashFxKind.Ink, transform.position, transform.rotation * roll, InkMarkScale * size, null,
                        mirror: Random.value < 0.5f);
                }
            }
            else
            {
                coreMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.9f * a));
                glowMat.SetColor("_BaseColor", new Color(1f, 0.9f, 0.65f, a));
            }

            sparkTimer -= Time.deltaTime;
            if (sparkTimer <= 0f)
            {
                sparkTimer = 0.035f;
                Vector3 side = Vector3.Cross(Vector3.up, dir) * Random.Range(-HalfWidth, HalfWidth) * size;
                Effects.Sparks(transform.position + side, Vfx.Counter, 1, 4f);
            }

            Vector3 flat = new Vector3(transform.position.x, 0f, transform.position.z);
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            // The counter wave cuts through every piece on its way to the dodged one.
            float cutWidth = Balance.D.counter.rangedHalfWidth;
            foreach (var e in GameManager.Instance.Enemies.ToArray())
            {
                if (e == null || e == counterTarget || e.IsDead || !e.Targetable || struck.Contains(e)) continue;
                if (!Crosses(e, flat, right, cutWidth)) continue;
                struck.Add(e);
                owner.BossCounterStrike(e, transform.position, false);
            }
            if ((counterTarget.FlatPos - flat).magnitude <= counterTarget.Radius + 0.6f)
            {
                owner.BossCounterStrike(counterTarget, transform.position);
                Destroy(gameObject);
                return;
            }
            if (travelled >= reach) Destroy(gameObject);
        }

        bool Crosses(EnemyBase e, Vector3 flat, Vector3 right, float width)
        {
            Vector3 to = e.FlatPos - flat;
            float ahead = Vector3.Dot(to, dir);
            if (ahead < -0.6f - e.Radius || ahead > 0.6f + e.Radius) return false;
            return Mathf.Abs(Vector3.Dot(to, right)) <= width + e.Radius;
        }

        void OnDestroy()
        {
            if (coreMat != null) Destroy(coreMat);
            if (glowMat != null) Destroy(glowMat);
        }

        /// <summary>
        /// A flat crescent facing up, bulging forward (+Z): radius 1 at the middle, thick there and tapering to points at
        /// both horns. U runs along the arc (the streak texture lies along it), V across.
        /// </summary>
        internal static Mesh BuildCrescent(int segments)
        {
            const float Arc = 140f, Thick = 0.32f;
            var verts = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[verts.Length];
            var colors = new Color[verts.Length];
            var tris = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float k = i / (float)segments;
                float a = Mathf.Deg2Rad * (-Arc * 0.5f + Arc * k);
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a) - 0.7f);   // centred near the blade
                var n = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                float th = Thick * Mathf.Sin(k * Mathf.PI);
                verts[i * 2] = d;
                verts[i * 2 + 1] = d - n * th;
                uv[i * 2] = new Vector2(k, 1f);
                uv[i * 2 + 1] = new Vector2(k, 0f);
                colors[i * 2] = colors[i * 2 + 1] = Color.white;
            }
            for (int i = 0; i < segments; i++)
            {
                int o = i * 2;
                // Seen from above (clockwise = front).
                tris[i * 6 + 0] = o; tris[i * 6 + 1] = o + 2; tris[i * 6 + 2] = o + 1;
                tris[i * 6 + 3] = o + 2; tris[i * 6 + 4] = o + 3; tris[i * 6 + 5] = o + 1;
            }
            var m = new Mesh { name = "Sword Wave", vertices = verts, uv = uv, colors = colors, triangles = tris };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
