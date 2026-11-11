using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The board's barrier (결계), seen only where a thrown piece strikes it. Same language as the ripple a piece makes when it
    /// lands: two white rings spread out from the impact — standing up in the barrier's plane instead of lying on the board,
    /// cut off at the board's surface — over a soft rippling veil, a seam of light that runs along the edge, and the usual
    /// ripple on the board itself.
    /// </summary>
    public class BarrierFx : MonoBehaviour
    {
        const int Segments = 64;
        const float Duration = 0.55f, VeilWidth = 5.4f, VeilHeight = 3f;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), RingId = Shader.PropertyToID("_Ring");
        static readonly int ImpactId = Shader.PropertyToID("_ImpactV"), AspectId = Shader.PropertyToID("_Aspect");
        static Material veilMaterial;
        static bool veilMissing;

        Vector3 center, tangent;
        float height, radius, delay, thickness, t;
        bool ring;
        Mesh mesh;
        Vector3[] verts;
        MeshRenderer mr;
        Material mat;
        MaterialPropertyBlock block;

        /// <param name="contact">Where the piece meets the barrier (on the board's edge line), at the piece's height.</param>
        /// <param name="inward">The barrier's normal, pointing back into the board.</param>
        public static void Spawn(Vector3 contact, Vector3 inward, float strength = 1f)
        {
            inward.y = 0f;
            inward = inward.sqrMagnitude > 0.001f ? inward.normalized : Vector3.forward;
            Vector3 tangent = Vector3.Cross(Vector3.up, inward);
            float h = Mathf.Clamp(contact.y, 0.35f, 2.2f);
            Vector3 foot = new Vector3(contact.x, 0f, contact.z);

            for (int i = 0; i < 2; i++)
            {
                var fx = new GameObject("Barrier Ring").AddComponent<BarrierFx>();
                fx.ring = true;
                fx.center = foot + Vector3.up * h;
                fx.tangent = tangent;
                fx.radius = 2.4f * strength * (1f - 0.25f * i);
                fx.delay = i * 0.1f;
                fx.thickness = i == 0 ? 0.2f : 0.11f;
            }
            Veil(foot, inward, tangent, h);
            Seam(foot, tangent);
            // The ripple on the board, as when a piece lands.
            Effects.Wave(foot + inward * 0.6f, 1.7f * strength, Vfx.Accent, 0.5f, 2);
            Effects.Sparks(foot + Vector3.up * h, Vfx.Accent, 10, 4f);
        }

        static void Veil(Vector3 foot, Vector3 inward, Vector3 tangent, float h)
        {
            if (veilMaterial == null)
            {
                if (veilMissing) return;
                var shader = Resources.Load<Shader>("Shaders/BarrierVeil");
                if (shader == null) { veilMissing = true; return; }
                veilMaterial = new Material(shader) { name = "Barrier Veil", hideFlags = HideFlags.HideAndDontSave };
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Barrier Veil";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(foot + Vector3.up * (VeilHeight * 0.5f) - inward * 0.02f, Quaternion.LookRotation(inward, Vector3.up));
            go.transform.localScale = new Vector3(VeilWidth, VeilHeight, 1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = veilMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var fx = go.AddComponent<BarrierFx>();
            fx.height = h / VeilHeight;
            fx.mr = r;
        }

        /// <summary>A thin line of light that runs both ways along the board's edge from the impact.</summary>
        static void Seam(Vector3 foot, Vector3 tangent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Barrier Seam";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(foot + Vector3.up * 0.04f, Quaternion.LookRotation(tangent, Vector3.up));
            go.transform.localScale = new Vector3(0.05f, 0.02f, 0.1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = new Material(MaterialLib.Transparent(new Color(Vfx.Accent.r, Vfx.Accent.g, Vfx.Accent.b, 0.9f)));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fx = go.AddComponent<BarrierFx>();
            fx.mat = r.sharedMaterial;
            fx.thickness = -1f;   // marks the seam
        }

        void Start()
        {
            if (!ring) return;
            // A vertical annulus rebuilt each frame (as the landing ripple), its lower part pressed onto the board's surface.
            verts = new Vector3[Segments * 2];
            var tris = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int a = i * 2, b = ((i + 1) % Segments) * 2;
                tris[i * 6 + 0] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = b; tris[i * 6 + 5] = b + 1;
            }
            mesh = new Mesh { name = "Barrier Ring", vertices = verts, triangles = tris };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = gameObject.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mat = new Material(MaterialLib.Transparent(new Color(Vfx.Accent.r, Vfx.Accent.g, Vfx.Accent.b, 0.8f)));
            mr.sharedMaterial = mat;
            mr.enabled = false;
        }

        void Update()
        {
            t += Time.deltaTime;
            if (ring) UpdateRing();
            else if (thickness < 0f) UpdateSeam();
            else UpdateVeil();
        }

        void UpdateRing()
        {
            if (t < delay) return;
            float p = Mathf.Clamp01((t - delay) / Duration);
            float ease = 1f - (1f - p) * (1f - p) * (1f - p);
            float outer = Mathf.Lerp(0.2f, radius, ease);
            float inner = Mathf.Max(0f, outer - thickness * Mathf.Lerp(1f, 0.35f, p));
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                Vector3 d = tangent * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                verts[i * 2] = Floor(center + d * inner);
                verts[i * 2 + 1] = Floor(center + d * outer);
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mr.enabled = true;
            var c = mat.GetColor("_BaseColor");
            c.a = 0.8f * (1f - p * p);
            mat.SetColor("_BaseColor", c);
            if (p >= 1f) Done();
        }

        static Vector3 Floor(Vector3 v) => new Vector3(v.x, Mathf.Max(0.03f, v.y), v.z);

        void UpdateVeil()
        {
            float p = Mathf.Clamp01(t / (Duration * 1.1f));
            block ??= new MaterialPropertyBlock();
            block.SetFloat(FadeId, 1f - p * p);
            block.SetFloat(RingId, 1f - (1f - p) * (1f - p));
            block.SetFloat(ImpactId, height);
            block.SetFloat(AspectId, VeilWidth / VeilHeight);
            mr.SetPropertyBlock(block);
            if (p >= 1f) Done();
        }

        void UpdateSeam()
        {
            float p = Mathf.Clamp01(t / Duration);
            float len = Mathf.Lerp(0.2f, 6f, 1f - (1f - p) * (1f - p));
            transform.localScale = new Vector3(0.05f, 0.02f, len);
            var c = mat.GetColor("_BaseColor");
            c.a = 0.9f * (1f - p);
            mat.SetColor("_BaseColor", c);
            if (p >= 1f) Done();
        }

        void Done()
        {
            if (mat != null) Destroy(mat);
            if (mesh != null) Destroy(mesh);
            Destroy(gameObject);
        }
    }
}
