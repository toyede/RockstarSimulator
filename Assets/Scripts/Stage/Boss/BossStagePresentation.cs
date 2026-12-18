using System;
using System.Collections;
using System.Collections.Generic;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 보스전 연출 담당. 룰(BossBattleRule)이 호출하고, 이 클래스만이 카메라·틴트·손패·입력 잠금을 건드린다.
    ///
    ///   Begin   : 2화면(BossArenaLayout) 표시, 카메라 홈 기록, 엿보기 버튼 표시
    ///   예고    : 카드 잠금 + 타이머 정지 → 틴트·손패 하강 → 라이벌 무대로 팬 → 체류 → 복귀 → 해제 → onComplete (패턴 창 시작)
    ///   엿보기  : 버튼으로 라이벌 무대를 본다. 손패 하강·입력 잠금은 같지만 **타이머·드레인은 멈추지 않는다** (보는 시간이 대가).
    ///             패턴 예고·창 중에는 버튼이 비활성. 다시 버튼을 누르면 돌아온다
    ///   End     : 전부 원상 복구
    ///
    /// 연출 중 공연이 끝나면 즉시 복구한다. 시간은 scaled deltaTime 이라 일시정지 메뉴와 함께 멈춘다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BossArenaLayout))]
    [RequireComponent(typeof(BossCameraDirector))]
    public sealed class BossStagePresentation : MonoBehaviour
    {
        const int DropZoomPulses = 3;
        const float DropZoomAmount = 0.04f;
        const float DropZoomAttackFraction = 0.2f;
        const float PeekArmOverhang = 28f;

        [SerializeField, Tooltip("비우면 룰이 Begin 에서 넘겨준다")] BossBattleConfig config;
        [SerializeField, Tooltip("보스전 동안 랭크·점수·시간 HUD 를 숨긴다 (관객 쟁탈전에서는 보여준다)")] bool hideScoreHud = false;
        [SerializeField, Tooltip("보스전 동안 공연 시계를 숨긴다. 기본은 표시") ] bool hideTimerHud = false;
        [SerializeField, Tooltip("틴트 캔버스 Sorting Order (보스 UI 155 아래, 손패 위)")] int tintSortingOrder = 150;

        [Header("엿보기 버튼")]
        [SerializeField, Tooltip("카메라 전환 버튼 아트. boss_camera 스프라이트를 연결한다")] Sprite peekButtonSprite;
        [SerializeField, Tooltip("한글 폰트. 비우면 DialogueCatalog 스타일 폰트")] TMP_FontAsset font;
        [SerializeField] string peekLabel = "라이벌 무대 보기  [Tab]";
        [SerializeField] string returnLabel = "우리 무대로  [Tab]";
        [SerializeField, Tooltip("화면 세로 위치(px, 1080 기준, 가운데 0). 오른쪽 가장자리에 붙는다")] float peekButtonY = 40f;
        [SerializeField, Tooltip("우하단 기준 버튼 위치. 양수 X는 카메라 암 끝을 화면 밖으로 보낸다.")] Vector2 peekButtonPosition = new Vector2(12f, 158f);
        [SerializeField, Tooltip("키로도 전환한다 (화면 기획: 지정키를 누르면 위로 스크롤)")] bool peekWithTabKey = true;
        [SerializeField, Range(0.1f, 0.85f), Tooltip("라이벌 무대 체류 중 드랍이 터지는 시점. 모든 미션 예고에 적용")]
        float dropImpactAtHoldFraction = 0.55f;
        [SerializeField, Range(110f, 150f), Tooltip("드랍 효과음 큐의 BPM. 4분음표 네 박을 재생한다")]
        float dropKickBpm = 128f;

        BossArenaLayout _arena;
        BossCameraDirector _camera;
        Canvas _tintCanvas;
        Image _tint;
        CardHandUI _hand;
        readonly List<CanvasGroup> _hiddenHud = new List<CanvasGroup>();

        Canvas _peekCanvas;
        Button _peekButton;
        RectTransform _peekRect;
        TMP_Text _peekText;
        Func<bool> _canPeek;

        Coroutine _sequence;
        Coroutine _dropAudioRoutine;
        bool _began;
        bool _locked;
        bool _timerPausedByUs;
        bool _decaySuppressedByUs;
        bool _peeking;
        FeverSystem _pausedFever;

        double DropBeatSeconds => 60d / Mathf.Max(1f, dropKickBpm);

        public bool IsPlaying => _sequence != null;
        public bool IsReady => _began && config != null;
        public bool IsPeeking => _peeking;

        void Awake()
        {
            _arena = GetComponent<BossArenaLayout>();
            _camera = GetComponent<BossCameraDirector>();
        }

        void OnEnable()
        {
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            GameLanguage.Changed += RefreshLanguage;
        }

        void RefreshLanguage() => SetPeekLabel(_peeking);

        void OnDisable()
        {
            GameLanguage.Changed -= RefreshLanguage;
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            End();
        }

        void Update()
        {
            if (!_began || _peekButton == null) return;
            bool allowed = _sequence == null && (_peeking || _canPeek == null || _canPeek());
            _peekButton.interactable = allowed && !MenuBlocksPeek();
            if (peekWithTabKey && _peekButton.interactable && TabPressedThisFrame()) TogglePeek();
        }

        static bool TabPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            return keyboard != null && keyboard.tabKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Tab);
#endif
        }

        // ---------------- 수명 ----------------

        /// <summary>룰 활성. 2화면을 보이고 엿보기 버튼을 켠다. canPeek 은 패턴 중이 아닐 때만 true 를 돌려준다.</summary>
        public void Begin(BossBattleConfig battleConfig, Func<bool> canPeek = null)
        {
            if (battleConfig != null) config = battleConfig;
            _canPeek = canPeek;
            if (_began) return;
            _began = true;

            _arena.Show();
            _hand = FindFirstObjectByType<CardHandUI>();
            if (hideScoreHud) HideScoreHud();
            else if (hideTimerHud) HideTimerHud();
            EnsurePeekButton();
            _peekCanvas.gameObject.SetActive(true);
            SetPeekLabel(false);
        }

        /// <summary>룰 해제·공연 종료. 연출을 끊고 전부 복구한다.</summary>
        public void End()
        {
            if (!_began) return;
            _began = false;

            StopSequence();
            RestoreImmediate();
            _arena.Hide();
            ShowScoreHud();
            if (_peekCanvas != null) _peekCanvas.gameObject.SetActive(false);
        }

        // ---------------- 예고 연출 ----------------

        /// <summary>패턴 예고. 라이벌 무대를 갔다 온 뒤 onComplete (패턴 창 시작). 엿보기 중이면 그 자리에서 이어서 진행.</summary>
        public void PlayPatternAnnounce(Action onComplete)
        {
            if (!IsReady)
            {
                onComplete?.Invoke();
                return;
            }
            StopSequence();
            _peeking = false;
            SetPeekLabel(false);
            _sequence = StartCoroutine(AnnounceSequence(BossCinematicKind.PatternAnnounce, config.CinematicHoldDuration, onComplete));
        }

        /// <summary>[디버그] 왕복만.</summary>
        public void PlayPreview()
        {
            if (!IsReady || _sequence != null || _peeking) return;
            _sequence = StartCoroutine(AnnounceSequence(BossCinematicKind.Preview, config.CinematicHoldDuration, null));
        }

        IEnumerator AnnounceSequence(BossCinematicKind kind, float hold, Action onComplete)
        {
            Lock(pauseTimer: config.PauseTimerDuringCinematic);
            EventBus.Raise(new BossCinematicStarted(kind));

            float fade = config.CinematicFadeDuration;
            EnsureTint();
            // The non-viewed audience is dimmed by camera blend; do not blacken the viewed stage.
            StartCoroutine(FadeTint(0f, fade));
            if (_hand != null) _hand.SetStowed(true, fade, config.HandStowDistance);
            yield return Wait(fade);

            yield return _camera.PanRoutine(BossZone.RivalStage, config.CinematicPanOutDuration);
            float holdElapsed = 0f;
            bool hasDrop = kind == BossCinematicKind.PatternAnnounce;
            double dropStartedAt = -1d;
            double beatSeconds = DropBeatSeconds;
            double zoomDuration = DropZoomPulses * beatSeconds;
            EventBus.Raise(new BossLightingHoldProgress(0f, true));
            // 마지막 줌이 원래 배율로 돌아와야 복귀 이동을 시작한다.
            while (holdElapsed < hold || (hasDrop &&
                (dropStartedAt < 0d || Time.timeAsDouble - dropStartedAt < zoomDuration)))
            {
                holdElapsed += Time.deltaTime;
                EventBus.Raise(new BossLightingHoldProgress(hold <= 0f ? 1f : Mathf.Clamp01(holdElapsed / hold), true));
                if (hasDrop && dropStartedAt < 0d && holdElapsed >= hold * dropImpactAtHoldFraction)
                {
                    dropStartedAt = Time.timeAsDouble;
                    PlayDropImpact(dropStartedAt, beatSeconds);
                }
                if (dropStartedAt >= 0d)
                    UpdateDropZoom(Time.timeAsDouble - dropStartedAt, beatSeconds);
                yield return null;
            }
            _camera.ResetDropZoom();
            EventBus.Raise(new BossLightingHoldProgress(1f, false));
            yield return _camera.PanRoutine(BossZone.OurStage, config.CinematicPanBackDuration);

            StartCoroutine(FadeTint(0f, fade));
            if (_hand != null) _hand.SetStowed(false, fade, config.HandStowDistance);
            yield return Wait(fade);

            Unlock();
            _sequence = null;
            EventBus.Raise(new BossCinematicEnded(kind));
            onComplete?.Invoke();
        }

        void UpdateDropZoom(double elapsed, double beatSeconds)
        {
            double beat = elapsed / beatSeconds;
            if (beat >= DropZoomPulses)
            {
                _camera.ResetDropZoom();
                return;
            }

            float phase = (float)(beat - Math.Floor(beat));
            float pulse = phase < DropZoomAttackFraction
                ? Mathf.SmoothStep(0f, 1f, phase / DropZoomAttackFraction)
                : Mathf.SmoothStep(1f, 0f, (phase - DropZoomAttackFraction) / (1f - DropZoomAttackFraction));
            _camera.SetDropZoom(DropZoomAmount * pulse);
        }

        void PlayDropImpact(double startedAt, double beatSeconds)
        {
            EventBus.Raise(new BossDropImpact());
            if (!_began || !isActiveAndEnabled) return;
            StopDropAudio();
            _dropAudioRoutine = StartCoroutine(PlayDropAudio(startedAt, beatSeconds));
        }

        IEnumerator PlayDropAudio(double startedAt, double beatSeconds)
        {
            // scaled clock: Pause에서는 남은 박자도 멈춘다. 매 박은 드랍 시점 기준으로 계산한다.
            Sound.Play("boss_specialdrop", 0.5f);
            for (int beat = 0; beat < 4; beat++)
            {
                double beatAt = startedAt + beat * beatSeconds;
                while (Time.timeAsDouble < beatAt || Time.timeScale <= 0f) yield return null;
                Sound.Play(beat % 2 == 0 ? "boss_drumkick" : "boss_drumkick2");
            }
            _dropAudioRoutine = null;
        }

        void StopDropAudio()
        {
            if (_dropAudioRoutine == null) return;
            StopCoroutine(_dropAudioRoutine);
            _dropAudioRoutine = null;
        }

        // ---------------- 엿보기 ----------------

        /// <summary>버튼: 라이벌 무대 보기 ↔ 우리 무대로 돌아가기.</summary>
        public void TogglePeek()
        {
            if (!IsReady || _sequence != null || MenuBlocksPeek()) return;
            if (_peeking) EndPeek();
            else if (_canPeek == null || _canPeek()) BeginPeek();
        }

        static bool MenuBlocksPeek() => Time.timeScale <= 0f ||
            (UIManager.HasInstance && UIManager.Instance.AnyPopupOpen);

        void BeginPeek()
        {
            _peeking = true;
            SetPeekLabel(true);
            _sequence = StartCoroutine(PeekSequence(true));
        }

        void EndPeek()
        {
            _peeking = false;
            SetPeekLabel(false);
            _sequence = StartCoroutine(PeekSequence(false));
        }

        IEnumerator PeekSequence(bool toRival)
        {
            float fade = config.CinematicFadeDuration;
            EnsureTint();
            if (toRival)
            {
                Lock(pauseTimer: false); // 엿보기는 타이머·드레인을 멈추지 않는다
                EventBus.Raise(new BossCinematicStarted(BossCinematicKind.Peek));
                StartCoroutine(FadeTint(0f, fade));
                if (_hand != null) _hand.SetStowed(true, fade, config.HandStowDistance);
                yield return Wait(fade);
                yield return _camera.PanRoutine(BossZone.RivalStage, config.PeekPanDuration);
                _sequence = null;
                yield break;
            }

            yield return _camera.PanRoutine(BossZone.OurStage, config.PeekPanDuration);
            StartCoroutine(FadeTint(0f, fade));
            if (_hand != null) _hand.SetStowed(false, fade, config.HandStowDistance);
            yield return Wait(fade);
            Unlock();
            _sequence = null;
            EventBus.Raise(new BossCinematicEnded(BossCinematicKind.Peek));
        }

        void SetPeekLabel(bool peeking)
        {
            if (_peekText != null)
                _peekText.text = peeking
                    ? GameLanguage.Pick(returnLabel, "Our stage  [Tab]")
                    : GameLanguage.Pick(peekLabel, "Rival stage  [Tab]");
            if (_peekRect != null)
            {
                _peekRect.anchorMin = _peekRect.anchorMax = new Vector2(1f, 0f);
                _peekRect.pivot = new Vector2(1f, 0f);
                _peekRect.anchoredPosition = peekButtonPosition + Vector2.right * PeekArmOverhang;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        IEnumerator FadeTint(float target, float duration)
        {
            if (_tint == null) yield break;
            _tintCanvas.gameObject.SetActive(true);
            float from = _tint.color.a;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
                _tint.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, target, t));
                yield return null;
            }
            _tint.color = new Color(0f, 0f, 0f, target);
            if (target <= 0f) _tintCanvas.gameObject.SetActive(false);
        }

        // ---------------- 잠금 ----------------

        void Lock(bool pauseTimer)
        {
            if (!_locked)
            {
                _locked = true;
                CardDragHandler.SuspendForBoss();
                CardInput.Locked = true;
                if (SpecialAudienceManager.HasInstance) SpecialAudienceManager.Instance.SetBossHold(true);
                if (FeverSystem.HasInstance)
                {
                    _pausedFever = FeverSystem.Instance;
                    _pausedFever.SetBossPresentationPaused(true);
                }
            }
            if (pauseTimer && !PerformanceTimer.IsPaused)
            {
                PerformanceTimer.SetPaused(true);
                if (HypeSystem.HasInstance) HypeSystem.Instance.SetDecayPaused(true);
                _timerPausedByUs = true;

                // 카드를 못 내는 동안 관객 몰입도가 깎이면 억울하므로 자연 감소도 같이 멈춘다
                AudienceRosterSystem roster = AudienceRosterSystem.HasInstance ? AudienceRosterSystem.Instance : null;
                if (roster != null && !roster.SuppressEngagementDecay)
                {
                    roster.SuppressEngagementDecay = true;
                    _decaySuppressedByUs = true;
                }
            }
        }

        void Unlock()
        {
            if (!_locked) return;
            _locked = false;
            CardInput.Locked = false;
            if (SpecialAudienceManager.HasInstance) SpecialAudienceManager.Instance.SetBossHold(false);
            if (_pausedFever != null) _pausedFever.SetBossPresentationPaused(false);
            _pausedFever = null;
            if (_timerPausedByUs)
            {
                PerformanceTimer.SetPaused(false);
                if (HypeSystem.HasInstance) HypeSystem.Instance.SetDecayPaused(false);
                _timerPausedByUs = false;
            }
            if (_decaySuppressedByUs)
            {
                if (AudienceRosterSystem.HasInstance) AudienceRosterSystem.Instance.SuppressEngagementDecay = false;
                _decaySuppressedByUs = false;
            }
        }

        void StopSequence()
        {
            StopDropAudio();
            _camera.ResetDropZoom();
            if (_sequence == null) return;
            StopCoroutine(_sequence);
            _sequence = null;
        }

        /// <summary>연출을 끊고 카메라·틴트·손패·잠금을 즉시 되돌린다.</summary>
        void RestoreImmediate()
        {
            EventBus.Raise(new BossLightingHoldProgress(0,false));
            StopDropAudio();
            StopAllCoroutines();
            _sequence = null;
            _peeking = false;
            SetPeekLabel(false);
            Unlock();
            _camera.SnapHome();
            if (_tint != null)
            {
                _tint.color = new Color(0f, 0f, 0f, 0f);
                _tintCanvas.gameObject.SetActive(false);
            }
            if (_hand != null) _hand.SetStowed(false, 0f, 0f);
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (!_began) return;
            if (e.Current == GameState.GameOver || e.Current == GameState.Ready)
            {
                RestoreImmediate();
                if (_peekCanvas != null) _peekCanvas.gameObject.SetActive(false);
            }
        }

        // ---------------- HUD ----------------

        void HideScoreHud()
        {
            _hiddenHud.Clear();
            HideHudOf(FindFirstObjectByType<ScoreRankUI>());
            HideHudOf(FindFirstObjectByType<ScoreUI>());
            if (hideTimerHud) HideHudOf(FindFirstObjectByType<PerformanceTimerUI>());
        }

        /// <summary>시간 바만 숨긴다. 시간 바가 자기 캔버스 루트여도 CanvasGroup 으로 가린다 (손패가 그 아래에 있으면 건너뛴다).</summary>
        void HideTimerHud()
        {
            _hiddenHud.Clear();
            PerformanceTimerUI timer = FindFirstObjectByType<PerformanceTimerUI>();
            if (timer == null) return;
            GameObject go = timer.gameObject;
            if (_hand != null && _hand.transform.IsChildOf(go.transform)) return;

            CanvasGroup group = go.GetComponent<CanvasGroup>();
            if (group == null) group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            _hiddenHud.Add(group);
        }

        void HideHudOf(Component component)
        {
            if (component == null) return;
            GameObject go = component.gameObject;
            if (go.GetComponent<Canvas>() != null) return;
            if (_hand != null && _hand.transform.IsChildOf(go.transform)) return;

            CanvasGroup group = go.GetComponent<CanvasGroup>();
            if (group == null) group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            _hiddenHud.Add(group);
        }

        void ShowScoreHud()
        {
            for (int i = 0; i < _hiddenHud.Count; i++)
            {
                CanvasGroup group = _hiddenHud[i];
                if (group == null) continue;
                group.alpha = 1f;
                group.blocksRaycasts = true;
                group.interactable = true;
            }
            _hiddenHud.Clear();
        }

        // ---------------- 틴트 · 버튼 ----------------

        void EnsureTint()
        {
            if (_tintCanvas != null) return;

            var canvasObject = new GameObject("BossCinematicTint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _tintCanvas = canvasObject.GetComponent<Canvas>();
            _tintCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _tintCanvas.sortingOrder = tintSortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var imageObject = new GameObject("Tint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = imageObject.GetComponent<RectTransform>();
            rect.SetParent(canvasObject.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            _tint = imageObject.GetComponent<Image>();
            _tint.color = new Color(0f, 0f, 0f, 0f);
            _tint.raycastTarget = false;

            _tintCanvas.gameObject.SetActive(false);
        }

        void EnsurePeekButton()
        {
            if (_peekCanvas != null) return;

            TMP_FontAsset resolvedFont = font;
            if (resolvedFont == null)
            {
                DialogueCatalog catalog = DialogueCatalog.LoadDefault();
                if (catalog != null && catalog.Style != null) resolvedFont = catalog.Style.Font;
            }

            var canvasObject = new GameObject("BossPeekCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            _peekCanvas = canvasObject.GetComponent<Canvas>();
            _peekCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _peekCanvas.sortingOrder = tintSortingOrder + 2; // 틴트 위, 보스 UI(155) 아래
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var buttonObject = new GameObject("PeekButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            _peekRect = buttonObject.GetComponent<RectTransform>();
            _peekRect.SetParent(canvasObject.transform, false);
            const float cameraArtWidth = 330f;
            _peekRect.sizeDelta = peekButtonSprite != null
                ? new Vector2(cameraArtWidth, cameraArtWidth * peekButtonSprite.rect.height / peekButtonSprite.rect.width)
                : new Vector2(240f, 56f);
            var image = buttonObject.GetComponent<Image>();
            image.sprite = peekButtonSprite;
            image.preserveAspect = true;
            image.color = peekButtonSprite != null ? Color.white : new Color(0.1f, 0.07f, 0.12f, 0.9f);
            _peekButton = buttonObject.GetComponent<Button>();
            var colors = _peekButton.colors;
            colors.highlightedColor = new Color(0.85f, 0.8f, 0.88f, 1f);
            colors.pressedColor = new Color(0.65f, 0.6f, 0.68f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            _peekButton.colors = colors;
            _peekButton.navigation = new Navigation { mode = Navigation.Mode.None };
            _peekButton.onClick.AddListener(TogglePeek);

            var textObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            var textRect = textObject.GetComponent<RectTransform>();
            textRect.SetParent(_peekRect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            if (peekButtonSprite != null)
            {
                textRect.anchorMin = textRect.anchorMax = new Vector2(0.5f, 0f);
                textRect.pivot = new Vector2(0.5f, 1f);
                textRect.anchoredPosition = new Vector2(-24f, -8f);
                textRect.sizeDelta = new Vector2(280f, 34f);
                var caption=RoadKit.Add(_peekRect,"U04",280,40,-24,-25,2);
                caption.rectTransform.anchorMin=caption.rectTransform.anchorMax=new Vector2(.5f,0);
                caption.transform.SetAsFirstSibling();
                caption.raycastTarget=true;
            }
            _peekText = textObject.GetComponent<TextMeshProUGUI>();
            if (resolvedFont != null) _peekText.font = resolvedFont;
            _peekText.fontSize = 24f;
            _peekText.alignment = TextAlignmentOptions.Center;
            _peekText.color = Color.white;
            _peekText.raycastTarget = false;

            SetPeekLabel(false);
            _peekCanvas.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        /// <summary>[에디터 셋업 전용]</summary>
        public void EditorConfigure(BossBattleConfig battleConfig) => config = battleConfig;
#endif
    }
}
