using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Afterimages: frozen copies of a body's meshes where it stood a moment ago, drawn white at the edges and fading out.
    /// No objects are made — each ghost is the source meshes plus their matrices, drawn every frame until it fades.
    /// </summary>
    public class AfterimageFx : MonoBehaviour
    {
        const int MaxGhosts = 96;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        struct Ghost
        {
            public Mesh mesh;
            public Matrix4x4 matrix;
            public int subMeshes;
            public float born, life;
            public Color color;
        }

        static AfterimageFx runner;
        static Material material;
        static bool materialMissing;
        static MaterialPropertyBlock block;
        readonly List<Ghost> ghosts = new List<Ghost>();
        static readonly List<MeshFilter> filters = new List<MeshFilter>();

        /// <summary>Leaves an afterimage of every visible mesh under <paramref name="body"/>.</summary>
        public static void Snapshot(Transform body, Color color, float life = 0.3f)
        {
            if (body == null || !EnsureRunner()) return;
            body.GetComponentsInChildren(false, filters);
            foreach (var mf in filters)
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || !r.enabled || mf.sharedMesh == null) continue;
                Add(mf.sharedMesh, mf.transform.localToWorldMatrix, color, life);
            }
        }

        /// <summary>One afterimage of <paramref name="mesh"/> at <paramref name="matrix"/> (a body posed somewhere it never stood).</summary>
        public static void Add(Mesh mesh, Matrix4x4 matrix, Color color, float life)
        {
            if (mesh == null || !EnsureRunner()) return;
            if (runner.ghosts.Count >= MaxGhosts) runner.ghosts.RemoveAt(0);
            runner.ghosts.Add(new Ghost
            {
                mesh = mesh, matrix = matrix, subMeshes = mesh.subMeshCount,
                born = Time.time, life = Mathf.Max(0.05f, life), color = color,
            });
        }

        static bool EnsureRunner()
        {
            if (material == null)
            {
                if (materialMissing) return false;
                var shader = Resources.Load<Shader>("Shaders/Afterimage");
                if (shader == null) { materialMissing = true; return false; }
                material = new Material(shader) { name = "Afterimage", hideFlags = HideFlags.HideAndDontSave };
            }
            if (runner == null) runner = new GameObject("Afterimages").AddComponent<AfterimageFx>();
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            runner = null;
            materialMissing = false;
        }

        void Update()
        {
            block ??= new MaterialPropertyBlock();
            float now = Time.time;
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                var g = ghosts[i];
                float t = (now - g.born) / g.life;
                if (t >= 1f || g.mesh == null) { ghosts.RemoveAt(i); continue; }
                var c = g.color;
                c.a *= (1f - t) * (1f - t);
                block.SetColor(ColorId, c);
                var rp = new RenderParams(material)
                {
                    matProps = block,
                    shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                    receiveShadows = false,
                };
                for (int s = 0; s < g.subMeshes; s++) Graphics.RenderMesh(rp, g.mesh, s, g.matrix);
            }
        }
    }
}
