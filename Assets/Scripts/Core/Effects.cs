using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Free list of finished effect objects of one kind. A parked object is inactive, unparented and has no
    /// <see cref="FollowTarget"/>; whoever takes it back puts every field its effect reads back to the value a freshly
    /// built one starts with (see each effect's spawn code). Parked objects live in the scene and die with it: dead
    /// entries are skipped. Past <c>cap</c> parked objects, finished effects are destroyed as before.
    /// </summary>
    internal static class EffectPool<T> where T : Component
    {
        static readonly Stack<T> free = new Stack<T>();

        /// <summary>A parked (inactive) object, or null when none is left.</summary>
        public static T Take()
        {
            while (free.Count > 0)
            {
                var c = free.Pop();
                if (c != null) return c;
            }
            return null;
        }

        /// <summary>Parks a finished effect; false when the pool is full (the caller destroys it as before).</summary>
        public static bool Park(T c, int cap)
        {
            if (free.Count >= cap) return false;
            var go = c.gameObject;
            Vfx.Untrack(go);
            go.SetActive(false);
            var t = c.transform;
            if (t.parent != null) t.SetParent(null, false);
            free.Push(c);
            return true;
        }
    }
}

namespace KingLastPiece
{
    /// <summary>Cheap primitive-based VFX: hit sparks and ground shockwaves.</summary>
    public static class Effects
    {
        public static void Sparks(Vector3 pos, Color color, int count = 10, float speed = 5f)
        {
            // 무쌍: textured Tazo streaks instead of flying cubes (normal mode keeps its cubes).
            if (ItemVfx.Enabled)
            {
                ItemParticleFx.Sparks(pos, color, RangeFx.Count(count), speed);
                return;
            }
            var mat = MaterialLib.Emissive(color, 4f);
            for (int i = 0; i < count; i++)
            {
                // Same Random draws, in the same order, as the PieceFactory.Part call this replaces.
                var scale = Vector3.one * Random.Range(0.06f, 0.13f);
                var euler = Random.rotation.eulerAngles;
                var p = SparkParticle.Spawn(pos, scale, mat, euler);
                Vfx.Track(p.gameObject);
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) + 0.3f;
                p.velocity = dir.normalized * speed * Random.Range(0.5f, 1.2f);
                p.life = p.maxLife = Random.Range(0.25f, 0.5f);
            }
        }

        public static void Shockwave(Vector3 center, float radius, Color color, float duration = 0.4f)
        {
            // 무쌍: a textured shock ring (crisp front, soft trailing gradient, debris) instead of the flat emissive disc.
            if (ItemVfx.Enabled && GroundMarker.Burst(center, radius, color, duration)) return;
            center.y = 0.03f;
            var mat = MaterialLib.Emissive(color, 2.5f);
            var scale = new Vector3(0.1f, 0.01f, 0.1f);
            var s = EffectPool<ShockwaveFx>.Take();
            if (s == null) s = PieceFactory.FxPart(PrimitiveType.Cylinder, null, center, scale, mat).gameObject.AddComponent<ShockwaveFx>();
            else
            {
                Reuse(s.transform, null, center, scale, mat, default);
                s.ResetClock();
            }
            s.radius = radius;
            s.duration = duration;
        }

        /// <summary>
        /// Puts a parked primitive (built by <see cref="PieceFactory.Part"/>) back exactly as Part builds a new one, then
        /// wakes it. Part's other settings (mesh, renderer defaults, layer, name) are never changed by the effects.
        /// </summary>
        internal static void Reuse(Transform t, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler)
        {
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(euler);
            t.localScale = scale;
            t.GetComponent<Renderer>().sharedMaterial = mat;
            t.gameObject.SetActive(true);
        }

        /// <summary>
        /// Dark ripple: translucent black rings that spread out across the board and fade (a piece being set down).
        /// <paramref name="rings"/> waves follow each other a moment apart.
        /// </summary>
        public static void DarkWave(Vector3 center, float radius, float duration = 0.6f, int rings = 2) =>
            Wave(center, radius, Onyx, duration, rings);

        /// <summary>The dark ripple's colour (drawn translucent, see <see cref="WaveAlpha"/>); the pieces' landing rings share it.</summary>
        public static readonly Color Onyx = new Color(0.02f, 0.02f, 0.03f);
        public const float WaveAlpha = 0.75f;

        /// <summary>The same ripple as <see cref="DarkWave"/> in another colour (white for the King set down on his square).</summary>
        public static void Wave(Vector3 center, float radius, Color color, float duration = 0.6f, int rings = 2)
        {
            for (int i = 0; i < rings; i++)
                DarkWaveFx.Spawn(new Vector3(center.x, 0.035f, center.z), radius * (1f - 0.25f * i), duration, i * 0.12f,
                    i == 0 ? 0.22f : 0.12f, color);
        }
    }

    public class SparkParticle : MonoBehaviour
    {
        const int PoolCap = 256;
        public Vector3 velocity;
        public float life, maxLife;
        Vector3 startScale;

        /// <summary>
        /// A spark cube placed as <see cref="PieceFactory.Part"/> places a new one. The caller sets velocity and life; a
        /// reused spark's <see cref="FollowTarget"/> was removed when it was parked.
        /// </summary>
        internal static SparkParticle Spawn(Vector3 pos, Vector3 scale, Material mat, Vector3 euler)
        {
            var p = EffectPool<SparkParticle>.Take();
            if (p == null) p = PieceFactory.FxPart(PrimitiveType.Cube, null, pos, scale, mat, euler).gameObject.AddComponent<SparkParticle>();
            else Effects.Reuse(p.transform, null, pos, scale, mat, euler);
            p.startScale = scale;   // what Start reads on a new spark
            return p;
        }

        void Start() => startScale = transform.localScale;

        void Update()
        {
            float dt = Time.deltaTime;
            velocity.y -= 16f * dt;
            transform.position += velocity * dt;
            if (transform.position.y < 0.05f)
            {
                transform.position = new Vector3(transform.position.x, 0.05f, transform.position.z);
                velocity *= 0.5f;
                velocity.y = Mathf.Abs(velocity.y) * 0.3f;
            }
            life -= dt;
            transform.localScale = startScale * Mathf.Clamp01(life / maxLife);
            if (life <= 0f && !EffectPool<SparkParticle>.Park(this, PoolCap)) Destroy(gameObject);
        }
    }

    public class ShockwaveFx : MonoBehaviour
    {
        const int PoolCap = 32;
        public float radius = 2f, duration = 0.4f;
        float t;

        /// <summary>Back to a new ring's clock (radius and duration are set by the spawner).</summary>
        internal void ResetClock() => t = 0f;

        void Update()
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);
            float r = Mathf.Lerp(0.2f, radius * 2f, 1f - (1f - p) * (1f - p));
            transform.localScale = new Vector3(r, 0.01f, r);
            // Sink below the board to "fade" (materials are opaque).
            var pos = transform.position;
            pos.y = p < 0.5f ? 0.03f : Mathf.Lerp(0.03f, -0.1f, (p - 0.5f) * 2f);
            transform.position = pos;
            if (p >= 1f && !EffectPool<ShockwaveFx>.Park(this, PoolCap)) Destroy(gameObject);
        }
    }

    /// <summary>An expanding, fading, smooth ring of translucent onyx (see <see cref="Effects.DarkWave"/>).</summary>
    public class DarkWaveFx : MonoBehaviour
    {
        public float radius = 1.5f, duration = 0.6f, delay, thickness = 0.2f;
        public Color color = new Color(0.02f, 0.02f, 0.03f);
        const int Segments = 72, PoolCap = 32;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        float t;
        Mesh mesh;
        Vector3[] verts;
        MeshRenderer mr;
        Material mat, matSource;

        /// <summary>One ring at <paramref name="pos"/>; a parked ring keeps its mesh and, for the same colour, its material.</summary>
        internal static void Spawn(Vector3 pos, float radius, float duration, float delay, float thickness, Color color)
        {
            var w = EffectPool<DarkWaveFx>.Take();
            bool reused = w != null;
            if (!reused)
            {
                var go = new GameObject("DarkWave");
                go.transform.position = pos;
                w = go.AddComponent<DarkWaveFx>();
                w.Build();
            }
            else
            {
                w.transform.SetPositionAndRotation(pos, Quaternion.identity);
                w.transform.localScale = Vector3.one;
                w.t = 0f;
            }
            w.radius = radius;
            w.duration = duration;
            w.delay = delay;
            w.thickness = thickness;
            w.color = color;
            w.Paint();
            if (reused) w.gameObject.SetActive(true);
        }

        void Build()
        {
            // A flat annulus mesh rebuilt each frame (inner/outer radius), so the ring stays perfectly round.
            verts = new Vector3[Segments * 2];
            var tris = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int a = i * 2, b = ((i + 1) % Segments) * 2;
                tris[i * 6 + 0] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = b; tris[i * 6 + 5] = b + 1;
            }
            mesh = new Mesh { name = "DarkWave" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = gameObject.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Own material instance so the alpha can fade without touching the shared cache. A reused ring of the same
        /// colour copies every property back from the same source a new instance is made from; hidden until its first
        /// Update past the delay rebuilds the mesh.
        /// </summary>
        void Paint()
        {
            var src = MaterialLib.Transparent(new Color(color.r, color.g, color.b, Effects.WaveAlpha));
            if (mat == null || matSource != src)
            {
                if (mat != null) Destroy(mat);
                mat = new Material(src);
                matSource = src;
                mr.sharedMaterial = mat;
            }
            else mat.CopyPropertiesFromMaterial(src);
            mr.enabled = false;
        }

        // Kept (empty) so a new ring still joins the update loop through Start, as it did when Start built it.
        void Start() { }

        void Update()
        {
            t += Time.deltaTime;
            if (t < delay) return;
            float p = Mathf.Clamp01((t - delay) / duration);
            float ease = 1f - (1f - p) * (1f - p) * (1f - p);
            float outer = Mathf.Lerp(0.25f, radius, ease);
            float inner = Mathf.Max(0f, outer - thickness * Mathf.Lerp(1f, 0.35f, p));
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts[i * 2] = d * inner;
                verts[i * 2 + 1] = d * outer;
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mr.enabled = true;
            var c = mat.GetColor(BaseColorId);
            c.a = Effects.WaveAlpha * (1f - p * p);
            mat.SetColor(BaseColorId, c);
            if (p >= 1f && !EffectPool<DarkWaveFx>.Park(this, PoolCap)) Destroy(gameObject);
        }

        // The ring's own mesh and material go with it (also when a parked ring dies with its scene).
        void OnDestroy()
        {
            if (mat != null) Destroy(mat);
            if (mesh != null) Destroy(mesh);
        }
    }
}

namespace KingLastPiece
{
    /// <summary>
    /// Ground range marker: a clean, tapered arc laid along the attack's sweep so the real reach reads on the board.
    /// Two translucent lanes — an ivory outer edge and an onyx inner edge — grow from <see cref="from"/> to
    /// <see cref="to"/> (degrees relative to forward, + = right), then shrink away.
    /// </summary>
    public class SlashFx : MonoBehaviour
    {
        public Vector3 center, forward;
        public float radius, from, to, sweepTime, life = 0.3f;
        public Color color;
        const int Segments = 18;
        const float Alpha = 0.55f;
        /// <summary>Radius up to which the band keeps its authored width (about a normal heavy's reach).</summary>
        const float ThickRadius = 2.6f;
        float t;
        int segments, spawned;
        Material ivoryMat, onyxMat;

        public static void Spawn(Vector3 center, Vector3 forward, float radius, float from, float to, float sweepTime, Color color)
        {
            var fx = new GameObject("SlashFx").AddComponent<SlashFx>();
            fx.center = new Vector3(center.x, 0f, center.z);
            fx.forward = new Vector3(forward.x, 0f, forward.z).normalized;
            fx.radius = radius;
            fx.from = from;
            fx.to = to;
            fx.sweepTime = Mathf.Max(0.01f, sweepTime);
            fx.color = color;
        }

        void Start()
        {
            ivoryMat = MaterialLib.Transparent(new Color(0.97f, 0.96f, 0.93f, Alpha), new Color(0.35f, 0.35f, 0.33f));
            onyxMat = MaterialLib.Transparent(new Color(0.03f, 0.03f, 0.04f, Alpha * 0.9f));
            // Full rings get more segments so the circle stays smooth.
            segments = Mathf.Max(Segments, Mathf.CeilToInt(Mathf.Abs(to - from) / 10f));
        }

        void Update()
        {
            t += Time.deltaTime;
            int target = Mathf.Min(segments, Mathf.CeilToInt(t / sweepTime * segments));
            float step = (to - from) / segments;
            bool ring = Mathf.Abs(to - from) >= 359f;
            for (; spawned < target; spawned++)
            {
                float a = from + step * (spawned + 0.5f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * forward;
                // Thicker in the middle of the arc, tapered at both ends (a full ring stays even); a grown reach widens the
                // band with it (up to ×3) so a big arc doesn't read as a hairline far from the King.
                float k = ring ? 0.8f : Mathf.Sin((spawned + 0.5f) / segments * Mathf.PI);
                float w = (0.08f + 0.14f * k) * Mathf.Clamp(radius / ThickRadius, 1f, 3f);
                var rot = (Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 90f, 0f)).eulerAngles;
                for (int lane = 0; lane < 2; lane++)
                {
                    // Outer lane ivory, inner lane onyx; each lane's chord matches its own radius so they stay seamless.
                    float r = radius + (lane == 0 ? 0.5f : -0.5f) * w;
                    float chord = Mathf.Abs(step) * Mathf.Deg2Rad * r;
                    FadeSink.Spawn(transform, center + dir * r + Vector3.up * 0.04f, new Vector3(w, 0.01f, chord),
                        lane == 0 ? ivoryMat : onyxMat, rot, life);
                }
            }
            if (spawned >= segments && transform.childCount == 0) Destroy(gameObject);
        }
    }

    /// <summary>Shrinks a piece of opaque VFX to nothing, then destroys it (or parks it, when it came from <see cref="Spawn"/>).</summary>
    public class FadeSink : MonoBehaviour
    {
        const int PoolCap = 192;
        public float life = 0.3f;
        float t;
        Vector3 start;
        bool pooled;

        /// <summary>A pooled cube placed as <see cref="PieceFactory.Part"/> places a new one, shrinking away over <paramref name="life"/>.</summary>
        internal static void Spawn(Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler, float life)
        {
            var s = EffectPool<FadeSink>.Take();
            if (s == null)
            {
                s = PieceFactory.FxPart(PrimitiveType.Cube, parent, pos, scale, mat, euler).gameObject.AddComponent<FadeSink>();
                s.pooled = true;
            }
            else
            {
                Effects.Reuse(s.transform, parent, pos, scale, mat, euler);
                s.t = 0f;
            }
            s.start = scale;   // what Start reads on a new one
            s.life = life;
        }

        void Start() => start = transform.localScale;

        void Update()
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / life);
            transform.localScale = new Vector3(start.x * (1f - p), start.y, start.z * (1f - p * 0.5f));
            if (p >= 1f && !(pooled && EffectPool<FadeSink>.Park(this, PoolCap))) Destroy(gameObject);
        }
    }
}

namespace KingLastPiece
{
    /// <summary>
    /// Shatters a piece into fragments of its real mesh and throws them with physics: each shard is a rigid body
    /// that flies off along the direction of the last blow (harder blows send it farther), tumbles, bounces on the
    /// board, settles and sinks away. Shards are open shells, so their inside faces get a solid interior colour
    /// (black for the black pieces, white for the King). Models whose meshes can't be read fall back to blocks.
    /// </summary>
    public static class Crumble
    {
        static PhysicsMaterial rubble;
        // Main-thread scratch reused by every shatter (a death in a crowded 무쌍 frame used to allocate its whole mesh
        // several times over). None of these escape a call: meshes copy what they are given.
        static readonly List<Vector3> meshVerts = new List<Vector3>(), meshNorms = new List<Vector3>();
        static readonly List<Vector2> meshUvs = new List<Vector2>();
        static readonly List<int> meshTris = new List<int>();
        static readonly List<Vector3> pieceVerts = new List<Vector3>(), pieceNorms = new List<Vector3>();
        static readonly List<Vector2> pieceUvs = new List<Vector2>();
        static readonly List<int> pieceTris = new List<int>();
        static readonly List<Vector3> seeds = new List<Vector3>();
        static readonly List<List<int>> buckets = new List<List<int>>();
        static readonly List<int> chipBucket = new List<int>();
        static readonly Dictionary<int, int> shardRemap = new Dictionary<int, int>();
        static readonly List<Vector3> shardVerts = new List<Vector3>(), shardNorms = new List<Vector3>();
        static readonly List<Vector2> shardUvs = new List<Vector2>();
        static readonly List<int> shardTris = new List<int>();
        static readonly List<Vector3> insideNorms = new List<Vector3>(), fixedNorms = new List<Vector3>();
        static readonly List<int> insideTris = new List<int>();
        // [제안 - 개발 기본값] Visual-only budgets; normal-mode rubble remains unrestricted. Lowered for frame time:
        // 160 → 100 live, 48 → 30 per frame, and at most 6 shards per corpse (two height layers of three).
        const int MusouMaxChunks = 100, MusouChunksPerFrame = 30, MusouDeathLayers = 2, MusouShardsPerLayer = 3;
        /// <summary>
        /// Rubble lives on its own physics layer (31, unused by the project) that never collides with itself: shards of
        /// different corpses no longer test against each other, and one corpse's shards need no IgnoreCollision pairs.
        /// They still land on the board and bounce off everything else.
        /// </summary>
        public const int DebrisLayer = 31;
        static bool layerReady;

        static void EnsureLayer()
        {
            if (layerReady) return;
            layerReady = true;
            Physics.IgnoreLayerCollision(DebrisLayer, DebrisLayer, true);
        }
        static int debrisFrame = -1, debrisAdmissions;

        static bool CanSpawnChunk()
        {
            var game = GameManager.Instance;
            if (game == null || !game.IsEndless) return true;
            if (debrisFrame != Time.frameCount) { debrisFrame = Time.frameCount; debrisAdmissions = 0; }
            return CrumbleChunk.Live < MusouMaxChunks && debrisAdmissions < MusouChunksPerFrame;
        }

        static PhysicsMaterial Rubble => rubble != null ? rubble : rubble = new PhysicsMaterial("Rubble")
        {
            bounciness = 0.25f, dynamicFriction = 0.6f, staticFriction = 0.7f,
            bounceCombine = PhysicsMaterialCombine.Average, frictionCombine = PhysicsMaterialCombine.Average,
        };

        /// <param name="away">Direction of the killing blow (from the attacker through the piece).</param>
        /// <param name="interior">Colour of the shards' inside faces.</param>
        /// <param name="force">~1 for a normal hit, up to ~2.5 for a big finisher.</param>
        public static void Spawn(IReadOnlyList<Renderer> renderers, Vector3 away, Color interior, float force = 1f)
        {
            if (renderers == null || renderers.Count == 0) return;
            // Refuse before copying and partitioning the victim's mesh, not after constructing the shards.
            if (!CanSpawnChunk()) return;
            away.y = 0f;
            away = away.sqrMagnitude > 0.001f ? away.normalized : Random.insideUnitSphere.normalized;
            away.y = 0f;

            Bounds b = renderers[0].bounds;
            for (int i = 0; i < renderers.Count; i++) b.Encapsulate(renderers[i].bounds);
            var inside = MaterialLib.Get(interior, 0.15f);

            EnsureLayer();
            // Shards start interpenetrating: their layer never collides with itself, so they only meet the world.
            if (!SpawnShards(renderers, b, away, inside, force)) SpawnBlocks(b, renderers[0].sharedMaterial, away, force);

            var dust = new Color(0.22f, 0.2f, 0.18f);
            Effects.Sparks(new Vector3(b.center.x, b.min.y + 0.2f, b.center.z), dust, 18, 4f);
        }

        /// <summary>Splits the surface into Voronoi-like shards around seed points stacked in height layers.</summary>
        static bool SpawnShards(IReadOnlyList<Renderer> renderers, Bounds b, Vector3 away, Material inside, float force)
        {
            var verts = pieceVerts;
            var norms = pieceNorms;
            var uvs = pieceUvs;
            var tris = pieceTris;
            verts.Clear();
            norms.Clear();
            uvs.Clear();
            tris.Clear();
            Material mat = null;

            for (int ri = 0; ri < renderers.Count; ri++)
            {
                var r = renderers[ri];
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mesh = mf.sharedMesh;
                var m = r.transform.localToWorldMatrix;
                int baseIndex = verts.Count;
                mesh.GetVertices(meshVerts);
                mesh.GetNormals(meshNorms);
                mesh.GetUVs(0, meshUvs);
                int count = meshVerts.Count;
                bool hasNormals = meshNorms.Count == count, hasUvs = meshUvs.Count == count;
                for (int i = 0; i < count; i++)
                {
                    verts.Add(m.MultiplyPoint3x4(meshVerts[i]));
                    norms.Add(hasNormals ? m.MultiplyVector(meshNorms[i]).normalized : Vector3.up);
                    uvs.Add(hasUvs ? meshUvs[i] : Vector2.zero);
                }
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    mesh.GetTriangles(meshTris, s);
                    for (int i = 0; i < meshTris.Count; i++) tris.Add(baseIndex + meshTris[i]);
                }
                if (mat == null) mat = r.sharedMaterial;
            }
            meshVerts.Clear();
            meshNorms.Clear();
            meshUvs.Clear();
            meshTris.Clear();
            if (tris.Count < 30) return false;

            // Seeds: a few per height layer, slightly inside the silhouette.
            int layers = Mathf.Clamp(Mathf.RoundToInt(b.size.y / 0.45f), 3, 6);
            int perLayer = b.extents.x > 0.6f ? 4 : 3;
            // At most six larger fragments per corpse: bound partition work as well as live physics bodies.
            if (GameManager.Instance != null && GameManager.Instance.IsEndless) { layers = MusouDeathLayers; perLayer = MusouShardsPerLayer; }
            seeds.Clear();
            float r0 = Mathf.Min(b.extents.x, b.extents.z);
            for (int l = 0; l < layers; l++)
            {
                float y = b.min.y + b.size.y * (l + Random.Range(0.25f, 0.75f)) / layers;
                float offset = Random.value * 360f;
                for (int k = 0; k < perLayer; k++)
                {
                    Vector3 dir = Quaternion.Euler(0f, offset + k * 360f / perLayer, 0f) * Vector3.forward;
                    seeds.Add(new Vector3(b.center.x, y, b.center.z) + dir * r0 * Random.Range(0.3f, 0.8f));
                }
            }

            // Assign each triangle to its nearest seed.
            while (buckets.Count < seeds.Count) buckets.Add(new List<int>());
            for (int i = 0; i < seeds.Count; i++) buckets[i].Clear();
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 c = (verts[tris[t]] + verts[tris[t + 1]] + verts[tris[t + 2]]) / 3f;
                int best = 0;
                float bd = float.MaxValue;
                for (int s = 0; s < seeds.Count; s++)
                {
                    float d = (c - seeds[s]).sqrMagnitude;
                    if (d < bd) { bd = d; best = s; }
                }
                buckets[best].Add(t);
            }

            for (int s = 0; s < seeds.Count; s++)
                if (buckets[s].Count > 0) SpawnShard(buckets[s], verts, norms, uvs, tris, mat, inside, b, away, force);
            return true;
        }

        /// <summary>One chunk of a piece's shell that comes off a chipped piece (world-space triangles, indices into its own lists).</summary>
        public class Chip
        {
            public readonly List<Vector3> verts = new List<Vector3>();
            public readonly List<Vector3> norms = new List<Vector3>();
            public readonly List<Vector2> uvs = new List<Vector2>();
            public readonly List<int> tris = new List<int>();
            public Material material;
        }

        /// <summary>
        /// Throws chunks of shell off a piece that stays alive (see <see cref="PieceDamageFx"/>). Each chip is already a
        /// closed slab (outer skin, inner face and cut rim, all in the piece's material), so no dark inside is added.
        /// </summary>
        /// <param name="bounds">The piece's bounds, to scale how the chunks fly.</param>
        /// <param name="away">Direction of the blow (from the attacker through the piece).</param>
        public static void SpawnChips(List<Chip> chips, Bounds bounds, Vector3 away, float force)
        {
            away.y = 0f;
            away = away.sqrMagnitude > 0.001f ? away.normalized : Random.insideUnitSphere.normalized;
            away.y = 0f;
            EnsureLayer();
            foreach (var chip in chips)
            {
                if (chip.tris.Count < 3) continue;
                var bucket = chipBucket;
                bucket.Clear();
                for (int t = 0; t < chip.tris.Count; t += 3) bucket.Add(t);
                SpawnShard(bucket, chip.verts, chip.norms, chip.uvs, chip.tris, chip.material, null, bounds, away, force);
            }
        }

        /// <summary>
        /// Builds one rigid shard from the triangles starting at <paramref name="bucket"/> in <paramref name="tris"/> and throws
        /// it. <paramref name="inside"/>: the colour of the shell's reversed inside faces, or null for an already closed shard.
        /// </summary>
        static void SpawnShard(List<int> bucket, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
            Material mat, Material inside, Bounds b, Vector3 away, float force)
        {
            if (!CanSpawnChunk()) return;
            var remap = shardRemap;
            var sv = shardVerts;
            var sn = shardNorms;
            var su = shardUvs;
            var st = shardTris;
            remap.Clear();
            sv.Clear();
            sn.Clear();
            su.Clear();
            st.Clear();
            Vector3 centroid = Vector3.zero;
            foreach (int t in bucket)
            {
                for (int k = 0; k < 3; k++)
                {
                    int vi = tris[t + k];
                    if (!remap.TryGetValue(vi, out int ni))
                    {
                        ni = sv.Count;
                        remap[vi] = ni;
                        sv.Add(verts[vi]);
                        sn.Add(norms[vi]);
                        su.Add(uvs[vi]);
                        centroid += verts[vi];
                    }
                    st.Add(ni);
                }
            }
            centroid /= sv.Count;
            for (int i = 0; i < sv.Count; i++) sv[i] -= centroid;

            var outer = BuildMesh("Shard", sv, sn, su, st);
            var go = new GameObject("Shard");
            go.transform.position = centroid;
            go.AddComponent<MeshFilter>().sharedMesh = outer;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            Mesh inner = null;
            if (inside != null)
            {
                // Inside faces: same shell, reversed winding and normals, in the interior colour.
                var inNormals = insideNorms;
                inNormals.Clear();
                for (int i = 0; i < sn.Count; i++) inNormals.Add(-sn[i]);
                var inTris = insideTris;
                inTris.Clear();
                for (int i = 0; i < st.Count; i += 3) { inTris.Add(st[i]); inTris.Add(st[i + 2]); inTris.Add(st[i + 1]); }
                inner = BuildMesh("ShardInside", sv, inNormals, su, inTris);
                var back = new GameObject("Inside");
                back.transform.SetParent(go.transform, false);
                back.AddComponent<MeshFilter>().sharedMesh = inner;
                back.AddComponent<MeshRenderer>().sharedMaterial = inside;
            }

            float h = Mathf.Clamp01((centroid.y - b.min.y) / Mathf.Max(0.01f, b.size.y));
            Vector3 outward = centroid - new Vector3(b.center.x, centroid.y, b.center.z);
            outward.y = 0f;
            outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : away;

            var box = go.AddComponent<BoxCollider>();
            box.center = outer.bounds.center;
            box.size = Vector3.Max(outer.bounds.size, Vector3.one * 0.06f);
            // Higher shards catch more of the blow; everything bursts a little outward too.
            Vector3 velocity = away * (Random.Range(3.5f, 6.5f) * force * Mathf.Lerp(0.6f, 1.15f, h)) +
                               outward * Random.Range(0.5f, 2f) + Vector3.up * Random.Range(1.5f, 4f) * Mathf.Lerp(0.7f, 1.2f, h);
            Launch(go, box, velocity, outer.bounds.size.magnitude, outer, inner);
        }

        static Mesh BuildMesh(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(SafeNormals(v, n, t));
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A broken piece's cut faces can carry zero-length normals (opposite normals averaged at a cut); lit, those come out
        /// as glaring white specks. Any such normal takes the face normal of a triangle using the vertex.
        /// </summary>
        static List<Vector3> SafeNormals(List<Vector3> v, List<Vector3> n, List<int> t)
        {
            bool bad = false;
            for (int i = 0; i < n.Count && !bad; i++) bad = !(n[i].sqrMagnitude > 0.25f);   // also catches NaN
            if (!bad) return n;
            var fixedN = fixedNorms;
            fixedN.Clear();
            fixedN.AddRange(n);
            for (int i = 0; i + 2 < t.Count; i += 3)
            {
                Vector3 face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (!(face.sqrMagnitude > 1e-12f)) continue;
                face.Normalize();
                for (int k = 0; k < 3; k++)
                    if (!(fixedN[t[i + k]].sqrMagnitude > 0.25f)) fixedN[t[i + k]] = face;
            }
            for (int i = 0; i < fixedN.Count; i++)
                if (!(fixedN[i].sqrMagnitude > 0.25f)) fixedN[i] = Vector3.up;
            return fixedN;
        }

        /// <summary>Gives a piece of rubble a rigid body, sends it flying and schedules its clean-up.</summary>
        static void Launch(GameObject go, Collider col, Vector3 velocity, float size, Mesh outer = null, Mesh inner = null)
        {
            col.sharedMaterial = Rubble;
            go.layer = DebrisLayer;
            foreach (Transform child in go.transform) child.gameObject.layer = DebrisLayer;
            var rb = go.AddComponent<Rigidbody>();
            debrisAdmissions++;
            rb.mass = Mathf.Clamp(size * 0.6f, 0.1f, 1.5f);
            rb.linearDamping = 0.1f;
            rb.angularDamping = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.onUnitSphere * Random.Range(6f, 14f);
            var chunk = go.AddComponent<CrumbleChunk>();
            chunk.ownedMeshes = new[] { outer, inner };
            chunk.settleTime = Random.Range(1.1f, 1.5f);
            chunk.body = rb;
            chunk.shell = col;
        }

        /// <summary>Fallback for pieces without a readable mesh: a modest burst of small blocks.</summary>
        static void SpawnBlocks(Bounds b, Material mat, Vector3 away, float force)
        {
            Vector3 c = b.center;
            float baseR = Mathf.Max(0.15f, Mathf.Min(b.extents.x, b.extents.z));
            int layers = Mathf.Clamp(Mathf.RoundToInt(b.size.y / 0.3f), 3, 10);
            if (GameManager.Instance != null && GameManager.Instance.IsEndless) layers = MusouDeathLayers;
            for (int l = 0; l < layers; l++)
            {
                float h = (l + 0.5f) / layers;
                float y = b.min.y + b.size.y * h;
                float r = baseR * Mathf.Lerp(0.7f, 0.45f, h);
                for (int k = 0; k < 3; k++)
                {
                    if (!CanSpawnChunk()) return;
                    Vector3 dir = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward;
                    float s = Random.Range(0.1f, 0.18f);
                    var t = PieceFactory.Part(PrimitiveType.Cube, null, new Vector3(c.x, y, c.z) + dir * r * 0.6f,
                        new Vector3(s, s * 0.8f, s), mat, Random.rotation.eulerAngles);
                    var box = t.gameObject.AddComponent<BoxCollider>();
                    Launch(t.gameObject, box, away * Random.Range(3f, 6f) * force + dir * Random.Range(0.5f, 2f) + Vector3.up * Random.Range(1.5f, 4f), s);
                }
            }
        }
    }

    /// <summary>One piece of physics rubble: tumbles freely, then turns kinematic, sinks into the board and goes.</summary>
    public class CrumbleChunk : MonoBehaviour
    {
        public static int Live { get; private set; }
        void Awake() => Live++;
        public float settleTime = 1.3f;
        public Mesh[] ownedMeshes;  // runtime shard meshes, freed with the chunk
        internal Rigidbody body;
        internal Collider shell;
        const float SinkTime = 0.45f;
        // A shard that has come to rest on the board is frozen at once (kinematic, collider off) instead of being simulated
        // until settleTime: it lies exactly where it stopped, and the physics step stops carrying it [제안 - 개발 기본값].
        const float RestAfter = 0.35f, RestSpeed = 0.15f, RestSpin = 0.6f;
        float age;
        bool sinking, resting;

        void OnDestroy()
        {
            Live--;
            if (ownedMeshes == null) return;
            foreach (var m in ownedMeshes) if (m != null) Destroy(m);
        }

        void Freeze()
        {
            if (body != null) body.isKinematic = true;
            if (shell != null) shell.enabled = false;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age < settleTime)
            {
                if (!resting && age >= RestAfter && body != null && !body.isKinematic &&
                    body.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed && body.angularVelocity.sqrMagnitude < RestSpin * RestSpin)
                {
                    resting = true;
                    Freeze();
                }
                return;
            }
            if (!sinking)
            {
                sinking = true;
                Freeze();
            }
            transform.position += Vector3.down * (0.5f * Time.deltaTime / SinkTime);
            if (age >= settleTime + SinkTime) Destroy(gameObject);
        }
    }
}
