using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The heavy's lane afterglow (design doc §5.2): a bright line of light left on the board along the rush, humming for
    /// <see cref="Hold"/> seconds — the moment the cut pieces collapse together — then it flares and burns out.
    /// </summary>
    public class RushGlowFx : MonoBehaviour
    {
        /// <summary>Seconds from the cut to the collapse (the struck pieces' death delay is timed to it).</summary>
        public const float Hold = 0.5f;
        const float Burn = 0.28f;

        Transform core, halo;
        float length, width, t;
        bool flared;

        /// <param name="halfWidth">Half-width of the lane (the glow's halo spans it).</param>
        /// <param name="strength">1 normal; larger is thicker and brighter (일섬의 왕관).</param>
        public static void Spawn(Vector3 from, Vector3 to, float halfWidth, Color color, float strength = 1f)
        {
            from.y = to.y = 0f;
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 0.2f) return;
            var rot = Quaternion.LookRotation(d / len);
            var go = new GameObject("RushGlow");
            go.transform.SetPositionAndRotation((from + to) * 0.5f, rot);
            var fx = go.AddComponent<RushGlowFx>();
            fx.length = len;
            fx.width = Mathf.Clamp(0.12f * strength, 0.08f, 0.3f);
            fx.core = PieceFactory.Part(PrimitiveType.Cube, go.transform, Vector3.up * 0.045f,
                new Vector3(fx.width, 0.012f, len), MaterialLib.Emissive(color, 4f * strength));
            fx.halo = PieceFactory.Part(PrimitiveType.Cube, go.transform, Vector3.up * 0.035f,
                new Vector3(halfWidth * 1.1f, 0.008f, len + halfWidth * 0.5f),
                MaterialLib.Transparent(new Color(color.r, color.g, color.b, 0.22f), color * (0.8f * strength)));
        }

        void Update()
        {
            t += Time.deltaTime;
            if (t < Hold)
            {
                // A hum along the lane while the cut pieces stand cracking.
                float hum = 1f + 0.25f * Mathf.Sin(t * 60f);
                core.localScale = new Vector3(width * hum, 0.012f, length);
                return;
            }
            if (!flared)
            {
                flared = true;
                Effects.Sparks(transform.position + Vector3.up * 0.1f, Vfx.Accent, 10, 5f);
                Sfx.Play("IMP_GroundCrack", transform.position);
            }
            float k = Mathf.Clamp01((t - Hold) / Burn);
            // Flares wide for an instant, then thins to nothing.
            float w = width * (k < 0.2f ? Mathf.Lerp(1f, 3f, k / 0.2f) : Mathf.Lerp(3f, 0f, (k - 0.2f) / 0.8f));
            core.localScale = new Vector3(w, 0.012f, length);
            Vector3 hs = halo.localScale;
            halo.localScale = new Vector3(hs.x * (1f - 2.5f * Time.deltaTime / Burn), hs.y, hs.z);
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
