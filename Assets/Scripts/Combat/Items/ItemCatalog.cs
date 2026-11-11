using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The 무쌍 mode's item pool (design doc king-musou-items v0.1) and its level-up / boss-chest roll.
    /// <para>
    /// Registration is split by tree: <c>ItemCatalog.Stat.cs</c> registers the 57 stat items; each tree adds its own file
    /// <c>ItemCatalog.&lt;Tree&gt;.cs</c> implementing one of the partial methods below
    /// (<c>static partial void RegisterSpeed(List&lt;Item&gt; list) { list.Add(Effect(...)); }</c>). An item is added only
    /// when its effect is fully implemented; an item whose <see cref="Item.effectId"/> has no factory in
    /// <see cref="EffectHub"/> is never offered.
    /// </para>
    /// Rules: one of each item, no limit on count; one keystone per run (none offered once one is held); one E skill slot
    /// (a new E skill replaces the held one, see <see cref="PlayerController.ApplyItem"/>).
    /// </summary>
    public static partial class ItemCatalog
    {
        static List<Item> all;

        /// <summary>Every registered 무쌍 item (stat items first, then each tree).</summary>
        public static IReadOnlyList<Item> All => all ??= Build();

        static partial void RegisterStats(List<Item> list);
        static partial void RegisterSpeed(List<Item> list);
        static partial void RegisterPower(List<Item> list);
        static partial void RegisterRange(List<Item> list);
        static partial void RegisterCrit(List<Item> list);
        static partial void RegisterSurvival(List<Item> list);
        static partial void RegisterSkills(List<Item> list);

        static List<Item> Build()
        {
            var list = new List<Item>();
            RegisterStats(list);
            RegisterSpeed(list);
            RegisterPower(list);
            RegisterRange(list);
            RegisterCrit(list);
            RegisterSurvival(list);
            RegisterSkills(list);
            var ids = new HashSet<string>();
            foreach (var it in list)
                if (!ids.Add(it.id)) Debug.LogError($"ItemCatalog: duplicate item id '{it.id}'");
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

        /// <summary>A stat item (two or more stat deltas).</summary>
        public static Item Stat(string id, string name, UpgradeGrade grade, params StatDelta[] deltas) =>
            new Item { id = id, name = name, grade = grade, kind = ItemKind.Stat, tree = ItemTree.None, effects = deltas };

        /// <summary>An effect item: <paramref name="effectId"/> must be registered with <see cref="EffectHub.Register"/>.</summary>
        /// <param name="kind">Effect, Keystone or ESkill.</param>
        /// <param name="requires">Extra offer condition (e.g. <c>p =&gt; !p.Has("ks_lightspeed")</c>).</param>
        /// <param name="deltas">Stat changes applied once on pick, besides the effect (usually none).</param>
        public static Item Effect(string id, string name, UpgradeGrade grade, ItemTree tree, string desc, ItemKind kind = ItemKind.Effect,
            System.Func<PlayerController, bool> requires = null, string effectId = null, params StatDelta[] deltas) =>
            new Item
            {
                id = id, name = name, grade = grade, kind = kind, tree = tree, desc = desc,
                effectId = effectId ?? id, requires = requires, effects = deltas ?? new StatDelta[0],
            };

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

        /// <summary>The player holds a keystone (none more are offered this run).</summary>
        public static bool HasKeystone(PlayerController p)
        {
            foreach (var it in p.Items) if (it.kind == ItemKind.Keystone) return true;
            return false;
        }

        /// <summary>Can be offered to <paramref name="p"/> now (one of each, one keystone, its effect exists, its condition holds).</summary>
        public static bool Offerable(Item it, PlayerController p)
        {
            if (p.Items.Contains(it)) return false;
            if (it.kind == ItemKind.Keystone && HasKeystone(p)) return false;
            if (it.effectId != null && !EffectHub.IsRegistered(it.effectId)) return false;
            if (it.requires != null && !it.requires(p)) return false;
            return true;
        }

        /// <summary>
        /// <paramref name="count"/> different items for a level-up (3) or a boss chest (5). Each card's grade is rolled by
        /// the time (§2.4), falling back to the nearest grade with something to offer. A chest has at least one epic or
        /// better; the first chest of a run (<paramref name="firstChest"/>) leads with a keystone card when one is left.
        /// One offer never holds two keystones or two E skills (two of them could be picked from a chest).
        /// </summary>
        public static List<Item> Roll(PlayerController p, float minutes, int count, bool chest, bool firstChest)
        {
            var offer = new List<Item>();
            var pool = new List<Item>();
            bool Fits(Item it) =>
                !offer.Contains(it) && Offerable(it, p) &&
                !(it.kind == ItemKind.Keystone && offer.Exists(o => o.kind == ItemKind.Keystone)) &&
                !(it.kind == ItemKind.ESkill && offer.Exists(o => o.kind == ItemKind.ESkill));

            if (chest && firstChest)
            {
                pool.Clear();
                foreach (var it in All) if (it.kind == ItemKind.Keystone && Fits(it)) pool.Add(it);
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
