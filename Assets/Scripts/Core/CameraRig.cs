using UnityEngine;

namespace KingLastPiece
{
    /// <summary>Third-person orbit camera with souls-style lock-on framing and screen shake.</summary>
    [DefaultExecutionOrder(200)]
    public class CameraRig : MonoBehaviour
    {
        const float Distance = 7.2f;
        // 무쌍 range pull-back: from 150% range, +45% distance per +100% range, up to 400%.
        const float RangeZoomFrom = 1.5f, RangeZoomPerRange = 0.45f, RangeZoomSpan = 2.5f;
        const float TitleYaw = 14f, TitlePitch = 23f, TitleDistance = 8.8f;
        static readonly Vector3 TitleFocusOffset = new Vector3(-3.0f, -0.2f, 0.8f);
        // 무쌍 title (the chess club): across the board from the west edge toward the portrait wall; the King stands at the right.
        static readonly Vector3 ClubTitlePos = new Vector3(-11.5f, 3.3f, -1.0f), ClubTitleLookAt = new Vector3(0f, 2.0f, 0.2f);

        public Camera Cam { get; private set; }
        public Vector3 FlatForward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        public Vector3 FlatRight => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

        PlayerController player;
        float yaw, pitch = 22f, shake, kick, surge, surgeTarget, baseFov = -1f, rangeZoom = 1f;
        Vector3 focus;

        public void Init(Camera cam, PlayerController p)
        {
            Cam = cam;
            player = p;
            Snap();
        }

        public void Snap()
        {
            yaw = player.transform.eulerAngles.y;
            pitch = 22f;
            focus = player.transform.position + Vector3.up * 1.5f;
        }

        public void Shake(float amount) => shake = Mathf.Max(shake, amount);

        /// <summary>Brief zoom-in punch for big impacts (0..1).</summary>
        public void Kick(float amount) => kick = Mathf.Max(kick, amount);

        /// <summary>Speed rush: the view widens toward <paramref name="amount"/> (0..1) while it's called, then eases back.</summary>
        public void Surge(float amount) => surgeTarget = Mathf.Max(surgeTarget, amount);

        /// <summary>Fixed camera used by automated captures.</summary>
        public bool UseOverride { get; set; }
        public Vector3 OverridePosition { get; set; }
        public Vector3 OverrideLookAt { get; set; }

        void LateUpdate()
        {
            if (player == null) return;
            if (UseOverride)
            {
                transform.SetPositionAndRotation(OverridePosition, Quaternion.LookRotation(OverrideLookAt - OverridePosition));
                return;
            }
            float dt = Time.unscaledDeltaTime;
            var game = GameManager.Instance;
            var state = game != null ? game.State : GameManager.GameState.Title;

            // The 무쌍 title shows its own scene, the chess club: a fixed view across the board toward the portrait wall.
            if (state == GameManager.GameState.Title && game != null && game.IsEndless)
            {
                transform.SetPositionAndRotation(ClubTitlePos, Quaternion.LookRotation(ClubTitleLookAt - ClubTitlePos));
                return;
            }
            bool playing = state == GameManager.GameState.Playing && !game.Paused;

            var lockT = player.LockTarget;
            if (lockT != null)
            {
                Vector3 to = lockT.FlatPos - player.FlatPos;
                if (to.sqrMagnitude > 0.01f)
                {
                    float targetYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-8f * dt));
                }
                pitch = Mathf.Lerp(pitch, 24f, 1f - Mathf.Exp(-4f * dt));
            }
            else if (playing)
            {
                Vector2 look = GameInput.Look;
                yaw += look.x;
                pitch = Mathf.Clamp(pitch - look.y, 4f, 65f);
            }
            else if (state == GameManager.GameState.Victory)
            {
                yaw += 8f * dt;
            }
            else if (state == GameManager.GameState.Title)
            {
                // A fixed low view of the checkmate scene, the King off to the right of the menu.
                yaw = TitleYaw;
                pitch = TitlePitch;
            }

            // 무쌍: the camera pulls back as the attack range (§6.1, from 150%) or the King's own size grows.
            float zoomTarget = 1f;
            if (game != null && game.IsEndless && state != GameManager.GameState.Title)
            {
                float range = player.EffectiveStats.attackRange;
                zoomTarget = Mathf.Max(1f + RangeZoomPerRange * Mathf.Clamp(range - RangeZoomFrom, 0f, RangeZoomSpan),
                                       1f + 0.5f * Mathf.Max(0f, player.ModelScale - 1f));
            }
            rangeZoom = Mathf.Lerp(rangeZoom, zoomTarget, 1f - Mathf.Exp(-1.5f * dt));

            Vector3 focusTarget = player.transform.position + Vector3.up * (1.5f * rangeZoom);
            if (state == GameManager.GameState.Title)
                focusTarget += Quaternion.Euler(0f, yaw, 0f) * TitleFocusOffset;
            focus = Vector3.Lerp(focus, focusTarget, 1f - Mathf.Exp(-12f * dt));
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pos = focus - rot * Vector3.forward * (state == GameManager.GameState.Title ? TitleDistance : Distance * rangeZoom);

            if (lockT != null)
            {
                Vector3 lookAt = Vector3.Lerp(focus, lockT.transform.position + Vector3.up * 1.0f, 0.3f);
                rot = Quaternion.LookRotation(lookAt - pos);
            }

            shake = Mathf.MoveTowards(shake, 0f, dt * 1.6f);
            if (baseFov < 0f) baseFov = Cam.fieldOfView;
            kick = Mathf.MoveTowards(kick, 0f, dt * 3.5f);
            surge = Mathf.Lerp(surge, surgeTarget, 1f - Mathf.Exp(-22f * dt));
            surgeTarget = Mathf.MoveTowards(surgeTarget, 0f, dt * 3f);
            Cam.fieldOfView = baseFov - 9f * kick * kick + 9f * surge;
            Vector3 offset = shake > 0f ? Random.insideUnitSphere * (shake * 0.35f) : Vector3.zero;
            transform.SetPositionAndRotation(pos + offset, rot);
        }
    }
}
