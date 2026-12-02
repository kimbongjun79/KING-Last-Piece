using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>The attack button a core item reshapes (one core per button).</summary>
    public enum CoreButton { None, Light, Heavy }

    /// <summary>
    /// The 무쌍 mode's item pool (design doc king-musou-item-rework v0.4 §14): 66 items — 27 effect items (heavy 6, light 10,
    /// shared 7, E skills 4) and 39 stat items — and the level-up / boss-chest roll.
    /// <para>
    /// Registration is split by role: <c>ItemCatalog.Heavy.cs</c>, <c>ItemCatalog.Light.cs</c>, <c>ItemCatalog.Shared.cs</c>,
    /// <c>ItemCatalog.Skills.cs</c> and <c>ItemCatalog.Stat.cs</c> each implement one partial method below; the offer
    /// conditions live in <c>ItemCatalog.Exclusive.cs</c>. An item whose <see cref="Item.effectId"/> has no factory in
    /// <see cref="EffectHub"/> is never offered.
    /// </para>
    /// Rules: one of each item. Button cores are held one per button: one heavy core (벽력일섬 / 대지 폭발) and one light core
    /// (검무 / 오버 드라이브). 공전 탄환 is a core too but takes no button: it is offered only in (and always leads) the first
    /// level-up of a run. One E skill slot (a new E skill replaces the held one, see <see cref="PlayerController.ApplyItem"/>).
    /// The first boss chest leads with a core for a button still without one.
    /// </summary>
    public static partial class ItemCatalog
    {
        // Grade and stat shorthands for the registration files.
        const UpgradeGrade C = UpgradeGrade.Common, R = UpgradeGrade.Rare, H = UpgradeGrade.Epic, L = UpgradeGrade.Legendary;
        const UpgradeKind Pow = UpgradeKind.AttackPower, Dmg = UpgradeKind.Damage, Spd = UpgradeKind.AttackSpeed, Rng = UpgradeKind.AttackRange,
            CrC = UpgradeKind.CritChance, CrD = UpgradeKind.CritDamage, Hp = UpgradeKind.MaxHealth, Def = UpgradeKind.Defense,
            Reg = UpgradeKind.HealthRegen, Mv = UpgradeKind.MoveSpeed, DRc = UpgradeKind.DodgeRecharge, Dg = UpgradeKind.MaxDodges,
            Xp = UpgradeKind.XpGain;

        /// <summary>The size of the approved pool (design doc v0.4 §14: 27 effect items + 39 stat items).</summary>
        public const int PoolSize = 66;

        static List<Item> all;
        static readonly Dictionary<string, CoreButton> cores = new Dictionary<string, CoreButton>();

        /// <summary>Every registered 무쌍 item (heavy, light, shared, the E skills, then the stat items).</summary>
        public static IReadOnlyList<Item> All => all ??= Build();

        static partial void RegisterHeavy(List<Item> list);
        static partial void RegisterLight(List<Item> list);
        static partial void RegisterShared(List<Item> list);
        static partial void RegisterSkills(List<Item> list);
        static partial void RegisterStats(List<Item> list);

        static List<Item> Build()
        {
            var list = new List<Item>();
            RegisterHeavy(list);
            RegisterLight(list);
            RegisterShared(list);
            RegisterSkills(list);
            RegisterStats(list);
            var ids = new HashSet<string>();
            foreach (var it in list)
                if (!ids.Add(it.id)) Debug.LogError($"ItemCatalog: duplicate item id '{it.id}'");
            if (list.Count != PoolSize) Debug.LogError($"ItemCatalog: {list.Count} items registered, the approved pool is {PoolSize}");
            return list;
        }

        /// <summary>The item with <paramref name="id"/>, or null.</summary>
        public static Item Find(string id)
        {
            foreach (var it in All) if (it.id == id) return it;
            return null;
        }

        // ---------------------------------------------------------------- builders (for the registration files)

        /// <summary>A raw stat change: <c>D(UpgradeKind.AttackPower, 0.05f)</c> is +5% attack power.</summary>
        public static StatDelta D(UpgradeKind kind, float amount) => new StatDelta(kind, amount);

        /// <summary>A plain stat item: its deltas, nothing else. <paramref name="name"/> Korean, <paramref name="nameEn"/> English.</summary>
        public static Item Stat(string id, string name, string nameEn, UpgradeGrade grade, params StatDelta[] deltas) =>
            new Item { id = id, nameKo = name, nameEn = nameEn, grade = grade, kind = ItemKind.Stat, tree = ItemTree.None, effects = deltas };

        /// <summary>
        /// A stat item with extra behaviour: its deltas plus the effect registered under its id (StatEffects.cs).
        /// <paramref name="desc"/> / <paramref name="descEn"/> are the card line for that behaviour (Korean / English);
        /// null keeps it hidden (a plain-looking card).
        /// </summary>
        public static Item StatEffect(string id, string name, string nameEn, UpgradeGrade grade, string desc, string descEn,
            params StatDelta[] deltas) =>
            new Item
            {
                id = id, nameKo = name, nameEn = nameEn, grade = grade, kind = ItemKind.Stat, tree = ItemTree.None,
                descKo = desc, descEn = descEn, effectId = id, effects = deltas ?? new StatDelta[0],
            };

        /// <summary>An effect item: <paramref name="effectId"/> must be registered with <see cref="EffectHub.Register"/>.</summary>
        /// <param name="name">Korean name; <paramref name="nameEn"/> the English one.</param>
        /// <param name="desc">Korean card text; <paramref name="descEn"/> the English one.</param>
        /// <param name="kind">Effect, Keystone (a button core: register it with <see cref="Core"/>) or ESkill.</param>
        /// <param name="requires">Extra offer condition (e.g. <c>BulletMode</c>).</param>
        /// <param name="deltas">Stat changes applied once on pick, besides the effect (usually none).</param>
        public static Item Effect(string id, string name, string nameEn, UpgradeGrade grade, ItemTree tree, string desc, string descEn,
            ItemKind kind = ItemKind.Effect, System.Func<PlayerController, bool> requires = null, string effectId = null,
            params StatDelta[] deltas) =>
            new Item
            {
                id = id, nameKo = name, nameEn = nameEn, grade = grade, kind = kind, tree = tree, descKo = desc, descEn = descEn,
                effectId = effectId ?? id, requires = requires, effects = deltas ?? new StatDelta[0],
            };

        /// <summary>A core item of <paramref name="button"/> (kind <see cref="ItemKind.Keystone"/>).</summary>
        static Item Core(CoreButton button, string id, string name, string nameEn, UpgradeGrade grade, ItemTree tree, string desc,
            string descEn, System.Func<PlayerController, bool> requires = null)
        {
            cores[id] = button;
            return Effect(id, name, nameEn, grade, tree, desc, descEn, ItemKind.Keystone, requires);
        }

        // ---------------------------------------------------------------- cores

        /// <summary>The button <paramref name="it"/> is the core of (None for every other item, 공전 탄환 included).</summary>
        public static CoreButton CoreOf(Item it)
        {
            if (it == null || it.kind != ItemKind.Keystone) return CoreButton.None;
            _ = All;
            return cores.TryGetValue(it.id, out var b) ? b : CoreButton.None;
        }

        /// <summary><paramref name="p"/> holds a core for <paramref name="button"/>.</summary>
        public static bool HoldsCore(PlayerController p, CoreButton button)
        {
            if (p == null || button == CoreButton.None) return false;
            foreach (var it in p.Items) if (CoreOf(it) == button) return true;
            return false;
        }

        // ---------------------------------------------------------------- roll

        /// <summary>Grade weights (common, rare, epic, legendary) at <paramref name="minutes"/> into the run (§2.4).</summary>
        public static Vector4 GradeWeights(float minutes) =>
            minutes < 6f ? new Vector4(55f, 32f, 11f, 2f)
            : minutes < 13f ? new Vector4(35f, 38f, 21f, 6f)
            : new Vector4(20f, 38f, 30f, 12f);

        public static UpgradeGrade RollGrade(float minutes)
        {
            var w = GradeWeights(minutes);
            float r = Random.value * (w.x + w.y + w.z + w.w);
            if ((r -= w.w) < 0f) return UpgradeGrade.Legendary;
            if ((r -= w.z) < 0f) return UpgradeGrade.Epic;
            if ((r -= w.y) < 0f) return UpgradeGrade.Rare;
            return UpgradeGrade.Common;
        }

        /// <summary>
        /// Can be held by <paramref name="p"/> now: not held, its effect exists, its condition holds
        /// (<c>ItemCatalog.Exclusive.cs</c>), and a button core only while its button has none.
        /// </summary>
        public static bool Offerable(Item it, PlayerController p)
        {
            if (it == null || p == null || p.Items.Contains(it)) return false;
            if (it.effectId != null && !EffectHub.IsRegistered(it.effectId)) return false;
            if (HoldsCore(p, CoreOf(it))) return false;
            if (it.requires != null && !it.requires(p)) return false;
            return true;
        }

        /// <summary>
        /// <paramref name="count"/> different items for a level-up (3) or a boss chest (5). Each card's grade is rolled by
        /// the time (§2.4), falling back to the nearest grade with something to offer. A chest has at least one epic or
        /// better. 공전 탄환 is an ordinary legendary card. The first chest of a run (<paramref name="firstChest"/>) leads
        /// with a core for a button still without one. One offer never holds two cores of the same button or two E skills.
        /// </summary>
        public static List<Item> Roll(PlayerController p, float minutes, int count, bool chest, bool firstChest)
        {
            var offer = new List<Item>();
            var pool = new List<Item>();
            bool Fits(Item it)
            {
                if (offer.Contains(it) || !Offerable(it, p)) return false;
                var button = CoreOf(it);
                if (button != CoreButton.None && offer.Exists(o => CoreOf(o) == button)) return false;
                return !(it.kind == ItemKind.ESkill && offer.Exists(o => o.kind == ItemKind.ESkill));
            }

            if (chest && firstChest)
            {
                foreach (var it in All) if (CoreOf(it) != CoreButton.None && Fits(it)) pool.Add(it);
                if (pool.Count > 0) offer.Add(pool[Random.Range(0, pool.Count)]);
            }
            while (offer.Count < count)
            {
                var grade = RollGrade(minutes);
                bool needEpic = chest && !offer.Exists(o => o.grade >= UpgradeGrade.Epic);
                if (needEpic && grade < UpgradeGrade.Epic) grade = UpgradeGrade.Epic;
                Item pick = null;
                // The rolled grade first, then the nearest others (a chest's guaranteed card looks upward first).
                for (int dist = 0; dist < 4 && pick == null; dist++)
                    foreach (int sign in needEpic ? new[] { 1, -1 } : new[] { -1, 1 })
                    {
                        int g = (int)grade + dist * sign;
                        if (g < 0 || g > 3 || pick != null) continue;
                        pool.Clear();
                        foreach (var it in All) if ((int)it.grade == g && Fits(it)) pool.Add(it);
                        if (pool.Count > 0) pick = pool[Random.Range(0, pool.Count)];
                    }
                if (pick == null) break;
                offer.Add(pick);
            }
            return offer;
        }
    }
}
