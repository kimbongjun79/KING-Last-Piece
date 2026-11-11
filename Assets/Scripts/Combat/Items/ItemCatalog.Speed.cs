using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>The speed tree (design doc §3 keystone 광속의 왕관, §4 「연타 루트」); effects in Items/Speed.</summary>
        static partial void RegisterSpeed(List<Item> list)
        {
            list.AddRange(new[]
            {
                Effect("ks_lightspeed", "광속의 왕관", L, ItemTree.Speed,
                    "공격 속도 ×2. 기본 연계가 12타 간결 연계로 바뀝니다.\n대가: 강공격 사용 불가", ItemKind.Keystone),
                Effect("accel_gear", "가속 기어", H, ItemTree.Speed,
                    "적중마다 공격 속도 +3% (최대 20중첩). 1초 동안 못 맞히면 0.5초마다 1중첩 감소"),
                Effect("momentum", "기세등등", R, ItemTree.Speed,
                    "처치마다 이동 속도 +3%, 데미지 +2% (최대 10중첩). 피격 시 초기화"),
                Effect("overdrive", "오버드라이브", R, ItemTree.Speed,
                    "연속 적중으로 게이지 충전. 가득 차면 10초간 공격 속도 +100%, 끝나면 3초간 공격 불가"),
                Effect("waltz_step", "3박자 왈츠", C, ItemTree.Speed,
                    "3번째 타격마다 맞은 적에게 고정 피해 10"),
                Effect("double_strike", "더블 어택", C, ItemTree.Speed,
                    "타격마다 10% 확률로 같은 타격이 한 번 더"),
                Effect("hyakuretsu", "왕두백열권", R, ItemTree.Speed,
                    "콤보 50타: 주변 충격파 / 100타: 1초 무적과 섬광 / 200타: 판 전체 일섬.\n공격이 끊기면 콤보 초기화"),
                Effect("vampire_combo", "뱀파이어 연타", R, ItemTree.Speed,
                    "콤보 10타마다 체력 +2"),
                Effect("afterimage", "킹데비스탄", H, ItemTree.Speed,
                    "공격 속도 150/200/250%에서 잔상 1/2/3개, 300% 초과분 50%마다 +1. 잔상이 공격을 따라 하며 30% 피해"),
                Effect("sonic_boom", "소닉 붐", H, ItemTree.Speed,
                    "공격 속도 300% 이상이면 휘두를 때마다 소닉 붐 고리 (크기 ∝ 범위)"),
                Effect("bullet_time", "불릿 타임", R, ItemTree.Speed,
                    "공격 속도에 비례해 주변 적의 이동·공격 감속. 200%에서 -10%, 300%에서 -20%, 최대 -35%"),
                Effect("thousand_cuts", "천 개의 상처", H, ItemTree.Speed,
                    "같은 적을 연속으로 칠수록 피해 +8% (최대 10중첩)"),
            });
        }
    }
}
