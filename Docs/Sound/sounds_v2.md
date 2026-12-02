# KING: Last Piece — 사운드 리스트 v2 (무쌍 중심)

기계용 원본: `Docs/Sound/sounds_v2.json` (v1 `sounds.json` 대체). 프롬프트(영문)·파일명·폴더·재생 정책은 JSON에 있고, 이 문서는 사람이 읽는 요약입니다.

- 코드가 실제로 재생하는 id **111개 전부** 포함 (리터럴 87 + 계산식 `atk.sfx`/`LandSfx`/`ReleaseSfx`/삼항 연산 해석분 + v1 목록에 없던 9개) + 신규 제안 **11개** = **122개 id**.
- 생성 횟수(변형 포함) **110회**. 20개 id는 다른 에셋을 피치만 바꿔 재사용(`재사용` 표시, 생성 0회)해 절약했습니다 — 원하면 `generate:true`로 바꿔 개별 생성하면 됩니다.
- 표기: 🆕 = 코드에 없는 신규 id(위치 제안 있음), ➕ = 코드는 이미 재생 중인데 v1 목록에 없던 id, 🔁 = 루프, P1/P2/P3 = 필수/완성도/폴리시.
- 모든 생성은 **VARCO 로그인·크레딧·상업적 이용 조건 확인 + 사용자 승인 후** 진행합니다. 현재 파일은 생성되지 않았고 엔진 재생도 미검증입니다.

## 1. 오디오 방향과 믹스

| 카테고리 | 선형 게인 | 역할 |
|---|---|---|
| 음악 (스팅어 포함) | **1.0** | 분위기·상황을 받친다. 효과음 가독성을 위해 2\~4 kHz를 -2\~5 dB 비움 |
| 효과음 (+UI) | **0.75** | 선명하되 음악을 가리지 않는다. 호드 반복음은 gainDb 로 -6\~-10 dB 추가 트림 |
| 폴리 | **0.45** | 동작을 받치되 시선을 끌지 않는다 (발소리·미끄러짐·구르기, 천 소리 없음) |
| 앰비언스 | **0.25** | 은은한 공간감 (노을 교실 룸톤 / 대리석 홀) |

- 최종 볼륨 = 카테고리 게인 × 10^(gainDb/20) × 옵션 슬라이더. 옵션 "음악" 슬라이더 = 음악+앰비언스, "효과음" 슬라이더 = sfx+ui+폴리.
- 일반적인 음악 덕킹은 하지 않음(음악이 항상 위). 예외: QUEEN_Intro·GAME_FinalRound 때 음악 -3 dB 1.5초, 킹덤(시간 정지)/슬로모/일시정지 중 음악·앰비언스 로우패스+ -4 dB.
- 3D: 모노, 최소 6 m \~ 최대 45 m, 동시 24보이스, P3부터 스틸(P1은 절대 스틸 안 함). 3D 폴리/적 소리는 카메라 20 m 밖이면 컷.
- 피치 ±5%·볼륨 ±1 dB 랜덤은 SFX/폴리만. 음악·스팅어·루프는 랜덤 없음.

## 2. 음악 전환 (상황별)

| 상황 | 재생 | 전환 |
|---|---|---|
| 타이틀 | BGM_Title + AMB_Hall | 시작 시 0.8초 페이드아웃 |
| 무쌍 평상시 | BGM_Battle(차분) + AMB_Classroom | StartMusou |
| 무쌍 압박 구간 (150초 주기 중 앞 90초, 패턴·진형 활성) | BGM_Battle_Rising 🆕 | 같은 96 BPM·A minor — 박자 유지 4초 크로스페이드 |
| 퀸 5/10/15분 | BGM_Boss | 이전 곡 1.5초 페이드, QUEEN_Death 2초 뒤 평상시로 복귀 |
| 체스메가트론 20분 | BGM_Megatron 🆕 | 격파 시 1초 페이드 → GAME_Victory → BGM_Results |
| 사망 | GAME_Defeat → BGM_Results 🆕 | 스팅어 끝나고 2초 페이드인 |
| 클래식 모드 | AMB_Hall + BGM_Hall_Battle 🆕 (1\~9R), BGM_Boss (마지막) | 라운드 클리어 스팅어 후 재시작 |
| 연습장 | AMB_Hall + BGM_Practice | — |


## 3. 음악 · 스팅어 (music ×1.0) — 11개 id / 11회 생성

| ID | 이름 | 재생 조건 | 길이 | 변형/루프 | 우선 | 공간 · 음량 · 중복 정책 |
|---|---|---|---|---|---|---|
| BGM_Title | 타이틀 음악 | 타이틀 화면(첫 프레임부터). 모드 선택 후 게임 시작 시 0.8초 페이드아웃. | 75s 🔁 | 루프 | P1 | 2D · 0 dB |
| BGM_Battle | 무쌍 전투 (차분) | 무쌍 모드 시작(StartMusou)부터 기본으로 깔리는 전투곡. 압박이 낮은 구간(RisingPressure 꺼짐, 150초 주기 중 뒤 60초)과 퀸 직후 휴식 60초에 재생. | 90s 🔁 | 루프 | P1 | 2D · 0 dB |
| BGM_Battle_Rising 🆕 | 무쌍 전투 (압박 상승) | 무쌍에서 패턴·진형이 활성화된 압박 구간(RisingPressure, 150초 주기 중 앞 90초)과 진형 예고 직후. | 90s 🔁 | 루프 | P1 | 2D · 0 dB |
| BGM_Boss | 퀸 보스 음악 | 퀸 등장(무쌍 5/10/15분, 클래식 마지막 라운드). 코드 호출 위치: SpawnBoss, StartWave(boss). | 100s 🔁 | 루프 | P1 | 2D · 0 dB |
| BGM_Megatron 🆕 | 체스메가트론 최종 보스 음악 | 무쌍 20분 체스메가트론 등장부터 격파까지. | 120s 🔁 | 루프 | P1 | 2D · 0 dB |
| BGM_Hall_Battle 🆕 | 클래식 모드 홀 전투 음악 | 클래식(노말) 모드 1\~9라운드, 어두운 대리석 홀. | 90s 🔁 | 루프 | P2 | 2D · 0 dB |
| BGM_Practice | 연습장 음악 | 연습장(Practice) 모드 첫 프레임. | 60s 🔁 | 루프 | P3 | 2D · 0 dB |
| BGM_Results 🆕 | 결과 화면 음악 | 무쌍 결과/사망/승리 화면. 스팅어(GAME_Victory/GAME_Defeat)가 끝나면 이어서. | 60s 🔁 | 루프 | P2 | 2D · 0 dB |
| GAME_Victory | 최종 승리 스팅어 | 무쌍 메가트론 격파 / 클래식 최종 클리어 시 1회. 재생 중 현재 BGM은 이미 정지. | 5s | 1 | P1 | 2D · 0 dB · 동시 1 |
| GAME_Defeat | 패배 스팅어 | 킹 사망 후 결과(Dead) 화면 진입 시 1회. | 4s | 1 | P1 | 2D · 0 dB · 동시 1 |
| GAME_RoundClear | 라운드 클리어 스팅어 | 클래식 모드 라운드 클리어("기물 포획") 시 1회. 무쌍에서는 호출되지 않음. | 2s | 1 | P2 | 2D · 0 dB · 동시 1 |

## 4. 앰비언스 (ambience ×0.25) — 2개 id / 2회 생성

| ID | 이름 | 재생 조건 | 길이 | 변형/루프 | 우선 | 공간 · 음량 · 중복 정책 |
|---|---|---|---|---|---|---|
| AMB_Hall | 대리석 홀 앰비언스 | 클래식 모드, 타이틀, 연습장(현재 코드는 모든 모드 첫 프레임에 호출). 무쌍에서는 AMB_Classroom으로 교체. | 40s 🔁 | 루프 | P2 | 2D · 0 dB |
| AMB_Classroom 🆕 | 노을 교실 룸톤 | 무쌍 전 구간. 석양이 드는 교실의 공간감. | 40s 🔁 | 루프 | P2 | 2D · 0 dB |

## 5. 폴리 (foley ×0.45) — 9개 id / 9회 생성

| ID | 이름 | 재생 조건 | 길이 | 변형/루프 | 우선 | 공간 · 음량 · 중복 정책 |
|---|---|---|---|---|---|---|
| PL_Step | 킹 걷기 발소리 | 킹이 걸을 때 한 걸음마다(이동 주기). 시선을 끌지 않는 낮은 존재감. | 0.25s | 2 | P1 | 3D · -3 dB · ≤5/초 · 동시 2 |
| PL_Step_Sprint | 킹 달리기 발소리 | Shift 달리기 중 걸음마다, 그리고 범위 아이템 돌진 발소리. | 0.22s | 재사용(PL_Step +3st) | P2 | 3D · -2 dB · ≤7/초 · 동시 3 |
| PL_Sprint_Start | 달리기 시작 | 달리기 시작 순간 1회. | 0.35s | 1 | P3 | 3D · -4 dB · ≤2/초 · 동시 1 |
| PL_Dodge | 회피 구르기 | 킹 회피(구르기) 시작. 반격 준비 동작에도 사용. | 0.45s | 1 | P1 | 3D · -2 dB · ≤4/초 · 동시 2 |
| PL_Land | 킹 착지 | 점프/공중 동작 뒤 착지(백스텝 제외). | 0.35s | 1 | P3 | 3D · -3 dB · ≤3/초 · 동시 2 |
| EN_Move_Slide | 적 기물 이동 | 적이 이동을 시작할 때(정지→이동 전환). 코드가 루프 정지 이벤트가 없으므로 짧은 원샷으로 사용. | 0.55s | 1 | P3 | 3D · -10 dB · ≤3/초 · 동시 3 |
| KNIGHT_Hop | 나이트 L자 점프 발소리 | 나이트의 이동 점프 착지(걸음마다). 메가트론 다리 착지는 MEGA_Step 사용. | 0.3s | 1 | P2 | 3D · -5 dB · ≤4/초 · 동시 3 |
| STG_Getup | 적 기물 일어서기 | 넘어진 기물이 다시 일어설 때 1회. | 0.5s | 1 | P3 | 3D · -5 dB · ≤4/초 · 동시 2 |
| MEGA_Step 🆕 | 체스메가트론 발걸음 | 체스메가트론 다리가 땅에 닿을 때마다(Rig.cs 다리 plant). | 0.65s | 1 | P2 | 3D · -2 dB · ≤2/초 · 동시 2 |

## 6. 효과음 (sfx ×0.75) — 87개 id / 81회 생성

| ID | 이름 | 재생 조건 | 길이 | 변형/루프 | 우선 | 공간 · 음량 · 중복 정책 |
|---|---|---|---|---|---|---|
| ATK_Charge | 돌진(로열 차지/러시) | 킹 돌진 공격·강공 러시 시작. | 0.6s | 1 | P1 | 3D · -1 dB · ≤4/초 · 동시 2 |
| ATK_Whip_1 | 1타 휘두르기 | 콤보 1타(R→L) 및 아이템 연출 컷. | 0.4s | 1 | P1 | 3D · -4 dB · ≤8/초 · 동시 3 |
| ATK_Whip_2 | 2타 휘두르기 | 콤보 2타(L→R), 검파·번개 컷·공전 탄환 발사. | 0.4s | 재사용(ATK_Whip_1 +2st) | P1 | 3D · -4 dB · ≤8/초 · 동시 3 |
| ATK_Cyclone | 3타 회오리 | 콤보 3타 2회전, 회전 폭풍 스킬(0.5초 간격 반복). | 0.85s | 1 | P1 | 3D · -4 dB · ≤3/초 · 동시 2 |
| ATK_Meteor_Jump | 4타 도약 | 로열 메테오 도약+공중제비. | 0.6s | 재사용(ATK_Stomp_Jump +2st) | P1 | 3D · -3 dB · ≤2/초 · 동시 1 |
| ATK_Meteor_Slam | 4타 메테오 낙하 | 메테오 착지, 대지 폭발 마무리, 블랙홀 종료 폭발. | 1.2s | 1 | P1 | 3D · -2 dB · ≤3/초 · 동시 2 |
| ATK_Stomp_Charge | 강공 차징/기 모으기 | 강공 웅크림, 블랙홀·히어로 랜딩 조준, 검파 티어 저음. 여러 아이템에서 공용. | 0.5s | 1 | P2 | 3D · -5 dB · ≤3/초 · 동시 2 |
| ATK_Stomp_Jump | 강공 도약 | 히어로 랜딩/강공 도약. | 0.6s | 1 | P1 | 3D · -3 dB · ≤2/초 · 동시 1 |
| ATK_Stomp_Slam | 강공 착지 (최대 충격) | 강공 임팩트, 히어로 랜딩 착지, 블랙홀 시작. 게임에서 가장 큰 충격음. | 1.5s | 1 | P1 | 3D · 0 dB · ≤2/초 · 동시 2 |
| ATK_NoStamina | 기력 부족 | 기력 없는 공격 시도(2D), 공전 탄환 장전 거부(3D). | 0.35s | 1 | P2 | 2D · -6 dB · ≤3/초 · 동시 1 |
| SKL_Kingdom_Start | 킹데비스탄 시간 정지 시작 | E 스킬 더 킹덤 발동(2D). | 1.2s | 1 | P1 | 2D · -1 dB · 동시 1 |
| SKL_Kingdom_Tick | 킹데비스탄 초침 | 시간 정지 중 0.5초마다(2D, 5초간 10회). | 0.25s | 1 | P1 | 2D · -6 dB · ≤2/초 · 동시 1 |
| SKL_Kingdom_Shatter | 킹데비스탄 해제 | 시간 정지 해제, 유리 깨지듯 시간 복귀(2D). | 1.2s | 1 | P1 | 2D · -1 dB · 동시 1 |
| PL_PerfectDodge | 저스트 회피 / 스테일메이트 | 저스트 회피 성공(슬로우 진입), 스테일메이트 아이템(2D). | 1.1s | 1 | P1 | 2D · -2 dB · ≤2/초 · 동시 1 |
| PL_SlowMo_Loop | 슬로우모션 베드 | 슬로우모션 활성 동안 지속(2D 루프). | 3s 🔁 | 루프 | P2 | 2D · -8 dB · 동시 1 |
| PL_SlowMo_End | 슬로우 해제 | 슬로우모션 종료(2D). | 0.5s | 1 | P2 | 2D · -4 dB · ≤2/초 · 동시 1 |
| HIT_Light | 일반 명중 | 일반 공격/공전 탄환/검파 명중. 호드에서 가장 자주 나는 소리. | 0.22s | 3 | P1 | 3D · -6 dB · ≤12/초 · 동시 6 |
| HIT_Heavy | 강타 명중 | 강공·피니시·강한 검파·반격 명중. | 0.45s | 2 | P1 | 3D · -3 dB · ≤6/초 · 동시 4 |
| HIT_Multi | 다수 명중 레이어 | 5체 이상/3체 이상 동시 명중 시 얹는 레이어. | 0.4s | 재사용(HIT_Light -3st) | P3 | 3D · -5 dB · ≤2/초 · 동시 1 |
| HIT_Armor | 슈퍼아머 막힘 | 슈퍼아머 기물에 명중해도 반응 없을 때, 방어 아이템 반응. | 0.3s | 1 | P2 | 3D · -4 dB · ≤5/초 · 동시 2 |
| HIT_Boss | 퀸/보스 피격 | 퀸·메가트론 명중. | 0.5s | 1 | P2 | 3D · -3 dB · ≤5/초 · 동시 3 |
| HIT_Crit ➕ | 번개 치명타 | 치명타 명중(번개 크리 아이템). 번개 갈라지는 선명한 소리. | 0.5s | 1 | P1 | 3D · -3 dB · ≤6/초 · 동시 3 |
| HIT_Crit_3 ➕ | 3단 번개 치명타 | 3단 크리티컬(썬더 컷) 마무리. IMP_CrackBurst와 함께 재생. | 0.9s | 1 | P1 | 3D · -2 dB · ≤3/초 · 동시 2 |
| IMP_GroundCrack | 바닥 균열 | Vfx.GroundImpact/대지 폭발/강공 차징 3단. | 0.75s | 1 | P1 | 3D · -4 dB · ≤3/초 · 동시 3 |
| IMP_CrackBurst ➕ | 균열 폭발 | 대지 폭발(Earthwake) 균열 터짐, 번개/공전 탄환 강타. 무쌍 핵심 아이템음. | 0.65s | 1 | P1 | 3D · -4 dB · ≤4/초 · 동시 3 |
| IMP_BoardRipple | 체스판 일렁임 | 큰 충격이 판 전체로 퍼질 때(GroundImpact 공통). | 0.9s | 1 | P2 | 3D · -6 dB · ≤3/초 · 동시 2 |
| IMP_Dust | 먼지 | 충격 뒤 퍼지는 먼지. | 0.6s | 1 | P3 | 3D · -9 dB · ≤4/초 · 동시 2 |
| STG_Flinch | 경직 | 일반 기물 경직. 에픽 아이템 연출 공용. | 0.28s | 1 | P2 | 3D · -7 dB · ≤8/초 · 동시 4 |
| STG_Vulnerable | 무방비 진입 | 체간 붕괴로 무방비 상태 진입. 차지 준비 완료 신호로도 사용. | 0.8s | 1 | P1 | 3D · -4 dB · ≤3/초 · 동시 2 |
| STG_Vulnerable_Loop | 무방비 유지 루프 | 무방비 상태 동안 기물 머리 위에서 지속(루프). | 2s 🔁 | 루프 | P3 | 3D · -10 dB · 동시 2 |
| STG_Break | 체간 파괴 | 강공/차지 아이템의 체간 파괴. | 1.1s | 1 | P1 | 3D · -2 dB · ≤3/초 · 동시 2 |
| STG_Pop | 살짝 띄움 | 기물이 살짝 공중에 뜸. | 0.3s | 1 | P1 | 3D · -6 dB · ≤6/초 · 동시 3 |
| STG_Launch | 높게 띄움 | 강제 런치 업어퍼. | 0.7s | 1 | P1 | 3D · -4 dB · ≤4/초 · 동시 2 |
| STG_Juggle | 공중 연타 | 공중 체공 중 추가 타격(저글). | 0.28s | 재사용(STG_Pop +3st) | P2 | 3D · -6 dB · ≤8/초 · 동시 3 |
| STG_AirLand | 공중 낙하 착지 | 런치 후 바닥에 떨어짐. | 0.55s | 1 | P1 | 3D · -4 dB · ≤5/초 · 동시 3 |
| THR_Grab | 붙잡기 | 반격 투척 시작. | 0.4s | 1 | P1 | 3D · -3 dB · ≤2/초 · 동시 1 |
| THR_Swing_Loop | 회전 휘두르기 루프 | 잡은 기물을 돌리는 동안(메가트론 휠 패턴 포함). | 1s 🔁 | 루프 | P1 | 3D · -4 dB · 동시 1 |
| THR_SwingHit | 휘두르는 중 명중 | 휘두른 기물이 다른 기물을 침/공전 탄환 강타. | 0.3s | 1 | P2 | 3D · -4 dB · ≤6/초 · 동시 3 |
| THR_Release | 던지기/마무리 방출 | 투척 해제, 회전 폭풍·검파 시작. | 0.55s | 1 | P1 | 3D · -3 dB · ≤4/초 · 동시 2 |
| THR_Fly | 날아가는 기물 | 투척된 기물 공중 비행. | 0.8s | 재사용(ATK_Cyclone -3st) | P3 | 3D · -5 dB · ≤2/초 · 동시 1 |
| THR_Land | 던진 기물 착지 | 던져진 기물 충돌/폭발. | 1.1s | 1 | P1 | 3D · -2 dB · ≤2/초 · 동시 1 |
| CTR_Impact | 반격 명중 스팅어 | 보스 반격 명중(2D). | 0.9s | 1 | P1 | 2D · -2 dB · 동시 1 |
| CTR_Break | 반격 체간 파괴 스팅어 | 무방비 보스 반격→체간 파괴(2D). | 1.4s | 1 | P1 | 2D · -1 dB · 동시 1 |
| PL_Hurt | 킹 피격 | 킹이 피해를 입음. | 0.4s | 2 | P1 | 3D · -2 dB · ≤4/초 · 동시 2 |
| PL_Hurt_Heavy | 킹 큰 피해 | 24 이상 피해. | 0.6s | 재사용(PL_Hurt -4st) | P2 | 3D · -1 dB · ≤2/초 · 동시 1 |
| PL_LowHP_Loop | 저체력 심장박동 | 체력 위험 구간 지속(2D 루프). | 2s 🔁 | 루프 | P2 | 2D · -9 dB · 동시 1 |
| PL_Heal | 회복 | 플라스크 사용/아이템 회복. | 1s | 1 | P1 | 3D · -3 dB · ≤2/초 · 동시 1 |
| PL_Dodge_Recharge | 회피 충전/장전 피드백 | 회피 1회 충전. 공전 탄환·히어로 랜딩 등 여러 아이템의 "준비 완료" 신호로도 쓰임. | 0.25s | 재사용(UI_LockOn +3st) | P3 | 2D · -6 dB · ≤4/초 · 동시 2 |
| PL_Death | 킹 사망 | 킹 사망(2D). | 2.5s | 1 | P1 | 2D · -1 dB · 동시 1 |
| PL_ReturnToStart | 시작 위치 복귀 | 클래식 모드 라운드 사이 e1 복귀. | 0.5s | 재사용(PL_Heal +2st) | P3 | 3D · -5 dB · ≤1/초 · 동시 1 |
| SPD_MomentumMax ➕ | 콤보 랭크업 / 모멘텀 최대 | 콤보 랭크가 오를 때마다(ComboAura.RankUp) + 모멘텀 최대 스택. | 0.6s | 1 | P1 | 3D · -3 dB · ≤2/초 · 동시 1 |
| SPD_Overdrive_On ➕ | 오버드라이브 시작 | 속도 아이템 오버드라이브 발동. | 0.8s | 1 | P2 | 3D · -3 dB · ≤1/초 · 동시 1 |
| SPD_Overdrive_Off ➕ | 오버드라이브 종료 | 오버드라이브 해제. | 0.6s | 재사용(SPD_Overdrive_On 0st) | P2 | 3D · -5 dB · ≤1/초 · 동시 1 |
| SPD_SonicBoom ➕ | 소닉붐 | 속도 아이템 음속 돌파 충격파. | 0.7s | 1 | P2 | 3D · -3 dB · ≤2/초 · 동시 1 |
| ITM_OrbitSeat 🆕 | 공전 탄환 안착 클릭 | 공전 탄환이 부채꼴 슬롯에 안착할 때(탄환마다, 발당 피치 상승). | 0.12s | 1 | P2 | 3D · -8 dB · ≤8/초 · 동시 3 |
| PAT_CannonFire 🆕 | 포대 발사 | 무쌍 포대(Battery) 패턴: 차선 발사(LaneBlast) 순간. | 1s | 1 | P2 | 3D · -2 dB · ≤2/초 · 동시 2 |
| PAT_ShellIncoming 🆕 | 포격 낙하 예고 | 무쌍 포격(Bombardment) 포탄 발사\~낙하(BombardWarn 동안). 착지는 기존 IMP_GroundCrack/IMP_BoardRipple. | 1.5s | 1 | P2 | 3D · -4 dB · ≤3/초 · 동시 2 |
| EN_Spawn | 기물 등장 | 기물이 판에 놓임. 호드 보충 시 초당 여러 번 → 매우 작게. | 0.55s | 1 | P1 | 3D · -9 dB · ≤4/초 · 동시 3 |
| EN_Windup | 공격 예비 동작 | 적 공격 준비(적색 발광). 전투 가독성용으로 또렷하게. | 0.75s | 1 | P1 | 3D · -5 dB · ≤5/초 · 동시 3 |
| EN_Telegraph | 공격 범위 경고 | 공격 범위 표시 생성. | 0.5s | 1 | P2 | 3D · -8 dB · ≤4/초 · 동시 2 |
| EN_Death_Crack | 사망 균열 | 기물 사망 직전 금이 감. 호드 처치마다 나는 가장 빈번한 소리 중 하나. | 0.32s | 2 | P1 | 3D · -7 dB · ≤10/초 · 동시 6 |
| EN_Crumble | 사망 붕괴 | 기물 붕괴. 크기에 따라 피치 조절(폰 높게→룩/퀸 낮게). | 1.5s | 2 | P1 | 3D · -6 dB · ≤6/초 · 동시 4 |
| EN_Debris | 잔해 | 파편이 튀고 굴러감. | 0.4s | 1 | P3 | 3D · -10 dB · ≤8/초 · 동시 4 |
| PAWN_Thrust | 폰 찌르기 | 폰 찌르기 공격 방출. | 0.35s | 1 | P1 | 3D · -6 dB · ≤6/초 · 동시 3 |
| KNIGHT_Leap | 나이트 도약 | 나이트가 킹에게 도약. | 0.7s | 1 | P1 | 3D · -4 dB · ≤4/초 · 동시 2 |
| KNIGHT_Land | 나이트 착지 | 나이트 도약 착지 공격 순간. | 0.55s | 1 | P1 | 3D · -3 dB · ≤4/초 · 동시 2 |
| BISHOP_Align | 비숍 정렬 | 비숍이 대각선 공격 슬롯에 정렬. | 0.45s | 재사용(ROOK_Align +5st) | P2 | 3D · -8 dB · ≤3/초 · 동시 2 |
| BISHOP_Charge | 비숍 대각 돌진 | 비숍/팬텀 돌진, 메가트론 스윕. | 0.7s | 1 | P1 | 3D · -4 dB · ≤4/초 · 동시 2 |
| ROOK_Align | 룩 정렬 | 룩 가로/세로 정렬. | 0.55s | 1 | P2 | 3D · -7 dB · ≤3/초 · 동시 2 |
| ROOK_Ram | 룩 돌진 | 룩 차선 돌진(무쌍 돌격 차선 포함). | 1.1s | 1 | P1 | 3D · -3 dB · ≤3/초 · 동시 3 |
| ROOK_Slam | 룩 내려찍기 | 룩/구역 공격 착지. | 0.9s | 1 | P1 | 3D · -2 dB · ≤3/초 · 동시 2 |
| ROOK_WallHit | 룩 벽 충돌 | 돌진 후 판 가장자리 충돌. | 0.65s | 재사용(ROOK_Slam -2st) | P2 | 3D · -3 dB · ≤2/초 · 동시 2 |
| QUEEN_Intro | 퀸 등장 | 퀸 착지·등장 완료 시(2D). | 2.5s | 1 | P1 | 2D · -2 dB · 동시 1 |
| QUEEN_Dash | 퀸 대시 | 퀸 연속 대시 방출. | 0.32s | 재사용(BISHOP_Charge +3st) | P1 | 3D · -4 dB · ≤5/초 · 동시 2 |
| QUEEN_Leap | 퀸 도약 | 퀸/메가트론 점프 방출. | 0.7s | 1 | P1 | 3D · -3 dB · ≤2/초 · 동시 1 |
| QUEEN_Land | 퀸 착지 | 퀸/메가트론 도약 착지. | 0.9s | 1 | P1 | 3D · -2 dB · ≤2/초 · 동시 1 |
| QUEEN_Check_Windup | 체크 슬램 준비 | 퀸 슬램/구역 공격 예비 동작. | 1.2s | 1 | P1 | 3D · -4 dB · ≤2/초 · 동시 1 |
| QUEEN_Check_Slam | 체크 슬램 | 퀸 슬램/구역 착탄, 메가트론 앉기/폭풍. | 1.8s | 1 | P1 | 3D · 0 dB · ≤2/초 · 동시 1 |
| QUEEN_Summon | 폰 소환 | 퀸 체력 절반 이하 소환(2D/3D). | 1.5s | 1 | P1 | 3D · -3 dB · ≤1/초 · 동시 1 |
| QUEEN_Phase2 | 2페이즈 분노 | 퀸 2페이즈, 메가트론 프로모션(2D). | 1.5s | 1 | P2 | 2D · -2 dB · 동시 1 |
| QUEEN_Stagger | 퀸 경직 | 퀸 체간 경직(IsBoss 경직). | 0.8s | 1 | P2 | 3D · -4 dB · ≤2/초 · 동시 1 |
| QUEEN_Death | 퀸 사망 | 퀸 처치. 판 위 대붕괴. | 4s | 1 | P1 | 3D · -1 dB · 동시 1 |
| GAME_RoundStart | 시작/강화 단계 스팅어 | 무쌍 시작, 2분마다 군대 강화, 클래식 라운드 시작(2D). 시작 시 BGM과 겹치므로 짧게. | 1.3s | 1 | P1 | 2D · -3 dB · 동시 1 |
| GAME_FinalRound | 보스/경고 스팅어 | 퀸·메가트론 등장, 5의 배수 강화 단계 (2D). | 2.2s | 1 | P1 | 2D · -2 dB · 동시 1 |
| GAME_FormationWarn ➕ | 진형/편성 예고 | 무쌍 진형·편성 3초 전 예고(2D). 보스 스팅어보다 가볍게. | 1s | 1 | P2 | 2D · -5 dB · ≤1/초 · 동시 1 |
| GAME_FormationStart ➕ | 진형 착지 | 무쌍 편성 착지(2D). | 0.6s | 재사용(EN_Spawn -2st) | P3 | 2D · -6 dB · 동시 1 |
| XP_ShardCollect 🆕 | 경험치 파편 수거 | 킹이 경험치 파편을 수거할 때(호드 처치 후 연속 수거 → 매우 작게, 초당 제한). | 0.15s | 2 | P1 | 3D · -12 dB · ≤10/초 · 동시 3 |

## 7. UI (sfx 게인 ×0.75) — 13개 id / 7회 생성

| ID | 이름 | 재생 조건 | 길이 | 변형/루프 | 우선 | 공간 · 음량 · 중복 정책 |
|---|---|---|---|---|---|---|
| PL_Heal_Empty | 회복 없음 | 플라스크 없을 때 사용 시도(2D). | 0.25s | 재사용(PL_Dodge_Empty -3st) | P3 | 2D · -6 dB · ≤3/초 · 동시 1 |
| PL_Dodge_Empty | 회피 횟수 없음 | 구르기 횟수 없을 때 시도(2D). | 0.2s | 1 | P2 | 2D · -5 dB · ≤3/초 · 동시 1 |
| GAME_Pause | 일시정지 | 일시정지 진입(2D). 해제는 UI_Back. | 0.35s | 1 | P2 | 2D · -4 dB · 동시 1 |
| UI_Title_Start | 게임 시작 | 타이틀에서 시작/재시작/계속(2D). | 1s | 1 | P1 | 2D · -2 dB · 동시 1 |
| UI_Hover | 메뉴 이동 | 타이틀/결과/카드 포커스 이동(2D). | 0.1s | 1 | P1 | 2D · -8 dB · ≤8/초 · 동시 2 |
| UI_Confirm | 선택/확인 | 메뉴 선택, 카드 선택, 리롤, 연습장 토글(2D). | 0.3s | 1 | P1 | 2D · -4 dB · ≤6/초 · 동시 2 |
| UI_Back | 취소/닫기 | 취소, 일시정지 해제, 스킬 조준 취소, 리롤 불가(2D). | 0.25s | 재사용(UI_Confirm -4st) | P2 | 2D · -5 dB · ≤6/초 · 동시 2 |
| UI_LockOn | 락온 | 락온 지정(2D). | 0.25s | 1 | P1 | 2D · -6 dB · ≤4/초 · 동시 1 |
| UI_LockOff | 락온 해제 | 락온 해제(2D). | 0.15s | 재사용(UI_LockOn -5st) | P2 | 2D · -8 dB · ≤4/초 · 동시 1 |
| UI_LockSwitch | 락온 전환 | 락온 대상 전환(2D). | 0.12s | 재사용(UI_Hover +4st) | P3 | 2D · -9 dB · ≤5/초 · 동시 1 |
| UI_DamagePopup | 데미지 숫자 틱 | 데미지 숫자 표시(2D). 호드에서 초당 수십 회 → 기본 꺼짐 권장. | 0.08s | 재사용(UI_Hover +6st) | P3 | 2D · -18 dB · ≤6/초 · 동시 1 |
| UI_StaminaLow | 기력 경고 | 기력 25% 이하 진입 시 1회(2D). | 0.5s | 재사용(ATK_NoStamina -2st) | P3 | 2D · -8 dB · ≤1/초 · 동시 1 |
| UI_LevelUp 🆕 | 레벨업/보상 카드 열림 | 무쌍 레벨업·퀸 보상 상자로 아이템 카드 화면이 열릴 때(2D). | 1s | 1 | P1 | 2D · -2 dB · 동시 1 |

## 8. 개발팀 인계 — 신규 id와 코드 변경 제안 (Assets/Scripts는 이 작업에서 수정하지 않음)

| 신규 ID | 시작/정지 | 코드 변경 |
|---|---|---|
| BGM_Battle_Rising | 시작: MusouDirector.RisingPressure가 true가 되는 순간 BGM_Battle에서 4초 크로스페이드(같은 재생 위치 유지). 정지: RisingPressure false / 보스 등장 시 페이드. | MusouDirector.Update에서 RisingPressure 변화 시 Sfx.Play("BGM_Battle_Rising") 또는 Sfx.Play("BGM_Battle") 호출 (음악 매니저가 크로스페이드). |
| BGM_Megatron | 시작: SpawnMegatron(GAME_FinalRound 직후). 정지: 메가트론 격파 시 즉시 페이드아웃 1초 → GAME_Victory 스팅어. | MusouDirector.SpawnMegatron의 Sfx.Play("BGM_Boss")를 "BGM_Megatron"으로 교체. |
| BGM_Hall_Battle | 시작: 클래식 라운드 시작(StartWave, 보스 아님). 정지: 라운드 클리어(GAME_RoundClear) 시 페이드아웃, 다음 라운드에서 재시작. | GameManager.cs:253 Sfx.Play(boss ? "BGM_Boss" : "BGM_Battle") → "BGM_Hall_Battle". |
| BGM_Results | 시작: GameState.Dead 또는 Victory 진입 후 스팅어 길이(4\~5초) 뒤 2초 페이드인. 정지: 타이틀/재시작 시 페이드아웃. | GameManager.OnPlayerDied / 승리 분기에서 스팅어 후 Sfx.Play("BGM_Results") (음악 매니저가 지연 처리). |
| AMB_Classroom | 시작: StartMusou(AMB_Hall 크로스페이드 교체). 정지: 타이틀 복귀/클래식 시작. | GameManager.StartMusou에 Sfx.Play("AMB_Classroom") 추가, 무쌍일 땐 첫 프레임 AMB_Hall 호출 생략. |
| MEGA_Step | 다리가 착지할 때마다 원샷 (중지 없음). | ChessMegatron.Rig.cs:775 Sfx.Play("KNIGHT_Hop", planted[l]) → "MEGA_Step". |
| ITM_OrbitSeat | 탄환 안착마다 원샷. k번째 발은 피치 +k*0.5반음. | OrbitBullets.cs:893 Sfx.Play("UI_Hover", fx.P.FlatPos) → "ITM_OrbitSeat" (UI_Hover를 전투 효과로 재사용하던 것을 분리). |
| PAT_CannonFire | 차선 경고 종료 직후 발사 순간 원샷. | MusouPatterns Battery Case default의 LaneBlast 직후에 Sfx.Play("PAT_CannonFire", rook 위치) 추가. |
| PAT_ShellIncoming | 포탄 생성 시 착탄 위치에서 재생(경고 시간과 길이 맞춤). | MusouPatterns Bombardment의 shells.Add 직후 Sfx.Play("PAT_ShellIncoming", 착탄 위치) 추가. |
| XP_ShardCollect | 수거마다 원샷. 연속 수거 시 피치 +0.3반음씩 올라 8회에서 리셋. | 경험치 파편 수거 지점에 Sfx.Play("XP_ShardCollect", pos) 추가 (SoundList.md §10에 이미 요청된 id). |
| UI_LevelUp | EnterUpgrade 진입 시 1회 (게임은 정지 상태라 unscaled 재생 필요). | GameManager.EnterUpgrade(boss: bool) 시작에 Sfx.Play("UI_LevelUp") 추가. |

- **음악/앰비언스 매니저 필요**: 현재 `Sfx.Play`는 이벤트만 발행하고 정지·크로스페이드 API가 없습니다. 음악·앰비언스·루프 id는 `Sfx.Stop(id, fade)` / `Sfx.PlayMusic(id, crossfade)` 류가 필요합니다.
- **루프 정지 이벤트 필요**: PL_SlowMo_Loop(EndSlowMo), PL_LowHP_Loop(체력 회복/사망), STG_Vulnerable_Loop(무방비 종료·사망), THR_Swing_Loop(THR_Release 시). EN_Move_Slide는 정지 이벤트가 없어 짧은 원샷으로 제작.
- **id 재사용 정리**: OrbitBullets.cs:893가 UI_Hover를 전투 효과로 재사용 중 → ITM_OrbitSeat. 메가트론 발걸음(ChessMegatron.Rig.cs:775)이 KNIGHT_Hop → MEGA_Step. GameManager.cs:253 클래식 전투곡 BGM_Battle → BGM_Hall_Battle(BGM_Battle은 무쌍 전용).
- **무쌍 BGM 분기**: StartMusou는 이미 BGM_Battle을 호출. 압박 구간 전환(BGM_Battle_Rising)·퀸 후 복귀·AMB_Classroom 교체는 위 표대로 추가.
- 호드 반복음 throttle(maxPerSecond/maxVoices)은 사운드 플레이어에서 id별로 적용: HIT_Light 12/초·6보이스, EN_Death_Crack 10/초, EN_Crumble 6/초, EN_Spawn 4/초, XP_ShardCollect 10/초, UI_DamagePopup은 기본 꺼짐 권장.
- Sfx.Gain의 접두어 판정(BGM_/AMB_만 음악 슬라이더)은 JSON category 조회로 교체 권장 (GAME_Victory/Defeat/RoundClear 스팅어는 music 카테고리).

## 9. QA 인계 점검 항목 (생성·엔진 재생 후)

1. 청취: 음악 > 효과음 > 폴리 > 앰비언스 순서로 들리는지, 호드 10분 이상 전투에서 HIT_Light/EN_Death_Crack/EN_Crumble가 음악을 가리지 않는지.
2. 루프: 모든 loop 에셋 이음새 클릭/튐 없음, BGM_Battle ↔ BGM_Battle_Rising 크로스페이드 박자 일치.
3. 전환: 퀸 등장/처치, 메가트론 등장/격파, 사망, 타이틀↔게임, 일시정지/해제에서 음악이 겹치거나 끊기지 않는지, 무음 구간 없음.
4. 동시 재생: 140체 호드 + 공전 탄환/대지 폭발/블랙홀/메테오 동시 사용 시 클리핑(마스터 -1 dBFS) 없음, 보이스 한도 24 초과 시 P3부터 스틸되는지.
5. 성능: 재생 이벤트 폭주 구간 프레임 드롭, 로드/메모리(음악은 스트리밍), 3D 컷오프 동작.
6. 무음/누락: 코드가 재생하는 111개 id 전부 에셋이 매핑되는지(누락 시 로그), 재사용(alias) 피치 적용 확인.
7. 슬로모/킹덤 중 SFX 피치·로우패스, 히트스톱 첫 프레임에 HIT_* 재생(앞 무음 ≤0.01초).

## 10. 상태 (미검증)

- WAV/MP3 파일은 아직 생성·저장되지 않았습니다 (VARCO 계정 로그인·크레딧 비용·상업적 이용 조건 확인 및 사용자 승인 후 진행).
- 엔진 재생·전환·루프·클리핑은 확인하지 못했으므로 모두 **미검증**입니다. 후보 3개를 듣고 고르는 절차는 생성 단계에서 진행합니다. 위 생성 횟수(110)는 id×변형 기준이며, VARCO가 한 번 생성에 후보를 몇 개 내는지/크레딧을 어떻게 차감하는지는 계정에서 확인 전이라 예상 소비량은 미확정입니다.

## 11. 엔진 재생 (구현, 청취 미검증)

- 플레이어: `Assets/Scripts/Core/SoundPlayer.cs` (자동 생성, 씬 간 유지) — `Sfx.Played`/`Sfx.Stopped` 구독. 런타임 표: `Assets/Resources/Audio/sound_table.json` (이 JSON에서 `Docs/Sound/build_sound_table.js`로 재생성, 손으로 고치지 않음).
- 파일 위치: `Resources.Load`라서 **`Assets/Resources/Audio/<folder 하위경로>/<id>[_NN].wav`** 에 있어야 재생됨 (`Assets/Audio/...`는 로드 불가). 하위 폴더 없이 `Assets/Resources/Audio/<Music|Ambience|SFX|Foley|UI>/` 바로 아래에 둬도 찾음. 음악·앰비언스는 .ogg도 가능. 없는 파일은 건너뜀(개발 빌드에서 파일당 경고 1회).
- 루프 정지: `Sfx.Stop(id)` / `Sfx.Stop(id, 가까운 위치)`. 새 오디오 파일은 `Assets/Scripts/Editor/SoundImport.cs`가 처음 임포트할 때 음악·앰비언스 스트리밍, 효과음 Decompress On Load, 3D id 모노로 설정.
