STATUS: READY

# CLAUDE BATCH3 결과 — 튜토리얼 단계·완료 조건 / 도감 일시정지 상태 API

## 1. 변경 파일

| 파일 | 변경 |
|---|---|
| `Assets/Scripts/Tutorial/TutorialFlow.cs` | (a) 단계별 단일 행동(`StepAction`) 상태와 게이트, 마지막 미니 공연을 "피버 직접 발동" 완료로 변경 (`finalRequiresFever`) |
| `Assets/Scripts/UI/PauseInput.cs` | (b) `CompendiumState` 정적 API, `CompendiumOrigin`, `CompendiumStateChanged` 추가. 도감이 열려 있으면 ESC가 일시정지 메뉴를 건드리지 않게 하는 한 줄 |
| `Docs/CLAUDE_BATCH3_RESULT.md` | 이 문서 (새 파일) |

- 두 C# 파일 모두 작업 시작 시점에 미커밋 변경이 없던 파일이다.
- 새 C# 파일은 만들지 않았다. 도감 API는 새 `.cs`·`.meta`가 생기지 않도록, 같은 일시정지 책임을 가진 `PauseInput.cs`에 넣었다.
- `GameManager.cs`(미커밋 변경 있음)는 수정하지 않았다. 4절의 확인 결과, 시간 배율과 일시정지는 이미 서로 덮어쓰지 않는다.
- 씬·프리팹·에셋·UI 레이아웃 변경은 없다. 저장 데이터(`tutorial_done` 등)도 건드리지 않았다.

## 2. (a) 튜토리얼 단계·완료 조건

### 한 화면에 행동 하나
각 단계가 요구하는 행동을 하나로 정했다. 입력 게이트도 그 행동만 받는다.

| 행동 | 단계 | 받는 입력 | 막는 입력 |
|---|---|---|---|
| `PlayCard` | PrefMosh·PrefSingalong·PrefChill, CrossUse, Excitement, FeverIntro, SpecialUse, FinalRun | 카드 (기존 정답 필터 유지) | 클릭(계속) |
| `Inspect` | HoverHint·CrowdChange (확인 전) | 관객 Hover 2초 | 카드, 클릭 |
| `Click` | Intro, CrossExplain, GameOverExplain, LightingHint, FeverExplain, SpecialIntro, SpecialExplain, FinalIntro, FinalFail, Complete, Hover 확인 후 | 클릭 | **카드 (새로 막음)** |

- 이전에는 클릭 화면 중 LightingHint, FeverExplain, FinalIntro에서 `_allowAllCards`가 true라 카드도 낼 수 있었다. 읽는 도중 카드를 내면 관객 몰입도가 바뀌고, FinalIntro에서는 점수에도 세지 않았다.
- 이제 클릭 화면에서 낸 카드는 기존 거부 경로(`CardInput.UseFilter` → 소모 없이 손패 복귀)로 돌아간다. 이전 단계의 카드 힌트(`_blockedHint`)도 클릭 화면에서는 띄우지 않는다.
- 카드/Hover 화면에서는 클릭으로 넘어가지 않는다 (`OnContinueClicked` 가드).

### 마지막 미니 공연 = 피버 직접 발동 (`finalRequiresFever = true`, 기본)
- FinalIntro(클릭): `ComboSystem.ResetCombo()`로 앞 단계 콤보를 비운다. 남아 있으면 한 장 만에 터져 "직접" 만든 경험이 되지 않기 때문이다.
- FinalRun(카드): 시간 제한과 실패가 **없다**. `FeverStateChanged(IsActive)`를 받으면 바로 Complete(클릭)로 간다. 화면 아래 보조 문구에 `COMBO n / 간격`을 매 프레임 표시한다(기존 `FlashSub` 패턴).
- FinalRun 진입 때 `FeverSystem.SetAutomaticTriggerEnabled(true)`를 한 번 더 보장한다.
- FeverIntro의 강제 피버(`ForceStart`)는 FinalRun이 아니므로 완료로 치지 않는다.
- `finalRequiresFever = false`면 기존 "10초 안에 400점" 흐름(FinalFail 재도전 포함)이 그대로 돈다.

### 읽는 동안 실패하지 않게
- 기존 보호(공연 타이머 정지, 호응도·개별 몰입도 감소 정지, 자연 유입·특별 관객·위기 정지)는 그대로다.
- 추가: 클릭(읽기) 화면에서는 카드를 막아 관객 이탈이나 점수 변화가 생기지 않는다. 마지막 미니 공연은 시간 초과 실패가 없다.
- 남는 실패 경로: FinalRun 중 반응이 나쁜 카드를 계속 내 전원이 이탈하면 GameOver → 튜토리얼 조용히 종료 (기존과 같다).

### 공개 API (`TutorialFlow`)
```csharp
public enum StepAction { None, Click, PlayCard, Inspect }
public static StepAction CurrentAction { get; }   // 튜토리얼이 꺼져 있으면 None
public static string CurrentStepId { get; }       // Phase 이름 ("Intro", "FinalRun" ...). 꺼져 있으면 "Idle"
public static event System.Action StepChanged;    // 단계 또는 요구 행동이 바뀐 뒤 (Hover 확인 → Click 포함)
// 인스펙터: finalRequiresFever (bool, 기본 true)
```

### Codex 연결 지점 (문구·하이라이트·제목 배치는 Codex 몫)
- 하이라이트·"클릭해서 계속" 버튼 표시는 `TutorialFlow.CurrentAction` + `StepChanged`로 정한다. Click일 때만 계속 버튼, PlayCard일 때만 카드 하이라이트, Inspect일 때만 관객 안내.
- **문구 초안**: FinalIntro, FinalRun, Complete(피버 모드) 세 곳에 `L(ko, en)` 형식으로 기능상 필요한 최소 문구만 넣었다(`[문구 초안]` 주석). 최종 문구는 Codex가 바꾸면 된다. 점수 모드 문구는 손대지 않았다.
- `Assets/Scripts/Editor/TutorialSetupMenu.cs:87`은 `finalScoreGoal`만 채운다. `finalRequiresFever`는 건드리지 않는다.

## 3. (b) 도감 일시정지 상태 API

### 공개 API (`ContextStage`, `PauseInput.cs`)
```csharp
public enum CompendiumOrigin { None, Title, TourMap, PauseMenu, InGame }

public readonly struct CompendiumStateChanged       // EventBus, 상태 반영 후 발행
{
    public bool IsOpen { get; }
    public CompendiumOrigin Origin { get; }
    public bool ReturnToPauseMenu { get; }          // 닫힘 이벤트에서만 의미
}

public static class CompendiumState
{
    public static bool IsOpen { get; }
    public static CompendiumOrigin Origin { get; }
    public static bool HoldsGameplayPause { get; }  // 공연 일시정지 소유권을 잡고 있는가
    public static bool Open(CompendiumOrigin origin);   // 이미 열려 있으면 false
    public static void Close();
}
```

### 동작
- 공연 중(`Playing` 또는 `Paused`)에 열면 `GameManager.AcquirePause(도감 전용 소유자)`를 잡는다.
  - `timeScale = 0`이 되어 공연 타이머(`PerformanceTimerSystem`, `Time.deltaTime`), 피버 남은 시간, 기믹 이벤트 제한시간, 보스 드레인·패턴, 특별 관객 요청(`Time.time`)이 모두 멈춘다.
  - `CardInput.CanUseCard`는 `IsPlaying`이 아니면 false라 카드 입력도 막힌다.
- 일시정지 메뉴에서 열면(`PauseMenu`) 메뉴의 소유권과 도감의 소유권이 따로 존재한다.
  - 닫으면 도감 소유권만 풀리고 게임은 Paused로 남는다. 이때 `ReturnToPauseMenu = true`로 알린다.
- 메뉴를 거치지 않고 공연 중에 열면(`InGame`) 닫을 때 다른 소유자가 없으니 Playing으로 돌아간다.
- 투어맵·타이틀(`GameManager`가 Ready/GameOver)에서 열면 시간을 멈추지 않는다. `TourRunManager`·저장 데이터는 읽지도 바꾸지도 않으므로 진행 중인 투어가 초기화되지 않는다.
- 씬이 Single로 로드되면 열린 상태를 정리한다(`Close()` → 닫힘 이벤트 발행). `GameManager.ResetGame`이 소유권을 먼저 비웠어도 `ReleasePause`는 없는 소유자면 무시한다.
- 도감이 열려 있으면 `PauseInput`은 ESC를 처리하지 않는다(보유 증강 창과 같은 패턴). 그래서 아래 일시정지 메뉴가 같이 닫히지 않는다.
- 정적 상태는 `SubsystemRegistration`에서 초기화한다.

### 사용 예시 (Codex)
```csharp
// 일시정지 메뉴의 "도감" 버튼
void OnClickCompendium()
{
    if (!CompendiumState.Open(CompendiumOrigin.PauseMenu)) return;
    UIManager.Instance.Get<PausePopup>()?.SetMenuCovered(true);   // 메뉴만 가리고 소유권 유지 (internal, 같은 어셈블리)
    _compendiumView.Show();
}

// 투어맵 버튼
void OnClickCompendiumFromMap() { if (CompendiumState.Open(CompendiumOrigin.TourMap)) _compendiumView.Show(); }

// 도감 화면: 닫기 버튼과 ESC 모두
void Update() { if (CompendiumState.IsOpen && EscPressedThisFrame()) CompendiumState.Close(); }

void OnEnable()  => EventBus.Subscribe<CompendiumStateChanged>(OnCompendium);
void OnDisable() => EventBus.Unsubscribe<CompendiumStateChanged>(OnCompendium);
void OnCompendium(CompendiumStateChanged e)
{
    if (e.IsOpen) return;
    _compendiumView.Hide();
    if (e.ReturnToPauseMenu) UIManager.Instance.Get<PausePopup>()?.SetMenuCovered(false);
}
```

## 4. 시간 배율과 일시정지 (기존 구현 확인, 변경 없음)
- `GameManager.ApplyTimeScale`: Paused는 항상 0이다. Playing일 때만 슬로 모션 소유자들(`_slowMotionOwners`)의 최솟값을 적용한다.
- `SetGameplayTimeScale`/`ReleaseGameplayTimeScale`은 Playing일 때만 timeScale을 다시 계산하므로, 일시정지 중에는 배율이 0을 덮어쓰지 않는다.
- Playing이 아닌 상태로 바뀌면 슬로 모션 소유자가 비워진다. 관객 속마음(`AudienceThoughtFocus.LateUpdate`)도 `!IsPlaying`이면 스스로 `End()`하므로, 재개 후 0.5배가 유령처럼 남지 않는다. 재개 후 다시 Hover하면 다시 걸린다.
- `HitStop`(미커밋 변경)도 공연 중에는 같은 슬로 모션 소유자 경로를 쓴다. 도감/일시정지가 걸리면 소유자가 비워지고, HitStop의 해제는 없는 소유자라 무시된다.
- 결론: 도감 일시정지(소유권)와 속마음 0.5배(배율)는 서로 덮어쓰지 않는다. `GameManager.cs`는 수정하지 않았다.

## 5. 실행한 검증
- Roslyn 컴파일 (HANDOFF.md와 같은 방식, 산출물은 프로젝트 밖 임시 폴더): (a) 직후, (b) 직후 모두 런타임·에디터 **error CS 0건**
- 정적 코드 추적: `TutorialFlow` 단계 전이 전체, `CardInput` 거부 경로, `FeverSystem` 자동 발동(`ComboChanged` → 같은 카드의 `CardResolved` 처리 중 `StartFever`), `GameManager` 일시정지 소유권/배율, `PauseInput` ESC 경로

## 6. 미검증 (Play Mode 필요)
- 튜토리얼 전체 진행: 특히 LightingHint·FeverExplain·FinalIntro에서 카드 드래그가 손패로 돌아오는지, FinalRun에서 콤보 5(설정값)로 피버가 터진 직후 Complete가 뜨는지.
- FinalRun 관객 구성(Mosh 40×2, Singalong 88×2, Chill 16×2)과 고정 손패에서, 첫 플레이어가 무리 없이 연속 양수 반응을 만들 수 있는지 (난이도 체감).
- 2스테이지 특별 관객 교육(SpecialIntro/Use/Explain)이 단일 행동 게이트 뒤에도 그대로 진행되는지.
- 도감: 공연 중 열기/닫기에서 타이머·피버·미션 남은 시간이 그대로인지, 일시정지 메뉴로 돌아가는지, 투어맵에서 열고 닫아도 투어 진행이 유지되는지.

## 7. 추정
- "도감"의 실제 화면/클래스가 저장소에 아직 없어 이름을 `Compendium`으로 정했다. Codex가 다른 이름을 쓰면 `CompendiumState`만 호출하면 된다.
- 튜토리얼 단계 중 Hover 확인 전후를 서로 다른 화면(Inspect → Click)으로 봤다.
- FinalRun 실패 조건을 없앤 것은 "점수보다 피버 체험"과 "읽는 동안 실패하지 않게"를 함께 만족시키기 위해서다. 시간 압박을 다시 원하면 `finalRequiresFever`를 끄면 된다.
