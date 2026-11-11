using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 mode's progress between runs (design doc §15, PlayerPrefs): the coins earned at the end of every run and the
    /// king upgrades (킹 강화) bought with them on the title. The stat ranks are added to the starting King
    /// (<see cref="PlayerStats.EndlessStart"/>) when a run begins, and 리롤 gives item-card rerolls per run; the normal
    /// mode never reads them.
    /// </summary>
    public static class MetaProgress
    {
        const string Key = "KLP.Musou.Meta.";

        /// <summary>The king upgrades, in the order of the upgrade screen.</summary>
        public enum Upgrade { XpGain, CoinGain, AttackPower, Damage, AttackSpeed, AttackRange, CritChance, CritDamage, MaxHealth, Defense, HealthRegen, MoveSpeed, Reroll }

        public struct Def
        {
            public string name;
            /// <summary>What a rank does, one line for the upgrade screen's detail panel.</summary>
            public string desc;
            public int maxRank;
            /// <summary>Bonus per rank (0.08 = +8%; flat for health, defense and regeneration).</summary>
            public float perRank;
            /// <summary>Rank n costs costBase · n coins.</summary>
            public int costBase;
            public bool percent;
        }

        /// <summary>§15.2 table (values and costs are the doc's development defaults).</summary>
        public static readonly Def[] Defs =
        {
            new Def { name = "획득 경험치량", maxRank = 5, perRank = 0.08f, costBase = 40, percent = true, desc = "기물을 잡고 얻는 경험치가 늘어나 레벨이 더 빨리 오릅니다." },
            new Def { name = "획득 코인량",   maxRank = 5, perRank = 0.10f, costBase = 50, percent = true, desc = "무쌍이 끝날 때 받는 코인이 늘어납니다." },
            new Def { name = "공격력",        maxRank = 5, perRank = 0.05f, costBase = 50, percent = true, desc = "킹의 공격 자체가 강해집니다. 직접 타격과 복제 타격의 피해에 곱해집니다." },
            new Def { name = "데미지",        maxRank = 5, perRank = 0.05f, costBase = 50, percent = true, desc = "모든 피해가 늘어납니다. 검기·폭발 같은 파생 피해에도 적용됩니다." },
            new Def { name = "공격 속도",     maxRank = 5, perRank = 0.04f, costBase = 60, percent = true, desc = "공격 동작이 빨라집니다." },
            new Def { name = "공격 범위",     maxRank = 5, perRank = 0.05f, costBase = 60, percent = true, desc = "공격과 검기가 닿는 범위가 넓어집니다." },
            new Def { name = "치명 확률",     maxRank = 5, perRank = 0.03f, costBase = 50, percent = true, desc = "치명타가 터질 확률이 올라갑니다." },
            new Def { name = "치명 피해",     maxRank = 5, perRank = 0.10f, costBase = 50, percent = true, desc = "치명타의 피해 배율이 올라갑니다." },
            new Def { name = "최대 체력",     maxRank = 5, perRank = 10f,   costBase = 40, desc = "최대 체력이 늘어납니다." },
            new Def { name = "방어력",        maxRank = 5, perRank = 4f,    costBase = 40, desc = "받는 피해가 줄어듭니다." },
            new Def { name = "체력 재생",     maxRank = 5, perRank = 0.1f,  costBase = 50, desc = "초마다 체력이 회복됩니다. 맞은 뒤 3초 동안은 멈춥니다." },
            new Def { name = "이동 속도",     maxRank = 3, perRank = 0.04f, costBase = 60, percent = true, desc = "이동이 빨라집니다." },
            new Def { name = "리롤",          maxRank = 3, perRank = 1f,    costBase = 100, desc = "아이템 카드를 다시 뽑는 리롤을 무쌍마다 1회 더 받습니다." },
        };

        static Texture2D[] icons;
        /// <summary>The upgrade's picture (Resources/UpgradeIcons/&lt;enum name&gt;), null if missing.</summary>
        public static Texture2D Icon(Upgrade u)
        {
            icons ??= new Texture2D[Defs.Length];
            int i = (int)u;
            if (icons[i] == null) icons[i] = Resources.Load<Texture2D>("UpgradeIcons/" + u);
            return icons[i];
        }

        public static int Count => Defs.Length;

        /// <summary>Coins held.</summary>
        public static int Coins
        {
            get => PlayerPrefs.GetInt(Key + "Coins", 0);
            private set => PlayerPrefs.SetInt(Key + "Coins", Mathf.Max(0, value));
        }

        public static int Rank(Upgrade u) => Mathf.Clamp(PlayerPrefs.GetInt(Key + u, 0), 0, Defs[(int)u].maxRank);
        public static bool Maxed(Upgrade u) => Rank(u) >= Defs[(int)u].maxRank;
        /// <summary>Coins for the next rank (−1 when maxed): costBase × the rank being bought.</summary>
        public static int Cost(Upgrade u) => Maxed(u) ? -1 : Defs[(int)u].costBase * (Rank(u) + 1);
        public static bool CanBuy(Upgrade u) => !Maxed(u) && Coins >= Cost(u);

        /// <summary>Buys the next rank of <paramref name="u"/>; false when maxed or short of coins.</summary>
        public static bool Buy(Upgrade u)
        {
            if (!CanBuy(u)) return false;
            Coins -= Cost(u);
            PlayerPrefs.SetInt(Key + u, Rank(u) + 1);
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>The total bonus at <paramref name="rank"/>.</summary>
        public static float Bonus(Upgrade u, int rank) => Defs[(int)u].perRank * rank;

        /// <summary>A bonus as shown: "+16%", "+20", "+0.3/초".</summary>
        public static string Format(Upgrade u, int rank)
        {
            float v = Bonus(u, rank);
            if (u == Upgrade.HealthRegen) return $"+{v:0.0}/초";
            if (u == Upgrade.Reroll) return $"{Mathf.RoundToInt(v)}회";
            return Defs[(int)u].percent ? $"+{Mathf.RoundToInt(v * 100f)}%" : $"+{Mathf.RoundToInt(v)}";
        }

        /// <summary>Coins earned per run × this (획득 코인량).</summary>
        public static float CoinMultiplier => 1f + Bonus(Upgrade.CoinGain, Rank(Upgrade.CoinGain));

        /// <summary>Item-card rerolls a 무쌍 run starts with (리롤: 0–3).</summary>
        public static int RerollsPerRun => Rank(Upgrade.Reroll);

        /// <summary>
        /// §15.1: coins for a finished run (death or clear) = floor(minutes survived × 10 + captures × 0.2) × the coin
        /// upgrade (rounded down). Added to the coins held and saved; returns the amount.
        /// </summary>
        public static int AwardRun(float secondsSurvived, int kills)
        {
            int baseCoins = Mathf.FloorToInt(secondsSurvived / 60f * 10f + kills * 0.2f);
            int coins = Mathf.FloorToInt(baseCoins * CoinMultiplier + 0.0001f);
            Coins += coins;
            PlayerPrefs.Save();
            return coins;
        }

        /// <summary>The starting King of a 무쌍 run with the bought ranks added (returns <paramref name="s"/>).</summary>
        public static PlayerStats Apply(PlayerStats s)
        {
            s.xpGain += Bonus(Upgrade.XpGain, Rank(Upgrade.XpGain));
            s.attackPower += Bonus(Upgrade.AttackPower, Rank(Upgrade.AttackPower));
            s.damage += Bonus(Upgrade.Damage, Rank(Upgrade.Damage));
            s.attackSpeed += Bonus(Upgrade.AttackSpeed, Rank(Upgrade.AttackSpeed));
            s.attackRange += Bonus(Upgrade.AttackRange, Rank(Upgrade.AttackRange));
            s.critChance += Bonus(Upgrade.CritChance, Rank(Upgrade.CritChance));
            s.critDamage += Bonus(Upgrade.CritDamage, Rank(Upgrade.CritDamage));
            s.maxHealth += Bonus(Upgrade.MaxHealth, Rank(Upgrade.MaxHealth));
            s.defense += Bonus(Upgrade.Defense, Rank(Upgrade.Defense));
            s.healthRegen += Bonus(Upgrade.HealthRegen, Rank(Upgrade.HealthRegen));
            s.moveSpeed += Bonus(Upgrade.MoveSpeed, Rank(Upgrade.MoveSpeed));
            return s;
        }
    }
}
