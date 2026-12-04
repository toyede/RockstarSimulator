STATUS: READY

# CLAUDE BATCH4 결과 — 사용자 결정 반영 (스페셜 요청 시간 10초 / 관객 구성 3:3:3)

사용자 결정: "관객 요청 시간 늘려 / 관객 구성 3:3:3으로 하자" (BATCH2 권장값 중 두 항목).
문서 규칙은 BATCH1~3과 같다. 첫 줄이 READY인 문서만 Codex가 이어받고, READY 이후 이 문서와 아래 파일은 Claude가 더 수정하지 않는다.

## 1. 변경 파일·필드

### 에셋 (Unity Pipeline으로 기존 에디터에서 변경 — YAML 수작업 없음)
| 파일 | 필드 | 이전 → 새 값 |
|---|---|---|
| `Assets/Settings/Tour/RuleConfigs/SpecialAudience_Stage02.asset` | `requestDuration` | 8 → **10** |
| `Assets/Settings/Tour/AudiencePresets/audience_arena_mainstream.asset` | `singalongWeight` | 1.2 → **1** (유입 가중치 1:1:1) |

- 방법: 열려 있던 에디터(Play Mode 아님)에 Pipeline `set_serialized_field`로 값을 넣고, `eval`로 **이 두 에셋만** `AssetDatabase.SaveAssetIfDirty` 했다. 씬 저장(`save_all`)이나 전체 `SaveAssets`는 쓰지 않았다.
- git diff는 해당 한 줄씩뿐이다. GUID, fileID, 필드 순서는 그대로다. Unity가 LF로 저장해서 git이 "LF → CRLF" 경고를 띄우지만 내용 diff는 한 줄이다.
- 다른 프리셋 4개는 가중치가 이미 1:1:1이라 에셋을 바꾸지 않았다.
- 에디터는 Claude가 띄운 것이 아니라 이미 열려 있던 인스턴스에 붙었다. Play Mode 진입, 재컴파일 요청, 씬 변경은 없었다.

### 코드 (시작 구성을 정확히 균등하게)
| 파일 | 변경 |
|---|---|
| `Assets/Scripts/Audience/AudienceRules.cs` | `AudienceFlowRules`에 `BalancedInitialComposition` 추가. 생성자 끝에 선택 인자 `bool balancedInitialComposition = false`를 붙여, 다른 호출자(`AudienceFlowConfig`, 에디터 검증)는 기존 동작 그대로다 |
| `Assets/Scripts/Audience/AudienceRosterModel.cs` | `Reset`: 플래그가 켜지면 성향별 같은 수로 시작 관객을 만든다. 나머지 인원이 갈 성향과 입장 순서는 시드 난수로 섞는다 |
| `Assets/Scripts/Stage/AudienceStagePreset.cs` | `[SerializeField] bool balancedInitialComposition = true` 추가 → `CreateFlowRules`로 전달 |

- 세 파일 모두 READY 문서에 없던 파일이고, 작업 시작 때 미커밋 변경이 없었다.
- 시드와 가중치만으로는 정확한 3:3:3이 보장되지 않는다(추첨식이라 시드·인원·증강 보너스에 따라 흔들림). 그래서 코드 옵션이 필요했다.

### 기본값을 `true`로 둔 이유 (지시 예시와 다른 점)
- 지시 예시는 "기본값은 기존 동작 유지(false) + 에셋에서 켜기"였다.
- 그렇게 하면 프리셋 5개 YAML에 새 필드 줄을 직접 추가하거나, 에디터 재컴파일 후 Pipeline으로 켜야 한다. 앞의 것은 AGENTS.md의 "Unity YAML 수작업 금지"에 걸리고(자동 권한 검사에서도 거부됨), 뒤의 것은 Codex가 쓰는 에디터를 재컴파일시킨다.
- 사용자 결정이 "1~5스테이지 모두"이므로 **`AudienceStagePreset`의 기본값만 true**로 두었다. 기존 프리셋 에셋에는 이 필드가 없어 기본값이 그대로 적용된다.
- 스테이지가 아닌 전역 `AudienceFlowConfig` 경로(`CreateRules`)는 선택 인자 기본값 false라 기존 동작 그대로다.
- 특정 스테이지만 되돌리려면 인스펙터에서 해당 프리셋의 체크를 끄면 된다.

### 바꾸지 않은 것
- 총 인원(`initialAudienceCount`), 정원, 유입 간격·확률, 몰입도·감소율, 시드는 바꾸지 않았다.
- 씬, 프리팹, UI, 다른 에셋도 바꾸지 않았다.
- `Assets/Scripts/Editor/StageRuntimeSetup.cs`의 셋업 기본값(`requestDuration: 8f`, arena `1.2f`)도 그대로 뒀다. 이 메뉴는 이미 있는 에셋을 덮어쓰지 않으므로(`if (preset != null) return preset;`, `if (config != null) return config;`) 다시 돌려도 새 값이 유지된다. 새로 만들 때만 옛 값이 들어간다.

## 2. 균등 구성 규칙
- 시작 인원 N을 성향별 `N / 3`명으로 나눈다. 나머지(`N % 3`)명은 무작위 성향 순서의 앞에서부터 1명씩 더한다.
  - 9명 → 3:3:3, 6명 → 2:2:2, 3명 → 1:1:1, 8명 → 3:3:2 계열 (어느 성향이 2인지는 시드 난수)
- 입장 순서도 같은 시드 난수로 섞는다. 같은 성향이 매번 앞자리에 서지 않는다.
- 증강 시작 인원 보너스(`InitialAudienceBonus`)가 붙어도 같은 규칙으로 균등하다.
- 공연 중 자연 유입은 기존대로 가중치 추첨이다. 이제 다섯 스테이지 모두 1:1:1이다.
- 튜토리얼은 자체 고정 구성(`SetRoster`)을 쓰므로 영향이 없다.

## 3. 시뮬레이션 결과 (실제 `AudienceRosterModel`, 방금 컴파일한 런타임 dll)

| 스테이지 | 시작 인원 | 시작 C/S/M (입장 순서) | 결과 |
|---|---|---|---|
| 1 alley_balanced | 3 | **1/1/1** (CSM) | PASS |
| 2 basement_regulars | 6 | **2/2/2** (MCMCSS) | PASS |
| 3 festival_mixed | 8 | **2/3/3** (MMSSCCSM) | PASS (3의 배수 아님 → 최대한 균등) |
| 4 arena_mainstream | 9 | **3/3/3** (CCMMCSSSM) | PASS |
| 5 stadium_final | 6 | **2/2/2** (MCMCSS) | PASS |

- 증강 보너스 +1/+2명: 다섯 스테이지 모두 최대−최소 ≤ 1 (3의 배수면 0) **PASS**
- 시드 0~99 (8명): 모두 3:3:2 계열, 입장 순서는 100개 중 99가지로 다르다
- 유입 가중치 1:1:1, 유입 약 6,000명 표본: C/S/M = 32.2% / 33.5% / 34.3%
- `balanced = false`면 기존 순서(CSMMSS)가 그대로 나온다 (기존 동작 보존) **PASS**
- 전체: **ALL PASS**

## 4. 실행한 검증
- Roslyn 컴파일 (HANDOFF.md와 같은 방식, 산출물은 프로젝트 밖 임시 폴더): 런타임·에디터 **error CS 0건**
- 위 시뮬레이션 (임시 콘솔 앱, 프로젝트 파일 추가 없음)
- 에셋 변경 전후로 Pipeline `get_serialized_fields`로 값을 확인하고 git diff를 확인했다

## 5. Codex가 Play Mode에서 확인할 절차
1. 에디터가 스크립트를 다시 컴파일한 뒤(포커스 시 자동) Console에 새 오류가 없는지 본다.
2. `audience_*` 프리셋 인스펙터에 `Balanced Initial Composition` 체크가 켜져 보이는지 본다(필드가 에셋에 아직 없어도 기본값 true).
3. Stage 4로 공연을 시작해 시작 관객 9명이 Chill 3 · Singalong 3 · Mosh 3인지 본다. `AudienceRosterSystem.Instance.Members`의 Preference를 세면 된다.
4. Stage 2 공연에서 스페셜 관객 요청 게이지가 10초인지 본다.
5. Stage 3(8명)에서 3:3:2 계열인지, 공연 중 유입이 한 성향으로 쏠리지 않는지 본다.

## 6. 추정한 해석
- "관객 구성 3:3:3"을 "모든 스테이지의 시작 구성을 성향별 같은 수로, 유입 가중치도 동일"로 해석했다(지시 해석과 같다).
- 인원이 3의 배수가 아닐 때 남는 1~2명의 성향은 고정하지 않고 시드 난수에 맡겼다. 특정 성향을 늘 많게 하지 않기 위해서다.
- 시드는 그대로 두었다. 시작 구성 자체는 이제 시드와 무관하게 균등하고, 시드는 입장 순서와 나머지 성향만 정한다.
