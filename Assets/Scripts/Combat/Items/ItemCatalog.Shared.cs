using System.Collections.Generic;

namespace KingLastPiece
{
    /// <summary>
    /// The seven shared items (design doc v0.4 §14.1; 생명의 맥동 and 승전가 added later): they work with any button and any
    /// core. Effects in Items/Survival and Items/Crit.
    /// </summary>
    public static partial class ItemCatalog
    {
        static partial void RegisterShared(List<Item> list)
        {
            list.AddRange(new[]
            {
                Effect(StalemateEffect.EffectId, "스테일메이트", "Stalemate", H, ItemTree.Survival,
                    "치명상을 한 번 버팁니다(체력 1)\n2초 무적 · 주변 2칸 적 기절 · 런당 1회",
                    "Survive a lethal hit once (1 HP)\n2 s invincible · stuns within 2 squares · once per run"),
                Effect(GambitEffect.EffectId, "갬빗", "Gambit", R, ItemTree.Survival,
                    "60초마다 받는 피해 1번 무시", "Ignore one hit every 60 s", deltas: new[] { D(Def, 15f) }),
                Effect(ChainLightning.EffectId, "연쇄 번개", "Chain Lightning", H, ItemTree.Crit,
                    "치명타가 터지면 번개가 근처 적 2마리에게 튑니다\n각 60% 피해 · 반경 3m · 공격당 1회(일제사격 2회)",
                    "Crits arc lightning to 2 nearby enemies\n60% damage each · 3 m · once per attack (volley: 2)", deltas: new[] { D(CrC, 0.15f) }),
                Effect(KingHeal.EffectId, "흡혈", "Vampirism", H, ItemTree.Survival,
                    "적을 처치할 때마다 최대 체력 3% 회복",
                    "Heal 3% of Max HP per kill"),
                Effect(MeteorEffect.EffectId, "메테오!", "Meteor!", H, ItemTree.Crit,
                    "5초마다, 다음에 맞힌 곳에 유성이 떨어집니다\n120 피해(공격력 적용) · 반경 2m(공격 범위 비례) · 0.6초 뒤",
                    "Every 5 s, your next hit calls a meteor there\n120 damage (Attack applies) · 2 m (scales with Attack Range) · 0.6 s delay"),
                Effect(LifePulse.EffectId, "생명의 맥동", "Life Pulse", R, ItemTree.Survival,
                    "10초마다 충전, 다쳤을 때 최대 체력 8% 회복",
                    "Charges every 10 s; heals 8% of Max HP when hurt"),
                Effect(VictoryHymn.EffectId, "승전가", "Victory Hymn", H, ItemTree.Survival,
                    "콤보 랭크가 오를 때마다 최대 체력 15% 회복\n(D 50타 · C 100타 · B 200타 …)",
                    "Heal 15% of Max HP per Combo rank up\n(D 50 · C 100 · B 200 hits …)"),
            });
        }
    }
}
