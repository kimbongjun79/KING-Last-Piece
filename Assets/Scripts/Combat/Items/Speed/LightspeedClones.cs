using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 오버 드라이브's clones (무쌍): the attack speed the King's own body can no longer show is shown by copies of him.
    /// From 250% attack speed every hit of the King's light chain is joined by clones that
    /// flash-step around the piece he strikes, one after another, each frozen mid-cut from another angle than his own
    /// (on the overhead chop: a right-to-left sweep and a diagonal from the upper left) with a light stroke along its own
    /// trajectory and a streak of the dash. 1 clone at 250%, one more per 100% (up to 4 at 550%). From two clones on,
    /// single clones keep cutting the pieces nearby between the hits while the chain runs. Every clone cut deals Copy
    /// damage around the piece it cuts. The crown's motion blur lives in <see cref="SpeedFx"/>.
    /// </summary>
    public sealed class LightspeedClones : MonoBehaviour
    {
        struct Stop
        {
            public float at;
            public Vector3 from, position, target;
            public Quaternion facing;
            public int cut;
        }

        static BodyPose P(float tilt = 0f, float heading = 0f, float spin = 0f, float lift = 0f, float squash = 0f) =>
            BodyPose.P(tilt, heading, spin, 0f, lift, squash);

        // Frozen mid-cut poses; the strokes follow the same cuts (ArcPoint).
        static readonly BodyPose[] Cuts =
        {
            P(tilt: 72f, squash: 0.1f),                              // 0 overhead chop
            P(tilt: 60f, heading: -60f, spin: -50f, lift: 0.06f),    // 1 right → left
            P(tilt: 72f, heading: 30f, spin: 30f, squash: 0.08f),    // 2 upper left → lower right
            P(tilt: 74f, squash: 0.12f),                             // 3 thrust
            P(tilt: 60f, heading: 60f, spin: 50f, lift: 0.06f),      // 4 left → right
            P(tilt: 72f, heading: -30f, spin: -30f, squash: 0.08f),  // 5 upper right → lower left
        };
        /// <summary>The clones' cuts for each hit of the chain (other angles than the King's own move), by step, wrapping.</summary>
        static readonly int[][] StepCuts =
        {
            new[] { 1, 2, 3, 4 },   // King: overhead chop
            new[] { 0, 5, 3, 2 },   // King: whip R→L
            new[] { 0, 2, 5, 3 },   // King: whip L→R
            new[] { 1, 4, 0, 2 },   // King: thrust
            new[] { 2, 5, 0, 3 },   // King: spin
            new[] { 1, 4, 2, 5 },   // King: meteor
        };
        /// <summary>Sides the clones strike from, degrees around the piece from the King's own line.</summary>
        static readonly float[] Sides = { -65f, 60f, -25f, 85f, 20f };

        /// <summary>The crown's clone colour: the speed tree's pale cyan, a little brighter than the plain speed blur.</summary>
        static readonly Color CloneColor = new Color(0.85f, 1.5f, 1.7f, 0.8f);
        const int MaxClones = 4;
        const float StopGap = 0.035f, StandOff = 1.3f, StopLife = 0.55f, DashLife = 0.3f;
        /// <summary>Between the hits: one clone cut every this many seconds (÷ √attack speed), until this long after the last hit.</summary>
        const float BetweenEvery = 0.16f, BetweenLinger = 0.5f;
        /// <summary>Each clone cut: Copy damage to every piece within <see cref="CutRadius"/> of the piece it cuts (× attack power).</summary>
        public const float CloneDamage = 4f, CutRadius = 1.3f;

        readonly List<Stop> pending = new List<Stop>();
        readonly List<MeshFilter> scan = new List<MeshFilter>();
        PlayerController player;
        Transform kingBody, scratchRoot, scratchBody;
        float lastStep = -99f, nextBetween;

        /// <summary>오버 드라이브 is held.</summary>
        public static bool Active(PlayerController p) => p != null && p.Has(LightspeedCrown.Key);

        /// <summary>Clones per hit at <paramref name="attackSpeed"/> (1 = 100%): 0 below 250%, then one more per 100%, at most 4.</summary>
        public static int Clones(float attackSpeed) => attackSpeed < 2.5f ? 0 : Mathf.Min(MaxClones, 1 + Mathf.FloorToInt(attackSpeed - 2.5f + 0.0001f));

        void Awake()
        {
            scratchRoot = new GameObject("Clone Pose").transform;
            scratchRoot.SetParent(transform, false);
            scratchBody = new GameObject("Body").transform;
            scratchBody.SetParent(scratchRoot, false);
        }

        void Update()
        {
            var g = GameManager.Instance;
            var p = g != null ? g.Player : null;
            if (p != player) Attach(p);
            if (player == null || kingBody == null || !g.MusouItems || g.State != GameManager.GameState.Playing || player.IsDead)
            {
                pending.Clear();
                return;
            }
            float now = SpeedFx.KingClock;
            float speed = Mathf.Max(1f, player.EffectiveStats.attackSpeed);
            if (Active(player) && Clones(speed) >= 2 && now - lastStep < BetweenLinger && now >= nextBetween)
            {
                nextBetween = now + BetweenEvery / Mathf.Sqrt(speed);
                Vector3 target = RandomPiece(player.FlatPos);
                Vector3 side = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                pending.Add(new Stop
                {
                    at = now, from = player.FlatPos, position = target + side * StandOff, target = target,
                    facing = Quaternion.LookRotation(-side, Vector3.up), cut = Random.Range(0, Cuts.Length),
                });
            }
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].at > now) continue;
                Play(pending[i]);
                pending.RemoveAt(i--);
            }
        }

        void Attach(PlayerController p)
        {
            if (player != null) player.OnComboStep -= Stepped;
            player = p;
            kingBody = p != null ? p.transform.Find("Body") : null;
            pending.Clear();
            if (p != null) p.OnComboStep += Stepped;
        }

        /// <summary>A light hit of the chain: schedule the clones around the piece it strikes.</summary>
        void Stepped(int step, int length)
        {
            if (!Active(player)) return;
            float speed = Mathf.Max(1f, player.EffectiveStats.attackSpeed);
            int n = Clones(speed);
            if (n <= 0) return;
            Vector3 king = player.FlatPos;
            Vector3 target = Target(king);
            Vector3 back = king - target;
            back.y = 0f;
            if (back.sqrMagnitude < 0.01f) back = -player.transform.forward;
            back.Normalize();
            float now = SpeedFx.KingClock;
            lastStep = now;
            nextBetween = now + 0.12f / Mathf.Sqrt(speed);
            var cuts = StepCuts[(step - 1) % StepCuts.Length];
            Vector3 from = king;
            for (int k = 0; k < n; k++)
            {
                Vector3 side = Quaternion.Euler(0f, Sides[k % Sides.Length], 0f) * back;
                Vector3 pos = target + side * StandOff;
                pending.Add(new Stop
                {
                    at = now + StopGap * (k + 1) / Mathf.Sqrt(speed),
                    from = from, position = pos, target = target, facing = Quaternion.LookRotation(-side, Vector3.up), cut = cuts[k % cuts.Length],
                });
                from = pos;
            }
        }

        /// <summary>A random living piece within reach of the King, else a point beside him.</summary>
        Vector3 RandomPiece(Vector3 king)
        {
            var g = GameManager.Instance;
            float reach = 4f * Mathf.Max(1f, player.AttackRange);
            int seen = 0;
            Vector3 result = king + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * 1.6f;
            foreach (var e in g.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                if ((e.FlatPos - king).sqrMagnitude > reach * reach) continue;
                if (Random.Range(0, ++seen) == 0) result = e.FlatPos;
            }
            result.y = 0f;
            return result;
        }

        /// <summary>The nearest living piece within reach ahead of the King, else a point just in front of him.</summary>
        Vector3 Target(Vector3 king)
        {
            var g = GameManager.Instance;
            Vector3 fwd = player.transform.forward;
            float best = 4.5f * Mathf.Max(1f, player.AttackRange);
            Vector3 result = king + fwd * 1.6f;
            foreach (var e in g.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - king;
                to.y = 0f;
                float d = to.magnitude;
                if (d < best && Vector3.Dot(to, fwd) > -0.2f * d) { best = d; result = e.FlatPos; }
            }
            result.y = 0f;
            return result;
        }

        void Play(Stop s)
        {
            Vector3 groundY = new Vector3(0f, player.transform.position.y, 0f);
            // The dash streak: faint clones leaning into the run from the last stop.
            Vector3 run = s.position - s.from;
            run.y = 0f;
            if (run.sqrMagnitude > 0.04f)
            {
                var runFacing = Quaternion.LookRotation(run.normalized, Vector3.up);
                var faint = CloneColor;
                for (int i = 1; i <= 3; i++)
                {
                    faint.a = 0.12f * i;
                    Pose(s.from + run * (i / 4f) + groundY, runFacing, P(tilt: 34f), faint, DashLife);
                }
            }
            Pose(s.position + groundY, s.facing, Cuts[s.cut], CloneColor, StopLife);
            Slash(s.position, s.facing, s.cut);
            Strike(s);
        }

        /// <summary>The clone's cut lands: Copy damage to every piece within reach of the piece it cuts.</summary>
        void Strike(Stop s)
        {
            var g = GameManager.Instance;
            Vector3 dir = s.facing * Vector3.forward;
            for (int i = g.Enemies.Count - 1; i >= 0; i--)
            {
                var e = g.Enemies[i];
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - s.target;
                to.y = 0f;
                if (to.magnitude > CutRadius + e.Radius) continue;
                if (player.DealDamage(e, CloneDamage, DamageKind.Copy, "lightspeed_clone", dir) > 0f)
                    e.Flash(new Color(CloneColor.r, CloneColor.g, CloneColor.b), 0.04f);
            }
        }

        // ---------------------------------------------------------------- the clones' slashes (NamuFX, one per trajectory)

        struct CutSlash
        {
            public SlashFxKind kind;
            public float height, yaw, roll;
            public bool mirror;
        }

        // Same conventions as the King's own windows / cues; indices match Cuts.
        static readonly CutSlash[] Slashes =
        {
            new CutSlash { kind = SlashFxKind.SlashBVertical, height = 1.5f, roll = 180f },               // 0 overhead chop
            new CutSlash { kind = SlashFxKind.SlashB, height = 1.2f, yaw = 180f, mirror = true },         // 1 right → left
            new CutSlash { kind = SlashFxKind.SlashBVertical, height = 1.5f, roll = 135f },               // 2 upper left → lower right
            new CutSlash { kind = SlashFxKind.SlashC, height = 1.0f },                                    // 3 thrust
            new CutSlash { kind = SlashFxKind.SlashB, height = 1.2f },                                    // 4 left → right
            new CutSlash { kind = SlashFxKind.SlashBVertical, height = 1.5f, roll = 225f },               // 5 upper right → lower left
        };

        /// <summary>A light authored slash along the clone's own cut: smaller, shorter and dimmer than the King's.</summary>
        void Slash(Vector3 at, Quaternion facing, int cut)
        {
            var s = Slashes[cut];
            Vfx.Slash(s.kind, at + Vector3.up * s.height, facing * Quaternion.Euler(0f, s.yaw, s.roll),
                0.95f, new Color(CloneColor.r, CloneColor.g, CloneColor.b), s.mirror, 0.5f, 0.7f);
        }

        /// <summary>An afterimage of the King's meshes with his body posed as <paramref name="pose"/>, standing at <paramref name="at"/>.</summary>
        void Pose(Vector3 at, Quaternion facing, BodyPose pose, Color color, float life)
        {
            scratchRoot.SetPositionAndRotation(at, facing);
            scratchRoot.localScale = player.transform.localScale;
            pose.Apply(scratchBody, PlayerController.CenterHeight, PlayerController.BaseRadius);
            Matrix4x4 posed = scratchBody.localToWorldMatrix * kingBody.worldToLocalMatrix;
            kingBody.GetComponentsInChildren(false, scan);
            foreach (var mf in scan)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || !r.enabled) continue;
                AfterimageFx.Add(mf.sharedMesh, posed * mf.transform.localToWorldMatrix, color, life);
            }
        }

        void OnDestroy()
        {
            if (player != null) player.OnComboStep -= Stepped;
        }
    }
}
