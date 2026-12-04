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
        }
        void OnComboChanged(ComboChanged _) => RefreshSeal();
        void OnFeverStateChanged(FeverStateChanged _) => RefreshSeal();
        void RefreshSeal()
        {
            // KILL SWITCH 봉인과 앙코르 조건 미달을 같은 X 표시로 보여준다.
            bool sealedCard = _boundCard != null && CardUseRestriction.IsBlocked(_boundCard);
            if (_sealVisual == null && sealedCard && artwork != null)
                _sealVisual = artwork.gameObject.AddComponent<CardSealVisual>();
            if (_sealVisual != null) _sealVisual.SetSealed(sealedCard, artwork);
        }
        void OnUseBlocked(int index)
        {
            if (index == _handIndex && CardUseRestriction.IsBlocked(_boundCard) && _sealVisual != null)
                _sealVisual.Pulse();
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
            if (titleText != null) titleText.text = presentation.DisplayName;
            if (descriptionText != null) descriptionText.text = presentation.Description;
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
            _specialIdleActive = HasUsableSpecialTarget();
            _specialIdleVfx.Bind(background, _specialIdleActive);
            // 비강화 상태에서도 미리 생성해 디졸브의 재사용 대상 목록에 포함시킨다.
            if (_upgradeFrame == null && upgradeFrameSprite != null)
                _upgradeFrame = CardUpgradeFrame.Create(artwork);
            if (_upgradeFrame != null) _upgradeFrame.Bind(artwork, upgradeFrameSprite, upgraded);
            if (granted && _grantedCardVfx == null)
                _grantedCardVfx = CardUpgradeVFX.Create(artwork);
            if (_grantedCardVfx != null)
                _grantedCardVfx.Bind(artwork, granted, handIndex, grantedTier);
            ApplyFeverVisual();
            RefreshSeal();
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
            if (!_canShowSpecialIdleVfx) return;

            // 등장/종료 이벤트의 구독 순서와 무관하게 확정된 요청·드롭 영역을 확인한다.
            bool active = HasUsableSpecialTarget();
            if (active == _specialIdleActive) return;
            _specialIdleActive = active;
            _specialIdleVfx.Bind(background, active);
        }

        bool HasUsableSpecialTarget()
        {
            if (!_canShowSpecialIdleVfx || _boundCard == null ||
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
            if (_sealVisual != null) _sealVisual.SetSealed(false, artwork);
            _handIndex = -1;
            _feverVisual = false;
            _boundCard = null;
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

            if (background != null)
                background.color = _feverVisual
                    ? feverBackgroundColor
                    : _boundCard.CardColor;
            if (artwork != null)
                artwork.color = _feverVisual
                    ? feverArtworkTint
                    : Color.white;

            if (titleText != null)
                titleText.color = _feverVisual ? feverTextColor : _titleBaseColor;
            if (descriptionText != null)
                descriptionText.color = _feverVisual ? feverTextColor : _descriptionBaseColor;
            if (roleText != null)
            {
                roleText.color = _feverVisual ? feverTextColor : _roleBaseColor;
                roleText.text = _feverVisual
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
