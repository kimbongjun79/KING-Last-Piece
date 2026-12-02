using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>
        /// The 39 stat items (design doc v0.4 §14.2; no presentation of their own). Five carry extra behaviour registered
        /// under their id in <c>StatEffects.cs</c>: 카운터!, 질풍검, 철갑 망치, 연금술사의 저울, and 기다란 화약통's hidden
        /// explosion boost (<see cref="ItemExplosions"/>).
        /// </summary>
        static partial void RegisterStats(List<Item> list)
        {
            list.AddRange(new[]
            {
                // Common (2P)
                // 낡은 방패: the common grade's only defense item [제안 - 개발 기본값].
                Stat("s_old_shield", "낡은 방패", "Worn Shield", C, D(Def, 16f), D(Hp, 20f)),
                // Crit chance on the common and rare stat items trimmed ~20% [제안 - 개발 기본값].
                Stat("s_sharp_lens", "날 선 렌즈", "Keen Lens", C, D(CrC, 0.16f), D(CrD, 0.3f)),
                Stat("s_sharp_powder", "날 선 화약", "Keen Powder", C, D(Dmg, 0.1f), D(CrC, 0.05f), D(CrD, 0.3f)),
                Stat("s_wet_lens", "젖은 렌즈", "Wet Lens", C, D(CrC, 0.32f), D(Dmg, -0.05f)),
                Stat("s_burning_whetstone", "불타는 숫돌", "Burning Whetstone", C, D(Pow, 0.12f), D(Dmg, 0.1f)),
                Stat("s_swordsman_charm", "검객의 부적", "Swordsman's Charm", C, D(Pow, 0.1f), D(Spd, 0.06f), D(CrC, 0.04f)),
                Stat("s_pilgrim_charm", "순례자의 부적", "Pilgrim's Charm", C, D(Hp, 20f), D(Reg, 0.2f), D(Mv, 0.1f)),
                Stat("s_light_pole", "가벼운 창자루", "Light Shaft", C, D(Rng, 0.1f), D(Spd, 0.15f)),
                Stat("s_rusty_whetstone", "녹슨 숫돌", "Rusty Whetstone", C, D(Pow, 0.4f), D(Spd, -0.1f)),
                Stat("s_light_boots", "가벼운 장화", "Light Boots", C, D(DRc, 0.4f), D(Mv, 0.15f)),
                Stat("s_piercing_book", "꿰뚫는 책", "Piercing Tome", C, D(Xp, 0.1f), D(CrC, 0.12f), D(CrD, 0.2f)),
                Stat("s_rusty_pole", "녹슨 창자루", "Rusty Shaft", C, D(Rng, 0.45f), D(Pow, 0.05f), D(Spd, -0.05f)),
                Stat("s_heavy_pole", "묵직한 창자루", "Heavy Shaft", C, D(Rng, 0.1f), D(Pow, 0.15f)),

                // Rare (3–4P; the converters 2–6P)
                Stat("s_double_edge", "양날검", "Double Edge", R, D(Spd, 0.4f), D(Def, -5f)),
                Stat("s_fortress", "철옹성", "Iron Fortress", R, D(Def, 40f), D(Hp, 15f)),
                StatEffect(CounterBoost.EffectId, "카운터!", "Counter!", R, "반격 피해 +50%", "Counter damage +50%", D(Pow, 0.25f)),
                Stat("s_wisdom_book", "지혜의 책", "Tome of Wisdom", R, D(Xp, 0.2f), D(Rng, 0.15f), D(Pow, 0.15f)),
                Stat("s_glass_claw", "유리 손톱", "Glass Claw", R, D(Dmg, 0.45f), D(Hp, -10f)),
                Stat("s_sharp_scope", "날 선 망원경", "Keen Scope", R, D(CrC, 0.2f), D(CrD, 0.5f)),
                StatEffect(ItemExplosions.LongFuseId, "기다란 화약통", "Long Powder Keg", R, null, null, D(Dmg, 0.2f), D(Rng, 0.1f)),
                Stat("s_dancer_seal", "칼춤꾼의 인장", "Blade Dancer's Seal", R, D(Spd, 0.15f), D(CrC, 0.1f), D(Rng, 0.1f)),
                Stat("s_destroyer_seal", "파괴자의 인장", "Destroyer's Seal", R, D(Pow, 0.2f), D(Rng, 0.1f), D(Dmg, 0.15f)),
                Stat("s_monk_seal", "수도사의 인장", "Monk's Seal", R, D(Reg, 0.8f), D(Hp, 20f), D(Def, 15f)),
                StatEffect(GaleSword.EffectId, "질풍검", "Gale Sword", R, "이동 속도 보너스의 75%를 공격 속도로",
                    "Gain 75% of your Move Speed bonus as Attack Speed", D(Mv, 0.2f)),
                StatEffect(IronHammer.EffectId, "철갑 망치", "Ironclad Hammer", R, "방어력 1당 공격력 +0.8%",
                    "+0.8% Attack per point of Defense", D(Def, 8f)),
                Stat("s_heavy_spear", "묵직한 장창", "Heavy Pike", R, D(Rng, 0.25f), D(Pow, 0.12f)),

                // Epic (6P)
                Stat("s_shadow_cloak", "그림자 망토", "Shadow Cloak", H, D(Dg, 1f), D(DRc, 0.2f), D(Spd, 0.25f)),
                Stat("s_headsman_token", "처형인의 증표", "Headsman's Token", H, D(CrC, 0.3f), D(CrD, 1f)),
                Stat("s_wind_boots", "바람의 장화", "Wind Boots", H, D(Mv, 0.3f), D(DRc, 0.4f), D(Spd, 0.2f)),
                Stat("s_overlord_token", "패왕의 증표", "Overlord's Token", H, D(Pow, 0.3f), D(Dmg, 0.3f)),
                Stat("s_berserker_token", "광전사의 증표", "Berserker's Token", H, D(Spd, 0.4f), D(Pow, 0.3f), D(Def, -16f)),
                Stat("s_rusty_giantblade", "녹슨 거인검", "Rusty Giant Blade", H, D(Rng, 0.6f), D(Pow, 0.35f), D(Spd, -0.1f)),
                Stat("s_sage_token", "현자의 증표", "Sage's Token", H, D(Xp, 0.3f), D(Pow, 0.2f), D(Dmg, 0.2f)),
                // 기사단장의 갑주: the epic grade's survival stat item, a step below 불굴의 보주 [제안 - 개발 기본값].
                Stat("s_knight_armor", "기사단장의 갑주", "Knight Captain's Armor", H, D(Hp, 40f), D(Def, 30f), D(Reg, 0.6f)),

                // Legendary (8–12P)
                Stat("s_two_hearts", "두 개의 심장", "Two Hearts", L, D(Reg, 2.5f), D(Hp, 60f), D(Mv, 0.15f)),
                Stat("s_lucky_potato", "행운의 감자", "Lucky Potato", L, D(Dmg, 0.25f), D(Pow, 0.25f), D(Mv, 0.1f), D(Spd, 0.2f),
                    D(Hp, 20f), D(Def, 15f), D(Reg, 0.8f)),
                Stat("s_unyielding_orb", "불굴의 보주", "Unyielding Orb", L, D(Hp, 60f), D(Def, 30f), D(Dg, 1f), D(Reg, 1f)),
                Stat("s_fate_orb", "운명의 보주", "Orb of Fate", L, D(CrC, 0.35f), D(CrD, 0.8f), D(Spd, 0.15f)),
                StatEffect(AlchemistScale.EffectId, "연금술사의 저울", "Alchemist's Scale", L, "치명타 확률 30% 초과분 1%당 치명타 피해 +2%",
                    "+2% Crit Damage per 1% Crit Chance over 30%", D(CrC, 0.3f), D(CrD, 0.3f)),
            });
        }
    }
}
