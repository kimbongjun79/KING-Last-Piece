using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>
        /// The four E skills (design doc v0.4 §5, §14.1; one slot, a new one replaces the held one; long cooldowns).
        /// Signatures: whirlwind = the King spinning on the move; kingdom = hourglass/countdown lane; landing = charge
        /// lane/downward chevron; black hole = a lens held at an aimed spot.
        /// </summary>
        static partial void RegisterSkills(List<Item> list)
        {
            list.Add(Effect(WhirlwindSkill.EffectId, "회전 폭풍", "Whirlwind", H, ItemTree.Skill,
                "[E] 2초간 회전하며 적을 끌어당겨 벱니다\n0.15초마다 35 · 마지막 200\n쿨다운 45초",
                "[E] Spin for 2 s, pulling enemies in\n35 per 0.15 s · 200 finish\nCooldown 45 s",
                ItemKind.ESkill));
            list.Add(Effect(TheKingdomSkill.EffectId, "더 킹덤", "The Kingdom", L, ItemTree.Skill,
                "[E] 5초간 시간을 멈춥니다\n해제 시 그동안 준 피해 한 번 더 + 화면 내 적 400\n쿨다운 90초",
                "[E] Stop time for 5 s\nOn release: damage dealt hits again + 400 to all on screen\nCooldown 90 s",
                ItemKind.ESkill));
            list.Add(Effect(HeroLandingSkill.EffectId, "히어로 랜딩", "Hero Landing", H, ItemTree.Skill,
                "[E] 조준한 곳(최대 6칸)에 뛰어올라 내려찍습니다\n피해 400~800(차징) · 반경 2.5칸\n쿨다운 45초",
                "[E] Leap to the aimed spot (up to 6 squares) and slam\n400~800 damage (charge) · 2.5-square radius\nCooldown 45 s",
                ItemKind.ESkill));
            list.Add(Effect(BlackHoleSkill.EffectId, "블랙홀", "Black Hole", H, ItemTree.Skill,
                "[E] 조준한 곳(최대 6칸)에 블랙홀을 3초간 엽니다\n반경 2칸 끌어당김 · 0.5초마다 20 · 마지막 80\n쿨다운 60초",
                "[E] Open a Black Hole at the aimed spot for 3 s\nPulls within 2 squares · 20 per 0.5 s · 80 at the end\nCooldown 60 s",
                ItemKind.ESkill));
        }
    }
}
