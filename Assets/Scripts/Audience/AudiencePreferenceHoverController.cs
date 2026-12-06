using GameJamKit;
using UnityEngine;
using UnityEngine.EventSystems;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ContextStage
{
    /// <summary>
    /// Reads the pointer once per frame and reveals the preference of the
    /// front-most regular audience member after a continuous hover.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudiencePreferenceHoverController : MonoBehaviour
    {
        [SerializeField] AudiencePreferenceHoverConfig config;
        [SerializeField] AudienceRosterPresenter presenter;
        [SerializeField] Camera worldCamera;
        [SerializeField] AudienceHoverDialogueView dialogueView;

        AudienceMemberActor _hoveredActor;
        bool _dismissedUntilPointerMoves;
        Vector2 _lastPointerPosition;
        Vector2 _dismissedAt;
        float _hoverElapsed;
        bool _revealed;
        bool _dialogueShown;
        bool _revealAllPreferences;
        AudienceId _lastDialogueActor;
        int _lastDialogueIndex = -1;
        AudienceThoughtFocus _thoughtFocus;
        AudienceReactionPreview _reactionPreview;
        SpriteRenderer _moodIcon;
        float _moodIconShownAt;
        static int _effectsLayer = -1;

        /// <summary>카드 호버 미리보기와 '알아낸 관객' 기록. 설정이 없으면 null.</summary>
        public AudienceReactionPreview ReactionPreview => _reactionPreview;
        public AudiencePreferenceHoverConfig Config => config;

        /// <summary>[튜토리얼 전용] 현재 테두리가 표시된 대상. 없으면 null.</summary>
        public AudienceMemberActor RevealedActor => _revealed ? _hoveredActor : null;

        /// <summary>[연출 전용] false 인 동안 호버로 성향을 볼 수 없다 (정전). 연출이 끝나면 반드시 true 로.</summary>
        public bool RevealAllowed { get; set; } = true;

        void Awake()
        {
            if (presenter == null)
                presenter = GetComponentInParent<AudienceRosterPresenter>();
            if (worldCamera == null)
                worldCamera = Camera.main;
            if (dialogueView == null)
                dialogueView = GetComponent<AudienceHoverDialogueView>();
            if (dialogueView == null)
                dialogueView = gameObject.AddComponent<AudienceHoverDialogueView>();
            dialogueView.Configure(config, worldCamera);
            _thoughtFocus = gameObject.AddComponent<AudienceThoughtFocus>();

            if (config != null && presenter != null)
            {
                // 카드 호버 미리보기(개혁안 D). 씬·프리팹을 바꾸지 않도록 설정 에셋으로만 연결한다.
                _reactionPreview = gameObject.AddComponent<AudienceReactionPreview>();
                _reactionPreview.Configure(config.ReactionPreview, config, presenter, this);
                return;
            }

            Debug.LogError(
                "[AudiencePreferenceHover] Config and AudienceRosterPresenter are required.",
                this);
            enabled = false;
        }

        /// <summary>모든 관객의 취향 테두리를 항상 보이게 하거나 끈다.</summary>
        public void SetAllPreferencesRevealed(bool revealed)
        {
            _revealAllPreferences = RevealForStage(StageRuntimeDirector.CurrentStage, revealed);
            if (presenter != null)
                presenter.SetAllPreferencesRevealed(_revealAllPreferences, config);
        }
        internal static bool RevealForStage(StageDefinition stage, bool augmented) =>
            augmented || stage?.StageId == "stage_01";

        void OnEnable()
        {
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<StageRuntimeApplied>(OnStageApplied);
            RefreshPersistentReveal();
        }

        void OnStageApplied(StageRuntimeApplied _) => RefreshPersistentReveal();

        void RefreshPersistentReveal() => SetAllPreferencesRevealed(
            AugmentRuntime.Current.RevealAudiencePreferences && !PerformanceIntroDirector.DefersPreferenceReveal);

        void OnDisable()
        {
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<StageRuntimeApplied>(OnStageApplied);
            if (presenter != null)
                presenter.SetAllPreferencesRevealed(false, config);
            _dismissedUntilPointerMoves = false;
            ClearHover();
            if (dialogueView != null) dialogueView.Hide(immediate: true);
        }

        void Update()
        {
            // ESC can be consumed by another popup, and a direct Main test may not
            // have an active PausePopup. Dismiss the thought even without Paused.
            if (_hoveredActor != null && EscapePressed())
            {
                _dismissedAt = _lastPointerPosition;
                _dismissedUntilPointerMoves = true;
                ClearHover();
                return;
            }
            if (!CanInspectAudience() ||
                !TryReadPointerPosition(
                    out Vector2 screenPosition,
                    out int pointerId,
                    out bool isTouch) ||
                IsPointerOverUI(pointerId, isTouch) ||
                worldCamera == null)
            {
                ClearHover();
                return;
            }

            if (_dismissedUntilPointerMoves)
            {
                if ((screenPosition - _dismissedAt).sqrMagnitude < 16f) return;
                _dismissedUntilPointerMoves = false;
            }
            _lastPointerPosition = screenPosition;

            float depth = worldCamera.WorldToScreenPoint(
                presenter.MemberRoot.position).z;
            if (depth <= 0f)
            {
                ClearHover();
                return;
            }

            Vector3 worldPoint3 = worldCamera.ScreenToWorldPoint(
                new Vector3(screenPosition.x, screenPosition.y, depth));
            if (!presenter.TryGetPreferenceHoverTarget(
                    worldPoint3,
                    out AudienceMemberActor target))
            {
                ClearHover();
                return;
            }

            if (target != _hoveredActor)
            {
                ClearHover();
                _hoveredActor = target;
                _hoveredActor.SetInspectionHold(true);
            }

            _hoverElapsed += Time.unscaledDeltaTime;
            if (!_revealed && _hoverElapsed >= config.RevealDelay)
            {
                _revealed = true;
                // 물어봤다: 마우스를 올려 테두리를 드러낸 관객은 이번 공연 동안 '알아낸 관객'이다. 처음이면 도장을 찍는다.
                if (_reactionPreview != null)
                    _reactionPreview.DiscoverByInspection(_hoveredActor.BoundId);
                if (!_revealAllPreferences)
                {
                    _hoveredActor.SetPreferenceReveal(
                        true,
                        config.GetColor(_hoveredActor.Snapshot.Preference),
                        config.OutlineThickness);
                }
            }
            if (_revealed) UpdateMoodIcon();

            if (_dialogueShown || _hoverElapsed < config.DialogueDelay) return;

            int previousIndex = _lastDialogueActor == _hoveredActor.BoundId
                ? _lastDialogueIndex
                : -1;
            string dialogue = config.GetRandomDialogue(
                _hoveredActor.Snapshot.Preference,
                _hoveredActor.Snapshot.Stage,
                previousIndex,
                out int selectedIndex);
            _dialogueShown = true;
            _lastDialogueActor = _hoveredActor.BoundId;
            _lastDialogueIndex = selectedIndex;
            if (!string.IsNullOrWhiteSpace(dialogue))
                _thoughtFocus.Begin(worldCamera, _hoveredActor);
            dialogueView.Show(
                _hoveredActor,
                dialogue,
                config.GetColor(_hoveredActor.Snapshot.Preference));
        }

        bool CanInspectAudience()
        {
            if (!RevealAllowed) return false;

            if (!GameJamKit.GameManager.HasInstance ||
                !GameJamKit.GameManager.Instance.IsPlaying)
                return false;

            if (CardDragHandler.Current != null)
                return false;

            return true;
        }

        static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        void OnGameStateChanged(GameStateChanged change)
        {
            if (change.Current != GameState.Playing && _hoveredActor != null)
                ClearHover();
        }

        static bool IsPointerOverUI(int pointerId, bool isTouch)
        {
            if (EventSystem.current == null) return false;

            return isTouch
                ? EventSystem.current.IsPointerOverGameObject(pointerId)
                : EventSystem.current.IsPointerOverGameObject();
        }

        // ---------------- 살펴본 관객의 기분 아이콘 ----------------

        /// <summary>
        /// 테두리가 드러난 동안 몸통 오른쪽 옆에 지금 기분(잔잔 ~ / 신남 🔥)을 띄운다.
        /// 튜토리얼 몰입 상태 단계의 아이콘과 같은 자리·같은 그림이다. 기분이 바뀌면 바로 바뀐다.
        /// </summary>
        void UpdateMoodIcon()
        {
            AudienceMemberActor actor = _hoveredActor;
            Sprite sprite = actor != null ? config.MoodIconFor(actor.Snapshot.Stage) : null;
            if (sprite == null || sprite.bounds.size.y <= 0f)
            {
                HideMoodIcon();
                return;
            }

            if (_moodIcon == null) _moodIcon = CreateMoodIcon();
            if (_moodIcon.sprite != sprite || !_moodIcon.gameObject.activeSelf)
            {
                _moodIcon.sprite = sprite;
                _moodIconShownAt = Time.unscaledTime;
            }

            SpriteRenderer body = actor.CharacterRenderer;
            Bounds bounds = body != null ? body.bounds : new Bounds(actor.PreferenceHoverCenter, Vector3.one);
            float height = config.InspectMoodIconHeight;
            _moodIcon.transform.position = new Vector3(
                bounds.max.x + config.InspectMoodIconGap + height * 0.5f, bounds.center.y, bounds.center.z);

            // 튀어나왔다가(0.2초) 박자에 맞춰 살짝 뛴다
            float since = Time.unscaledTime - _moodIconShownAt;
            float pop = since < 0.12f
                ? Mathf.Lerp(0.3f, 1.2f, since / 0.12f)
                : Mathf.Lerp(1.2f, 1f, Mathf.Clamp01((since - 0.12f) / 0.1f));
            float beat = 1f + 0.08f * (0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f / 1.1f));
            float scale = height / sprite.bounds.size.y * pop * beat;
            _moodIcon.transform.localScale = new Vector3(scale, scale, 1f);

            // 속마음 집중 화면(Effects, 30999)과 튜토리얼 딤에 가려지지 않게 그 위에 둔다
            if (_effectsLayer < 0) _effectsLayer = SortingLayer.NameToID("Effects");
            _moodIcon.sortingLayerID = _effectsLayer;
            _moodIcon.sortingOrder = AudienceThoughtFocus.ForegroundOrder + 4;
            _moodIcon.gameObject.SetActive(true);
        }

        SpriteRenderer CreateMoodIcon()
        {
            var go = new GameObject("Inspect Mood Icon", typeof(SpriteRenderer));
            go.transform.SetParent(transform, false);
            var renderer = go.GetComponent<SpriteRenderer>();
            Material unlit = AudienceReactionPopup.UnlitIconMaterial;
            if (unlit != null) renderer.sharedMaterial = unlit;
            go.SetActive(false);
            return renderer;
        }

        void HideMoodIcon()
        {
            if (_moodIcon != null && _moodIcon.gameObject.activeSelf) _moodIcon.gameObject.SetActive(false);
        }

        /// <summary>[튜토리얼·검증용] 기분 아이콘이 지금 보이는가.</summary>
        public bool IsMoodIconShowing => _moodIcon != null && _moodIcon.gameObject.activeSelf;

        void ClearHover()
        {
            HideMoodIcon();
            _thoughtFocus?.End();
            if (_hoveredActor != null) _hoveredActor.SetInspectionHold(false);
            if (_hoveredActor != null && !_revealAllPreferences)
                _hoveredActor.SetPreferenceReveal(false, default, 0f);

            _hoveredActor = null;
            _hoverElapsed = 0f;
            _revealed = false;
            _dialogueShown = false;
            if (dialogueView != null) dialogueView.Hide(immediate: false);
        }

        static bool TryReadPointerPosition(
            out Vector2 position,
            out int pointerId,
            out bool isTouch)
        {
#if ENABLE_INPUT_SYSTEM
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null &&
                touchscreen.primaryTouch.press.isPressed)
            {
                position = touchscreen.primaryTouch.position.ReadValue();
                pointerId = touchscreen.primaryTouch.touchId.ReadValue();
                isTouch = true;
                return true;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                position = mouse.position.ReadValue();
                pointerId = -1;
                isTouch = false;
                return true;
            }

            position = default;
            pointerId = -1;
            isTouch = false;
            return false;
#else
            if (Input.touchCount > 0)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase != TouchPhase.Ended &&
                    touch.phase != TouchPhase.Canceled)
                {
                    position = touch.position;
                    pointerId = touch.fingerId;
                    isTouch = true;
                    return true;
                }
            }

            position = Input.mousePosition;
            pointerId = -1;
            isTouch = false;
            return true;
#endif
        }
    }
}
