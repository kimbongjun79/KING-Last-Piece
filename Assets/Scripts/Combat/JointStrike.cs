using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 협동 공격 (normal mode and the training ground): when a knight, bishop or rook takes its turn with its single attack
    /// (a rook's ram, a bishop's charge, a knight's capture leap — never a Dark chain, a slam or an escape) while a piece of
    /// another of those kinds is free, it may call a joint strike (<see cref="Chance"/>, at most every
    /// <see cref="Cooldown"/> s — its own cooldown beside the pieces' own): it holds its square for up to
    /// <see cref="GatherTime"/> s while the others whose own turn is due within <see cref="SyncWindow"/> s reach theirs,
    /// then they all strike so every blow reaches the King at the same moment, after a longer wind-up (the slowest one's
    /// plus <see cref="ExtraWindup"/>); the knight lands where its squares overlap the rook's and bishop's lines least
    /// (still taking the King's square). Nobody came: it attacks alone. Any two or all three kinds: rook + bishop +
    /// knight, rook + bishop, rook + knight, bishop + knight. All values [제안 - 개발 기본값].
    /// </summary>
    public static class JointStrike
    {
        /// <summary>A partner's own turn must be due within this many seconds to join.</summary>
        public const float SyncWindow = 2f;
        /// <summary>Added to the slowest partner's wind-up: the joint warning lasts longer than any single one.</summary>
        public const float ExtraWindup = 0.6f;
        /// <summary>Seconds between joint strikes; after a roll that doesn't strike, the next try waits <see cref="RetryDelay"/>.</summary>
        public const float Cooldown = 15f, RetryDelay = 3f;
        /// <summary>Share of the chances (a turn taken with partners ready) that become a joint strike.</summary>
        public const float Chance = 0.4f;
        /// <summary>How long the caller holds its square for partners to come into place.</summary>
        public const float GatherTime = 1.5f;

        static float readyAt, gatherUntil;
        static EnemyBase gathering;
        static readonly List<EnemyBase> crew = new List<EnemyBase>(3);
        static readonly HashSet<Vector2Int> struck = new HashSet<Vector2Int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { readyAt = 0f; gathering = null; }

        /// <summary>
        /// Called by a knight, bishop or rook about to take its turn with its single attack, every frame it would. True: it
        /// is holding for its partners or went into the joint strike (its attack started); false: it attacks on its own.
        /// </summary>
        public static bool TryLead(EnemyBase leader)
        {
            var g = GameManager.Instance;
            if (g == null || g.IsEndless || leader.IsBoss) return false;
            // A gathering whose caller stopped asking (it moved off its square, was struck…) is over.
            if (gathering != null && (gathering.IsDead || Time.time > gatherUntil + 0.25f)) gathering = null;
            if (gathering != null && gathering != leader) return false;
            if (gathering == null)
            {
                if (Time.time < readyAt || Candidates(leader) == 0) return false;
                if (Random.value >= Chance)
                {
                    readyAt = Time.time + RetryDelay;
                    return false;
                }
                gathering = leader;
                gatherUntil = Time.time + GatherTime;
            }

            crew.Clear();
            crew.Add(leader);
            foreach (var e in g.Enemies)
                if (e != null && e != leader && !e.IsBoss && e.JointReady && !Has(e.Type)) crew.Add(e);
            // Wait until every kind that could come is in place, or the time is up.
            if (crew.Count - 1 < Candidates(leader) && Time.time < gatherUntil) return true;
            gathering = null;
            if (crew.Count < 2)
            {
                readyAt = Time.time + RetryDelay;
                return false;
            }
            readyAt = Time.time + Cooldown;

            // Lines first (rook, bishop), the knight last: it lands where their lines are not.
            crew.Sort((a, b) => Order(a.Type).CompareTo(Order(b.Type)));
            // Every blow lands at one moment: the slowest wind-up plus travel, plus the extra warning.
            float land = 0f;
            foreach (var e in crew) land = Mathf.Max(land, e.JointWindup + e.JointTravel);
            land += ExtraWindup;
            struck.Clear();
            foreach (var e in crew) e.StartJoint(land - e.JointTravel, struck);
            Sfx.Play("QUEEN_Check_Slam", leader.transform.position);
            return true;
        }

        /// <summary>How many other kinds (of knight, bishop, rook) have a free piece that could join <paramref name="leader"/>.</summary>
        static int Candidates(EnemyBase leader)
        {
            var g = GameManager.Instance;
            bool k = false, b = false, r = false;
            foreach (var e in g.Enemies)
            {
                if (e == null || e == leader || e.IsBoss || e.Type == leader.Type || !e.JointCandidate) continue;
                if (e.Type == PieceType.Knight) k = true;
                else if (e.Type == PieceType.Bishop) b = true;
                else if (e.Type == PieceType.Rook) r = true;
            }
            return (k ? 1 : 0) + (b ? 1 : 0) + (r ? 1 : 0);
        }

        static bool Has(PieceType t)
        {
            foreach (var e in crew) if (e.Type == t) return true;
            return false;
        }

        static int Order(PieceType t) => t == PieceType.Rook ? 0 : t == PieceType.Bishop ? 1 : 2;
    }
}
