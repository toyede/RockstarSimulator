using System.Collections;
using System.Collections.Generic;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 개혁안 D. 손패 카드를 꾹 누르거나(짧게 누르면 카드를 낸다) 카드를 끄는 동안,
    /// 플레이어가 이미 알아낸 관객 머리 위에 예상 반응(좋아함·시큰둥·싫어함)을 흐리게 띄운다.
    /// 카드 반응으로 관객의 취향을 처음 알아내면 '알아냄!' 도장을 찍고, 도장은 그 관객 몸통 가운데의 작은 표시로 내려앉는다.
    /// '알아낸 관객' 목록은 공연 단위로 메모리에만 두고, 관객이 떠나거나 무대가 바뀌면 지운다.
    /// AudiencePreferenceHoverController가 런타임에 붙이고 Configure 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudienceReactionPreview : MonoBehaviour
    {
        /// <summary>꾹 누르기 미리보기를 배운 기록. 튜토리얼에서 직접 해 보거나, 건너뛴 뒤 첫 안내를 보면 남는다.</summary>
        public const string HoldHintSeenKey = "hold_preview_hint_seen";

        const int SparkCount = 6;
        const float SparkSeconds = 0.5f;
        const float SlamSeconds = 0.12f;
        const float ShakeSeconds = 0.3f;
        const float MaxStampStep = 1f / 30f; // 첫 사용 때 생기는 긴 프레임이 연출을 통째로 건너뛰지 않게
        const float StampBurstLift = 0.22f;  // 한 번에 여럿 찍힐 때 붙어 선 관객의 도장이 겹치지 않게 조금씩 올린다
        const int HintSortingOrder = 140;

        sealed class StampView
        {
            public Transform Root;
            public SpriteRenderer Plate, Face;
            public TextMeshPro Label;
            public readonly SpriteRenderer[] Sparks = new SpriteRenderer[SparkCount];
            public float Width, Height, SparkScale;
            public Vector3 FaceScale;
        }

        AudienceReactionPreviewConfig _config;
        AudiencePreferenceHoverConfig _revealConfig;
        AudienceRosterPresenter _presenter;
        AudiencePreferenceHoverController _hoverController;

        readonly HashSet<AudienceId> _known = new HashSet<AudienceId>();
        readonly Dictionary<AudienceId, SpriteRenderer> _icons = new Dictionary<AudienceId, SpriteRenderer>(10);
        readonly List<AudienceId> _iconKeys = new List<AudienceId>(10);
        readonly Stack<SpriteRenderer> _pool = new Stack<SpriteRenderer>(10);
        readonly HashSet<AudienceId> _visibleThisFrame = new HashSet<AudienceId>();
        readonly Dictionary<AudienceId, Coroutine> _flashes = new Dictionary<AudienceId, Coroutine>();

        // '알아냄' 도장과 알아낸 관객 표시
        readonly Dictionary<AudienceId, Coroutine> _stampRoutines = new Dictionary<AudienceId, Coroutine>();
        readonly Dictionary<AudienceId, StampView> _activeStamps = new Dictionary<AudienceId, StampView>();
        readonly Stack<StampView> _stampPool = new Stack<StampView>(3);
        // 도장이 아직 내려앉는 중인 관객의 표시 진행도(0~1). 없으면 표시를 그대로 보인다.
        readonly Dictionary<AudienceId, float> _markReveal = new Dictionary<AudienceId, float>();
        readonly Dictionary<AudienceId, SpriteRenderer> _marks = new Dictionary<AudienceId, SpriteRenderer>(10);
        readonly List<AudienceId> _markKeys = new List<AudienceId>(10);
        int _burstFrame = -1;
        int _burstIndex;
        static Sprite s_markSprite, s_plateSprite, s_sparkSprite;
        static int s_effectsLayer = -1;

        // 튜토리얼을 건너뛴 플레이어의 첫 발견 안내
        Canvas _hintCanvas;
        CanvasGroup _hintGroup;
        RectTransform _hintPlate;
        TextMeshProUGUI _hintText;
        float _hintStartAt, _hintSeconds;

        CardDefinition _previewCard;
        CardDragHandler _source;
        uint _binding;
        float _dwell;
        Image _meter;
        void UpdateMeter(CardDragHandler source)
        {
            bool visible = source != null && !TutorialFlow.IsRunning && HoldProgress < 1f;
            if (visible)
            {
                if (!_meter)
                {
                    _meter = new GameObject("Preview charge", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                    _meter.color = new Color32(255, 221, 125, 255);
                    _meter.raycastTarget = false;
                }
                var r = _meter.rectTransform;
                if (r.parent != source.transform) r.SetParent(source.transform, false);
                r.anchorMin = new Vector2(.1f,.94f);
                r.anchorMax = new Vector2(.1f + .8f * HoldProgress,.94f);
                r.offsetMin = Vector2.zero;
                r.offsetMax = new Vector2(0,4);
            }
            if (_meter) _meter.enabled = visible;
        }
        float _previewSince;
        Transform _iconRoot;

        public AudienceReactionPreviewMode Mode =>
            _config != null ? _config.Mode : AudienceReactionPreviewMode.Off;

        public AudienceReactionPreviewConfig Config => _config;

        /// <summary>[검증용] 지금 예상 반응을 띄우고 있는 관객 수.</summary>
        public int VisibleIconCount => _visibleThisFrame.Count;
        internal bool IsVisibleFor(AudienceId id) => _visibleThisFrame.Contains(id);

        /// <summary>[검증용] 지금 몸통 가운데 '알아냄' 표시가 붙은 관객 수.</summary>
        public int VisibleMarkCount => _marks.Count;

        /// <summary>[검증용] 지금 재생 중인 '알아냄' 도장 수.</summary>
        public int ActiveStampCount => _activeStamps.Count;

        /// <summary>지금 미리보기 대상인 카드(꾹 누름·드래그). 없으면 null.</summary>
        public CardDefinition CurrentCard => _previewCard;

        /// <summary>카드를 누른 뒤 미리보기가 뜨기까지의 진행도(0~1). 튜토리얼 게이지용.</summary>
        public float HoldProgress =>
            _previewCard == null || _config == null ? 0f :
            _dwell <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - _previewSince) / _dwell);

        /// <summary>알아낸 관객 몸통에 붙는 표시 그림. 튜토리얼 자막 아이콘으로도 쓴다.</summary>
        public Sprite KnownMarkSprite =>
            _config != null && _config.KnownMarkSprite != null ? _config.KnownMarkSprite : RoadKit.Art("eye");

        public void Configure(
            AudienceReactionPreviewConfig config,
            AudiencePreferenceHoverConfig revealConfig,
            AudienceRosterPresenter presenter,
            AudiencePreferenceHoverController hoverController)
        {
            _config = config;
            _revealConfig = revealConfig;
            _presenter = presenter;
            _hoverController = hoverController;
            // 짧게 누르기(카드 사용)와 꾹 누르기(미리보기)의 경계를 한 값으로 맞춘다.
            if (config != null) CardDragHandler.HoldThreshold = config.ShowDelay;
        }

        /// <summary>그 관객을 '알아낸 관객'으로 조용히 기록한다(도장 없이 표시만). 이미 알면 아무 일도 하지 않는다.</summary>
        public bool MarkKnown(AudienceId id) => id.IsValid && _known.Add(id);

        /// <summary>
        /// 관객을 살펴봐서(마우스 올리기·꾹 누르기) 처음 알아냈다. 카드 반응 때와 같은 '알아냄!' 도장을 찍되,
        /// 반응을 받은 게 아니므로 '좋아함' 얼굴은 넣지 않는다. 처음 알아낸 관객이면 true.
        /// </summary>
        public bool DiscoverByInspection(AudienceId id)
        {
            if (!MarkKnown(id)) return false;
            if (AugmentRuntime.Current.RevealAudiencePreferences || Mode == AudienceReactionPreviewMode.Off) return true;
            PlayDiscovery(id, withFace: false);
            EventBus.Raise(new AudiencePreferenceDiscovered(id, byInspection: true));
            return true;
        }

        public bool IsKnown(AudienceId id) =>
            _known.Contains(id) || AugmentRuntime.Current.RevealAudiencePreferences;

        /// <summary>[튜토리얼·검증용] 알아낸 관객 목록과 표시를 비운다.</summary>
        public void ClearKnown()
        {
            _known.Clear();
            StopAllStamps();
            ReleaseAllMarks();
        }

        void OnEnable()
        {
            EventBus.Subscribe<AudienceCardReacted>(OnAudienceCardReacted);
            EventBus.Subscribe<AudienceDeparted>(OnAudienceDeparted);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<StageRuntimeApplied>(OnStageApplied);
        }

        void OnDisable()
        {
            UpdateMeter(null);
            EventBus.Unsubscribe<AudienceCardReacted>(OnAudienceCardReacted);
            EventBus.Unsubscribe<AudienceDeparted>(OnAudienceDeparted);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<StageRuntimeApplied>(OnStageApplied);
            StopAllFlashes();
            StopAllStamps();
            ReleaseAllMarks();
            HideAll(immediate: true);
            HideHint();
        }

        void OnDestroy()
        {
            if (_meter) Destroy(_meter.gameObject);
            if (_iconRoot != null) Destroy(_iconRoot.gameObject);
            if (_hintCanvas != null) Destroy(_hintCanvas.gameObject);
        }

        // 맞혔다: 최고 반응(같은 색 + 기분 일치)을 받은 관객은 그 순간 알아낸 관객이 된다.
        void OnAudienceCardReacted(AudienceCardReacted e)
        {
            if (!e.HasGridContext || e.ColumnDistance != 0 || !e.MoodMatched) return;
            AudienceId id = e.Current.Id;
            if (!MarkKnown(id)) return;
            if (AugmentRuntime.Current.RevealAudiencePreferences || Mode == AudienceReactionPreviewMode.Off) return;
            PlayDiscovery(id);
            EventBus.Raise(new AudiencePreferenceDiscovered(id));
        }

        void OnAudienceDeparted(AudienceDeparted e)
        {
            AudienceId id = e.Audience.Id;
            _known.Remove(id);
            StopFlash(id);
            StopStamp(id);
            HideMark(id);
            if (_icons.TryGetValue(id, out SpriteRenderer icon))
            {
                _icons.Remove(id);
                Release(icon);
            }
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready) ResetForNewPerformance();
        }

        void OnStageApplied(StageRuntimeApplied _) => ResetForNewPerformance();

        void ResetForNewPerformance()
        {
            _known.Clear();
            StopAllFlashes();
            StopAllStamps();
            ReleaseAllMarks();
            HideAll(immediate: true);
            HideHint();
        }

        void LateUpdate()
        {
            _visibleThisFrame.Clear();
            var source = CardDragHandler.Current ?? CardDragHandler.Pressed ?? CardDragHandler.Hovered;
            CardDefinition card = ResolvePreviewCard(source);
            float dwell = source != null && source == CardDragHandler.Hovered && CardDragHandler.Current == null &&
                          CardDragHandler.Pressed == null ? .5f : (_config != null ? _config.ShowDelay : .4f);
            uint binding = source != null ? source.BindingVersion : 0;
            if (card != _previewCard || source != _source || binding != _binding)
            {
                _binding = binding;
                _source = source;
                _previewCard = card;
                _previewSince = Time.unscaledTime;
            }

            _dwell = dwell;
            UpdateMeter(card != null ? source : null);
            if (card != null &&
                HoldProgress >= 1f &&
                CardSystem.HasInstance)
            {
                IReadOnlyList<AudienceSnapshot> members = AudienceRoster.Members;
                bool all = _config.Mode == AudienceReactionPreviewMode.All;
                for (int i = 0; i < members.Count; i++)
                {
                    AudienceSnapshot member = members[i];
                    if (!all && !IsKnown(member.Id)) continue;
                    if (!_presenter.TryGetActor(member.Id, out AudienceMemberActor actor) ||
                        actor.ReactionPopup == null) continue;
                    if (!CardSystem.Instance.TryPreviewAudienceReaction(
                            card, member, out AudienceReactionResult reaction)) continue;

                    // 점수는 0이어도 몰입도가 깎이는 반응은 싫어하는 표정으로 예고한다.
                    if (reaction.DisplayValue != reaction.Value)
                        reaction = reaction.WithValue(reaction.DisplayValue);
                    Sprite sprite = _config.SpriteFor(reaction.Value);
                    if (sprite == null) continue;
                    ShowIcon(actor, sprite, reaction);
                    _visibleThisFrame.Add(member.Id);
                }
            }

            FadeOutHidden();
            UpdateMarks();
            UpdateHint();
        }

        CardDefinition ResolvePreviewCard(CardDragHandler handler)
        {
            if (_config == null || _presenter == null ||
                _config.Mode == AudienceReactionPreviewMode.Off ||
                !GameManager.HasInstance || !GameManager.Instance.IsPlaying ||
                !CardSystem.HasInstance)
                return null;

            if (CardInput.Locked || CardDragHandler.TapArmed != null) return null;
            if (handler == null || !handler.isActiveAndEnabled) return null;

            // UI 카드는 프리팹 인스턴스라 손패 데이터와 같은 객체가 아니다. 손패 쪽 데이터로 계산하고,
            // 사용이 끝났거나 손패가 바뀐 카드(Id 불일치)는 미리보지 않는다.
            CardDefinition shown = handler.Card;
            CardDefinition card = CardSystem.Instance.GetCard(handler.HandIndex);
            if (shown == null || card == null || card.Role == CardRole.Utility ||
                card.Id != shown.Id || CardUseRestriction.IsBlocked(card))
                return null;
            return card;
        }

        void ShowIcon(AudienceMemberActor actor, Sprite sprite, AudienceReactionResult reaction)
        {
            int value = reaction.Value;
            bool strong = reaction.Tier == AudienceReactionTier.None
                ? actor.ReactionPopup.IsStrongPositive(value) || actor.ReactionPopup.IsStrongNegative(value)
                : (value > 0 && reaction.Tier == AudienceReactionTier.Best) ||
                  (value < 0 && reaction.Tier == AudienceReactionTier.Worst);
            float targetAlpha = Mathf.Clamp01(_config.AlphaFor(value) + (strong ? .16f : 0f));
            AudienceId id = actor.BoundId;
            if (!_icons.TryGetValue(id, out SpriteRenderer icon) || icon == null)
            {
                icon = Acquire();
                _icons[id] = icon;
            }

            icon.sprite = sprite;
            Transform t = icon.transform;
            t.position = actor.ReactionPopup.RestWorldPosition + (Vector3)_config.WorldOffset;
            float height = sprite.bounds.size.y;
            float scale = height > 0f ? _config.IconWorldHeight / height : 1f;
            scale *= strong ? 1.24f : value == 0 ? .90f : 1f;
            t.localScale = new Vector3(scale, scale, 1f);

            SpriteRenderer body = actor.CharacterRenderer;
            if (body != null) icon.sortingLayerID = body.sortingLayerID;
            icon.sortingOrder = actor.SortingOrder + _config.SortingOrderOffset;

            Color color = Color.white; // Only card preferences use hue. Expressions and size carry predictions.
            color.a = Mathf.MoveTowards(
                icon.gameObject.activeSelf ? icon.color.a : 0f,
                targetAlpha,
                _config.FadeSpeed * Time.unscaledDeltaTime);
            icon.color = color;
            icon.gameObject.SetActive(true);
        }

        void FadeOutHidden()
        {
            if (_icons.Count == 0) return;
            _iconKeys.Clear();
            foreach (KeyValuePair<AudienceId, SpriteRenderer> pair in _icons)
                if (!_visibleThisFrame.Contains(pair.Key)) _iconKeys.Add(pair.Key);

            float step = (_config != null ? _config.FadeSpeed : 10f) * Time.unscaledDeltaTime;
            for (int i = 0; i < _iconKeys.Count; i++)
            {
                AudienceId id = _iconKeys[i];
                SpriteRenderer icon = _icons[id];
                if (icon == null) { _icons.Remove(id); continue; }
                Color color = icon.color;
                color.a = Mathf.MoveTowards(color.a, 0f, step);
                icon.color = color;
                if (color.a > 0f) continue;
                _icons.Remove(id);
                Release(icon);
            }
        }

        void HideAll(bool immediate)
        {
            _previewCard = null;
            _visibleThisFrame.Clear();
            if (!immediate) return;
            foreach (SpriteRenderer icon in _icons.Values) Release(icon);
            _icons.Clear();
        }

        Transform IconRoot
        {
            get
            {
                if (_iconRoot == null)
                {
                    _iconRoot = new GameObject("Audience Reaction Preview Icons").transform;
                    _iconRoot.SetParent(transform, false);
                }
                return _iconRoot;
            }
        }

        SpriteRenderer Acquire()
        {
            while (_pool.Count > 0)
            {
                SpriteRenderer pooled = _pool.Pop();
                if (pooled != null) return pooled;
            }

            return NewRenderer("Reaction Preview Icon", IconRoot);
        }

        static SpriteRenderer NewRenderer(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.SetActive(false);
            var renderer = go.GetComponent<SpriteRenderer>();
            Material unlit = AudienceReactionPopup.UnlitIconMaterial;
            if (unlit != null) renderer.sharedMaterial = unlit;
            return renderer;
        }

        void Release(SpriteRenderer icon)
        {
            if (icon == null) return;
            icon.gameObject.SetActive(false);
            _pool.Push(icon);
        }

        // ---------------- '알아냄' ----------------

        void PlayDiscovery(AudienceId id, bool withFace = true)
        {
            if (_config == null || _presenter == null) return;
            if (!_presenter.TryGetActor(id, out AudienceMemberActor actor) || actor == null) return;

            // 같은 카드로 여럿을 알아내면 조금씩 늦게, 조금씩 높은 음으로 찍는다.
            if (_burstFrame != Time.frameCount)
            {
                _burstFrame = Time.frameCount;
                _burstIndex = 0;
            }
            int index = _burstIndex++;

            // 테두리가 숨은 무대: 그 관객의 취향 테두리를 자기 색으로 짧게 깜빡인다.
            if (_revealConfig != null && !_presenter.IsRevealingAllPreferences &&
                (_hoverController == null || _hoverController.RevealedActor != actor))
            {
                StopFlash(id);
                _flashes[id] = StartCoroutine(Flash(id, actor));
            }

            if (index >= _config.MaxStampsAtOnce) return; // 나머지는 도장 없이 표시만 바로 붙는다
            StopStamp(id);
            _markReveal[id] = 0f;
            _stampRoutines[id] = StartCoroutine(Stamp(
                id, actor, index * _config.StampStagger, 1f + index * _config.StampPitchStep, index * StampBurstLift,
                withFace));
            if (index == 0) TryShowFirstHint(actor);
        }

        IEnumerator Flash(AudienceId id, AudienceMemberActor actor)
        {
            Color color = _revealConfig.GetColor(actor.Snapshot.Preference);
            float thickness = _revealConfig.OutlineThickness;
            int count = _config.DiscoverFlashCount;
            float half = _config.DiscoverFlashDuration / (count * 2f);
            for (int i = 0; i < count; i++)
            {
                if (actor == null || !actor.IsBound || actor.BoundId != id) break;
                actor.SetPreferenceReveal(true, color, thickness);
                yield return new WaitForSecondsRealtime(half);
                if (actor == null || !actor.IsBound || actor.BoundId != id) break;
                if (!IsRevealedElsewhere(actor)) actor.SetPreferenceReveal(false, default, 0f);
                yield return new WaitForSecondsRealtime(half);
            }

            _flashes.Remove(id);
        }

        // 쾅 찍히고(1.6→1, 기울기·흔들림, 반짝이 터짐) → 안에 '좋아함' 얼굴이 튀어나오고 →
        // 줄어들며 몸통 가운데로 내려앉아 작은 표시가 된다.
        IEnumerator Stamp(AudienceId id, AudienceMemberActor actor, float delay, float pitch, float lift, bool withFace)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            if (!IsAlive(actor, id)) { EndStamp(id); yield break; }
            StampView view = AcquireStamp(actor);
            if (view == null) { EndStamp(id); yield break; }
            _activeStamps[id] = view;
            LayoutStamp(view, GameLanguage.Pick("알아냄!", "GOT IT!"), withFace);
            PlayStampSound(pitch);

            var stageCamera = Camera.main;
            float total = _config.StampSeconds;
            float land = _config.StampLandAt;
            float faceAt = _config.StampFaceAt;
            float worldScale = _config.StampWorldHeight / Mathf.Max(0.01f, view.Height);
            for (float t = 0f; t < total; t += Mathf.Min(Time.unscaledDeltaTime, MaxStampStep))
            {
                if (!IsAlive(actor, id)) break;
                float slam = Mathf.Clamp01(t / SlamSeconds);
                float scale = Mathf.Lerp(1.6f, 1f, 1f - (1f - slam) * (1f - slam));
                float shakeK = Mathf.Clamp01((t - SlamSeconds) / ShakeSeconds);
                float shake = t > SlamSeconds && shakeK < 1f ? Mathf.Sin((t - SlamSeconds) * 62f) * (1f - shakeK) : 0f;
                float angle = Mathf.Lerp(-14f, -6f, slam) + shake * 4f;

                float landK = t < land ? 0f : Mathf.Clamp01((t - land) / Mathf.Max(0.01f, total - land));
                float ease = landK * landK * (3f - 2f * landK);
                Vector3 head = StampAnchor(actor) + new Vector3(shake * 0.04f, lift, 0f);
                // Keep the pop above the crowd and away from the clock and combo HUD.
                if (stageCamera)
                {
                    var vp = stageCamera.WorldToViewportPoint(head);
                    float halfWidth = Mathf.Abs(stageCamera.WorldToViewportPoint(
                        head + stageCamera.transform.right * (view.Width * worldScale * .62f)).x - vp.x);
                    float inset = Mathf.Min(.17f, halfWidth + .012f);
                    vp.x = Mathf.Clamp(vp.x, (vp.y > .71f ? .15f : 0f) + inset,
                        (vp.y > .595f ? .72f : 1f) - inset);
                    vp.y = Mathf.Min(.94f, vp.y);
                    head = stageCamera.ViewportToWorldPoint(vp);
                }
                view.Root.position = Vector3.Lerp(head, BodyCenter(actor), ease);
                view.Root.localScale = Vector3.one * (worldScale * scale * Mathf.Lerp(1f, 0.25f, ease));
                view.Root.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(angle, 0f, ease));
                _markReveal[id] = Mathf.Clamp01((landK - 0.45f) / 0.55f);

                ApplyStampSorting(view, actor);
                SetStampAlpha(view, 1f - Mathf.Clamp01((landK - 0.55f) / 0.45f));
                UpdateStampFace(view, t - faceAt);
                UpdateSparks(view, t);
                yield return null;
            }

            EndStamp(id);
        }

        static bool IsAlive(AudienceMemberActor actor, AudienceId id) =>
            actor != null && actor.IsBound && actor.BoundId == id && actor.gameObject.activeInHierarchy;

        static Vector3 BodyCenter(AudienceMemberActor actor)
        {
            SpriteRenderer body = actor.CharacterRenderer;
            return body != null ? body.bounds.center : (Vector3)actor.PreferenceHoverCenter;
        }

        Vector3 StampAnchor(AudienceMemberActor actor) =>
            (actor.ReactionPopup != null
                ? actor.ReactionPopup.RestWorldPosition
                : BodyCenter(actor) + Vector3.up) + (Vector3)_config.StampOffset;

        StampView AcquireStamp(AudienceMemberActor actor)
        {
            TMP_FontAsset font = _config.StampFont;
            if (font == null && actor.ReactionPopup != null && actor.ReactionPopup.ValueText != null)
                font = actor.ReactionPopup.ValueText.font;
            if (font == null) return null;

            StampView view = null;
            while (view == null && _stampPool.Count > 0)
            {
                view = _stampPool.Pop();
                if (view.Root == null) view = null;
            }
            if (view == null) view = CreateStamp();
            if (view.Label.font != font) view.Label.font = font;
            view.Root.gameObject.SetActive(true);
            return view;
        }

        StampView CreateStamp()
        {
            var view = new StampView();
            view.Root = new GameObject("Discovery Stamp").transform;
            view.Root.SetParent(IconRoot, false);

            view.Plate = NewRenderer("Plate", view.Root);
            view.Plate.sprite=RoadKit.Art("H01");
            view.Plate.drawMode = SpriteDrawMode.Sliced;
            view.Plate.gameObject.SetActive(true);

            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshPro));
            label.transform.SetParent(view.Root, false);
            view.Label = label.GetComponent<TextMeshPro>();
            view.Label.fontSize = 8f;
            view.Label.fontStyle = FontStyles.Bold;
            view.Label.alignment = TextAlignmentOptions.Center;
            view.Label.textWrappingMode = TextWrappingModes.NoWrap;
            view.Label.overflowMode = TextOverflowModes.Overflow;

            view.Face = NewRenderer("Like Face", view.Root);
            view.Face.gameObject.SetActive(true);
            Sprite spark=RoadKit.Art("H02");
            for (int i = 0; i < SparkCount; i++)
            {
                view.Sparks[i] = NewRenderer("Sparkle", view.Root);
                view.Sparks[i].sprite = spark;
                view.Sparks[i].gameObject.SetActive(true);
            }
            return view;
        }

        // 글자 | 얼굴 자리를 판 안에 나란히 놓는다. 크기는 도장 자체 단위이고, 월드 크기는 루트 배율로 맞춘다.
        // 얼굴이 없으면(살펴봐서 알아냄) 글자만 판 가운데에 둔다.
        void LayoutStamp(StampView view, string text, bool withFace)
        {
            view.Label.text = text;
            view.Label.color = _config.StampColor;
            Vector2 size = view.Label.GetPreferredValues(text);
            float pad = size.y * 0.35f;
            float face = size.y * 1.15f;
            view.Width = withFace ? size.x + face + pad * 3f : size.x + pad * 2f;
            view.Height = Mathf.Max(size.y, face) + pad * 2f;
            view.Plate.size = new Vector2(view.Width, view.Height);
            view.Label.rectTransform.sizeDelta = size;
            view.Label.transform.localPosition = withFace ? new Vector3(-(face + pad) * 0.5f, 0f, 0f) : Vector3.zero;

            Sprite like = withFace ? _config.SpriteFor(1) : null;
            view.Face.sprite = like;
            float faceHeight = like != null ? like.bounds.size.y : 0f;
            view.FaceScale = Vector3.one * (faceHeight > 0f ? face / faceHeight : 1f);
            view.Face.transform.localPosition = new Vector3(view.Width * 0.5f - pad - face * 0.5f, 0f, 0f);

            Sprite spark = view.Sparks[0].sprite;
            float sparkHeight = spark != null ? spark.bounds.size.y : 0f;
            view.SparkScale = sparkHeight > 0f ? size.y * 0.55f / sparkHeight : 1f;
        }

        void ApplyStampSorting(StampView view, AudienceMemberActor actor)
        {
            // 머리 위 반응 숫자와 같은 Effects 레이어, 그보다 위. 튜토리얼 딤에 가려지지 않는 보상 순간이다.
            if (s_effectsLayer < 0) s_effectsLayer = SortingLayer.NameToID("Effects");
            int order = actor.SortingOrder + _config.SortingOrderOffset + 10;
            // 살펴보는 관객이면 속마음 집중 화면(30999)이 곧 깔린다. 도장이 그 아래로 묻히지 않게 올린다.
            if (_hoverController != null && _hoverController.RevealedActor == actor)
                order = Mathf.Max(order, AudienceThoughtFocus.ForegroundOrder + 2);
            view.Plate.sortingLayerID = s_effectsLayer;
            view.Plate.sortingOrder = order;
            view.Label.sortingLayerID = s_effectsLayer;
            view.Label.sortingOrder = order + 1;
            view.Face.sortingLayerID = s_effectsLayer;
            view.Face.sortingOrder = order + 2;
            for (int i = 0; i < SparkCount; i++)
            {
                view.Sparks[i].sortingLayerID = s_effectsLayer;
                view.Sparks[i].sortingOrder = order + 3;
            }
        }

        static void SetStampAlpha(StampView view, float alpha)
        {
            view.Plate.color = new Color(1f, 1f, 1f, alpha);
            view.Label.alpha = alpha;
            Color face = view.Face.color;
            face.a = alpha;
            view.Face.color = face;
        }

        // since: 얼굴이 나올 때부터 흐른 시간. 0→1.3→1 로 튀어나온다.
        static void UpdateStampFace(StampView view, float since)
        {
            bool show = since >= 0f && view.Face.sprite != null;
            view.Face.enabled = show;
            if (!show) return;
            float pop = since < 0.16f
                ? Mathf.Lerp(0.2f, 1.3f, since / 0.16f)
                : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((since - 0.16f) / 0.1f));
            view.Face.transform.localScale = view.FaceScale * pop;
        }

        static void UpdateSparks(StampView view, float t)
        {
            float k = Mathf.Clamp01(t / SparkSeconds);
            float travel = 1f - (1f - k) * (1f - k);
            for (int i = 0; i < SparkCount; i++)
            {
                SpriteRenderer spark = view.Sparks[i];
                spark.enabled = k < 1f;
                if (k >= 1f) continue;
                float angle = (i + 0.5f) / SparkCount * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(angle) * view.Width * 0.5f, Mathf.Sin(angle) * view.Height * 0.9f, 0f);
                spark.transform.localPosition = dir * Mathf.Lerp(0.7f, 1.45f, travel);
                spark.transform.localScale = Vector3.one * (view.SparkScale * (1f - 0.6f * k));
                spark.color = new Color(1f, 0.95f, 0.7f, 1f - k);
            }
        }

        void EndStamp(AudienceId id)
        {
            _stampRoutines.Remove(id);
            _markReveal.Remove(id);
            if (!_activeStamps.TryGetValue(id, out StampView view)) return;
            _activeStamps.Remove(id);
            if (view.Root == null) return;
            view.Root.gameObject.SetActive(false);
            _stampPool.Push(view);
        }

        void StopStamp(AudienceId id)
        {
            if (_stampRoutines.TryGetValue(id, out Coroutine routine) && routine != null) StopCoroutine(routine);
            EndStamp(id);
        }

        readonly List<AudienceId> _stampKeys = new List<AudienceId>(3);
        void StopAllStamps()
        {
            _stampKeys.Clear();
            _stampKeys.AddRange(_stampRoutines.Keys);
            foreach (AudienceId id in _activeStamps.Keys)
                if (!_stampKeys.Contains(id)) _stampKeys.Add(id);
            for (int i = 0; i < _stampKeys.Count; i++) StopStamp(_stampKeys[i]);
            _markReveal.Clear();
        }

        void PlayStampSound(float pitch)
        {
            if (AudienceCues.Stamp(pitch)) return;
            string id = _config.StampSfx;
            if (string.IsNullOrEmpty(id) || !AudioManager.HasInstance) return;
            SoundLibrary library = AudioManager.Instance.Library;
            SoundEntry entry = library != null ? library.Find(id) : null;
            AudioClip clip = entry != null ? entry.PickClip() : null;
            if (clip == null) { Sound.Play(id); return; }
            Sound.PlayClip(clip, entry.bus, entry.volume, entry.PickPitch() * pitch);
        }

        // 알아낸 관객마다 몸통 가운데에 작은 표시. 몸통과 같은 레이어·순서를 따라가 튜토리얼 딤·강조를 함께 받는다.
        void UpdateMarks()
        {
            bool show = _config != null && _presenter != null && Mode != AudienceReactionPreviewMode.Off &&
                        !AugmentRuntime.Current.RevealAudiencePreferences;
            if (_marks.Count > 0)
            {
                _markKeys.Clear();
                foreach (KeyValuePair<AudienceId, SpriteRenderer> pair in _marks)
                    if (!show || !_known.Contains(pair.Key)) _markKeys.Add(pair.Key);
                for (int i = 0; i < _markKeys.Count; i++) HideMark(_markKeys[i]);
            }
            if (!show || _known.Count == 0) return;

            Sprite sprite = KnownMarkSprite;
            float spriteHeight = sprite != null ? sprite.bounds.size.y : 0f;
            if (spriteHeight <= 0f) return;
            foreach (AudienceId id in _known)
            {
                float reveal = _markReveal.TryGetValue(id, out float r) ? r : 1f;
                if (reveal <= 0f || !_presenter.TryGetActor(id, out AudienceMemberActor actor) ||
                    !IsAlive(actor, id))
                {
                    HideMark(id);
                    continue;
                }

                if (!_marks.TryGetValue(id, out SpriteRenderer mark) || mark == null)
                {
                    mark = Acquire();
                    _marks[id] = mark;
                }
                mark.sprite = sprite;
                mark.transform.position = BodyCenter(actor);
                float scale = _config.KnownMarkWorldHeight / spriteHeight * Mathf.Lerp(1.6f, 1f, reveal);
                mark.transform.localScale = new Vector3(scale, scale, 1f);
                SpriteRenderer body = actor.CharacterRenderer;
                if (body != null) mark.sortingLayerID = body.sortingLayerID;
                mark.sortingOrder = actor.SortingOrder + _config.KnownMarkSortingOffset;
                mark.color = new Color(1f, 1f, 1f, _config.KnownMarkAlpha * reveal);
                mark.gameObject.SetActive(true);
            }
        }

        void HideMark(AudienceId id)
        {
            if (!_marks.TryGetValue(id, out SpriteRenderer mark)) return;
            _marks.Remove(id);
            Release(mark);
        }

        void ReleaseAllMarks()
        {
            foreach (SpriteRenderer mark in _marks.Values) Release(mark);
            _marks.Clear();
        }

        // ---------------- 건너뛴 플레이어 첫 안내 ----------------

        void TryShowFirstHint(AudienceMemberActor actor)
        {
            if (_config.FirstDiscoveryHintSeconds <= 0f || TutorialFlow.IsRunning ||
                Save.GetBool(HoldHintSeenKey, false)) return;
            TMP_FontAsset font = _config.StampFont;
            if (font == null && actor.ReactionPopup != null && actor.ReactionPopup.ValueText != null)
                font = actor.ReactionPopup.ValueText.font;
            if (font == null) return;

            Save.SetBool(HoldHintSeenKey, true);
            EnsureHint(font);
            string text = GameLanguage.Pick(
                "<color=#FFD24A>알아냈어요!</color> 카드에 마우스를 올리세요. 터치는 꾹!",
                "<color=#FFD24A>GOT IT!</color> Hover over a card (or hold on touch) to preview reactions.");
            _hintText.text = text;
            Vector2 size = _hintText.GetPreferredValues(text);
            _hintPlate.sizeDelta = new Vector2(size.x + 64f, Mathf.Max(64f, size.y + 26f));
            _hintStartAt = Time.unscaledTime + _config.StampSeconds * 0.5f; // 도장이 찍힌 뒤에 뜬다
            _hintSeconds = _config.FirstDiscoveryHintSeconds;
            _hintGroup.alpha = 0f;
            _hintCanvas.gameObject.SetActive(true);
        }

        void EnsureHint(TMP_FontAsset font)
        {
            if (_hintCanvas == null)
            {
                _hintCanvas = TourPrototypeUIFactory.CreateCanvas("DiscoveryHoldHint", HintSortingOrder);
                _hintGroup = _hintCanvas.gameObject.AddComponent<CanvasGroup>();
                _hintGroup.interactable = _hintGroup.blocksRaycasts = false;

                var plate = new GameObject("Plate", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                plate.transform.SetParent(_hintCanvas.transform, false);
            RoadKit.Skin(plate,"T07");
                plate.raycastTarget = false;
                _hintPlate = plate.rectTransform;
                _hintPlate.anchorMin = _hintPlate.anchorMax = new Vector2(0.5f, 0f);
                _hintPlate.pivot = new Vector2(0.5f, 0f);
                _hintPlate.anchoredPosition = new Vector2(0f, 300f); // 손패 바로 위


                _hintText = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI))
                    .GetComponent<TextMeshProUGUI>();
                _hintText.transform.SetParent(_hintPlate, false);
                _hintText.rectTransform.anchorMin = Vector2.zero;
                _hintText.rectTransform.anchorMax = Vector2.one;
                _hintText.rectTransform.offsetMin = _hintText.rectTransform.offsetMax = Vector2.zero;
                _hintText.fontSize = 34f;
                _hintText.fontStyle = FontStyles.Bold;
                _hintText.alignment = TextAlignmentOptions.Center;
                _hintText.textWrappingMode = TextWrappingModes.NoWrap;
                _hintText.color = new Color32(255, 244, 214, 255);
                _hintText.raycastTarget = false;
            }
            if (_hintText.font != font) _hintText.font = font;
        }

        void UpdateHint()
        {
            if (_hintCanvas == null || !_hintCanvas.gameObject.activeSelf) return;
            float t = Time.unscaledTime - _hintStartAt;
            if (t >= _hintSeconds) { HideHint(); return; }
            _hintGroup.alpha = t < 0f ? 0f : Mathf.Min(Mathf.Clamp01(t / 0.2f), Mathf.Clamp01((_hintSeconds - t) / 0.4f));
        }

        void HideHint()
        {
            if (_hintCanvas != null) _hintCanvas.gameObject.SetActive(false);
        }

        // ---------------- 임시 그림 (ART-08 이 오면 설정 에셋에 끼운다) ----------------

        // 흰 눈 + 검은 눈동자. 성향 색을 쓰지 않는 중립 표시.
        static Sprite MarkSprite()
        {
            if (s_markSprite != null) return s_markSprite;
            s_markSprite = PixelSprite(new[]
            {
                "....XXXXX....",
                "..XXWWWWWXX..",
                ".XWWWXXXWWWX.",
                "XWWWXXWXXWWWX",
                "XWWWXXXXXWWWX",
                ".XWWWXXXWWWX.",
                "..XXWWWWWXX..",
                "....XXXXX....",
            }, 16f, Vector4.zero);
            return s_markSprite;
        }

        // 어두운 판 + 노란 테두리. 9분할로 글자 길이에 맞춰 늘린다.
        static Sprite PlateSprite()
        {
            if (s_plateSprite != null) return s_plateSprite;
            s_plateSprite = PixelSprite(new[]
            {
                ".YYYYYYYYYY.",
                "YYYYYYYYYYYY",
                "YYDDDDDDDDYY",
                "YYDDDDDDDDYY",
                "YYDDDDDDDDYY",
                "YYDDDDDDDDYY",
                "YYDDDDDDDDYY",
                "YYDDDDDDDDYY",
                "YYYYYYYYYYYY",
                ".YYYYYYYYYY.",
            }, 16f, new Vector4(3f, 3f, 3f, 3f));
            return s_plateSprite;
        }

        static Sprite SparkSprite()
        {
            if (s_sparkSprite != null) return s_sparkSprite;
            s_sparkSprite = PixelSprite(new[]
            {
                "...W...",
                "...W...",
                "..WWW..",
                "WWWWWWW",
                "..WWW..",
                "...W...",
                "...W...",
            }, 16f, Vector4.zero);
            return s_sparkSprite;
        }

        // 글자 그림을 위에서부터 읽어 점 텍스처로 만든다. X 검정, W 흰색, Y 노랑, D 어두운 보라, 나머지 투명.
        static Sprite PixelSprite(string[] rows, float pixelsPerUnit, Vector4 border)
        {
            int height = rows.Length;
            int width = rows[0].Length;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                char c = rows[height - 1 - y][x];
                pixels[y * width + x] = c switch
                {
                    'X' => new Color32(17, 17, 17, 255),
                    'W' => new Color32(255, 255, 255, 255),
                    'Y' => new Color32(255, 210, 74, 255),
                    'D' => new Color32(28, 20, 36, 240),
                    _ => default
                };
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
                pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        bool IsRevealedElsewhere(AudienceMemberActor actor) =>
            _presenter.IsRevealingAllPreferences ||
            (_hoverController != null && _hoverController.RevealedActor == actor);

        void StopFlash(AudienceId id)
        {
            if (!_flashes.TryGetValue(id, out Coroutine routine)) return;
            if (routine != null) StopCoroutine(routine);
            _flashes.Remove(id);
        }

        void StopAllFlashes()
        {
            foreach (Coroutine routine in _flashes.Values)
                if (routine != null) StopCoroutine(routine);
            _flashes.Clear();
        }
    }
}
