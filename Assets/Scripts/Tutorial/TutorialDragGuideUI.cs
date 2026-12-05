using System.Collections.Generic;
using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>Non-interactive stagehand: the arrow picks a place and the paw demonstrates one gesture.</summary>
    [DisallowMultipleComponent]
    public sealed class TutorialDragGuideUI : MonoBehaviour
    {
        public enum Cue { FirstCard, Response, Inspect, Meter, Fever, Special }
        readonly List<Image> _quietCards = new List<Image>();
        readonly Image[] _shade = new Image[4];
        bool _rereadHand;
        RectTransform _root, _plate;
        Canvas _canvas;
        Image _arrow, _paw;
        TutorialRequestBadge _fanBadge, _cardBadge;
        Text _label;
        Sprite _point, _tap;
        CardHandUI _hand;
        ComboTextUI _combo;
        Camera _worldCamera;
        AudienceMemberActor _actor;
        AudienceId _actorId;
        Cue _cue;
        bool _demonstrate, _visible;
        int _preferredIndex;
        float _clock;

        public void ShowCue(TutorialOverlayUI overlay, Cue cue, string caption, AudienceMemberActor actor = null)
        {
            if (_root == null) Build(overlay);
            if (_root == null) return;
            if (cue != Cue.FirstCard) ClearQuietCards();
            _cue = cue;
            _actor = actor;
            _actorId = actor != null ? actor.BoundId : default;
            _clock = 0f;
            _demonstrate = true;
            _label.text = caption;
            _preferredIndex = cue == Cue.FirstCard ? ChooseOpeningCard(out _) : 0;
            _plate.gameObject.SetActive(caption.Length != 0);
            _plate.sizeDelta = new Vector2(Mathf.Clamp(_label.preferredWidth + 28f, 140f, _root.rect.width - 12f), 38);
            _root.SetAsLastSibling();
            _visible = true;
            Render();
        }

        public void ShowSpecial(TutorialOverlayUI overlay, bool demonstrate)
        {
            ShowCue(overlay, Cue.Special, "");
            _demonstrate = demonstrate;
            if (_visible) Render();
        }

        // A recommendation, not a gate: rank the actual cards against the actual fans, without changing either.
        internal static int ChooseOpeningCard(out int best)
        {
            best = int.MinValue;
            if (!CardSystem.HasInstance) return 0;
            var cards = CardSystem.Instance;
            int index = 0;
            for (int i = 0; i < cards.HandCount; i++)
            {
                var card = cards.GetCard(i);
                int score = OpeningResponse(card);
                if (score > best || (score == best && score != int.MinValue && card.Role == CardRole.Normal &&
                    cards.GetCard(index).Role != CardRole.Normal)) { best = score; index = i; }
            }
            return index;
        }

        internal static int OpeningResponse(CardDefinition card)
        {
            if (card == null || card.Role == CardRole.Utility || card.AudienceReaction == null || card.IsEncoreFever ||
                CardUseRestriction.IsBlocked(card) || !CardSystem.HasInstance || CardSystem.Instance.Config == null ||
                !AudienceRosterSystem.HasInstance) return int.MinValue;
            // Don't recommend a two-click target as the very first ordinary play.
            if (card.Role == CardRole.Special && SpecialAudience.IsAcceptingHits &&
                SpecialAudienceManager.Instance.RequireDropOnTarget && SpecialAudience.CurrentDropTarget != null &&
                card.TargetStage == SpecialAudienceManager.Instance.CurrentRequestType) return int.MinValue;
            var config = CardSystem.Instance.Config;
            int bonus = AugmentRuntime.Current.ResolveCardUpgrade(card.Id).AudienceReactionBonus;
            int score = 0;
            foreach (var fan in AudienceRosterSystem.Instance.Members)
                score += AudienceReactionResolver.Resolve(card.AudienceReaction, fan, card.TargetPreference,
                    config.AudienceDistanceMultipliers).Value + bonus;
            return score;
        }

        void Build(TutorialOverlayUI overlay)
        {
            var parentCanvas = overlay.GetComponentInParent<Canvas>();
            if (parentCanvas == null) return;
            _canvas = parentCanvas.rootCanvas;
            _root = new GameObject("TutorialStagehand", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _root.SetParent(_canvas.transform, false);
            _root.anchorMin = Vector2.zero; _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;
            var group = _root.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            for (int i = 0; i < _shade.Length; i++)
            {
                _shade[i] = Graphic("StageShade" + i, Vector2.zero);
                _shade[i].color = new Color32(19, 13, 25, 84);
                _shade[i].enabled = false;
            }
            _arrow = Graphic("GoArrow", new Vector2(69,38));
            _arrow.sprite = Resources.Load<Sprite>("TutorialGuide/GoArrow"); _arrow.preserveAspect = true;
            _point = Resources.Load<Sprite>("TutorialGuide/PawPoint");
            _tap = Resources.Load<Sprite>("TutorialGuide/PawTap");
            _paw = Graphic("RaccoonPaw", new Vector2(87,44));
            _fanBadge = MakeBadge("FanRequest");
            _cardBadge = MakeBadge("MatchingCard");
            _paw.preserveAspect = true;
            _paw.rectTransform.pivot = new Vector2(0, .54f);
            var plate = Graphic("HintPlate", new Vector2(360,38));
            plate.color = new Color32(32,23,36,237); _plate = plate.rectTransform;
            _label = new GameObject("Hint", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            _label.transform.SetParent(_plate,false);
            _label.rectTransform.anchorMin = Vector2.zero; _label.rectTransform.anchorMax = Vector2.one;
            _label.rectTransform.offsetMin = new Vector2(7, 0); _label.rectTransform.offsetMax = new Vector2(-7,0);
            _label.font = overlay.GuideFont; _label.fontSize = 21; _label.alignment = TextAnchor.MiddleCenter;
            _label.horizontalOverflow = HorizontalWrapMode.Overflow; _label.verticalOverflow = VerticalWrapMode.Overflow;
            _label.raycastTarget = false; _label.color = new Color32(255,244,214,255);
            _hand = FindFirstObjectByType<CardHandUI>(); _combo = FindFirstObjectByType<ComboTextUI>();
            _worldCamera = Camera.main;
        }

        Image Graphic(string label, Vector2 size)
        {
            var image = new GameObject(label, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(_root, false); image.raycastTarget = false;
            image.rectTransform.sizeDelta = size;
            return image;
        }
        TutorialRequestBadge MakeBadge(string id)
        {
            var badge = new GameObject(id, typeof(RectTransform), typeof(CanvasRenderer), typeof(TutorialRequestBadge)).GetComponent<TutorialRequestBadge>();
            badge.transform.SetParent(_root,false);
            badge.rectTransform.sizeDelta = Vector2.one * 41;
            badge.raycastTarget = false; badge.enabled = false;
            return badge;
        }
        Vector2 ScreenLocal(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screen,
                _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera, out var p);
            return p;
        }
        Vector2 OnRect(RectTransform rect, float x, float y)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            return ScreenLocal(RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ?
                null : canvas.worldCamera, rect.TransformPoint(rect.rect.min + Vector2.Scale(rect.rect.size, new Vector2(x,y)))));
        }
        Vector2 Inside(Vector2 p, Vector2 padding)
        {
            Vector2 half = Vector2.Max(Vector2.zero, _root.rect.size * .5f - padding);
            return new Vector2(Mathf.Clamp(p.x,-half.x,half.x), Mathf.Clamp(p.y,-half.y,half.y));
        }

        void OnEnable() => EventBus.Subscribe<HandChanged>(OnHandChanged);
        void OnHandChanged(HandChanged _) { _rereadHand = true; }
        void ClearQuietCards() { foreach (var image in _quietCards) image.enabled = false; }
        void QuietOtherCards()
        {
            if (!CardSystem.HasInstance || _hand == null) return;
            int used = 0;
            for (int i = 0; i < CardSystem.Instance.HandCount; i++)
            {
                if (i == _preferredIndex) continue;
                var view = _hand.GetView(i);
                var card = CardSystem.Instance.GetCard(i);
                if (view == null || card == null || card.Artwork == null) continue;
                if (used >= _quietCards.Count)
                {
                    var mask = Graphic("SoftCardShade", Vector2.zero);
                    mask.color = new Color(0,0,0,.20f); mask.preserveAspect = true;
                    mask.transform.SetAsFirstSibling(); _quietCards.Add(mask);
                }
                var image = _quietCards[used++];
                var rect = (RectTransform)view.transform;
                Vector2 a = OnRect(rect,0,0), z=OnRect(rect,1,1);
                image.sprite = card.Artwork; image.rectTransform.anchoredPosition = (a+z)*.5f;
                image.rectTransform.sizeDelta = new Vector2(Mathf.Abs(z.x-a.x),Mathf.Abs(z.y-a.y));
                image.enabled = true;
            }
            for (int i=used; i<_quietCards.Count; i++) _quietCards[i].enabled = false;
        }

        void LateUpdate()
        {
            if (!_visible) return;
            if (_cue == Cue.Fever && (_clock >= 1.15f || !FeverSystem.HasInstance || !FeverSystem.Instance.IsActive))
            { Hide(); return; } // Just a caption; the actual tutorial has already released every control.
            if (GameManager.HasInstance && !GameManager.Instance.IsPlaying)
            { _root.gameObject.SetActive(false); return; }
            _clock += Time.unscaledDeltaTime;
            Render();
        }

        void Render()
        {
            _root.gameObject.SetActive(true);
            var cue = _cue;
            bool focus = false;
            Vector2 lo = Vector2.zero, hi = Vector2.zero;
            if (cue == Cue.FirstCard && _rereadHand) { _preferredIndex = ChooseOpeningCard(out _); _rereadHand = false; }
            if (cue == Cue.FirstCard && CardDragHandler.Current == null) QuietOtherCards();
            else if (cue == Cue.FirstCard) ClearQuietCards();
            bool arrow = false, paw = false, flip = false;
            bool matchedTarget = false;
            float angle = 0;
            Vector2 pos = Vector2.zero, hand = Vector2.zero, caption = new Vector2(0, _root.rect.height * .24f);
            var slot = _hand != null ? _hand.GetView(_preferredIndex) : null;
            if (slot == null && _hand != null) slot = _hand.GetView(0);
            RectTransform card = slot != null ? (RectTransform)slot.transform : null;
            float beat = _clock % 2.35f;
            bool pressing = beat > .34f && beat < .60f;
            if (cue == Cue.FirstCard && card != null && CardDragHandler.Current == null)
            {
                Vector2 top = OnRect(card,.5f,1);
                lo = OnRect(card,0,0); hi = OnRect(card,1,1);
                if (CardSystem.HasInstance)
                    for (int i = 0; i < CardSystem.Instance.HandCount; i++)
                    {
                        var v = _hand.GetView(i);
                        if (v == null) continue;
                        var r = (RectTransform)v.transform;
                        lo = Vector2.Min(lo,OnRect(r,0,0)); hi = Vector2.Max(hi,OnRect(r,1,1));
                    }
                focus = true;
                // Above the card: neither image masks the artwork, the label or the player's pointer.
                arrow = paw = true; angle = 0;
                pos = top + new Vector2(-52, 15);
                hand = top + new Vector2(1, 16 + (pressing ? -5 : 2));
                // Every other loop demonstrates the equally valid upward drag.
                if (Mathf.FloorToInt(_clock / 2.35f) % 2 == 1 && beat < 1.35f)
                    hand.y += 56f * Mathf.Clamp01((beat - .42f)/.65f);
                caption = top + new Vector2(0, 99);
            }
            else if ((cue == Cue.Response || cue == Cue.Inspect) && _actor != null &&
                     _actor.BoundId.Equals(_actorId) && _worldCamera != null && _actor.gameObject.activeInHierarchy)
            {
                Vector2 fan = ScreenLocal(_worldCamera.WorldToScreenPoint(_actor.PreferenceHoverCenter));
                var sr = _actor.CharacterRenderer;
                if (sr != null && cue == Cue.Response)
                {
                    lo = ScreenLocal(_worldCamera.WorldToScreenPoint(sr.bounds.min));
                    hi = ScreenLocal(_worldCamera.WorldToScreenPoint(sr.bounds.max));
                    focus = true;
                }
                arrow = true; pos = fan + new Vector2(-56, 0);
                paw = cue == Cue.Inspect; hand = fan + new Vector2(16, 12);
                caption = fan + new Vector2(0,64);
            }
            else if (cue == Cue.Meter && _combo != null && _combo.FeverGuideAnchor != null)
            {
                var meter = _combo.FeverGuideAnchor;
                lo = OnRect(meter,0,0); hi = OnRect(meter,1,1); focus = _clock < 1.25f;
                arrow = true;
                pos = OnRect(meter,.00f,.5f) + new Vector2(-43, 0);
                caption = OnRect(meter,.5f,0) + new Vector2(-22,-30);
            }
            else if (cue == Cue.Special)
            {
                var target = SpecialAudience.CurrentDropTarget;
                if (target != null && target.IsActive && target.HitCollider != null && target.WorldCamera != null)
                {
                    var bounds = target.HitCollider.bounds;
                    Vector2 fan = ScreenLocal(target.WorldCamera.WorldToScreenPoint(bounds.center));
                    var edge = ScreenLocal(target.WorldCamera.WorldToScreenPoint(bounds.min));
                    if (card != null && SpecialAudienceManager.HasInstance && CardSystem.HasInstance)
                    {
                        var requested = SpecialAudienceManager.Instance.CurrentRequestType;
                        var def = CardSystem.Instance.GetCard(_preferredIndex);
                        matchedTarget = def != null && def.Role == CardRole.Special && def.TargetStage == requested;
                        if (matchedTarget)
                        {
                            _fanBadge.SetStage(requested); _cardBadge.SetStage(requested);
                            var top = ScreenLocal(target.WorldCamera.WorldToScreenPoint(bounds.max));
                            float hop = _clock < .32f ? 8f*Mathf.Sin(_clock*Mathf.PI/.32f) : 0f;
                            _fanBadge.rectTransform.anchoredPosition = Inside(new Vector2(top.x,top.y+hop),Vector2.one*22);
                            _cardBadge.rectTransform.anchoredPosition = Inside(OnRect(card,.90f,.94f),Vector2.one*22);
                            if (_demonstrate && _clock < .65f)
                            { focus = true; lo = edge; hi = top; }
                        }
                    }
                    flip = fan.x < -_root.rect.width * .28f;
                    arrow = true; pos = fan + new Vector2((flip ? 1 : -1) * (Mathf.Abs(edge.x-fan.x) + 34f),0);
                    paw = _demonstrate && card != null && CardDragHandler.Current == null && CardDragHandler.TapArmed == null;
                    if (paw)
                    {
                        float t = Mathf.SmoothStep(0,1,Mathf.Clamp01((beat-.40f)/.82f));
                        hand = Vector2.Lerp(OnRect(card,.5f,.83f), fan + new Vector2(10,8), t);
                    }
                }
            }
            _arrow.enabled = arrow; _paw.enabled = paw;
            _fanBadge.enabled = _cardBadge.enabled = matchedTarget;
            // This is a non-interactive window, never a second thought-focus filter or drag blocker.
            Spotlight(focus && !AudienceThoughtFocus.CurrentPreference.HasValue && CardDragHandler.Current == null, lo, hi);
            float pulse = Mathf.Round((1f - Mathf.Cos(beat*5.35f))*2);
            _arrow.rectTransform.anchoredPosition = Inside(pos + (angle < 0 ? Vector2.down : flip ? Vector2.left : Vector2.right)*pulse, new Vector2(38,36));
            _arrow.rectTransform.localRotation = Quaternion.Euler(0,0,flip ? 180 : angle);
            _paw.sprite = pressing ? _tap : _point;
            _paw.rectTransform.localRotation = Quaternion.Euler(0,0,cue == Cue.FirstCard ? 18 : 5);
            _paw.rectTransform.anchoredPosition = Inside(hand,new Vector2(87,34));
            if (_plate.gameObject.activeSelf)
                _plate.anchoredPosition = Inside(caption, _plate.sizeDelta*.5f + new Vector2(6,8));
        }

        void Spotlight(bool active, Vector2 a, Vector2 b)
        {
            for (int i = 0; i < _shade.Length; i++) _shade[i].enabled = active;
            if (!active) return;
            Rect r = _root.rect;
            Vector2 lo = Vector2.Max(r.min, Vector2.Min(a,b) - new Vector2(13,10));
            Vector2 hi = Vector2.Min(r.max, Vector2.Max(a,b) + new Vector2(13,10));
            ShadeRect(0, r.min, new Vector2(lo.x,r.yMax));
            ShadeRect(1, new Vector2(hi.x,r.yMin), r.max);
            ShadeRect(2, new Vector2(lo.x,r.yMin), new Vector2(hi.x,lo.y));
            ShadeRect(3, new Vector2(lo.x,hi.y), new Vector2(hi.x,r.yMax));
        }
        void ShadeRect(int i, Vector2 a, Vector2 b)
        {
            var rt = _shade[i].rectTransform;
            rt.sizeDelta = Vector2.Max(Vector2.zero,b-a); rt.anchoredPosition = (a+b)*.5f;
        }

        public void Hide() { _visible = false; if (_root != null) _root.gameObject.SetActive(false); }
        void OnDisable() { EventBus.Unsubscribe<HandChanged>(OnHandChanged); Hide(); }
        void OnDestroy() { if (_root != null) Destroy(_root.gameObject); }
    }
}
