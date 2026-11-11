using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        const UpgradeGrade C = UpgradeGrade.Common, R = UpgradeGrade.Rare, H = UpgradeGrade.Epic, L = UpgradeGrade.Legendary;
        const UpgradeKind Pow = UpgradeKind.AttackPower, Dmg = UpgradeKind.Damage, Spd = UpgradeKind.AttackSpeed, Rng = UpgradeKind.AttackRange,
            CrC = UpgradeKind.CritChance, CrD = UpgradeKind.CritDamage, Hp = UpgradeKind.MaxHealth, Def = UpgradeKind.Defense,
            Reg = UpgradeKind.HealthRegen, Ls = UpgradeKind.LifeSteal, Mv = UpgradeKind.MoveSpeed, DRc = UpgradeKind.DodgeRecharge,
            Dg = UpgradeKind.MaxDodges, Xp = UpgradeKind.XpGain;

        /// <summary>The 57 stat items (design doc §10; ids and names from the canonical item table).</summary>
        static partial void RegisterStats(List<Item> list)
        {
            list.AddRange(new[]
            {
                // Common (2P)
                Stat("s_burning_whetstone", "불타는 숫돌", C, D(Pow, 0.05f), D(Dmg, 0.05f)),                          // 1
                Stat("s_burning_glove", "불타는 장갑", C, D(Spd, 0.05f), D(Dmg, 0.05f)),                              // 2
                Stat("s_light_pole", "가벼운 창자루", C, D(Rng, 0.07f), D(Spd, 0.05f)),                               // 3
                Stat("s_sharp_lens", "날 선 렌즈", C, D(CrC, 0.06f), D(CrD, 0.25f)),                                  // 4
                Stat("s_sturdy_whetstone", "튼튼한 숫돌", C, D(Pow, 0.05f), D(Hp, 10f)),                              // 5
                Stat("s_light_lens", "가벼운 렌즈", C, D(CrC, 0.06f), D(Spd, 0.05f)),                                 // 6
                Stat("s_heavy_pole", "묵직한 창자루", C, D(Rng, 0.07f), D(Pow, 0.05f)),                               // 7
                Stat("s_burning_book", "불타는 책", C, D(Xp, 0.1f), D(Dmg, 0.05f)),                                   // 8
                Stat("s_rusty_whetstone", "녹슨 숫돌", C, D(Pow, 0.2f), D(Spd, -0.1f)),                               // 9
                Stat("s_rusty_pole", "녹슨 창자루", C, D(Rng, 0.21f), D(Spd, -0.05f)),                                // 10
                Stat("s_loose_glove", "헐렁한 장갑", C, D(Spd, 0.15f), D(Pow, -0.05f)),                               // 11
                Stat("s_wet_lens", "젖은 렌즈", C, D(CrC, 0.18f), D(Dmg, -0.05f)),                                    // 12
                Stat("s_glass_claw", "유리 손톱", C, D(CrD, 0.75f), D(Hp, -10f)),                                     // 13
                Stat("s_naked_powder", "맨몸의 화약", C, D(Dmg, 0.2f), D(Def, -16f)),                                 // 14
                Stat("s_pilgrim_charm", "순례자의 부적", C, D(Hp, 10f), D(Reg, 0.1f), D(Mv, 0.05f)),                  // 15
                Stat("s_swordsman_charm", "검객의 부적", C, D(Pow, 0.05f), D(Spd, 0.025f), D(CrC, 0.03f)),            // 16
                Stat("s_cracked_lens", "깨진 렌즈", C, D(CrC, 0.24f), D(CrD, -0.5f)),                                 // 17
                Stat("s_loose_powder", "헐렁한 화약", C, D(Dmg, 0.15f), D(Pow, -0.05f)),                              // 52
                Stat("s_sharp_powder", "날 선 화약", C, D(Dmg, 0.05f), D(CrD, 0.25f)),                                // 53

                // Rare (3–4P)
                Stat("s_burning_greatsword", "불타는 대검", R, D(Pow, 0.1f), D(Dmg, 0.05f)),                          // 18
                Stat("s_heavy_gauntlet", "묵직한 건틀릿", R, D(Spd, 0.1f), D(Pow, 0.05f)),                            // 19
                Stat("s_heavy_spear", "묵직한 장창", R, D(Rng, 0.14f), D(Pow, 0.05f)),                                // 20
                Stat("s_sharp_scope", "날 선 망원경", R, D(CrC, 0.12f), D(CrD, 0.25f)),                               // 21
                Stat("s_glass_greatsword", "유리 대검", R, D(Pow, 0.25f), D(Hp, -20f)),                               // 22
                Stat("s_short_gauntlet", "짧은 건틀릿", R, D(Spd, 0.25f), D(Rng, -0.14f)),                            // 23
                Stat("s_rusty_spear", "녹슨 장창", R, D(Rng, 0.35f), D(Spd, -0.1f)),                                  // 24
                Stat("s_dancer_seal", "칼춤꾼의 인장", R, D(Spd, 0.1f), D(CrC, 0.06f), D(Rng, 0.07f)),                // 25
                Stat("s_destroyer_seal", "파괴자의 인장", R, D(Pow, 0.1f), D(Rng, 0.07f), D(Dmg, 0.05f)),             // 26
                Stat("s_hunter_seal", "사냥꾼의 인장", R, D(CrC, 0.12f), D(Spd, 0.05f), D(CrD, 0.25f)),               // 27
                Stat("s_monk_seal", "수도사의 인장", R, D(Reg, 0.4f), D(Hp, 10f), D(Def, 8f)),                        // 28
                Stat("s_vampire_seal", "흡혈귀의 인장", R, D(Ls, 3f), D(Dmg, 0.05f), D(Pow, 0.05f)),                  // 29
                Stat("s_piercing_book", "꿰뚫는 책", R, D(Xp, 0.2f), D(CrC, 0.06f)),                                  // 30
                Stat("s_shadow_cloak", "그림자 망토", R, D(Dg, 1f), D(DRc, 0.2f)),                                    // 31
                Stat("s_glass_scope", "유리 망원경", R, D(CrC, 0.36f), D(Hp, -30f)),                                  // 32
                Stat("s_long_fuse", "기다란 화약통", R, D(Dmg, 0.15f), D(Rng, 0.07f)),                                // 54
                Stat("s_rusty_keg", "녹슨 화약통", R, D(Dmg, 0.25f), D(Spd, -0.1f)),                                  // 55

                // Epic (6P)
                Stat("s_overlord_token", "패왕의 증표", H, D(Pow, 0.15f), D(Dmg, 0.15f)),                             // 33
                Stat("s_storm_token", "폭풍의 증표", H, D(Spd, 0.15f), D(Rng, 0.21f)),                                // 34
                Stat("s_headsman_token", "처형인의 증표", H, D(CrC, 0.18f), D(CrD, 0.75f)),                           // 35
                Stat("s_glass_scythe", "유리 대낫", H, D(CrD, 1.5f), D(CrC, 0.12f), D(Hp, -20f)),                     // 36
                Stat("s_berserker_token", "광전사의 증표", H, D(Spd, 0.25f), D(Pow, 0.15f), D(Def, -16f)),            // 37
                Stat("s_rusty_giantblade", "녹슨 거인검", H, D(Rng, 0.35f), D(Pow, 0.15f), D(Spd, -0.1f)),            // 38
                Stat("s_mist_token", "연무의 증표", H, D(Spd, 0.1f), D(CrC, 0.12f), D(Rng, 0.14f)),                   // 39
                Stat("s_royal_armor", "왕실 갑주", H, D(Def, 24f), D(Hp, 20f), D(Reg, 0.2f)),                         // 40
                Stat("s_sage_token", "현자의 증표", H, D(Xp, 0.3f), D(Pow, 0.1f), D(Dmg, 0.05f)),                     // 41
                Stat("s_wind_boots", "바람의 장화", H, D(Mv, 0.3f), D(DRc, 0.4f), D(Spd, 0.05f)),                     // 42
                Stat("s_rusty_farsight", "녹슨 천리안", H, D(CrC, 0.48f), D(Spd, -0.1f)),                             // 43
                Stat("s_piercing_powderhouse", "꿰뚫는 화약고", H, D(Dmg, 0.25f), D(CrC, 0.06f)),                     // 56

                // Legendary (8–12P)
                Stat("s_slaughter_orb", "학살자의 보주", L, D(Pow, 0.15f), D(Spd, 0.15f), D(Rng, 0.21f)),             // 44
                Stat("s_fate_orb", "운명의 보주", L, D(CrC, 0.24f), D(CrD, 0.75f), D(Spd, 0.1f)),                     // 45
                Stat("s_tyrant_orb", "패도의 보주", L, D(Pow, 0.25f), D(Dmg, 0.25f), D(Hp, -20f)),                    // 46
                Stat("s_spin_orb", "무한 회전의 보주", L, D(Spd, 0.3f), D(Rng, 0.28f), D(Pow, 0.05f)),                // 47
                Stat("s_fountain_of_life", "생명의 샘", L, D(Reg, 0.8f), D(Hp, 30f), D(Ls, 3f)),                      // 48
                Stat("s_unyielding_orb", "불굴의 보주", L, D(Hp, 30f), D(Def, 16f), D(Dg, 1f), D(CrD, 0.25f)),        // 49
                Stat("s_conqueror_orb", "정복자의 보주", L, D(Pow, 0.1f), D(Dmg, 0.1f), D(Spd, 0.1f), D(Rng, 0.14f),
                    D(CrC, 0.06f), D(CrD, 0.25f)),                                                                    // 50
                Stat("s_myriad_farsight", "만리안", L, D(CrC, 0.54f), D(CrD, 0.25f)),                                 // 51
                Stat("s_doom_orb", "종말의 보주", L, D(Dmg, 0.4f), D(Hp, 20f)),                                       // 57
            });
        }
    }
}
