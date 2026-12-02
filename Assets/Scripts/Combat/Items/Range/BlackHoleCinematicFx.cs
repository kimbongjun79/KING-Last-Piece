using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 블랙홀 at an aimed spot, standing in the air rather than painted on the board, built like the FAST Mobile Black
    /// Hole demo: a black event-horizon sphere (the asset's BH_Core: black with a bright Fresnel photon ring) at chest
    /// height, the camera-facing FAST refraction lens bending the scene around it, and the Solodream swirl tilted like an
    /// accretion disc around the core; black smoke and dark energy streaks (alpha-blended URP copies of "AC Little
    /// Enchant Mesh VFX" Dark Lvl 1's smoke and trail, in Resources/BlackHoleFx) spiral in from the pull radius like a
    /// storm cloud, with pale dust. It opens in 0.1 s, holds for its lifetime (the E skill's 3 s) and collapses into its
    /// centre over the last 0.35 s.
    /// </summary>
    public sealed class BlackHoleCinematicFx : MonoBehaviour
    {
        const float LensHeight = 1.05f, OpenTime = 0.1f, CollapseTime = 0.35f;
        /// <summary>Event horizon radius and accretion disc size, as shares of the lens radius; the disc's tilt from the
        /// camera plane [제안 - 개발 기본값]. The lens band's open centre is 0.36: the core sits inside it, the lens rims it.</summary>
        const float CoreShare = 0.3f, DiscShare = 0.82f, DiscTilt = 68f;
        const string PrefabPath = "BlackHoleFx/FastBlackHole";
        const string SwirlPath = "BlackHoleFx/SolodreamSwirl";
        static Material fastLens, fastCore, solodreamSwirl, dustMaterial, smokeMaterial, streakMaterial;
        static Mesh band, sphere;
        static bool loaded;

        Transform lens, swirl, core;
        ParticleSystem smoke, streaks, dust;
        Vector3 center;
        float radius, elapsed, emitCarry, spin, lifetime;

        /// <summary>
        /// Opens the hole at <paramref name="center"/> over <paramref name="radius"/> for <paramref name="lifetime"/> seconds;
        /// null when its materials are missing.
        /// </summary>
        public static BlackHoleCinematicFx Spawn(Vector3 center, float radius, float lifetime)
        {
            if (!loaded)
            {
                var source = Resources.Load<GameObject>(PrefabPath);
                var disk = source != null ? source.transform.Find("BH_Disks") : null;
                fastLens = disk != null ? disk.GetComponent<MeshRenderer>().sharedMaterial : null;
                var horizon = source != null ? source.transform.Find("BH_Core") : null;
                fastCore = horizon != null ? horizon.GetComponent<MeshRenderer>().sharedMaterial : null;
                sphere = horizon != null ? horizon.GetComponent<MeshFilter>().sharedMesh : null;
                solodreamSwirl = Resources.Load<Material>(SwirlPath);
                var dustShader = Resources.Load<Shader>("Shaders/DustMote");
                if (dustShader != null)
                    dustMaterial = new Material(dustShader) { name = "Suction dust", hideFlags = HideFlags.DontSave };
                smokeMaterial = Resources.Load<Material>("BlackHoleFx/BlackSmoke");
                streakMaterial = Resources.Load<Material>("BlackHoleFx/DarkStreak");
                band = MakeBand(0.36f);
                loaded = true;
            }
            if (fastLens == null || fastCore == null || sphere == null || solodreamSwirl == null || dustMaterial == null ||
                smokeMaterial == null || streakMaterial == null)
            {
                Debug.LogError("BlackHoleFx: FAST (lens, core), Solodream, DustMote or Dark Lvl 1 black material is missing.");
                return null;
            }
            var go = new GameObject("Black Hole");
            go.transform.position = center;
            var fx = go.AddComponent<BlackHoleCinematicFx>();
            fx.center = center;
            fx.radius = Mathf.Max(1f, radius);
            fx.lifetime = Mathf.Max(OpenTime + CollapseTime, lifetime);
            fx.Build();
            return fx;
        }

        /// <summary>Ends the hole early: it collapses now.</summary>
        public void Collapse()
        {
            if (this == null) return;
            elapsed = Mathf.Max(elapsed, lifetime - CollapseTime);
        }

        void Build()
        {
            lens = AddLens("Fast Mobile lens", fastLens);
            swirl = AddLens("Solodream accretion disc", solodreamSwirl);
            core = AddPart("Event horizon", sphere, fastCore);
            smoke = MakeParticles("Black smoke", smokeMaterial, ParticleSystemRenderMode.Billboard, 0f, 1f);
            streaks = MakeParticles("Dark streaks", streakMaterial, ParticleSystemRenderMode.Stretch, 0.08f, 2.2f);
            dust = MakeParticles("Inflow dust", dustMaterial, ParticleSystemRenderMode.Stretch, 0.06f, 3.5f);
            // The opening gust: a full ring of smoke and streaks already on its way in.
            Emit(40, 22, 40, 1f);
            Apply();
        }

        Transform AddLens(string name, Material material) => AddPart(name, band, material);

        Transform AddPart(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * LensHeight;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        ParticleSystem MakeParticles(string name, Material material, ParticleSystemRenderMode mode, float velocityScale, float lengthScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startSpeed = 0f;
            main.maxParticles = 500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = grad;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = mode;
            renderer.velocityScale = velocityScale;
            renderer.lengthScale = lengthScale;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        /// <summary>Smoke puffs, dark streaks and dust from the rim (<paramref name="reach"/> × radius) spiralling into the King.</summary>
        void Emit(int smokeCount, int streakCount, int dustCount, float reach)
        {
            var p = new ParticleSystem.EmitParams();
            for (int n = 0; n < smokeCount; n++)
            {
                Inflow(ref p, reach, 0.38f, 0.5f, 0.15f, 1.5f, 0.55f);
                p.startColor = new Color(0.01f, 0.01f, 0.015f, Random.Range(0.55f, 0.8f));
                p.startSize = Random.Range(0.9f, 1.7f) * Mathf.Clamp(radius / 4f, 0.8f, 2.2f);
                p.rotation = Random.Range(0f, 360f);
                smoke.Emit(p, 1);
            }
            for (int n = 0; n < streakCount; n++)
            {
                Inflow(ref p, reach, 0.22f, 0.3f, 0.2f, 1.8f, 0.9f);
                p.startColor = new Color(0.05f, 0.03f, 0.08f, Random.Range(0.7f, 0.95f));
                p.startSize = Random.Range(0.12f, 0.24f);
                p.rotation = 0f;
                streaks.Emit(p, 1);
            }
            for (int n = 0; n < dustCount; n++)
            {
                Inflow(ref p, reach, 0.24f, 0.34f, 0.08f, 0.9f, 0.8f);
                p.startColor = new Color(0.62f, 0.6f, 0.55f, Random.Range(0.4f, 0.7f));
                p.startSize = Random.Range(0.05f, 0.12f);
                p.rotation = 0f;
                dust.Emit(p, 1);
            }
        }

        /// <summary>A start on the rim at a random height and a velocity that carries it to the King in its lifetime, curling.</summary>
        void Inflow(ref ParticleSystem.EmitParams p, float reach, float minLife, float maxLife, float minY, float maxY, float curl)
        {
            float a = Random.value * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            float d = radius * reach * Random.Range(0.75f, 1.05f);
            float life = Random.Range(minLife, maxLife);
            float y = Random.Range(minY, maxY);
            Vector3 start = center + dir * d + Vector3.up * y;
            Vector3 end = center + Vector3.up * LensHeight;
            p.position = start;
            p.velocity = (end - start) * (0.92f / life) + Vector3.Cross(Vector3.up, dir) * (d * curl / life);
            p.startLifetime = life;
        }

        /// <summary>
        /// The cosmic dust inflow [제안 - 개발 기본값]: one implosion every <see cref="CosmicDustEvery"/> s, spanning
        /// <see cref="CosmicDustScale"/> of the lens radius, pale blue-violet at <see cref="CosmicDustAlpha"/> (kept faint).
        /// </summary>
        const float CosmicDustEvery = 0.6f, CosmicDustScale = 0.45f, CosmicDustAlpha = 0.12f;
        static readonly Color CosmicDustTint = new Color(0.36f, 0.34f, 0.52f);   // additive: a dim tint keeps it faint
        float nextCosmicDust;

        /// <summary>The lens's full radius: 3.2 at the plain 2-square pull, growing with a wider pull (the attack range).</summary>
        float LensRadius => Mathf.Min(radius, 3.2f * Mathf.Max(1f, radius / (2f * GameManager.TileSize)));

        void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= lifetime) { Destroy(gameObject); return; }
            // The storm keeps feeding in until the collapse begins (thinner after the opening gust).
            float hold = lifetime - CollapseTime;
            if (elapsed < hold)
            {
                emitCarry += Time.deltaTime * (elapsed < 0.3f ? 60f : 24f);
                int n = (int)emitCarry;
                emitCarry -= n;
                if (n > 0) Emit(n * 2, n * 2, n * 4, Mathf.Lerp(1f, 0.8f, Mathf.PingPong(elapsed, 1f)));
                // Faint cosmic dust drawn into the core: Gabriel Aguiar's implosion, pale and see-through, again and again.
                nextCosmicDust -= Time.deltaTime;
                if (nextCosmicDust <= 0f)
                {
                    nextCosmicDust = CosmicDustEvery;
                    ItemFx.Play("vfx_Implosion_01", lens.position, CosmicDustTint, LensRadius * CosmicDustScale, life: 0.8f,
                        gap: 0f, alpha: CosmicDustAlpha);
                }
            }
            Apply();
        }

        /// <summary>
        /// The lens faces the camera at chest height, opens to the pull radius, holds, and collapses into its centre; the
        /// black core sits in the lens's open centre and the accretion disc turns around it, tilted toward the board.
        /// </summary>
        void Apply()
        {
            float open = Mathf.Clamp01(elapsed / OpenTime);
            float k = Mathf.Clamp01((elapsed - (lifetime - CollapseTime)) / CollapseTime);
            float r = LensRadius * (1f - 0.7f * k * k) * (1f - k) * open;
            spin += Time.deltaTime * 300f;
            var cam = Camera.main;
            Vector3 toCam = cam != null ? (cam.transform.position - lens.position).normalized : Vector3.up;
            Quaternion face = Quaternion.FromToRotation(Vector3.up, toCam);
            lens.rotation = face * Quaternion.Euler(0f, spin * 0.6f, 0f);
            lens.localScale = Vector3.one * r;
            // The accretion disc: the swirl laid back from the camera plane, so it rings the core as an ellipse.
            Vector3 right = cam != null ? cam.transform.right : Vector3.right;
            swirl.rotation = Quaternion.AngleAxis(-DiscTilt, right) * face * Quaternion.Euler(0f, -spin, 0f);
            swirl.localScale = Vector3.one * (r * DiscShare);
            // The asset's sphere is 1 across: scale is the diameter.
            core.localScale = Vector3.one * (2f * r * CoreShare);
        }

        /// <summary>A flat band with an open centre (<paramref name="inner"/> of the outer radius); UVs span the full texture.</summary>
        static Mesh MakeBand(float inner)
        {
            const int segments = 64;
            var vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                float x = Mathf.Sin(a), z = Mathf.Cos(a);
                vertices[i * 2] = new Vector3(x * inner, 0f, z * inner);
                vertices[i * 2 + 1] = new Vector3(x, 0f, z);
                uv[i * 2] = new Vector2(0.5f + x * inner * 0.5f, 0.5f + z * inner * 0.5f);
                uv[i * 2 + 1] = new Vector2(0.5f + x * 0.5f, 0.5f + z * 0.5f);
                if (i == segments) continue;
                int n = i * 6, v = i * 2;
                triangles[n] = v; triangles[n + 1] = v + 1; triangles[n + 2] = v + 2;
                triangles[n + 3] = v + 1; triangles[n + 4] = v + 3; triangles[n + 5] = v + 2;
            }
            var mesh = new Mesh { name = "Suction band", hideFlags = HideFlags.DontSave };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
