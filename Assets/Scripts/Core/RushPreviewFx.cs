using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Ground preview of the charged heavy while it charges, drawn by the RushPreview shader on one flat quad: the lane
    /// the dash sweeps (with chevrons running forward), the X cut's fan at its end with a ring where the King stops, and a
    /// faint bar at the full-charge distance. Before the minimum charge the outline is dashed and the lane fills up from
    /// the King; once it can fire it turns solid, brighter and faster with the charge, and pulses when full.
    /// </summary>
    public class RushPreviewFx : MonoBehaviour
    {
        const float Height = 0.045f, Margin = 0.4f;
        static readonly int DistId = Shader.PropertyToID("_Dist"), MaxDistId = Shader.PropertyToID("_MaxDist");
        static readonly int HalfWidthId = Shader.PropertyToID("_HalfWidth"), CutRangeId = Shader.PropertyToID("_CutRange");
        static readonly int CutHalfId = Shader.PropertyToID("_CutHalf"), ArmId = Shader.PropertyToID("_Arm");
        static readonly int LevelId = Shader.PropertyToID("_Level"), FullId = Shader.PropertyToID("_Full");
        static readonly int FadeId = Shader.PropertyToID("_Fade"), PhaseId = Shader.PropertyToID("_Phase");

        Mesh mesh;
        Material mat;
        readonly Vector3[] verts = new Vector3[4];
        readonly Vector2[] uvs = new Vector2[4];
        float shownFor, phase;

        /// <summary>The preview, or null when the shader isn't there.</summary>
        public static RushPreviewFx Create()
        {
            var shader = Resources.Load<Shader>("Shaders/RushPreview");
            if (shader == null) return null;
            var fx = new GameObject("Rush Preview").AddComponent<RushPreviewFx>();
            fx.mat = new Material(shader) { name = "Rush Preview", hideFlags = HideFlags.HideAndDontSave };
            fx.mesh = new Mesh { name = "Rush Preview" };
            fx.mesh.MarkDynamic();
            fx.mesh.vertices = fx.verts;
            fx.mesh.uv = fx.uvs;
            fx.mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            fx.gameObject.AddComponent<MeshFilter>().sharedMesh = fx.mesh;
            var r = fx.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = fx.mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            fx.gameObject.SetActive(false);
            return fx;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (mat != null) Destroy(mat);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
            shownFor = 0f;
        }

        /// <param name="origin">The King's position on the board.</param>
        /// <param name="forward">The rush direction (flat, normalized).</param>
        /// <param name="distance">Where the rush stops if released now.</param>
        /// <param name="maxDistance">Where a full charge would stop.</param>
        /// <param name="halfWidth">Half the lane the dash cuts.</param>
        /// <param name="cutRange">Reach of the X cut from where the King stops.</param>
        /// <param name="cutArc">Width of the X cut, degrees.</param>
        /// <param name="arm">Progress toward the minimum charge (1 = it can fire).</param>
        /// <param name="level">Charge level 0–1 past the minimum.</param>
        /// <param name="full">Fully charged.</param>
        public void Show(Vector3 origin, Vector3 forward, float distance, float maxDistance, float halfWidth, float cutRange, float cutArc,
                         float arm, float level, bool full)
        {
            gameObject.SetActive(true);
            float dt = Time.unscaledDeltaTime;
            shownFor += dt;
            phase += dt;

            transform.SetPositionAndRotation(new Vector3(origin.x, Height, origin.z), Quaternion.LookRotation(forward));
            // The quad covers the lane (with its rear cap), the fan and the full-charge bar; uv is metres in that frame.
            float x = Mathf.Max(halfWidth, cutRange) + Margin;
            float back = -(halfWidth + Margin), front = Mathf.Max(distance + cutRange, maxDistance) + Margin;
            Corner(0, -x, back);
            Corner(1, -x, front);
            Corner(2, x, front);
            Corner(3, x, back);
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.RecalculateBounds();

            mat.SetFloat(DistId, distance);
            mat.SetFloat(MaxDistId, maxDistance);
            mat.SetFloat(HalfWidthId, halfWidth);
            mat.SetFloat(CutRangeId, cutRange);
            mat.SetFloat(CutHalfId, Mathf.Clamp(cutArc * 0.5f, 1f, 179f) * Mathf.Deg2Rad);
            mat.SetFloat(ArmId, Mathf.Clamp01(arm));
            mat.SetFloat(LevelId, Mathf.Clamp01(level));
            mat.SetFloat(FullId, full ? 1f : 0f);
            mat.SetFloat(FadeId, Mathf.Clamp01(shownFor / 0.12f));
            mat.SetFloat(PhaseId, phase);
        }

        void Corner(int i, float x, float z)
        {
            verts[i] = new Vector3(x, 0f, z);
            uvs[i] = new Vector2(x, z);
        }
    }
}
