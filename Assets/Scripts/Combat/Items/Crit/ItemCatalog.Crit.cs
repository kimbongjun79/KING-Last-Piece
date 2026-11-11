using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>
        /// 도박사의 왕관 and the crit tree (design doc §3, §7; effects in Items/Crit). Items that only work off extra crits
        /// are offered once 초월 치명 is held.
        /// </summary>
        static partial void RegisterCrit(List<Item> list)
        {
            System.Func<PlayerController, bool> overcrit = p => p.Has(OverCrit.Id_);
            list.AddRange(new[]
            {
                Effect(GamblerCrown.Id_, "도박사의 왕관", L, ItemTree.Crit,
                    "기본 치명 확률(기본 5% + 능력치 아이템) ×2. 조건부 보너스에는 곱하지 않음\n대가: 치명이 아닌 공격 피해 -50%", ItemKind.Keystone),
                Effect(OverCrit.Id_, "초월 치명", L, ItemTree.Crit,
                    "치명 후 100% 초과분으로 추가 치명. 100%마다 1회 확정, 나머지는 확률로 1회. 추가 치명 피해 = 그 타격 피해 × 치명 피해 배율"),
                Effect(CritCombo.Id_, "치명 콤보", H, ItemTree.Crit,
                    "추가 치명이 터질 때마다 치명 확률 +10%(최대 +100%). 2초간 추가 치명이 없으면 초기화", requires: overcrit),
                Effect(CritFrenzy.Id_, "치명 폭주", R, ItemTree.Crit,
                    "한 번의 타격에서 추가 치명 2회 이상이면 3초간 치명 피해 +50%", requires: overcrit),
                Effect(ChainLightning.Id_, "연쇄 번개", H, ItemTree.Crit,
                    "치명과 추가 치명마다 번개가 가까운 적 2마리에게 튐(각 60%)"),
                Effect(FlashCombo.Id_, "섬광 연격", H, ItemTree.Crit,
                    "추가 치명이 터지면 0.5초간 공속 +50%, 잔상 1개", requires: overcrit),
                Effect(CrackBurst.Id_, "균열 폭발", H, ItemTree.Crit,
                    "추가 치명이 터지면 그 자리 폭발(반경 ∝ 범위, 피해 ∝ 치명 피해)", requires: overcrit),
                Effect(ClearMind.Id_, "명경지수", H, ItemTree.Crit,
                    "2초간 피격되지 않으면 치명 확률 +50%"),
                Effect(WeakPoint.Id_, "약점 간파", R, ItemTree.Crit,
                    "같은 적을 칠 때마다 그 적에 대한 치명 확률 +10%(최대 +100%)"),
                Effect(Executioner.Id_, "처형자의 직감", R, ItemTree.Crit,
                    "체력 50% 이하인 적에게 치명 확률 +40%"),
                Effect(QuickEye.Id_, "날쌘 눈", C, ItemTree.Crit,
                    "공속 10%마다 치명 확률 +1%"),
                Effect(KeenEdge.Id_, "예리함", R, ItemTree.Crit,
                    "공격력 100% 초과분의 절반을 치명 확률로 전환"),
            });
        }
    }
}
