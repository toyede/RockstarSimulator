STATUS: READY

# CLAUDE BATCH1 결과 — 투어맵↔증강 선택 메뉴 BGM 재생 유지

결론: **코드 변경 없음.** Codex가 연결한 구현(`TourPrototypeUI.cs` 미커밋 변경 + `SoundLibrary.asset`의 `tour_menu_jungle_trip`)을 코드로 따라가 봤고, 공연 결과 → 증강 선택 → 투어맵 → 다음 공연 흐름에서 곡이 처음부터 다시 시작되거나 겹치는 경로를 찾지 못했다. 그래서 수정하지 않았다.

## 1. 변경 파일
- `Docs/CLAUDE_BATCH1_RESULT.md` (이 문서, 새 파일)
- C#·에셋·씬 변경 없음

## 2. 확인한 코드 경로

| 단계 | 씬 | 일어나는 일 | 메뉴 BGM |
|---|---|---|---|
| 공연 종료 → 신문(결과) | Main | `TourPerformanceBridge.ReceiveStageResult` → phase `Result` | 메뉴 곡 아님 (공연 곡) |
| CONTINUE | Main → TourHub | `ContinueTour`: `ConfirmResult()`(phase `Reward`) → `ResetGame` → `SceneLoader.Load(TourHub)` | — |
| TourHub 진입 | TourHub | `TourPrototypeUI.OnEnable` → `Bgm.StopPerformance()`(공연 곡 즉시 정지) → `Refresh()` | `Reward` → `Bgm.Play("tour_menu_jungle_trip", 0.45)` **처음 1회 시작** |
| 증강 선택 | TourHub | `SelectAugment` → phase `Travel` → `StateChanged` → `Refresh()` | `Bgm.Current == MenuBgmId`라 다시 부르지 않음 → **유지** |
| 지도 이동 완료 | TourHub | `CompleteTravel` → `Map` | 유지 |
| 노드 선택 → 대사 | TourHub | `SelectNode` → `Dialogue` | 유지 |
| 대사 끝 → 공연 | TourHub → Main | `CompleteDialogue` → `Performance` → `StopMenuBgm()`(0.35초 페이드) → `SceneLoader.Load(Main)` | 정지. Main의 `StageBgmPlayer`가 공연 곡으로 크로스페이드 |

이중 방어:
1. `TourPrototypeUI.Refresh`는 `Bgm.Current != MenuBgmId`일 때만 재생한다.
2. `AudioManager.PlayBgm`도 `CurrentBgmId == id && Active.isPlaying`이면 아무것도 하지 않는다.

BGM 소스 두 개는 `loop = true`이고, `AudioManager`는 `MonoSingleton`(기본 DontDestroyOnLoad)이라 TourHub 안에서 phase가 바뀌어도 소스가 다시 만들어지지 않는다.

겹침:
- `StopBgm`은 비활성 소스를 먼저 멈추고 활성 소스만 페이드아웃한다.
- `PlayBgm`은 두 소스를 서로 바꿔 크로스페이드한다. 그래서 동시에 남는 곡은 페이드 중인 이전 곡 하나뿐이다.
- TourHub 진입 때의 `StopPerformance`(0초)가 Main의 `ResetGame` 직후 남았을 수 있는 공연 곡을 먼저 끊는다.

## 3. 처음부터 다시 시작되는 경우 (의도된 것으로 판단)
- 공연을 한 번 마칠 때마다 TourHub에 다시 들어오므로, 곡은 Reward에서 처음부터 다시 시작된다 (공연 중에는 공연 곡이 나왔기 때문). 루프 한 바퀴 안(증강 → 지도 → 대사)에서는 끊기지 않는다.
- 타이틀 → 새 투어(Map 단계로 TourHub 진입)도 시작이 1회다.

## 4. 이론상 다시 시작될 수 있는 경로 (일반 흐름에는 없음)
- TourHub 안에서 `Result` phase를 지나가는 경우. 디버그 입력(`TourDebugInput`)으로만 생기고, 정상 흐름에서는 Main에서 `ConfirmResult`가 먼저 불린다. 이때는 메뉴 곡이 0.35초 페이드아웃된 뒤 Reward에서 다시 시작된다.
- `Completed`/`Failed`(엔딩)에서는 일부러 정지한다.

## 5. Codex 연결 지점
- 없음. 곡 ID나 페이드 시간을 바꾸려면 `TourPrototypeUI.MenuBgmId`와 `Bgm.Play(..., 0.45f)` / `Bgm.Stop(0.35f)` 값을 보면 된다 (Codex 소유 변경이라 Claude는 건드리지 않았다).

## 6. 실행한 검증
- 정적 코드 추적만 했다 (`TourPrototypeUI`, `TourRunManager`, `TourPerformanceBridge`, `AudioManager`, `StageBgmPlayer`).
- C# 변경이 없어 컴파일은 다시 하지 않았다. 1차 작업 직후 Roslyn 컴파일(런타임·에디터) 오류 0건 상태 그대로다.

## 7. 미검증
- 실제 재생(Unity Play Mode): 증강 선택 → 지도 이동 → 대사에서 같은 AudioSource의 `time`이 계속 증가하는지 확인할 것. `AudioManager`의 `BGM_A`/`BGM_B` 중 재생 중인 소스의 `time`을 phase 전환 전후로 비교하면 된다.
- TourHub 씬에 다른 BGM 재생기가 없는지: 스크립트 GUID로 찾아보니 `StageBgmPlayer`는 TourHub.unity에 없다. 다른 경로(대사 시스템 등)에서 BGM을 트는 코드도 찾지 못했다.

## 8. 추정
- "공연마다 메뉴 곡이 처음부터 시작되는 것"은 문제가 아니라고 봤다. 공연 곡과 메뉴 곡이 서로 다르기 때문이다. 공연을 넘어 메뉴 곡의 재생 위치를 이어 가려면 AudioManager에 재생 위치 저장 기능이 필요하므로, 원하면 별도 요청으로 처리한다.
