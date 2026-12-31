STATUS: READY

# CLAUDE BATCH2 결과 — 미션 타이머·피버 겹침 / 스페셜 요청 만료 / 관객 유입 분석

## 1. 변경 파일

| 파일 | 변경 |
|---|---|
| `Assets/Scripts/Stage/Events/StageEventRule.cs` | (a) 큐시트 읽기 정지 `readHoldSeconds`, 피버 직후 시작 지연 `deferAfterFeverStart`, 조회 프로퍼티, `FeverStateChanged` 구독/해제 |
| `Assets/Scripts/Stage/Events/RainShowerRule.cs` | (a) `PauseTimerWhileReading => false` 한 줄 (아래 이유) |
| `Assets/Scripts/SpecialAudience/SpecialAudienceManager.cs` | (b) `IsAcceptingHits` 추가. 드롭 판정·요청 소비·`SpecialAudience.CurrentRequest`가 이 값을 본다 |
| `Docs/CLAUDE_BATCH2_RESULT.md` | 이 문서 (새 파일) |

- 세 C# 파일 모두 작업 시작 시점에 미커밋 변경이 없던 파일이다.
- 새 C# 파일, 씬·프리팹·에셋 변경은 없다. ScriptableObject 값도 바꾸지 않았다.
- 보스 패턴(`BossBattleRule.cs`)은 1차에서 READY로 넘긴 파일이라 이번에 건드리지 않았다. 4절 참고.

## 2. (a) 미션 타이머와 피버의 겹침

### 동작
- **큐시트 읽기 정지**: 기믹 이벤트(`StageEventRule` 하위 전부)가 시작되면 처음 `readHoldSeconds`(기본 **2초**) 동안 `Remaining`(제한시간)이 줄지 않는다.
  - 이 동안에도 카드 판정(`OnCardResolved`)과 `CheckSuccess`는 그대로 받는다. 읽으면서 바로 낸 카드도 인정된다.
  - `StageEventProgress`는 매 프레임 그대로 나가고, `Remaining`은 정지 중 `window`에 머문다.
- **피버 직후 시작 지연**: `FeverStateChanged(IsActive = true)`를 받은 시점(`PerformanceTimer.Elapsed`)부터 `deferAfterFeverStart`(기본 **2초**) 동안 `CanBegin()`이 false다.
  - 스케줄형은 같은 트리거 인덱스로 기다렸다가 지연이 끝난 뒤 시작한다. 기존 "다른 이벤트·특별 관객 대기"와 같은 경로다.
  - 조건형(`TryBegin`)과 디버그 시작도 똑같이 미뤄진다.
- 피버를 일으킨 카드(콤보 도달, 앙코르 예약)와 피버 중 진입 모두 `FeverStateChanged(true)`로 잡힌다.

### SerializeField (인스펙터 `이벤트 공통`)
- `readHoldSeconds` (Min 0, 기본 2): 0이면 끈다.
- `deferAfterFeverStart` (Min 0, 기본 2): 0이면 끈다.
- 기존 씬 YAML에는 이 필드가 없으므로 C# 기본값(2/2)이 바로 적용된다. 씬은 저장하지 않았다.

### 공개 API (`StageEventRule`)
```csharp
public bool  IsReadHold        { get; }  // 진행 중 + 읽기 정지 남음
public float ReadHoldRemaining { get; }  // 진행 중이 아니면 0
public bool  IsDeferredByFever { get; }  // 피버 진입 직후 지연 구간
protected virtual bool PauseTimerWhileReading => true; // 하위 클래스가 끌 수 있다
```

### 이벤트별 판단
- `RainShowerRule`(소나기)은 **읽기 정지를 끈다**. 비(몰입도 감소 2배)가 `OnEventBegin`에서 바로 시작되므로, 제한시간을 멈추면 불리한 구간만 2초 늘어난다.
- 나머지 이벤트(대형 스크린, 정전, 깃발 웨이브, VIP, 팬 쟁탈)는 읽기 정지를 켠 채로 뒀다. 판정 창이 2초 늘어나는 효과라 약간 쉬워진다(의도한 것: 첫 플레이어가 읽는 동안 실패하지 않게).
  - 정전은 BGM 정지와 실루엣이 2초 더 유지된다. 연출이 Started/Resolved 이벤트 기준이기 때문이다.
  - VIP는 VIP 몰입도가 정지 중에도 자연 감소하지만, 받는 시간도 함께 늘어난다.

### Codex 연결 지점
- 큐시트 타이머 UI에서 읽기 정지를 보여 주려면 `StageEventProgress.Remaining`(정지 중에는 고정)을 그대로 쓰면 된다. "READY" 같은 표시가 필요하면 진행 중 룰의 `IsReadHold`/`ReadHoldRemaining`을 읽는다.
- 피버 진입 연출 길이가 2초보다 길면 Stage 4 씬의 `Rule_*` 인스펙터에서 `deferAfterFeverStart`를 늘린다. 피버 진입 연출 실제 길이는 확인하지 못했다.

### 한계
- 같은 프레임에서 이벤트 `Update`가 카드 입력보다 먼저 돌면, 이벤트가 먼저 시작되고 같은 프레임에 피버가 들어올 수 있다. 이때는 시작을 되돌리지 않는다. 대신 읽기 정지 2초가 함께 걸리므로 제한시간 손해는 없다.
- 보스 패턴 창에는 적용하지 않았다(4절).

## 3. (b) 스페셜 관객 요청 만료

### 문제
- 만료는 `SpecialAudienceManager.Update`에서 `Time.time >= _phaseDeadline`일 때 처리된다.
- 그 전에 같은 프레임의 드롭이 먼저 들어오거나, `PerfectClearFinishDirector.IsHolding`처럼 Update가 일찍 return하는 동안에는 남은 시간이 0이어도 `_phase == Active`가 유지됐다. 그 사이 드롭하면 저격이 들어갈 수 있었다.

### 수정
- `IsAcceptingHits = _phase == Active && (_tutorialHold || Time.time < _phaseDeadline)`
  - 제한시간이 다 된 순간부터 false다. 튜토리얼 홀드 중에는 기존처럼 계속 받는다.
- 적용 위치: `ResolveDropRequest`(드롭 좌표 판정), `CanAcceptHit`(→ `ConsumeRequest`/`TryHit`), 정적 `SpecialAudience.CurrentRequest`
- 만료 처리 뒤(`PlayExpire` 페이드 중)에는 `_phase`가 Waiting이라 원래도 막혀 있었다. 이제 만료 처리 전 프레임까지 막힌다.
- `HasActiveRequest`의 의미(미션 시작 게이트, 통계)는 바꾸지 않았다.

### 공개 API
```csharp
SpecialAudienceManager.Instance.IsAcceptingHits   // bool
SpecialAudience.IsAcceptingHits                   // 정적, 시스템 없으면 false
// 기존: EventBus SpecialAudienceEnded { Reason = Expired } 는 만료 처리 시점에 PlayExpire 직전 발행
```

### Codex 연결 지점 (페이드 연출은 Codex 몫)
- 드롭 하이라이트/화살표: `CardSlotUI.cs:198`은 `SpecialAudience.HasActiveRequest`를 본다. 만료 순간에 하이라이트를 끄려면 `SpecialAudience.IsAcceptingHits`로 바꾸는 것을 권장한다(UI 파일이라 Claude는 수정하지 않았다).
- 관객 페이드는 `SpecialAudienceEnded`(Reason = Expired) 또는 기존 `OnSpecialAudienceExpired`에서 시작하면 된다. 이 시점에는 이미 저격 판정이 닫혀 있다.

### 2스테이지 요청 시간 권장값 (에셋 미변경)
- 현재 `Assets/Settings/Tour/RuleConfigs/SpecialAudience_Stage02.asset` `requestDuration: 8`
- **권장 10초.** 2스테이지는 드래그 저격을 처음 배우는 곳이고, 이번 수정으로 0초 근처의 "봐주는" 드롭이 사라졌다. 기본 에셋(`SpecialAudienceConfig.asset`)은 7초로 그대로 둔다.
- 주의: `Assets/Scripts/Editor/StageRuntimeSetup.cs:120`의 셋업 메뉴도 `requestDuration: 8f`를 쓴다. 셋업을 다시 돌리면 에셋 값을 덮어쓰니 같이 맞출 것. 이 셋업은 기본값일 때만 채우는지 확인하지 못했다.
- 보스 GUEST LIST 창도 `RequestDuration`을 따라간다 (Stage05는 기본 에셋을 쓰는지 확인 필요).

## 4. 보스 패턴과 피버 겹침 (미적용)
- 보스 패턴은 예고 연출(`BossPatternAnnounced` → 카메라 왕복) 동안 이미 타이머와 스케줄이 멈추므로, 읽기 정지와 같은 효과가 있다.
- 피버 직후 패턴 시작 지연은 `BossBattleRule.StartNextPattern`을 고쳐야 하는데, 이 파일은 1차 결과(READY)에 포함돼 이번에는 수정하지 않았다. 필요하면 다음 묶음에서 `if (StageEventRule.AnyRunning) return;` 옆에 같은 조건을 추가하면 된다.

## 5. (c) 1~5스테이지 관객 유입 비율

### 방법
- 실제 `AudienceRosterModel`(방금 컴파일한 런타임 dll)을 각 프리셋 값 그대로 콘솔에서 돌렸다.
- 자연 감소 0, 이탈·카드 반응·이벤트 유입 없음, 120초, dt = 1/60. 즉 설정값만의 효과다.
- 증강 보정(시작 인원 +, 유입 간격 −)은 0으로 두었다.

| 스테이지 | 프리셋 | 시작 (정원) | 가중치 C:S:M | 유입 판정 | 시작 C/S/M (순서) | 정원까지 자연 유입 C/S/M (순서) | 만석 시점 |
|---|---|---|---|---|---|---|---|
| 1 | alley_balanced | 3 (8) | 1:1:1 | 6초·60% | **1/1/1** (CSM) | 1/3/1 (MSSCS) | 36초 |
| 2 | basement_regulars | 6 (10) | 1:1:1 | 6초·40% | **1/3/2** (CSMMSS) | 3/1/0 (CSCC) | 42초 |
| 3 | festival_mixed | 8 (12) | 1:1:1 | 5초·30% | **2/4/2** (CSMMSSCS) | 2/1/1 (CCMS) | 65초 |
| 4 | arena_mainstream | 9 (12) | 1:1.2:1 | 5초·25% | **2/5/2** (CSMMSSSSC) | 1/1/1 (CMS) | 65초 |
| 5 | stadium_final | 6 (20) | 1:1:1 | 없음 | **1/3/2** (CSMMSS) | — | — |

대조군: 2스테이지 프리셋을 시드 0~99로 돌리면 시작 평균이 C/S/M = 1.99/2.01/2.00이다. 가중치와 추첨식 자체에는 편향이 없다.

### 편중이 생기는 곳
1. **시드 (주원인).** 다섯 프리셋 모두 `randomSeed: 4861`이고, 런 시드(`RunSeed`)를 섞지 않는다(`AudienceRosterModel.ResetRandom`).
   - 그래서 매 판, 매 스테이지 시작 구성이 **고정**이고, 앞부분 추첨 순서 `C S M M S S …`를 모든 스테이지가 공유한다.
   - 결과: 2·3·4·5스테이지 모두 시작에 Singalong이 가장 많다(3/6, 4/8, 5/9, 3/6). 2·5스테이지는 Chill이 1명뿐이다. 의도하지 않은 편중으로 본다.
   - 자연 유입 판정 난수도 `seed + 1`로 모든 스테이지가 같아, 유입 성공 타이밍 패턴도 확률만 다르고 같은 난수열을 쓴다.
2. **가중치.** Stage 4의 Singalong 1.2는 의도된 "메인스트림" 경향으로 보인다. 다만 기대치는 37.5%(9명 중 약 3.4명)인데, 시드 때문에 실제로는 5/9(56%)로 의도보다 크게 쏠린다.
3. **유입 간격·정원.** 편중의 원인이 아니다. 성향은 유입 때마다 같은 가중치로 뽑힌다.
   - 정원 차이로 1·2스테이지는 40초 안팎에 만석이 되고, 3·4스테이지는 시작 인원이 정원에 가까워(8/12, 9/12) 자연 유입이 3~4명뿐이다.
   - 만석이면 판정 타이머가 쌓이지 않는다. 이탈로 자리가 나야 유입이 다시 생긴다.
4. 5스테이지는 자연 유입이 없다. 라이벌 팬 영입(`StealFans`)이 `LeastRepresentedPreference`로 부족한 성향을 채우므로 공연 중에는 스스로 균형을 잡는다. 시작 1/3/2만 문제다.
5. 1스테이지는 튜토리얼이 관객 구성을 고정하는 동안 자연 유입을 막는다(`SuppressNaturalArrivals`). 튜토리얼 밖에서는 위 표대로다.

### 권장 조정값 (ScriptableObject 미변경 — Codex/기획이 적용)
- 프리셋마다 `randomSeed`를 다르게 둔다. 시작이 고르고(최대−최소 ≤ 1) 첫 두 유입의 성향이 서로 다른 첫 시드를 검색했다.
  - Stage 1 `audience_alley_balanced`: 4861 유지 (이미 1/1/1). 바꾸려면 4864 (1/1/1)
  - Stage 2 `audience_basement_regulars`: **4873** → 2/2/2
  - Stage 3 `audience_festival_mixed`: **4865** → 2/3/3
  - Stage 4 `audience_arena_mainstream`: **4873** → 3/3/3. Singalong 경향을 남기려면 시드를 유지하고 대신 `singalongWeight`를 1.0으로 낮추는 쪽보다 시드 교체 + 가중치 1.2 유지를 권장한다(공연 중 유입에서 경향이 드러난다).
  - Stage 5 `audience_stadium_final`: **4873** → 2/2/2
- 매 판 구성을 바꾸고 싶다면 코드에서 `RunSeed`를 섞어야 한다. 전역 동작이 바뀌는 일이라 하지 않았다. 원하면 결정이 필요하다.
- 유입 인원·간격·몰입도 감소율은 권장하지 않는다(요청 범위 밖, 전역 변경 금지).

## 6. 실행한 검증
- Roslyn 컴파일 (HANDOFF.md와 같은 방식, 산출물은 프로젝트 밖 임시 폴더): (a) 직후, (b) 직후 모두 런타임·에디터 **error CS 0건**
- (c) 시뮬레이션: 위 표 (임시 콘솔 앱, 프로젝트 파일 추가 없음)

## 7. 미검증
- Play Mode에서 큐시트 읽기 정지(타이머 숫자가 2초 동안 고정되는지)와 피버 직후 미션 지연.
- 만료 프레임 드롭: 남은 시간 0.0초 근처에서 스페셜 카드를 드롭하면 일반 사용으로 처리되는지.
- Unity Mono의 `System.Random`(시드 지정)이 .NET 8 시뮬레이션과 같은 수열을 내는지. 둘 다 .NET Framework 호환 감산식 생성기라 같다고 판단했지만, 실제로는 Stage 2 시작 관객이 C,S,M,M,S,S 순으로 생성되는지 한 번 확인할 것.

## 8. 추정
- 읽기 정지와 피버 지연 기본값 2초는 큐시트 등장 연출(약 0.7초)에 읽기 시간을 더해 정했다.
- "미션"을 Stage 기믹 이벤트(`StageEventRule`)로 해석했다. 보스 패턴은 4절 이유로 제외했다.
