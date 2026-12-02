using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 오버 드라이브 (light core; id ks_lightspeed): attack speed ×<see cref="SpeedMult"/> on top of every bonus; the light
    /// chain stays the King's own. The heavy stays usable. Hidden: from 250% attack speed clones join each hit
    /// (<see cref="LightspeedClones"/>).
    /// <para>Afterimages (the old 킹데비스탄): an unbroken streak of direct blows (none missed for <see cref="StreakTimeout"/> s)
    /// raises 1 / 2 / 3 ghosts at 3 / 6 / 12 blows, each copying the King's blow at <see cref="GhostShare"/> (Copy), cyan and
    /// magenta, a few hundredths of a second behind him (the Sandevistan trail, <see cref="SpeedFx"/>). 더 킹덤 multiplies
    /// them while time stands still (<see cref="GhostBonusMult"/>).</para>
    /// <para>Bullet mode (공전 탄환): the faster attack speed shortens the fire interval (<see cref="OrbitBullets"/> reads
    /// the attack speed), and every ghost adds one ghost round at <see cref="GhostShare"/> to each shot.</para>
    /// </summary>
    public sealed class LightspeedCrown : ItemEffect
    {
        public const string Key = "ks_lightspeed";
        public const float SpeedMult = 1.5f;
        public const float GhostShare = 0.3f, GhostSpacing = 0.05f, StreakTimeout = 1.5f;
        static readonly int[] StreakAt = { 3, 6, 12 };
        static readonly SpeedTree.GaugeLabels labels = SpeedTree.Labels("잔상", "Ghosts", 3);

        /// <summary>Multiplies the ghosts (더 킹덤 sets 2 while time stands still).</summary>
        public static int GhostBonusMult = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => GhostBonusMult = 1;

        int streak;
        float lastHit = -99f;

        /// <summary>Ghosts earned by the streak (0–3).</summary>
        int Tier
        {
            get
            {
                if (SpeedFx.KingClock - lastHit > StreakTimeout) return 0;
                int n = 0;
                while (n < StreakAt.Length && streak >= StreakAt[n]) n++;
                return n;
            }
        }

        /// <summary>Ghosts the held crown has earned now (0 without it), before 더 킹덤's multiplier.</summary>
        public static int GhostCount(PlayerController p)
        {
            var c = p != null ? p.Hub.Get<LightspeedCrown>() : null;
            return c != null ? c.Tier : 0;
        }

        /// <summary>Ghosts active now (the streak's × <see cref="GhostBonusMult"/>).</summary>
        public static int Count(PlayerController p) => GhostCount(p) * Mathf.Max(1, GhostBonusMult);

        /// <summary>The ghosts alternate cyan and magenta.</summary>
        public static Color Tint(int index) => index % 2 == 0 ? SpeedFx.GhostCyan : SpeedFx.GhostMagenta;

        public override void OnAcquire()
        {
            // Crowned: a cyan burst and a flash.
            SpeedFx.Flash(0.8f);
            P.Flash(SpeedFx.CyanFlash, 0.3f);
            Effects.Wave(P.FlatPos, 3f, SpeedFx.Cyan, 0.5f, 2);
            Effects.Sparks(SpeedTree.Chest(P), SpeedFx.Cyan, 20, 7f);
        }

        public override void OnRemove() => GhostBonusMult = 1;

        /// <summary>×<see cref="SpeedMult"/> on top of every additive attack-speed bonus.</summary>
        public override void ModifyStatsLate(PlayerStats s) => s.attackSpeed *= SpeedMult;

        /// <summary>The streak counts every own direct blow; the ghosts copy the melee ones (rounds get ghost rounds instead).</summary>
        public override void OnHit(HitContext h)
        {
            if (!SpeedTree.IsOwnBlow(h)) return;
            float now = SpeedFx.KingClock;
            streak = now - lastHit > StreakTimeout ? 1 : streak + 1;
            lastHit = now;
            if (h.sourceId == OrbitBullets.SourceId) return;
            int n = Count(P);
            if (n <= 0) return;
            float b = SpeedTree.CopyBase(P, h) * GhostShare;
            for (int i = 0; i < n; i++)
                SpeedFx.Echo(P, h.target, b, DamageKind.Copy, Key, h.direction, GhostSpacing * (i + 1), Tint(i));
        }

        public override void Tick(float dt)
        {
            if (streak > 0 && SpeedFx.KingClock - lastHit > StreakTimeout) streak = 0;
        }

        /// <summary>The afterimage streak: progress to the next ghost, shown while a streak runs.</summary>
        public override bool HudGauge(out float fill01, out string label, out Color color)
        {
            int tier = Tier;
            int next = tier < StreakAt.Length ? StreakAt[tier] : StreakAt[StreakAt.Length - 1];
            fill01 = tier >= StreakAt.Length ? 1f : Mathf.Clamp01(streak / (float)next);
            label = labels[tier];
            color = tier % 2 == 0 ? SpeedFx.Cyan : SpeedFx.Magenta;
            return streak > 0;
        }
    }
}
