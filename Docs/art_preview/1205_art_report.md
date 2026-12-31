# Raccoon Roll — 카드 예측 임시 아트 검수표

2026-12-05 · Unity 6000.3.20f1 · ART-01–07

필수 29장과 선택 사양인 꼬리 달린 색 칩 1장, 총 **30장**이다. 임시 에셋을 같은 파일명과 크기로 교체할 수 있다. 기존 카드·관객 에셋은 바꾸지 않았다.

[전체 시트 8배](1205_contact_8x.png) · [동일 시트 흑백](1205_contact_8x_gray.png) · [성향색 3종과 검정 / 60% 비교](1205_contrast_8x.png) · [자세 변화 15fps GIF](1205_pose_15fps.gif) · [Git 상태 원문](1205_git_status.txt)

## 파일별 실제 색

프로젝트에 임포트한 PNG에서 불투명 픽셀의 RGB를 직접 읽은 값이다. 30장 모두 RGBA PNG이고 알파의 고유값은 정확히 0과 255다. 완전 투명 픽셀의 RGB는 0이며 아래 색 수에는 넣지 않았다.

| 경로 (저장소 루트 기준) | 실제 크기(px) | 실제 불투명 팔레트 |
| --- | --- | --- |
| `Assets/Sprites/1205_art/ART-01/mood_calm.png` | 16 × 16 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-01/mood_hype.png` | 16 × 16 | `#111111` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_cooldown_0000.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_cooldown_0001.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_cooldown_0002.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_cooldown_0003.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_cooldown_0004.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_cooldown_0005.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_heatup_0000.png` | 32 × 32 | `#111111` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_heatup_0001.png` | 32 × 32 | `#111111` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_heatup_0002.png` | 32 × 32 | `#111111` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_heatup_0003.png` | 32 × 32 | `#111111` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_heatup_0004.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-02/pose_heatup_0005.png` | 32 × 32 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-03/color_chip.png` | 12 × 12 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-03/color_chip_tail.png` | 12 × 12 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_chill_bear_calm.png` | 48 × 48 | `#111111` · `#31DFEA` · `#DAA24F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_chill_fox_calm.png` | 48 × 48 | `#111111` · `#31DFEA` · `#DAA24F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_chill_hype.png` | 48 × 48 | `#111111` · `#31DFEA` · `#DAA24F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_mosh_bear_calm.png` | 48 × 48 | `#111111` · `#DAA24F` · `#F01F1F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_mosh_fox_calm.png` | 48 × 48 | `#111111` · `#DAA24F` · `#F01F1F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_mosh_hype.png` | 48 × 48 | `#111111` · `#DAA24F` · `#F01F1F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_singalong_bear_calm.png` | 48 × 48 | `#111111` · `#6431EA` · `#DAA24F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_singalong_fox_calm.png` | 48 × 48 | `#111111` · `#6431EA` · `#DAA24F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-04/portrait_singalong_hype.png` | 48 × 48 | `#111111` · `#6431EA` · `#DAA24F` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-05/preview_dislike.png` | 16 × 16 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-05/preview_like.png` | 16 × 16 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-05/preview_neutral.png` | 16 × 16 | `#111111` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-06/goal_marker.png` | 16 × 16 | `#111111` · `#F7CA74` · `#FFFFFF` |
| `Assets/Sprites/1205_art/ART-07/sniper_badge.png` | 27 × 27 | `#111111` · `#FFFFFF` |

## 초상 원본과 잘라낸 영역

모두 해당 애니메이션의 첫 프레임이다. 좌표는 원본 PNG의 왼쪽 위를 원점으로 한 `left, top, right, bottom`이며 마지막 두 경계는 포함하지 않는다. 아래 영역에서 해당 관객의 머리·상체만 남긴 뒤 최근접 이웃으로 정수 축소했다. 옷깃·소매를 유지하고 다른 관객, 떨어진 픽셀과 여우의 꼬리 끝은 제외했다. 성향 색은 의상 구분에 쓰고, 털은 허용된 명암색으로 줄였다.

| 초상 | 원본 첫 프레임 | 크롭 경계(px) | 원본:결과 |
| --- | --- | --- | --- |
| `portrait_chill_bear_calm.png` | `Assets/Sprites/1101_art/chill_calm_v2/v3_Video_9_0000.png` | `419, 661, 541, 831` | 4:1 |
| `portrait_chill_fox_calm.png` | `Assets/Sprites/1101_art/chill_calm_v2/v3_Video_9_0000.png` | `80, 671, 198, 839` | 4:1 |
| `portrait_chill_hype.png` | `Assets/Sprites/Crowd/Animated/Chill/Chill_Hype/Chill_high_0000.png` | `258, 467, 389, 572` | 3:1 |
| `portrait_mosh_bear_calm.png` | `Assets/Sprites/1101_art/mosh_calm_v2/v2_Video_31_0000.png` | `407, 665, 555, 832` | 4:1 |
| `portrait_mosh_fox_calm.png` | `Assets/Sprites/1101_art/mosh_calm_v2/v2_Video_31_0000.png` | `75, 670, 202, 826` | 4:1 |
| `portrait_mosh_hype.png` | `Assets/Sprites/Crowd/Animated/Mosh/Mosh_hype/Mosh_hype_0000.png` | `227, 436, 398, 591` | 4:1 |
| `portrait_singalong_bear_calm.png` | `Assets/Sprites/1101_art/singalong_calm_v2/v2_Video_4_0000.png` | `404, 665, 557, 843` | 5:1 |
| `portrait_singalong_fox_calm.png` | `Assets/Sprites/1101_art/singalong_calm_v2/v2_Video_4_0000.png` | `85, 192, 188, 358` | 4:1 |
| `portrait_singalong_hype.png` | `Assets/Sprites/Crowd/Animated/Singalong/Singalong_Hype/Video_5_0000.png` | `187, 414, 416, 640` | 6:1 |

잔잔 상태는 세 의상 모두 **여우와 곰**으로 통일했다. 달아오름 세 장도 같은 **곰**으로 맞춰 동물 대신 **포즈**를 비교할 수 있다. 복장 단서는 Chill의 재킷 깃·넥타이, Singalong의 트랙 재킷 줄무늬·지퍼, Mosh의 후드·민소매 조끼다.

## 픽셀 검수와 적용 메모

- 전체 30장의 이름·크기·알파와 그룹별 허용 팔레트, 바깥 경계의 1px 먹선(`#111111`)을 검사했다. 전체 시트의 각 타일을 원본과 픽셀 블록 단위로 대조했다. 원본 1px이 시트에서 정확히 8×8px이며, 흑백 시트도 같은 배치·명도 변환이다.
- **ART-05:** 세 얼굴의 실루엣과 눈 좌표가 동일하다. 실제 변경 픽셀은 눈썹·입 안에만 있다. 검정·하늘·보라·빨강 배경에서 60% 합성본을 대조한 결과, 두 표정 사이의 차이는 가장 적은 조합에서도 16×16 원본 기준 **22픽셀**이다. 60%는 검수용 합성값으로, 에셋 파일의 알파에는 들어 있지 않다.
- **ART-02:** 각 6프레임이 서로 다르다. 불꽃 중심이 위로, 연기는 아래로 이동한다. 식음 마지막 프레임은 작고 둥근 연기 한 덩이로 끝난다. 재생 기준은 15fps, 1회 0.4초다. PNG에는 재생 속도 정보가 없으므로 연동 시 지정한다. GIF는 문서용으로만 제공한다.
- **ART-07:** 배지 27×27의 (13,13)은 흰 점이고 상하좌우가 대칭이다. 흰 외곽 링 바깥에 1px 먹선을 뒀다. 카드 위 6px 돌출 배치는 UI에서 처리하며 기존 80×120 카드 이미지에 합성하지 않았다.
- **연결 확인:** 이미 열려 있던 Unity 에디터에서 신규 PNG 30개가 각각 고유한 GUID로 검색됐다. 임포트 전후 동일 콘솔 세션에서 새 오류는 0건이었다. 에디터를 새로 열거나 플레이 모드로 전환하지 않았다.
- **필요한 임포트 설정(이번 작업에서 변경하지 않음):** 단일 UI 스프라이트로 연결할 때 Sprite (2D and UI) / Single, Filter Mode = Point, Compression = None, Pixels Per Unit = 100. 예측 아이콘의 60% 투명도와 색 칩 틴트는 런타임에서 적용한다.
- 필수 항목 누락 없음. 게임플레이 코드·프리팹·씬·ScriptableObject·효과음·기존 임포트 설정은 수정하지 않았다. 새 메타 파일은 Unity가 생성했다. 검수 시트는 Assets 밖에만 두었고, 커밋·푸시하지 않았다.
