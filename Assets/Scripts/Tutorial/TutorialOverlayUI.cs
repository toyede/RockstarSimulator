using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 튜토리얼의 화면 표현만 담당한다. 진행 로직(TutorialFlow)을 전혀 모른다.
    ///
    /// - 딤: 월드 전용. Screen Space UI(카드·HUD·이 패널)는 어두워지지 않는다.
    ///   구현은 카메라를 덮는 검은 SpriteRenderer(sortingOrder 400) 하나다.
    /// - 스포트라이트: 대상 관객의 SpriteRenderer 들을 딤 위(+500)로 끌어올리고,
    ///   발밑에 런타임 생성한 원형 글로우를 깐다. 해제 시 원래 순서로 복구한다.
    /// - 메시지 패널: 상단 중앙. "클릭해서 계속" 단계에서는 패널 전체가 버튼이 된다.
    /// - 스킵: 항상 우상단. 눌리면 TutorialFlow 가 구독한 콜백이 호출된다.
    ///
    /// 모든 참조는 null-safe — 셋업 메뉴가 연결하지만, 빠져도 컴파일·실행된다.
    /// </summary>
    // 관객 깊이 정렬(AudienceDepthSorting, 20000) 뒤에 LateUpdate 가 돌아야 한다. 취향 테두리를 켠 관객은
    // SortingGroup 으로 그려지는데, 그룹 순서는 그리기 직전(beginContextRendering)에 바꾸면 그 프레임에 반영되지 않는다.
    [DefaultExecutionOrder(20001)]
    [DisallowMultipleComponent]
    public sealed class TutorialOverlayUI : MonoBehaviour
    {
        [Header("패널")]
        [SerializeField, Tooltip("메시지 패널 루트")] GameObject panelRoot;
        [SerializeField] Text mainText;
        [SerializeField] Text subText;
        [SerializeField, Tooltip("'클릭해서 계속' 안내 라벨")] GameObject continueHint;
        [SerializeField, Tooltip("패널 전체를 덮는 진행 버튼")] Button continueButton;
        [SerializeField] Button skipButton;

        [Header("타이포그래피")]
        [SerializeField, Min(10)] int titleFontSize = 28;
        [SerializeField, Min(10)] int titleMinFontSize = 24;
        [SerializeField, Min(10)] int bodyFontSize = 22;
        [SerializeField, Min(10)] int bodyMinFontSize = 20;
        [SerializeField, Min(10)] int continueFontSize = 20;

        [Header("딤")]
        [SerializeField, Range(0f, 1f), Tooltip("월드 딤 어둡기")] float dimAlpha = 0.6f;
        [SerializeField, Tooltip("딤 페이드 속도")] float dimFadeSpeed = 6f;

        [Header("스포트라이트")]
        [SerializeField, Tooltip("CHILL 관객 글로우 색")]
        Color chillGlowColor = new Color32(0x31, 0xDF, 0xEA, 0x8C);
        [SerializeField, Tooltip("SINGALONG 관객 글로우 색")]
        Color singalongGlowColor = new Color32(0x64, 0x31, 0xEA, 0x8C);
        [SerializeField, Tooltip("MOSH 관객 글로우 색")]
        Color moshGlowColor = new Color32(0xF0, 0x1F, 0x1F, 0x8C);
        [SerializeField, Tooltip("글로우 펄스 속도")] float glowPulseSpeed = 3f;

        public event System.Action ContinueClicked;
        public event System.Action SkipClicked;

        SpriteRenderer _dim;          // 월드 딤 (런타임 생성)
        SpriteRenderer _glow;         // 스포트라이트 발밑 글로우 (런타임 생성)
        Transform _spotTarget;
        bool _outfitFocus;
        float _dimTarget;             // 0 = 밝음, dimAlpha = 어두움
        float _dimCurrent;
        Button _fullScreenContinueButton;
        bool _continueArmed;
        Text _cueSheetLabel;
        RectTransform _outfitChart;

        // 스포트라이트로 끌어올린 렌더러들의 원래 sortingOrder
        readonly List<(SpriteRenderer renderer, int order)> _boosted =
            new List<(SpriteRenderer, int)>();
        readonly List<(UnityEngine.Rendering.SortingGroup group, int order)> _boostedGroups =
            new List<(UnityEngine.Rendering.SortingGroup, int)>();

        internal const int DimOrder = 400;
        const int BoostOffset = 500;

        // 대본(FirstStageTutorialScript)이 정하는 대비. SetContrast 전에는 씬 값·기본값을 쓴다.
        float _dimStrength = -1f;
        float _hudDimAlpha = HudFocusDimAlpha;
        Color _haloColor = new Color(1f, 0.93f, 0.78f, 0.42f);
        float _haloScale = 1.9f;
        readonly List<AudienceMemberActor> _haloActors = new List<AudienceMemberActor>(6);
        readonly List<SpriteRenderer> _halos = new List<SpriteRenderer>(6);
        static Sprite s_radial;

        // 밝힌 관객의 명도(관객 셰이더 AudienceEngagement). 0 이면 평소 그대로.
        static readonly int SpotlightUnlitId = Shader.PropertyToID("_SpotlightUnlit");
        static readonly int SpotlightBrightenId = Shader.PropertyToID("_SpotlightBrighten");
        float _fanUnlit, _fanBrighten;
        readonly List<SpriteRenderer> _lifted = new List<SpriteRenderer>(12);
        MaterialPropertyBlock _liftBlock;

        float DimStrength => _dimStrength >= 0f ? _dimStrength : dimAlpha;

        /// <summary>
        /// 밝힌 관객을 더 밝게: unlit 만큼 어두운 무대 조명 대신 원래 색으로 그리고, brighten 만큼 노출을 올린다.
        /// 딤이 켜진 동안 딤 위로 끌어올린 관객에게만 적용한다.
        /// </summary>
        public void SetFanLift(float unlit, float brighten)
        {
            _fanUnlit = Mathf.Clamp01(unlit);
            _fanBrighten = Mathf.Clamp(brighten, 0f, 2f);
            ApplyLift();
        }

        /// <summary>딤이 켜져 있는가(밝힌 카드 뒤 빛무리 판단용).</summary>
        public bool IsWorldDimmed => _dimTarget > 0.01f;

        /// <summary>
        /// 리허설 화면 대비. 월드 딤·흐린 HUD 불투명도·밝힌 관객 뒤 빛무리.
        /// 중요한 것만 밝고 나머지는 확실히 어둡게 보이도록 대본 에셋 값으로 맞춘다.
        /// </summary>
        public void SetContrast(float worldDim, float hudDim, Color halo, float haloScale)
        {
            _dimStrength = Mathf.Clamp01(worldDim);
            _hudDimAlpha = Mathf.Clamp01(hudDim);
            _haloColor = halo;
            _haloScale = Mathf.Max(0.5f, haloScale);
            if (_dimTarget > 0f) _dimTarget = DimStrength;
        }

        void Awake()
        {
            ConfigureMessageLayout();
            EnsureDim();
            EnsureGlow();
            EnsureFullScreenContinueButton();
            if (continueButton != null) continueButton.onClick.AddListener(RequestContinue);
            if (_fullScreenContinueButton != null)
                _fullScreenContinueButton.onClick.AddListener(RequestContinue);
            if (skipButton != null) skipButton.onClick.AddListener(() => SkipClicked?.Invoke());
            if(skipButton)
            {
                RoadKit.Key(skipButton,"T03");
                var label=skipButton.GetComponentInChildren<Text>(true);
                if(label){
                    RoadKit.Place(label,-16,2,256,62);
                    label.resizeTextForBestFit=true;label.resizeTextMinSize=18;label.resizeTextMaxSize=27;
                }
            }
            HideAll();
            // 씬에 저장된 버튼이 켜져 있어도 튜토리얼이 시작되기 전에는 보이면 안 된다 (다른 스테이지에서 버튼만 남던 버그)
            SetSkipVisible(false);
        }

        /// <summary>튜토리얼 전용 종이 배경. 미션 슬레이트와는 독립적이다.</summary>
        public Image PanelImage => panelRoot != null ? panelRoot.GetComponent<Image>() : null;
        public int TitleFontSize => titleFontSize;
        public int BodyFontSize => bodyFontSize;
        public Font GuideFont => subText != null ? subText.font : null;

        // ---------------- 리허설 표식 · 막 ----------------

        const float HudFocusDimAlpha = 0.2f;
        const float HudFadeSpeed = 4f;
        const int CurtainSortingOrder = 30500; // 일시정지 메뉴(최대 30000) 위, 공연 도감(31000) 아래
        static readonly Color CurtainColor = new Color32(8, 5, 12, 255);
        static readonly Color CurtainTitleColor = new Color32(247, 181, 72, 255);
        GameObject _rehearsalTag;

        /// <summary>리허설 단계마다 밝게 둘 HUD 묶음. 나머지는 흐리게 둔다.</summary>
        [System.Flags]
        public enum HudPart
        {
            None = 0,
            Timer = 1,
            Score = 2,
            Combo = 4,
            Rank = 8,
            Pedal = 16,
            Hype = 32,
            All = Timer | Score | Combo | Rank | Pedal | Hype
        }

        struct HudSlot
        {
            public HudPart Part;
            public CanvasGroup Group;
            public float Alpha, Target;
            public bool Added, IgnoreParent;
        }

        readonly List<HudSlot> _hud = new List<HudSlot>();
        bool _hudCollected;
        Canvas _curtainCanvas;
        Image _curtain;
        Text _curtainTitle;
        float _curtainAlpha;
        float _titlePopAt = -10f;

        /// <summary>리허설 동안 'REHEARSAL' 표식을 띄우고 타이머·점수 HUD를 흐리게 둔다. 본 공연과 구분한다.</summary>
        public void SetRehearsal(bool on)
        {
            if (on && _rehearsalTag == null) _rehearsalTag = BuildRehearsalTag();
            if (_rehearsalTag != null)
            {
                _rehearsalTag.SetActive(on);
                if (on) _rehearsalTag.transform.SetAsLastSibling();
            }
            // 2스테이지는 예전처럼 타이머·점수만 흐린다. 1스테이지 단계는 SetHudLit 로 다시 고른다.
            if (on) SetHudLit(HudPart.All & ~(HudPart.Timer | HudPart.Score));
            else RestoreHud();
        }

        GameObject BuildRehearsalTag()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            var tag = new GameObject("RehearsalTag", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)tag.transform;
            rect.SetParent(canvas.rootCanvas.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -10f);
            rect.sizeDelta=new Vector2(232,44);
            var plate=RoadKit.Skin(rect,"T02");
            plate.raycastTarget = false;
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(rect, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.font = GuideFont;
            label.fontSize = 24;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            label.text = "REHEARSAL";label.rectTransform.anchoredPosition=new Vector2(11,1);
            return tag;
        }

        /// <summary>
        /// 지금 단계에서 볼 HUD만 밝히고 나머지는 흐리게 한다. CanvasGroup 은 각 HUD 자기 오브젝트에 둔다.
        /// 흐린 HUD 안에 밝힐 HUD가 들어 있으면 부모 흐림을 무시하게 한다.
        /// </summary>
        public void SetHudLit(HudPart lit)
        {
            CollectHud();
            for (int i = 0; i < _hud.Count; i++)
            {
                HudSlot slot = _hud[i];
                if (slot.Group == null) continue;
                bool on = (lit & slot.Part) != 0;
                slot.Target = on ? slot.Alpha : Mathf.Min(slot.Alpha, _hudDimAlpha);
                slot.Group.ignoreParentGroups = on ? slot.IgnoreParent || UnderDimmedHud(slot.Group, lit) : slot.IgnoreParent;
                _hud[i] = slot;
            }
        }

        bool UnderDimmedHud(CanvasGroup group, HudPart lit)
        {
            for (int i = 0; i < _hud.Count; i++)
            {
                HudSlot other = _hud[i];
                if (other.Group == null || other.Group == group || (lit & other.Part) != 0) continue;
                if (group.transform.IsChildOf(other.Group.transform)) return true;
            }
            return false;
        }

        void CollectHud()
        {
            if (_hudCollected) return;
            _hudCollected = true;
            AddHud(HudPart.Timer, FindFirstObjectByType<PerformanceTimerUI>());
            AddHud(HudPart.Score, FindFirstObjectByType<ScoreUI>());
            // 콤보 HUD 의 숫자·피버 줄은 ComboTextUI 의 형제다. 그 묶음(부모)을 함께 흐린다.
            var combo = FindFirstObjectByType<ComboTextUI>();
            AddHud(HudPart.Combo, combo != null && combo.transform.parent != null &&
                                  combo.transform.parent.GetComponent<Canvas>() == null
                ? (Component)combo.transform.parent
                : combo);
            AddHud(HudPart.Rank, FindFirstObjectByType<ScoreRankUI>());
            AddHud(HudPart.Pedal, FindFirstObjectByType<OwnedAugmentHudButton>());
            AddHud(HudPart.Hype, FindFirstObjectByType<HypeGaugeUI>());
        }

        void AddHud(HudPart part, Component hud)
        {
            if (hud == null) return;
            // 손패·이 안내를 품은 루트를 흐리면 함께 어두워진다.
            if (hud.GetComponentInChildren<CardHandUI>(true) != null ||
                hud.GetComponentInChildren<TutorialOverlayUI>(true) != null) return;
            var group = hud.GetComponent<CanvasGroup>();
            for (int i = 0; i < _hud.Count; i++)
            {
                if (_hud[i].Group == null || _hud[i].Group != group) continue;
                HudSlot shared = _hud[i];
                shared.Part |= part; // 같은 오브젝트의 HUD 둘은 한 묶음으로 다룬다
                _hud[i] = shared;
                return;
            }
            bool added = group == null;
            if (added) group = hud.gameObject.AddComponent<CanvasGroup>();
            _hud.Add(new HudSlot
            {
                Part = part, Group = group, Alpha = group.alpha, Target = group.alpha,
                Added = added, IgnoreParent = group.ignoreParentGroups
            });
        }

        void FadeHud()
        {
            float step = HudFadeSpeed * Time.unscaledDeltaTime;
            for (int i = 0; i < _hud.Count; i++)
            {
                CanvasGroup group = _hud[i].Group;
                if (group != null) group.alpha = Mathf.MoveTowards(group.alpha, _hud[i].Target, step);
            }
        }

        void RestoreHud()
        {
            foreach (HudSlot slot in _hud)
            {
                if (slot.Group == null) continue;
                if (slot.Added) Destroy(slot.Group);
                else
                {
                    slot.Group.alpha = slot.Alpha;
                    slot.Group.ignoreParentGroups = slot.IgnoreParent;
                }
            }
            _hud.Clear();
            _hudCollected = false;
        }

        /// <summary>화면 전체를 덮는 막을 내리거나(close) 올린다. 실시간 기준이라 일시정지와 무관하다.</summary>
        public System.Collections.IEnumerator FadeCurtain(bool close, float seconds)
        {
            EnsureCurtain();
            _curtainCanvas.gameObject.SetActive(true);
            if (close) _curtainTitle.text = string.Empty;
            float from = _curtainAlpha, to = close ? 1f : 0f;
            seconds = Mathf.Max(0.01f, seconds);
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetCurtainAlpha(Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            SetCurtainAlpha(to);
        }

        /// <summary>막 위의 큰 글씨 ('SHOW TIME' 등). 짧게 튀어나오며 나타난다.</summary>
        public void SetCurtainTitle(string title)
        {
            EnsureCurtain();
            _curtainTitle.text = title;
            _titlePopAt = Time.unscaledTime;
        }

        public void HideCurtain()
        {
            if (_curtainCanvas == null) return;
            SetCurtainAlpha(0f);
            _curtainCanvas.gameObject.SetActive(false);
        }

        void SetCurtainAlpha(float alpha)
        {
            _curtainAlpha = alpha;
            Color c = CurtainColor; c.a = alpha;
            _curtain.color = c;
            Color t = CurtainTitleColor; t.a = alpha;
            _curtainTitle.color = t;
            // 막이 내려와 있는 동안에는 아래 UI 를 누를 수 없다.
            _curtain.raycastTarget = alpha > 0.01f;
        }

        void EnsureCurtain()
        {
            if (_curtainCanvas != null) return;
            _curtainCanvas = TourPrototypeUIFactory.CreateCanvas("TutorialCurtain", CurtainSortingOrder);
            _curtain = new GameObject("Curtain", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _curtain.transform.SetParent(_curtainCanvas.transform, false);
            _curtain.rectTransform.anchorMin = Vector2.zero;
            _curtain.rectTransform.anchorMax = Vector2.one;
            _curtain.rectTransform.offsetMin = _curtain.rectTransform.offsetMax = Vector2.zero;
            _curtainTitle = new GameObject("Title", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            _curtainTitle.transform.SetParent(_curtainCanvas.transform, false);
            _curtainTitle.rectTransform.sizeDelta = new Vector2(1200f, 200f);
            _curtainTitle.font = GuideFont;
            _curtainTitle.fontSize = 110;
            _curtainTitle.alignment = TextAnchor.MiddleCenter;
            _curtainTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            _curtainTitle.raycastTarget = false;
            SetCurtainAlpha(0f);
            _curtainCanvas.gameObject.SetActive(false);
        }

        /// <summary>
        /// TutorialPanel 자체의 위치와 크기는 건드리지 않고, 그 안의 제목·본문·진행 안내만
        /// 현재 좁은 패널에서도 잘리지 않도록 재배치한다.
        /// </summary>
        void ConfigureMessageLayout()
        {
            Image paper = PanelImage;
            Sprite sprite=RoadKit.Art("T06");
            if (paper != null && sprite != null)
            {
                RoadKit.Skin(paper,"T06",4); paper.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,704);
                foreach (Shadow effect in paper.GetComponents<Shadow>()) effect.enabled = false;
                if (_cueSheetLabel == null)
                {
                    var label = new GameObject("CueSheetLabel", typeof(RectTransform), typeof(Text));
                    label.transform.SetParent(panelRoot.transform, false);
                    _cueSheetLabel = label.GetComponent<Text>();
                    _cueSheetLabel.font = mainText != null ? mainText.font : GuideFont;
                    _cueSheetLabel.fontSize = 22; _cueSheetLabel.alignment = TextAnchor.MiddleCenter;
                    _cueSheetLabel.color = new Color32(0xFF, 0xD6, 0x66, 0xFF); _cueSheetLabel.raycastTarget = false;
                    _cueSheetLabel.text = GameLanguage.Pick("공연 가이드 · CUE SHEET", "PERFORMANCE GUIDE · CUE SHEET");
                    var r = _cueSheetLabel.rectTransform;
                    r.anchorMin = new Vector2(.14f, .75f); r.anchorMax = new Vector2(.94f, .86f);
                    r.offsetMin = r.offsetMax = Vector2.zero;
                }
            }
            if (mainText != null)
            {
                var rect = mainText.rectTransform;
                rect.anchorMin = new Vector2(.10f, .49f);
                rect.anchorMax = new Vector2(.90f, .70f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                mainText.color=RoadKit.Cream;
                mainText.supportRichText = true;
                foreach (Shadow effect in mainText.GetComponents<Shadow>()) effect.enabled = false;

                mainText.fontSize = titleFontSize;
                mainText.resizeTextForBestFit = true;
                mainText.resizeTextMinSize = titleMinFontSize;
                mainText.resizeTextMaxSize = titleFontSize;
                mainText.alignment = TextAnchor.MiddleCenter;
                mainText.horizontalOverflow = HorizontalWrapMode.Wrap;
                mainText.verticalOverflow = VerticalWrapMode.Overflow;
                mainText.lineSpacing = 1.15f;
            }

            if (subText != null)
            {
                var rect = subText.rectTransform;
                rect.anchorMin = new Vector2(.10f, .16f);
                rect.anchorMax = new Vector2(.90f, .43f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                // 검은 미션 슬레이트의 흰 잉크를 밝은 튜토리얼 종이에 재사용하지 않는다.
                subText.color=RoadKit.Cream;
                subText.supportRichText = true;
                foreach (Shadow effect in subText.GetComponents<Shadow>()) effect.enabled = false;

                subText.fontSize = bodyFontSize;
                subText.resizeTextForBestFit = true;
                subText.resizeTextMinSize = bodyMinFontSize;
                subText.resizeTextMaxSize = bodyFontSize;
                subText.alignment = TextAnchor.UpperCenter;
                subText.horizontalOverflow = HorizontalWrapMode.Wrap;
                subText.verticalOverflow = VerticalWrapMode.Overflow;
                subText.lineSpacing = 1.15f;
            }

            if (continueHint != null)
            {
                var rect = continueHint.transform as RectTransform;
                if (rect != null)
                {
                    if (panelRoot != null && rect.parent != panelRoot.transform) rect.SetParent(panelRoot.transform, false);
                    rect.anchorMin = new Vector2(1f, .17f);
                    rect.anchorMax = new Vector2(1f, .17f);
                    rect.pivot = new Vector2(1f, 0f);
                    rect.anchoredPosition = new Vector2(-40f, 0f);
                    rect.sizeDelta = new Vector2(280f, 32f);
                }

                var hintText = continueHint.GetComponent<Text>();
                if (hintText != null)
                {
                    hintText.color = RoadKit.Gold;
                    foreach (Shadow effect in hintText.GetComponents<Shadow>()) effect.enabled = false;
                    hintText.fontSize = continueFontSize;
                    hintText.resizeTextForBestFit = true;
                    hintText.resizeTextMinSize = 16;
                    hintText.resizeTextMaxSize = continueFontSize;
                }
            }
        }

        void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += OnBeginRendering;
        void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= OnBeginRendering;

        // 관객 깊이 정렬(AudienceDepthSorting, LateUpdate 실행 순서 20000)이 매 프레임 순서를 다시 매긴다.
        // 그리기 직전에 다시 딤 위로 띄워야 밝힌 관객이 실제로 밝게 보인다.
        void OnBeginRendering(UnityEngine.Rendering.ScriptableRenderContext context, List<Camera> cameras) => KeepBoosted();

        void OnDestroy()
        {
            if (continueButton != null) continueButton.onClick.RemoveListener(RequestContinue);
            if (_fullScreenContinueButton != null)
                _fullScreenContinueButton.onClick.RemoveListener(RequestContinue);
            if (skipButton != null) skipButton.onClick.RemoveAllListeners();
            RestoreBoosted();
            RestoreHud();
            if (_curtainCanvas != null) Destroy(_curtainCanvas.gameObject);
        }

        void LateUpdate()
        {
            if (_curtainTitle != null && _curtainCanvas.gameObject.activeSelf)
            {
                float pop = 1f - Mathf.Clamp01((Time.unscaledTime - _titlePopAt) / 0.28f);
                _curtainTitle.rectTransform.localScale = Vector3.one * (1f + 0.22f * pop * pop);
            }

            // 딤 페이드
            _dimCurrent = Mathf.MoveTowards(_dimCurrent, _dimTarget, dimFadeSpeed * Time.unscaledDeltaTime);
            if (_dim != null)
            {
                _dim.color = new Color(0f, 0f, 0f, _dimCurrent);
                _dim.enabled = _dimCurrent > 0.001f;
                FitDimToCamera();
            }

            KeepBoosted();
            FadeHud();
            UpdateHalos();

            // 글로우가 대상을 따라다닌다 (관객은 반동·점프로 계속 움직인다)
            if (_glow != null)
            {
                bool show = _spotTarget != null && _dimCurrent > 0.01f;
                _glow.enabled = show;
                if (show)
                {
                    Vector3 p = _spotTarget.position;
                    _glow.transform.position = new Vector3(p.x, p.y - (_outfitFocus ? 0.80f : 0.35f), p.z);
                    float pulse = 1f + Mathf.Sin(Time.unscaledTime * glowPulseSpeed) * (_outfitFocus ? 0.04f : 0.12f);
                    Vector2 ps = ParentScale();
                    _glow.transform.localScale = new Vector3(2.2f * pulse / ps.x, 2.2f * pulse / ps.y, 1f);
                }
            }
        }

        // ---------------- TutorialFlow 가 호출하는 API ----------------

        /// <summary>메시지 표시. clickToContinue 면 패널 클릭으로 진행한다.</summary>
        public void ShowMessage(string main, string sub, bool clickToContinue)
        {
            if (panelRoot != null) panelRoot.SetActive(true);
            if (mainText != null) mainText.text = EmphasizeGuide(main);
            if (subText != null)
            {
                subText.text = EmphasizeGuide(sub);
                subText.gameObject.SetActive(!string.IsNullOrEmpty(sub));
            }
            if (continueHint != null) continueHint.SetActive(clickToContinue);
            if (continueButton != null) continueButton.interactable = clickToContinue;
            _continueArmed = clickToContinue;
            if (_fullScreenContinueButton != null)
            {
                _fullScreenContinueButton.interactable = clickToContinue;
                _fullScreenContinueButton.gameObject.SetActive(clickToContinue);
            }
        }

        /// <summary>서브 텍스트만 잠깐 바꾼다 (틀린 카드 힌트 등).</summary>
        public void FlashSub(string sub)
        {
            if (subText == null) return;
            subText.text = EmphasizeGuide(sub);
            subText.gameObject.SetActive(!string.IsNullOrEmpty(sub));
        }

        // 종이 위에서도 대비가 유지되는 성향/행동 강조색. 이미 작성된 리치 텍스트는 보존한다.
        static string EmphasizeGuide(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.IndexOf('<') >= 0) return text;
            string[] words = { "CHILL", "Chill", "SINGALONG", "Singalong", "MOSH", "Mosh", "FEVER", "Fever",
                "피버", "특별 관객", "총 반응", "2초", "10초", "카드를", "콤보" };
            string[] colors = { "55EEFA", "55EEFA", "CBA3FF", "CBA3FF", "FF827B", "FF827B", "FFCF55", "FFCF55",
                "FFCF55", "FF91BC", "85DFFF", "85DFFF", "85DFFF", "85DFFF", "FFCF55" };
            for (int i = 0; i < words.Length; i++)
                text = text.Replace(words[i], $"<color=#{colors[i]}>{words[i]}</color>");
            return System.Text.RegularExpressions.Regex.Replace(text, @"\d[\d,]*점", "<color=#85DFFF>$&</color>");
        }

        public void SetDim(bool on, bool outfitFocus = false) =>
            _dimTarget = on ? (outfitFocus ? Mathf.Min(DimStrength, 0.12f) : DimStrength) : 0f;

        /// <summary>대상 관객을 강조한다. 옷차림 단계에서는 복장 위로 색을 덮지 않는 옅은 발밑 빛을 쓴다.</summary>
        public void Spotlight(AudienceMemberActor actor, bool outfitFocus = false)
        {
            RestoreBoosted();
            _haloActors.Clear();
            _spotTarget = null;
            _outfitFocus = outfitFocus;
            if (actor == null) return;

            _spotTarget = actor.transform;
            if (!outfitFocus) _haloActors.Add(actor);
            if (_glow != null)
            {
                Color color = GlowColorFor(actor.Snapshot.Preference);
                if (outfitFocus)
                {
                    color = Color.Lerp(color, new Color32(0xFF, 0xF2, 0xDD, 0xFF), 0.80f);
                    color.a = 0.24f;
                }
                _glow.color = color;
            }
            if (outfitFocus) return; // 기존 관객 깊이 정렬은 보존한다.
            Boost(actor.transform);
        }

        /// <summary>여러 관객을 한꺼번에 딤 위로 끌어올리고 뒤에 빛무리를 깐다. 성향 색 발밑 빛은 쓰지 않는다.</summary>
        public void SpotlightFans(IReadOnlyList<AudienceMemberActor> actors)
        {
            RestoreBoosted();
            _haloActors.Clear();
            _spotTarget = null;
            _outfitFocus = false;
            if (actors == null) return;
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i] == null) continue;
                Boost(actors[i].transform);
                _haloActors.Add(actors[i]);
            }
        }

        /// <summary>관객 액터가 아닌 대상(특별 관객)을 딤 위로 끌어올리고, 발밑에 성향 색 빛을 둔다.</summary>
        public void SpotlightRoot(Transform root, CrowdPreference glowColor)
        {
            RestoreBoosted();
            _haloActors.Clear();
            _spotTarget = root;
            _outfitFocus = false;
            if (root == null) return;
            if (_glow != null) _glow.color = GlowColorFor(glowColor);
            Boost(root);
        }

        // 취향 테두리는 SortingGroup 으로 몸통을 다시 그린다. 그룹 순서도 함께 올려야 딤 위로 보인다.
        void Boost(Transform root)
        {
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                _boosted.Add((sr, sr.sortingOrder));
                sr.sortingOrder += BoostOffset;
                if (sr.sharedMaterial != null && sr.sharedMaterial.HasProperty(SpotlightUnlitId)) _lifted.Add(sr);
            }
            foreach (var group in root.GetComponentsInChildren<UnityEngine.Rendering.SortingGroup>(true))
            {
                _boostedGroups.Add((group, group.sortingOrder));
                group.sortingOrder += BoostOffset;
            }
        }

        Color GlowColorFor(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return chillGlowColor;
                case CrowdPreference.Singalong: return singalongGlowColor;
                case CrowdPreference.Mosh: return moshGlowColor;
                default: return chillGlowColor;
            }
        }

        /// <summary>B5 졸업 장면: 메시지 패널 바로 아래에 옷 세 종과 카드 색 세 칸을 보여준다.</summary>
        public void ShowOutfitChart(bool show)
        {
            if (show && _outfitChart == null) _outfitChart = BuildOutfitChart();
            if (_outfitChart != null) _outfitChart.gameObject.SetActive(show);
        }

        RectTransform BuildOutfitChart()
        {
            var art = PerformanceFieldGuideArt.Load();
            if (art == null || art.OutfitCount == 0 || panelRoot == null) return null;
            int count = Mathf.Min(3, art.OutfitCount);
            var chart = new GameObject("OutfitChart", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            chart.SetParent(panelRoot.transform, false);
            chart.anchorMin = chart.anchorMax = new Vector2(0.5f, 0f);
            chart.pivot = new Vector2(0.5f, 1f);
            chart.anchoredPosition = new Vector2(0f, -8f);
            chart.sizeDelta = new Vector2(count * 204f + 16f, 150f);
            var background = chart.GetComponent<Image>();
            RoadKit.Skin(background,"X11",2);
            background.raycastTarget = false;
            for (int i = 0; i < count; i++)
            {
                var outfit = art.GetOutfit(i);
                float x = (i - (count - 1) * 0.5f) * 204f;
                ChartImage(chart, "FirstAnimal", new Vector2(96f, 96f), new Vector2(x - 48f, 18f), outfit.firstAnimal, Color.white);
                ChartImage(chart, "SecondAnimal", new Vector2(96f, 96f), new Vector2(x + 48f, 18f), outfit.secondAnimal, Color.white);
                ChartImage(chart, "CardColor", new Vector2(160f, 20f), new Vector2(x, -50f), null, art.CardColor(outfit.preference));
            }
            return chart;
        }

        static void ChartImage(RectTransform parent, string name, Vector2 size, Vector2 position, Sprite sprite, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.raycastTarget = false;
            image.preserveAspect = sprite != null;
            image.sprite = sprite;
            image.color = color;
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = position;
        }

        public void HideAll()
        {
            _continueArmed = false;
            ShowOutfitChart(false);
            if (_fullScreenContinueButton != null)
                _fullScreenContinueButton.gameObject.SetActive(false);
            if (panelRoot != null) panelRoot.SetActive(false);
            SetDim(false);
            Spotlight(null);
        }

        /// <summary>패널 없이 화면 아무 곳이나 누르면 다음으로 넘어가게 한다(설명 단계).</summary>
        public void ArmContinue(bool armed)
        {
            _continueArmed = armed;
            if (_fullScreenContinueButton == null) return;
            _fullScreenContinueButton.interactable = armed;
            _fullScreenContinueButton.gameObject.SetActive(armed);
        }

        public void SetSkipVisible(bool visible)
        {
            if (skipButton != null) skipButton.gameObject.SetActive(visible);
        }

        // ---------------- 내부 ----------------

        void RequestContinue()
        {
            if (!_continueArmed) return;

            // 한 클릭으로 두 단계가 연속 진행되는 것을 막는다.
            _continueArmed = false;
            if (continueButton != null) continueButton.interactable = false;
            if (_fullScreenContinueButton != null)
                _fullScreenContinueButton.gameObject.SetActive(false);
            ContinueClicked?.Invoke();
        }

        void EnsureFullScreenContinueButton()
        {
            if (_fullScreenContinueButton != null) return;

            var go = new GameObject(
                "TutorialFullScreenContinue",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button));
            go.transform.SetParent(transform, false);
            go.transform.SetAsFirstSibling();

            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var image = go.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = true;

            _fullScreenContinueButton = go.GetComponent<Button>();
            _fullScreenContinueButton.transition = Selectable.Transition.None;
            go.SetActive(false);
        }

        // 특별 관객은 자리를 옮길 때 정렬 순서를 다시 정한다. 주인이 바꾼 값을 새 원래 값으로 삼아 다시 띄운다.
        void KeepBoosted()
        {
            ApplyLift();
            for (int i = 0; i < _boosted.Count; i++)
            {
                var (sr, order) = _boosted[i];
                if (sr == null || sr.sortingOrder == order + BoostOffset) continue;
                _boosted[i] = (sr, sr.sortingOrder);
                sr.sortingOrder += BoostOffset;
            }
            for (int i = 0; i < _boostedGroups.Count; i++)
            {
                var (group, order) = _boostedGroups[i];
                if (group == null || group.sortingOrder == order + BoostOffset) continue;
                _boostedGroups[i] = (group, group.sortingOrder);
                group.sortingOrder += BoostOffset;
            }
        }

        // 관객 쪽 코드는 블록을 읽어 자기 값만 바꿔 쓰므로(Get→Set) 여기서 넣은 값이 유지된다. 매 프레임 다시 넣어 확실히 한다.
        void ApplyLift()
        {
            float strength = DimStrength > 0f ? Mathf.Clamp01(_dimCurrent / DimStrength) : 0f;
            SetLift(_fanUnlit * strength, _fanBrighten * strength);
        }

        void SetLift(float unlit, float brighten)
        {
            if (_lifted.Count == 0) return;
            if (_liftBlock == null) _liftBlock = new MaterialPropertyBlock();
            for (int i = _lifted.Count - 1; i >= 0; i--)
            {
                SpriteRenderer sr = _lifted[i];
                if (sr == null) { _lifted.RemoveAt(i); continue; }
                sr.GetPropertyBlock(_liftBlock);
                _liftBlock.SetFloat(SpotlightUnlitId, unlit);
                _liftBlock.SetFloat(SpotlightBrightenId, brighten);
                sr.SetPropertyBlock(_liftBlock);
            }
        }

        void RestoreBoosted()
        {
            SetLift(0f, 0f);
            _lifted.Clear();
            for (int i = 0; i < _boosted.Count; i++)
                if (_boosted[i].renderer != null)
                    _boosted[i].renderer.sortingOrder = _boosted[i].order;
            _boosted.Clear();
            for (int i = 0; i < _boostedGroups.Count; i++)
                if (_boostedGroups[i].group != null)
                    _boostedGroups[i].group.sortingOrder = _boostedGroups[i].order;
            _boostedGroups.Clear();
        }

        // 밝힌 관객마다 몸통 뒤에 둥근 빛무리. 딤 바로 위·끌어올린 관객 아래라 '조명 받은 자리'처럼 보인다.
        void UpdateHalos()
        {
            int used = 0;
            float strength = DimStrength > 0f ? Mathf.Clamp01(_dimCurrent / DimStrength) : 0f;
            Vector2 ps = ParentScale();
            float sx = ps.x, sy = ps.y;
            if (strength > 0.01f)
            {
                for (int i = 0; i < _haloActors.Count; i++)
                {
                    AudienceMemberActor actor = _haloActors[i];
                    if (actor == null || !actor.isActiveAndEnabled) continue;
                    SpriteRenderer body = actor.CharacterRenderer;
                    if (body == null) continue;
                    while (_halos.Count <= used) _halos.Add(CreateHalo());
                    SpriteRenderer halo = _halos[used++];
                    Bounds bounds = body.bounds;
                    halo.transform.position = new Vector3(bounds.center.x, bounds.center.y, 0f);
                    float diameter = bounds.size.y * _haloScale;
                    halo.transform.localScale = new Vector3(diameter / sx, diameter / sy, 1f);
                    Color color = _haloColor;
                    color.a *= strength;
                    halo.color = color;
                    halo.enabled = true;
                }
            }
            for (int i = used; i < _halos.Count; i++)
                if (_halos[i] != null) _halos[i].enabled = false;
        }

        SpriteRenderer CreateHalo()
        {
            var go = new GameObject("TutorialFanHalo");
            go.transform.SetParent(transform, false);
            var halo = go.AddComponent<SpriteRenderer>();
            if (s_radial == null) s_radial = CreateRadialSprite();
            halo.sprite = s_radial;
            halo.sortingOrder = DimOrder + 1;
            halo.enabled = false;
            return halo;
        }

        void EnsureDim()
        {
            if (_dim != null) return;
            var go = new GameObject("TutorialDim");
            go.transform.SetParent(transform, false);
            _dim = go.AddComponent<SpriteRenderer>();
            _dim.sprite = CreateSolidSprite();
            _dim.sortingOrder = DimOrder;
            _dim.enabled = false;
        }

        void EnsureGlow()
        {
            if (_glow != null) return;
            var go = new GameObject("TutorialGlow");
            go.transform.SetParent(transform, false);
            _glow = go.AddComponent<SpriteRenderer>();
            _glow.sprite = CreateRadialSprite();
            _glow.color = chillGlowColor; // Spotlight() 호출 시 대상 성향 색으로 바뀐다
            _glow.sortingOrder = DimOrder + 1; // 딤 바로 위, 부스트된 관객 아래
            _glow.enabled = false;
        }

        void FitDimToCamera()
        {
            var cam = Camera.main;
            if (cam == null || !cam.orthographic) return;

            float h = cam.orthographicSize * 2f * 1.2f; // 흔들림 여유
            float w = h * cam.aspect * 1.2f;
            Vector3 c = cam.transform.position;
            Vector2 ps = ParentScale();
            _dim.transform.position = new Vector3(c.x, c.y, 0f);
            _dim.transform.localScale = new Vector3(w / ps.x, h / ps.y, 1f);
        }

        // 딤·빛무리·글로우는 이 오브젝트(캔버스) 아래라 화면 크기에 따라 배율이 바뀐다
        // (기준 1920×1080, 웹 기본 960×540이면 0.5). 월드 크기를 그대로 쓰려면 부모 배율로 나눈다.
        Vector2 ParentScale()
        {
            Vector3 s = transform.lossyScale;
            return new Vector2(Mathf.Abs(s.x) > 1e-5f ? s.x : 1f, Mathf.Abs(s.y) > 1e-5f ? s.y : 1f);
        }

        static Sprite CreateSolidSprite()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var pixels = new Color32[4];
            for (int i = 0; i < 4; i++) pixels[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(pixels);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        }

        static Sprite CreateRadialSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                byte a = (byte)(255f * Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d));
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            titleFontSize = Mathf.Max(10, titleFontSize);
            titleMinFontSize = Mathf.Clamp(titleMinFontSize, 10, titleFontSize);
            bodyFontSize = Mathf.Max(10, bodyFontSize);
            bodyMinFontSize = Mathf.Clamp(bodyMinFontSize, 10, bodyFontSize);
            continueFontSize = Mathf.Max(10, continueFontSize);
        }
#endif
    }
}
