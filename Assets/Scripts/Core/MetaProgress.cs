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
            public string nameKo, nameEn;
            /// <summary>What a rank does, one line for the upgrade screen's detail panel (Korean, English).</summary>
            public string descKo, descEn;
            /// <summary>The upgrade's name in the chosen language (<see cref="Loc"/>).</summary>
            public string name => Loc.T(nameKo, nameEn);
            /// <summary>What a rank does, in the chosen language.</summary>
            public string desc => Loc.T(descKo, descEn);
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
            // perRank [제안 - 개발 기본값]: about 3× the doc's first values, so 5 / 15 / 25 purchases carry a weak bot
            // to about 8 / 15 / 20 minutes (balance plan §8).
            new Def { nameKo = "획득 경험치량", nameEn = "XP Gain",      maxRank = 5, perRank = 0.10f, costBase = 40, percent = true, descKo = "기물을 잡고 얻는 경험치가 늘어나 레벨이 더 빨리 오릅니다.", descEn = "Capturing pieces gives more XP, so you level up faster." },
            new Def { nameKo = "획득 코인량",   nameEn = "Coin Gain",    maxRank = 5, perRank = 0.10f, costBase = 50, percent = true, descKo = "무쌍이 끝날 때 받는 코인이 늘어납니다.", descEn = "Earn more Coins when a Musou run ends." },
            new Def { nameKo = "공격력",        nameEn = "Attack",       maxRank = 5, perRank = 0.15f, costBase = 50, percent = true, descKo = "킹의 공격 자체가 강해집니다. 직접 타격과 복제 타격의 피해에 곱해집니다.", descEn = "The King's own attacks hit harder. Multiplies direct and copied hits." },
            new Def { nameKo = "데미지",        nameEn = "Damage",       maxRank = 5, perRank = 0.15f, costBase = 50, percent = true, descKo = "모든 피해가 늘어납니다. 검기·폭발 같은 파생 피해에도 적용됩니다.", descEn = "All damage rises, derived damage like sword waves and blasts included." },
            new Def { nameKo = "공격 속도",     nameEn = "Attack Speed", maxRank = 5, perRank = 0.10f, costBase = 60, percent = true, descKo = "공격 동작이 빨라집니다.", descEn = "Attack motions get faster." },
            new Def { nameKo = "공격 범위",     nameEn = "Attack Range", maxRank = 5, perRank = 0.10f, costBase = 60, percent = true, descKo = "공격과 검기가 닿는 범위가 넓어집니다.", descEn = "Attacks and sword waves reach farther." },
            new Def { nameKo = "치명 확률",     nameEn = "Crit Chance",  maxRank = 5, perRank = 0.06f, costBase = 50, percent = true, descKo = "치명타가 터질 확률이 올라갑니다.", descEn = "Crits land more often." },
            new Def { nameKo = "치명 피해",     nameEn = "Crit Damage",  maxRank = 5, perRank = 0.25f, costBase = 50, percent = true, descKo = "치명타의 피해 배율이 올라갑니다.", descEn = "Crits hit with a bigger multiplier." },
            new Def { nameKo = "최대 체력",     nameEn = "Max HP",       maxRank = 5, perRank = 40f,   costBase = 40, descKo = "최대 체력이 늘어납니다.", descEn = "Raises Max HP." },
            new Def { nameKo = "방어력",        nameEn = "Defense",      maxRank = 5, perRank = 15f,   costBase = 40, descKo = "받는 피해가 줄어듭니다.", descEn = "Reduces damage taken." },
            new Def { nameKo = "체력 재생",     nameEn = "HP Regen",     maxRank = 5, perRank = 1.0f,  costBase = 50, descKo = "초마다 체력이 회복됩니다. 맞은 뒤 3초 동안은 멈춥니다.", descEn = "Regain HP every second. Pauses for 3 s after a hit." },
            new Def { nameKo = "이동 속도",     nameEn = "Move Speed",   maxRank = 3, perRank = 0.05f, costBase = 60, percent = true, descKo = "이동이 빨라집니다.", descEn = "Move faster." },
            new Def { nameKo = "리롤",          nameEn = "Reroll",       maxRank = 3, perRank = 1f,    costBase = 100, descKo = "아이템 카드를 다시 뽑는 리롤을 무쌍마다 1회 더 받습니다.", descEn = "One more item-card Reroll per Musou run." },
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

        public static int Rank(Upgrade u) => simulated != null ? simulated[(int)u]
            : Mathf.Clamp(PlayerPrefs.GetInt(Key + u, 0), 0, Defs[(int)u].maxRank);

        static int[] simulated;
        /// <summary>
        /// Balancing bot (<c>-botupgrades N</c>): the ranks become those of a player who has made <paramref name="purchases"/>
        /// purchases, always the cheapest next rank (ties in screen order), coins and rerolls left out. Nothing is saved.
        /// </summary>
        public static void Simulate(int purchases)
        {
            simulated = new int[Defs.Length];
            for (int n = 0; n < purchases; n++)
            {
                int best = -1, bestCost = int.MaxValue;
                for (int i = 0; i < Defs.Length; i++)
                {
                    if (i == (int)Upgrade.CoinGain || i == (int)Upgrade.Reroll || simulated[i] >= Defs[i].maxRank) continue;
                    int cost = Defs[i].costBase * (simulated[i] + 1);
                    if (cost < bestCost) { bestCost = cost; best = i; }
                }
                if (best < 0) break;
                simulated[best]++;
            }
        }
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

        /// <summary>A bonus as shown: "+16%", "+20", "+0.3/초" (English "+0.3/s").</summary>
        public static string Format(Upgrade u, int rank)
        {
            float v = Bonus(u, rank);
            if (u == Upgrade.HealthRegen) return Loc.En ? $"+{v:0.0}/s" : $"+{v:0.0}/초";
            if (u == Upgrade.Reroll) return Loc.En ? $"×{Mathf.RoundToInt(v)}" : $"{Mathf.RoundToInt(v)}회";
            return Defs[(int)u].percent ? $"+{Mathf.RoundToInt(v * 100f)}%" : $"+{Mathf.RoundToInt(v)}";
        }

        /// <summary>Coins earned per run × this (획득 코인량).</summary>
        public static float CoinMultiplier => 1f + Bonus(Upgrade.CoinGain, Rank(Upgrade.CoinGain));

        /// <summary>Item-card rerolls a 무쌍 run starts with (리롤: 0–3).</summary>
        public static int RerollsPerRun => Rank(Upgrade.Reroll);

        /// <summary>
        /// §15.1 coin rates [제안 - 개발 기본값]: per minute survived, per capture (lowered from 0.2: the 무쌍 hordes now
        /// give 6,000–10,000 captures a full run), per boss taken (queens and the 체스메가트론), and for a clear.
        /// </summary>
        public const float CoinsPerMinute = 12f, CoinsPerKill = 0.04f, CoinsPerBoss = 25f, CoinsForClear = 100f;

        /// <summary>
        /// Coins for a run that ended (death, clear, or left from the pause menu): floor(minutes × CoinsPerMinute +
        /// captures × CoinsPerKill + bosses × CoinsPerBoss + clear bonus) × the coin upgrade (rounded down). Added to the
        /// coins held and saved; returns the amount.
        /// </summary>
        public static int AwardRun(float secondsSurvived, int kills, int bosses, bool cleared)
        {
            float raw = secondsSurvived / 60f * CoinsPerMinute + kills * CoinsPerKill + bosses * CoinsPerBoss + (cleared ? CoinsForClear : 0f);
            int baseCoins = Mathf.FloorToInt(raw);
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
