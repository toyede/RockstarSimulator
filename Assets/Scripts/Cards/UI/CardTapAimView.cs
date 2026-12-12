using GameJamKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>Only the visible requested fan is clickable. The rest of the screen keeps its ordinary raycasts.</summary>
    public sealed class CardTapAimView : MonoBehaviour, IPointerClickHandler
    {
        CardDragHandler _card;
        SpecialAudienceDropTarget _target;
        RectTransform _rect, _parent;
        Canvas _canvas;
        CanvasGroup _aim;
        SpecialAudienceManager _manager;
        public static CardTapAimView Create(CardDragHandler card, SpecialAudienceDropTarget target, RectTransform parent)
        {
            var go = new GameObject("SelectedCardFanTarget", typeof(RectTransform), typeof(Image), typeof(CardTapAimView));
            var view = go.GetComponent<CardTapAimView>();
            view._rect = (RectTransform)go.transform; view._rect.SetParent(parent,false);
            view._card = card; view._target = target; view._parent = parent;
            view._aim = go.AddComponent<CanvasGroup>();
            view._manager = SpecialAudienceManager.Instance;
            var slot = card.GetComponent<CardSlotUI>();
            if (slot != null && slot.SniperBadgeSprite != null)
            {
                var badge = new GameObject("FanTarget", typeof(RectTransform), typeof(Image), typeof(Outline)).GetComponent<Image>();
                badge.rectTransform.SetParent(view._rect, false);
                badge.rectTransform.sizeDelta = Vector2.one * 42f;
                badge.rectTransform.anchoredPosition = new Vector2(0, -15);
                badge.sprite = slot.SniperBadgeSprite;
                badge.raycastTarget = false;
                badge.GetComponent<Outline>().effectColor = new Color32(18, 13, 32, 255);
            }
            view._manager.OnSpecialAudienceEnded += view.RequestEnded;
            view._canvas = parent.GetComponentInParent<Canvas>().rootCanvas;
            view._rect.anchorMin = view._rect.anchorMax = parent.pivot;
            var hit = go.GetComponent<Image>(); hit.color = Color.clear; hit.raycastTarget = true;
            var tip = new GameObject("TapHint", typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
            tip.transform.SetParent(go.transform,false);
            tip.rectTransform.anchorMin = tip.rectTransform.anchorMax = new Vector2(.5f,0);
            tip.rectTransform.sizeDelta = new Vector2(218,30); tip.rectTransform.anchoredPosition = new Vector2(0,-10);
            var overlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
            tip.font = overlay != null && overlay.GuideFont != null ? overlay.GuideFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tip.fontSize = 19; tip.alignment = TextAnchor.MiddleCenter; tip.color = new Color32(255,221,96,255);
            tip.text = GameLanguage.Pick("이 관객 클릭!", "Tap this fan!"); tip.raycastTarget = false;
            tip.GetComponent<Outline>().effectColor = new Color32(36,22,36,255);
            view.Layout();
            return view;
        }
        void OnDisable()
        {
            if (_manager != null) _manager.OnSpecialAudienceEnded -= RequestEnded;
        }
        void RequestEnded(HeatStage _, SpecialAudienceEndReason reason)
        {
            if (_card != null && _card == CardDragHandler.TapArmed) _card.CancelAim();
        }
        void LateUpdate()
        {
            if (_card == null) { Destroy(gameObject); return; }
            bool hidden = _manager != null && _manager.BossHold;
            _aim.alpha = hidden ? 0 : 1;
            _aim.blocksRaycasts = !hidden;
            if (hidden) return;
            if (!_card.AimStillValid(_target)) { _card.CancelAim(); return; }
            Layout();
        }
        void Layout()
        {
            Camera world = _target.WorldCamera;
            var hit = _target.HitCollider;
            if (world == null || hit == null) return;
            var b = hit.bounds;
            Camera ui = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_parent, world.WorldToScreenPoint(b.min), ui, out var a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_parent, world.WorldToScreenPoint(b.max), ui, out var z);
            _rect.anchoredPosition = (a+z)*.5f;
            _rect.sizeDelta = new Vector2(Mathf.Abs(z.x-a.x),Mathf.Abs(z.y-a.y));
        }
        public void OnPointerClick(PointerEventData e)
        {
            if (_manager != null && _manager.BossHold) return;
            if (e.button == PointerEventData.InputButton.Left && _card != null) _card.ConfirmAim(e.position);
        }
    }
}
