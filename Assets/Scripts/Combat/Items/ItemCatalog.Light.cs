using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>
        /// The ten light-attack items (design doc v0.4 §14.1): the light cores 검무 (wide finisher) and 오버 드라이브
        /// (attack speed + afterimages), 공전 탄환 (orbiting rounds, an ordinary legendary card), the bullet-mode items and the
        /// supports. Effects in Items/Range and Items/Speed.
        /// </summary>
        static partial void RegisterLight(List<Item> list)
        {
            list.AddRange(new[]
            {
                Core(CoreButton.Light, TempestCrown.Key, "검무", "Sword Dance", L, ItemTree.Range,
                    "일반공격 3타가 4방향 검기 마무리로 바뀝니다\n" +
                    "마무리 피해 ×2.5 · 범위 ×2 · 4타 없음\n" +
                    "공격 속도 ×1.15 · 일반공격 피해 ×1.35\n" +
                    "공전 탄환: 3발마다 강화탄(×2.5)",
                    "Light 3rd hit becomes a 4-way sword-wave finisher\n" +
                    "Finisher ×2.5 damage · ×2 range · no 4th hit\n" +
                    "Attack Speed ×1.15 · Light damage ×1.35\n" +
                    "Orbiting Rounds: every 3rd round ×2.5"),
                Core(CoreButton.Light, LightspeedCrown.Key, "오버 드라이브", "Overdrive", L, ItemTree.Speed,
                    "공격 속도 ×1.5\n" +
                    "3/6/12연타 시 잔상 1/2/3개가 함께 공격(30%)\n" +
                    "1.5초 못 맞히면 초기화\n" +
                    "공전 탄환: 잔상마다 탄 1발 추가(30%)",
                    "Attack Speed ×1.5\n" +
                    "3/6/12-hit streaks add 1/2/3 afterimages (30%)\n" +
                    "Resets after 1.5 s without a hit\n" +
                    "Orbiting Rounds: +1 round per afterimage (30%)",
                    LightspeedOffer),
                Effect(OrbitBullets.EffectId, "공전 탄환", "Orbiting Rounds", L, ItemTree.Speed,
                    "일반공격이 킹 주위를 도는 탄환 10발이 됩니다\n" +
                    "좌클릭 0.5초마다 1발 · 탄당 110\n" +
                    "우클릭 차징: 최대 7발 일제사격(×1.5~2.5)\n" +
                    "0.6초마다 1발 재장전",
                    "Light Attacks become 10 orbiting rounds\n" +
                    "Left-click: 1 shot per 0.5 s · 110 each\n" +
                    "Hold right-click: volley of up to 7 (×1.5~2.5)\n" +
                    "Reloads 1 round per 0.6 s",
                    ItemKind.Keystone),
                Effect(MillionVolt.Key, "100만 볼트", "Million Volts", L, ItemTree.Speed,
                    "[공전 탄환 전용] 탄이 맞힌 적에게 낙뢰가 떨어집니다\n낙뢰 피해: 탄 피해의 50%",
                    "[Orbiting Rounds] Rounds call a bolt on the enemy they hit\nBolt: 50% of the round",
                    requires: BulletMode),
                Effect(Ricochet.Key, "도탄", "Ricochet", R, ItemTree.Speed,
                    "[공전 탄환 전용] 맞힌 탄이 4m 안의 다른 적에게 튕깁니다\n피해 30% · 치명타 가능 · 1회",
                    "[Orbiting Rounds] Rounds bounce to another enemy within 4 m\n30% damage · can crit · once",
                    requires: BulletMode),
                Effect(OrbitMods.MagazineKey, "탄창 확장", "Extended Mag", R, ItemTree.Speed,
                    "[공전 탄환 전용] 탄환 10 → 20발 · 재장전 -25%\n획득 즉시 10발 장전",
                    "[Orbiting Rounds] Rounds 10 → 20 · reload -25%\n10 rounds loaded on pickup",
                    requires: BulletMode),
                Effect(SuperMushroom.Key, "왕의 슈퍼 버섯", "Super Mushroom", H, ItemTree.Range,
                    "킹이 영구히 1.4배 커집니다",
                    "The King grows ×1.4 for good",
                    deltas: new[] { D(Hp, 50f), D(Def, 15f), D(Rng, 0.2f), D(Pow, 0.15f), D(Dg, -1f) }),
                Effect(ChainBlast.Key, "연쇄 폭발", "Chain Blast", R, ItemTree.Range,
                    "처치한 적이 폭발합니다\n반경 2m · 그 적 최대 체력의 15% 피해\n폭발로 죽은 적은 폭발 안 함",
                    "Slain enemies explode\n2 m radius · 15% of their Max HP\nBlast kills don't explode"),
                Effect(AccelGear.Key, "가속", "Haste", R, ItemTree.Speed,
                    "맞힐 때마다 공격 속도 +3%(최대 15중첩)\n0.6초 못 맞히면 0.1초마다 1중첩 감소\n" +
                    "공전 탄환: 누르고 있으면 연사 최대 2.5배",
                    "Each hit: Attack Speed +3% (max 15 stacks)\nNo hit for 0.6 s: -1 stack per 0.1 s\n" +
                    "Orbiting Rounds: holding fire speeds up to ×2.5"),
                Effect(Overdrive.Key, "킹데비스탄", "Kingdevistan", H, ItemTree.Speed,
                    "적 60마리를 처치하면 10초간 시간이 느려집니다\n공격 속도 +100% · 적 90% 느려짐 · 재사용 대기 60초",
                    "Every 60 kills: slow time for 10 s\nAttack Speed +100% · enemies 90% slower · cooldown 60 s"),
            });
        }
    }
}
