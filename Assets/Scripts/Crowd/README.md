# 관객 비주얼 피드백 (CONTEXT STAGE)

호응도(Hype)에 따라 관객 스프라이트와 움직임을 `Low → Middle → High` 로 바꾼다.
**High 상태에서는 관객이 방방 뛴다.**

## 1. 셋업

```
Tools/Crowd/Setup Crowd Scene
```

1. `Assets/Settings/CrowdMoodConfig.asset` 생성
2. `Assets/Sprites/Crowd/crowd_low·middle·high.png` 의 슬라이스된 스프라이트를 상태별 세트로 자동 연결
3. 씬에 `[Crowd]`(CrowdMoodDirector + CrowdSpawner) 배치

실행 후 **Ctrl+S 로 씬을 저장**해야 다른 팀원 컴퓨터에서도 보인다.
아트가 시트를 다시 슬라이스하면 `Tools/Crowd/Reassign Crowd Sprites` 만 다시 누르면 된다.

## 2. 구조

```
HypeSystem ──HypeChanged──▶ CrowdMoodDirector ──ICrowdMoodReactor──▶ CrowdMemberView (관객 N명)
                                   │                                  └ 스프라이트 교체 + 절차적 움직임
                                   └──CrowdMoodChanged(EventBus)──▶ 조명·카메라·UI (원하는 쪽이 구독)
```

- 상태 판정은 사운드(`CrowdAmbienceConfig`)와 **같은 `HypeTierUtil`** 을 쓴다
  → 경계값만 맞춰두면 소리와 그림이 정확히 같은 순간에 바뀐다
- 관객은 `CrowdSpawner`에 명시적으로 연결된 Chill/Singalong/Mosh 프리팹을 풀처럼 재배치한다.
  누락된 프리팹을 런타임 임시 도형으로 가리지 않으므로 셋업 오류를 즉시 발견할 수 있다.
- 반응자는 등록 즉시 현재 상태를 받으므로, 늦게 생성돼도 상태가 어긋나지 않는다

## 3. 움직임 (애니메이터 없음)

상태별 스프라이트가 1종류뿐이어도 구분되도록 움직임을 전부 코드로 만든다.

| 요소 | 설명 | Low | Middle | High |
|---|---|---|---|---|
| bob | 제자리 위아래 까딱임 | 느리고 작게 | 뚜렷하게 | 빠르게 |
| sway | 좌우로 기울기 | 2° | 6° | 8° |
| **jump** | **포물선 점프 (방방)** | 없음 | 없음 | **0.45유닛 · 초당 1.8회** |
| squash | 착지 시 눌림 | – | – | 15% |

관객마다 위상(phase)·속도·좌우반전이 달라 군무처럼 보이지 않고,
상태 전환은 `moodBlendDuration`(기본 0.6초) 동안 수치가 섞여 툭 끊기지 않는다.

## 4. 튜닝

전부 `Assets/Settings/CrowdMoodConfig.asset` 에서 한다. 코드 수정 불필요.

- 상태 경계: `minNormalized` (기본 0 / 0.4 / 0.7 — **사운드 콘픽과 같은 값으로 유지할 것**)
- 상태별 색조 `tint`, 크기 `scaleMultiplier`
- 움직임: `bobHeight/Speed`, `swayAngle/Speed`, `jumpHeight`, `jumpsPerSecond`, `airTimeRatio`, `squash`
- `jumpHeight` 를 0보다 크게 주면 **어느 상태든** 점프한다 (Middle 도 살짝 뛰게 하고 싶으면 0.15 정도)

배치는 `[Crowd]` 오브젝트의 `CrowdSpawner` 인스펙터에서:
줄 수 / 한 줄 인원 / 간격 / 흐트러짐 / 앞줄 크기 / 줄마다 줄어드는 비율 / seed.

## 5. 확장 포인트

**상태를 4단계 이상으로 늘리기** — 콘픽 리스트에 항목 추가 → `CrowdSetupMenu.MoodSheets` 표에 시트 한 줄 추가. 코드 로직은 그대로.

**다른 연출을 관객과 동시에 반응시키기** — `ICrowdMoodReactor` 구현 후 등록:

```csharp
public class StageLight : MonoBehaviour, ICrowdMoodReactor
{
    void OnEnable()  => CrowdMood.Register(this);
    void OnDisable() => CrowdMood.Unregister(this);

    public void OnCrowdMoodChanged(CrowdMoodTier tier, int index, bool instant)
        => GetComponent<Light2D>().color = tier.tint;   // 관객과 같은 프레임에 바뀐다
}
```

느슨하게 붙이고 싶으면 EventBus 도 된다.

```csharp
EventBus.Subscribe<CrowdMoodChanged>(e => Debug.Log($"{e.PreviousIndex} → {e.Index} ({e.MoodName})"));
```

**스프라이트 프레임 애니메이션으로 바꾸기** — 아트가 진짜 프레임 시트를 주면
해당 상태의 `spriteCycleFps` 를 0보다 크게만 하면 세트를 프레임처럼 순환한다 (코드 수정 불필요).

## 6. 연출용 API

```csharp
CrowdMood.Current;              // "Low" / "Middle" / "High"
CrowdMood.ForceMood("High");    // 앙코르 연출 중 강제 고조
CrowdMood.ReleaseForcedMood();  // 호응도 추종으로 복귀
```

## 7. 테스트

`Space` 로 공연 시작 → `1`(Perfect) 을 두세 번 눌러 호응도를 70% 이상으로 올리면 High 로 바뀌며 관객이 뛴다.
`3`·`4` 로 떨어뜨리면 다시 가라앉는다. (`HypeDebugInput`)

---

## 장식용 배경 군중 (`DecorativeCrowd`)

```
Tools/Art/Setup Decorative Crowd   →   Ctrl+S
```

배경 뒤쪽에 서 있는 그림. **판정도 점수도 없다** — 실제 관객(`AudienceRosterSystem`)과
혼동하지 말 것. 관객 명단과 콤보를 **읽기만** 하고 어느 시스템도 수정하지 않는다.

| 반응 | 구독 이벤트 | 동작 |
|---|---|---|
| 모이고 흩어짐 | `AudienceSummaryChanged` | 관객 수 / (정원 × `audienceRatioForFull`) 비율 → 0 ~ `maxCount`(9) |
| 들썩임 | `ComboChanged` | 콤보 0 → `comboForFullMotion`(10) 사이를 `calmMotion` ~ `hypeMotion` 으로 섞는다 |

인원 비율을 **정원 대비**로 계산하므로 관객 정원 설정이 바뀌어도 자동으로 따라간다.
관객이 한 명이라도 있으면 `minimumWhenAnyAudience` 만큼은 남겨 배경이 통째로 비지 않게 한다.

움직임은 일반 관객과 **같은 공식**(`CrowdMotionEvaluator.EvaluateBlended`)을 쓴다.
뒤쪽 사람들만 다른 리듬으로 흔들리면 눈에 거슬리기 때문이다.

개체는 Awake 에 `maxCount` 만큼 한 번 만들어 두고 보이고 숨기기만 한다 —
관객이 드나들 때마다 Instantiate/Destroy 하지 않는다.
여러 명이 동시에 바뀔 때는 `stagger` 만큼 한 명씩 늦춰 우르르 떠오르지 않게 한다.

### 정렬 주의

장식 군중(Anonymous)은 **배경 소품 뒤**에 선다. 순서(Default 레이어):

| Order | 그림 |
|---|---|
| −2 이하 | Base 배경(벽·바닥·하늘). `StageBackgroundView` 가 −2 이하로 내린다 |
| −1 | 장식 군중 SortingGroup (`StageBackgroundView.AnonymousCrowdOrder`) |
| 0 | 배경 장비 레이어(`backgroundEquipment`, Base 에서 떼어 낸 삼각대·횃불·앰프 등 투명 PNG) |
| 1 | 조명 레이어 |
| 5~ | 실제 관객 |
| 44·46 | 밴드·전경 소품 |

장비가 Base 에 그려진 채인 맵(분리 그림이 없는 맵)은 `StageVisualCatalog` 의 `decorativeCrowdKeepOut`
(Base 그림 픽셀 좌표 사각형, 왼쪽 위가 0,0)에 걸치는 자리에 장식 군중을 세우지 않는다
(`DecorativeCrowd.SetKeepOutZones`). 분리 그림이 오면 `backgroundEquipment` 를 넣고 keep-out 을 비운다.

### 확인

인스펙터 `⋮` → `Debug/Show All` · `Debug/Hide All` · `Debug/Max Motion` · `Debug/Calm Motion`
