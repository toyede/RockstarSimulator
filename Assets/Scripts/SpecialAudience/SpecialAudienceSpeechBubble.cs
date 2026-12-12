using System;
using System.Collections.Generic;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>요청 카드를 실제 손패 그림으로 안내한다. 그림이 없을 때만 기존 문구로 대체한다.</summary>
    [DisallowMultipleComponent]
    public sealed class SpecialAudienceSpeechBubble : MonoBehaviour
    {
        /// <summary>요구 타입 한 줄. 문구와 색을 함께 관리한다.</summary>
        [Serializable]
        public struct BubbleLine
        {
            [Tooltip("이 요구일 때 띄울 문구")]
            public HeatStage stage;

            public string text;
            public Color color;
        }

        [Header("연결")]
        [SerializeField, Tooltip("비워두면 부모에서 찾는다. 크기·정렬 순서를 이 액터에 맞춘다")]
        SpecialAudienceCrowdActor actor;

        [SerializeField, Tooltip("문구를 표시할 TextMeshPro. 비워두면 이 오브젝트에서 찾거나 만든다")]
        TextMeshPro bubbleText;

        [SerializeField, Tooltip("선택 사항. 말풍선 배경 스프라이트가 생기면 여기에 연결한다")]
        SpriteRenderer bubbleBackground;

        [Header("문구 (요구 타입별)")]
        [SerializeField]
        List<BubbleLine> lines = new List<BubbleLine>
        {
            new BubbleLine
            {
                stage = HeatStage.Chill,
                text = "Chill;;",
                color = new Color(0.19f, 0.87f, 0.92f, 1f),
            },
            new BubbleLine
            {
                stage = HeatStage.Singalong,
                text = "Singalong♪",
                color = new Color(0.72f, 0.55f, 1f, 1f),
            },
            new BubbleLine
            {
                stage = HeatStage.Mosh,
                text = "Mosh!",
                color = new Color(1f, 0.36f, 0.32f, 1f),
            },
        };

        [SerializeField, Tooltip("표에 없는 요구가 들어왔을 때의 문구. 비우면 아무것도 띄우지 않는다")]
        string fallbackText = string.Empty;

        [Header("리듬")]
        [SerializeField, Min(0.1f), Tooltip("말풍선이 다시 뜨기까지의 간격(초)")]
        float popInterval = 1.5f;

        [SerializeField, Min(0f), Tooltip("등장 직후 첫 말풍선까지 기다리는 시간(초)")]
        float firstPopDelay = 0.25f;

        [SerializeField, Min(0.05f), Tooltip("떠 있는 시간(초). popInterval 보다 짧아야 깜빡인다")]
        float visibleDuration = 0.9f;

        [SerializeField, Min(0.01f), Tooltip("톡 튀어나오는 시간(초)")]
        float popInDuration = 0.12f;

        [SerializeField, Min(0.01f), Tooltip("사라지는 시간(초)")]
        float fadeOutDuration = 0.2f;

        [Header("배치")]
        [SerializeField, Tooltip("액터 발밑 기준 오프셋. 액터 크기에 비례해서 적용된다")]
        Vector3 localOffset = new Vector3(0f, 1.5f, 0f);

        [SerializeField, Min(0.01f), Tooltip("말풍선 자체의 크기 배율")]
        float bubbleScale = 1f;

        [SerializeField, Min(0.01f), Tooltip("톡 튀어나올 때의 최대 크기 배율")]
        float popPeakScale = 1.2f;

        [SerializeField, Tooltip("본체보다 앞에 그려지도록 하는 정렬 보정")]
        int sortingOrderBonus = 20;

        [SerializeField] string sortingLayer = "Effects";

        [SerializeField, Min(0.1f)] float fontSize = 3f;

        // ---------------- 상태 ----------------

        bool _requestActive;      // 특별 관객이 요구를 들고 무대에 있는가
        bool _showing;            // 지금 말풍선이 떠 있는가
        float _elapsed;           // 현재 말풍선의 경과 시간
        float _nextPopAt;         // 다음 말풍선 시각
        string _currentText = string.Empty;
        Color _currentColor = Color.white;

        float VisibleTotal => popInDuration + visibleDuration + fadeOutDuration;

        // The picture and the card share the exact same runtime artwork. Keep the old text
        // as a fallback for a future request without a corresponding card.
        RectTransform _screen, _popup;
        Image _picture, _clock, _reticle;
        MissionAssistPixel _check, _arrow;
        float _age, _out;
        int _side;
        bool _pictureRequest, _hit;
        HeatStage _request;
        CardHandUI _hand;

        bool TryPicture(HeatStage type)
        {
            CardCatalog cards = CardCatalog.LoadDefault();
            if (cards == null) return false;
            foreach (var c in cards.Definitions)
            {
                if (c == null || c.Role != CardRole.Special || c.TargetStage != type) continue;
                var artwork = CardRuntimePresentation.Resolve(c).Artwork;
                if (artwork == null) continue;
                if (_screen == null) BuildPicture();
                _picture.sprite = artwork;
                _picture.enabled = true;
                _check.enabled = false;
                _age = _out = 0;
                _hit = false;
                _side = 0;
                _request = type;
                _screen.gameObject.SetActive(true);
                if (_hand == null) _hand = FindFirstObjectByType<CardHandUI>();
                return true;
            }
            return false;
        }

        void BuildPicture()
        {
            var go = new GameObject("FanRequest", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _screen = (RectTransform)go.transform;
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 104;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = .5f;

            RectTransform Child(Transform parent, string name, float w, float h)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.sizeDelta = new Vector2(w, h);
                return rect;
            }
            Image Art(Transform parent, string name, float w, float h)
            {
                var image = Child(parent, name, w, h).gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                return image;
            }
            Color32 dark = new Color32(25, 17, 31, 255);
            Color32 cream = new Color32(255, 243, 213, 255);
            _popup = Child(_screen, "Request", 78, 84);
            _popup.gameObject.AddComponent<MissionAssistPixel>().Set(MissionAssistPixel.Shape.Plate, dark, cream);
            _arrow = Child(_popup, "Pointer", 24, 24).gameObject.AddComponent<MissionAssistPixel>();
            _arrow.Set(MissionAssistPixel.Shape.Down, cream, dark);
            var clip = Child(_popup, "Crop", 66, 63);
            clip.anchoredPosition = new Vector2(0, 4);
            clip.gameObject.AddComponent<RectMask2D>();
            _picture = Art(clip, "RequestedCard", 66, 99);
            _check = Child(_popup, "Hit", 56, 56).gameObject.AddComponent<MissionAssistPixel>();
            _check.Set(MissionAssistPixel.Shape.Check, new Color32(107, 247, 199, 255), dark);
            _clock = Art(_popup, "TimeLeft", 66, 5);
            _clock.rectTransform.pivot = new Vector2(0, .5f);
            _clock.rectTransform.anchoredPosition = new Vector2(-33, -33);
            _reticle = Art(_screen, "DragTarget", 42, 42);
            _reticle.gameObject.AddComponent<UnityEngine.UI.Outline>().effectColor = dark;
            _reticle.enabled = false;
        }

        void OnDestroy()
        {
            if (_screen != null) Destroy(_screen.gameObject);
        }

        void Dismiss()
        {
            if (_screen != null) _screen.gameObject.SetActive(false);
            _pictureRequest = false;
        }

        void LateUpdate()
        {
            if (!_pictureRequest) return;
            if (!GameManager.HasInstance || GameManager.Instance.State == GameState.GameOver ||
                GameManager.Instance.State == GameState.Ready) { Dismiss(); return; }
            var target = SpecialAudience.CurrentDropTarget;
            bool closing = _out > 0;
            bool visible = GameManager.Instance.IsPlaying && SpecialAudienceManager.HasInstance &&
                !SpecialAudienceManager.Instance.BossHold && (closing || (target != null && target.IsActive &&
                target.WorldCamera != null && target.HitCollider != null));
            if (_screen.gameObject.activeSelf != visible) _screen.gameObject.SetActive(visible);
            if (!visible) return;
            if (closing)
            {
                _out -= Time.deltaTime;
                _popup.localScale = Vector3.one * Mathf.Clamp01(_out / .14f);
                if (_out <= 0) Dismiss();
                return;
            }
            var b = target.HitCollider.bounds;
            Vector3 position = target.WorldCamera.WorldToScreenPoint(b.center);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_screen, position, null, out var center);
            // Keep the request on the inner shoulder, clear of the score and the stopwatch.
            // The first frame can still be near the spawn point. Re-evaluate before
            // the bubble reaches either HUD, not after it has crossed the score.
            if (_side == 0 || Mathf.Abs(center.x) > _screen.rect.width * .12f)
                _side = center.x > 0 ? -1 : 1;
            int side = _side;
            Rect bounds = _screen.rect;
            float x = Mathf.Clamp(center.x + 163 * side, bounds.xMin + 48, bounds.xMax - 48);
            float y = Mathf.Clamp(center.y + 44, bounds.yMin + 96, bounds.yMax - 56);
            if (x > bounds.width * .20f) y = Mathf.Min(y, bounds.yMax - bounds.height * .41f);
            _popup.anchoredPosition = new Vector2(x, y);
            _arrow.rectTransform.anchoredPosition = new Vector2(-45 * side, 0);
            _arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -90 * side);
            float left = SpecialAudienceManager.Instance.RemainingNormalized;
            _clock.enabled = !MissionCueSheetView.GuestClock;
            _clock.color = left < .25f ? new Color32(255, 112, 96, 255) : new Color32(106, 242, 201, 255);
            _clock.rectTransform.sizeDelta = new Vector2(66 * left, 5);
            _age += Time.deltaTime;
            _popup.localScale = Vector3.one * (1 + .13f * Mathf.Sin(Mathf.Clamp01(_age / .28f) * Mathf.PI));
            var drag = CardDragHandler.Current;
            _reticle.enabled = drag != null && drag.Card != null && drag.Card.Role == CardRole.Special &&
                !CardInput.Locked && !CardUseRestriction.IsBlocked(drag.Card) &&
                drag.Card.TargetStage == _request && _hand != null && _hand.GetView(drag.HandIndex) != null;
            if (_reticle.enabled)
            {
                _reticle.sprite = _hand.GetView(drag.HandIndex).SniperBadgeSprite;
                _reticle.enabled = _reticle.sprite != null;
                _reticle.rectTransform.anchoredPosition = center + new Vector2(0, -15);
            }
        }

        void Awake()
        {
            if (actor == null) actor = GetComponentInParent<SpecialAudienceCrowdActor>();

            EnsureText();
            Hide();
        }

        void EnsureText()
        {
            if (bubbleText == null) bubbleText = GetComponent<TextMeshPro>();
            if (bubbleText == null) bubbleText = gameObject.AddComponent<TextMeshPro>();

            bubbleText.alignment = TextAlignmentOptions.Center;
            bubbleText.enableWordWrapping = false;
            bubbleText.raycastTarget = false;
            bubbleText.fontSize = fontSize;
            // Legacy prefabs used Default. Speech is UI, not part of the venue wash.
            string layer = string.IsNullOrEmpty(sortingLayer) || sortingLayer == "Default"
                ? "Effects" : sortingLayer;
            bubbleText.renderer.sortingLayerName = layer;
            if (bubbleBackground != null) bubbleBackground.sortingLayerName = layer;
        }

        void OnEnable()
        {
            EventBus.Subscribe<SpecialAudienceSpawned>(OnSpawned);
            EventBus.Subscribe<SpecialAudienceEnded>(OnEnded);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<SpecialAudienceSpawned>(OnSpawned);
            Dismiss();
            EventBus.Unsubscribe<SpecialAudienceEnded>(OnEnded);
            Hide();
            _requestActive = false;
        }

        // ---------------- 이벤트 ----------------

        void OnSpawned(SpecialAudienceSpawned e)
        {
            Dismiss();
            _requestActive = false;
            Hide();
            _pictureRequest = TryPicture(e.RequestType);
            if (_pictureRequest) return;
            if (!TryResolveLine(e.RequestType, out _currentText, out _currentColor))
            {
                _requestActive = false;
                Hide();
                return;
            }

            _requestActive = true;
            _nextPopAt = Time.time + firstPopDelay;
            Hide();
        }

        /// <summary>
        /// 성공이든 만료든 요구가 끝나면 말풍선은 즉시 사라진다.
        /// (성공 시 액터는 잠깐 더 환호하지만, 이미 이룬 요구를 계속 외치면 어색하다)
        /// </summary>
        void OnEnded(SpecialAudienceEnded e)
        {
            if (_pictureRequest)
            {
                _hit = e.Reason == SpecialAudienceEndReason.SpecialHit;
                _out = _hit ? .38f : .14f;
                _clock.enabled = false;
                _picture.enabled = !_hit;
                _reticle.enabled = false;
                _check.enabled = _hit;
            }
            _requestActive = false;
            Hide();
        }

        bool TryResolveLine(HeatStage stage, out string text, out Color color)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].stage != stage) continue;

                text = lines[i].text;
                color = lines[i].color;
                return !string.IsNullOrEmpty(text);
            }

            text = fallbackText;
            color = Color.white;
            return !string.IsNullOrEmpty(text);
        }

        // ---------------- 매 프레임 ----------------

        void Update()
        {
            // 액터가 아직 자리를 못 잡았거나 숨어 있으면 말풍선도 나오지 않는다
            bool actorVisible = actor == null || actor.IsActive;
            if (!_requestActive || !actorVisible)
            {
                if (_showing) Hide();
                return;
            }

            if (!_showing)
            {
                if (Time.time < _nextPopAt) return;
                Pop();
            }

            _elapsed += Time.deltaTime;
            if (_elapsed >= VisibleTotal)
            {
                Hide();
                // 다음 말풍선은 "이번 말풍선이 뜨기 시작한 시점 + 간격" 기준으로 잡는다.
                // 표시 시간을 늘려도 리듬이 밀리지 않는다.
                _nextPopAt = Time.time + Mathf.Max(0f, popInterval - VisibleTotal);
                return;
            }

            ApplyVisual();
        }

        void Pop()
        {
            _showing = true;
            _elapsed = 0f;

            bubbleText.text = _currentText;
            bubbleText.enabled = true;
            if (bubbleBackground != null) bubbleBackground.enabled = true;
        }

        /// <summary>
        /// 매 프레임 경과 시간으로부터 위치·크기·투명도를 새로 만든다.
        /// 액터가 줄을 옮기면 크기·정렬 순서가 바뀌므로 여기서 계속 따라간다.
        /// </summary>
        void ApplyVisual()
        {
            float actorScale = actor != null ? actor.CurrentVisualScale : 1f;

            transform.localPosition = localOffset * actorScale;

            float punch = _elapsed < popInDuration
                ? Mathf.Lerp(0f, popPeakScale, _elapsed / popInDuration)
                : Mathf.Lerp(popPeakScale, 1f, Mathf.Clamp01((_elapsed - popInDuration) / 0.15f));
            transform.localScale = Vector3.one * (bubbleScale * actorScale * punch);

            float fadeElapsed = _elapsed - (popInDuration + visibleDuration);
            float alpha = fadeElapsed <= 0f
                ? 1f
                : 1f - Mathf.Clamp01(fadeElapsed / fadeOutDuration);

            Color color = _currentColor;
            color.a = alpha;
            bubbleText.color = color;

            if (bubbleBackground != null)
            {
                Color backgroundColor = bubbleBackground.color;
                backgroundColor.a = alpha;
                bubbleBackground.color = backgroundColor;
            }

            int order = (actor != null && actor.CharacterRenderer != null
                ? actor.CharacterRenderer.sortingOrder
                : 0) + sortingOrderBonus;
            bubbleText.renderer.sortingOrder = order;
            if (bubbleBackground != null) bubbleBackground.sortingOrder = order - 1;
        }

        void Hide()
        {
            _showing = false;
            _elapsed = 0f;
            if (bubbleText != null)
            {
                bubbleText.text = string.Empty;
                bubbleText.enabled = false;
            }
            if (bubbleBackground != null) bubbleBackground.enabled = false;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            popInterval = Mathf.Max(0.1f, popInterval);
            visibleDuration = Mathf.Max(0.05f, visibleDuration);
            if (bubbleText != null) bubbleText.fontSize = fontSize;
        }

        [ContextMenu("Debug/Pop Chill")] void DebugChill() => DebugPop(HeatStage.Chill);
        [ContextMenu("Debug/Pop Singalong")] void DebugSingalong() => DebugPop(HeatStage.Singalong);
        [ContextMenu("Debug/Pop Mosh")] void DebugMosh() => DebugPop(HeatStage.Mosh);

        void DebugPop(HeatStage stage)
        {
            EnsureText();
            if (!TryResolveLine(stage, out _currentText, out _currentColor)) return;

            _requestActive = true;
            _nextPopAt = Time.time;
            Hide();
        }
#endif
    }
}
