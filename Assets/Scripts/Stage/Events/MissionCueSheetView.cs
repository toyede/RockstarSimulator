using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>판정 로직 없이 슬레이트 아트와 텍스트 영역만 구성한다.</summary>
    public sealed class MissionCueSheetView : MonoBehaviour
    {
        internal const string StageMissionIntroSoundId = "mic_feedback";
        const float EntranceHoldSeconds = .38f;
        const float EntranceMoveSeconds = .32f;
        internal const float DockSeconds = EntranceMoveSeconds;
        float _centerHold;
        const float EntranceMaxScale = 2f;

        public static readonly Color Ink = new Color32(0xF1, 0xF3, 0xEF, 0xFF);
        public TMP_Text Title { get; private set; }
        public TMP_Text Body { get; private set; }
        public TMP_Text Progress { get; private set; }
        public TMP_Text Timer { get; private set; }
        public TMP_Text Secondary { get; private set; }
        static readonly Regex PreferenceWords = new Regex(
            @"<[^>]+>|(?<![A-Za-z])(?:CHILL|SINGALONG|MOSH)(?![A-Za-z])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        string _titleSource, _bodySource, _progressSource, _secondarySource;
        readonly Image[] _bits = new Image[12];
        Coroutine _entrance;
        Vector2 _home;
        Vector3 _homeScale;
        bool _presenting;
        CanvasGroup _group;
        MissionAssistView _assist;
        string _assistKey;
        MissionAssistSnapshot _assistState;
        CardHandUI _assistHand;
        CardCatalog _assistCatalog;
        readonly List<MissionAssistView.Chip> _assistChips = new(6);
        readonly List<RectTransform> _assistCards = new(8);

        public bool IsPresenting => _presenting;

        public MissionAssistView GetOrCreateAssist() =>
            _assist != null ? _assist : (_assist = MissionAssistView.Create(this, Body.font));

        internal void SetAssistMission(string missionKey)
        {
            string key = missionKey is MissionAssist.BigScreenKey or MissionAssist.B2BKey ? missionKey : null;
            if (_assistKey == key) return;
            _assistKey = key;
            RefreshAssist();
        }

        void OnEnable()
        {
            EventBus.Subscribe<MissionAssistChanged>(OnAssistChanged);
            RefreshAssist();
        }

        void OnAssistChanged(MissionAssistChanged e)
        {
            if (e.MissionKey == _assistKey) RefreshAssist();
        }

        void RefreshAssist()
        {
            if (Body == null || _assistKey == null || !isActiveAndEnabled ||
                !MissionAssist.TryGetActive(_assistKey, out _assistState))
            {
                _assistState = null;
                if (_assist != null) _assist.Clear();
                return;
            }

            if (_assistHand == null) _assistHand = FindFirstObjectByType<CardHandUI>();
            _assistChips.Clear();
            bool b2b = _assistState.MissionKey == MissionAssist.B2BKey;
            if (b2b && _assistCatalog == null) _assistCatalog = CardCatalog.LoadDefault();
            foreach (var target in _assistState.Targets)
            {
                var state = target.State switch
                {
                    MissionAssistTargetState.Completed => MissionAssistView.ChipState.Complete,
                    MissionAssistTargetState.Current => MissionAssistView.ChipState.Next,
                    _ => MissionAssistView.ChipState.Waiting
                };
                if (target.Match == MissionAssistMatch.CardId)
                {
                    CardDefinition card = null;
                    if (_assistCatalog != null) _assistCatalog.TryGetCard(target.CardId, out card);
                    var art = card != null ? CardRuntimePresentation.Resolve(card) : default;
                    _assistChips.Add(new(MissionAssistView.Icon.Card, state,
                        card != null ? art.DisplayName : target.CardId, art.Artwork));
                }
                else
                {
                    var icon = target.Preference switch
                    {
                        CrowdPreference.Chill => MissionAssistView.Icon.Chill,
                        CrowdPreference.Singalong => MissionAssistView.Icon.Singalong,
                        _ => MissionAssistView.Icon.Mosh
                    };
                    _assistChips.Add(new(icon, state, icon.ToString().ToUpperInvariant()));
                }
            }
            string heading = b2b ? GameLanguage.Pick("지목 카드", "TARGET CARDS")
                : GameLanguage.Pick("다음 순서", "PLAY IN ORDER");
            GetOrCreateAssist().Show(heading, _assistChips, $"{_assistState.Progress} / {_assistState.Required}");
            RefreshAssistCards();
        }

        // The hand can be pooled and rebuilt after CardResolved, and a lock may change
        // without HandChanged. Recheck only while this cue has an active target state.
        void LateUpdate()
        {
            if (_assistState != null) RefreshAssistCards();
        }

        void RefreshAssistCards()
        {
            _assistCards.Clear();
            if (!IsPresenting && _assistHand != null && !_assistHand.IsStowed &&
                CardSystem.HasInstance && CardDragHandler.Current == null)
            {
                var cards = CardSystem.Instance;
                for (int i = 0; i < cards.HandCount; i++)
                {
                    var card = cards.GetCard(i);
                    if (!_assistHand.CanMarkMissionCard(i, card)) continue;
                    foreach (var target in _assistState.Targets)
                    {
                        if (target.State != MissionAssistTargetState.Current || !target.Accepts(card)) continue;
                        var slot = _assistHand.GetView(i);
                        if (slot != null && slot.isActiveAndEnabled && slot.transform is RectTransform rect)
                            _assistCards.Add(rect);
                        break;
                    }
                }
            }
            if (_assist != null) _assist.SetCardMarkers(_assistCards);
        }

        public void PlayEntrance(float readWindow = 0f)
        {
            _centerHold = Mathf.Max(EntranceHoldSeconds, readWindow - DockSeconds);
            Animate(false, true);
        }
        public void PlayResult(bool success) => Animate(true, success);

        public void PlayStageMissionResult(bool success)
        {
            PlayResult(success);
            if (success && isActiveAndEnabled) Sound.Play("mission_complete");
        }

        public void SetTitle(string text) => SetMissionText(Title, text, ref _titleSource);
        public void SetBody(string text) => SetMissionText(Body, text, ref _bodySource);
        public void SetProgress(string text) => SetMissionText(Progress, text, ref _progressSource);

        static void SetMissionText(TMP_Text label, string text, ref string source)
        {
            text ??= string.Empty;
            if (source == text) return;
            source = text;
            label.text = PreferenceWords.Replace(text, match =>
            {
                string color = char.ToUpperInvariant(match.Value[0]) switch
                {
                    'C' => "#56DCE5",
                    'S' => "#C9A0FF",
                    'M' => "#FF7882",
                    _ => null // 기존 태그는 그대로 둔다.
                };
                return color == null ? match.Value : $"<color={color}>{match.Value}</color>";
            });
        }

        void Animate(bool result, bool success)
        {
            if (!isActiveAndEnabled) return;
            if (_entrance != null) StopCoroutine(_entrance);
            var root = (RectTransform)transform;
            if (!_presenting)
            {
                _home = root.anchoredPosition;
                _homeScale = root.localScale;
            }
            // A result can arrive before the intro docks. Always animate from the authored pose.
            root.anchoredPosition = _home;
            root.localScale = _homeScale;
            _presenting = true;
            if (_group == null) _group = gameObject.GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            _entrance = StartCoroutine(result ? PresentResult(success) : PresentEntrance());
        }

        IEnumerator PresentEntrance()
        {
            var root = (RectTransform)transform;
            var parent = (RectTransform)root.parent;
            foreach (var bit in _bits) if (bit != null) bit.gameObject.SetActive(false);
            _group.alpha = 1f;
            Canvas.ForceUpdateCanvases();

            // Fit the large cue on narrow screens as well. Layout uses a left-edge pivot,
            // so center the visible rect, not the pivot.
            float width = Mathf.Max(1f, root.rect.width * Mathf.Abs(_homeScale.x));
            float height = Mathf.Max(1f, root.rect.height * Mathf.Abs(_homeScale.y));
            float fitScale = Mathf.Min(.86f * parent.rect.width / width, .86f * parent.rect.height / height);
            Vector3 startScale = _homeScale * Mathf.Clamp(fitScale, 1f, EntranceMaxScale);
            Vector2 centerFromPivot = Vector2.Scale(root.rect.center, new Vector2(startScale.x, startScale.y));
            Vector2 start = _home + parent.rect.center - (Vector2)root.localPosition - centerFromPivot;
            root.anchoredPosition = start;
            root.localScale = startScale;

            float elapsed = 0f;
            while (elapsed < _centerHold + DockSeconds)
            {
                yield return null;
                if (PresentationPaused()) continue;
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - _centerHold) / DockSeconds));
                root.anchoredPosition = Vector2.Lerp(start, _home, t);
                root.localScale = Vector3.Lerp(startScale, _homeScale, t);
            }
            ResetPresentation();
        }

        IEnumerator PresentResult(bool success)
        {
            var root = (RectTransform)transform;
            Color accent = success ? new Color32(80,225,185,255) : new Color32(255,135,78,255);
            for (int i = 0; i < _bits.Length; i++)
            {
                if (_bits[i] == null)
                {
                    var go = new GameObject("CuePaperPixel", typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(transform, false); go.transform.SetAsFirstSibling();
                    _bits[i] = go.GetComponent<Image>(); _bits[i].raycastTarget = false;
                    _bits[i].rectTransform.sizeDelta = new Vector2(i % 3 == 0 ? 24 : 10, 6);
                }
                _bits[i].gameObject.SetActive(true);
            }
            float age = 0f;
            while (age < .48f)
            {
                if (PresentationPaused()) { yield return null; continue; }
                age += Time.deltaTime;
                float entry = Mathf.Clamp01(age / .2f);
                root.anchoredPosition = _home + Vector2.left * (18f * (1f-entry) * (1f-entry));
                _group.alpha = Mathf.Lerp(.85f, 1f, entry);
                for (int i = 0; i < _bits.Length; i++)
                {
                    bool left = (i & 1) == 0;
                    var rect = _bits[i].rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(left ? 0f : 1f, .66f);
                    rect.anchoredPosition = new Vector2((left ? -1 : 1) * (12f + age*(80f+i*7)),
                        (i%3)*12f + age*(!success ? -100f : 90f) - 80f*age*age);
                    rect.localRotation = Quaternion.Euler(0,0,i*25+age*160);
                    _bits[i].color = new Color(accent.r,accent.g,accent.b,1f-age/.48f);
                }
                yield return null;
            }
            ResetPresentation();
        }

        static bool PresentationPaused() => GameManager.HasInstance && GameManager.Instance.State == GameState.Paused;

        void OnDisable()
        {
            EventBus.Unsubscribe<MissionAssistChanged>(OnAssistChanged);
            _assistState = null;
            if (_assist != null) _assist.Clear();
            if (_entrance != null) StopCoroutine(_entrance);
            ResetPresentation();
        }

        void ResetPresentation()
        {
            if (_presenting)
            {
                var root = (RectTransform)transform;
                root.anchoredPosition = _home;
                root.localScale = _homeScale;
            }
            _presenting = false; _entrance = null;
            if (_group != null) _group.alpha = 1f;
            foreach (var bit in _bits) if (bit != null) bit.gameObject.SetActive(false);
        }

        public static MissionCueSheetView Create(RectTransform root, TMP_FontAsset font)
        {
            var view = root.gameObject.AddComponent<MissionCueSheetView>();
            var image = root.gameObject.GetComponent<Image>() ?? root.gameObject.AddComponent<Image>();
            image.sprite = Resources.Load<Sprite>("UI/CueSheets/MissionSlate");
            image.color = image.sprite != null ? Color.white : new Color32(0xE2, 0xE8, 0xDF, 0xFF);
            image.raycastTarget = false;
            // 새 아트는 글을 쓰는 판 내부가 투명하다. 테두리 안쪽만 채우고 빗금 아래에 글을 둔다.
            var backing = new GameObject("SlateBacking", typeof(RectTransform), typeof(Image));
            var backingRect = backing.GetComponent<RectTransform>();
            backingRect.SetParent(root, false);
            backingRect.anchorMin = new Vector2(.025f, .025f);
            backingRect.anchorMax = new Vector2(.975f, .60f);
            backingRect.offsetMin = backingRect.offsetMax = Vector2.zero;
            var backingImage = backing.GetComponent<Image>();
            backingImage.color = new Color32(0x10, 0x10, 0x10, 0xFA);
            backingImage.raycastTarget = false;
            view.Title = Label(root, "Title", font, 32, Color.white, new Vector2(.06f, .49f), new Vector2(.75f, .60f));
            view.Timer = Label(root, "Timer", font, 28, Color.white, new Vector2(.76f, .49f), new Vector2(.95f, .60f));
            view.Timer.alignment = TextAlignmentOptions.MidlineRight;
            view.Body = Label(root, "Body", font, 28, Ink, new Vector2(.06f, .22f), new Vector2(.94f, .48f));
            view.Progress = Label(root, "Progress", font, 28, new Color32(0x76, 0xD6, 0xFF, 0xFF), new Vector2(.06f, .11f), new Vector2(.94f, .25f));
            view.Secondary = Label(root, "Secondary", font, 24, new Color32(0xDB, 0xAF, 0xFF, 0xFF), new Vector2(.06f, .08f), new Vector2(.94f, .28f));
            return view;
        }

        public void SetSecondary(string text)
        {
            SetMissionText(Secondary, text, ref _secondarySource);
            Secondary.gameObject.SetActive(!string.IsNullOrEmpty(text));
            // 부가 정보는 종이 아래쪽의 독립 영역에서 표시한다.
            bool visible = !string.IsNullOrEmpty(text);
            Body.rectTransform.anchorMin = new Vector2(.06f, visible ? .31f : .22f);
            Progress.rectTransform.anchorMin = new Vector2(.06f, visible ? .23f : .08f);
            Progress.rectTransform.anchorMax = new Vector2(.94f, visible ? .30f : .20f);
            Secondary.rectTransform.anchorMin = new Vector2(.06f, .04f);
            Secondary.rectTransform.anchorMax = new Vector2(.94f, .22f);
            PixelTextFit.Apply(Title); PixelTextFit.Apply(Timer); PixelTextFit.Apply(Body);
            PixelTextFit.Apply(Progress); PixelTextFit.Apply(Secondary);
        }

        static TMP_Text Label(Transform parent, string name, TMP_FontAsset font, float size, Color color, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = go.GetComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = size == 32 ? 26 : 24;
            label.enableAutoSizing = false;
            label.extraPadding = true;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = color;
            label.richText = true;
            label.outlineWidth = 0;
            label.raycastTarget = false;
            return label;
        }
    }
}
