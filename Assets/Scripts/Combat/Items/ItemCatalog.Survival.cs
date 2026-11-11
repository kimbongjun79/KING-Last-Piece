using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>The three survival items (design doc §8).</summary>
        static partial void RegisterSurvival(List<Item> list)
        {
            list.Add(Effect(StalemateEffect.EffectId, "스테일메이트", H, ItemTree.Survival,
                "런당 1회, 치명상을 받아도 체력 1로 버팀. 발동 시 2초 무적, 주변 2칸 적 기절"));
            list.Add(Effect(BrinkEffect.EffectId, "벼랑 끝 전술", R, ItemTree.Survival,
                "체력이 낮을수록 피해 최대 +50%. 체력 30% 이하에서 받는 피해 -20%"));
            list.Add(Effect(GambitEffect.EffectId, "갬빗", R, ItemTree.Survival,
                "60초마다 받는 피해 1번 무시"));
        }
    }
}
