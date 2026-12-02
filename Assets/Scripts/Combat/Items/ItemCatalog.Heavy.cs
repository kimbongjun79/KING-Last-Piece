using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>
        /// The six heavy-attack items (design doc v0.4 §14.1): the two heavy cores 벽력일섬 (fast, guaranteed crits,
        /// lightning, automatic follow-up rushes) and 대지 폭발 (slow, explosions), and four supports. Effects in Items/Power.
        /// </summary>
        static partial void RegisterHeavy(List<Item> list)
        {
            const ItemTree T = ItemTree.Power;
            list.AddRange(new[]
            {
                Core(CoreButton.Heavy, ThunderCut.Key, "벽력일섬", "Thunder Flash", L, T,
                    "강공격이 8m 번개 돌진으로 바뀝니다\n" +
                    "피해 70% · 항상 치명타 · 낙뢰 40%\n" +
                    "적중 시 먼 적에게 자동 돌진 2회\n" +
                    "차징 0.25초(풀차지 0.7초)",
                    "Heavy becomes an 8 m lightning rush\n" +
                    "70% damage · always crits · 40% bolt\n" +
                    "On hit: 2 auto-rushes at far enemies\n" +
                    "Charge 0.25 s (full 0.7 s)",
                    ThunderCutOffer),
                Core(CoreButton.Heavy, IssenCrown.Key, "대지 폭발", "Earthwake", L, T,
                    "강공격 돌진 길이 0.75초 뒤 폭발합니다\n" +
                    "강공격의 110% · 양옆 1.5m · 끝 반경 3m\n" +
                    "강공격 피해 +100% · 차징 시간 ×1.2~1.5\n" +
                    "공전 탄환: 탄마다 폭발(25%)",
                    "Your Heavy rush path explodes 0.75 s later\n" +
                    "110% of the Heavy · 1.5 m each side · 3 m at the end\n" +
                    "Heavy damage +100% · charge time ×1.2~1.5\n" +
                    "Orbiting Rounds: each round explodes (25%)",
                    IssenOffer),
                Effect(ChargeUp.Key, "기 모으기", "Focus", R, T, "강공격 차징 시간 -30%\n풀차지 피해 +20%",
                    "Heavy charge time -30%\nFull-charge damage +20%"),
                Effect(DoubleDash.Key, "더블 강타", "Double Strike", H, T,
                    "풀차지 강공격 뒤 2초 안의 강공격이 빨라집니다\n차징 시간 -90% · 피해 50% · 계속 연결 가능",
                    "A Heavy within 2 s of a full-charge Heavy is quick\nCharge time -90% · 50% damage · can chain"),
                Effect(Overcharge.Key, "오버차지", "Overcharge", H, T,
                    "풀차지 후 0.5초 더 누르면 오버차지\n강공격 피해 ×1.8 · 돌진 +50% · 이후 0.4초 경직",
                    "Hold 0.5 s past full charge to Overcharge\nHeavy damage ×1.8 · rush +50% · 0.4 s Stagger after"),
                Effect(KillReload.Key, "처형 장전", "Kill Reload", L, T,
                    "적을 처치하면 다음 강공격이 즉시 풀차지\n재사용 대기 3초",
                    "A kill fully charges your next Heavy at once\nCooldown 3 s"),
            });
        }
    }
}
