STATUS: READY

# 미션 도움 UI 1차 — Claude 담당 결과 (대형 스크린 · 보스 B2B 상태 계약)

- 작업 트리: `E:\UnityProjects\RockstarSimulator` (git worktree 1개, 분기 `Minyoung2`, HEAD `b1f1f82`)
- 인계 문서 `Docs/MISSION_ASSIST_CLAUDE_HANDOFF.txt`와 Codex UI 파일(`MissionCueSheetView.cs`, `MissionAssistView.cs`, `MissionAssistPixel.cs`, `Editor/MissionAssistPreview.cs`)이 같은 트리에 있는 것을 확인했다. UI 파일은 읽기만 했다.
- 시작 시점의 미커밋 변경(18개 수정 + 미추적 파일)은 그대로 두었다. checkout/restore/stash/reset 미사용, 커밋·푸시·브랜치 변경·Unity 실행 없음.

## 1. 변경 파일

| 파일 | 변경 |
|---|---|
| `Assets/Scripts/Stage/Events/StageEvents.cs` | 상태 계약 타입 추가 (enum 3개, `MissionAssistTarget`, `MissionAssistSnapshot`, `MissionAssistChanged`, 정적 `MissionAssist`). 기존 struct 3개는 그대로. |
| `Assets/Scripts/Stage/Events/BigScreenRule.cs` | 시작·진행 변화·성공·실패·취소 때 상태 발행. **기존 미커밋 변경(Instruction 문구, `e.Role == CardRole.Utility` 무시)은 그대로 둠.** 판정식 변경 없음. |
| `Assets/Scripts/Stage/Boss/BossPattern.cs` | `BossPattern.Cancel()` 가상 메서드 추가(기본 = `End(false)`). `B2BPattern`이 Begin/카드 인정/End/Cancel 때 상태 발행. 판정식 변경 없음. |
| `Assets/Scripts/Stage/Boss/BossBattleRule.cs` | `OnDeactivate`에서 `_active.End(false)` → `_active.Cancel()` 한 줄. 기본 구현이 `End(false)`라 B2B 외 패턴(KILL SWITCH 봉인 해제 등)의 동작은 같다. |
| `Docs/MISSION_ASSIST_HANDOFF_RESULT.md` | 이 문서 (새 파일) |

새 C# 파일은 만들지 않았다. 계약 타입은 기존 이벤트 계약 파일인 `StageEvents.cs`에 넣었다.
판정·밸런스·득점·유지시간·RNG·씬·프리팹·에셋·UI는 바꾸지 않았다.

## 2. 공개 API

```csharp
namespace ContextStage
{
    public enum MissionAssistStatus { None, Active, Succeeded, Failed, Cancelled }
    public enum MissionAssistTargetState { Completed, Current, Pending }
    public enum MissionAssistMatch { Preference, CardId }

    public readonly struct MissionAssistTarget
    {
        public MissionAssistMatch Match { get; }
        public CrowdPreference Preference { get; }   // Match == Preference 일 때 의미
        public string CardId { get; }                // Match == CardId 일 때 값, 아니면 ""
        public bool ExcludesUtility { get; }         // true 면 Role == Utility 카드는 인정 안 됨
        public MissionAssistTargetState State { get; }
        public bool Accepts(CardRole role, CrowdPreference preference, string cardId);
        public bool Accepts(CardDefinition card);    // null 이면 false
    }

    public sealed class MissionAssistSnapshot        // 불변. Targets 는 ReadOnlyCollection(복사본)
    {
        public string MissionKey { get; }            // "arena_big_screen" | "b2b"
        public int InstanceId { get; }               // 시작마다 새 값(1부터 증가), 0 = 없음
        public MissionAssistStatus Status { get; }
        public bool IsActive { get; }
        public int Progress { get; }
        public int Required { get; }
        public IReadOnlyList<MissionAssistTarget> Targets { get; }   // Active 가 아니면 항상 빈 목록
        public static MissionAssistSnapshot Empty(string missionKey);
    }

    public readonly struct MissionAssistChanged      // EventBus
    {
        public MissionAssistSnapshot Snapshot { get; }
        public string MissionKey { get; }
    }

    public static class MissionAssist
    {
        public const string BigScreenKey = "arena_big_screen";
        public const string B2BKey = "b2b";
        public static bool TryGetActive(string missionKey, out MissionAssistSnapshot snapshot); // 종료/없음이면 false + Empty
        public static MissionAssistSnapshot GetLatest(string missionKey);                       // 종료 포함 마지막 값, 없으면 Empty
        public static int NextInstanceId();                    // [룰 전용]
        public static void Publish(MissionAssistSnapshot s);   // [룰 전용] 저장 후 MissionAssistChanged 발행
    }

    public abstract class BossPattern { public virtual void Cancel(); /* 기본 End(false) */ }
}
```

`NextInstanceId`/`Publish`는 룰이 쓰는 API다. UI에서는 부르지 않는다.
정적 저장소는 `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`에서 비운다(도메인 리로드를 끈 설정 대비).

## 3. 미션별 의미

### 대형 스크린 (`arena_big_screen`, `BigScreenRule`)
- MissionKey는 룰의 `RuleId`다(`StageEventStarted.EventId`와 같은 값). 비어 있을 때만 상수 `arena_big_screen`을 쓴다.
- `Targets` = 이미 정해진 전체 성향 순서(길이 = `Required`). `i < Progress` Completed, `i == Progress` Current, 그 뒤 Pending.
- 각 칸: `Match = Preference`, `Preference = 순서 값`, `ExcludesUtility = true`.
  실제 인정 조건(`OnCardResolved`)은 **`Role != Utility`(Normal·Special 모두 인정) && `TargetPreference == 현재 칸`**이다. Special 카드는 스페셜 요청 저격 여부와 상관없이 자기 `TargetPreference`로 판정된다.
- 오입력(Utility가 아닌 카드, 성향 불일치)이 들어오고 `resetOnMismatch = true`(기본)면 Progress가 0이 되고 Current가 첫 칸으로 돌아간다. 이때 발행된다. 기존 규칙대로, 틀린 카드가 첫 칸 성향과 같아도 1칸으로 치지 않고 0으로 리셋된다.
- Utility 카드와 사용이 막힌 카드(봉인·앙코르 미달·튜토리얼 필터·`CardInput.Locked`)는 `CardResolved`가 나지 않거나 무시되므로 진행도도 리셋도 없다.
- 회차마다(1회차 3칸, 2회차 4칸) 새 `InstanceId`가 붙는다.
- 일반 기믹 이벤트에는 별도 예고 단계가 없다. `OnEventBegin` 순간이 곧 창 시작이고, 그때 처음 Active가 된다.

### 보스 B2B (`b2b`, `B2BPattern`)
- `Targets` = 실제 지목된 카드 전체(지목 순). 순서는 없다. 완료한 것은 Completed, 아직 안 낸 것은 **모두 Current**(= 화살표 후보)다. B2B는 Pending을 쓰지 않는다.
- 각 칸: `Match = CardId`, `CardId = 지목 카드 Id`, `ExcludesUtility = false`, `Preference = 그 카드의 TargetPreference`(참고용). 판정은 Id만 본다.
  실제 인정 조건은 **`CardResolved.CardId`가 지목 Id와 Ordinal로 정확히 일치**하는 것이다. 역할 검사는 없지만, 지목 자체를 Normal·Special로만 하므로 Utility가 목표가 될 일은 없다.
- 강화(REVENGE) 패턴의 복수 목표는 각각 따로 표시된다. 한 장을 내도 나머지는 Current로 남는다.
- 이미 완료한 Id를 다시 내도 `HashSet`이라 중복 완료되지 않고 발행도 하지 않는다.
- 손패에 없는 지목 카드도 그대로 목록에 남는다(덱에서 지목된 경우). 없애거나 다른 Id로 바꾸지 않는다.
- **예고(BossPatternAnnounced) 중에는 Active 스냅샷이 없다.** 지목은 `Begin()`(예고 연출이 끝나 창이 열릴 때)에서 정해지고, 그때 처음 발행된다.
- `Required`는 지목 수, `Progress`는 완료한 지목 수다.

## 4. 알림 순서

| 시점 | 대형 스크린 | B2B |
|---|---|---|
| 시작 | `MissionAssistChanged(Active)` → `StageEventStarted` | (`BossPatternAnnounced`, 힌트 없음) → `MissionAssistChanged(Active)` → `BossPatternStarted` |
| 진행/리셋 | 카드의 `CardResolved` 처리 중 `MissionAssistChanged(Active)` (값이 바뀐 경우만) | 새 지목 Id 완료 때 `MissionAssistChanged(Active)` |
| 성공/실패 | 보상·벌칙 적용 → `MissionAssistChanged(Succeeded/Failed)` → `StageEventResolved` | `MissionAssistChanged(Succeeded/Failed)` → 팬 이동·보너스 → `BossPatternResolved` |
| 취소 | 룰 해제(게임오버·Ready 재시작·스테이지 적용) 때 `MissionAssistChanged(Cancelled)`만, Resolved 없음 | 보스 룰 해제 때 `MissionAssistChanged(Cancelled)`만 |

- 모든 발행은 상태를 저장한 뒤 이루어진다. 핸들러 안에서 `TryGetActive`/`GetLatest`를 부르면 방금 받은 스냅샷이 나온다.
- 종료 스냅샷(Succeeded/Failed/Cancelled)은 `Targets`가 빈 목록이고, Progress/Required는 마지막 값이다. 다음 미션은 새 InstanceId로 시작하므로, 종료된 상태가 다음 미션의 활성 목표로 반환되지 않는다.
- 진행도 변화는 `CardResolved` 처리 안에서 발행된다. `HandChanged`보다 먼저 나가므로, 카드 슬롯 화살표는 `HandChanged`에서 다시 계산하는 편이 안전하다.
- 성공 판정 자체(`CheckSuccess`/`Achieved` → Resolve)는 다음 `Update`에서 일어난다. 그래서 마지막 칸을 채운 직후 한 프레임 동안 "모든 칸 Completed인 Active" 스냅샷이 보인다.

## 5. 구독·조회 예시 (Codex용)

```csharp
using GameJamKit;
using ContextStage;

void OnEnable()
{
    EventBus.Subscribe<MissionAssistChanged>(OnAssistChanged);
    // 늦게 열린 UI: 현재 상태부터 받는다
    if (MissionAssist.TryGetActive(MissionAssist.BigScreenKey, out MissionAssistSnapshot s)) Render(s);
    if (MissionAssist.TryGetActive(MissionAssist.B2BKey, out s)) Render(s);
}

void OnDisable() => EventBus.Unsubscribe<MissionAssistChanged>(OnAssistChanged);

void OnAssistChanged(MissionAssistChanged e)
{
    MissionAssistSnapshot s = e.Snapshot;
    if (!s.IsActive) { _assist.Clear(); return; }   // 성공·실패·취소 → 정리
    Render(s);
}

void Render(MissionAssistSnapshot s)
{
    for (int i = 0; i < s.Targets.Count; i++)
    {
        MissionAssistTarget t = s.Targets[i];
        // t.State: Completed → ChipState.Complete, Current → ChipState.Next, Pending → ChipState.Waiting
        // t.Match == Preference → t.Preference 아이콘 / CardId → t.CardId 썸네일
    }
    // 화살표: 손패 각 슬롯의 카드가 Current 인 칸을 Accepts 하고, 지금 사용 가능할 때만
}
```

### 카드 슬롯 매핑에 쓸 기존 API (모두 읽기 전용)
- `CardSystem.Instance.Hand` (`IReadOnlyList<CardDefinition>`), `CardSystem.Instance.GetCard(handIndex)`, `HandCount`
- `EventBus` `HandChanged`: 손패가 바뀔 때마다 발행 (카드 사용 후 `CardResolved` 다음)
- `MissionAssistTarget.Accepts(CardDefinition)`: 룰과 같은 인정 조건
- 사용 가능 여부: `CardUseRestriction.IsBlocked(card)` (KILL SWITCH 봉인·앙코르 미달), `CardInput.Locked` (보스 연출), `CardInput.UseFilter` (튜토리얼 등). 막힌 카드는 소모되지 않고 `CardResolved`도 나지 않는다.
- 슬롯 RectTransform은 UI 쪽(카드 슬롯 UI)에서 handIndex로 찾는다. 상태에는 슬롯 번호를 넣지 않았다.

### UI 추천 후보와 실제 인정 조건의 차이
- 대형 스크린: 화살표 후보를 "Utility가 아니고 TargetPreference가 Current 칸과 같은 손패 카드"로 잡으면 실제 조건과 같다. 다만 사용이 막힌 카드(앙코르 미달 등)는 조건에 맞아도 지금은 낼 수 없으니 UI에서 `CardUseRestriction.IsBlocked`로 걸러 주는 것을 권장한다.
- B2B: 손패에서 Id가 Current 칸과 같은 카드만 후보다. 같은 Id 카드가 손패에 여러 장이면 어느 것을 내도 인정된다. 지목 카드가 손패에 없으면 화살표 없이 칩만 표시된다.

## 6. 실행한 검증

1. **Roslyn 컴파일** (HANDOFF.md 방식과 같다. Unity가 마지막에 쓴 `Library/Bee/artifacts/2000b0aE.dag/Assembly-CSharp(.Editor).rsp`의 참조·define을 쓰고 소스 목록만 현재 디스크로 교체했다. 산출물은 프로젝트 밖 임시 폴더에 두었다. `Tools/`의 rsp/dll은 건드리지 않았다.)
   - Assembly-CSharp(런타임): **error CS 0건**
   - Assembly-CSharp-Editor(방금 만든 런타임 dll 참조): **error CS 0건**
2. **계약 하니스** (임시 콘솔 앱. 방금 만든 런타임 dll을 .NET 8에서 직접 불렀다. 프로젝트에 파일 추가 없음): **13/13 PASS**
   - 발행 전 `TryGetActive` false + Empty / 스냅샷이 원본 배열 변경과 분리됨 / 발행 핸들러 안에서 이미 조회 가능 / Targets 쓰기 시 `NotSupportedException` / Preference 칸이 Normal·Special은 인정하고 Utility는 거부 / CardId Ordinal 정확 일치 / 종료 후 `TryGetActive` false, Targets 비고 Progress 유지 / 새 InstanceId 발급 / 키 독립 / 구독 해제 후 미수신
3. **코드 경로 확인** (정적 확인): `CardInput.TryUseCard` → `CardSystem.SelectCard` → `CardResolved`(Role/TargetPreference/CardId) → `StageEventRule.HandleCardResolved` / `BossBattleRule.OnCardResolved` → `_active.OnCardResolved`. 룰 해제는 `StageRuntimeDirector`의 GameOver·Ready·ApplyStage·OnDisable → `Deactivate` → `Cancel`.

## 7. 미검증 (Unity 실행 필요, Codex가 재현)

- 인게임에서 BigScreenRule/B2BPattern이 실제로 발행하는 순서와 값 (MonoBehaviour·CardDefinition이라 에디터 밖에서는 인스턴스를 만들 수 없다).
- 재현 절차 제안:
  1. Stage 4에서 F5(`DebugTriggerFirstIdle`)로 큐시트를 띄운다 → `MissionAssistChanged` Active, Progress 0, 첫 칸 Current
  2. 맞는 카드 → Progress 1 / 틀린 공연 카드 → Progress 0 / Utility 카드 → 변화·발행 없음
  3. 완주 → Succeeded, 시간 만료 → Failed, 다음 회차 → 다른 InstanceId, 4칸
  4. 보스전 REVENGE에서 B2B 강화(2장) → 한 장 낸 뒤 1개 Completed + 1개 Current, 같은 Id를 다시 내면 발행 없음
  5. 예고 연출 중 `TryGetActive("b2b")` false 확인. 공연 종료(GameOver)·재시작 때 Cancelled
  6. 조회를 반복해도 점수·손패·RNG에 변화가 없는지 확인 (조회 API는 정적 딕셔너리만 읽는다)
- Unity Console의 컴파일 결과 (`recompile`)는 이번에 실행하지 않았다.

## 8. 추정·판단한 부분

- 대형 스크린에는 예고 단계가 없어서, "예고 중 힌트 끔" 규칙은 B2B에만 해당한다고 봤다.
- B2B의 미완료 목표를 Pending이 아니라 Current로 둔 것은, 화살표 후보 = 미완료 전체라는 인계 조건 때문이다.
- 종료 스냅샷의 Targets를 비운 것은 "활성 목표가 없으면 빈 목록" 조건을 따른 것이다. 결과 연출에서 마지막 체크 상태가 필요하면, 직전 Active 스냅샷을 UI가 보관해서 쓰면 된다.

## 9. 다음 Claude 작업 문서

이 문서 다음 Claude 작업 결과는 아래 세 문서에 따로 적는다.

- `Docs/CLAUDE_BATCH1_RESULT.md`: 투어맵↔증강 선택 메뉴 BGM 재생 유지
- `Docs/CLAUDE_BATCH2_RESULT.md`: 미션 타이머·피버 겹침, 스페셜 요청 만료 판정, 스테이지별 관객 유입 분석
- `Docs/CLAUDE_BATCH3_RESULT.md`: 튜토리얼 단계·완료 조건, 도감 일시정지 상태 API

규칙:
- 각 문서는 첫 줄에 자기 STATUS를 따로 가진다 (`STATUS: IN_PROGRESS` / `STATUS: READY` / `STATUS: BLOCKED`).
- **Codex는 첫 줄이 `STATUS: READY`인 문서만 이어받는다.** IN_PROGRESS 문서와 거기 적힌 파일은 Claude가 아직 수정 중일 수 있다.
- READY가 된 문서와 그 문서에 적힌 변경 파일은 Claude가 더 수정하지 않는다.
- 이 문서(`MISSION_ASSIST_HANDOFF_RESULT.md`)는 READY다. 1절의 파일 4개도 Claude가 더 수정하지 않는다.
