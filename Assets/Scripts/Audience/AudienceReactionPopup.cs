using System.Globalization;
using TMPro;
using UnityEngine;

namespace ContextStage
{
    public enum AudienceReactionDisplayMode
    {
        ReactionScore,
        EngagementDelta
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMeshPro))]
    public sealed class AudienceReactionPopup : MonoBehaviour
    {
        [Header("Text")]
        [SerializeField] TextMeshPro valueText;
        [SerializeField] AudienceReactionDisplayMode displayMode =
            AudienceReactionDisplayMode.ReactionScore;
        [SerializeField] bool showZero;
        [SerializeField, Min(1)] int strongReactionThreshold = 15;
        [SerializeField] int strongNegativeThreshold = -10;
        [SerializeField] Color positiveColor = new Color(1f, 0.92f, 0.28f, 1f);
        [SerializeField] Color strongColor = new Color(0.35f, 1f, 0.5f, 1f);
        [SerializeField] Color negativeColor = new Color(1f, 0.55f, 0.2f, 1f);
        [SerializeField] Color strongNegativeColor = new Color(1f, 0.2f, 0.18f, 1f);
        [SerializeField] Color departedColor = new Color(0.8f, 0.82f, 0.88f, 1f);
        [SerializeField] Color zeroColor = new Color(0.7f, 0.7f, 0.7f, 1f);

        [Header("Motion")]
        [SerializeField, Min(0.05f)] float duration = 0.75f;
        [SerializeField, Min(0f)] float riseDistance = 0.55f;
        [SerializeField, Min(0.01f)] float startScale = 0.65f;
        [SerializeField, Min(0.01f)] float peakScale = 1.2f;
        [SerializeField, Min(0.01f)] float strongPeakScale = 1.55f;
        [SerializeField, Range(0f, 1f)] float fadeStart = 0.55f;

        [Header("Tiers (grid-distance cards)")]
        [SerializeField] string bestLabel = "LOVE IT!";
        [SerializeField] string worstLabel = "BOO!";
        [SerializeField, Min(0.01f)] float worstPeakScale = 1.55f;
        [SerializeField, Min(1f), Tooltip("The worst popup stays this much longer, measured in real time")]
        float worstDurationMultiplier = 1.6f;
        [SerializeField, Range(0f, 1f), Tooltip("A blocked/neutral 0 is shown dimmed instead of hidden")]
        float zeroAlpha = 0.5f;

        [Header("Wanted mood icon (mood mismatch)")]
        [SerializeField] Sprite calmMoodIcon;
        [SerializeField] Sprite excitedMoodIcon;
        [SerializeField, Min(0.05f)] float moodIconWorldHeight = 0.34f;
        [SerializeField, Min(0f)] float moodIconGap = 0.08f;

        [Header("Fever")]
        [SerializeField] Color feverColor = new Color(1f, 0.82f, 0.12f, 1f);
        [SerializeField, Min(1)] int feverPoolCapacity = 5;
        [SerializeField] FloatingWorldTextStyle feverStyle =
            new FloatingWorldTextStyle
            {
                duration = 1.35f,
                riseDistance = 0.9f,
                startScale = 0.85f,
                peakScale = 1.55f,
                fadeStart = 0.68f,
                fontSize = 5.5f,
                fontStyle = FontStyles.Bold,
            };

        Vector3 _baseLocalPosition;
        Vector3 _laneOffset;
        public Vector3 RestWorldPosition => transform.parent.TransformPoint(_baseLocalPosition);
        public void SetLaneWorldPosition(Vector3 position) =>
            _laneOffset = transform.parent.InverseTransformPoint(position) - _baseLocalPosition;
        Vector3 _baseLocalScale;
        float _elapsed;
        int _flightScore;
        string _flightCaption;
        bool _initialized;
        bool _showing;
        float _activePeakScale = 1.2f;
        float _activeDuration = 0.75f;
        float _baseAlpha = 1f;
        bool _realtime;
        SpriteRenderer _moodIcon;
        AudienceReactionTier _lastTier = AudienceReactionTier.None;
        int _lastReactionValue;
        float _lastEngagementDelta;
        FloatingWorldTextPool _feverPool;

        public TextMeshPro ValueText => valueText;
        public AudienceReactionDisplayMode DisplayMode => displayMode;
        public bool IsConfigured => valueText != null;
        public bool IsShowing => _showing;
        public int StrongReactionThreshold => strongReactionThreshold;
        public int StrongNegativeThreshold => strongNegativeThreshold;
        public int LastReactionValue => _lastReactionValue;
        public float LastEngagementDelta => _lastEngagementDelta;
        public AudienceReactionTier LastTier => _lastTier;
        public bool IsMoodIconShowing => _moodIcon != null && _moodIcon.enabled;
        public string DisplayedText =>
            valueText != null ? valueText.text : string.Empty;

        void Awake()
        {
            CaptureBaseTransform();
            if (!IsConfigured)
            {
                Debug.LogError(
                    "[AudienceReactionPopup] TextMeshPro reference is required.",
                    this);
                enabled = false;
                return;
            }

            valueText.renderer.sortingLayerName = "Effects";
            _feverPool = new FloatingWorldTextPool(
                transform,
                valueText.font,
                valueText.renderer.sortingLayerName,
                feverStyle,
                feverPoolCapacity,
                "FeverScore");
            ResetVisual();
        }

        void Update()
        {
            if (!_showing) return;

            _elapsed += _realtime ? Time.unscaledDeltaTime : Time.deltaTime;
            float progress = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, _activeDuration));
            float easedRise = 1f - (1f - progress) * (1f - progress);
            transform.localPosition =
                _baseLocalPosition + _laneOffset + Vector3.up * (riseDistance * easedRise);

            float scale = progress < 0.25f
                ? Mathf.Lerp(startScale, _activePeakScale, progress / 0.25f)
                : Mathf.Lerp(_activePeakScale, 1f, (progress - 0.25f) / 0.75f);
            transform.localScale = _baseLocalScale * scale;

            float alpha = progress <= fadeStart
                ? 1f
                : 1f - Mathf.InverseLerp(fadeStart, 1f, progress);
            Color color = valueText.color;
            color.a = alpha * _baseAlpha;
            valueText.color = color;
            if (_flightScore > 0 && _elapsed >= .22f)
            {
                if (ScoreUI.FlyAudienceScore(transform.position, _flightScore, color, 0f))
                {
                    valueText.text = _flightCaption ?? string.Empty;
                    valueText.enabled = !string.IsNullOrEmpty(_flightCaption);
                }
                _flightScore = 0;
            }
            if (_moodIcon != null && _moodIcon.enabled)
            {
                Color iconColor = _moodIcon.color;
                iconColor.a = alpha;
                _moodIcon.color = iconColor;
            }

            if (progress >= 1f) ResetVisual();
        }

        public void Show(
            int reactionValue,
            float engagementDelta,
            int sortingOrder)
        {
            if (!enabled || !IsConfigured) return;
            if (!_initialized) CaptureBaseTransform();

            _lastReactionValue = reactionValue;
            _lastEngagementDelta = engagementDelta;
            float displayedValue =
                displayMode == AudienceReactionDisplayMode.ReactionScore
                    ? reactionValue
                    : engagementDelta;
            if (!showZero && Mathf.Approximately(displayedValue, 0f))
            {
                ResetVisual();
                return;
            }

            _lastTier = AudienceReactionTier.None;
            ShowText(
                FormatValue(reactionValue, engagementDelta),
                ResolveColor(reactionValue),
                sortingOrder,
                IsStrongPositive(reactionValue)
                    ? strongPeakScale
                    : peakScale);
        }

        /// <summary>
        /// Grid-distance result: style follows the rule tier, not the score.
        /// wantedMood is the audience's mood before the card; its icon is shown only on a mood mismatch.
        /// </summary>
        public void Show(
            int reactionValue,
            float engagementDelta,
            int sortingOrder,
            AudienceReactionTier tier,
            bool moodMatched,
            AudienceEngagementStage wantedMood)
        {
            if (tier == AudienceReactionTier.None ||
                displayMode != AudienceReactionDisplayMode.ReactionScore)
            {
                Show(reactionValue, engagementDelta, sortingOrder);
                return;
            }

            if (!enabled || !IsConfigured) return;
            if (!_initialized) CaptureBaseTransform();

            _lastReactionValue = reactionValue;
            _lastEngagementDelta = engagementDelta;
            _lastTier = tier;
            string score = FormatSigned(
                reactionValue.ToString(CultureInfo.InvariantCulture), reactionValue);

            if (reactionValue == 0)
            {
                ShowText(score, zeroColor, sortingOrder, peakScale, baseAlpha: zeroAlpha);
            }
            else if (tier == AudienceReactionTier.Best && reactionValue > 0)
            {
                ShowText(bestLabel + "\n" + score, strongColor, sortingOrder, strongPeakScale);
            }
            else if (tier == AudienceReactionTier.Worst && reactionValue < 0)
            {
                ShowText(worstLabel + "\n" + score, strongNegativeColor, sortingOrder,
                    worstPeakScale, duration * worstDurationMultiplier, realtime: true);
            }
            else
            {
                ShowText(score, reactionValue > 0 ? positiveColor : negativeColor,
                    sortingOrder, peakScale);
            }

            if (!moodMatched) ShowMoodIcon(wantedMood, sortingOrder);
        }

        /// <summary>Caption line shown above the number for this result, or null.</summary>
        public string CaptionFor(AudienceReactionTier tier, int reactionValue)
        {
            if (tier == AudienceReactionTier.None)
                return displayMode == AudienceReactionDisplayMode.ReactionScore &&
                       IsStrongPositive(reactionValue) ? bestLabel : null;
            if (tier == AudienceReactionTier.Best && reactionValue > 0) return bestLabel;
            if (tier == AudienceReactionTier.Worst && reactionValue < 0) return worstLabel;
            return null;
        }

        void ShowMoodIcon(AudienceEngagementStage wantedMood, int sortingOrder)
        {
            Sprite sprite =
                wantedMood == AudienceEngagementStage.Calm ? calmMoodIcon :
                wantedMood == AudienceEngagementStage.Excited ? excitedMoodIcon : null;
            if (sprite == null) return;

            if (_moodIcon == null)
            {
                var go = new GameObject("Wanted Mood Icon", typeof(SpriteRenderer));
                go.transform.SetParent(transform, false);
                _moodIcon = go.GetComponent<SpriteRenderer>();
                Material unlit = UnlitIconMaterial;
                if (unlit != null) _moodIcon.sharedMaterial = unlit;
            }

            _moodIcon.sprite = sprite;
            _moodIcon.sortingLayerID = valueText.renderer.sortingLayerID;
            _moodIcon.sortingOrder = sortingOrder;
            _moodIcon.color = Color.white;

            // Size in world units regardless of the popup's own scale, then sit right of the text.
            valueText.ForceMeshUpdate();
            Bounds text = valueText.textBounds;
            float parentScale = transform.parent != null ? Mathf.Abs(transform.parent.lossyScale.y) : 1f;
            float worldPerLocal = Mathf.Max(0.0001f, parentScale * Mathf.Abs(_baseLocalScale.y));
            float height = sprite.bounds.size.y;
            float scale = height > 0f ? moodIconWorldHeight / height / worldPerLocal : 1f;
            Transform t = _moodIcon.transform;
            t.localScale = new Vector3(scale, scale, 1f);
            float halfWidth = sprite.bounds.extents.x * scale;
            float right = text.size.x > 0f ? text.max.x : 0f;
            t.localPosition = new Vector3(
                right + moodIconGap / worldPerLocal + halfWidth,
                text.size.y > 0f ? text.center.y : 0f,
                0f);
            _moodIcon.enabled = true;
        }

        static Material _unlitIconMaterial;

        /// <summary>
        /// Icons on the Effects layer get no 2D light, so the default lit sprite material draws them black.
        /// Shared by reaction icons (wanted mood, card hover preview).
        /// </summary>
        internal static Material UnlitIconMaterial
        {
            get
            {
                if (_unlitIconMaterial != null) return _unlitIconMaterial;
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) return null;
                _unlitIconMaterial = new Material(shader)
                {
                    name = "AudienceReactionIconUnlit",
                    hideFlags = HideFlags.HideAndDontSave
                };
                return _unlitIconMaterial;
            }
        }

        void HideMoodIcon()
        {
            if (_moodIcon != null) _moodIcon.enabled = false;
        }

        public void ShowDeparture(int sortingOrder)
        {
            if (!enabled || !IsConfigured) return;
            if (!_initialized) CaptureBaseTransform();

            _feverPool?.StopAll();
            ShowText(
                "LEFT THE SHOW",
                departedColor,
                sortingOrder,
                peakScale);
        }

        public void ShowFever(int score, int sortingOrder)
        {
            if (!enabled || !IsConfigured || score <= 0) return;
            if (!_initialized) CaptureBaseTransform();

            _lastReactionValue = score;
            _lastEngagementDelta = 0f;
            HideNormalVisual();
            if (ScoreUI.FlyAudienceScore(transform.parent.TransformPoint(_baseLocalPosition + _laneOffset),
                score, feverColor, .18f)) return;
            // The pool is parented to this popup; an offset here would also move older Fever labels.
            _feverPool?.Play(
                "+" + score.ToString(CultureInfo.InvariantCulture),
                feverColor,
                transform.InverseTransformPoint(transform.parent.TransformPoint(_baseLocalPosition + _laneOffset)),
                sortingOrder);
        }

        public void SetSortingOrder(int sortingOrder)
        {
            if (valueText != null) valueText.renderer.sortingOrder = sortingOrder;
        }

        public bool IsStrongPositive(int reactionValue)
            => reactionValue >= strongReactionThreshold;

        public bool IsStrongNegative(int reactionValue)
            => reactionValue <= strongNegativeThreshold;

        public void ResetVisual()
        {
            if (!_initialized) CaptureBaseTransform();
            _laneOffset = Vector3.zero;
            HideNormalVisual();
            _feverPool?.StopAll();
        }

        void HideNormalVisual()
        {
            _flightScore = 0;
            _elapsed = 0f;
            _showing = false;
            HideMoodIcon();
            transform.localPosition = _baseLocalPosition;
            transform.localScale = _baseLocalScale;
            if (valueText == null) return;

            valueText.text = string.Empty;
            valueText.enabled = false;
        }

        string FormatValue(int reactionValue, float engagementDelta)
        {
            if (displayMode == AudienceReactionDisplayMode.ReactionScore)
            {
                string score =
                    reactionValue.ToString(CultureInfo.InvariantCulture);
                if (IsStrongPositive(reactionValue))
                    return bestLabel + "\n" + FormatSigned(score, reactionValue);
                return FormatSigned(score, reactionValue);
            }

            string delta =
                engagementDelta.ToString("0.#", CultureInfo.InvariantCulture);
            return FormatSigned(delta, engagementDelta);
        }

        static string FormatSigned(string value, float numericValue) =>
            numericValue > 0f ? "+" + value : value;

        Color ResolveColor(int reactionValue)
        {
            if (reactionValue <= strongNegativeThreshold) return strongNegativeColor;
            if (reactionValue < 0) return negativeColor;
            if (reactionValue == 0) return zeroColor;
            return reactionValue >= strongReactionThreshold
                ? strongColor
                : positiveColor;
        }

        void ShowText(
            string text,
            Color color,
            int sortingOrder,
            float activePeakScale,
            float activeDuration = -1f,
            bool realtime = false,
            float baseAlpha = 1f)
        {
            HideMoodIcon();
            _activeDuration = Mathf.Max(0.05f, activeDuration > 0f ? activeDuration : duration);
            _realtime = realtime;
            _baseAlpha = Mathf.Clamp01(baseAlpha);
            color.a *= _baseAlpha;
            valueText.text = text;
            bool fly = displayMode == AudienceReactionDisplayMode.ReactionScore &&
                _lastReactionValue > 0 && text.IndexOf('+') >= 0;
            _flightScore = fly ? _lastReactionValue : 0;
            int line = fly ? text.IndexOf('\n') : -1;
            _flightCaption = line > 0 ? text.Substring(0, line) : null;
            valueText.color = color;
            valueText.renderer.sortingOrder = sortingOrder;
            valueText.enabled = true;

            _elapsed = 0f;
            _showing = true;
            _activePeakScale = Mathf.Max(0.01f, activePeakScale);
            transform.localPosition = _baseLocalPosition + _laneOffset;
            transform.localScale = _baseLocalScale * startScale;
        }

        void CaptureBaseTransform()
        {
            if (_initialized) return;
            _baseLocalPosition = transform.localPosition;
            _baseLocalScale = transform.localScale;
            _initialized = true;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            strongReactionThreshold = Mathf.Max(1, strongReactionThreshold);
            strongNegativeThreshold = Mathf.Min(-1, strongNegativeThreshold);
            duration = Mathf.Max(0.05f, duration);
            riseDistance = Mathf.Max(0f, riseDistance);
            startScale = Mathf.Max(0.01f, startScale);
            peakScale = Mathf.Max(0.01f, peakScale);
            strongPeakScale = Mathf.Max(peakScale, strongPeakScale);
            worstPeakScale = Mathf.Max(0.01f, worstPeakScale);
            worstDurationMultiplier = Mathf.Max(1f, worstDurationMultiplier);
            feverPoolCapacity = Mathf.Max(1, feverPoolCapacity);
        }
#endif
    }
}
