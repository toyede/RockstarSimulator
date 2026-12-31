using System;
using System.Collections;
using System.Collections.Generic;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 결과 화면 (신문). 받은 ResultPresentation 을 표시하고 다음 진행 요청만 전달한다.
    /// 씬 오브젝트는 Tools/Tour/Setup Result Newspaper 가 만들고 여기 필드에 묶는다 — 위치·크기는 씬에서 고친다.
    ///
    /// 등장 연출(약 1.5초): 배경 딤 → 신문이 아래에서 날아와 살짝 기울어져 정착 → 헤드라인·사진 → 도장 '쿵' → 점수·기록·버튼.
    /// 플래시 후 새로 클릭하면 신문 등장을 즉시 완료한다. 이 클릭은 다음 화면으로 넘기지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultNewspaperView : MonoBehaviour
    {
        [Header("루트")]
        [SerializeField] GameObject root;
        [SerializeField] CanvasGroup backdrop;
        [SerializeField] Button skipCatcher;
        [SerializeField] RectTransform paper;
        [SerializeField] Image paperImage;

        [Header("제호 · 헤드라인")]
        [SerializeField] TMP_Text mastheadInfo;
        [SerializeField] CanvasGroup headlineGroup;
        [SerializeField] TMP_Text headline;
        [SerializeField] TMP_Text subtitle;

        [Header("사진")]
        [SerializeField] CanvasGroup photoGroup;
        [SerializeField] Image photoBackground;
        [SerializeField] Image bandImage;
        [SerializeField] TMP_Text caption;

        [Header("성적")]
        [SerializeField] CanvasGroup verdictGroup;
        [SerializeField] RectTransform stamp;
        [SerializeField] TMP_Text stampText;
        [SerializeField] Image[] stampFrame;
        [SerializeField] Image rankImage;
        [SerializeField] TMP_Text scoreText;
        [SerializeField] TMP_Text targetText;
        [SerializeField] TMP_Text ratioText;
        [SerializeField, Tooltip("등급을 숨길 때(보스전) 점수 블록을 왼쪽으로 당기는 거리")] float scoreShiftWithoutRank = 110f;

        [Header("기록 · 기사 · 버튼")]
        [SerializeField] CanvasGroup recordsGroup;
        [SerializeField] TMP_Text statCombo;
        [SerializeField] TMP_Text statFever;
        [SerializeField] TMP_Text statAudience;
        [SerializeField, Tooltip("기존 지면의 2줄 기사 제목. 한 줄 기사 레이아웃에서는 숨긴다.")] TMP_Text articleTitle;
        [SerializeField] TMP_Text articleBody;
        [SerializeField] Button primaryButton;
        [SerializeField] TMP_Text primaryLabel;

        [Header("연출")]
        [SerializeField, Min(0f)] float blackoutDuration = .46f;
        [SerializeField, Min(0f)] float paperFlyDuration = 0.5f;
        [SerializeField] float paperStartOffsetY = -1200f;
        [SerializeField] float paperStartTilt = -7f;
        [SerializeField] float paperRestTilt = 0f;
        [SerializeField, Min(0f)] float headlineAt = 0.6f;
        [SerializeField, Min(0f)] float stampAt = 0.9f;
        [SerializeField, Min(0f)] float stampPunchDuration = 0.15f;
        [SerializeField, Min(1f)] float stampPunchScale = 1.8f;
        [SerializeField] float stampTilt = -8f;
        [SerializeField, Min(0f)] float recordsAt = 1.2f;
        [SerializeField, Min(0f)] float fadeDuration = 0.2f;
        [SerializeField, Tooltip("도장 찍힐 때 재생 (비우면 없음)")] string stampSoundId = "";

        Coroutine _routine;
        BandFinale _finale;
        int _buttonFrame;

        void OnDestroy()
        {
            _finale?.Dispose();
            if (_newsprint) Destroy(_newsprint);
            if (_edging) Destroy(_edging);
        }
        // 스킨별 위치 보정의 기준(씬에서 잡은 위치). 첫 표시 때 한 번 저장한다
        bool _baseCached;
        Vector2 _headlineBase;
        Vector2 _recordsBase;
        Coroutine _bandRoutine;
        Action _onPrimary;
        Action _onSecondary;
        Button _secondaryButton;
        bool _complete;
        ResultDetailsView _details;
        void Update()
        {
            if (_details != null && _details.IsOpen &&
                UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                _details.Toggle(false);
        }

        void SetReading(bool open)
        {
            if (primaryButton != null) primaryButton.interactable = _complete && !open;
            if (_secondaryButton != null) _secondaryButton.interactable = _complete && !open && _onSecondary != null;
        }
        float _stampRestScale = 1f;
        CanvasGroup _stampInkGroup;
        Image _seal, _mark;
        ResultRankInk _rankInk;
        Vector2[] _scoreBasePositions;
        const float RankInkDuration = .46f;
        readonly Vector2[] _recordBasePositions = new Vector2[4];
        readonly Vector2[] _recordBaseSizes = new Vector2[4];
        bool _recordLayoutCached;

        public bool IsShowing => root != null && root.activeSelf;
        public bool IsAnimating => _routine != null;

        void Awake()
        {
            if (stamp != null)
            {
                _stampInkGroup = stamp.GetComponent<CanvasGroup>();
                if (_stampInkGroup == null) _stampInkGroup = stamp.gameObject.AddComponent<CanvasGroup>();
                _stampInkGroup.blocksRaycasts = false;
                _stampInkGroup.interactable = false;
                stamp.SetAsLastSibling();
                stamp.anchoredPosition += Vector2.up * 27f;
            }
            if (rankImage != null)
            {
                rankImage.rectTransform.sizeDelta *= .78f;
                rankImage.rectTransform.anchoredPosition += Vector2.up * 24f;
                _rankInk = rankImage.gameObject.AddComponent<ResultRankInk>();
            }
            UIInteractionSfx.Ensure(skipCatcher, hover: false);
            UIInteractionSfx.Ensure(primaryButton);
            if (skipCatcher != null) skipCatcher.onClick.AddListener(() =>
            {
                if (skipCatcher.interactable) CompleteImmediately();
            });
            if (primaryButton != null) primaryButton.onClick.AddListener(OnPrimaryClicked);
            if (root != null) root.SetActive(false);
        }

        /// <summary>내용을 채우고 등장 연출을 시작한다. onPrimary 는 다음 진행 버튼에서만 불린다.</summary>
        public void Show(ResultPresentation data, Action onPrimary, Action retryFirstShow = null)
        {
            if (data == null || root == null) return;
            StopAllCoroutines();
            _routine = _bandRoutine = null;
            _finale?.Dispose();
            _finale = null;
            _details?.Reset();
            _onPrimary = retryFirstShow ?? onPrimary;
            _onSecondary = retryFirstShow != null ? onPrimary : null;
            Fill(data);
            ConfigureRetryFooter(retryFirstShow != null, data.buttonLabel);
            if (data.report != null && primaryLabel != null)
            {
                _details ??= new ResultDetailsView(root.transform, primaryLabel.font, SetReading);
                _details.Bind(data.report);
            }

            root.SetActive(true);
            if (paper && photoBackground && photoGroup)
                _finale = BandFinale.TryCreate(data, paper.parent as RectTransform,
                    photoBackground.transform.parent as RectTransform);
            if (_finale != null)
            {
                photoBackground.enabled = false;
                if (bandImage) bandImage.enabled = false;
            }
            _complete = false;
            _routine = StartCoroutine(Entrance());
            if (_finale == null && bandImage != null && data.bandFrames != null && data.bandFrames.Count > 1)
                _bandRoutine = StartCoroutine(AnimateBand(data.bandFrames, data.bandFrameInterval));
        }

        public void Hide()
        {
            StopAllCoroutines();
            _finale?.Dispose();
            _finale = null;
            _complete = false;
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }
            if (_bandRoutine != null)
            {
                StopCoroutine(_bandRoutine);
                _bandRoutine = null;
            }
            _details?.Reset();
            _onPrimary = null;
            _onSecondary = null;
            if (root != null) root.SetActive(false);
        }

        void ConfigureRetryFooter(bool retry, string endingLabel)
        {
            if (primaryButton == null) return;
            if (!retry)
            {
                if (_secondaryButton != null) _secondaryButton.gameObject.SetActive(false);
                return;
            }
            Set(primaryLabel, GameLanguage.Pick("다시 도전  ›", "Retry show  ›"));
            if (_secondaryButton == null)
            {
                _secondaryButton = Instantiate(primaryButton, primaryButton.transform.parent, false);
                _secondaryButton.name = "ViewTourResult";
                _secondaryButton.onClick = new Button.ButtonClickedEvent();
                _secondaryButton.onClick.AddListener(() => Proceed(_onSecondary));
                if (_secondaryButton.targetGraphic != null)
                    _secondaryButton.targetGraphic.color = new Color32(0x5B, 0x51, 0x5C, 0xFF);
            }
            Set(_secondaryButton.GetComponentInChildren<TMP_Text>(true), endingLabel);
            var primary = (RectTransform)primaryButton.transform;
            var secondary = (RectTransform)_secondaryButton.transform;
            float width = primary.rect.width * .81f;
            secondary.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            secondary.anchoredPosition = primary.anchoredPosition - Vector2.right *
                (primary.rect.width * primary.pivot.x + 10f + width * (1f - secondary.pivot.x));
            if (articleBody != null)
            {
                // Both buttons share the newspaper footer. Preserve the article's left edge.
                var body = articleBody.rectTransform;
                float left = body.anchoredPosition.x - body.rect.width * body.pivot.x;
                float available = secondary.anchoredPosition.x - secondary.rect.width * secondary.pivot.x - 12f - left;
                width = Mathf.Clamp(available, 0f, body.rect.width);
                body.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                body.anchoredPosition = new Vector2(left + width * body.pivot.x, body.anchoredPosition.y);
            }
            _secondaryButton.interactable = false;
            _secondaryButton.gameObject.SetActive(true);
        }

        /// <summary>밴드 포즈 프레임을 교대로 보여준다 (2프레임 애니메이션).</summary>
        IEnumerator AnimateBand(IReadOnlyList<Sprite> frames, float interval)
        {
            int index = 0;
            while (true)
            {
                float elapsed = 0f;
                while (elapsed < interval)
                {
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
                index = (index + 1) % frames.Count;
                if (frames[index] != null) bandImage.sprite = frames[index];
            }
        }

        // ---------------- 내용 ----------------

        /// <summary>지면(스킨)마다 제호 높이·칸 선 위치가 달라 헤드라인 묶음과 기록 묶음만 스킨 값만큼 옮긴다. 기준은 씬 위치.</summary>
        void ApplySkinOffsets(ResultNewspaperCatalog.Skin skin)
        {
            RectTransform headlineRect = headlineGroup != null ? headlineGroup.GetComponent<RectTransform>() : null;
            RectTransform recordsRect = recordsGroup != null ? recordsGroup.GetComponent<RectTransform>() : null;
            if (!_baseCached)
            {
                if (headlineRect != null) _headlineBase = headlineRect.anchoredPosition;
                if (recordsRect != null) _recordsBase = recordsRect.anchoredPosition;
                _baseCached = true;
            }
            Vector2 headlineOffset = skin != null ? skin.headlineOffset : Vector2.zero;
            Vector2 recordsOffset = skin != null ? skin.recordsOffset : Vector2.zero;
            if (headlineRect != null) headlineRect.anchoredPosition = _headlineBase + headlineOffset;
            if (recordsRect != null) recordsRect.anchoredPosition = _recordsBase + recordsOffset;
        }

        void Fill(ResultPresentation d)
        {
            if (paperImage != null && d.skin != null && d.skin.paper != null)
            {
                paperImage.sprite = d.skin.paper;
                paperImage.SetNativeSize();
            }

            ApplySkinOffsets(d.skin);

            Set(mastheadInfo, d.mastheadInfo);
            Set(headline, d.headline);
            // 보스 판정은 부제에서 명확히 표시하고, 하단 통계 기사와 공간을 분리한다.
            Set(subtitle, string.IsNullOrEmpty(d.outcomeLine) ? d.subtitle : $"{d.subtitle} · {d.outcomeLine}");
            Set(caption, d.caption);

            if (photoBackground != null)
            {
                photoBackground.sprite = d.photoBackground;
                photoBackground.enabled = d.photoBackground != null;
                photoBackground.color = d.success ? Color.white : new Color(0.75f, 0.75f, 0.8f, 1f);
            }
            if (bandImage != null)
            {
                Sprite first = d.bandFrames != null && d.bandFrames.Count > 0 ? d.bandFrames[0] : null;
                bandImage.sprite = first;
                bandImage.enabled = first != null;
                if (first != null)
                {
                    bandImage.SetNativeSize();
                    bandImage.rectTransform.sizeDelta *= d.bandSpriteScale;
                }
            }

            _stampRestScale = d.isBoss ? 1.12f : 1.28f;
            Set(stampText, d.stampText);
            float neutral = d.stampColor.grayscale;
            Color ink = Color.Lerp(d.stampColor, new Color(neutral, neutral, neutral, d.stampColor.a), .32f);
            ink.a *= .60f;
            if (stampText != null) stampText.color = ink;
            if (stampFrame != null)
                for (int i = 0; i < stampFrame.Length; i++)
                    if (stampFrame[i] != null) stampFrame[i].color = ink;

            bool hasRank = d.showRank && d.rankIcon != null;
            if (rankImage != null)
            {
                rankImage.sprite = d.rankIcon;
                rankImage.gameObject.SetActive(hasRank);
                if (hasRank) _rankInk?.Begin(d.rankLabel);
            }
            Set(scoreText, GameLanguage.Pick($"{d.score:N0}점", $"{d.score:N0} pts"));
            Set(targetText, GameLanguage.Pick($"/ 목표 {d.targetScore:N0}점", $"/ Goal: {d.targetScore:N0} pts"));
            Set(ratioText, GameLanguage.Pick($"목표 달성률 {d.achievedPercent}%", $"Goal reached: {d.achievedPercent}%"));
            ShiftScoreBlock(rankImage != null && hasRank);

            ApplyRecordLayout(d.skin);
            Set(statCombo, d.statCombo);
            Set(statFever, d.statFever);
            Set(statAudience, d.statAudience);
            if (articleTitle != null) articleTitle.gameObject.SetActive(false);
            Set(articleBody, d.articleBody);
            Set(primaryLabel, d.buttonLabel);
            ComposePage(d, hasRank);
            FitTypography();
        }

        void ApplyRecordLayout(ResultNewspaperCatalog.Skin skin)
        {
            TMP_Text[] fields = { statCombo, statFever, statAudience, articleBody };
            bool hasLayout = skin != null && skin.statLeftEdges != Vector3.zero;
            for (int i = 0; i < fields.Length; i++)
            {
                TMP_Text field = fields[i];
                if (field == null) continue;
                RectTransform rect = field.rectTransform;
                if (!_recordLayoutCached)
                {
                    _recordBasePositions[i] = rect.anchoredPosition;
                    _recordBaseSizes[i] = rect.sizeDelta;
                }
                field.alignment = TextAlignmentOptions.MidlineLeft;
                field.textWrappingMode = TextWrappingModes.NoWrap;
                field.overflowMode = TextOverflowModes.Ellipsis;
                if (!hasLayout)
                {
                    rect.sizeDelta = _recordBaseSizes[i];
                    rect.anchoredPosition = _recordBasePositions[i];
                    continue;
                }
                bool footer = i == 3;
                Vector2 size = footer ? new Vector2(850f, 34f) : new Vector2(194f, 72f);
                float left = footer ? skin.footerStart.x : skin.statLeftEdges[i];
                float centerY = footer ? skin.footerStart.y : skin.statCenterY;
                rect.sizeDelta = size;
                rect.anchoredPosition = new Vector2(left + size.x * rect.pivot.x, centerY + size.y * (rect.pivot.y - .5f));
            }
            _recordLayoutCached = true;
        }

        // Page coordinates are measured from the upper left of the original 1672 x 941 stock.
        Material _newsprint, _edging;
        Image _trimImage;
        TMP_Text _pullQuote;
        Image[] _tape;

        static void Box(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = new Vector2(x - 836f, 470.5f - y);
            rect.sizeDelta = new Vector2(width, height);
        }

        static void Print(TMP_Text field, float x, float y, float width, float height, float fontSize,
                          Color ink, TextAlignmentOptions align = TextAlignmentOptions.Midline)
        {
            Box(field.rectTransform, x, y, width, height);
            field.color = ink;
            field.alignment = align;
            field.fontSizeMax = fontSize;
            field.fontSizeMin = Mathf.Min(fontSize, 18);
            field.textWrappingMode = TextWrappingModes.NoWrap;
            field.overflowMode = TextOverflowModes.Ellipsis;
        }

        static Image Decoration(string name, Transform parent)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent,false);
            image.raycastTarget = false;
            return image;
        }

        void ComposePage(ResultPresentation data, bool hasRank)
        {
            if (!_newsprint)
            {
                var shader = Resources.Load<Shader>("Show/PressPaper");
                if (!shader || !shader.isSupported) return;
                _newsprint = new Material(shader);
                _edging = new Material(shader);
                _edging.SetFloat("_Trim",1);
                _trimImage = Decoration("Photograph edge",photoGroup.transform);
                _trimImage.material = _edging;
                _tape = new[]{Decoration("Tape left",photoGroup.transform), Decoration("Tape right",photoGroup.transform)};
                _pullQuote = Instantiate(subtitle,photoGroup.transform,false);
                _pullQuote.name = "Cover line";
                var shadow = _pullQuote.gameObject.AddComponent<UnityEngine.UI.Shadow>();
                shadow.effectColor = new Color32(25, 5, 15, 255);
                shadow.effectDistance = new Vector2(4, -5);
                _pullQuote.raycastTarget = false;
                caption.transform.parent.SetParent(photoGroup.transform,false);
            }
            int id = Mathf.Clamp(data.venue,1,5);
            bool magazine = id == 3;
            Color ink = id switch {
                2 => new Color32(21,43,61,255), 3 => new Color32(255,244,219,255),
                4 => new Color32(31,19,44,255), _ => new Color32(46,33,34,255)
            };
            Color stock = id switch {
                1 => new Color32(238,223,192,255), 2 => new Color32(225,231,228,255),
                3 => new Color32(36,15,25,255), 4 => new Color32(226,222,239,255),
                _ => new Color32(248,241,218,255)
            };
            Color spot = id switch {
                2 => new Color32(178,46,45,255), 3 => new Color32(235,39,57,255),
                4 => new Color32(115,52,168,255), 5 => new Color32(152,98,28,255),
                _ => new Color32(147,53,28,255)
            };
            Color accent = magazine ? new Color32(255,211,77,255) : spot;
            var size = id switch {
                2 => new Vector2(752,298), 3 => new Vector2(788,316),
                4 => new Vector2(790,298), 5 => new Vector2(782,311),
                _ => new Vector2(796,314)
            };
            foreach(var m in new[]{_newsprint,_edging})
            {
                m.SetFloat("_Edition",id);
                m.SetColor("_Ink",ink);
                m.SetColor("_Stock",stock);
                m.SetColor("_Spot",spot);
                m.SetVector("_Photo",new Vector4(size.x,size.y,0,0));
            }
            paperImage.material = _newsprint;
            ((RectTransform)headlineGroup.transform).anchoredPosition = Vector2.zero;
            ((RectTransform)recordsGroup.transform).anchoredPosition = Vector2.zero;
            ((RectTransform)verdictGroup.transform).anchoredPosition = Vector2.zero;
            var frame = (RectTransform)photoBackground.transform.parent;
            Box(frame,590,505,size.x,size.y);
            Box(_trimImage.rectTransform,590,505,size.x+40,size.y+40);
            photoBackground.rectTransform.sizeDelta = new Vector2(size.x,size.x*9/16);
            photoBackground.rectTransform.anchoredPosition = Vector2.zero;
            for(int i=0;i<2;i++){
                var tape = _tape[i];
                tape.enabled = id==4;
                RoadKit.Skin(tape,"X13"+i);
                Box(tape.rectTransform,i==0?228:951,i==0?362:644,112,27);
                tape.rectTransform.localRotation=Quaternion.Euler(0,0,i==0?14:12);
            }
            var strip = (RectTransform)caption.transform.parent;
            Box(strip,590,688,800,27);
            strip.GetComponent<Image>().color = Color.clear;
            Print(caption,836,470.5f,780,27,22,ink,TextAlignmentOptions.MidlineLeft);
            Print(headline,693,263,992,56,magazine?52:46,ink,TextAlignmentOptions.MidlineLeft);
            Print(subtitle,693,308,992,35,26,magazine?accent:ink,TextAlignmentOptions.MidlineLeft);
            Print(mastheadInfo,1344,283,283,86,24,accent,TextAlignmentOptions.MidlineRight);
            _pullQuote.gameObject.SetActive(magazine);
            _pullQuote.text = "<i>LIVE!</i>";
            _pullQuote.enableAutoSizing = false;
            _pullQuote.fontSize = 60;
            _pullQuote.fontStyle = FontStyles.Bold;
            Print(_pullQuote,301,397,190,76,60,accent);
            _pullQuote.rectTransform.localRotation = Quaternion.Euler(0,0,9);
            Box(stamp,1260,408,320,74);
            _stampRestScale = data.isBoss ? 1.03f : 1.10f;
            var stampInk = data.success ? accent : magazine ? ink : new Color32(170,40,43,255);
            stampInk.a = .89f;
            stampText.color = stampInk;
            foreach(var edge in stampFrame)if(edge)edge.enabled=false;
            if(!_seal)
            {
                _seal=RoadKit.Behind(stamp,"R010");
                _mark=RoadKit.Add(stamp,"tick",30,30,-124,0);
            }
            _seal.sprite=RoadKit.Art(data.success?"R010":"R011");
            _mark.sprite=RoadKit.Art(data.success?(data.isBoss?"crown":"tick"):"cross");
            _seal.color=_mark.color=stampInk;
            stampText.rectTransform.sizeDelta=new Vector2(240,58);
            stampText.rectTransform.anchoredPosition=new Vector2(14,0);
            Box(rankImage.rectTransform,1133,563,155,155);
            float sx=hasRank?1340:1260, sw=hasRank?285:425;
            Print(scoreText,sx,532,sw,77,hasRank?46:60,ink);
            Print(targetText,sx,604,sw,44,26,ink);
            Print(ratioText,1260,675,430,42,27,accent);
            Print(statCombo,403,745,400,74,26,ink);
            Print(statFever,836,745,400,74,26,ink);
            Print(statAudience,1269,745,400,74,26,ink);
            Print(articleBody,662,822,856,50,25,ink,TextAlignmentOptions.MidlineLeft);
            Box((RectTransform)primaryButton.transform,1302,822,361,55);
            RoadKit.Key(primaryButton,"R03",2.6f);
            primaryLabel.color=Color.white;
            RoadKit.Place(primaryLabel,-14,1,296,52);
        }

        void FitTypography()
        {
            TMP_Text[] labels = { mastheadInfo, headline, subtitle, caption, stampText, scoreText, targetText,
                ratioText, statCombo, statFever, statAudience, articleBody, primaryLabel };
            foreach (TMP_Text label in labels)
            {
                if (label == null) continue;
                // 가짜 볼드/외곽선이 얇은 픽셀 획을 뭉개지 않게 한다.
                label.fontStyle &= ~FontStyles.Bold;
                label.outlineWidth = 0f;
                label.extraPadding = true;
                PixelTextFit.Apply(label);
            }
        }

        static void Set(TMP_Text text, string value)
        {
            if (text != null) text.text = value ?? "";
        }

        /// <summary>등급 아이콘이 없을 때 점수 블록이 빈자리를 남기지 않도록 옮긴다. 씬의 원래 위치는 첫 호출 때 기억한다.</summary>
        void ShiftScoreBlock(bool hasRank)
        {
            TMP_Text[] block = { scoreText, targetText, ratioText };
            if (_scoreBasePositions == null)
            {
                _scoreBasePositions = new Vector2[block.Length];
                for (int i = 0; i < block.Length; i++)
                {
                    if (block[i] == null) continue;
                    _scoreBasePositions[i] = block[i].rectTransform.anchoredPosition;
                    block[i].fontSizeMax *= i == 0 ? .82f : .90f;
                    block[i].fontSizeMin = Mathf.Min(block[i].fontSizeMin, block[i].fontSizeMax);
                }
            }
            for (int i = 0; i < block.Length; i++)
            {
                if (block[i] == null) continue;
                block[i].rectTransform.anchoredPosition = _scoreBasePositions[i] +
                    new Vector2(hasRank ? 0f : -scoreShiftWithoutRank, 29f);
                block[i].alignment = hasRank ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
            }
        }

        // ---------------- 연출 ----------------

        IEnumerator Entrance()
        {
            SetGroup(headlineGroup, 0f);
            SetGroup(photoGroup, 0f);
            SetGroup(verdictGroup, 0f);
            SetGroup(_stampInkGroup, 0f);
            SetGroup(recordsGroup, 0f);
            if (backdrop != null)
            {
                backdrop.alpha = 0f;
                if (backdrop.TryGetComponent<Image>(out var ink)) ink.color = Color.black;
            }
            if (primaryButton != null) primaryButton.interactable = false;
            if (skipCatcher != null)
            {
                skipCatcher.interactable = false;
                skipCatcher.gameObject.SetActive(true);
            }
            // The first frame of the front page must never overlap a live stage, even at tall aspects.
            if (paper != null)
            {
                paper.localScale = Vector3.zero;
                paper.anchoredPosition = new Vector2(0f, paperStartOffsetY);
                paper.localRotation = Quaternion.Euler(0f, 0f, paperStartTilt);
            }
            float stampStartScale = Mathf.Max(stampPunchScale, _stampRestScale);
            if (stamp != null) stamp.localScale = Vector3.one * stampStartScale;

            if (backdrop != null)
            {
                for (float elapsed = 0; elapsed < blackoutDuration; elapsed += Mathf.Min(.075f, Time.unscaledDeltaTime))
                {
                    backdrop.alpha = Mathf.SmoothStep(0f, 1f, elapsed / blackoutDuration);
                    yield return null;
                }
                backdrop.alpha = 1;
                if (_finale == null) yield return new WaitForSecondsRealtime(.09f);
            }
            if (_finale != null)
            {
                Canvas.ForceUpdateCanvases();
                for (float elapsed = 0; elapsed < _finale.Duration; elapsed += Mathf.Min(.075f, Time.unscaledDeltaTime))
                {
                    _finale.Expose(elapsed);
                    yield return null;
                }
                _finale.Expose(_finale.Duration);
            }
            if (paper != null) paper.localScale = Vector3.one;

            float t = 0f;
            bool headlineShown = false, stampShown = false, recordsShown = false;
            float stampStarted = -1f;
            while (true)
            {
                // Wait for the actual shutter, not a wall-clock timeout: a long frame can delay the reel.
                // A pointer held during the last card or the flash must not skip on release.
                if (skipCatcher && !skipCatcher.interactable && !SkipHeld())
                    skipCatcher.interactable = true;
                t += Mathf.Min(.075f, Time.unscaledDeltaTime) * (_finale?.PaperRate ?? 1f);

                if (paper != null)
                {
                    float u = paperFlyDuration <= 0f ? 1f : Mathf.Clamp01(t / paperFlyDuration);
                    // Newsprint slides in quickly, passes its rest point by a few pixels and settles.
                    float tail = 1 - u;
                    float f = 1 - tail * tail * (1.42f * tail - .42f);
                    paper.anchoredPosition = new Vector2(110 * (1-f), Mathf.LerpUnclamped(paperStartOffsetY, 0, f));
                    paper.localRotation = Quaternion.Euler(0, 0, Mathf.LerpUnclamped(paperStartTilt, paperRestTilt, f));
                    _finale?.Place(u);
                    if (_finale != null && u >= 1f) SetGroup(photoGroup, 1f);
                }

                if (!headlineShown && t >= (_finale != null ? paperFlyDuration : Mathf.Min(headlineAt, paperFlyDuration * .18f)))
                {
                    headlineShown = true;
                    StartCoroutine(FadeGroup(headlineGroup, 1f, fadeDuration));
                    if (_finale == null) StartCoroutine(FadeGroup(photoGroup, 1f, fadeDuration));
                    StartCoroutine(FadeGroup(verdictGroup, 1f, fadeDuration));
                }
                if (!stampShown && t >= stampAt)
                {
                    stampShown = true;
                    stampStarted = t;
                    SetGroup(_stampInkGroup, 1f);
                    if (!string.IsNullOrEmpty(stampSoundId)) Sound.Play(stampSoundId);
                }
                if (headlineShown && _rankInk != null && rankImage.gameObject.activeSelf)
                    _rankInk.SetProgress((t - headlineAt) / RankInkDuration);
                if (stampShown && stamp != null)
                {
                    float s = stampPunchDuration <= 0f ? 1f : Mathf.Clamp01((t - stampStarted) / stampPunchDuration);
                    stamp.localScale = Vector3.one * Mathf.Lerp(stampStartScale, _stampRestScale, s * s);
                    stamp.localRotation = Quaternion.Euler(0f, 0f, stampTilt);
                }
                if (!recordsShown && t >= recordsAt)
                {
                    recordsShown = true;
                    StartCoroutine(FadeGroup(recordsGroup, 1f, fadeDuration));
                }

                bool done = headlineShown && stampShown && recordsShown &&
                            t >= recordsAt + fadeDuration && t >= paperFlyDuration &&
                            t >= stampAt + stampPunchDuration &&
                            t >= headlineAt + RankInkDuration;
                if (done) break;
                yield return null;
            }

            _routine = null;
            ApplyFinalState();
        }

        static bool SkipHeld() =>
            Mouse.current?.leftButton.isPressed == true ||
            Touchscreen.current?.primaryTouch.press.isPressed == true ||
            Keyboard.current?.enterKey.isPressed == true ||
            Keyboard.current?.spaceKey.isPressed == true ||
            Gamepad.current?.buttonSouth.isPressed == true;

        IEnumerator FadeGroup(CanvasGroup group, float target, float duration)
        {
            if (group == null) yield break;
            float from = group.alpha;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(from, target, duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            group.alpha = target;
        }

        static void SetGroup(CanvasGroup group, float alpha)
        {
            if (group != null) group.alpha = alpha;
        }

        /// <summary>클릭·터치로 연출을 즉시 완료한다. 이 입력은 다음 화면으로 넘기지 않는다.</summary>
        public void CompleteImmediately()
        {
            if (_complete) return;
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }
            StopAllCoroutines();
            ApplyFinalState();
        }

        void ApplyFinalState()
        {
            _complete = true;
            _buttonFrame = Time.frameCount;
            _details?.Reveal();
            _rankInk?.SetProgress(1f);
            if (backdrop != null) backdrop.alpha = 1f;
            if (paper != null)
            {
                paper.localScale = Vector3.one;
                paper.anchoredPosition = Vector2.zero;
                paper.localRotation = Quaternion.Euler(0f, 0f, paperRestTilt);
            }
            _finale?.Finish();
            SetGroup(headlineGroup, 1f);
            SetGroup(photoGroup, 1f);
            SetGroup(verdictGroup, 1f);
            SetGroup(_stampInkGroup, 1f);
            SetGroup(recordsGroup, 1f);
            if (stamp != null)
            {
                stamp.localScale = Vector3.one * _stampRestScale;
                stamp.localRotation = Quaternion.Euler(0f, 0f, stampTilt);
            }
            if (skipCatcher != null) skipCatcher.gameObject.SetActive(false);
            if (recordsGroup != null)
            {
                recordsGroup.blocksRaycasts = true;   // 버튼이 클릭을 받으려면 조상 그룹이 레이캐스트를 막지 않아야 한다
                recordsGroup.interactable = true;
            }
            if (primaryButton != null) primaryButton.interactable = true;
            if (_secondaryButton != null) _secondaryButton.interactable = _onSecondary != null;
        }

        void OnPrimaryClicked() => Proceed(_onPrimary);

        void Proceed(Action next)
        {
            if (!_complete || next == null || Time.frameCount <= _buttonFrame) return;
            _onPrimary = _onSecondary = null;
            primaryButton.interactable = false;
            if (_secondaryButton) _secondaryButton.interactable = false;
            next();
        }
    }
}
