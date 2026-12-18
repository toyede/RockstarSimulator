using System.Collections;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using LegacyText = UnityEngine.UI.Text;

namespace ContextStage
{
    /// <summary>
    /// 우측 상단의 단일 종합 콤보 HUD. 개별 관객 반응은 AudienceReactionPopup이,
    /// 이 UI는 카드 한 장의 성공/실패와 현재 콤보/Fever 상태를 보여준다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ComboTextUI : MonoBehaviour
    {
        [Header("Text (assign either one)")]
        [SerializeField] TMP_Text comboText;
        [SerializeField] LegacyText legacyComboText;
        [SerializeField, Tooltip("방금 얻은 콤보와 점수 전용. 비어 있으면 런타임에 자식 Text를 만든다")]
        TMP_Text recentGainText;
        [SerializeField] LegacyText legacyRecentGainText;

        [Header("Compact HUD (optional)")]
        [SerializeField] private LegacyText comboValueText;
        [SerializeField] private LegacyText feverProgressText;
        [SerializeField] private LegacyText feverValueText;
        [SerializeField] private HudNumberFeedback numberFeedback;
        [SerializeField, Min(0f), Tooltip("숫자가 왼쪽 정렬일 때 숫자 끝과 COMBO 글자 사이 간격")]
        private float comboLabelGap = 12f;
        int _displayedFeverSecond = -1;
        // 숫자가 왼쪽 정렬이면 COMBO 글자를 자릿수만큼 옮긴다. 기준값은 반동 전 Awake 에서 잡는다.
        bool _labelFollowsDigits;
        float _valueLeft;
        int _labelDigits = -1;
        public RectTransform FeverGuideAnchor => feverProgressText != null
            ? feverProgressText.rectTransform : (RectTransform)transform;

        bool Compact => comboValueText != null && feverProgressText != null;

        [Header("Presentation")]
        [FormerlySerializedAs("lostMessageDuration")]
        [SerializeField, Min(0.1f)] float resultMessageDuration = 0.9f;
        [SerializeField] Color normalColor = new Color32(0xFB, 0xB9, 0x54, 0xFF);
        [SerializeField] Color successColor = new Color32(0x91, 0xDB, 0x69, 0xFF);
        [SerializeField] Color mixedColor = new Color32(0x9B, 0xAB, 0xB2, 0xFF);
        [SerializeField] Color lostColor = new Color32(0xEA, 0x4F, 0x36, 0xFF);
        [SerializeField] Color specialColor = new Color32(0x30, 0xE1, 0xB9, 0xFF);
        [SerializeField] Color feverColor = new Color32(0xF9, 0xC2, 0x2B, 0xFF);
        [SerializeField, Tooltip("콤보가 한 번에 2 이상 오를 때의 +N 색")]
        Color multiComboGainColor = new Color32(0xEA, 0x4F, 0x36, 0xFF);
        [SerializeField, Min(0f)] float cardPresentationDelay = 0.085f;
        [SerializeField, Min(0.1f)] float recentGainDuration = 1.05f;
        [SerializeField, Min(0.01f)] float punchInDuration = 0.1f;
        [SerializeField, Min(0.01f)] float settleDuration = 0.12f;
        [SerializeField, Min(1f)] float punchScale = 1.2f;

        int _currentCombo;
        float _currentMultiplier = 1f;
        float _restoreAt;
        bool _showingResult;
        bool _showingFever;
        Coroutine _presentationRoutine;
        Coroutine _recentGainRoutine;
        RectTransform _recentGainRect;
        ComboFireView _fire;
        BandTalkDirector _talk;
        DialogueArt _hudArt;

        void Awake()
        {
            if (Compact)
            {
                _hudArt = new DialogueArt();
                var show = FindFirstObjectByType<StageShowDirector>();
                _fire = new ComboFireView(comboValueText, _hudArt, show);
                _talk = gameObject.AddComponent<BandTalkDirector>();
                _talk.Bind(_hudArt, show);
                var value = comboValueText.rectTransform;
                TextAnchor align = comboValueText.alignment;
                _labelFollowsDigits = LabelRect != null && (align == TextAnchor.UpperLeft ||
                    align == TextAnchor.MiddleLeft || align == TextAnchor.LowerLeft);
                _valueLeft = value.anchoredPosition.x - value.pivot.x * value.rect.width;
                return;
            }
            var rect = transform as RectTransform;
            if (rect != null && rect.sizeDelta.y < 90f)
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, 90f);

            if (legacyComboText != null)
            {
                legacyComboText.resizeTextForBestFit = true;
                legacyComboText.resizeTextMinSize = 18;
                legacyComboText.resizeTextMaxSize = 36;
            }

            var outline = GetComponent<UnityEngine.UI.Outline>();
            if (outline == null) outline = gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.92f);
            outline.effectDistance = new Vector2(2f, -2f);
            outline.useGraphicAlpha = true;

            EnsureRecentGainText();
            SetRecentGainVisible(false);
        }

        void OnEnable()
        {
            GameLanguage.Changed += RefreshLanguage;
            if (_talk) _talk.enabled = true;
            EventBus.Subscribe<ComboChanged>(OnComboChanged);
            EventBus.Subscribe<FeverStateChanged>(OnFeverStateChanged);
            EventBus.Subscribe<CardResolved>(OnCardResolved);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);

            _currentCombo =
                ComboSystem.HasInstance ? ComboSystem.Instance.CurrentCombo : 0;
            _currentMultiplier =
                ComboSystem.HasInstance ? ComboSystem.Instance.CurrentMultiplier : 1f;
            _showingFever =
                FeverSystem.HasInstance && FeverSystem.Instance.IsActive;
            _showingResult = false;

            _fire?.Change(_currentMultiplier, false, false);
            RefreshLanguage();
        }

        void RefreshLanguage()
        {
            if (Compact) RefreshCompact();
            else if (_showingFever) RefreshFever();
            else RefreshCombo();
        }

        void OnDisable()
        {
            _fire?.Clear();
            GameLanguage.Changed -= RefreshLanguage;
            if (_talk) _talk.enabled = false;
            EventBus.Unsubscribe<ComboChanged>(OnComboChanged);
            EventBus.Unsubscribe<FeverStateChanged>(OnFeverStateChanged);
            EventBus.Unsubscribe<CardResolved>(OnCardResolved);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            if (numberFeedback != null) numberFeedback.Clear();
            CancelPresentation();
            if (_recentGainRoutine != null)
            {
                StopCoroutine(_recentGainRoutine);
                _recentGainRoutine = null;
            }
            if (_recentGainRect != null) _recentGainRect.localScale = Vector3.one;
            SetRecentGainVisible(false);
        }

        void LateUpdate() => _fire?.Tick(_showingFever);

        void OnDestroy()
        {
            _fire?.Dispose();
            _hudArt?.Dispose();
            if (_talk) Destroy(_talk);
        }

        void Update()
        {
            if (Compact)
            {
                if (FeverSecondKey() != _displayedFeverSecond) RefreshCompact();
                return;
            }
            if (_showingFever)
            {
                if (FeverSystem.HasInstance && FeverSystem.Instance.IsActive)
                {
                    RefreshFever();
                    return;
                }

                _showingFever = false;
                _showingResult = false;
                RefreshCombo();
            }

            if (!_showingResult || Time.unscaledTime < _restoreAt) return;
            _showingResult = false;
            RefreshCombo();
        }

        void OnComboChanged(ComboChanged e)
        {
            _currentCombo = e.CurrentCombo;
            _currentMultiplier = e.Multiplier;
            _fire?.Change(e.Multiplier, e.CurrentCombo > e.PreviousCombo, e.WasLost);
            if (Compact)
            {
                RefreshCompact();
                if (e.CurrentCombo > e.PreviousCombo && numberFeedback != null &&
                    GameManager.HasInstance && GameManager.Instance.IsPlaying)
                {
                    int gain = e.CurrentCombo - e.PreviousCombo;
                    // 무모한 템포처럼 한 번에 2 이상 오르면 다른 색으로 강조한다.
                    if (gain > 1) numberFeedback.Play(gain, multiComboGainColor);
                    else numberFeedback.Play(gain);
                }
                return;
            }
            if (_showingFever) return;

            ApplyComboEmphasis();

            // 카드 결과가 같은 프레임에 뒤이어 오면 그쪽이 이 예약을 취소한다.
            // ResetCombo처럼 CardResolved가 없는 변경만 기본 표시로 돌아온다.
            StartPresentation(RefreshComboAfterDelay());
        }

        void OnCardResolved(CardResolved e)
        {
            if (Compact) return;
            _currentCombo = e.ComboCount;
            _currentMultiplier = e.ComboMultiplier;

            if (_showingFever ||
                e.FeverBonusScore > 0 ||
                (FeverSystem.HasInstance && FeverSystem.Instance.IsActive))
            {
                CancelPresentation();
                _showingFever = true;
                _showingResult = false;
                RefreshFever();
                if (e.Role == CardRole.Utility)
                    ShowRecentGain(e.GainedScore == 0 ? "UTILITY" : $"UTILITY  {FormatSignedScore(e.GainedScore)}", mixedColor);
                else if (e.FeverBonusScore > 0)
                    ShowRecentGain($"FEVER BONUS  {FormatSignedScore(e.FeverBonusScore)}", feverColor);
                return;
            }

            StartPresentation(ShowResultAfterDelay(e));
        }

        IEnumerator RefreshComboAfterDelay()
        {
            if (cardPresentationDelay > 0f)
                yield return new WaitForSecondsRealtime(cardPresentationDelay);
            _presentationRoutine = null;
            if (!_showingFever && !_showingResult)
                RefreshCombo();
        }

        IEnumerator ShowResultAfterDelay(CardResolved result)
        {
            if (cardPresentationDelay > 0f)
                yield return new WaitForSecondsRealtime(cardPresentationDelay);
            _presentationRoutine = null;
            ShowResult(result);
        }

        void ShowResult(CardResolved result)
        {
            _showingResult = true;
            _restoreAt = Time.unscaledTime + resultMessageDuration;
            ApplyComboEmphasis();

            if (result.Role == CardRole.Utility)
            {
                RefreshCombo();
                ShowRecentGain(GameLanguage.Pick("UTILITY · COMBO 유지", "UTILITY · COMBO HELD"), mixedColor);
                return;
            }

            if (result.IsSpecialHit)
            {
                RefreshCombo();
                ShowRecentGain(
                    $"SPECIAL HIT!  +1 COMBO  ·  {FormatSignedScore(result.GainedScore)}",
                    specialColor);
                return;
            }

            // 최종 점수에는 Fever나 기타 배율이 섞일 수 있으므로, 콤보 시스템과
            // 동일하게 카드 자체의 RawScore를 기준으로 성공/유지/실패를 설명한다.
            if (result.RawScore > 0)
            {
                RefreshCombo();
                ShowRecentGain(
                    $"+1 COMBO  ·  {FormatSignedScore(result.GainedScore)}",
                    successColor);
            }
            else if (result.RawScore < 0)
            {
                RefreshCombo();
                ShowRecentGain(
                    $"COMBO BREAK  ·  {FormatSignedScore(result.GainedScore)}",
                    lostColor);
            }
            else
            {
                RefreshCombo();
                ShowRecentGain(
                    GameLanguage.Pick($"COMBO 유지  ·  {FormatSignedScore(result.GainedScore)}", $"COMBO HELD  ·  {FormatSignedScore(result.GainedScore)}"),
                    mixedColor);
            }
        }

        void OnFeverStateChanged(FeverStateChanged e)
        {
            CancelPresentation();
            _showingFever = e.IsActive;
            _showingResult = false;
            if (Compact) RefreshCompact();
            else if (_showingFever) RefreshFever();
            else RefreshCombo();
        }

        void RefreshFever()
        {
            float remaining = FeverSystem.HasInstance
                ? FeverSystem.Instance.Remaining
                : 0f;
            int scorePerAudience = FeverSystem.HasInstance ? FeverSystem.Instance.CalculateCardBonus(1) : 0;

            SetColor(feverColor);
            string time = FeverSystem.HasInstance && FeverSystem.Instance.IsHeld ? "" : $"  {remaining:0.0}s";
            SetText(
                $"FEVER TIME!{time}  ·  COMBO {_currentCombo:00}\n" +
                GameLanguage.Pick($"다음 공연 카드 · 관객당 +{scorePerAudience}", $"Next music card · +{scorePerAudience} per fan"));
        }

        void RefreshCompact()
        {
            int shownCombo = Mathf.Max(0, _currentCombo);
            comboValueText.text = shownCombo.ToString();
            PlaceComboLabel(shownCombo);
            SetText("COMBO");
            SetColor(normalColor);
            comboValueText.color = normalColor;
            int interval = FeverSystem.HasInstance && FeverSystem.Instance.Config != null
                ? Mathf.Max(1, FeverSystem.Instance.Config.FeverComboInterval) : 5;
            bool active = FeverSystem.HasInstance && FeverSystem.Instance.IsActive;
            _displayedFeverSecond = FeverSecondKey();
            // 튜토리얼이 피버를 잡아 둔 동안에는 멈춘 초를 보여 주지 않는다.
            bool held = _displayedFeverSecond == HeldFeverKey;
            if (feverValueText != null)
            {
                feverProgressText.text = active ? "FEVER!" : GameLanguage.Pick("FEVER까지", "TO FEVER");
                feverValueText.text = active
                    ? held ? string.Empty : $"{_displayedFeverSecond}s"
                    : $"{Mathf.Max(0, _currentCombo) % interval}/{interval}";
                feverValueText.color = normalColor;
                return;
            }
            string yellow = ColorUtility.ToHtmlStringRGB(normalColor);
            feverProgressText.text = active
                ? held ? "FEVER!" : $"FEVER! <color=#{yellow}>{_displayedFeverSecond}s</color>"
                : GameLanguage.Pick("FEVER까지", "TO FEVER") + $" <color=#{yellow}>{Mathf.Max(0, _currentCombo) % interval}/{interval}</color>";
        }

        RectTransform LabelRect => comboText != null ? comboText.rectTransform
            : legacyComboText != null ? legacyComboText.rectTransform : null;

        // 숫자 시작점은 고정하고, COMBO 는 자릿수가 바뀔 때만 '0' 한 칸 폭씩 옮긴다.
        // 실제 숫자 대신 '0' 폭을 써서 11 과 18 처럼 자릿수가 같으면 흔들리지 않는다.
        void PlaceComboLabel(int combo)
        {
            if (!_labelFollowsDigits) return;
            int digits = 1;
            for (int v = combo; v >= 10; v /= 10) digits++;
            if (digits == _labelDigits) return;
            _labelDigits = digits;

            var settings = comboValueText.GetGenerationSettings(Vector2.zero);
            float run = comboValueText.cachedTextGeneratorForLayout
                .GetPreferredWidth(new string('0', digits), settings) /
                Mathf.Max(0.01f, comboValueText.pixelsPerUnit);
            RectTransform label = LabelRect;
            Vector2 position = label.anchoredPosition;
            position.x = _valueLeft + run + comboLabelGap + label.pivot.x * label.rect.width;
            label.anchoredPosition = position;
        }

        const int HeldFeverKey = -2;

        // 표시가 바뀌어야 하는 값: 남은 초, 잡아 둔 피버(-2), 피버 아님(-1).
        static int FeverSecondKey()
        {
            if (!FeverSystem.HasInstance || !FeverSystem.Instance.IsActive) return -1;
            return FeverSystem.Instance.IsHeld ? HeldFeverKey : Mathf.CeilToInt(FeverSystem.Instance.Remaining);
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (!Compact || (e.Current != GameState.Ready && e.Current != GameState.GameOver)) return;
            _fire?.Clear();
            if (numberFeedback != null) numberFeedback.Clear();
            _currentCombo = ComboSystem.HasInstance ? ComboSystem.Instance.CurrentCombo : 0;
            RefreshCompact();
        }

        void RefreshCombo()
        {
            int interval =
                FeverSystem.HasInstance && FeverSystem.Instance.Config != null
                    ? FeverSystem.Instance.Config.FeverComboInterval
                    : 5;
            int remainder = Mathf.Max(0, _currentCombo) % Mathf.Max(1, interval);
            int untilFever = Mathf.Max(1, interval - remainder);

            SetColor(normalColor);
            SetText(
                GameLanguage.Pick($"CONTEXT COMBO  ·  FEVER까지 {untilFever}\n", $"CONTEXT COMBO  ·  {untilFever} TO FEVER\n") +
                BuildComboLine(_currentCombo, _currentMultiplier));
            ApplyComboEmphasis();
        }

        static string BuildComboLine(int combo, float multiplier)
        {
            return multiplier > 1f
                ? $"{Mathf.Max(0, combo):00} COMBO · x{multiplier:0.00}"
                : $"{Mathf.Max(0, combo):00} COMBO";
        }

        static string FormatSignedScore(int score)
        {
            if (score > 0) return $"+{score:N0} SCORE";
            return $"{score:N0} SCORE";
        }

        void ApplyComboEmphasis()
        {
            int size = _currentCombo >= 6 ? 36 :
                       _currentCombo >= 4 ? 34 :
                       _currentCombo >= 2 ? 32 : 28;

            if (comboText != null)
            {
                comboText.enableAutoSizing = true;
                comboText.fontSizeMin = 22f;
                comboText.fontSizeMax = size;
            }

            if (legacyComboText != null)
            {
                legacyComboText.fontSize = size;
                legacyComboText.resizeTextForBestFit = true;
                legacyComboText.resizeTextMinSize = 20;
                legacyComboText.resizeTextMaxSize = size;
            }
        }

        void EnsureRecentGainText()
        {
            if (recentGainText != null)
            {
                _recentGainRect = recentGainText.rectTransform;
                return;
            }

            if (legacyRecentGainText != null)
            {
                _recentGainRect = legacyRecentGainText.rectTransform;
                return;
            }

            var canvasObject = new GameObject(
                "ComboResultOverlay",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 125;

            var scaler = canvasObject.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var go = new GameObject(
                "RecentComboGainText",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            go.transform.SetParent(canvasObject.transform, false);

            _recentGainRect = (RectTransform)go.transform;
            _recentGainRect.anchorMin = new Vector2(0.5f, 1f);
            _recentGainRect.anchorMax = new Vector2(0.5f, 1f);
            _recentGainRect.pivot = new Vector2(0.5f, 1f);
            _recentGainRect.anchoredPosition = new Vector2(0f, -96f);
            _recentGainRect.sizeDelta = new Vector2(760f, 74f);

            if (comboText != null)
            {
                recentGainText = go.AddComponent<TextMeshProUGUI>();
                recentGainText.font = comboText.font;
                recentGainText.fontSharedMaterial = comboText.fontSharedMaterial;
                recentGainText.alignment = TextAlignmentOptions.Top;
                recentGainText.enableAutoSizing = true;
                recentGainText.fontSizeMin = 28f;
                recentGainText.fontSizeMax = 40f;
                recentGainText.raycastTarget = false;
            }
            else
            {
                legacyRecentGainText = go.AddComponent<LegacyText>();
                if (legacyComboText != null)
                {
                    legacyRecentGainText.font = legacyComboText.font;
                    legacyRecentGainText.fontStyle = FontStyle.Bold;
                }
                legacyRecentGainText.alignment = TextAnchor.UpperCenter;
                legacyRecentGainText.resizeTextForBestFit = true;
                legacyRecentGainText.resizeTextMinSize = 28;
                legacyRecentGainText.resizeTextMaxSize = 40;
                legacyRecentGainText.horizontalOverflow = HorizontalWrapMode.Wrap;
                legacyRecentGainText.verticalOverflow = VerticalWrapMode.Overflow;
                legacyRecentGainText.raycastTarget = false;
            }

            var outline = go.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);
            outline.useGraphicAlpha = true;
        }

        void ShowRecentGain(string message, Color color)
        {
            if (_recentGainRect == null) EnsureRecentGainText();
            if (_recentGainRect == null) return;

            if (_recentGainRoutine != null) StopCoroutine(_recentGainRoutine);
            _recentGainRoutine = StartCoroutine(AnimateRecentGain(message, color));
        }

        IEnumerator AnimateRecentGain(string message, Color color)
        {
            SetRecentGainText(message);
            SetRecentGainColor(color);
            SetRecentGainVisible(true);

            float elapsed = 0f;
            while (elapsed < punchInDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, punchInDuration));
                _recentGainRect.localScale = Vector3.one * Mathf.Lerp(0.75f, punchScale, t);
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < settleDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, settleDuration));
                _recentGainRect.localScale = Vector3.one * Mathf.Lerp(punchScale, 1f, t);
                yield return null;
            }

            float hold = Mathf.Max(0f, recentGainDuration - punchInDuration - settleDuration - 0.2f);
            if (hold > 0f) yield return new WaitForSecondsRealtime(hold);

            elapsed = 0f;
            const float fadeDuration = 0.2f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                Color faded = color;
                faded.a = 1f - Mathf.Clamp01(elapsed / fadeDuration);
                SetRecentGainColor(faded);
                yield return null;
            }

            _recentGainRect.localScale = Vector3.one;
            SetRecentGainVisible(false);
            _recentGainRoutine = null;
        }

        void SetRecentGainText(string value)
        {
            if (recentGainText != null) recentGainText.text = value;
            if (legacyRecentGainText != null) legacyRecentGainText.text = value;
        }

        void SetRecentGainColor(Color value)
        {
            if (recentGainText != null) recentGainText.color = value;
            if (legacyRecentGainText != null) legacyRecentGainText.color = value;
        }

        void SetRecentGainVisible(bool visible)
        {
            if (recentGainText != null) recentGainText.gameObject.SetActive(visible);
            if (legacyRecentGainText != null) legacyRecentGainText.gameObject.SetActive(visible);
        }

        void StartPresentation(IEnumerator routine)
        {
            CancelPresentation();
            _presentationRoutine = StartCoroutine(routine);
        }

        void CancelPresentation()
        {
            if (_presentationRoutine == null) return;
            StopCoroutine(_presentationRoutine);
            _presentationRoutine = null;
        }

        void SetText(string value)
        {
            if (comboText != null) comboText.text = value;
            if (legacyComboText != null) legacyComboText.text = value;
        }

        void SetColor(Color value)
        {
            if (comboText != null) comboText.color = value;
            if (legacyComboText != null) legacyComboText.color = value;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            resultMessageDuration = Mathf.Max(0.1f, resultMessageDuration);
            cardPresentationDelay = Mathf.Max(0f, cardPresentationDelay);
            recentGainDuration = Mathf.Max(0.1f, recentGainDuration);
            punchInDuration = Mathf.Max(0.01f, punchInDuration);
            settleDuration = Mathf.Max(0.01f, settleDuration);
            punchScale = Mathf.Max(1f, punchScale);
        }
#endif
    }
}
