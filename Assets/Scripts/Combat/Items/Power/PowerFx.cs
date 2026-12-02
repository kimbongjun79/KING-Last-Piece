using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Shared look and helpers of the heavy route (design doc §5.1, §5.2): the charge colour tiers and
    /// <see cref="RushWatch"/> (where and when a heavy rush lands its cut). No electricity here: lightning belongs to
    /// 벽력일섬 and to 연쇄 번개 (<see cref="LightningFx"/>).
    /// </summary>
    public static class PowerFx
    {
        // Charge tiers (§5.2): orange → red → dark crimson. Fixed colours keep the controller's material cache bounded.
        public static readonly Color Orange = new Color(1f, 0.36f, 0.06f);
        public static readonly Color Red = new Color(1f, 0.08f, 0.04f);
        // Deep blood-red hue; existing emissive materials retain its HDR glow.
        public static readonly Color Crimson = new Color(0.48f, 0.012f, 0.035f);

        /// <summary>Charge step: orange at step 1, red at step 2, dark crimson at step 3.</summary>
        public static Color Tier(int step) => step >= 3 ? Crimson : step == 2 ? Red : Orange;

        /// <summary>The same as a cached delegate (for <see cref="PlayerController.ChargeTint"/>; compared on removal).</summary>
        public static readonly System.Func<int, Color> TierFunc = Tier;
    }

    /// <summary>
    /// Follows one heavy rush from its release to its cut (where the dash stops and the X lands), on the controller's own
    /// attack clock: <see cref="Begin"/> at OnHeavyRelease, <see cref="Tick"/> every frame returns true once at the cut.
    /// </summary>
    public sealed class RushWatch
    {
        public bool Active { get; private set; }
        public Vector3 From { get; private set; }
        public Vector3 Direction { get; private set; }
        /// <summary>Where the King stands at the cut (this frame's motion included).</summary>
        public Vector3 VisualEnd { get; private set; }
        float visualClock, cutAt;

        /// <param name="def">The heavy's attack (from OnAttackStart).</param>
        public void Begin(AttackDef def, HeavyInfo hv)
        {
            From = hv.from;
            Direction = hv.direction;
            visualClock = 0f;
            cutAt = CutTime(def);
            Active = true;
        }

        public void Cancel() => Active = false;

        /// <summary>
        /// True the frame the rush reaches its cut, read from the controller's attack clock (the rush's movement can run at
        /// a different rate than the attack speed). Stays pending while no attack plays.
        /// </summary>
        public bool Tick(PlayerController p)
        {
            if (!Active || p.CurrentAttack == null) return false;
            float previous = visualClock;
            visualClock = p.StateTime;
            if (visualClock < cutAt) return false;
            // Effects tick before root motion: include this frame's motion only in the visual endpoint.
            VisualEnd = p.FlatPos;
            var attack = p.CurrentAttack;
            if (attack.pierce)
            {
                foreach (var move in attack.moves)
                {
                    float a = PoseTrack.Curve(move.ease, (previous - move.start) / (move.end - move.start));
                    float b = PoseTrack.Curve(move.ease, (visualClock - move.start) / (move.end - move.start));
                    VisualEnd += p.transform.forward * (move.distance * p.RushLengthMult * (b - a));
                }
                float half = GameManager.PlayableHalf;
                VisualEnd = new Vector3(Mathf.Clamp(VisualEnd.x, -half, half), 0f, Mathf.Clamp(VisualEnd.z, -half, half));
            }
            Active = false;
            return true;
        }

        /// <summary>The first striking (not marking) window of the attack: the cut.</summary>
        static float CutTime(AttackDef def)
        {
            if (def == null || def.hits == null || def.hits.Length == 0) return 0.25f;
            foreach (var w in def.hits)
                if (!w.mark) return w.start;
            return def.hits[def.hits.Length - 1].end;
        }
    }
}
