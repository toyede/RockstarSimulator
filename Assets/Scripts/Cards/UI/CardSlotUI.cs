using System.Collections.Generic;
using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>카드 프리팹의 외형을 CardDefinition 데이터로 갱신한다.</summary>
    [DisallowMultipleComponent]
    public sealed class CardSlotUI : MonoBehaviour
    {
        [SerializeField] Image background;
        [SerializeField] Image artwork;
        [SerializeField] Text titleText;
        [SerializeField] Text descriptionText;
        [SerializeField] Text roleText;
        [SerializeField] Sprite upgradeFrameSprite;

        public Sprite UpgradeFrameSprite => upgradeFrameSprite;

        [Header("Fever Visual")]
        [SerializeField] Color feverBackgroundColor =
            new Color32(0xF9, 0xC2, 0x2B, 0xFF);
        [SerializeField] Color feverArtworkTint =
            new Color32(0xFF, 0xE7, 0x8A, 0xFF);
        [SerializeField] Color feverTextColor =
            new Color32(0x2E, 0x22, 0x2F, 0xFF);

        // 개혁안 B1: 카드가 노리는 기분(잔잔·달아오름). 관객 자세와 같은 그림 언어. 임시 에셋(ART-01).
        [Header("Target Mood Icon (B1)")]
        [SerializeField] Sprite calmMoodIcon;
        [SerializeField] Sprite excitedMoodIcon;
        [SerializeField, Tooltip("카드 오른쪽 위 모서리 기준 위치(px)")]
        Vector2 moodIconOffset = new Vector2(-22f, -22f);
        [SerializeField, Min(1f)] float moodIconSize = 32f;
        Image _moodIcon;

        // 개혁안 B6: 스페셜 관객 저격 카드(CardRole.Special) 표시. 좌상단 조준경 배지, 우하단 노리는 관객 아이콘.
        // 관객 아이콘 아트는 아직 없다. 비어 있으면 그 자리를 그리지 않는다.
        [Header("Sniping Card (B6)")]
        [SerializeField] Sprite sniperBadge;
        [SerializeField, Tooltip("카드 왼쪽 위 모서리 기준 위치(px). 카드 그림 1px = 2px")]
        Vector2 sniperBadgeOffset = new Vector2(35f, -35f);
        [SerializeField, Min(1f)] float sniperBadgeSize = 54f;
        [SerializeField] Sprite chillTargetIcon;
        [SerializeField] Sprite singalongTargetIcon;
        [SerializeField] Sprite moshTargetIcon;
        [SerializeField, Tooltip("카드 오른쪽 아래 모서리 기준 위치(px)")]
        Vector2 targetIconOffset = new Vector2(-28f, 28f);
        [SerializeField, Min(1f)] float targetIconSize = 40f;
        Image _sniperBadge;
        Image _targetIcon;
        Image _sniperGlint;

        [SerializeField, Min(0.3f), Tooltip("특별 관객이 이 카드 종류를 요청하는 동안의 반짝임 간격(초)")]
        float sniperGlintRequestedInterval = 1.1f;

        CardDefinition _boundCard;
        bool _feverVisual;
        bool _capturedBaseTextColors;
        Color _titleBaseColor = Color.white;
        Color _descriptionBaseColor = Color.white;
        Color _roleBaseColor = Color.white;
        SpecialCardIdleVFX _specialIdleVfx;
        bool _canShowSpecialIdleVfx;
        bool _specialIdleActive;
        CardUpgradeFrame _upgradeFrame;
        CardUpgradeVFX _grantedCardVfx;
        CardArrivalFeedback _arrivalFeedback;
        CardSealVisual _sealVisual;
        int _handIndex = -1;
        bool _thoughtMuted;
        Material _thoughtGray;
        readonly List<Graphic> _thoughtGraphics = new(8);

        internal bool ApplyThoughtPreference(CrowdPreference? preference)
        {
            bool matches = preference.HasValue && _boundCard != null &&
                _boundCard.Role != CardRole.Utility && _boundCard.TargetPreference == preference.Value;
            SetThoughtMuted(preference.HasValue && !matches);
            return matches;
        }

        void SetThoughtMuted(bool muted)
        {
            if (_thoughtMuted == muted) return;
            _thoughtMuted = muted;
            if (!muted)
            {
                foreach (var graphic in _thoughtGraphics)
                    if (graphic != null && graphic.material == _thoughtGray) graphic.material = null;
                _thoughtGraphics.Clear();
                return;
            }
            if (_thoughtGray == null) _thoughtGray = ThoughtGrayMaterial.Get();
            if (_thoughtGray == null) return;
            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            {
                // Preserve materials owned by card dissolve and other bespoke effects.
                if (graphic.material != graphic.defaultMaterial || graphic is not (Image or Text)) continue;
                graphic.material = _thoughtGray;
                _thoughtGraphics.Add(graphic);
            }
        }

        static class ThoughtGrayMaterial
        {
            static Material _shared;
            internal static Material Get()
            {
                if (_shared != null) return _shared;
                var shader = Resources.Load<Shader>("Effects/CardThoughtGrayscale");
                if (shader != null && shader.isSupported)
                    _shared = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                return _shared;
            }
        }

        void OnEnable()
        {
            KillSwitchPattern.SealPresentationChanged += RefreshSeal;
            CardInput.UseBlocked += OnUseBlocked;
            // 앙코르 사용 가능 여부는 콤보·피버에 따라 바뀌므로 X 표시를 함께 갱신한다.
            EventBus.Subscribe<ComboChanged>(OnComboChanged);
            EventBus.Subscribe<FeverStateChanged>(OnFeverStateChanged);
            EventBus.Subscribe<StageRuntimeApplied>(OnStageApplied);
            EventBus.Subscribe<CardMissLockChanged>(OnMissLockChanged);
        }
        void OnStageApplied(StageRuntimeApplied _) => RefreshSniperMarks(_boundCard);
        void OnComboChanged(ComboChanged _) => RefreshSeal();
        void OnFeverStateChanged(FeverStateChanged _) => RefreshSeal();
        void OnMissLockChanged(CardMissLockChanged _) => RefreshSeal();
        static bool MissLocked => CardSystem.HasInstance && CardSystem.Instance.IsMissLocked;
        void RefreshSeal()
        {
            // KILL SWITCH 봉인, 앙코르 조건 미달, 미스 직후 잠금을 같은 X 표시로 보여준다.
            bool sealedCard = _boundCard != null && (CardUseRestriction.IsBlocked(_boundCard) || MissLocked);
            if (_sealVisual == null && sealedCard && artwork != null)
                _sealVisual = artwork.gameObject.AddComponent<CardSealVisual>();
            if (_sealVisual != null) _sealVisual.SetSealed(sealedCard, artwork, KillSwitchPattern.IsCardSealed(_boundCard));
        }
        void OnUseBlocked(int index)
        {
            if (index == _handIndex && CardUseRestriction.IsBlocked(_boundCard) && _sealVisual != null)
            {
                _blockedUntil = Time.unscaledTime + .7f;
                _sealVisual.Pulse();
            }
        }

        public bool IsBreathingArrival => _arrivalFeedback != null && _arrivalFeedback.IsBreathing;

        public CardArrivalFeedback PlayBreathingArrival()
        {
            if (_arrivalFeedback == null) _arrivalFeedback = gameObject.AddComponent<CardArrivalFeedback>();
            _arrivalFeedback.PlayBreathing(artwork);
            return _arrivalFeedback;
        }

        void Awake()
        {
            var rectTransform = transform as RectTransform;
            if (rectTransform != null) rectTransform.sizeDelta = new Vector2(160f, 240f);

            var layout = GetComponent<LayoutElement>();
            if (layout != null)
            {
                layout.preferredWidth = 160f;
                layout.preferredHeight = 240f;
            }

            ConfigureText(titleText, 18, 26);
            ConfigureText(descriptionText, 13, 18);
            ConfigureText(roleText, 12, 16);
            CaptureBaseTextColors();
            EnsureSpecialIdleVfx();
        }

        public void Configure(
            Image backgroundImage,
            Image artworkImage,
            Text titleLabel,
            Text descriptionLabel,
            Text roleLabel)
        {
            background = backgroundImage;
            artwork = artworkImage;
            titleText = titleLabel;
            descriptionText = descriptionLabel;
            roleText = roleLabel;
            // Configure can run after Awake for runtime-created slots. Capture
            // the real prefab colours instead of retaining the white fallbacks.
            _capturedBaseTextColors = false;
            CaptureBaseTextColors();
        }

        public void Bind(CardDefinition card, int handIndex = 0)
        {
            SetThoughtMuted(false);
            if (_arrivalFeedback != null) _arrivalFeedback.Clear();
            if (card == null)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            _boundCard = card;
            _handIndex = handIndex;
            CardUpgradeModifiers upgrade = AugmentRuntime.Current.ResolveCardUpgrade(card.Id);
            CardRuntimePresentation presentation = CardRuntimePresentation.Resolve(card, upgrade);
            if (artwork != null)
            {
                artwork.sprite = presentation.Artwork;
                artwork.enabled = presentation.Artwork != null;
                artwork.preserveAspect = true;
            }
            // 배경도 카드 그림 모양을 쓰게 해, 그림의 둥근 투명 모서리로 사각형 배경이 비치지 않게 한다.
            // 그림이 없으면 기존처럼 사각형 배경을 그린다.
            if (background != null)
            {
                background.sprite = presentation.Artwork;
                background.preserveAspect = presentation.Artwork != null;
            }
            ApplyLanguage(presentation);
            bool usesUpgradeFrame = card.Role == CardRole.Utility &&
                (card.UtilityEffect == UtilityCardEffect.Draw || card.UtilityEffect == UtilityCardEffect.Reroll);
            bool upgraded = usesUpgradeFrame && !string.IsNullOrEmpty(upgrade.TargetCardId);
            DeckRunState deck = TourRunManager.HasInstance
                ? TourRunManager.Instance.CurrentRun?.deck : null;
            AugmentTier grantedTier = default;
            bool granted = !usesUpgradeFrame && deck != null &&
                deck.TryGetGrantedCardTier(card.Id, out grantedTier);
            EnsureSpecialIdleVfx();
            _canShowSpecialIdleVfx = card.Role == CardRole.Special && !granted;
            _specialIdleActive = _canShowSpecialIdleVfx && HasUsableSpecialTarget();
            _specialIdleVfx.Bind(background, _specialIdleActive);
            // 비강화 상태에서도 미리 생성해 디졸브의 재사용 대상 목록에 포함시킨다.
            if (_upgradeFrame == null && upgradeFrameSprite != null)
                _upgradeFrame = CardUpgradeFrame.Create(artwork);
            if (_upgradeFrame != null) _upgradeFrame.Bind(artwork, upgradeFrameSprite, upgraded);
            if (granted && _grantedCardVfx == null)
                _grantedCardVfx = CardUpgradeVFX.Create(artwork);
            if (_grantedCardVfx != null)
                _grantedCardVfx.Bind(artwork, granted, handIndex, grantedTier);
            RefreshMoodIcon(card);
            RefreshSniperMarks(card);
            ApplyFeverVisual();
            RefreshSeal();
        }

        internal void RefreshLanguage()
        {
            if (_boundCard != null) ApplyLanguage(CardRuntimePresentation.Resolve(_boundCard));
        }

        void ApplyLanguage(CardRuntimePresentation presentation)
        {
            if (titleText != null)
            {
                titleText.resizeTextMinSize = GameLanguage.English ? 13 : 18;
                titleText.text = presentation.DisplayName;
            }
            if (descriptionText != null) descriptionText.text = presentation.Description;
        }

        /// <summary>표 거리 카드만 노리는 기분이 있다. 유틸리티·고정 반응 카드는 아이콘이 없다.</summary>
        public static bool TryGetTargetMood(CardDefinition card, out AudienceEngagementStage mood)
        {
            mood = default;
            if (card == null || card.Role == CardRole.Utility) return false;
            AudienceReactionProfile profile = card.AudienceReaction;
            if (profile == null || !profile.AppliesToAudience ||
                profile.ReactionMode != AudienceReactionMode.GridDistance)
                return false;
            mood = profile.TargetEngagement;
            return true;
        }

        public bool IsMoodIconShowing => _moodIcon != null && _moodIcon.enabled;

        void RefreshMoodIcon(CardDefinition card)
        {
            Sprite sprite = null;
            if (TryGetTargetMood(card, out AudienceEngagementStage mood))
                sprite = mood == AudienceEngagementStage.Calm ? calmMoodIcon :
                    mood == AudienceEngagementStage.Excited ? excitedMoodIcon : null;
            SetCornerIcon(ref _moodIcon, "Target Mood Icon", sprite,
                new Vector2(1f, 1f), moodIconOffset, moodIconSize);
        }

        public bool IsSniperBadgeShowing => _sniperBadge != null && _sniperBadge.enabled;
        /// <summary>튜토리얼 조준경 표시에 같은 그림을 쓴다.</summary>
        public Sprite SniperBadgeSprite => sniperBadge;
        public Image SniperBadgeImage => IsSniperBadgeShowing ? _sniperBadge : null;
        public Image MoodIconImage => _moodIcon != null && _moodIcon.enabled ? _moodIcon : null;

        /// <summary>
        /// 조준 배지는 특별 관객이 나오는 스테이지(특별 관객 요청 룰이 켜진 무대)부터 붙인다.
        /// 투어 밖(Main 직접 실행)은 특별 관객이 기본으로 돌므로 붙인다.
        /// </summary>
        static bool SniperStageActive()
        {
            var director = StageRuntimeDirector.Active;
            if (director == null || !director.HasStage) return true;
            var rules = director.ActiveRules;
            for (int i = 0; i < rules.Count; i++)
                if (rules[i] is SpecialAudienceRequestsRule) return true;
            return false;
        }

        void RefreshSniperMarks(CardDefinition card)
        {
            bool sniper = card != null && card.Role == CardRole.Special && SniperStageActive();
            SetCornerIcon(ref _sniperBadge, "Sniper Badge", sniper ? sniperBadge : null,
                new Vector2(0f, 1f), sniperBadgeOffset, sniperBadgeSize);
            Sprite target = null;
            if (sniper)
                target = card.TargetPreference == CrowdPreference.Chill ? chillTargetIcon :
                    card.TargetPreference == CrowdPreference.Singalong ? singalongTargetIcon :
                    card.TargetPreference == CrowdPreference.Mosh ? moshTargetIcon : null;
            SetCornerIcon(ref _targetIcon, "Sniper Target Icon", target,
                new Vector2(1f, 0f), targetIconOffset, targetIconSize);
        }

        void SetCornerIcon(ref Image icon, string name, Sprite sprite, Vector2 anchor, Vector2 offset, float size)
        {
            if (sprite == null)
            {
                if (icon != null) icon.enabled = false;
                return;
            }

            if (icon == null)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image));
                var created = (RectTransform)go.transform;
                created.SetParent(transform, false);
                created.pivot = new Vector2(0.5f, 0.5f);
                icon = go.GetComponent<Image>();
                icon.raycastTarget = false;
                icon.preserveAspect = true;
            }

            var rect = icon.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(size, size);
            rect.SetAsLastSibling();
            icon.sprite = sprite;
            icon.enabled = true;
        }

        public void PlayUpgradeUseFlash()
        {
            SetThoughtMuted(false);
            if (_arrivalFeedback != null) _arrivalFeedback.Clear();
            if (_grantedCardVfx != null) _grantedCardVfx.PlayUseFlash();
        }

        public void PlayArrivalFeedback(Color tint)
        {
            if (_arrivalFeedback == null) _arrivalFeedback = gameObject.AddComponent<CardArrivalFeedback>();
            _arrivalFeedback.Play(artwork, tint);
        }

        public void SetFeverVisual(bool active)
        {
            _feverVisual = active;
            ApplyFeverVisual();
        }

        void LateUpdate()
        {
            RefreshInputCue();
            if (_sniperBadge != null && _sniperBadge.enabled) AnimateSniperBadge();
            if (!_canShowSpecialIdleVfx) return;

            // 등장/종료 이벤트의 구독 순서와 무관하게 확정된 요청·드롭 영역을 확인한다.
            bool active = HasUsableSpecialTarget();
            if (active == _specialIdleActive) return;
            _specialIdleActive = active;
            _specialIdleVfx.Bind(background, active);
        }

        Text _inputCue;
        float _blockedUntil;

        void RefreshInputCue()
        {
            string cue = null;
            var pointer = CardDragHandler.Pressed != null ? CardDragHandler.Pressed : CardDragHandler.Hovered;
            bool focus = pointer != null && pointer.HandIndex == _handIndex;
            if (_boundCard != null && !CardInput.Locked && !TutorialFlow.IsRunning &&
                CardDragHandler.Current == null && CardDragHandler.TapArmed == null &&
                GameManager.HasInstance && GameManager.Instance.IsPlaying)
            {
                if (focus && MissLocked) cue = GameLanguage.Pick("콤보 끊김! 잠시 대기", "Combo broken! Hold on");
                else if ((focus || Time.unscaledTime < _blockedUntil) && CardUseRestriction.IsBlocked(_boundCard))
                    cue = KillSwitchPattern.IsCardSealed(_boundCard) ? GameLanguage.Pick("봉인 중", "SEALED")
                        : FeverSystem.HasInstance && FeverSystem.Instance.IsActive ? GameLanguage.Pick("피버 종료 후", "After FEVER")
                        : GameLanguage.Pick("필요 콤보 ", "Combo needed: ") + _boundCard.EncoreComboCost;
                else if (focus && pointer.ReleaseCancels) cue = GameLanguage.Pick("떼면 취소", "Release to cancel");
                else if (focus && HasUsableSpecialTarget() && SpecialAudienceManager.Instance.RequireDropOnTarget)
                    cue = GameLanguage.Pick("클릭 후 관객 선택", "Tap, then pick a fan");
            }
            if (cue == null)
            {
                if(_inputCue)_inputCue.transform.parent.gameObject.SetActive(false);
                return;
            }
            if (_inputCue == null)
            {
                var go = new GameObject("Input cue", typeof(RectTransform), typeof(Text), typeof(Outline));
                _inputCue = go.GetComponent<Text>();
                var r = _inputCue.rectTransform;
                var flag=RoadKit.Add(transform,"H06",158,36,0,0,2);
                flag.rectTransform.anchorMin=flag.rectTransform.anchorMax=new Vector2(.5f,.44f);
                r.SetParent(flag.transform,false);
                r.sizeDelta=new Vector2(144,32);
                var overlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
                _inputCue.font = overlay != null && overlay.GuideFont != null ? overlay.GuideFont
                    : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _inputCue.raycastTarget = false;
                _inputCue.alignment = TextAnchor.MiddleCenter;
                _inputCue.resizeTextForBestFit = true;
                _inputCue.resizeTextMinSize = 12;
                _inputCue.fontSize = _inputCue.resizeTextMaxSize = 19;
                _inputCue.color = new Color32(255, 231, 155, 255);
                go.GetComponent<Outline>().effectColor = new Color32(24, 15, 27, 255);
                go.GetComponent<Outline>().effectDistance = new Vector2(2, -2);
                go.GetComponent<Outline>().useGraphicAlpha = false;
            }
            _inputCue.transform.parent.gameObject.SetActive(true);
            _inputCue.enabled=true;
            _inputCue.text = cue;
        }

        void AnimateSniperBadge()
        {
            bool requested = HasUsableSpecialTarget();
            float t = requested ? Mathf.Max(0, SpecialAudienceManager.Instance.RequestDuration -
                SpecialAudience.RemainingTime) % Mathf.Max(.5f, sniperGlintRequestedInterval) : 1f;
            if (CardDragHandler.TapArmed != null || CardDragHandler.Current != null) t = 1f;
            const float glintSeconds = 0.42f;
            float glint = t < glintSeconds ? Mathf.Sin(t / glintSeconds * Mathf.PI) : 0f;
            _sniperBadge.rectTransform.localScale = Vector3.one * (1f + (requested ? 0.28f : 0.12f) * glint);
            if (_sniperGlint == null)
            {
                var go = new GameObject("Sniper Badge Glint", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)go.transform;
                rect.SetParent(_sniperBadge.rectTransform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _sniperGlint = go.GetComponent<Image>();
                _sniperGlint.raycastTarget = false;
                _sniperGlint.sprite = sniperBadge;
                _sniperGlint.preserveAspect = true;
            }
            _sniperGlint.color = new Color(1f, 0.96f, 0.82f, glint * (requested ? 0.9f : 0.5f));
        }

        bool HasUsableSpecialTarget()
        {
            if (_boundCard == null || _boundCard.Role != CardRole.Special || CardUseRestriction.IsBlocked(_boundCard) ||
                CardInput.Locked ||
                !SpecialAudience.HasActiveRequest)
                return false;

            var manager = SpecialAudienceManager.Instance;
            if (!manager.isActiveAndEnabled ||
                manager.CurrentRequestType != _boundCard.TargetStage)
                return false;

            if (!manager.RequireDropOnTarget) return true;
            var target = SpecialAudience.CurrentDropTarget;
            return target != null && target.isActiveAndEnabled && target.IsActive;
        }

        void OnDisable()
        {
            SetThoughtMuted(false);
            KillSwitchPattern.SealPresentationChanged -= RefreshSeal;
            CardInput.UseBlocked -= OnUseBlocked;
            EventBus.Unsubscribe<ComboChanged>(OnComboChanged);
            EventBus.Unsubscribe<FeverStateChanged>(OnFeverStateChanged);
            EventBus.Unsubscribe<StageRuntimeApplied>(OnStageApplied);
            EventBus.Unsubscribe<CardMissLockChanged>(OnMissLockChanged);
            if (_sealVisual != null) _sealVisual.SetSealed(false, artwork);
            _handIndex = -1;
            _feverVisual = false;
            _boundCard = null;
            _blockedUntil = 0;
            if (_inputCue != null) _inputCue.transform.parent.gameObject.SetActive(false);
            _canShowSpecialIdleVfx = false;
            _specialIdleActive = false;
            if (_specialIdleVfx != null) _specialIdleVfx.SetActive(false);
            if (_upgradeFrame != null) _upgradeFrame.enabled = false;
            if (_grantedCardVfx != null) _grantedCardVfx.StopEffect();
        }

        void ApplyFeverVisual()
        {
            if (_boundCard == null) return;
            CaptureBaseTextColors();
            bool hot = _feverVisual && _boundCard.Role != CardRole.Utility;

            if (background != null)
                background.color = hot
                    ? feverBackgroundColor
                    : _boundCard.CardColor;
            if (artwork != null)
                artwork.color = hot
                    ? feverArtworkTint
                    : Color.white;

            if (titleText != null)
                titleText.color = hot ? feverTextColor : _titleBaseColor;
            if (descriptionText != null)
                descriptionText.color = hot ? feverTextColor : _descriptionBaseColor;
            if (roleText != null)
            {
                roleText.color = hot ? feverTextColor : _roleBaseColor;
                roleText.text = hot
                    ? $"FEVER | {GetRoleLabel(_boundCard)}"
                    : GetRoleLabel(_boundCard);
            }
        }

        void CaptureBaseTextColors()
        {
            if (_capturedBaseTextColors) return;
            if (titleText != null) _titleBaseColor = titleText.color;
            if (descriptionText != null) _descriptionBaseColor = descriptionText.color;
            if (roleText != null) _roleBaseColor = roleText.color;
            _capturedBaseTextColors = true;
        }

        void EnsureSpecialIdleVfx()
        {
            if (_specialIdleVfx != null) return;
            _specialIdleVfx = GetComponent<SpecialCardIdleVFX>();
            if (_specialIdleVfx == null)
                _specialIdleVfx = gameObject.AddComponent<SpecialCardIdleVFX>();
        }

        static string GetRoleLabel(CardDefinition card)
        {
            if (card.Role == CardRole.Utility)
            {
                switch (card.UtilityEffect)
                {
                    case UtilityCardEffect.Draw:
                        return "UTILITY · DRAW";
                    case UtilityCardEffect.Reroll:
                        return "UTILITY · REROLL";
                    case UtilityCardEffect.ExtendPerformanceTime:
                    case UtilityCardEffect.EncoreFever:
                        return "UTILITY · ENCORE";
                    default:
                        return "UTILITY";
                }
            }

            AudienceReactionProfile profile = card.AudienceReaction;
            if (profile == null || !profile.AppliesToAudience)
                return "AUDIENCE DATA MISSING";

            if (profile.ReactionMode == AudienceReactionMode.FixedAllAudience)
                return $"ALL {profile.FixedReactionValue:+0;-0;0}";

            return
                $"PREF C{profile.ChillScore} " +
                $"S{profile.SingalongScore} M{profile.MoshScore}  " +
                $"STAGE {profile.CalmScore}/{profile.MiddleScore}/{profile.ExcitedScore}";
        }

        static void ConfigureText(Text text, int minSize, int maxSize)
        {
            if (text == null) return;

            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = minSize;
            text.resizeTextMaxSize = maxSize;

            var outline = text.GetComponent<Outline>();
            if (outline == null) outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1f, -1f);
            outline.useGraphicAlpha = true;
        }
    }
}
