using System.Collections.Generic;
using System.Text.RegularExpressions;
using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 튜토리얼 무대 보조. 화살표가 자리를 가리키고, 너구리 발이 동작을 한 번 시연하고,
    /// 관객 옆과 카드 위의 같은 아이콘이 같은 박자로 뛰어 둘을 잇는다. 입력은 받지 않는다.
    /// 자막은 굵고 크게, 핵심어는 *별표* 로 노랗게, 아이콘은 {calm} {hot} {mark} {like} {meh} {dislike} {dot} {ring} 로 넣는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialDragGuideUI : MonoBehaviour
    {
        public enum Cue { FirstCard, Discovered, Outfit, Mood, Inspect, Preview, PreviewPlay, Heat, Meter, Fever, Special, Caption }

        const float MatchLiftScale = 1.07f;
        const float ChipSize = 40f;
        const float MoodMarkSize = 50f;
        const float GaugeSize = 64f;
        const float FaceSize = 66f;
        const float WobbleSeconds = 0.36f;
        const float DemoLoop = 2.3f;
        const float HoldLoop = 3.2f;
        const float DragRise = 150f;
        const int CaptionFontSize = 36;
        const int TagFontSize = 28;
        const int PromptFontSize = 26;
        const float QuietAlpha = 0.45f;
        const float OutfitFanSeconds = 3f;   // 옷 읽기: 화살표가 표적 관객에 머무는 시간(살펴보면 바로 넘어간다)
        const float OutfitTravelSeconds = .45f;
        const float OutfitFlashSeconds = 1.2f;
        static readonly Color HighlightColor = new Color32(0xFF, 0xD2, 0x4A, 0xFF);
        static readonly Regex Emphasis = new Regex(@"\*([^*]+)\*");

        struct Shot
        {
            public bool Arrow, Paw, Press, Ghost, Gauge, Reticle, Echo, Quiet;
            public int KeepMask; // Quiet 일 때 밝게 둘 손패 칸(비트)
            public float ArrowAngle, PawAngle, GaugeFill, GhostAlpha;
            public Vector2 ArrowPos, PawPos, GhostPos, GhostSize, GaugePos, ReticlePos, ReticleSize, EchoPos, EchoSize;
            public Vector2 Caption;
            public Sprite GhostSprite, ReticleSprite, EchoSprite;
        }

        struct Segment
        {
            public bool Icon;
            public string Text;
            public Sprite Sprite;
        }

        static Sprite s_ring, s_reticle, s_dot;
        readonly List<Image> _quietCards = new List<Image>();
        readonly List<Image> _marks = new List<Image>();
        readonly List<RectTransform> _liftedCards = new List<RectTransform>();
        readonly List<RectTransform> _liftedThisFrame = new List<RectTransform>();
        readonly List<Text> _captionTexts = new List<Text>();
        readonly List<Image> _captionIcons = new List<Image>();
        readonly List<Segment> _segments = new List<Segment>(8);
        readonly List<(Image plate, Text label)> _tags = new List<(Image, Text)>();
        readonly string[] _outfitLabels = new string[3];
        RectTransform _root, _plate;
        Canvas _canvas;
        Image _arrow, _paw, _ghost, _gaugeBack, _gaugeFill, _reticle, _badgeEcho;
        Text _prompt;
        Image _promptPlate;
        Font _font;
        Sprite _point, _tap;
        CardHandUI _hand;
        ComboTextUI _combo;
        Camera _worldCamera;
        AudienceRosterPresenter _presenter;
        AudiencePreferenceHoverConfig _colors;
        AudienceReactionPreview _preview;
        PerformanceFieldGuideArt _art;
        AudienceMemberActor _actor;
        AudienceId _actorId;
        Cue _cue;
        string _cardId;
        string _caption = string.Empty;
        CrowdPreference _outfitTarget;
        float _outfitFanAt, _outfitCardAt = -1f, _outfitFlashAt = -1f; // 옷 읽기 화살표: 관객을 가리킨 때, 카드로 넘어간 때, 이름표를 깜빡인 때
        bool _visible, _continuePrompt;
        float _clock;
        int _usedMarks, _usedTags, _moodBeat;

        RectTransform _wobbleCard;
        Quaternion _wobbleRest;
        float _wobbleAt;

        // 화면 대비(대본 에셋 값). 쓰지 않는 카드 그림자와 밝힌 카드 뒤 빛무리.
        float _quietShade = QuietAlpha;
        Color _backlightColor = new Color(1f, 0.86f, 0.45f, 0.5f);
        float _backlightScale = 1.6f;
        float _backlightFade;
        TutorialOverlayUI _overlay;
        AudiencePreferenceHoverController _hover;
        Canvas _handCanvas;
        Transform _backlightRoot;
        readonly List<SpriteRenderer> _backlights = new List<SpriteRenderer>(4);
        readonly Vector3[] _corners = new Vector3[4];
        static Sprite s_glow;

        /// <summary>[검증용] 지금 켜진 카드 빛무리 수.</summary>
        public int BacklightCount
        {
            get
            {
                int count = 0;
                foreach (var light in _backlights) if (light != null && light.enabled) count++;
                return count;
            }
        }

        /// <summary>
        /// 리허설 화면 대비. 이번 단계에 쓰지 않는 카드를 덮는 그림자 진하기와,
        /// 월드가 어두운 동안 밝힌 카드 뒤에 까는 빛무리 색·크기.
        /// </summary>
        public void SetContrast(float quietShade, Color backlight, float backlightScale)
        {
            _quietShade = Mathf.Clamp01(quietShade);
            _backlightColor = backlight;
            _backlightScale = Mathf.Max(1f, backlightScale);
        }

        /// <summary>[검증용] 지금 띄운 카드 수.</summary>
        public int LiftedCardCount => _liftedCards.Count;

        /// <summary>[검증용] 지금 자막(마크업 그대로).</summary>
        public string Caption => _caption;

        /// <summary>cardId 가 있으면 그 카드를 중심으로 시연한다. 없으면 첫 카드(저격 안내는 첫 저격 카드).</summary>
        public void ShowCue(TutorialOverlayUI overlay, Cue cue, string caption,
            AudienceMemberActor actor = null, string cardId = null)
        {
            if (_root == null) Build(overlay);
            if (_root == null) return;
            _overlay = overlay;
            ClearLift();
            ClearQuietCards();
            _cue = cue;
            _actor = actor;
            _actorId = actor != null ? actor.BoundId : default;
            _cardId = cardId;
            _moodBeat = 0;
            _continuePrompt = false;
            _clock = 0f;
            _outfitFanAt = 0f;
            _outfitCardAt = -1f;
            _outfitFlashAt = -1f;
            SetCaptionText(caption);
            _root.SetAsLastSibling();
            _visible = true;
            Render();
        }

        public void ShowSpecial(TutorialOverlayUI overlay, string caption) => ShowCue(overlay, Cue.Special, caption);

        /// <summary>같은 단계 안에서 자막만 바꾼다(피버 남은 장수 등).</summary>
        public void SetCaption(string caption)
        {
            if (_root == null) return;
            SetCaptionText(caption);
            if (_visible) Render();
        }

        /// <summary>옷 읽기 단계에서 깜빡일 성향.</summary>
        public void SetOutfitTarget(CrowdPreference target)
        {
            _outfitTarget = target;
            if (_visible) Render();
        }

        /// <summary>옷 읽기 단계에서 다른 카드를 냈을 때: 화살표를 표적 관객에게 되돌리고 그 이름표를 크게 깜빡인다.</summary>
        public void RemindOutfit()
        {
            if (_cue != Cue.Outfit) return;
            _outfitFanAt = _outfitFlashAt = _clock;
            _outfitCardAt = -1f;
            if (_visible) Render();
        }

        public void RefreshPrompt()
        {
            if (!_prompt || !_promptPlate) return;
            _prompt.text = GameLanguage.Pick("클릭해서 계속", "Click to continue");
            _prompt.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, _prompt.preferredWidth + 20f);
            _promptPlate.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, _prompt.preferredWidth + 50f);
        }

        /// <summary>옷 읽기 단계에서 관객 머리 위에 붙일 옷 이름(성향 순서: Chill, Singalong, Mosh).</summary>
        public void SetOutfitLabels(string chill, string singalong, string mosh)
        {
            _outfitLabels[(int)CrowdPreference.Chill] = chill;
            _outfitLabels[(int)CrowdPreference.Singalong] = singalong;
            _outfitLabels[(int)CrowdPreference.Mosh] = mosh;
        }

        /// <summary>몰입 상태 단계의 박자: 0 잔잔한 관객, 1 신난 관객, 2 모두.</summary>
        public void SetMoodBeat(int beat)
        {
            _moodBeat = Mathf.Clamp(beat, 0, 2);
            _clock = 0f;
            if (_visible) Render();
        }

        /// <summary>자막 아래 '클릭해서 계속' 안내.</summary>
        public void SetContinuePrompt(bool on)
        {
            _continuePrompt = on;
            if (_visible) Render();
        }

        /// <summary>지금은 낼 수 없는 카드를 짧게 흔든다.</summary>
        public void Wobble(int handIndex)
        {
            if (_hand == null) _hand = FindFirstObjectByType<CardHandUI>();
            var view = _hand != null ? _hand.GetView(handIndex) : null;
            if (view == null) return;
            EndWobble();
            _wobbleCard = (RectTransform)view.transform;
            _wobbleRest = _wobbleCard.localRotation;
            _wobbleAt = Time.unscaledTime;
        }

        internal static int OpeningResponse(CardDefinition card)
        {
            if (card == null || card.Role == CardRole.Utility || card.AudienceReaction == null || card.IsEncoreFever ||
                CardUseRestriction.IsBlocked(card) || !CardSystem.HasInstance || CardSystem.Instance.Config == null ||
                !AudienceRosterSystem.HasInstance) return int.MinValue;
            // 실제 판정과 같은 공용 계산(증강 보너스·성향별 음수 하한 포함)을 쓴다.
            int score = 0;
            foreach (var fan in AudienceRosterSystem.Instance.Members)
                if (CardSystem.Instance.TryPreviewAudienceReaction(card, fan, out var reaction))
                    score += reaction.Value;
            return score;
        }

        // ---------------- 생성 ----------------

        void Build(TutorialOverlayUI overlay)
        {
            var parentCanvas = overlay.GetComponentInParent<Canvas>();
            if (parentCanvas == null) return;
            _canvas = parentCanvas.rootCanvas;
            _font = overlay.GuideFont;
            _root = new GameObject("TutorialStagehand", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _root.SetParent(_canvas.transform, false);
            _root.anchorMin = Vector2.zero; _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;
            var group = _root.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            _ghost = Graphic("GhostCard", Vector2.zero);
            _ghost.preserveAspect = true;
            _ghost.enabled = false;
            _reticle = Graphic("SniperReticle", Vector2.one * 120f);
            _reticle.preserveAspect = true;
            _reticle.enabled = false;
            _badgeEcho = Graphic("SniperBadgeEcho", Vector2.one * 54f);
            _badgeEcho.preserveAspect = true;
            _badgeEcho.enabled = false;
            _gaugeBack = Graphic("PreviewGaugeBack", Vector2.one * GaugeSize);
            _gaugeBack.sprite = Ring();
            _gaugeBack.color = new Color(0f, 0f, 0f, 0.55f);
            _gaugeFill = Graphic("PreviewGauge", Vector2.one * GaugeSize);
            _gaugeFill.sprite = Ring();
            _gaugeFill.type = Image.Type.Filled;
            _gaugeFill.fillMethod = Image.FillMethod.Radial360;
            _gaugeFill.fillOrigin = (int)Image.Origin360.Top;
            _gaugeFill.fillClockwise = true;
            _gaugeFill.color = HighlightColor;
            _gaugeBack.enabled = _gaugeFill.enabled = false;
            _arrow = Graphic("GoArrow", new Vector2(69, 38));
            _arrow.sprite = Resources.Load<Sprite>("TutorialGuide/GoArrow");
            _arrow.preserveAspect = true;
            _point = Resources.Load<Sprite>("TutorialGuide/PawPoint");
            _tap = Resources.Load<Sprite>("TutorialGuide/PawTap");
            _paw = Graphic("RaccoonPaw", new Vector2(87, 44));
            _paw.preserveAspect = true;
            _paw.rectTransform.pivot = new Vector2(0, .54f);
            var plate = Graphic("HintPlate", new Vector2(360, 60));
            RoadKit.Skin(plate,"T01",2);
            _plate = plate.rectTransform;
            _prompt = NewText("ContinuePrompt", _root, PromptFontSize);
            _prompt.alignment = TextAnchor.MiddleCenter;
            _prompt.color = HighlightColor;
            _prompt.text = GameLanguage.Pick("클릭해서 계속", "Click to continue");
            _prompt.rectTransform.sizeDelta = new Vector2(_prompt.preferredWidth + 20f, PromptFontSize * 1.6f);
            _prompt.enabled = false;
            _promptPlate=RoadKit.Add(_root,"T04",_prompt.preferredWidth+50,48,0,0,2);
            _promptPlate.enabled=false;
            _hand = FindFirstObjectByType<CardHandUI>();
            _combo = FindFirstObjectByType<ComboTextUI>();
            _presenter = FindFirstObjectByType<AudienceRosterPresenter>();
            _preview = FindFirstObjectByType<AudienceReactionPreview>();
            _hover = FindFirstObjectByType<AudiencePreferenceHoverController>();
            _colors = _hover != null ? _hover.Config : null;
            var handCanvas = _hand != null ? _hand.GetComponentInParent<Canvas>() : null;
            _handCanvas = handCanvas != null ? handCanvas.rootCanvas : null;
            _art = PerformanceFieldGuideArt.Load();
            _worldCamera = Camera.main;
        }

        Image Graphic(string label, Vector2 size)
        {
            var image = new GameObject(label, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(_root, false); image.raycastTarget = false;
            image.rectTransform.sizeDelta = size;
            return image;
        }

        // 굵고 큰 글씨 + 어두운 외곽선. 단계 안내는 모두 이 글씨를 쓴다.
        Text NewText(string label, Transform parent, int size)
        {
            var text = new GameObject(label, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.font = _font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.supportRichText = true;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.color = new Color32(255, 244, 214, 255);
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.05f, 0.03f, 0.07f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        static Sprite Ring()
        {
            if (s_ring != null) return s_ring;
            s_ring = Disc(0.70f, 0.96f);
            return s_ring;
        }

        static Sprite Dot()
        {
            if (s_dot != null) return s_dot;
            s_dot = Disc(0f, 0.9f);
            return s_dot;
        }

        static Sprite Disc(float inner, float outer)
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                float a = (inner <= 0f ? 1f : Mathf.Clamp01((d - inner) * half)) * Mathf.Clamp01((outer - d) * half);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * a));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // 저격 배지와 같은 그림말(흰 고리 + 십자 + 검은 테두리)이지만 속이 비어 관객이 그대로 보인다.
        internal static Sprite Reticle()
        {
            if (s_reticle != null) return s_reticle;
            const int size = 48;
            const float c = size * 0.5f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color32[size * size];
            var white = new Color32(255, 255, 255, 255);
            var ink = new Color32(12, 10, 16, 255);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - c), dy = Mathf.Abs(y + 0.5f - c);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                bool ring = d >= 19f && d < 22f;
                bool ringEdge = d >= 17.5f && d < 23.5f;
                bool tick = (dx < 1.5f || dy < 1.5f) && d >= 10f && d < 23.5f;
                bool tickEdge = (dx < 2.5f || dy < 2.5f) && d >= 9f && d < 24.5f;
                pixels[y * size + x] = ring || tick ? white : ringEdge || tickEdge ? ink : default;
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            s_reticle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            s_reticle.hideFlags = HideFlags.HideAndDontSave;
            return s_reticle;
        }

        // ---------------- 자막 ----------------

        void SetCaptionText(string caption)
        {
            _caption = caption ?? string.Empty;
            LayoutCaption();
        }

        Sprite IconFor(string key)
        {
            switch (key)
            {
                case "calm": return MoodSprite(AudienceEngagementStage.Calm);
                case "hot": return MoodSprite(AudienceEngagementStage.Excited);
                case "mark": return _preview != null ? _preview.KnownMarkSprite : null;
                case "like": return _preview != null && _preview.Config != null ? _preview.Config.SpriteFor(1) : null;
                case "meh": return _preview != null && _preview.Config != null ? _preview.Config.SpriteFor(0) : null;
                case "dislike": return _preview != null && _preview.Config != null ? _preview.Config.SpriteFor(-1) : null;
                case "dot": return Dot();
                case "ring": return Ring();
                default: return null;
            }
        }

        void ParseLine(string line)
        {
            _segments.Clear();
            int i = 0;
            while (i < line.Length)
            {
                int open = line.IndexOf('{', i);
                int close = open >= 0 ? line.IndexOf('}', open) : -1;
                if (open < 0 || close < 0)
                {
                    _segments.Add(new Segment { Text = line.Substring(i) });
                    break;
                }
                if (open > i) _segments.Add(new Segment { Text = line.Substring(i, open - i) });
                Sprite icon = IconFor(line.Substring(open + 1, close - open - 1));
                _segments.Add(icon != null
                    ? new Segment { Icon = true, Sprite = icon }
                    : new Segment { Text = line.Substring(open, close - open + 1) });
                i = close + 1;
            }
        }

        // 줄마다 글 조각과 아이콘을 가운데 정렬로 늘어놓는다. 판 크기는 가장 긴 줄에 맞춘다.
        string[] WrappedLines()
        {
            var result=new List<string>();
            var probe=CaptionText(0);
            float limit=Mathf.Min(1120,_root.rect.width-64)-56;
            if(limit<264)limit=1064;
            foreach(var source in _caption.Split('\n'))
            {
                string line="";
                // Keep each emphasis span and inline pictogram with its adjacent word.
                foreach(System.Text.RegularExpressions.Match part in System.Text.RegularExpressions.Regex.Matches(source,
                    @"(?:\{[^}]+\}\s*)*(?:\*[^*]+\*|[^\s*{]+|\S)\s*"))
                {
                    string candidate=line+part.Value;
                    ParseLine(candidate);
                    float width=0;
                    foreach(var seg in _segments)
                    {
                        if(seg.Icon)width+=CaptionFontSize*1.3f+12;
                        else {probe.text=Emphasis.Replace(seg.Text??"","$1");width+=probe.preferredWidth;}
                    }
                    if(width>limit && line.Length!=0) {result.Add(line.Trim());line=part.Value;}
                    else line=candidate;
                }
                result.Add(line.Trim());
            }
            return result.ToArray();
        }

        void LayoutCaption()
        {
            int usedTexts = 0, usedIcons = 0;
            string[] lines=WrappedLines();
            float lineHeight = CaptionFontSize * 1.5f;
            float iconSize = CaptionFontSize * 1.3f;
            float iconGap = 6f;
            float widest = 0f;
            int firstText = 0, firstIcon = 0;
            var widths = new float[lines.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                usedTexts = firstText;
                usedIcons = firstIcon;
                for (int l = 0; l < lines.Length; l++)
                {
                    ParseLine(lines[l]);
                    float x = pass == 0 ? 0f : -widths[l] * 0.5f;
                    float y = (lines.Length - 1) * lineHeight * 0.5f - l * lineHeight;
                    foreach (var seg in _segments)
                    {
                        if (seg.Icon)
                        {
                            if (pass == 1)
                            {
                                Image icon = CaptionIcon(usedIcons);
                                icon.sprite = seg.Sprite;
                                icon.rectTransform.sizeDelta = Vector2.one * iconSize;
                                icon.rectTransform.anchoredPosition = new Vector2(x + iconGap + iconSize * 0.5f, y);
                                icon.enabled = true;
                            }
                            usedIcons++;
                            x += iconSize + iconGap * 2f;
                            continue;
                        }
                        if (string.IsNullOrEmpty(seg.Text)) continue;
                        Text text = CaptionText(usedTexts++);
                        text.text = Emphasis.Replace(seg.Text,
                            $"<color=#{ColorUtility.ToHtmlStringRGB(HighlightColor)}>$1</color>");
                        float width = text.preferredWidth;
                        if (pass == 1)
                        {
                            text.rectTransform.sizeDelta = new Vector2(width + 4f, lineHeight);
                            text.rectTransform.anchoredPosition = new Vector2(x, y);
                            text.enabled = true;
                        }
                        x += width;
                    }
                    if (pass == 0) { widths[l] = x; widest = Mathf.Max(widest, x); }
                }
            }
            for (int i = usedTexts; i < _captionTexts.Count; i++) _captionTexts[i].enabled = false;
            for (int i = usedIcons; i < _captionIcons.Count; i++) _captionIcons[i].enabled = false;
            bool any = widest > 0f;
            _plate.gameObject.SetActive(any);
            if (any)
            {
                float maxWidth=Mathf.Max(320,Mathf.Min(1120,_root.rect.width-64));
                _plate.sizeDelta=new Vector2(Mathf.Clamp(widest+56,320,maxWidth),lines.Length*lineHeight+22);
            }
        }

        Text CaptionText(int index)
        {
            while (_captionTexts.Count <= index)
            {
                Text text = NewText("CaptionText", _plate, CaptionFontSize);
                text.rectTransform.pivot = new Vector2(0f, 0.5f);
                _captionTexts.Add(text);
            }
            return _captionTexts[index];
        }

        Image CaptionIcon(int index)
        {
            while (_captionIcons.Count <= index)
            {
                var icon = new GameObject("CaptionIcon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.transform.SetParent(_plate, false);
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                _captionIcons.Add(icon);
            }
            return _captionIcons[index];
        }

        // ---------------- 좌표 ----------------

        Vector2 ScreenLocal(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screen,
                _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera, out var p);
            return p;
        }
        Vector2 UiLocal(RectTransform rect, Vector3 world)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            return ScreenLocal(RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, world));
        }
        Vector2 OnRect(RectTransform rect, float x, float y) =>
            UiLocal(rect, rect.TransformPoint(rect.rect.min + Vector2.Scale(rect.rect.size, new Vector2(x, y))));
        Vector2 SizeOf(RectTransform rect)
        {
            Vector2 a = OnRect(rect, 0, 0), z = OnRect(rect, 1, 1);
            return new Vector2(Mathf.Abs(z.x - a.x), Mathf.Abs(z.y - a.y));
        }
        Vector2 Inside(Vector2 p, Vector2 padding)
        {
            Vector2 half = Vector2.Max(Vector2.zero, _root.rect.size * .5f - padding);
            return new Vector2(Mathf.Clamp(p.x, -half.x, half.x), Mathf.Clamp(p.y, -half.y, half.y));
        }
        Vector2 World(Vector3 world) => ScreenLocal(_worldCamera.WorldToScreenPoint(world));
        bool TryFan(AudienceId id, out AudienceMemberActor actor)
        {
            actor = null;
            return _presenter != null && _presenter.TryGetActor(id, out actor) && actor != null &&
                   actor.IsBound && actor.gameObject.activeInHierarchy;
        }
        // 관객 몸통 오른쪽 옆.
        Vector2 FanSide(AudienceMemberActor actor, float gap)
        {
            var body = actor.CharacterRenderer;
            Vector3 world = body != null
                ? new Vector3(body.bounds.max.x, body.bounds.center.y, body.bounds.center.z)
                : (Vector3)actor.PreferenceHoverCenter;
            return World(world) + new Vector2(gap, 0f);
        }
        // 머리 위(반응 숫자가 뜨는 자리).
        Vector2 Head(AudienceMemberActor actor) =>
            actor.ReactionPopup != null
                ? World(actor.ReactionPopup.RestWorldPosition)
                : World(actor.PreferenceHoverCenter) + new Vector2(0f, 90f);
        // 발밑 바로 아래에 자막 판 위쪽이 오도록.
        Vector2 BelowFan(AudienceMemberActor actor)
        {
            var body = actor.CharacterRenderer;
            Vector2 feet = body != null
                ? World(new Vector3(body.bounds.center.x, body.bounds.min.y, body.bounds.center.z))
                : World(actor.PreferenceHoverCenter) - new Vector2(0f, 60f);
            return feet - new Vector2(0f, 26f + _plate.sizeDelta.y * .5f);
        }
        // 손패 위쪽 가장자리(호버로 커진 크기는 빼고) 바로 위에 자막 판 아래쪽이 오도록.
        Vector2 AboveHand(float gap)
        {
            float top = float.MinValue;
            for (int i = 0; CardSystem.HasInstance && i < CardSystem.Instance.HandCount; i++)
            {
                var rect = CardRect(i);
                if (rect == null || rect.parent == null) continue;
                var drag = rect.GetComponent<CardDragHandler>();
                if (drag != null && drag.IsDragging) continue;
                Vector3 world = rect.parent.TransformPoint(rect.localPosition + new Vector3(0f, rect.rect.yMax, 0f));
                top = Mathf.Max(top, UiLocal(rect, world).y);
            }
            if (top == float.MinValue) top = -_root.rect.height * .25f;
            return new Vector2(0f, top + gap + _plate.sizeDelta.y * .5f);
        }

        // ---------------- 손패 ----------------

        int FocusIndex()
        {
            if (!CardSystem.HasInstance) return -1;
            var cards = CardSystem.Instance;
            for (int i = 0; i < cards.HandCount; i++)
            {
                var card = cards.GetCard(i);
                if (card == null) continue;
                if (_cardId != null ? card.Id == _cardId : _cue != Cue.Special || card.Role == CardRole.Special) return i;
            }
            return _cardId == null && cards.HandCount > 0 ? 0 : -1;
        }

        RectTransform CardRect(int index)
        {
            var view = _hand != null ? _hand.GetView(index) : null;
            return view != null ? (RectTransform)view.transform : null;
        }

        // 카드 그림이 보여 주는 기분 아이콘을 그대로 쓴다. 손패에 없으면 공연 도감 아트로 대신한다.
        Sprite MoodSprite(AudienceEngagementStage mood)
        {
            for (int i = 0; _hand != null && CardSystem.HasInstance && i < CardSystem.Instance.HandCount; i++)
            {
                var view = _hand.GetView(i);
                var icon = view != null ? view.MoodIconImage : null;
                if (icon != null && CardSlotUI.TryGetTargetMood(CardSystem.Instance.GetCard(i), out var cardMood) &&
                    cardMood == mood) return icon.sprite;
            }
            if (_art == null) return null;
            return mood == AudienceEngagementStage.Calm ? _art.CalmMoodIcon : _art.ExcitedMoodIcon;
        }

        int MoodMask(AudienceEngagementStage mood)
        {
            int mask = 0;
            for (int i = 0; CardSystem.HasInstance && i < CardSystem.Instance.HandCount && i < 31; i++)
                if (CardSlotUI.TryGetTargetMood(CardSystem.Instance.GetCard(i), out var cardMood) && cardMood == mood)
                    mask |= 1 << i;
            return mask;
        }

        // 그 기분을 노리는 카드마다: 카드의 기분 아이콘 자리에 같은 아이콘을 겹쳐 함께 뛰게 하고, 필요하면 카드를 띄운다.
        void EchoCardMood(AudienceEngagementStage mood, Sprite sprite, float pulse, bool lift)
        {
            for (int i = 0; _hand != null && CardSystem.HasInstance && i < CardSystem.Instance.HandCount; i++)
            {
                var view = _hand.GetView(i);
                if (view == null || !CardSlotUI.TryGetTargetMood(CardSystem.Instance.GetCard(i), out var cardMood) ||
                    cardMood != mood) continue;
                var rect = (RectTransform)view.transform;
                if (lift) Lift(rect);
                var icon = view.MoodIconImage;
                Vector2 at = icon != null ? OnRect(icon.rectTransform, .5f, .5f) : OnRect(rect, .82f, .88f);
                float size = icon != null ? SizeOf(icon.rectTransform).y : 36f;
                // 카드 모서리의 작은 표시를 관객 옆 아이콘과 같은 박자로 크게 키워 짝을 보여 준다.
                Mark(sprite, Color.white, at, Mathf.Max(size, 28f) * (1.5f + .45f * pulse));
            }
        }

        void Lift(RectTransform rect)
        {
            var drag = rect.GetComponent<CardDragHandler>();
            // 호버·드래그 중인 카드는 손패 쪽 연출을 그대로 둔다.
            if (drag == null || (CardDragHandler.Current != drag && CardDragHandler.Hovered != drag))
                rect.localScale = Vector3.one * MatchLiftScale;
            _liftedThisFrame.Add(rect);
        }

        static void Unlift(RectTransform rect)
        {
            if (rect == null) return;
            var drag = rect.GetComponent<CardDragHandler>();
            if (drag != null && (CardDragHandler.Current == drag || CardDragHandler.Hovered == drag)) return;
            rect.localScale = Vector3.one;
        }

        void ClearLift()
        {
            foreach (var rect in _liftedCards) Unlift(rect);
            _liftedCards.Clear();
        }

        void ClearQuietCards() { foreach (var image in _quietCards) image.enabled = false; }

        // 지금 볼 카드(keepMask) 말고는 카드 모양 그대로 어둡게 덮는다.
        void QuietCards(int keepMask)
        {
            if (!CardSystem.HasInstance || _hand == null) return;
            int used = 0;
            for (int i = 0; i < CardSystem.Instance.HandCount; i++)
            {
                if (i < 31 && (keepMask & (1 << i)) != 0) continue;
                var view = _hand.GetView(i);
                var card = CardSystem.Instance.GetCard(i);
                if (view == null || card == null || card.Artwork == null) continue;
                if (used >= _quietCards.Count)
                {
                    var mask = Graphic("SoftCardShade", Vector2.zero);
                    mask.preserveAspect = true;
                    mask.transform.SetAsFirstSibling(); _quietCards.Add(mask);
                }
                var image = _quietCards[used++];
                image.color = new Color(0f, 0f, 0f, _quietShade);
                var rect = (RectTransform)view.transform;
                Vector2 a = OnRect(rect, 0, 0), z = OnRect(rect, 1, 1);
                image.sprite = card.Artwork; image.rectTransform.anchoredPosition = (a + z) * .5f;
                image.rectTransform.sizeDelta = new Vector2(Mathf.Abs(z.x - a.x), Mathf.Abs(z.y - a.y));
                image.enabled = true;
            }
            for (int i = used; i < _quietCards.Count; i++) _quietCards[i].enabled = false;
        }

        void Mark(Sprite sprite, Color color, Vector2 position, float size, float alpha = 1f)
        {
            if (sprite == null) return;
            while (_marks.Count <= _usedMarks)
            {
                var created = Graphic("TutorialMark", Vector2.one * ChipSize);
                created.preserveAspect = true;
                created.transform.SetSiblingIndex(_ghost.transform.GetSiblingIndex());
                _marks.Add(created);
            }
            var mark = _marks[_usedMarks++];
            mark.sprite = sprite;
            color.a *= alpha;
            mark.color = color;
            mark.rectTransform.sizeDelta = Vector2.one * size;
            mark.rectTransform.anchoredPosition = position;
            mark.enabled = true;
        }

        // 관객 머리 위 옷 이름표. 테두리는 그 성향 색.
        void Tag(string label, Color accent, Vector2 position, float scale = 1f)
        {
            if (string.IsNullOrEmpty(label)) return;
            while (_tags.Count <= _usedTags)
            {
                var plate = Graphic("OutfitTag", Vector2.zero);
                RoadKit.Skin(plate,"T05",2);
                plate.gameObject.AddComponent<Outline>().effectDistance=new Vector2(1,-1);
                plate.transform.SetSiblingIndex(_plate.GetSiblingIndex());
                Text text = NewText("Label", plate.transform, TagFontSize);
                text.alignment = TextAnchor.MiddleCenter;
                text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
                _tags.Add((plate, text));
            }
            var (tagPlate, tagText) = _tags[_usedTags++];
            tagText.text = label;
            tagPlate.GetComponent<Outline>().effectColor = accent;
            Vector2 size = new Vector2(tagText.preferredWidth + 26f, TagFontSize * 1.55f);
            tagPlate.rectTransform.sizeDelta = size;
            tagPlate.rectTransform.anchoredPosition = Inside(position + new Vector2(0f, size.y * .5f), size * .5f * scale);
            tagPlate.rectTransform.localScale = Vector3.one * scale;
            tagPlate.gameObject.SetActive(true);
        }

        // ---------------- 갱신 ----------------

        void LateUpdate()
        {
            UpdateWobble();
            if (!_visible) return;
            if (_cue == Cue.Fever && (!FeverSystem.HasInstance || !FeverSystem.Instance.IsActive))
            { Hide(); return; }
            if (GameManager.HasInstance && !GameManager.Instance.IsPlaying)
            { _root.gameObject.SetActive(false); UpdateBacklights(0); return; }
            _clock += Time.unscaledDeltaTime;
            Render();
        }

        void Render()
        {
            _root.gameObject.SetActive(true);
            _usedMarks = 0;
            _usedTags = 0;
            _liftedThisFrame.Clear();
            var s = new Shot { GhostAlpha = .55f };
            s.Caption = AboveHand(70f);
            int index = FocusIndex();
            RectTransform card = index >= 0 ? CardRect(index) : null;
            // 아이콘들이 같은 박자로 뛴다 (0~1)
            float pulse = .5f - .5f * Mathf.Cos(_clock * Mathf.PI * 2f / 1.1f);

            switch (_cue)
            {
                case Cue.FirstCard: PlayCard(ref s, card, index); break;
                case Cue.Discovered: Discovered(ref s); break;
                case Cue.Outfit: Outfit(ref s, card, index); break;
                case Cue.Mood: Mood(ref s, pulse); break;
                case Cue.Inspect: Inspect(ref s, pulse); break;
                case Cue.Preview: HoldDemo(ref s, card, index); break;
                case Cue.PreviewPlay: TapDemo(ref s, card, index); break;
                case Cue.Heat: Heat(ref s, card, pulse); break;
                case Cue.Meter: Meter(ref s); break;
                // 화살표는 게이지를 가리키고 글은 손패 위에 둔다: 게이지 옆에 두면 오른쪽 관객과 '알아냄' 도장을 덮는다.
                case Cue.Fever: Meter(ref s); s.Caption = AboveHand(60f); break;
                case Cue.Special: Special(ref s, card, index, pulse); break;
                // 저격 성공 배너(화면 위쪽)와 겹치지 않게 손패 바로 위에 둔다.
                case Cue.Caption: break;
            }

            for (int i = _usedMarks; i < _marks.Count; i++) _marks[i].enabled = false;
            for (int i = _usedTags; i < _tags.Count; i++) _tags[i].plate.gameObject.SetActive(false);
            for (int i = _liftedCards.Count - 1; i >= 0; i--)
                if (!_liftedThisFrame.Contains(_liftedCards[i])) Unlift(_liftedCards[i]);
            _liftedCards.Clear();
            _liftedCards.AddRange(_liftedThisFrame);

            bool dragging = CardDragHandler.Current != null;
            if (s.Quiet && !dragging) QuietCards(s.KeepMask);
            else ClearQuietCards();
            UpdateBacklights(dragging ? 0 : BacklightMask(s));

            _arrow.enabled = s.Arrow;
            if (s.Arrow)
            {
                Vector2 dir = Quaternion.Euler(0, 0, s.ArrowAngle) * Vector2.right;
                float nudge = Mathf.Round((1f - Mathf.Cos(_clock * 5.35f)) * 3f);
                _arrow.rectTransform.anchoredPosition = Inside(s.ArrowPos + dir * nudge, new Vector2(38, 36));
                _arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, s.ArrowAngle);
            }
            _paw.enabled = s.Paw;
            if (s.Paw)
            {
                _paw.sprite = s.Press ? _tap : _point;
                _paw.rectTransform.localRotation = Quaternion.Euler(0, 0, s.PawAngle);
                _paw.rectTransform.anchoredPosition = Inside(s.PawPos, new Vector2(87, 34));
            }
            _ghost.enabled = s.Ghost && s.GhostSprite != null;
            if (_ghost.enabled)
            {
                _ghost.sprite = s.GhostSprite;
                _ghost.color = new Color(1f, 1f, 1f, s.GhostAlpha);
                _ghost.rectTransform.sizeDelta = s.GhostSize;
                _ghost.rectTransform.anchoredPosition = s.GhostPos;
            }
            _gaugeBack.enabled = _gaugeFill.enabled = s.Gauge;
            if (s.Gauge)
            {
                _gaugeBack.rectTransform.anchoredPosition = _gaugeFill.rectTransform.anchoredPosition =
                    Inside(s.GaugePos, Vector2.one * GaugeSize);
                _gaugeFill.fillAmount = s.GaugeFill;
            }
            _reticle.enabled = s.Reticle && s.ReticleSprite != null;
            if (_reticle.enabled)
            {
                _reticle.sprite = s.ReticleSprite;
                _reticle.rectTransform.sizeDelta = s.ReticleSize;
                _reticle.rectTransform.anchoredPosition = s.ReticlePos;
            }
            _badgeEcho.enabled = s.Echo && s.EchoSprite != null;
            if (_badgeEcho.enabled)
            {
                _badgeEcho.sprite = s.EchoSprite;
                _badgeEcho.rectTransform.sizeDelta = s.EchoSize;
                _badgeEcho.rectTransform.anchoredPosition = s.EchoPos;
            }
            if (_plate.gameObject.activeSelf)
            {
                _plate.anchoredPosition = Inside(s.Caption, _plate.sizeDelta * .5f + new Vector2(6, 8));
                _plate.SetAsLastSibling();
            }
            _prompt.enabled = _continuePrompt;
            _promptPlate.enabled=_continuePrompt;
            if (_continuePrompt)
            {
                Vector2 under = _plate.gameObject.activeSelf
                    ? _plate.anchoredPosition - new Vector2(0f, _plate.sizeDelta.y * .5f + PromptFontSize)
                    : new Vector2(0f, -_root.rect.height * .2f);
                _prompt.rectTransform.anchoredPosition = Inside(under, _prompt.rectTransform.sizeDelta * .5f);
                Color c = HighlightColor;
                c.a = .55f + .45f * Mathf.Abs(Mathf.Sin(_clock * 2.6f));
                _prompt.color = c;
                _promptPlate.rectTransform.anchoredPosition=_prompt.rectTransform.anchoredPosition;
                _promptPlate.transform.SetAsLastSibling();
                _prompt.transform.SetAsLastSibling();
            }
        }

        // 카드를 곧게 위로 끌어올리는 시연. 화살표는 카드 왼쪽 위에서 위를 가리킨다.
        void PlayCard(ref Shot s, RectTransform card, int index)
        {
            if (card == null) return;
            s.Quiet = true;
            s.KeepMask = 1 << index;
            s.Arrow = true;
            s.ArrowAngle = 90f;
            s.ArrowPos = OnRect(card, 0f, 1f) + new Vector2(-34f, 18f);
            s.Caption = AboveHand(DragRise + 40f);
            if (CardDragHandler.Current != null || CardDragHandler.Pressed != null) return;
            float beat = _clock % DemoLoop;
            // 누르고(0~.3) → 곧게 끌어올리고(.3~1.1) → 놓으면 사라진다(1.1~1.5) → 쉰다
            float up = DragRise * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((beat - .3f) / .8f));
            Vector2 center = OnRect(card, .5f, .5f);
            s.Paw = beat < 1.5f;
            s.Press = beat > .12f && beat < 1.1f;
            s.PawAngle = 0f;
            s.PawPos = center + new Vector2(4f, up + (s.Press ? -4f : 2f));
            s.Ghost = beat > .3f && beat < 1.5f;
            s.GhostAlpha = beat < 1.1f ? .55f : .55f * (1f - (beat - 1.1f) / .4f);
            s.GhostPos = center + new Vector2(0f, up);
            s.GhostSize = SizeOf(card);
            var def = CardSystem.Instance.GetCard(index);
            s.GhostSprite = def != null ? def.Artwork : null;
        }

        // 방금 알아낸 관객 아래에 자막. 손패는 잠시 쉰다.
        void Discovered(ref Shot s)
        {
            s.Quiet = true;
            s.KeepMask = 0;
            if (_actor != null && _actor.BoundId.Equals(_actorId) && _actor.gameObject.activeInHierarchy)
                s.Caption = new Vector2(BelowFan(_actor).x, Mathf.Max(BelowFan(_actor).y, AboveHand(60f).y));
        }

        // 옷차림 = 좋아하는 색: 관객 머리 위에 옷 이름, 모든 관객 옆과 손패 위에 같은 색 칩. 표적 색만 깜빡인다.
        // 화살표는 ① 표적 관객 이름표 위에서 아래를 가리키다가 ② 그 관객을 살펴보면(또는 몇 초 뒤) 같은 색 카드로 한 번 넘어간다.
        // 낼 카드만 밝히고 나머지는 어둡게 둔다. 다른 카드를 내면 RemindOutfit 이 ①로 되돌리고 이름표를 깜빡인다.
        void Outfit(ref Shot s, RectTransform card, int index)
        {
            if (index >= 0 && index < 31) { s.Quiet = true; s.KeepMask = 1 << index; }
            AudienceMemberActor targetFan = null;
            float blink = .5f + .5f * Mathf.Sin(_clock * 9f);
            float flash = _outfitFlashAt >= 0f ? Mathf.Clamp01(1f - (_clock - _outfitFlashAt) / OutfitFlashSeconds) : 0f;
            float pop = flash * (.6f + .4f * blink);
            if (_colors != null && AudienceRosterSystem.HasInstance)
            {
                Sprite chip = _colors.ColorChip;
                foreach (var fan in AudienceRosterSystem.Instance.Members)
                {
                    if (!TryFan(fan.Id, out var actor)) continue;
                    bool target = fan.Preference == _outfitTarget;
                    if (target && targetFan == null) targetFan = actor;
                    Color color = _colors.GetColor(fan.Preference);
                    Tag(_outfitLabels[(int)fan.Preference], target ? Color.Lerp(color, HighlightColor, pop) : color,
                        Head(actor) + new Vector2(0f, 6f), target ? 1f + .3f * pop : 1f);
                    if (chip != null)
                        Mark(chip, color, FanSide(actor, 26f),
                            ChipSize * (target ? 1f + .18f * blink : 1f), target ? Mathf.Lerp(.35f, 1f, blink) : 1f);
                }
                for (int i = 0; chip != null && _hand != null && CardSystem.HasInstance && i < CardSystem.Instance.HandCount; i++)
                {
                    var def = CardSystem.Instance.GetCard(i);
                    var rect = CardRect(i);
                    if (def == null || rect == null || def.Role == CardRole.Utility) continue;
                    bool target = def.TargetPreference == _outfitTarget;
                    if (i == index) Lift(rect);
                    // 어둡게 덮인 카드의 칩은 반쯤만 보인다. 낼 카드의 칩이 관객 칩과 같은 박자로 뛴다.
                    float alpha = target ? Mathf.Lerp(.35f, 1f, blink) : s.Quiet && i != index ? .5f : 1f;
                    Mark(chip, _colors.GetColor(def.TargetPreference), OnRect(rect, .5f, 1f) + new Vector2(0f, 26f),
                        ChipSize * (target ? 1f + .18f * blink : 1f), alpha);
                }
            }
            s.Caption = AboveHand(60f);
            if (targetFan == null) return;
            float tagTop = TagFontSize * 1.55f * (1f + .3f * pop);
            Vector2 atFan = Head(targetFan) + new Vector2(0f, 6f + tagTop + 46f);
            if (card == null) { s.Arrow = true; s.ArrowAngle = -90f; s.ArrowPos = atFan; return; }
            if (_outfitCardAt < 0f && (_clock - _outfitFanAt >= OutfitFanSeconds ||
                                       (_hover != null && _hover.RevealedActor == targetFan)))
                _outfitCardAt = _clock;
            // 카드 쪽 화살표는 카드 옆(맨 오른쪽 카드면 오른쪽)에서 카드를 가리킨다. 위쪽은 자막과 칩 자리다.
            bool fromRight = CardSystem.Instance.HandCount > 1 && index == CardSystem.Instance.HandCount - 1;
            float cardAngle = fromRight ? 180f : 0f;
            Vector2 atCard = OnRect(card, fromRight ? 1f : 0f, .5f) + new Vector2(fromRight ? 46f : -46f, 0f);
            float travel = _outfitCardAt < 0f ? 0f
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_clock - _outfitCardAt) / OutfitTravelSeconds));
            s.Arrow = true;
            s.ArrowAngle = Mathf.LerpAngle(-90f, cardAngle, travel);
            s.ArrowPos = Vector2.Lerp(atFan, atCard, travel);
        }

        // 살펴보기 시연: 발이 관객 몸통에 올라가 머무르면 고리가 차오르고 그 관객의 기분 아이콘이 뜬다.
        // 한 번은 마우스 올리기(손가락), 한 번은 꾹 누르기(누른 발). 플레이어가 직접 살펴보면 시연을 멈춘다.
        void Inspect(ref Shot s, float pulse)
        {
            s.Quiet = true;
            s.KeepMask = 0;
            s.Caption = AboveHand(60f);
            if (_hover != null && _hover.RevealedActor != null) return;
            if (_actor == null || !_actor.BoundId.Equals(_actorId) || !_actor.gameObject.activeInHierarchy) return;
            var body = _actor.CharacterRenderer;
            Vector2 center = body != null ? World(body.bounds.center) : World(_actor.PreferenceHoverCenter);
            float loop = _clock % (HoldLoop * 2f);
            bool pressStyle = loop >= HoldLoop;
            float beat = loop % HoldLoop;
            float arrive = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(beat / .45f));
            bool resting = beat > .45f && beat < 2.5f;
            float fill = Mathf.Clamp01((beat - .5f) / .8f);
            s.Paw = beat < 2.9f;
            s.Press = pressStyle && resting;
            s.PawAngle = 12f;
            s.PawPos = Vector2.Lerp(center + new Vector2(150f, -60f), center, arrive) +
                       new Vector2(0f, s.Press ? -4f : 2f);
            s.Gauge = resting && fill < 1f;
            s.GaugePos = center;
            s.GaugeFill = fill;
            if (!resting || fill < 1f) return;
            var mood = _actor.Snapshot.Stage == AudienceEngagementStage.Excited
                ? AudienceEngagementStage.Excited
                : AudienceEngagementStage.Calm;
            float pop = Mathf.Clamp01((beat - 1.3f) / .18f);
            Mark(MoodSprite(mood), Color.white, FanSide(_actor, 34f),
                MoodMarkSize * (pop < 1f ? Mathf.Lerp(.3f, 1.2f, pop) : 1f + .15f * pulse), .9f);
        }

        // ---------------- 카드 빛무리 ----------------

        // 카드를 쓰는 단계에서 밝힌 카드(손패 칸 비트). 조용히 둔 단계면 KeepMask, 아니면 손패 전부.
        int BacklightMask(in Shot s)
        {
            switch (_cue)
            {
                case Cue.Discovered:
                case Cue.Inspect:
                case Cue.Meter:
                case Cue.Caption:
                    return 0;
                default:
                    return s.Quiet ? s.KeepMask : ~0;
            }
        }

        // 월드가 어두운 동안 밝힌 카드 뒤(딤 바로 위, UI 아래)에 둥근 사각 빛무리를 깐다. 카드가 '조명 받은 자리'처럼 보인다.
        void UpdateBacklights(int mask)
        {
            bool on = mask != 0 && _overlay != null && _overlay.IsWorldDimmed && _worldCamera != null &&
                      _hand != null && CardSystem.HasInstance && _backlightColor.a > 0.001f;
            _backlightFade = on ? Mathf.MoveTowards(_backlightFade, 1f, Time.unscaledDeltaTime * 4f) : 0f;
            int used = 0;
            if (on && _backlightFade > 0.001f)
            {
                Camera uiCamera = _handCanvas == null || _handCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                    ? null
                    : _handCanvas.worldCamera;
                float depth = _worldCamera.WorldToScreenPoint(Vector3.zero).z;
                for (int i = 0; i < CardSystem.Instance.HandCount && i < 31; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    var rect = CardRect(i);
                    if (rect == null || !rect.gameObject.activeInHierarchy) continue;
                    rect.GetWorldCorners(_corners);
                    Vector3 a = ToWorld(uiCamera, _corners[0], depth);
                    Vector3 b = ToWorld(uiCamera, _corners[1], depth);
                    Vector3 d = ToWorld(uiCamera, _corners[3], depth);
                    Vector3 across = d - a, up = b - a;
                    if (across.sqrMagnitude < 1e-6f || up.sqrMagnitude < 1e-6f) continue;
                    if (_backlightRoot == null) _backlightRoot = new GameObject("TutorialCardBacklights").transform;
                    while (_backlights.Count <= used) _backlights.Add(CreateBacklight());
                    var light = _backlights[used++];
                    Vector3 center = a + (across + up) * 0.5f;
                    light.transform.SetPositionAndRotation(new Vector3(center.x, center.y, 0f),
                        Quaternion.Euler(0f, 0f, Mathf.Atan2(across.y, across.x) * Mathf.Rad2Deg));
                    light.transform.localScale = new Vector3(across.magnitude * _backlightScale,
                        up.magnitude * _backlightScale, 1f);
                    Color color = _backlightColor;
                    color.a *= _backlightFade;
                    light.color = color;
                    light.enabled = true;
                }
            }
            for (int i = used; i < _backlights.Count; i++)
                if (_backlights[i] != null) _backlights[i].enabled = false;
        }

        Vector3 ToWorld(Camera uiCamera, Vector3 uiWorld, float depth)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(uiCamera, uiWorld);
            return _worldCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));
        }

        SpriteRenderer CreateBacklight()
        {
            var go = new GameObject("CardBacklight");
            go.transform.SetParent(_backlightRoot, false);
            var light = go.AddComponent<SpriteRenderer>();
            Material unlit = AudienceReactionPopup.UnlitIconMaterial;
            if (unlit != null) light.sharedMaterial = unlit;
            light.sprite = GlowFrame();
            light.sortingOrder = TutorialOverlayUI.DimOrder + 1;
            light.enabled = false;
            return light;
        }

        // 1x1 월드 단위 둥근 사각 빛. 가운데(카드가 덮는 곳)는 꽉 차고 바깥으로 부드럽게 사라진다.
        static Sprite GlowFrame()
        {
            if (s_glow != null) return s_glow;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = Mathf.Abs(x + 0.5f - half) / half, ny = Mathf.Abs(y + 0.5f - half) / half;
                float d = Mathf.Pow(nx * nx * nx * nx + ny * ny * ny * ny, 0.25f);
                float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * a));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            s_glow = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            s_glow.hideFlags = HideFlags.HideAndDontSave;
            return s_glow;
        }

        // 몰입 상태: ① 잔잔한 관객 + 물결 카드 ② 신난 관객 + 불꽃 카드 ③ 모두. 관객 옆과 카드의 같은 아이콘이 함께 뛴다.
        void Mood(ref Shot s, float pulse)
        {
            Sprite calm = MoodSprite(AudienceEngagementStage.Calm);
            Sprite hot = MoodSprite(AudienceEngagementStage.Excited);
            bool showCalm = _moodBeat != 1, showHot = _moodBeat != 0;
            Vector2 sum = Vector2.zero;
            int count = 0;
            if (AudienceRosterSystem.HasInstance)
            {
                foreach (var fan in AudienceRosterSystem.Instance.Members)
                {
                    bool excited = fan.Stage == AudienceEngagementStage.Excited;
                    if ((excited ? !showHot : !showCalm) || !TryFan(fan.Id, out var actor)) continue;
                    Sprite sprite = excited ? hot : calm;
                    if (sprite != null)
                        Mark(sprite, Color.white, FanSide(actor, 34f),
                            MoodMarkSize * (excited ? 1.3f : 1f) * (1f + .22f * pulse));
                    sum += BelowFan(actor);
                    count++;
                }
            }
            if (showCalm && calm != null) EchoCardMood(AudienceEngagementStage.Calm, calm, pulse, _moodBeat == 0);
            if (showHot && hot != null) EchoCardMood(AudienceEngagementStage.Excited, hot, pulse, _moodBeat == 1);
            s.Quiet = _moodBeat != 2;
            s.KeepMask = MoodMask(_moodBeat == 0 ? AudienceEngagementStage.Calm : AudienceEngagementStage.Excited);
            if (_moodBeat == 2 || count == 0) s.Caption = AboveHand(60f);
            // 관객 발밑 아래에 두되 손패를 덮지 않게 손패 위로 올린다.
            else s.Caption = new Vector2(sum.x / count, Mathf.Max(sum.y / count, AboveHand(60f).y));
        }

        // 꾹 누르기 시연: 발이 카드를 누른 채 머무르면 누른 자리에 고리가 차오르고, 알아낸 관객 머리 위에 얼굴이 뜬다.
        void HoldDemo(ref Shot s, RectTransform card, int index)
        {
            s.Caption = AboveHand(70f);
            if (card == null) return;
            s.Quiet = true;
            s.KeepMask = 1 << index;
            Vector2 press = OnRect(card, .5f, .55f);
            var held = CardDragHandler.Current ?? CardDragHandler.Pressed ?? CardDragHandler.Hovered;
            if (held != null)
            {
                // 플레이어가 직접 누르고 있다: 실제 대기 시간을 그대로 보여 준다.
                if (held.HandIndex != index) return;
                float progress = _preview != null ? _preview.HoldProgress : 1f;
                s.Gauge = progress < 1f;
                s.GaugePos = press;
                s.GaugeFill = progress;
                return;
            }
            float beat = _clock % HoldLoop;
            float arrive = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(beat / .45f));
            bool pressing = beat > .45f && beat < 2.5f;
            float fill = Mathf.Clamp01((beat - .5f) / .5f);
            s.Paw = beat < 2.9f;
            s.Press = false;
            s.PawAngle = 12f;
            s.PawPos = Vector2.Lerp(OnRect(card, 1f, 1f) + new Vector2(120f, 30f), press, arrive) +
                       new Vector2(0f, pressing ? -4f : 2f);
            s.Gauge = pressing;
            s.GaugePos = press;
            s.GaugeFill = fill;
            if (pressing && fill >= 1f) GhostFaces(index, Mathf.Clamp01((beat - 1f) / .18f));
        }

        void GhostFaces(int index, float pop)
        {
            if (_preview == null || _preview.Config == null || !CardSystem.HasInstance || !AudienceRosterSystem.HasInstance) return;
            var def = CardSystem.Instance.GetCard(index);
            if (def == null) return;
            float scale = pop < 1f ? Mathf.Lerp(.3f, 1.25f, pop) : 1f;
            foreach (var fan in AudienceRosterSystem.Instance.Members)
            {
                if (!_preview.IsKnown(fan.Id) || !TryFan(fan.Id, out var actor)) continue;
                if (!CardSystem.Instance.TryPreviewAudienceReaction(def, fan, out var reaction)) continue;
                Mark(_preview.Config.SpriteFor(reaction.Value), Color.white, Head(actor), FaceSize * scale, .9f);
            }
        }

        // 짧게 톡 누르는 시연. 화살표는 낼 카드를 가리킨다.
        void TapDemo(ref Shot s, RectTransform card, int index)
        {
            s.Caption = AboveHand(70f);
            if (card == null) return;
            s.Quiet = true;
            s.KeepMask = 1 << index;
            s.Arrow = true;
            s.ArrowAngle = 90f;
            s.ArrowPos = OnRect(card, 0f, 1f) + new Vector2(-34f, 18f);
            if (CardDragHandler.Current != null || CardDragHandler.Pressed != null) return;
            float beat = _clock % 1.6f;
            bool press = beat > .55f && beat < .72f;
            s.Paw = true;
            s.Press = press;
            s.PawAngle = 12f;
            s.PawPos = OnRect(card, .5f, .55f) + new Vector2(0f, press ? -4f : 8f);
        }

        // 달아오른 관객 옆 불꽃 + 손패의 불꽃 카드를 띄우고 같은 박자로 뛰게 한다.
        void Heat(ref Shot s, RectTransform card, float pulse)
        {
            Sprite flame = MoodSprite(AudienceEngagementStage.Excited);
            bool fanShown = _actor != null && _actor.BoundId.Equals(_actorId) && _actor.gameObject.activeInHierarchy;
            if (flame != null && fanShown)
                Mark(flame, Color.white, FanSide(_actor, 52f), MoodMarkSize * 1.6f * (1f + .2f * pulse));
            if (flame != null) EchoCardMood(AudienceEngagementStage.Excited, flame, pulse, true);
            // 불꽃 카드만 밝히고 나머지 카드는 어둡게 둔다.
            s.KeepMask = MoodMask(AudienceEngagementStage.Excited);
            s.Quiet = s.KeepMask != 0;
            if (fanShown) s.Caption = new Vector2(BelowFan(_actor).x, Mathf.Max(BelowFan(_actor).y, AboveHand(60f).y));
            if (card == null) return;
            s.Arrow = true;
            s.ArrowAngle = 90f;
            s.ArrowPos = OnRect(card, 0f, 1f) + new Vector2(-34f, 18f);
        }

        void Meter(ref Shot s)
        {
            if (_combo == null || _combo.FeverGuideAnchor == null) return;
            var meter = _combo.FeverGuideAnchor;
            s.Arrow = true;
            s.ArrowPos = OnRect(meter, 0f, .5f) + new Vector2(-43f, 0f);
            // 오른쪽 끝을 게이지에 맞춘다: 긴 문장이 아래 SCORE 글자를 덮지 않게 왼쪽으로 자란다.
            s.Caption = OnRect(meter, 1f, 0f) + new Vector2(-_plate.sizeDelta.x * .5f - 20f, -20f - _plate.sizeDelta.y * .5f);
        }

        // 저격 2단계 시연. ①카드를 누른다(카드 배지와 관객 조준경이 함께 뛴다) ②관객을 클릭한다.
        // 드래그 중에는 화살표만 남긴다 (드래그도 그대로 통한다).
        void Special(ref Shot s, RectTransform card, int index, float pulse)
        {
            // 저격 카드만 밝히고 나머지 카드는 어둡게 둔다.
            if (index >= 0 && index < 31) { s.Quiet = true; s.KeepMask = 1 << index; }
            var target = SpecialAudience.CurrentDropTarget;
            if (target == null || !target.IsActive || target.HitCollider == null || target.WorldCamera == null) return;
            var bounds = target.HitCollider.bounds;
            // 조준경은 몸통 중심에 둔다. 머리 위 요청 말풍선(원하는 성향)을 가리지 않게 한다.
            Vector3 body = target.FollowTarget != null ? target.FollowTarget.position : bounds.center;
            Vector2 fan = ScreenLocal(target.WorldCamera.WorldToScreenPoint(body));
            Vector2 edge = ScreenLocal(target.WorldCamera.WorldToScreenPoint(bounds.min));
            float halfWidth = Mathf.Abs(ScreenLocal(target.WorldCamera.WorldToScreenPoint(bounds.center)).x - edge.x);
            var view = _hand != null && index >= 0 ? _hand.GetView(index) : null;
            Sprite badge = view != null ? view.SniperBadgeSprite : null;
            s.Reticle = true;
            s.ReticleSprite = Reticle();
            s.ReticlePos = fan;
            s.ReticleSize = Vector2.one * Mathf.Clamp(halfWidth * 1.2f, 140f, 190f) * (1f + .1f * pulse);
            s.Caption = new Vector2(0f, _root.rect.height * .34f);
            bool flip = fan.x < -_root.rect.width * .28f;
            s.ArrowAngle = flip ? 180f : 0f;
            s.ArrowPos = fan + new Vector2((flip ? 1f : -1f) * (halfWidth + 46f), 0f);
            float beat = _clock % 1.4f;
            bool press = beat > .34f && beat < .62f;
            if (CardDragHandler.Current != null) { s.Arrow = true; return; }
            if (CardDragHandler.TapArmed != null)
            {
                s.Arrow = true;
                s.Paw = true; s.Press = press; s.PawAngle = 5f;
                s.PawPos = fan + new Vector2(10f, 6f + (press ? -4f : 2f));
                return;
            }
            if (card == null) return;
            var badgeImage = view != null ? view.SniperBadgeImage : null;
            if (badgeImage != null)
            {
                s.Echo = true;
                s.EchoSprite = badge;
                s.EchoPos = OnRect(badgeImage.rectTransform, .5f, .5f);
                s.EchoSize = SizeOf(badgeImage.rectTransform) * (1.1f + .35f * pulse);
            }
            s.Paw = true; s.Press = press; s.PawAngle = 18f;
            s.PawPos = OnRect(card, .5f, .6f) + new Vector2(0f, press ? -4f : 2f);
        }

        void UpdateWobble()
        {
            if (_wobbleCard == null) return;
            float t = (Time.unscaledTime - _wobbleAt) / WobbleSeconds;
            if (t >= 1f) { EndWobble(); return; }
            float angle = Mathf.Sin(t * Mathf.PI * 6f) * 7f * (1f - t);
            _wobbleCard.localRotation = _wobbleRest * Quaternion.Euler(0f, 0f, angle);
        }

        void EndWobble()
        {
            if (_wobbleCard != null) _wobbleCard.localRotation = _wobbleRest;
            _wobbleCard = null;
        }

        public void Hide()
        {
            ClearLift();
            ClearQuietCards();
            UpdateBacklights(0);
            _visible = false;
            _continuePrompt = false;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        void OnDisable() { EndWobble(); Hide(); }
        void OnDestroy()
        {
            if (_root != null) Destroy(_root.gameObject);
            if (_backlightRoot != null) Destroy(_backlightRoot.gameObject);
        }
    }
}
