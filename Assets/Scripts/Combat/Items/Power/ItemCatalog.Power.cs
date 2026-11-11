using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>
        /// 일섬의 왕관 and the power / heavy tree (design doc §3, §5). Heavy-only items are never offered while the heavy is
        /// disabled (광속의 왕관).
        /// </summary>
        static partial void RegisterPower(List<Item> list)
        {
            const ItemTree T = ItemTree.Power;
            System.Func<PlayerController, bool> heavy = p => !p.HeavyDisabled;
            list.AddRange(new[]
            {
                Effect(IssenCrown.Key, "일섬의 왕관", L, T, "강공격 피해 ×2.5, 차징 시간 -40%\n대가: 약공격 피해 -60%", ItemKind.Keystone, heavy),
                Effect(SlowHeavy.Key, "느리고 무겁게", H, T, "공격 속도 ×0.5. 줄어든 공격 속도(%p)만큼 공격력과 데미지가 각각 증가"),
                Effect(ChargeUp.Key, "기 모으기", R, T, "강공격 차징 시간 -30%, 풀차지 피해 +20%", requires: heavy),
                Effect(Overcharge.Key, "오버차지", R, T, "풀차지 후 1초 더 누르면 오버차지: 강공격 피해 ×1.5, 돌진 거리 +50%. 발동 후 0.4초 경직", requires: heavy),
                Effect(RoyalSkewer.Key, "왕실 꼬치", H, T, "강공격이 관통한 적 1마리당 다음 적에게 주는 피해 +10% 누적", requires: heavy),
                Effect(PowerBank.Key, "기 저금통", R, T, "약공격 적중마다 다음 강공격 피해 +5%(최대 +100%), 강공격 시 소모", requires: heavy),
                Effect(DoubleDash.Key, "더블 대시", H, T, "강공격 적중 후 0.5초 안에 강공격 버튼을 누르면 차징 없이 재돌진(피해 50%), 최대 2회", requires: heavy),
                Effect(KillReload.Key, "처형 장전", L, T, "강공격으로 처치하면 다음 강공격 차징이 즉시 완료", requires: heavy),
                Effect(SuperArmorItem.Key, "슈퍼 아머", R, T, "강공격 차징 중 받는 피해 -50%, 넉백·경직 면역", requires: heavy),
                Effect(Aftershock.Key, "여진", H, T, "강공격 경로에 0.6초 뒤 2차 베기(강공격 피해의 60%)", requires: heavy),
                Effect(QuakeLanding.Key, "지진 착지", R, T, "강공격 끝 지점에 충격파(반경은 공격 범위에 비례)", requires: heavy),
                Effect(FirstStrike.Key, "선빵필승", R, T, "체력이 50% 넘게 남은 적에게 피해 +30%"),
            });
        }
    }
}
