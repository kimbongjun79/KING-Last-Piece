using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The King's stats. The classic 10-round game uses the defaults (the values the game was tuned with); the 무쌍 mode
    /// starts weaker and grows only through the items picked at every level-up (<see cref="ItemCatalog"/>). Item effects
    /// with conditions add to a per-frame copy of these (<see cref="PlayerController.EffectiveStats"/>).
    /// </summary>
    [System.Serializable]
    public class PlayerStats
    {
        public float maxHealth = 100f;
        public float maxStamina = 100f;
        /// <summary>Damage multiplier on the King's direct blows (items add to it).</summary>
        public float attackPower = 1f;
        /// <summary>Final damage bonus on every kind of damage, multiplied on top of the attack power (0.1 = +10%).</summary>
        public float damage;
        /// <summary>Attack animation speed (wind-up, swing and recovery all play faster).</summary>
        public float attackSpeed = 1f;
        /// <summary>Hit reach multiplier.</summary>
        public float attackRange = 1f;
        /// <summary>Flat armor: incoming damage × 100 / (100 + defense).</summary>
        public float defense;
        public int maxFlasks = 3;
        public float healAmount = 45f;
        public int maxDodges = 3;
        /// <summary>Roll charge refill speed multiplier.</summary>
        public float dodgeRecharge = 1f;
        /// <summary>Stamina cost cut for every attack, light and heavy (0.2 = 20% cheaper).</summary>
        public float attackCostCut;
        /// <summary>Chance a hit is critical, and the damage multiplier of a critical hit.</summary>
        public float critChance = 0.05f, critDamage = 1.5f;
        /// <summary>Walk / sprint speed multiplier, and stamina refill speed multiplier.</summary>
        public float moveSpeed = 1f, staminaRegen = 1f;
        /// <summary>Life steal ("흡혈"): health regained for every piece captured.</summary>
        public float lifeSteal;
        /// <summary>Multiplier on the stagger every blow deals.</summary>
        public float staggerPower = 1f;
        /// <summary>Health regained per second (paused for a few seconds after a blow; see PlayerController).</summary>
        public float healthRegen;
        /// <summary>Experience multiplier (1 = 100%).</summary>
        public float xpGain = 1f;
        /// <summary>The King's attack motion follows his power, speed and range (endless mode); classic keeps it fixed.</summary>
        public bool scalesMotion;
        /// <summary>Stamina gates attacks and sprinting (classic). Off in the 무쌍 mode: nothing costs stamina.</summary>
        public bool usesStamina = true;
        /// <summary>Healing flasks can be drunk (classic). Off in the 무쌍 mode (health regenerates instead).</summary>
        public bool usesFlasks = true;

        // Runtime multipliers for item effects (PlayerController reads them; ItemEffect.ModifyStats changes them).
        /// <summary>Charged heavy: seconds to charge × this (0.7 = 30% faster).</summary>
        public float heavyChargeTimeMult = 1f;
        /// <summary>Charged heavy: direct damage × this.</summary>
        public float heavyDamageMult = 1f;
        /// <summary>Charged heavy: rush length × this.</summary>
        public float heavyDashMult = 1f;
        /// <summary>The King's model (and body) scale.</summary>
        public float modelScale = 1f;

        public static PlayerStats Classic() => new PlayerStats();

        /// <summary>
        /// The 무쌍 mode's starting King (about 90% of the classic one): attack power 100%, speed 90%, range 90%, three
        /// rolls recharging at 90%, health regeneration instead of flasks, and no stamina.
        /// </summary>
        public static PlayerStats EndlessStart() => new PlayerStats
        {
            maxHealth = 100f,
            maxStamina = 100f,
            attackPower = 1f,
            damage = 0f,
            attackSpeed = 0.9f,
            attackRange = 0.9f,
            critChance = 0.05f,
            critDamage = 1.5f,
            scalesMotion = true,
            defense = 0f,
            maxFlasks = 0,
            healAmount = 0f,
            maxDodges = 3,
            dodgeRecharge = 0.9f,
            healthRegen = 0.3f,
            xpGain = 1f,
            usesStamina = false,
            usesFlasks = false,
        };

        /// <summary>
        /// How dynamic the attack motion is (lean, hop, squash, lunge, camera kick): 1.2 is the motion as tuned. In the
        /// endless mode it grows from 0.8 (the weak starting King) to 1.4 as attack power, speed and range are upgraded.
        /// </summary>
        public float Dynamism
        {
            get
            {
                if (!scalesMotion) return 1.2f;
                float p = Mathf.InverseLerp(0.7f, 1.7f, attackPower);
                float s = Mathf.InverseLerp(0.9f, 1.5f, attackSpeed);
                float r = Mathf.InverseLerp(0.7f, 1.3f, attackRange);
                return Mathf.Lerp(0.8f, 1.4f, (p + s + r) / 3f);
            }
        }

        public PlayerStats Clone() => (PlayerStats)MemberwiseClone();

        /// <summary>Copies every value into <paramref name="to"/> (no allocation, for the per-frame effective stats).</summary>
        public void CopyTo(PlayerStats to)
        {
            to.maxHealth = maxHealth; to.maxStamina = maxStamina;
            to.attackPower = attackPower; to.damage = damage; to.attackSpeed = attackSpeed; to.attackRange = attackRange;
            to.defense = defense; to.maxFlasks = maxFlasks; to.healAmount = healAmount;
            to.maxDodges = maxDodges; to.dodgeRecharge = dodgeRecharge; to.attackCostCut = attackCostCut;
            to.critChance = critChance; to.critDamage = critDamage; to.moveSpeed = moveSpeed; to.staminaRegen = staminaRegen;
            to.lifeSteal = lifeSteal; to.staggerPower = staggerPower; to.healthRegen = healthRegen; to.xpGain = xpGain;
            to.scalesMotion = scalesMotion; to.usesStamina = usesStamina; to.usesFlasks = usesFlasks;
            to.heavyChargeTimeMult = heavyChargeTimeMult; to.heavyDamageMult = heavyDamageMult; to.heavyDashMult = heavyDashMult;
            to.modelScale = modelScale;
        }

        /// <summary>Defense below zero (an item's drawback) makes hits hurt more: −30 → ×1.43, never past ×2.5.</summary>
        public float DamageTaken(float damage) => damage * 100f / Mathf.Max(40f, 100f + defense);

        /// <summary>What a direct blow is multiplied by: attack power × (1 + damage bonus).</summary>
        public float DamageMultiplier => attackPower * (1f + damage);
    }

    public enum UpgradeKind
    {
        Flask, HealAmount, AttackPower, Defense, MaxHealth, AttackRange, AttackSpeed, DodgeRecharge, MaxDodges, MaxStamina,
        AttackCost, CritChance, CritDamage, MoveSpeed, StaminaRegen, LifeSteal, StaggerPower, Damage, HealthRegen, XpGain,
    }

    /// <summary>How strong an item is (its total worth in points): the rarer the grade, the stronger the item.</summary>
    public enum UpgradeGrade { Common, Rare, Epic, Legendary }

    /// <summary>One stat an item changes, as a raw delta (0.05 = +5% attack power; negative: the item's drawback).</summary>
    public struct StatDelta
    {
        public UpgradeKind kind;
        public float amount;
        public StatDelta(UpgradeKind kind, float amount) { this.kind = kind; this.amount = amount; }
        public bool IsGain => amount >= 0f;
    }

    /// <summary>What an item is: stat deltas, an effect (EffectHub), a keystone (one per run) or the E skill (one slot).</summary>
    public enum ItemKind { Stat, Effect, Keystone, ESkill }

    /// <summary>The build route an item belongs to (stat items: None).</summary>
    public enum ItemTree { None, Speed, Power, Range, Crit, Survival, Skill }

    /// <summary>An item: stat deltas and/or an effect (<see cref="effectId"/> made by <see cref="EffectHub"/>), and its grade.</summary>
    public class Item
    {
        public string id, name;
        public UpgradeGrade grade;
        public ItemKind kind;
        public ItemTree tree;
        /// <summary>Stat changes applied once when picked (may be empty).</summary>
        public StatDelta[] effects = new StatDelta[0];
        /// <summary>Effect created on the player when picked (<see cref="EffectHub.Register"/>); null for stat items.</summary>
        public string effectId;
        /// <summary>Extra offer condition (e.g. hidden while another item is held); null: always.</summary>
        public System.Func<PlayerController, bool> requires;
        /// <summary>What an effect item does (shown on its card).</summary>
        public string desc;
        /// <summary>Not a plain stat item: its card shows <see cref="desc"/>.</summary>
        public bool IsSpecial => kind != ItemKind.Stat;
        public string GradeName => Upgrades.GradeName(grade);
        Texture2D icon;
        bool iconLoaded;
        /// <summary>The item's picture (Resources/ItemIcons/&lt;id&gt;), null if there is none.</summary>
        public Texture2D Icon
        {
            get
            {
                if (!iconLoaded) { iconLoaded = true; icon = Resources.Load<Texture2D>("ItemIcons/" + id); }
                return icon;
            }
        }
    }

    /// <summary>
    /// Stat definitions for items: names, the 1-point value of each stat (design doc §2.1, used for the ▲ arrows), floors
    /// and how a value is shown. Level-up choices: three cards keep one; a boss chest five cards keep two
    /// (<see cref="ItemCatalog.Roll"/> picks them).
    /// </summary>
    public static class Upgrades
    {
        public const int Offered = 3, Picks = 1;
        /// <summary>A boss chest: five offered, two kept.</summary>
        public const int BossOffered = 5, BossPicks = 2;

        public struct UpgradeDef
        {
            public string title;
            public float step;     // one point (1P) of this stat
            public float cap;      // ∞ when uncapped
            public float floor;    // lowest a drawback can take it
            public bool percent;   // shown as a percentage (multiplier stats)
            public bool whole;     // whole numbers (flasks, charges)
            public string desc;    // what it does (the pause menu's stats tab)
        }

        static readonly float Inf = float.PositiveInfinity;

        static readonly Dictionary<UpgradeKind, UpgradeDef> defs = new Dictionary<UpgradeKind, UpgradeDef>
        {
            { UpgradeKind.AttackPower,   new UpgradeDef { title = "공격력",        step = 0.05f, cap = Inf, floor = 0.3f,  percent = true, desc = "킹이 직접 휘두르는 공격(약공격·강공격·E 스킬과 그 복제)의 피해 배율. 아이템 파생 피해에는 곱해지지 않습니다." } },
            { UpgradeKind.Damage,        new UpgradeDef { title = "데미지",        step = 0.05f, cap = Inf, floor = -0.5f, percent = true, desc = "모든 피해(직접·복제·파생)에 곱해지는 최종 피해 증가. 음수가 되면 피해가 줄어듭니다." } },
            { UpgradeKind.AttackSpeed,   new UpgradeDef { title = "공격 속도",     step = 0.05f, cap = Inf, floor = 0.4f,  percent = true, desc = "공격 동작(준비·휘두르기·회복) 속도. 상한 없음. 강공격 차징 시간에는 영향이 없습니다." } },
            { UpgradeKind.AttackRange,   new UpgradeDef { title = "공격 범위",     step = 0.07f, cap = Inf, floor = 0.5f,  percent = true, desc = "공격이 닿는 거리와 크기. 상한 없음." } },
            { UpgradeKind.CritChance,    new UpgradeDef { title = "치명타 확률",   step = 0.06f, cap = Inf, floor = 0f,    percent = true, desc = "공격이 치명타가 될 확률. 상한 없음 (100%면 모든 공격이 치명타)." } },
            { UpgradeKind.CritDamage,    new UpgradeDef { title = "치명타 피해",   step = 0.25f, cap = Inf, floor = 1.2f,  percent = true, desc = "치명타의 피해 배율. 기본 150%, 최저 120%." } },
            { UpgradeKind.StaggerPower,  new UpgradeDef { title = "경직 피해",     step = 0.1f,  cap = Inf, floor = 0.5f,  percent = true, desc = "공격이 적의 경직도를 깎는 양. 경직도가 다 깎인 적은 기절해 움직이지 못합니다." } },
            { UpgradeKind.MaxHealth,     new UpgradeDef { title = "최대 체력",     step = 10f,   cap = Inf, floor = 30f,   desc = "최대 체력. 늘어난 만큼 바로 회복됩니다." } },
            { UpgradeKind.Defense,       new UpgradeDef { title = "방어력",        step = 8f,    cap = Inf, floor = -60f,  desc = "받는 피해 = 피해 × 100 / (100 + 방어력). 음수가 되면 받는 피해가 늘어납니다 (−30이면 약 1.4배)." } },
            { UpgradeKind.HealthRegen,   new UpgradeDef { title = "체력 재생",     step = 0.2f,  cap = Inf, floor = 0f,    desc = "초당 회복하는 체력. 피해를 받으면 3초간 멈춥니다." } },
            { UpgradeKind.XpGain,        new UpgradeDef { title = "경험치 획득",   step = 0.1f,  cap = Inf, floor = 0.1f,  percent = true, desc = "기물을 잡을 때 얻는 경험치 배율." } },
            { UpgradeKind.HealAmount,    new UpgradeDef { title = "회복약 회복량", step = 4f,    cap = Inf, floor = 5f,    desc = "회복약 하나가 회복하는 체력." } },
            { UpgradeKind.Flask,         new UpgradeDef { title = "회복약 획득",   step = 1f,    cap = Inf, floor = 1f,    whole = true, desc = "회복약을 바로 얻습니다. 가질 수 있는 수(기본 3개)를 넘으면 그 이상은 버려집니다." } },
            { UpgradeKind.LifeSteal,     new UpgradeDef { title = "흡혈",          step = 1.5f,  cap = Inf, floor = 0f,    desc = "기물을 잡을 때마다 흡혈 수치만큼 체력 회복 (흡혈 5면 처치마다 5)." } },
            { UpgradeKind.MoveSpeed,     new UpgradeDef { title = "이동 속도",     step = 0.1f,  cap = Inf, floor = 0.7f,  percent = true, desc = "걷기·달리기 속도." } },
            { UpgradeKind.DodgeRecharge, new UpgradeDef { title = "회피 충전 속도", step = 0.2f, cap = Inf, floor = 0.3f,  percent = true, desc = "회피 횟수가 다시 차는 속도." } },
            { UpgradeKind.MaxDodges,     new UpgradeDef { title = "회피 횟수",     step = 1f,    cap = Inf, floor = 1f,    whole = true, desc = "연달아 쓸 수 있는 회피(무적 구르기) 수." } },
            { UpgradeKind.MaxStamina,    new UpgradeDef { title = "최대 기력",     step = 15f,   cap = Inf, floor = 30f,   desc = "최대 기력. 공격·강공격·달리기에 쓰입니다." } },
            { UpgradeKind.StaminaRegen,  new UpgradeDef { title = "기력 회복 속도", step = 0.2f, cap = Inf, floor = 0.5f,  percent = true, desc = "기력이 다시 차는 속도." } },
            { UpgradeKind.AttackCost,    new UpgradeDef { title = "공격 기력 절약", step = 0.08f, cap = Inf, floor = 0f,   percent = true, desc = "일반공격의 기력 소모와 강공격 차징 중 초당 기력 소모 감소. 강공격은 최소 차징만큼의 기력이 있어야 모으기 시작합니다." } },
        };

        public static UpgradeDef Def(UpgradeKind k) => defs[k];

        static readonly string[] GradeNames = { "일반", "희귀", "영웅", "전설" };
        public static string GradeName(UpgradeGrade g) => GradeNames[(int)g];

        public static float Current(PlayerStats s, UpgradeKind k) => k switch
        {
            UpgradeKind.Flask => s.maxFlasks,
            UpgradeKind.HealAmount => s.healAmount,
            UpgradeKind.AttackPower => s.attackPower,
            UpgradeKind.Defense => s.defense,
            UpgradeKind.MaxHealth => s.maxHealth,
            UpgradeKind.AttackRange => s.attackRange,
            UpgradeKind.AttackSpeed => s.attackSpeed,
            UpgradeKind.DodgeRecharge => s.dodgeRecharge,
            UpgradeKind.MaxDodges => s.maxDodges,
            UpgradeKind.AttackCost => s.attackCostCut,
            UpgradeKind.CritChance => s.critChance,
            UpgradeKind.CritDamage => s.critDamage,
            UpgradeKind.MoveSpeed => s.moveSpeed,
            UpgradeKind.StaminaRegen => s.staminaRegen,
            UpgradeKind.LifeSteal => s.lifeSteal,
            UpgradeKind.StaggerPower => s.staggerPower,
            UpgradeKind.Damage => s.damage,
            UpgradeKind.HealthRegen => s.healthRegen,
            UpgradeKind.XpGain => s.xpGain,
            _ => s.maxStamina,
        };

        static void Set(PlayerStats s, UpgradeKind k, float v)
        {
            switch (k)
            {
                case UpgradeKind.Flask: s.maxFlasks = Mathf.RoundToInt(v); break;
                case UpgradeKind.HealAmount: s.healAmount = v; break;
                case UpgradeKind.AttackPower: s.attackPower = v; break;
                case UpgradeKind.Defense: s.defense = v; break;
                case UpgradeKind.MaxHealth: s.maxHealth = v; break;
                case UpgradeKind.AttackRange: s.attackRange = v; break;
                case UpgradeKind.AttackSpeed: s.attackSpeed = v; break;
                case UpgradeKind.DodgeRecharge: s.dodgeRecharge = v; break;
                case UpgradeKind.MaxDodges: s.maxDodges = Mathf.RoundToInt(v); break;
                case UpgradeKind.MaxStamina: s.maxStamina = v; break;
                case UpgradeKind.AttackCost: s.attackCostCut = v; break;
                case UpgradeKind.CritChance: s.critChance = v; break;
                case UpgradeKind.CritDamage: s.critDamage = v; break;
                case UpgradeKind.MoveSpeed: s.moveSpeed = v; break;
                case UpgradeKind.StaminaRegen: s.staminaRegen = v; break;
                case UpgradeKind.LifeSteal: s.lifeSteal = v; break;
                case UpgradeKind.StaggerPower: s.staggerPower = v; break;
                case UpgradeKind.Damage: s.damage = v; break;
                case UpgradeKind.HealthRegen: s.healthRegen = v; break;
                case UpgradeKind.XpGain: s.xpGain = v; break;
            }
        }

        /// <summary>Where one delta takes the stat, kept between the stat's floor and cap.</summary>
        public static float After(PlayerStats s, StatDelta fx)
        {
            var d = Def(fx.kind);
            float now = Current(s, fx.kind), next = now + fx.amount;
            // A gain never lowers a stat already past its cap; a drawback never raises one below its floor.
            return fx.amount >= 0f ? Mathf.Max(now, Mathf.Min(d.cap, next)) : Mathf.Min(now, Mathf.Max(d.floor, next));
        }

        /// <summary>Worth offering: not held yet (every item once), and for a stat item one of its gains still has room under its cap.</summary>
        public static bool Useful(PlayerStats s, Item item, IList<Item> owned = null)
        {
            if (owned != null && owned.Contains(item)) return false;
            if (item.IsSpecial) return true;
            foreach (var fx in item.effects)
                if (fx.amount > 0f && Current(s, fx.kind) < Def(fx.kind).cap - 0.0001f) return true;
            return false;
        }

        public static void Apply(PlayerStats s, Item item)
        {
            // Flask effects are potions handed over (PlayerController.ApplyItem), not a bigger flask belt.
            foreach (var fx in item.effects) if (fx.kind != UpgradeKind.Flask) Set(s, fx.kind, After(s, fx));
        }

        /// <summary>"▲▲" / "▼" for the delta: one arrow per point (§2.1), at least one.</summary>
        public static string Arrows(StatDelta fx)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(fx.amount) / Def(fx.kind).step), 1, 9);
            return new string(fx.amount >= 0f ? '▲' : '▼', n);
        }

        /// <summary>A stat's value as shown: "85%" / "3" / "1.5%" / "0.3/초".</summary>
        public static string Format(UpgradeKind k, float v)
        {
            var d = Def(k);
            if (k == UpgradeKind.HealthRegen) return $"{v:0.0#}/초";
            if (k == UpgradeKind.LifeSteal) return Mathf.Abs(v - Mathf.Round(v)) > 0.05f ? $"{v:0.0}" : Mathf.RoundToInt(v).ToString();
            if (!d.percent) return Mathf.RoundToInt(v).ToString();
            float pct = v * 100f;
            return Mathf.Abs(pct - Mathf.Round(pct)) > 0.05f ? $"{pct:0.0}%" : $"{Mathf.RoundToInt(pct)}%";
        }

        /// <summary>"85% → 95%" preview of one delta of an item.</summary>
        public static string Preview(PlayerStats s, StatDelta fx) => fx.kind == UpgradeKind.Flask ? $"+{Mathf.RoundToInt(fx.amount)}개"
            : $"{Format(fx.kind, Current(s, fx.kind))} → {Format(fx.kind, After(s, fx))}";
    }
}
