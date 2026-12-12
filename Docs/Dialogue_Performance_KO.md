# Raccoon Roll · 대화 연출

한국어 대본은 첨부한 RaccoonRoll_Script_Final.md와 바이트 단위로 동일하다. Unity에서 읽도록 파일명만 Script.txt로 바꿨다. 화면에서는 지문을 감싼 마크다운과 줄바꿈을 해석하고 이모지 3개를 기존 EmojiOne에 연결한다. CHILL-10의 표기도 그대로 유지했다.

## 수정 위치

- Assets/Resources/Dialogue/Performance/Script.txt: 12시퀀스, 220줄. 첨부 SHA-256 4412DD276932D304F53462FA2C4C97E3153E2D063B5B73EA7FA7CD6E4A2F1544.
- 같은 폴더의 Direction.txt: 탭으로 구분, 대사 ID로 결합. face=스탠딩 표정, move=pop/nod/dip/lean/tilt/tremble, icon=이모트, burst=파티클, prop=지문 소품, audio=SoundLibrary ID, cue=기존 케이블 연출, en=영문. 연출을 빼려면 그 칸만 비운다. 대사 순서는 Script.txt를 따른다.
- Frames.txt: 이름, 첫 프레임 번호, 프레임별 유지 시간(ms). 파티클은 이름과 인덱스만. Faces.txt와 Inserts.txt는 표정 슬롯 및 소품 사각형. .bytes는 압축 손실 없는 PNG 원본으로 런타임 Point 필터 사용.
- Assets/Scripts/Dialogue/DialoguePanel.cs: 기존 대화창에 연결. DialogueBeat.cs는 대본·연출표·페이지, DialogueArt.cs는 그림, DialogueStage.cs는 동작·알파·연기·방송 잡음. 대사 데이터가 없거나 시퀀스가 불일치하면 기존 시퀀스와 영어 번역으로 돌아간다.

## 동작과 검수 지점

- 이모트: 48×48, 14종 39프레임 + 물음표 왼쪽 방향 3장. 공용 파티클: 16×16, 8종. 원본 알파 0 또는 255. 실제 재생은 마지막 프레임을 180ms 동안 SmoothStep으로 감쇠한다. 다음 줄로 넘길 때는 기존 이모트와 새 이모트가 서로 다른 자리에서 처리된다. 스킵, 포스터 전환, 패널 종료는 즉시 정리한다.
- S01-06~09: 땀 → 주목 → 물음표. 빠르게 넘길 때 이전 효과가 계속 남지 않는지 확인.
- S02-04~08: 케이블, 먼지, 분노, 연기. S02-28: 스컹크가 놀라며 잠시 커지고 점멸한다.
- S04-01 → S04-01a → S04-02: 방송 잡음, 인터뷰, 고슴도치, 대기실. 긴 문장은 원본 줄바꿈에서 페이지를 나눈다. 페이지 전환에는 소리와 연출을 재시작하지 않는다.
- S05-04/08/10: 이모지 확인. S05-25: 색종이. 일러스트 전용 엔딩에는 기존 hidePortraits 설정을 유지해 스탠딩이 그림을 덮지 않는다.
- 12시퀀스와 C# 대본 파서·페이지 복원·알파 함수는 별도 실행으로 검증했다. 220줄, 각 언어 237화면. 합성 GIF는 캐릭터를 확대한 시안이며 실제 게임 캡처가 아니다. Unity Pipeline이 연결되지 않아 실제 화면, 음량, 빠른 입력과 스킵, WebGL은 미검증.
- Unity 6000.3 uGUI 참고: 프로젝트 내 UIBasicLayout, class-RectTransform, class-CanvasGroup, script-RawImage. 기존 Image와 Sprite, 비상호작용 오버레이 사용. 새 에셋 임포트와 메타 파일 생성은 에디터에서 진행한다.
