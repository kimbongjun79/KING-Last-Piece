# ♟️ KING: 마지막 기물 (KING: The Last Piece)

> 마지막 남은 흰 킹이 되어, 체스의 이동 규칙으로 공격해 오는 흑색 기물들과 싸우는 1인용 실시간 액션 게임입니다.

[Release v1.0.0](https://github.com/kimbongjun79/KING-Last-Piece/releases/tag/v1.0.0) · [itch.io](https://snailhouse-99.itch.io/chess-king) · [시연 영상](https://github.com/kimbongjun79/KING-Last-Piece/releases/download/v1.0.0/KLP_Promo_Gameplay_KR.mp4)

---

## 목차

- [졸업작품 제출물](#졸업작품-제출물)
- [프로젝트 소개](#프로젝트-소개)
- [주요 특징](#주요-특징)
- [조작법](#조작법)
- [게임 플레이 흐름](#게임-플레이-흐름)
- [핵심 시스템](#핵심-시스템)
- [개발 환경](#개발-환경)
- [시작 가이드](#시작-가이드)
- [프로젝트 구조](#프로젝트-구조)
- [아키텍처](#아키텍처)
- [배포](#배포)
- [크레딧](#크레딧)
- [개발자](#개발자)

---

## 졸업작품 제출물

**소프트웨어학과 · 32180616 김봉준 · 1인 개발**

| 제출물 | 위치 |
| --- | --- |
| 소스 코드 | 이 저장소 (`Assets/Scripts`, `Assets/Resources`, `ProjectSettings`, `Packages`) |
| 설계 및 구현 문서 | [설계 및 구현 문서](Docs/설계_및_구현_문서.md), [발표자료 PPTX](Docs/Presentation/KING_LastPiece_졸업작품.pptx) |
| 실행 파일 패키지 | [Release v1.0.0](https://github.com/kimbongjun79/KING-Last-Piece/releases/tag/v1.0.0) — `KING_The_Last_Piece_Windows_v1.0.0.zip` (Windows 64-bit, 압축 해제 후 `KING.exe`) |
| 시연 동영상 | [KLP_Promo_Gameplay_KR.mp4](https://github.com/kimbongjun79/KING-Last-Piece/releases/download/v1.0.0/KLP_Promo_Gameplay_KR.mp4) (2분 27초, 1080p, Release v1.0.0 첨부) |

## 프로젝트 소개

**KING: 마지막 기물**은 체스판 위에서 펼쳐지는 3인칭 아레나 액션 게임입니다. 모든 백색 기물이 쓰러진 뒤, 플레이어는 마지막 남은 **흰 킹**을 조작해 흑색 군대와 맞섭니다. 칼 대신 대리석 몸 전체를 휘둘러 공격하고, 구르기로 적의 공격을 피합니다.

턴을 번갈아 두는 체스 게임은 아닙니다. **체스 기물의 이동 규칙을 실시간 공격 패턴으로 바꾼 게임**입니다. 룩은 직선으로 돌진하고, 비숍은 대각선을 가르며, 나이트는 뛰어들고, 여왕은 여러 패턴을 조합합니다. 체스를 몰라도 바닥의 위험 표시와 적의 움직임을 보고 대응할 수 있습니다.

일반 모드에서는 적의 패턴을 읽는 전투를, 서바이벌(무쌍) 모드에서는 몰려오는 적을 물리치며 아이템을 조합하는 성장을 즐길 수 있습니다.

## 주요 특징

- **자세 게이지(체간)**: 공격으로 적의 균형을 무너뜨리고, 강공격이나 반격으로 빈틈을 크게 벌립니다.
- **타이밍 회피와 반격**: 공격 직전에 구르면 시간이 느려지고, 적을 잡아 던지는 로열 스로우나 보스 반격으로 이어집니다.
- **눈으로 읽는 공격 예고**: 위험한 칸을 붉게 표시하고 타격 시점에 맞춘 흰 신호로 회피 타이밍을 알려 줍니다.
- **일반 모드 10라운드**: 기물별 패턴과 협공을 익히고 여왕·다크 퀸·최종 보스에 도전합니다.
- **서바이벌(무쌍) 모드**: 66종 아이템으로 나만의 조합을 만들고, 20분에 등장하는 최종 보스를 쓰러뜨립니다.
- **영구 강화와 온라인 순위**: 무쌍에서 얻은 코인으로 다음 도전의 킹을 강화하고, 두 모드의 기록을 온라인 순위에 남깁니다.
- **한국어·영어 / 게임패드 지원**: 키보드·마우스 또는 패드로 플레이할 수 있습니다.

## 조작법

| 동작 | 키보드 / 마우스 | 게임패드 |
| --- | --- | --- |
| 이동 / 달리기 | WASD / Shift | 왼쪽 스틱 / L3 |
| 카메라 | 마우스 이동 | 오른쪽 스틱 |
| 약공격 (누르고 있으면 연속 공격) | 좌클릭 / J | RB |
| 강공격 (누르며 충전, 놓으면 돌진) | 우클릭 / K | RT |
| 구르기 (최대 3회 연속) | Space | B |
| 로열 스로우 (완벽한 회피 직후) | 좌클릭 | RB |
| 락온 (적에게 시점 고정) | Q / Tab / 마우스 가운데 버튼 | R3 |
| 회복 (일반 모드) | R | X |
| E 스킬 (무쌍 모드) | E | Y |
| 일시정지 | Esc | Start |

처음 플레이한다면 일반 모드 타이틀에서 **튜토리얼**을 선택하세요. L3·R3는 각각 왼쪽·오른쪽 스틱을 누르는 입력입니다.

## 게임 플레이 흐름

```text
타이틀
  ├─ 일반 모드
  │    └─ 1~10라운드
  │         ├─ 5라운드: 여왕 / 9라운드: 다크 퀸
  │         └─ 10라운드: 최종 보스 체스메가트론
  └─ 서바이벌(무쌍) 모드
       └─ 적 처치 → 경험치 → 레벨업 카드 선택 → 아이템 조합
            ├─ 5·10·15분: 여왕 보스
            └─ 20:00: 최종 보스 체스메가트론
  → 결과·기록 → 킹 강화(무쌍) → 다음 도전
```

무쌍 모드는 20분을 버티는 것만으로 끝나지 않으며, **최종 보스를 처치해야 클리어**합니다. 킹의 영구 강화는 무쌍 모드에 적용됩니다.

| 씬 | 역할 |
| --- | --- |
| `Assets/Scenes/NormalMode.unity` | 일반 모드 및 타이틀 |
| `Assets/Scenes/EndlessMode.unity` | 서바이벌(무쌍) 모드 |
| `Assets/Scenes/Practice.unity` | 훈련소 및 가이드 튜토리얼 |

## 핵심 시스템

### 전투·자세 게이지

- `PlayerController`: 이동·연속 공격·차징 강공격·회피·반격과 공통 피해 처리를 담당합니다.
- `Actor`: 플레이어와 적이 공유하는 체력 및 피격 피드백의 기반입니다.
- `EnemyBase`: 적의 상태 전이와 피해·체간·취약·체간 파괴를 처리합니다.
- `StaggerController`: 일반 기물의 피격 경직·띄우기·밀림 반응을 관리합니다.

### 적 AI와 공격 예고

- `EnemyBase`: 기물 AI의 공통 상태 머신과 공격 도달 시간 계산을 제공합니다.
- `QueenEnemy`: 여왕과 다크 퀸의 복합 공격 패턴을 실행합니다.
- `ChessMegatron`: 최종 보스의 공격 패턴과 페이즈를 관리합니다.
- `Telegraph`: 공격 범위와 타격 시점을 바닥 표시로 전달합니다.

### 아이템 효과 엔진

- `ItemCatalog`: 66종 아이템의 정의·등급·제시 조건과 선택 후보를 관리합니다.
- `EffectHub`: 공격·명중·치명·회피·처치 등 전투 이벤트를 아이템 효과에 전달합니다.
- `ItemEffect`: 아이템 효과가 공통 이벤트에 반응할 수 있는 확장 지점입니다.
- `HitContext`: 피해 종류와 공격 상황을 공통 피해 처리 경로에 전달합니다.

### 서바이벌 진행

- `MusouDirector`: 시간대별 적 성장·생성·경험치·레벨업과 보스 등장을 관리합니다.
- `MusouPatterns`: 시간대에 맞는 적 편성 패턴을 정의합니다.
- `MetaProgress`: 코인과 킹 영구 강화를 로컬에 저장합니다.
- `OnlineBoard`: UGS 인증 및 모드별 온라인 순위 제출·조회를 담당합니다.

### 자동 검증 도구

- `MusouBot`: 실제 입력 경로를 사용해 이동·공격·회피·아이템 선택을 자동화합니다.
- `RoundShots`: 일반 라운드의 자동 캡처를 담당합니다.
- `MegatronShots`: 최종 보스의 패턴과 반격 장면을 자동 캡처합니다.
- `MusouTelemetry`: 무쌍 진행 중 성능과 전투 지표를 CSV로 기록합니다.

자동화는 반복 관찰과 비교를 돕는 개발 도구이며, 사람의 플레이 감각이나 모든 상황의 정상 동작을 보장하는 테스트를 대신하지 않습니다.

## 개발 환경

| 항목 | 내용 |
| --- | --- |
| Engine | Unity `6000.3.23f1` |
| Render Pipeline | Universal Render Pipeline (URP) `17.3.0` |
| 입력 | Unity Input System `1.20.0` |
| 온라인 서비스 | Unity Gaming Services — Authentication `3.8.0`, Leaderboards `2.3.4` |
| Language | C# |
| Target | Windows 64-bit |
| 개발 도구 | AI 코딩 에이전트 omp + Claude |
| 제작 보조 | VARCO 3D · VARCO Sound |

패키지 의존성은 [`Packages/manifest.json`](Packages/manifest.json)에서 확인할 수 있습니다.

## 시작 가이드

### 실행 파일로 바로 플레이

1. [Release v1.0.0](https://github.com/kimbongjun79/KING-Last-Piece/releases/tag/v1.0.0)에서 `KING_The_Last_Piece_Windows_v1.0.0.zip`을 받습니다.
2. ZIP 전체를 압축 해제합니다.
3. 같은 폴더의 데이터 파일을 유지한 채 `KING.exe`를 실행합니다.

### 에디터에서 열기

1. 저장소를 클론합니다.

   ```bash
   git clone https://github.com/kimbongjun79/KING-Last-Piece.git
   ```

2. Unity Hub에서 **Add project from disk**로 클론한 프로젝트 루트를 추가합니다.
3. Unity **6000.3.23f1**로 열고 패키지 및 에셋 임포트가 끝날 때까지 기다립니다.
4. `Assets/Scenes/NormalMode.unity`를 열고 **Play**를 누릅니다. 무쌍은 `EndlessMode`, 훈련소는 `Practice` 씬으로 실행할 수 있습니다.

라이트맵은 용량 때문에 저장소에서 제외했습니다. 굽기 전에는 장면이 어둡게 보일 수 있으므로 `KING ▸ Setup` 메뉴에서 해당 씬의 조명을 다시 구워 주세요.

- 일반 모드: `KING ▸ Setup ▸ Rebake Normal Mode Lighting`
- 무쌍 모드: `KING ▸ Setup ▸ Bake Classroom Area Lights`

온라인 순위 연동 구조와 서비스 설정은 [설계 및 구현 문서](Docs/설계_및_구현_문서.md)를 참고하세요.

### 빌드

Unity Editor에서 `KING ▸ Build Game (Windows)`를 선택합니다. 일반 모드·무쌍 모드·훈련소를 포함한 Windows 64-bit 실행 파일이 `Builds/Game/KING.exe`에 생성됩니다.

## 프로젝트 구조

```text
Assets/
├─ Scenes/                 # NormalMode · EndlessMode · Practice
├─ Scripts/
│  ├─ Core/                # 입력, 진행, HUD, 카메라, 저장·서비스
│  ├─ Combat/              # 플레이어, 적 AI, 체간, 전투 수치
│  │  └─ Items/            # 아이템 목록과 전투 이벤트별 효과
│  ├─ Lab/                 # 훈련소, 튜토리얼, 봇, 자동 캡처
│  └─ Editor/              # 씬 구성, 조명 굽기, Windows 빌드
└─ Resources/              # 런타임 모델·재질·UI·오디오·밸런스 데이터
Docs/
├─ 설계_및_구현_문서.md    # 제출용 설계·구현 설명
├─ 개발_상세_노트.md       # 기존 README 원문: 세부 수치·연출·변경 기록
├─ Presentation/           # 졸업작품 발표자료
├─ Itch/                   # itch.io 소개문과 배포 이미지
├─ Promo/                  # 시연 영상·자막
├─ Sound/                  # 사운드 정책·이벤트 테이블
├─ AttackLab/              # 공격·회피·경직 비교 캡처
└─ Endless/                # 무쌍 모드 비교 캡처
Packages/                  # 패키지 의존성
ProjectSettings/           # Unity 프로젝트 설정
```

## 아키텍처

입력·게임 진행·전투·표현의 책임을 나누고, 밸런스 데이터와 아이템 이벤트로 전투를 확장합니다. 다음은 주요 흐름을 요약한 그림이며 엄격한 단방향 계층이나 모든 호출 관계를 뜻하지 않습니다.

```mermaid
flowchart TD
    Device["키보드 · 마우스 · 게임패드"] --> Input["입력: GameInput"]
    Bot["자동화: MusouBot"] --> Input
    Classic["일반 편성: ClassicRounds"] --> Manager["진행: GameManager"]
    Musou["무쌍 진행: MusouDirector / MusouPatterns"] --> Manager
    Input --> Player["전투: PlayerController"]
    Manager --> Player
    Balance["데이터: Balance / combat_balance.json"] --> Player
    Balance --> Enemy["적 전투: EnemyBase / 기물별 AI"]
    Player --> Damage["공통 피해 처리: DealDamage / Deliver"]
    Hub["아이템: EffectHub / ItemEffect"] <--> Damage
    Damage --> Enemy
    Player --> View["표현: Hud / CameraRig / Vfx / SoundPlayer"]
    Enemy --> View
    Enemy --> Telegraph["공격 예고: Telegraph / TimeToImpact"]
    Musou --> Meta["로컬 저장: MetaProgress / PlayerPrefs"]
    Manager --> Online["외부 서비스: OnlineBoard / UGS 인증 · 리더보드"]
    Manager --> Logs["관찰: MusouTelemetry / CSV"]
```

공통 피해 처리, 회피 판정, 데이터 분리의 설계 이유는 [설계 및 구현 문서](Docs/설계_및_구현_문서.md)에 정리했습니다.

## 배포

- **GitHub Release**: [v1.0.0](https://github.com/kimbongjun79/KING-Last-Piece/releases/tag/v1.0.0)에 Windows 실행 패키지와 시연 영상을 제공합니다.
- **itch.io**: [snailhouse-99.itch.io/chess-king](https://snailhouse-99.itch.io/chess-king)에서 Windows 버전을 내려받을 수 있습니다(한국어·영어 소개, 개발 중 상태). 페이지 자료 원본은 [`Docs/Itch`](Docs/Itch)에 있습니다.

## 크레딧

- **엔진**: Unity / Universal Render Pipeline
- **외부 효과 에셋**: NamuFX, Hovl Studio, Gabriel Aguiar Productions, Tazo FX, AC Little Enchant Mesh VFX, Solodream, Fast Mobile Black Hole URP, Digital Ruby Lightning Bolt
- **AI 제작 보조**: omp + Claude(코딩), VARCO Sound(사운드), VARCO 3D(강화 아이콘)

외부 효과·사운드·아이콘 크레딧은 [배포 소개문](Docs/Itch/description.html)에 기재했습니다. 세부 수치, 연출 결정, 비교 기록과 기존 README 원문은 [개발 상세 노트](Docs/개발_상세_노트.md)에서 확인할 수 있습니다.

## 개발자

| 이름 | 소속 / 학번 | 역할 | GitHub |
| --- | --- | --- | --- |
| 김봉준 | 소프트웨어학과 / 32180616 | 1인 개발 — 기획·구현·통합·배포 | [kimbongjun79](https://github.com/kimbongjun79) |
