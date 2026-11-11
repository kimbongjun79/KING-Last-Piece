using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Small procedural effects for the range tree (design doc §6, §6.1): ring decals on the board, motes drawn inward,
    /// the giant's shadow, the golden cut marks of '넌 이미 베였다' and the two halves of '일도양단'.
    /// </summary>
    public static class RangeFx
    {
        public static readonly Color Gold = new Color(1f, 0.78f, 0.32f);
        public static readonly Color Storm = new Color(0.78f, 0.82f, 0.86f);
        public static readonly Color Void = new Color(0.42f, 0.18f, 0.75f);

        // Visual-only tuning is deliberately gated: normal mode keeps its original presentation.
        public static bool Softened => GameManager.Instance != null && GameManager.Instance.IsEndless;
        public static float Intensity => Softened ? 0.7f : 1f;
        public static int Count(int count) => Softened ? Mathf.Max(1, Mathf.RoundToInt(count * 0.55f)) : count;
        public static float Life(float life) => Softened ? life * 0.75f : life;
        public static Color Tint(Color color) => color * Intensity;
        public static float VisualReach(float reach) => Softened && reach > 1.2f
            ? Mathf.Min(1.6f, 1.2f * Mathf.Sqrt(reach / 1.2f)) : reach;
        public static float SwingIntensity(float reach) => Softened && reach > 1.2f
            ? Mathf.Max(0.35f, 1.2f / reach) : 1f;

        static Mesh ring;
        /// <summary>A flat unit ring (inner radius 0.9) lying on the board, UV u around it.</summary>
        internal static Mesh Ring => ring != null ? ring : ring = BuildRing(64, 0.9f);

        static Mesh BuildRing(int segments, float inner)
        {
            var verts = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[verts.Length];
            var colors = new Color[verts.Length];
            var tris = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                verts[i * 2] = d;
                verts[i * 2 + 1] = d * inner;
                uv[i * 2] = new Vector2(i / (float)segments * 4f, 1f);
                uv[i * 2 + 1] = new Vector2(i / (float)segments * 4f, 0f);
                colors[i * 2] = colors[i * 2 + 1] = Color.white;
            }
            for (int i = 0; i < segments; i++)
            {
                int o = i * 2;
                tris[i * 6 + 0] = o; tris[i * 6 + 1] = o + 2; tris[i * 6 + 2] = o + 1;
                tris[i * 6 + 3] = o + 2; tris[i * 6 + 4] = o + 3; tris[i * 6 + 5] = o + 1;
            }
            var m = new Mesh { name = "Range Ring", vertices = verts, uv = uv, colors = colors, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A glowing ring on the board at <paramref name="radius"/>, growing a little and fading (a cyclone's track).</summary>
        /// <param name="shrink">Collapses inward instead (a black hole's pull).</param>
        public static void RingDecal(Vector3 center, float radius, Color color, float life, bool shrink = false, float lift = 0.035f) =>
            RingDecalFx.Spawn(center, radius, color, life, shrink, lift);

        /// <summary><paramref name="count"/> motes drawn from a ring of <paramref name="radius"/> into its centre, spiralling.</summary>
        public static void Inflow(Vector3 center, float radius, int count, Color color, float duration) =>
            InflowFx.Spawn(center, radius, count, color, duration);

        /// <summary>
        /// Splits a dead piece in two along a blade's plane (the plane through its middle containing <paramref name="dir"/>,
        /// tilted by the blade's <paramref name="roll"/>): the halves slide apart and fall, the cut faces glow for a moment.
        /// The piece's own model is hidden (no rubble). Unreadable meshes fall back to the usual rubble.
        /// </summary>
        public static void Split(EnemyBase e, Vector3 dir, float roll)
        {
            if (e == null) return;
            var model = e.Visual;
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : e.transform.forward;
            Vector3 normal = Quaternion.AngleAxis(roll, dir) * Vector3.up;
            if (!SplitFx.Spawn(renderers, dir, normal)) return;
            model.gameObject.SetActive(false);
            Sfx.Play("ATK_Whip_2", e.transform.position + Vector3.up);
            Sfx.Play("EN_Death_Crack", e.transform.position + Vector3.up);
        }
    }

    /// <summary>A flat ring on the board that grows (or collapses) and fades.</summary>
    public class RingDecalFx : MonoBehaviour
    {
        float radius, life, t;
        bool shrink;
        Color color;
        Material mat;

        public static void Spawn(Vector3 center, float radius, Color color, float life, bool shrink, float lift)
        {
            var go = new GameObject("Range Ring");
            go.transform.position = new Vector3(center.x, lift, center.z);
            go.transform.rotation = Quaternion.Euler(0f, Random.value * 360f, 0f);
            var fx = go.AddComponent<RingDecalFx>();
            fx.radius = Mathf.Max(0.2f, radius);
            fx.life = Mathf.Max(0.05f, RangeFx.Life(life));
            fx.shrink = shrink;
            fx.color = color;
            fx.mat = new Material(RangedFx.White);
            go.AddComponent<MeshFilter>().sharedMesh = RangeFx.Ring;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = fx.mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            fx.Apply(0f);
        }

        void Apply(float p)
        {
            float s = shrink ? Mathf.Lerp(1f, 0.08f, p * p) : Mathf.Lerp(0.92f, 1.06f, p);
            transform.localScale = new Vector3(radius * s, 1f, radius * s);
            float a = shrink ? Mathf.Sin(p * Mathf.PI) : 1f - p;
            mat.SetColor("_BaseColor", new Color(color.r, color.g, color.b, 0.75f * a * RangeFx.Intensity));
        }

        void Update()
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / life);
            Apply(p);
            if (p >= 1f) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (mat != null) Destroy(mat);
        }
    }

    /// <summary>Glowing motes spiralling from a ring into its centre.</summary>
    public class InflowFx : MonoBehaviour
    {
        struct Mote { public Transform t; public float angle, delay, height; }
        readonly List<Mote> motes = new List<Mote>();
        Vector3 center;
        float radius, duration, t;

        public static void Spawn(Vector3 center, float radius, int count, Color color, float duration)
        {
            var go = new GameObject("Inflow");
            var fx = go.AddComponent<InflowFx>();
            fx.center = new Vector3(center.x, 0f, center.z);
            fx.radius = radius;
            fx.duration = Mathf.Max(0.1f, RangeFx.Life(duration));
            var mat = MaterialLib.Emissive(color, 3f * RangeFx.Intensity);
            for (int i = 0; i < RangeFx.Count(count); i++)
            {
                var m = new Mote
                {
                    t = PieceFactory.Part(PrimitiveType.Sphere, go.transform, fx.center, Vector3.one * Random.Range(0.06f, 0.13f), mat),
                    angle = Random.value * 360f,
                    delay = Random.value * 0.35f,
                    height = Random.Range(0.15f, 1.4f),
                };
                fx.motes.Add(m);
            }
            fx.Update();
        }

        void Update()
        {
            t += Time.deltaTime;
            for (int i = 0; i < motes.Count; i++)
            {
                var m = motes[i];
                float p = Mathf.Clamp01((t - m.delay * duration) / (duration * 0.65f));
                float r = radius * (1f - p * p);
                float a = (m.angle + p * 220f) * Mathf.Deg2Rad;
                m.t.position = center + new Vector3(Mathf.Sin(a) * r, m.height * (1f - p * 0.6f), Mathf.Cos(a) * r);
                m.t.localScale = Vector3.one * (0.12f * (1f - p) + 0.02f);
            }
            if (t >= duration) Destroy(gameObject);
        }
    }

    /// <summary>The giant King's shadow sweeping the board under his spin.</summary>
    public class ShadowDiscFx : MonoBehaviour
    {
        Transform follow;
        float radius, life, t;
        Material mat;

        public static void Spawn(Transform follow, float radius, float life)
        {
            var go = new GameObject("Giant Shadow");
            var fx = go.AddComponent<ShadowDiscFx>();
            fx.follow = follow;
            fx.radius = radius;
            fx.life = RangeFx.Life(life);
            fx.mat = MaterialLib.Transparent(new Color(0.02f, 0.02f, 0.03f, 0.5f * RangeFx.Intensity));
            var disc = PieceFactory.Part(PrimitiveType.Cylinder, go.transform, Vector3.zero, new Vector3(2f, 0.005f, 2f), fx.mat);
            disc.localPosition = new Vector3(0f, 0.025f, 0f);
            fx.Update();
        }

        void Update()
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / life);
            if (follow != null) transform.position = new Vector3(follow.position.x, 0f, follow.position.z);
            // Spreads out fast, holds, then shrinks back under the King.
            float s = radius * (p < 0.2f ? p / 0.2f : p > 0.75f ? 1f - (p - 0.75f) / 0.25f : 1f);
            transform.localScale = new Vector3(Mathf.Max(0.01f, s), 1f, Mathf.Max(0.01f, s));
            if (p >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>A thin golden line hanging on a piece where a sword wave cut it ('넌 이미 베였다'), until it bursts.</summary>
    public class CutMarkFx : MonoBehaviour
    {
        Material mat;
        float t;

        public static CutMarkFx Spawn(Transform piece, Vector3 dir, float roll, float height)
        {
            var go = new GameObject("Cut Mark");
            go.transform.SetParent(piece, false);
            go.transform.position = piece.position + Vector3.up * height;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            // The line lies across the blade's path (along the blade), tilted by its roll; random jitter so marks don't stack.
            Vector3 across = Quaternion.AngleAxis(roll + Random.Range(-25f, 25f), dir.normalized) * Vector3.Cross(Vector3.up, dir.normalized);
            go.transform.rotation = Quaternion.LookRotation(Camera.main != null ? -Camera.main.transform.forward : -dir, across);
            var fx = go.AddComponent<CutMarkFx>();
            fx.mat = new Material(RangedFx.Streak);
            fx.mat.SetColor("_BaseColor", RangeFx.Tint(RangeFx.Gold * 1.6f));
            go.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = fx.mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = new Vector3(0.25f, 1.3f, 1f);
            return fx;
        }

        void Update()
        {
            t += Time.deltaTime;
            // Draws in quickly, then shimmers while it waits.
            float draw = Mathf.Clamp01(t / 0.08f);
            float shimmer = 0.85f + 0.15f * Mathf.Sin(t * 30f);
            transform.localScale = new Vector3(0.25f * shimmer, 1.3f * draw, 1f);
            if (Camera.main != null) transform.rotation = Quaternion.LookRotation(-Camera.main.transform.forward, transform.up);
        }

        void OnDestroy()
        {
            if (mat != null) Destroy(mat);
        }
    }

    /// <summary>One half of a piece cut in two ('일도양단'): slides off along the blade, tips over, falls and sinks away.</summary>
    public class SplitFx : MonoBehaviour
    {
        const float Life = 1.9f, SinkFrom = 1.2f, GlowTime = 0.35f;
        Vector3 velocity, spinAxis;
        float spinSpeed, t, floor;
        Mesh mesh;
        Material glowMat;
        Transform glow;

        /// <summary>Builds both halves from <paramref name="renderers"/>; false when no mesh can be read.</summary>
        public static bool Spawn(MeshRenderer[] renderers, Vector3 dir, Vector3 normal)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Material mat = null;
            bool any = false;
            Bounds b = default;
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                if (!any) b = r.bounds; else b.Encapsulate(r.bounds);
                any = true;
                var mesh = mf.sharedMesh;
                var m = r.transform.localToWorldMatrix;
                int baseIndex = verts.Count;
                var mv = mesh.vertices;
                var mn = mesh.normals;
                var mu = mesh.uv;
                for (int i = 0; i < mv.Length; i++)
                {
                    verts.Add(m.MultiplyPoint3x4(mv[i]));
                    norms.Add(mn.Length == mv.Length ? m.MultiplyVector(mn[i]).normalized : Vector3.up);
                    uvs.Add(mu.Length == mv.Length ? mu[i] : Vector2.zero);
                }
                for (int s = 0; s < mesh.subMeshCount; s++)
                    foreach (int idx in mesh.GetTriangles(s)) tris.Add(baseIndex + idx);
                if (mat == null) mat = r.sharedMaterial;
            }
            if (!any || tris.Count < 30) return false;

            Vector3 c = b.center;
            var sideA = new List<int>();
            var sideB = new List<int>();
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 centroid = (verts[tris[t]] + verts[tris[t + 1]] + verts[tris[t + 2]]) / 3f;
                (Vector3.Dot(centroid - c, normal) >= 0f ? sideA : sideB).Add(t);
            }
            var inside = MaterialLib.Get(new Color(0.02f, 0.02f, 0.025f), 0.15f);
            float size = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
            // The half on the blade's upper side slides off along it; the other is knocked the other way a little.
            Vector3 tip = Vector3.Cross(normal, dir);
            if (tip.sqrMagnitude < 0.001f) tip = Vector3.Cross(Vector3.up, dir);
            Half(sideA, verts, norms, uvs, tris, mat, inside, c, normal, size, dir * 1.8f + normal * 0.9f, tip.normalized, 160f, b.min.y);
            Half(sideB, verts, norms, uvs, tris, mat, inside, c, normal, size, -dir * 0.3f - normal * 0.5f, -tip.normalized, 90f, b.min.y);
            return true;
        }

        static void Half(List<int> bucket, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
            Material mat, Material inside, Vector3 center, Vector3 normal, float size, Vector3 velocity, Vector3 spinAxis, float spin, float floor)
        {
            if (bucket.Count == 0) return;
            var remap = new Dictionary<int, int>();
            var sv = new List<Vector3>();
            var sn = new List<Vector3>();
            var su = new List<Vector2>();
            var outer = new List<int>(bucket.Count * 3);
            Vector3 pivot = Vector3.zero;
            foreach (int t in bucket)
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
                        pivot += verts[vi];
                    }
                    outer.Add(ni);
                }
            pivot /= Mathf.Max(1, sv.Count);
            for (int i = 0; i < sv.Count; i++) sv[i] -= pivot;
            // The open shell's inside: the same triangles reversed, in black.
            var back = new List<int>(outer.Count);
            for (int i = 0; i < outer.Count; i += 3) { back.Add(outer[i]); back.Add(outer[i + 2]); back.Add(outer[i + 1]); }
            var mesh = new Mesh { name = "Split Half" };
            if (sv.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(sv);
            mesh.SetNormals(sn);
            mesh.SetUVs(0, su);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(outer, 0);
            mesh.SetTriangles(back, 1);
            mesh.RecalculateBounds();

            var go = new GameObject("Split Half");
            go.transform.position = pivot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { mat, inside };
            var fx = go.AddComponent<SplitFx>();
            fx.mesh = mesh;
            fx.velocity = velocity;
            fx.spinAxis = spinAxis;
            fx.spinSpeed = spin;
            fx.floor = floor;

            // The cut face glows for a moment: a bright flat streak on the plane through the piece.
            fx.glowMat = new Material(RangedFx.Flash);
            fx.glowMat.SetColor("_BaseColor", RangeFx.Tint(new Color(1f, 0.95f, 0.8f) * 2f));
            var glow = new GameObject("Cut Face").transform;
            glow.SetParent(go.transform, false);
            glow.position = center;
            glow.rotation = Quaternion.LookRotation(normal);
            glow.localScale = Vector3.one * size * 2.4f;
            glow.gameObject.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
            var gr = glow.gameObject.AddComponent<MeshRenderer>();
            gr.sharedMaterial = fx.glowMat;
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fx.glow = glow;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            // A beat of sliding along the cut, then gravity takes the half down and over.
            if (t > 0.12f) velocity.y -= 12f * dt;
            velocity.x = Mathf.Lerp(velocity.x, 0f, 1f - Mathf.Exp(-1.5f * dt));
            velocity.z = Mathf.Lerp(velocity.z, 0f, 1f - Mathf.Exp(-1.5f * dt));
            transform.position += velocity * dt;
            if (transform.position.y < floor + 0.25f && velocity.y < 0f)
            {
                transform.position = new Vector3(transform.position.x, floor + 0.25f, transform.position.z);
                velocity = new Vector3(velocity.x * 0.4f, 0f, velocity.z * 0.4f);
                spinSpeed *= 0.3f;
            }
            if (t < 0.9f) transform.Rotate(spinAxis, spinSpeed * dt * (t < 0.12f ? 0.2f : 1f), Space.World);
            if (t > SinkFrom) transform.position += Vector3.down * (0.6f * dt);
            if (glow != null)
            {
                float g = 1f - Mathf.Clamp01(t / RangeFx.Life(GlowTime));
                glowMat.SetColor("_BaseColor", RangeFx.Tint(new Color(1f, 0.95f, 0.8f) * (2f * g)));
                if (g <= 0f) { Destroy(glow.gameObject); glow = null; }
            }
            if (t >= Life) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (glowMat != null) Destroy(glowMat);
        }
    }
}
