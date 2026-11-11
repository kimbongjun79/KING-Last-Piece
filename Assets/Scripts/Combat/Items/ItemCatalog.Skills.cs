using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>The three E skills (design doc §9; one slot, a new one replaces the held one).</summary>
        static partial void RegisterSkills(List<Item> list)
        {
            list.Add(Effect(WhirlwindSkill.EffectId, "회전 폭풍", H, ItemTree.Skill,
                "[E] 2초간 대회전하며 주변 적을 끌어당기고 0.15초마다 35 피해, 끝에 바깥으로 튕겨내며 200 피해. " +
                "반경 ∝ 범위, 타수 ∝ 공속. 검기가 있으면 사방으로 검기 방사(폭풍의 왕관: 2배). 쿨다운 12초",
                ItemKind.ESkill));
            list.Add(Effect(TheKingdomSkill.EffectId, "더 킹덤", L, ItemTree.Skill,
                "[E] 1.5초간 시간 정지(공속 100% 초과분 100%마다 +0.3초). 정지 중 준 피해가 해제 순간 한 번 더 터지고(×2) " +
                "화면 안의 모든 적에게 150 피해. 킹데비스탄이 있으면 잔상 2배. 쿨다운 25초",
                ItemKind.ESkill));
            list.Add(Effect(HeroLandingSkill.EffectId, "히어로 랜딩", H, ItemTree.Skill,
                "[E] 누르고 있으면 차징(최대 1초), 놓으면 조준 지점(최대 6칸)으로 도약해 내려찍기. " +
                "충격파 400~800(차징), 반경 2.5칸 × 범위. 기 모으기·오버차지 적용. 쿨다운 10초",
                ItemKind.ESkill));
        }
    }
}
