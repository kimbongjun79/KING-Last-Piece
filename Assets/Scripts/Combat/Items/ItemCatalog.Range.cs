using System.Collections.Generic;

namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        /// <summary>The range tree 「검풍 루트」 and its keystone 폭풍의 왕관 (design doc §3, §6; effects in Items/Range).</summary>
        static partial void RegisterRange(List<Item> list)
        {
            const ItemTree T = ItemTree.Range;
            // The wave modifiers only matter once something sends sword waves.
            System.Func<PlayerController, bool> waves = SwordWaves.HasAny;
            list.AddRange(new[]
            {
                Effect("ks_tempest", "폭풍의 왕관", L, T,
                    "3타 사이클론이 마무리 타가 됨(범위 +80%, 피해 +60%). 사이클론 때 4방향(앞·뒤·좌·우) 검기. 마무리 회오리가 3초간 판을 떠돌며 피해" +
                    "(빨아들이지 않음). 범위 10%마다 회오리 크기·지속 +8%, 최대 2개.\n대가: 4타 메테오 삭제",
                    ItemKind.Keystone),
                Effect("x_caliber", "엑스칼리버", H, T, "강공격이 끝날 때 전방으로 X자 검기 2발",
                    requires: p => !p.Has("ks_lightspeed")),
                Effect("sword_gale", "검풍", L, T,
                    "일반 공격마다 휘두른 방향으로 검기 1발 (휩: 가로 초승달, 사이클론: 앞 원호, 메테오: 세로). 폭풍의 왕관과 함께면 3타는 4방향 검기만"),
                Effect("great_wave", "대검기", R, T, "검기 피해 비율 50% → 80%, 사거리 +30%", requires: waves),
                Effect("already_cut", "넌 이미 베였다", H, T, "검기에 맞은 적에게 칼자국, 1초 뒤 한꺼번에 터짐(칼자국당 검기 피해 40%)", requires: waves),
                Effect("bisect", "일도양단", R, T, "검기에 맞은 적의 체력이 20% 이하면 즉시 두 동강 (보스 제외)", requires: waves),
                Effect("long_shot", "저격 검기", R, T, "검기가 멀리 날수록 커지고 강해짐, 사거리 끝 크기 1.5배·피해 2배", requires: waves),
                Effect("eye_of_storm", "폭풍의 눈", R, T, "사이클론 중 흡입 반경 2배, 중심일수록 피해 증가(최대 +50%)"),
                Effect("super_mushroom", "왕의 슈퍼 버섯", H, T, "범위 ×1.6, 킹 모델 최대 1.8배 + 몸통 충돌 피해. 공속 -25%",
                    deltas: new[] { D(Spd, -0.25f) }),
                Effect("one_net", "일망타진", H, T, "한 번 휘두를 때 맞힌 적 1마리당 피해 +4%(최대 +60%), 검기 포함"),
                Effect("strike", "스트라이크!", R, T, "한 번에 5마리 이상 맞히면 크게 밀쳐내고 0.5초 기절"),
                Effect("chain_blast", "연쇄 폭발", R, T, "한 번 휘둘러 3마리 이상 처치하면 처치 위치마다 연쇄 폭발"),
                Effect("black_hole", "블랙홀", C, T, "휘두를 때 주변 적을 안쪽으로 끌어당김"),
                Effect("wide_pressure", "광폭 검압", R, T, "범위 10%마다 공격력 +3% (100% 초과분)"),
                Effect("gomu_arm", "고무고무 팔", C, T, "범위 10%마다 공속 +2% (100% 초과분)"),
            });
        }
    }
}
