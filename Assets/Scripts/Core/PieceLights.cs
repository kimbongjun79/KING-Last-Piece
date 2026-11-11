using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Helper lights that keep the pieces readable (the same idea as the hall's King and enemy lights in NormalMode):
    /// · King Light — a faint point light that follows the King and halos him and the pieces next to him (pieces only:
    ///   the polished board would mirror it as a bright spot);
    /// · King Key — from the camera's upper side, it carves the King's curves and crown; lights only the King (rendering layer);
    /// · King Rim — from behind him, a thin contour light; lights only the King;
    /// · Enemy Key — a directional light from the camera's upper right, in the classroom's sunset colour, that lights only
    ///   the black pieces: no falloff, so the far pieces show their curves as clearly as the near ones.
    /// All are realtime (area lights are bake-only in URP) and cast no shadows. The layer split needs the renderers on
    /// the King / enemy layer, which is done as pieces arrive. Created in edit mode by <see cref="ClassroomAmbience.Apply"/>
    /// (so the scene view shows them) and aimed every frame in play.
    /// </summary>
    [ExecuteAlways]
    public class PieceLights : MonoBehaviour
    {
        [Header("King Light (point halo that follows him)")]
        public Color kingColor = new Color(1f, 0.90f, 0.80f);
        public float kingIntensity = 0.8f, kingRange = 6f, kingHeight = 2.6f;

        [Header("King Key (camera's upper side, King only)")]
        public Color keyColor = new Color(1f, 0.94f, 0.86f);
        public float keyIntensity = 3.5f;

        [Header("King Rim (behind him, King only)")]
        public Color rimColor = new Color(1f, 0.84f, 0.68f);
        public float rimIntensity = 10f;

        [Header("Enemy Key (black pieces only)")]
        [Tooltip("The classroom's sunset colour (same as the sun): a soft warm white.")]
        public Color enemyColor = new Color(1f, 0.86f, 0.72f);
        [Tooltip("Directional: no falloff, so far pieces are lit as strongly as near ones.")]
        public float enemyIntensity = 1.45f;

        /// <summary>Rendering layers shared with the hall: bit 0 = default, bit 1 = board decals, 3 = King, 4 = black pieces.</summary>
        public const uint KingLayer = 1u << 3, EnemyLayer = 1u << 4;

        Light king, key, rim, enemy;
        PlayerController markedKing;
        readonly System.Collections.Generic.HashSet<EnemyBase> marked = new System.Collections.Generic.HashSet<EnemyBase>();

        void OnEnable() => Apply();

        /// <summary>Makes (or updates) the four lights; safe to call repeatedly.</summary>
        public void Apply()
        {
            // Only the pieces (King and black pieces) — on the glossy board it made a bright highlight under the King.
            king = Child("King Light", LightType.Point, KingLayer | EnemyLayer);
            king.color = kingColor;
            king.intensity = kingIntensity;
            king.range = kingRange;

            key = Child("King Key", LightType.Spot, KingLayer);
            Spot(key, keyColor, keyIntensity, 10f, 42f, 20f);
            rim = Child("King Rim", LightType.Spot, KingLayer);
            Spot(rim, rimColor, rimIntensity, 10f, 42f, 20f);
            var oldRim = transform.Find("Enemy Rim");   // the earlier spot behind the King (lit only the near pieces' backs)
            if (oldRim != null)
            {
                if (Application.isPlaying) Destroy(oldRim.gameObject);
                else DestroyImmediate(oldRim.gameObject);
            }
            enemy = Child("Enemy Key", LightType.Directional, EnemyLayer);
            enemy.color = enemyColor;
            enemy.intensity = enemyIntensity;
        }

        static void Spot(Light l, Color color, float intensity, float range, float angle, float inner)
        {
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = inner;
        }

        Light Child(string name, LightType type, uint layers)
        {
            var t = transform.Find(name);
            var l = t != null ? t.GetComponent<Light>() : null;
            if (l == null)
            {
                l = new GameObject(name).AddComponent<Light>();
                l.transform.SetParent(transform, false);
            }
            l.type = type;
            l.shadows = LightShadows.None;
            l.renderingLayerMask = (int)layers;
            var data = l.GetUniversalAdditionalLightData();
            if (data != null) data.renderingLayers = layers;
            return l;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            var g = GameManager.Instance;
            var player = g != null ? g.Player : null;
            if (player == null || king == null) return;

            king.transform.position = player.FlatPos + Vector3.up * kingHeight;
            if (markedKing != player)
            {
                markedKing = player;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= KingLayer;
            }
            marked.RemoveWhere(e => e == null);
            foreach (var e in g.Enemies)
            {
                if (e == null || !marked.Add(e)) continue;
                foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= EnemyLayer;
            }

            var cam = g.Rig != null && g.Rig.Cam != null ? g.Rig.Cam : Camera.main;
            if (cam == null) return;
            // The key and rim keep their place on screen as the camera turns around him.
            Vector3 center = player.transform.position + Vector3.up * 1.1f;
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Aim(key, center - fwd * 3f + right * 2.6f + Vector3.up * 2.8f, center);
            Aim(rim, center + fwd * 3.2f - right * 1.2f + Vector3.up * 2.2f, center);
            // From the camera's upper right, ~40° high: every black piece on screen, near or far, shows its lit side and
            // its shaded side toward the camera (a three-quarter key), so the carving reads at any distance.
            Vector3 travel = fwd * 0.55f - right * 0.6f - Vector3.up * 0.75f;
            enemy.transform.rotation = Quaternion.LookRotation(travel.normalized);
        }

        static void Aim(Light l, Vector3 at, Vector3 target)
        {
            if (l != null) l.transform.SetPositionAndRotation(at, Quaternion.LookRotation(target - at));
        }
    }
}
