# itch.io 페이지 구성안 — KING: The Last Piece

이 폴더의 파일을 itch.io `Create new project` / `Edit game` 화면에 그대로 옮기면 됩니다.
값 옆 [제안 - 개발 기본값]은 정하지 않은 값이라 바꿔도 됩니다.

## 1. 기본 정보 (Edit game)

| 항목 | 값 |
|---|---|
| Title | `KING: The Last Piece` |
| Project URL | `https://<계정>.itch.io/king-the-last-piece` [제안 - 개발 기본값] |
| Short description or tagline | `The last white King against the whole black army — a soulslike chess arena action game.` |
| Classification | Games |
| Kind of project | Downloadable |
| Release status | In development [제안 - 개발 기본값] (정식 공개면 Released) |
| Pricing | No payments 또는 "$0 or donate" [제안 - 개발 기본값] |
| Uploads | `KING_The_Last_Piece_Windows.zip` → "This file will be played on: Windows" 체크 |
| Genre | Action |
| Tags (최대 10) | `chess`, `souls-like`, `hack-and-slash`, `boss-battle`, `arena`, `roguelite`, `dark-fantasy`, `3d`, `singleplayer`, `survivors-like` |
| AI generation disclosure | Yes — 아이콘·사운드 일부를 생성형 AI(VARCO 3D·VARCO Sound)로 만들었으므로 체크하고 "Graphics / Sound" 선택 |
| App store links | 없음 |
| Custom noun | 비워 둠 |
| Community | Comments [제안 - 개발 기본값] |
| Visibility | Draft로 꾸민 뒤 확인하고 Public |

### Metadata (Edit game ▸ More details)

| 항목 | 값 |
|---|---|
| Made with | Unity |
| Inputs | Keyboard, Mouse, Xbox controller (Gamepad) |
| Accessibility | Configurable controls 아님 — 비워 둠 / Subtitles 없음 |
| Languages | Korean, English |
| Average session | About a half-hour |
| Multiplayer | 없음 (온라인 순위만) |

## 2. 이미지

| 용도 | 파일 | 규격 |
|---|---|---|
| Cover image | `cover_630x500.png` | 630×500 (315:250), 3 MB 이하 |
| Screenshots (3\~5장) | `screenshots/01~05_*.jpg` | 1920×1080 JPG, 각 0.3 MB |
| 배너 (Edit theme ▸ Banner) | `banner_960x300.png` | 960×300 |
| 본문 GIF (설명에 삽입) | `gifs/normal_mode.gif`, `gifs/musou_horde.gif`, `gifs/megatron_boss.gif` | 540×304, 각 3 MB 이하 |

스크린샷 순서: ① 일반 모드 협공 ② 여왕 패턴 ③ 무쌍 난전 ④ 체스메가트론 ⑤ 킹 강화 화면.

## 3. 테마 (Edit theme)

| 항목 | 값 |
|---|---|
| Background | `#07080D` |
| Inner background (본문 배경) | `#10131C` |
| Text | `#D9D4C7` |
| Link | `#E0B45C` (황동 — 타이틀 강조색) |
| Button | `#B8322A` (흑색 군대의 공격 예고 빨강) |
| Border | `#2A2F3D` |
| Header font | `Cinzel` (목록에 없으면 다른 세리프) / Body font `Lato` |
| Layout | Banner 위, 스크린샷은 오른쪽 사이드바 |

## 4. 설명 (Description)

`description.html`을 브라우저로 열어 전체 선택 → 복사 → itch 설명 편집기에 붙여 넣습니다.
GIF는 붙여 넣은 뒤 `[GIF: …]` 자리에 편집기의 이미지 버튼으로 `gifs/` 파일을 올립니다(itch는 외부 로컬 경로 이미지를 가져오지 않음).

## 5. 업로드 파일 만들기

바로 올릴 수 있는 zip을 만들어 두었습니다: `C:\Users\mbc\Documents\KLP_itch_release\KING_The_Last_Piece_Windows.zip` (510 MB, 2026-11-25 작업 상태, 씬 `NormalMode`·`EndlessMode`·`Practice`, 실행 확인함). itch 웹 업로드 한도는 파일당 1 GB입니다.

직접 다시 만들 때:

1. Unity에서 `File ▸ Build Profiles ▸ Windows`, 씬 `NormalMode`·`EndlessMode`·`Practice`(가이드 튜토리얼)가 들어간 상태로 `Build`.
2. 빌드 폴더 전체(`*.exe`, `*_Data`, `UnityPlayer.dll`, `MonoBleedingEdge`, `D3D12`, `UnityCrashHandler64.exe`)를 하나의 zip으로 묶습니다. `*_BurstDebugInformation_DoNotShip` 폴더는 빼세요.
3. itch `Uploads ▸ Upload files`로 zip을 올리고 `Windows` 체크. 새 버전은 같은 업로드 항목의 `Replace`로 바꿉니다.
4. 자주 갱신하려면 butler: `butler push "<빌드폴더>" <계정>/king-the-last-piece:windows --userversion 0.1.0` — 바뀐 파일만 올라가고 itch 앱 자동 업데이트가 됩니다.
5. 온라인 순위(Unity Gaming Services)는 빌드의 UGS 프로젝트 설정 그대로 동작합니다. 공개 전에 UGS 대시보드에서 환경이 `production`인지 확인하세요.

## 6. 공개 전 확인

- [ ] Draft에서 `View page`로 미리보기 — 배너·커버·GIF·스크린샷 순서 확인
- [ ] 다른 PC(또는 새 Windows 계정)에서 zip을 받아 압축 풀고 실행 — 첫 실행·저장·순위 확인
- [ ] Windows SmartScreen 경고 안내 문구(설명 맨 아래) 확인
- [ ] Visibility → Public, 공유 링크 복사
