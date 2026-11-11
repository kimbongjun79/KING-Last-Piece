using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Shared look and helpers of the power / heavy tree (design doc §5.1, §5.2): the charge colour tiers, red lightning,
    /// the rush's lane, and <see cref="RushWatch"/> (where and when a heavy rush lands its cut).
    /// </summary>
    public static class PowerFx
    {
        // Charge tiers (§5.2): white → gold → red. Fixed colours only: the controller caches one material per colour.
        public static readonly Color TierWhite = Vfx.Accent;
        public static readonly Color TierGold = new Color(1f, 0.76f, 0.22f);
        public static readonly Color TierRed = new Color(1f, 0.2f, 0.1f);
        /// <summary>Overcharge's lightning (hotter than the full-charge red).</summary>
        public static readonly Color Lightning = new Color(1f, 0.28f, 0.22f);

        /// <summary>Charge step (0 below the minimum … 3 full) → its colour: white up to the minimum, gold at half, red at full.</summary>
        public static Color Tier(int step) => step >= 3 ? TierRed : step == 2 ? TierGold : TierWhite;

        /// <summary>The same as a cached delegate (for <see cref="PlayerController.ChargeTint"/>; compared on removal).</summary>
        public static readonly System.Func<int, Color> TierFunc = Tier;

        /// <summary>Half-width of the heavy rush's lane with the King's attack range.</summary>
        public static float LaneHalfWidth(PlayerController p) => Balance.D.player.heavyPathWidth * p.EffectiveStats.attackRange;

        /// <summary>
        /// A jagged bolt from <paramref name="a"/> to <paramref name="b"/>: thin emissive segments that flicker out in
        /// <paramref name="life"/> seconds.
        /// </summary>
        public static void Bolt(Vector3 a, Vector3 b, Color color, int segments = 5, float jitter = 0.25f, float life = 0.09f)
        {
            var mat = MaterialLib.Emissive(color, 5f);
            Vector3 prev = a;
            for (int i = 1; i <= segments; i++)
            {
                Vector3 next = Vector3.Lerp(a, b, (float)i / segments);
                if (i < segments) next += Random.insideUnitSphere * jitter;
                Vector3 d = next - prev;
                float len = d.magnitude;
                if (len > 0.001f)
                {
                    var t = PieceFactory.Part(PrimitiveType.Cube, null, (prev + next) * 0.5f, new Vector3(0.035f, 0.035f, len + 0.02f), mat,
                        Quaternion.LookRotation(d).eulerAngles);
                    t.gameObject.AddComponent<FadeSink>().life = life;
                }
                prev = next;
            }
        }

        /// <summary>Red lightning crackling around the King (overcharge).</summary>
        public static void Crackle(PlayerController p, int bolts)
        {
            Vector3 c = p.transform.position + Vector3.up * 1.0f * p.ModelScale;
            for (int i = 0; i < bolts; i++)
            {
                Vector3 from = c + Random.insideUnitSphere * 0.5f * p.ModelScale;
                Vector3 to = p.FlatPos + Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * Random.Range(0.6f, 1.3f) * p.ModelScale
                             + Vector3.up * Random.Range(0.05f, 1.8f) * p.ModelScale;
                Bolt(from, to, Lightning, 4, 0.18f * p.ModelScale);
            }
        }
    }

    /// <summary>
    /// Follows one heavy rush from its release to its cut (where the dash stops and the X lands), on the King's own attack
    /// clock: <see cref="Begin"/> at OnHeavyRelease, <see cref="Tick"/> every frame returns true once at the cut.
    /// </summary>
    public sealed class RushWatch
    {
        public bool Active { get; private set; }
        public Vector3 From { get; private set; }
        public Vector3 Direction { get; private set; }
        public float Charge { get; private set; }
        public bool Full { get; private set; }
        public bool FollowUp { get; private set; }
        float clock, cutAt;

        /// <param name="def">The heavy's attack (from OnAttackStart).</param>
        public void Begin(AttackDef def, HeavyInfo hv)
        {
            From = hv.from;
            Direction = hv.direction;
            Charge = hv.charge;
            Full = hv.full;
            FollowUp = hv.followUp;
            clock = 0f;
            cutAt = CutTime(def);
            Active = true;
        }

        public void Cancel() => Active = false;

        /// <summary>True the frame the rush reaches its cut (the King stands at the end of the lane).</summary>
        public bool Tick(float dt, PlayerController p)
        {
            if (!Active) return false;
            clock += dt * p.EffectiveStats.attackSpeed;   // the attack plays at attack speed
            if (clock < cutAt) return false;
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
