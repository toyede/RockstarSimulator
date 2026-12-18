using System;
using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// One set of species animation variants for an audience preference and engagement stage.
    /// </summary>
    [Serializable]
    public struct AnimatedVariantGroup
    {
        public CrowdPreference preference;
        public AudienceEngagementStage stage;
        public SpriteAnimationClip[] variants;
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    [RequireComponent(typeof(AudienceReactionVFX))]
    public sealed class AudienceMemberActor : MonoBehaviour, IPoolable
    {
        [Header("Character")]
        [SerializeField] SpriteRenderer characterRenderer;
        [SerializeField] Sprite chillSprite;
        [SerializeField] Sprite singalongSprite;
        [SerializeField] Sprite moshSprite;
        [SerializeField] Color chillColor = Color.white;
        [SerializeField] Color singalongColor = Color.white;
        [SerializeField] Color moshColor = Color.white;

        [Header("Character Animation (optional per preference/stage)")]
        [Tooltip("Configured preference/stage pairs use animation. Missing pairs use the matching static sprite.")]
        [SerializeField] List<AnimatedVariantGroup> animatedVariants =
            new List<AnimatedVariantGroup>();

        readonly SpriteAnimationPlayer _animationPlayer =
            new SpriteAnimationPlayer();

        [Header("Departure Warning")]
        [SerializeField] GameObject warningRoot;
        [SerializeField] Transform warningFill;
        [SerializeField] SpriteRenderer warningBackgroundRenderer;
        [SerializeField] SpriteRenderer warningFillRenderer;
        [SerializeField] Color warningBackgroundColor = new Color(0.06f, 0.07f, 0.10f, 0.9f);
        [SerializeField] Color warningFillColor = new Color(0.95f, 0.19f, 0.16f, 1f);

        [Header("Crisis Warning")]
        [SerializeField] GameObject crisisWarningRoot;

        [Header("Card Reaction")]
        [SerializeField] AudienceReactionPopup reactionPopup;
        [SerializeField] AudienceReactionVFX reactionVFX;
        [SerializeField, Min(0f)] float loveItJumpDuration = 0.28f;
        [SerializeField, Min(0f)] float loveItJumpHeight = 0.38f;
        [SerializeField, Min(0f), Tooltip("'별로' 단계: 짧게 고개 젓기")] float headShakeDuration = 0.35f;
        [SerializeField, Min(0f)] float headShakeAngle = 9f;
        [SerializeField, Min(0f), Tooltip("'최악' 단계: 짧게 몸 흔들기")] float worstShakeDuration = 0.4f;
        [SerializeField, Min(0f)] float worstShakeDistance = 0.09f;

        [Header("Preference Hover")]
        [SerializeField] Collider2D preferenceHoverCollider;
        [SerializeField] SpecialAudienceOutline preferenceOutline;

        [Header("Motion")]
        [SerializeField, Min(0f)] float enterDuration = 0.6f;
        [SerializeField, Min(0f)] float exitDuration = 0.7f;
        [SerializeField, Min(0f)] float crisisExitDuration = 0.5f;
        [SerializeField, Min(0f)] float crisisHorizontalTravel = 3.2f;
        [SerializeField, Min(0f)] float enterDistance = 1.2f;
        [SerializeField, Min(0f)] float enterStartScale = 0.55f;
        [SerializeField, Min(0f)] float exitDistance = 1.6f;
        [SerializeField, Min(0.01f)] float layoutFollowSpeed = 4f;
        [SerializeField, Min(0f)] float reactionPulseDuration = 0.22f;
        [SerializeField, Min(0f)] float reactionPulseScale = 0.18f;
        [Header("Idle Motion (몰입도 단계별)")]
        [SerializeField, Tooltip("Calm — 차분하게 몸만 흔든다")]
        CrowdMotionProfile calmMotion = new CrowdMotionProfile
        {
            bobHeight = 0.03f, bobSpeed = 0.8f,
            swayAngle = 2f, swaySpeed = 0.6f,
            jumpHeight = 0f, jumpsPerSecond = 0f,
            speedVariance = 0.25f,
        };

        [SerializeField, Tooltip("Middle — 뚜렷하게 흔들고 기운다")]
        CrowdMotionProfile middleMotion = new CrowdMotionProfile
        {
            bobHeight = 0.08f, bobSpeed = 1.6f,
            swayAngle = 6f, swaySpeed = 1.3f,
            jumpHeight = 0f, jumpsPerSecond = 0f,
            speedVariance = 0.2f,
        };

        [SerializeField, Tooltip("Excited — 방방 뛴다 (착지 스쿼시 포함)")]
        CrowdMotionProfile excitedMotion = new CrowdMotionProfile
        {
            bobHeight = 0.04f, bobSpeed = 2f,
            swayAngle = 8f, swaySpeed = 2.2f,
            jumpHeight = 0.45f, jumpsPerSecond = 1.8f,
            airTimeRatio = 0.7f, squash = 0.15f,
            speedVariance = 0.15f,
        };

        [SerializeField, Min(0f), Tooltip("단계가 바뀔 때 움직임이 서서히 섞이는 시간(초)")]
        float motionBlendDuration = 0.6f;

        [SerializeField, Tooltip("좌우 반전을 개체마다 다르게 줘서 같은 스프라이트가 덜 반복돼 보이게 한다")]
        bool allowHorizontalFlip = true;

        [Header("Card-specific presentation (score-neutral)")]
        [SerializeField, Min(0.1f)] float cardMotionDuration = 0.9f;
        [SerializeField, Min(0f)] float moshSpreadDistance = 1f;
        float _cardMotionRemaining;
        float _arrivalDelay;
        string _motionCardId;
        bool _bossArrival;
        bool _arrivalCuePending;
        public void MarkBossArrivalCue() => _arrivalCuePending = true;
        float _gestureSide, _gestureSpread, _gestureDelay, _gestureStartedAt;
        int _gestureCue;
        static Material _warningMaterial;
        AudienceMoodShiftVFX _moodShiftVFX;

        /// <summary>Only positive reactions join the card's gesture; no engagement or score changes.</summary>
        public void PlayCardMotion(string cardId, int reactionValue,
            float groupCenter = 0f, float groupMin = 0f, float groupMax = 0f, float groupStart = -1f)
        {
            if (_exiting) return;
            if (reactionValue <= 0) { ResetCardMotion(); return; }
            _motionCardId = cardId;
            float x = _currentLayoutPosition.x;
            _gestureSide = Mathf.Abs(x - groupCenter) > 0.05f ? Mathf.Sign(x - groupCenter) : ((_boundId.Value & 1) == 0 ? -1f : 1f);
            _gestureSpread = groupMax - groupMin > 0.05f ? Mathf.Max(0f, moshSpreadDistance) : 0.12f;
            Camera camera = Camera.main;
            if (camera != null && camera.orthographic)
            {
                float worldEdge = camera.transform.position.x + _gestureSide * camera.orthographicSize * camera.aspect;
                float edge = transform.parent != null ? transform.parent.InverseTransformPoint(new Vector3(worldEdge, transform.position.y, 0)).x : worldEdge;
                _gestureSpread = Mathf.Min(_gestureSpread, Mathf.Max(0, _gestureSide * (edge - x) - 0.4f));
            }
            _gestureDelay = cardId == "hands_up" && groupMax > groupMin ? Mathf.InverseLerp(groupMin, groupMax, x) * 0.25f : 0f;
            _gestureStartedAt = groupStart >= 0 ? groupStart : Time.time;
            _gestureCue = 0;
            _cardMotionRemaining = cardMotionDuration + _gestureDelay;
        }

        void ResetCardMotion()
        {
            _cardMotionRemaining = 0f;
            _motionCardId = null;
            _gestureCue = 0;
        }

        // 에셋 없이 코드만으로 그리는 호응도 바용 1x1 흰색 스프라이트.
        // pixelsPerUnit=1이라 localScale이 곧 월드 유닛 크기가 된다.
        static Sprite _solidSprite;
        static Sprite SolidSprite
        {
            get
            {
                if (_solidSprite == null)
                {
                    var texture = new Texture2D(1, 1);
                    texture.SetPixel(0, 0, Color.white);
                    texture.Apply();
                    _solidSprite = Sprite.Create(
                        texture,
                        new Rect(0f, 0f, 1f, 1f),
                        new Vector2(0.5f, 0.5f),
                        1f);
                }
                return _solidSprite;
            }
        }

        AudienceSnapshot _snapshot;
        AudienceId _boundId;
        Vector3 _layoutPosition;
        float _layoutScale = 1f;
        // 실제로 화면에 그려지는 위치·크기. 재배치 시 목표값(_layoutPosition/_layoutScale)을
        // 향해 서서히 따라가며, 관객 수 변화로 인한 순간이동을 막는다.
        Vector3 _currentLayoutPosition;
        float _currentLayoutScale = 1f;
        AudienceRosterPresenter _depthLayout;
        bool _hasLayout;
        float _warningUpperBound = 33f;
        float _phase;

        // 개체별 편차 + 단계 전환 블렌드 (CrowdMemberView 와 같은 방식)
        CrowdMotionEvaluator.Variance _variance = CrowdMotionEvaluator.Variance.Identity;
        CrowdMotionProfile _motionFrom, _motionTo;
        float _motionBlend = 1f;
        AudienceEngagementStage _motionStage = AudienceEngagementStage.Calm;
        float _visibility;
        float _reactionPulseRemaining;
        float _reactionJumpRemaining;
        float _shakeRemaining;
        float _shakeDuration;
        bool _shakeIsWorst;
        float _exitElapsed;
        bool _exiting;
        AudienceExitStyle _exitStyle;
        float _exitDirection = 1f;
        Color _characterColor = Color.white;
        Action _exitCompleted;

        public AudienceId BoundId => _boundId;
        internal bool DepartureWarningVisible => !_exiting && warningRoot != null && warningRoot.activeSelf;
        public AudienceSnapshot Snapshot => _snapshot;
        public bool IsBound => _boundId.IsValid;
        internal void PlayFlagCheer()
        {
            if (IsBound && !_exiting) _reactionJumpRemaining = loveItJumpDuration;
        }

        /// <summary>캐릭터 본체 렌더러. 정전 실루엣 등 연출이 색을 덮어쓸 때 쓴다 (되돌리는 것은 연출 담당 책임).</summary>
        public SpriteRenderer CharacterRenderer => characterRenderer;
        internal void SetThoughtForeground(bool active) => preferenceOutline?.SetThoughtForeground(active);
        public AudienceReactionPopup ReactionPopup => reactionPopup;
        public AudienceReactionVFX ReactionVFX => reactionVFX;
        public Vector3 LayoutLocalPosition => _layoutPosition;
        bool _tutorialInspectionPose;
        bool _inspectionHold;
        bool _tutorialPlacement;
        Vector3 _restLayoutPosition;
        Vector2 _wanderOffset, _wanderTarget;
        float _wanderWait;
        uint _wanderSeed;
        Rect _walkArea;
        bool _hasWalkArea;
        int _floorSlot;
        bool _hasStableDepthOrder;
        Vector3 _walkExitStart, _walkExitTarget;
        float _walkExitDuration;
        [SerializeField, Min(.1f)] float lostInterestWalkSpeed = 2.1f;
        [Header("Engagement presentation")]
        [SerializeField, Range(.5f, 1f)] float middleGatherWidth = .85f;
        [SerializeField, Range(.5f, 1f)] float excitedGatherWidth = .75f;
        [SerializeField, Range(0f, 1f)] float calmWanderRadius = .55f;
        [SerializeField, Min(.01f)] float calmWalkSpeed = .24f;
        [SerializeField, Range(0f, 1f)] float calmSaturation = .4f;
        [SerializeField, Range(0f, 1f)] float middleSaturation = .75f;
        [SerializeField, Tooltip("하(Calm) 애니메이션 원본이 왼쪽을 보고 있으면 켠다. 걸을 때 걷는 방향을 보도록 좌우 반전 기준을 정한다")]
        bool calmSpritesFaceLeft = true;
        bool _hasWalkFacing;
        bool _walkFacingFlip;
        MaterialPropertyBlock _engagementProperties;
        float _saturation = 1f;
        static readonly int SaturationProperty = Shader.PropertyToID("_AudienceSaturation");
        public float PresentationSaturation(AudienceEngagementStage stage) =>
            stage == AudienceEngagementStage.Calm ? calmSaturation : stage == AudienceEngagementStage.Middle ? middleSaturation : 1f;
        public float PresentationGatherWidth(AudienceEngagementStage stage) =>
            stage == AudienceEngagementStage.Excited ? excitedGatherWidth : stage == AudienceEngagementStage.Middle ? middleGatherWidth : 1f;
        public float PresentationWanderRadius => calmWanderRadius;
        public float PresentationWalkSpeed => calmWalkSpeed;

        public void SetInspectionHold(bool held) => _inspectionHold = held;

        public void SetTutorialPlacement(bool enabled)
        {
            _tutorialPlacement = enabled;
            if (!_hasLayout) return;
            RefreshPresentationTarget();
            if (enabled)
            {
                _wanderOffset = _wanderTarget = Vector2.zero;
                _currentLayoutPosition = _layoutPosition;
            }
        }

        Rect _stageFloor;
        public void SetWalkArea(Rect area, int slot = 0, Rect stageFloor = default)
        {
            _stageFloor = stageFloor;
            _floorSlot = Mathf.Max(0, slot);
            _walkArea = area;
            _hasWalkArea = area.width > 0f && area.height > 0f;
            if (_hasLayout) RefreshPresentationTarget();
        }

        Vector3 OuterRestPosition()
        {
            if (!_hasWalkArea) return _restLayoutPosition;
            int id = _floorSlot;
            float side = (id & 1) == 0 ? -1f : 1f;
            int slot = (id / 2) % 10;
            float half = _walkArea.width * .5f;
            // Keep the middle open for engaged fans, but stagger quiet neighbours across
            // both rows instead of squeezing five bodies into one narrow strip by the wall.
            float lane = (slot % 5) / 4f;
            float depth = slot < 5 ? .25f : .75f;
            float inner = .58f;
            if (_stageFloor.width > 0)
            {
                inner = .28f;
                depth = (slot & 1) == 0 ? .19f : .83f;
                if (slot >= 5) lane += .065f;
            }
            float x = _walkArea.center.x + side * half * Mathf.Lerp(inner, .94f, lane);
            float y = Mathf.Lerp(_walkArea.yMin, _walkArea.yMax, depth);
            return new Vector3(x, y, _restLayoutPosition.z);
        }

        /// <summary>direction 쪽(x 부호)을 보려면 flipX 를 켜야 하는지. 원본 그림의 방향을 기준으로 한다.</summary>
        bool FlipToFace(float direction) =>
            calmSpritesFaceLeft ? direction > 0f : direction < 0f;

        void RefreshPresentationTarget()
        {
            if (_tutorialPlacement) { _layoutPosition = _restLayoutPosition; return; }
            float width = PresentationGatherWidth(_snapshot.Stage);
            _layoutPosition = new Vector3(_restLayoutPosition.x * width,
                _restLayoutPosition.y, _restLayoutPosition.z);
            if (_snapshot.Stage == AudienceEngagementStage.Calm)
                _layoutPosition = OuterRestPosition();
        }

        float NextWanderValue()
        {
            _wanderSeed = unchecked(_wanderSeed * 1664525u + 1013904223u);
            return (_wanderSeed & 0xFFFFFF) / 16777216f;
        }

        /// <summary>관객 확인 교육에서만 자세를 안정화한다. 풀 재사용 시 해제된다.</summary>
        public void SetTutorialInspectionPose(bool enabled)
        {
            _tutorialInspectionPose = enabled;
            if (enabled)
            {
                ResetCardMotion();
                _reactionPulseRemaining = _reactionJumpRemaining = _shakeRemaining = 0f;
            }
            ApplyTransform();
        }
        public float LayoutScale => _depthLayout != null
            ? _depthLayout.GetDepthScaleAtY(_layoutPosition.y) : _layoutScale;
        public int SortingOrder =>
            characterRenderer != null ? characterRenderer.sortingOrder : 0;
        public float GroundSortY
        {
            get
            {
                if (_exiting && _exitStyle == AudienceExitStyle.LostInterest)
                    return transform.position.y;
                Vector3 ground = _currentLayoutPosition + (Vector3)_wanderOffset;
                return transform.parent != null ? transform.parent.TransformPoint(ground).y : ground.y;
            }
        }
        public void ApplyDepthOrder(int order)
        {
            _hasStableDepthOrder = true;
            characterRenderer.sortingOrder = order;
            if (preferenceOutline != null) preferenceOutline.RefreshSourceSorting();
        }
        public Vector2 PreferenceHoverCenter =>
            preferenceHoverCollider != null
                ? preferenceHoverCollider.bounds.center
                : transform.position;

        void Awake()
        {
            _moodShiftVFX = GetComponent<AudienceMoodShiftVFX>();
            if (reactionVFX == null)
                reactionVFX = GetComponent<AudienceReactionVFX>();
            if (reactionVFX == null)
                reactionVFX = gameObject.AddComponent<AudienceReactionVFX>();

            if (characterRenderer == null ||
                chillSprite == null ||
                singalongSprite == null ||
                moshSprite == null ||
                warningRoot == null ||
                warningFill == null ||
                warningBackgroundRenderer == null ||
                warningFillRenderer == null ||
                reactionPopup == null ||
                !reactionPopup.IsConfigured)
            {
                Debug.LogError(
                    "[AudienceMemberActor] Prefab references are incomplete.",
                    this);
                enabled = false;
                return;
            }

            warningBackgroundRenderer.sprite=RoadKit.Art("X02");
            warningFillRenderer.sprite=RoadKit.Art("X02f");
            // The warning root already defines the world aspect. Normalize sprite bounds
            // once, and reveal the inner ink from its left endpoint in UpdateWarning.
            warningBackgroundRenderer.drawMode = warningFillRenderer.drawMode = SpriteDrawMode.Simple;
            var frame = warningBackgroundRenderer.sprite.bounds.size;
            warningBackgroundRenderer.transform.localScale = new Vector3(1f / frame.x, 1f / frame.y, 1f);
            warningBackgroundRenderer.color=Color.white;
            warningFillRenderer.color = warningFillColor;
            if (_warningMaterial == null)
                _warningMaterial = Resources.Load<Material>("Effects/AudienceWarningUnlit");
            if (_warningMaterial != null)
                warningBackgroundRenderer.sharedMaterial = warningFillRenderer.sharedMaterial = _warningMaterial;
            _animationPlayer.Bind(characterRenderer);
        }

        public void OnSpawned()
        {
            _tutorialPlacement = false;
            _depthLayout = null;
            _hasStableDepthOrder = false;
            _hasWalkArea = false;
            _stageFloor = default;
            _walkExitDuration = 0f;
            _inspectionHold = false;
            _wanderOffset = _wanderTarget = Vector2.zero;
            _wanderWait = 0f;
            _tutorialInspectionPose = false;
            ResetCardMotion();
            _arrivalDelay = 0f;
            _snapshot = default;
            _boundId = default;
            _visibility = 0f;
            _reactionPulseRemaining = 0f;
            _reactionJumpRemaining = 0f;
            _shakeRemaining = 0f;
            _exitElapsed = 0f;
            _exiting = false;
            _exitStyle = AudienceExitStyle.Default;
            _exitCompleted = null;
            _phase = UnityEngine.Random.value * Mathf.PI * 2f;
            ResetMotion();
            _hasLayout = false;
            _animationPlayer.Stop();
            if (warningRoot != null) warningRoot.SetActive(false);
            if (crisisWarningRoot != null)
                crisisWarningRoot.SetActive(false);
            if (reactionPopup != null) reactionPopup.ResetVisual();
            if (reactionVFX != null) reactionVFX.ResetVisual();
            SetPreferenceReveal(false, default, 0f);
            ApplyTransform();
        }

        public void OnDespawned()
        {
            _tutorialPlacement = false;
            AudienceDepthSorting.Unregister(this);
            _inspectionHold = false;
            _wanderOffset = _wanderTarget = Vector2.zero;
            _tutorialInspectionPose = false;
            ResetCardMotion();
            _snapshot = default;
            _boundId = default;
            _exitCompleted = null;
            _exiting = false;
            _exitStyle = AudienceExitStyle.Default;
            _animationPlayer.Stop();
            if (characterRenderer != null)
                characterRenderer.flipX = false;
            if (warningRoot != null) warningRoot.SetActive(false);
            if (crisisWarningRoot != null)
                crisisWarningRoot.SetActive(false);
            if (reactionPopup != null) reactionPopup.ResetVisual();
            if (reactionVFX != null) reactionVFX.ResetVisual();
            if (_moodShiftVFX != null) _moodShiftVFX.ResetVisual();
            SetPreferenceReveal(false, default, 0f);
        }

        public void Bind(AudienceSnapshot snapshot, float warningUpperBound)
        {
            if (!snapshot.Id.IsValid)
                throw new ArgumentException("Audience snapshot requires a valid id.", nameof(snapshot));

            _boundId = snapshot.Id;
            _rehearsalBear = false;
            _nextSigh = 0f;
            AudienceDepthSorting.Register(this, characterRenderer, snapshot.Id.Value,
                () => GroundSortY, ApplyDepthOrder);
            _inspectionHold = false;
            _wanderSeed = unchecked((uint)snapshot.Id.Value * 2654435761u);
            _wanderOffset = _wanderTarget = Vector2.zero;
            _hasWalkFacing = false;
            _wanderWait = .8f + NextWanderValue();
            _tutorialInspectionPose = false;
            ResetCardMotion();
            _arrivalDelay = (snapshot.Id.Value & 3) * 0.04f;
            _bossArrival = StageRuntimeDirector.CurrentStage != null && StageRuntimeDirector.CurrentStage.IsBoss;
            _arrivalCuePending = false;
            _warningUpperBound = Mathf.Max(0.01f, warningUpperBound);
            _visibility = 0f;
            _exiting = false;
            _exitStyle = AudienceExitStyle.Default;
            _exitElapsed = 0f;
            _hasLayout = false;
            _snapshot = snapshot;
            SetPreferenceReveal(false, default, 0f);
            ResetMotion();
            var engagementMaterial = Resources.Load<Material>("Audience/EngagementMaterial");
            if (engagementMaterial != null) characterRenderer.sharedMaterial = engagementMaterial;
            _saturation = PresentationSaturation(snapshot.Stage);
            ApplyVisual(snapshot.Preference, snapshot.Stage);
            UpdateWarning();
        }

        public void ApplySnapshot(AudienceSnapshot snapshot)
        {
            if (!IsBound || snapshot.Id != _boundId) return;

            bool preferenceChanged = snapshot.Preference != _snapshot.Preference;
            bool stageChanged = snapshot.Stage != _snapshot.Stage;
            AudienceEngagementStage previousStage = _snapshot.Stage;
            _snapshot = snapshot;
            if (stageChanged) PlayMoodShift(previousStage, snapshot.Stage);
            if (preferenceChanged || stageChanged || characterRenderer.sprite == null)
                ApplyVisual(snapshot.Preference, snapshot.Stage);
            if (stageChanged)
            {
                SetMotionStage(snapshot.Stage, instant: false);
                RefreshPresentationTarget();
            }
            UpdateWarning();
        }

        // 개혁안 B2: 하→상(달아오름), 상→하(식음) 순간만 알린다. 상시 표시는 하지 않는다.
        void PlayMoodShift(AudienceEngagementStage from, AudienceEngagementStage to)
        {
            if (_moodShiftVFX == null || _exiting || reactionPopup == null || _visibility < 0.5f) return;
            bool heatUp = to == AudienceEngagementStage.Excited && from != AudienceEngagementStage.Excited;
            bool coolDown = from == AudienceEngagementStage.Excited && to == AudienceEngagementStage.Calm;
            if (!heatUp && !coolDown) return;
            _moodShiftVFX.Play(heatUp, reactionPopup.RestWorldPosition,
                characterRenderer.sortingOrder, characterRenderer.sortingLayerID);
        }

        public void SetLayout(Vector3 localPosition, float scale, int sortingOrder, AudienceRosterPresenter depthLayout)
        {
            _depthLayout = depthLayout;
            _restLayoutPosition = localPosition;
            RefreshPresentationTarget();
            _layoutScale = Mathf.Max(0.01f, scale);
            if (_tutorialPlacement) _currentLayoutPosition = _layoutPosition;
            if (!_hasStableDepthOrder) characterRenderer.sortingOrder = sortingOrder;
            warningBackgroundRenderer.sortingOrder = sortingOrder + 20;
            warningFillRenderer.sortingOrder = sortingOrder + 21;
            warningBackgroundRenderer.sortingLayerName = "Effects";
            warningFillRenderer.sortingLayerName = "Effects";
            reactionPopup.SetSortingOrder(sortingOrder + 30);
            reactionVFX.SetSorting(
                characterRenderer.sortingLayerName,
                sortingOrder + 24);

            // 스폰 직후 첫 배치는 즉시 스냅하고, 이후 관객 수 변화로 인한
            // 재배치만 Update()에서 서서히 따라가게 한다.
            if (!_hasLayout)
            {
                _currentLayoutPosition = _layoutPosition;
                _currentLayoutScale = _layoutScale;
                _hasLayout = true;
            }

            ApplyTransform();
        }

        float _nextSigh;
        void RefreshDispleasure(int value)
        {
            if (value >= 0)
            {
                reactionVFX.ClearBored();
                _shakeRemaining = 0;
                return;
            }
            // Use the head shake for the negative response; avoid stacking two clouds.
            if (_moodShiftVFX != null && _moodShiftVFX.IsPlaying && !_moodShiftVFX.LastWasHeatUp)
                _moodShiftVFX.ResetVisual();
            if (Time.time < _nextSigh) return;
            reactionVFX.PlayBored();
            _nextSigh = Time.time + .65f;
        }

        public void PlayReaction(int reactionValue, float engagementDelta)
        {
            if (_exiting || !enabled || reactionPopup == null) return;
            if (reactionValue != 0)
                _reactionPulseRemaining = reactionPulseDuration;

            RefreshDispleasure(reactionValue);
            if (reactionPopup.IsStrongPositive(reactionValue))
            {
                _reactionJumpRemaining = loveItJumpDuration;
                reactionVFX.PlayLoveIt();
            }
            else if (reactionValue > 0)
            {
                reactionVFX.PlayInterested();
            }


            reactionPopup.Show(
                reactionValue,
                engagementDelta,
                characterRenderer.sortingOrder + 30);
        }

        /// <summary>
        /// 개혁안 A1: 표 거리 카드의 반응. 연출은 점수가 아니라 단계(최고·좋음·별로·최악)를 따른다.
        /// wantedMood 는 카드를 받기 전 관객의 기분이며, 기분이 어긋났을 때만 팝업에 아이콘으로 붙는다.
        /// </summary>
        public void PlayReaction(
            int reactionValue,
            float engagementDelta,
            AudienceReactionTier tier,
            bool moodMatched,
            AudienceEngagementStage wantedMood)
        {
            if (tier == AudienceReactionTier.None)
            {
                PlayReaction(reactionValue, engagementDelta);
                return;
            }
            if (!enabled || reactionPopup == null) return;
            if (_exiting)
            {
                // 이 카드로 떠나는 관객도 숫자는 남긴다 (관객별 팝업 합계 = 판정 줄). 동작은 퇴장에 맡긴다.
                reactionPopup.Show(reactionValue, engagementDelta, characterRenderer.sortingOrder + 30,
                    tier, moodMatched, wantedMood);
                return;
            }
            if (reactionValue != 0)
                _reactionPulseRemaining = reactionPulseDuration;

            RefreshDispleasure(reactionValue);
            if (reactionValue > 0 && tier == AudienceReactionTier.Best)
            {
                _reactionJumpRemaining = loveItJumpDuration;
                reactionVFX.PlayLoveIt();
            }
            else if (reactionValue > 0)
            {
                reactionVFX.PlayInterested();
            }
            else if (reactionValue < 0)
            {
                _shakeIsWorst = tier == AudienceReactionTier.Worst;
                _shakeDuration = _shakeIsWorst ? worstShakeDuration : headShakeDuration;
                _shakeRemaining = _shakeDuration;
            }

            reactionPopup.Show(
                reactionValue,
                engagementDelta,
                characterRenderer.sortingOrder + 30,
                tier,
                moodMatched,
                wantedMood);
        }

        public void PlayFeverBonus(int score)
        {
            if (_exiting || !enabled || reactionPopup == null || score <= 0)
                return;

            _reactionPulseRemaining = reactionPulseDuration;
            reactionVFX.PlayFeverBurst();
            RefreshDispleasure(0);
            reactionPopup.ShowFever(
                score,
                characterRenderer.sortingOrder + 30);
        }

        public void PlayExit(Action completed)
            => PlayExit(AudienceExitStyle.Default, completed);

        public void PlayExit(
            AudienceExitStyle style,
            Action completed)
        {
            if (_exiting) return;
            if (style == AudienceExitStyle.LostInterest)
            {
                _walkExitStart = transform.localPosition;
                _walkExitTarget = _walkExitStart;
                Camera camera = Camera.main;
                float side = _walkExitStart.x >= (_hasWalkArea ? _walkArea.center.x : 0f) ? 1f : -1f;
                if (camera != null && camera.orthographic)
                {
                    var edge = camera.ViewportToWorldPoint(new Vector3(side < 0 ? 0 : 1, .5f,
                        Mathf.Abs(camera.transform.position.z - transform.position.z)));
                    edge.x += side * (characterRenderer.bounds.extents.x + .5f);
                    _walkExitTarget.x = transform.parent != null ? transform.parent.InverseTransformPoint(edge).x : edge.x;
                }
                else _walkExitTarget.x += side * 12f;
                if (_stageFloor.width > 0f)
                    _walkExitTarget.x = side < 0f ? _walkArea.xMin : _walkArea.xMax;
                _walkExitDuration = Mathf.Max(.5f, Mathf.Abs(_walkExitTarget.x - _walkExitStart.x) / lostInterestWalkSpeed);
                _snapshot = new AudienceSnapshot(_snapshot.Id, _snapshot.Preference, 0,
                    AudienceEngagementStage.Calm, _snapshot.JoinedAt);
                ApplyVisual(_snapshot.Preference, _snapshot.Stage);
                SetMotionStage(AudienceEngagementStage.Calm, false);
            }
            _exiting = true;
            ResetCardMotion();
            _exitStyle = style;
            _exitDirection = Mathf.Abs(_currentLayoutPosition.x) > 0.05f
                ? Mathf.Sign(_currentLayoutPosition.x)
                : (_boundId.Value & 1) == 0 ? -1f : 1f;
            _exitElapsed = 0f;
            _exitCompleted = completed;
            SetPreferenceReveal(false, default, 0f);
            if (warningRoot != null) warningRoot.SetActive(false);
            if (crisisWarningRoot != null)
                crisisWarningRoot.SetActive(false);

            float duration = Mathf.Max(
                0.01f,
                _exitStyle == AudienceExitStyle.NearbyConcert
                    ? crisisExitDuration
                    : exitDuration);
            Vector2 worldDirection =
                _exitStyle == AudienceExitStyle.NearbyConcert
                    ? Vector2.right * _exitDirection
                    : Vector2.up;
            if (style != AudienceExitStyle.LostInterest)
                reactionVFX.PlayDeparture(worldDirection, duration);
        }

        public void SetCrisisThreatened(bool threatened)
        {
            if (crisisWarningRoot != null)
                crisisWarningRoot.SetActive(threatened && !_exiting);
        }

        public bool ContainsPreferenceHoverPoint(Vector2 worldPosition)
        {
            return IsBound &&
                   !_exiting &&
                   preferenceHoverCollider != null &&
                   preferenceHoverCollider.enabled &&
                   preferenceHoverCollider.OverlapPoint(worldPosition);
        }

        public void SetPreferenceReveal(
            bool visible,
            Color color,
            float outlineThickness,
            AudienceOutlineMode mode = AudienceOutlineMode.HoverOverlay)
        {
            if (preferenceOutline == null) return;

            if (visible)
            {
                preferenceOutline.Configure(
                    characterRenderer,
                    color,
                    outlineThickness,
                    mode);
            }

            preferenceOutline.SetVisible(visible);
        }

        void Update()
        {
            if (!IsBound) return;
            if (GameManager.HasInstance &&
                (GameManager.Instance.State == GameState.Paused || GameManager.Instance.State == GameState.GameOver)) return;

            if (DepartureWarningVisible)
            {
                float urgency = 1f - Mathf.Clamp01(_snapshot.Engagement / _warningUpperBound);
                float pulse = .5f + .5f * Mathf.Sin(Time.time * 9f);
                warningFillRenderer.color = Color.Lerp(warningFillColor, new Color32(255, 222, 147, 255), urgency * pulse);
            }
            float deltaTime = Time.deltaTime;
            _saturation = Mathf.MoveTowards(_saturation, PresentationSaturation(_snapshot.Stage), deltaTime * 2f);
            _cardMotionRemaining = Mathf.Max(0f, _cardMotionRemaining - deltaTime);
            if (_cardMotionRemaining > 0f && _cardMotionRemaining <= cardMotionDuration && !_exiting)
            {
                float t = 1f - _cardMotionRemaining / Mathf.Max(0.1f, cardMotionDuration);
                if (_motionCardId == "open_mosh_pit" && t >= 0.7f && _gestureCue == 0)
                { reactionVFX.PlayMoshLanding(); _gestureCue = 1; }
                else if (_motionCardId == "tempo_up")
                {
                    int beat = t >= 0.5f ? 2 : t >= 0.1f ? 1 : 0;
                    if (beat > _gestureCue) { reactionVFX.PlayChillBeat(); _gestureCue = beat; }
                }
                else if (_motionCardId == "hands_up" && _gestureCue == 0)
                { reactionVFX.PlaySingalongGesture(); _gestureCue = 1; }
            }
            Vector3 previousGround = _currentLayoutPosition + (Vector3)_wanderOffset;

            // 단계 전환 블렌드 진행 (프로필 값이 툭 튀지 않게)
            if (_motionBlend < 1f && motionBlendDuration > 0f)
                _motionBlend = Mathf.Min(1f, _motionBlend + deltaTime / motionBlendDuration);

            float followStep = (_snapshot.Stage == AudienceEngagementStage.Calm
                ? Mathf.Min(layoutFollowSpeed, .65f) : layoutFollowSpeed) * deltaTime;
            if (!_exiting && !_inspectionHold && !_tutorialInspectionPose)
            {
                _currentLayoutPosition = Vector3.MoveTowards(_currentLayoutPosition, _layoutPosition, followStep);
                _currentLayoutScale = Mathf.MoveTowards(_currentLayoutScale, _layoutScale, followStep);
            }

            if (!_exiting && !_inspectionHold && !_tutorialInspectionPose && !_tutorialPlacement && _cardMotionRemaining <= 0f)
            {
                if (_snapshot.Stage == AudienceEngagementStage.Calm)
                {
                    if (Vector2.Distance(_wanderOffset, _wanderTarget) < .01f) _wanderWait -= deltaTime;
                    if (_wanderWait <= 0f)
                    {
                        _wanderTarget = new Vector2((NextWanderValue() * 2f - 1f) * calmWanderRadius,
                            (NextWanderValue() * 2f - 1f) * calmWanderRadius * .4f);
                        if (_hasWalkArea)
                        {
                            Vector3 target = _layoutPosition + (Vector3)_wanderTarget;
                            target.x = Mathf.Clamp(target.x, _walkArea.xMin, _walkArea.xMax);
                            target.y = Mathf.Clamp(target.y, _walkArea.yMin, _walkArea.yMax);
                            _wanderTarget = target - _layoutPosition;
                        }
                        _wanderWait = 1.5f + NextWanderValue() * 2.5f;
                    }
                    _wanderOffset = Vector2.MoveTowards(_wanderOffset, _wanderTarget, calmWalkSpeed * deltaTime);
                }
                else _wanderOffset = Vector2.MoveTowards(_wanderOffset, Vector2.zero, calmWalkSpeed * 2f * deltaTime);
            }

            UpdateWalkFrame(deltaTime, previousGround);
            if (_exiting)
            {
                _exitElapsed += deltaTime;
                if (_exitStyle == AudienceExitStyle.LostInterest)
                {
                    float progress = Mathf.Clamp01(_exitElapsed / _walkExitDuration);
                    _visibility = _stageFloor.width > 0f ? Mathf.Clamp01((1f - progress) * 4f) : 1f;
                    ApplyTransform();
                    transform.localPosition = Vector3.Lerp(_walkExitStart, _walkExitTarget, progress);
                    characterRenderer.flipX = FlipToFace(_walkExitTarget.x - _walkExitStart.x);
                    if (progress < 1f) return;
                    Action done = _exitCompleted;
                    _exitCompleted = null;
                    _boundId = default;
                    done?.Invoke();
                    return;
                }
                float duration = Mathf.Max(
                    0.01f,
                    _exitStyle == AudienceExitStyle.NearbyConcert
                        ? crisisExitDuration
                        : exitDuration);
                _visibility = 1f - Mathf.Clamp01(_exitElapsed / duration);
                ApplyTransform();

                if (_exitElapsed < duration) return;
                if (reactionVFX != null && reactionVFX.HasLiveParticles)
                    return;
                Action completed = _exitCompleted;
                _exitCompleted = null;
                _boundId = default;
                completed?.Invoke();
                return;
            }

            float enterSpeed = enterDuration > 0f ? deltaTime / enterDuration : 1f;
            if (_arrivalDelay > 0f) _arrivalDelay = Mathf.Max(0f, _arrivalDelay - deltaTime);
            else _visibility = Mathf.MoveTowards(_visibility, 1f, enterSpeed);
            if (_arrivalCuePending && !_exiting && _visibility >= 1f)
            {
                _arrivalCuePending = false;
                if (SilhouetteBlend < 0.5f) reactionVFX.PlayChillBeat();
            }
            _reactionPulseRemaining = Mathf.Max(0f, _reactionPulseRemaining - deltaTime);
            _reactionJumpRemaining = Mathf.Max(0f, _reactionJumpRemaining - deltaTime);
            _shakeRemaining = Mathf.Max(0f, _shakeRemaining - deltaTime);
            ApplyTransform();
        }

        void UpdateWalkFrame(float deltaTime, Vector3 previousGround)
        {
            if (!_exiting && _snapshot.Stage == AudienceEngagementStage.Calm)
            {
                bool inspecting = _inspectionHold || _tutorialInspectionPose;
                Vector3 ground = _currentLayoutPosition + (Vector3)_wanderOffset;
                bool entering = _visibility < .999f && enterDistance > 0f;
                if (inspecting || (!entering && (ground - previousGround).sqrMagnitude < .00000001f))
                {
                    // 제자리에선 걷지 않는다. 숨쉬듯 흔들리는 기존 Transform 움직임은 유지한다.
                    var clip = _animationPlayer.CurrentClip;
                    if (clip != null && clip.IsValid && characterRenderer.sprite != clip.frames[0])
                        _animationPlayer.Play(clip, restart: true);
                    return;
                }
            }
            if (!_tutorialInspectionPose || _exiting) _animationPlayer.Tick(deltaTime);
        }

        void ApplyVisual(
            CrowdPreference preference,
            AudienceEngagementStage stage)
        {
            _characterColor = ColorFor(preference);

            SpriteAnimationClip clip = AnimationVariantFor(preference, stage);
            if (clip != null && clip.IsValid)
            {
                _animationPlayer.Play(clip, restart: true);
                return;
            }

            _animationPlayer.Stop();
            characterRenderer.sprite = StaticSpriteFor(preference);
        }

        Color ColorFor(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return chillColor;
                case CrowdPreference.Singalong: return singalongColor;
                case CrowdPreference.Mosh: return moshColor;
                default: throw new ArgumentOutOfRangeException(nameof(preference), preference, null);
            }
        }

        Sprite StaticSpriteFor(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return chillSprite;
                case CrowdPreference.Singalong: return singalongSprite;
                case CrowdPreference.Mosh: return moshSprite;
                default: throw new ArgumentOutOfRangeException(nameof(preference), preference, null);
            }
        }

        // Only the rehearsal guest has a directed role. Binding another fan always restores normal casting.
        bool _rehearsalBear;
        internal void CastRehearsalBear()
        {
            if (_rehearsalBear || _snapshot.Preference != CrowdPreference.Mosh) return;
            _rehearsalBear = true;
            ApplyVisual(_snapshot.Preference, _snapshot.Stage);
            RefreshPresentationTarget();
        }

        SpriteAnimationClip AnimationVariantFor(
            CrowdPreference preference,
            AudienceEngagementStage stage)
        {
            for (int i = 0; i < animatedVariants.Count; i++)
            {
                AnimatedVariantGroup group = animatedVariants[i];
                if (group.preference != preference || group.stage != stage)
                    continue;

                SpriteAnimationClip[] variants = group.variants;
                if (variants == null || variants.Length == 0) return null;
                if (_rehearsalBear && preference == CrowdPreference.Mosh &&
                    variants.Length > 7 && variants[7] != null && variants[7].IsValid)
                    return variants[7];
                return variants[PositiveModulo(_boundId.Value, variants.Length)];
            }

            return null;
        }

        static int PositiveModulo(int value, int divisor)
            => divisor <= 0 ? 0 : ((value % divisor) + divisor) % divisor;

        /// <summary>
        /// [읽기 전용] 이 프리팹의 성향별 대기(Calm) 애니메이션 클립과 정지 스프라이트.
        /// 관객이 아닌 표현(보스전 라이벌 팬)이 같은 아트를 쓰기 위한 접근이며, 액터 상태는 건드리지 않는다.
        /// </summary>
        public bool TryGetIdleVisual(CrowdPreference preference, int seed, out SpriteAnimationClip clip, out Sprite staticSprite)
            => TryGetPresentationVisual(preference, AudienceEngagementStage.Calm, seed, out clip, out staticSprite, out _);

        public CrowdMotionProfile PresentationMotion(AudienceEngagementStage stage) => ProfileFor(stage);

        public bool TryGetPresentationVisual(CrowdPreference preference, AudienceEngagementStage stage, int seed,
            out SpriteAnimationClip clip, out Sprite staticSprite, out Color baseColor)
        {
            clip = null;
            staticSprite = null;
            baseColor = ColorFor(preference);
            switch (preference)
            {
                case CrowdPreference.Chill: staticSprite = chillSprite; break;
                case CrowdPreference.Singalong: staticSprite = singalongSprite; break;
                case CrowdPreference.Mosh: staticSprite = moshSprite; break;
            }
            for (int i = 0; i < animatedVariants.Count; i++)
            {
                AnimatedVariantGroup group = animatedVariants[i];
                if (group.preference != preference || group.stage != stage) continue;
                if (group.variants != null && group.variants.Length > 0)
                    clip = group.variants[PositiveModulo(seed, group.variants.Length)];
                break;
            }
            return (clip != null && clip.IsValid) || staticSprite != null;
        }

        void UpdateWarning()
        {
            // 하/상 경계와 별개로, 이탈 직전 구간에서만 경고 바를 보인다.
            // 튜토리얼처럼 퇴장을 막아 둔 동안에는 떠날 일이 없으니 경고 바도 숨긴다.
            bool visible =
                !_exiting &&
                !(AudienceRosterSystem.HasInstance && AudienceRosterSystem.Instance.SuppressDepartures) &&
                _snapshot.Engagement <= _warningUpperBound &&
                _snapshot.Engagement > 0f;
            warningRoot.SetActive(visible);
            if (!visible) return;

            float ratio = Mathf.Clamp01(_snapshot.Engagement / _warningUpperBound);
            var ink = warningFillRenderer.sprite.bounds.size;
            const float gutter = 2f / 48f;
            float width = (1f - 2f * gutter) * ratio;
            warningFill.localScale = new Vector3(width / ink.x, .5f / ink.y, 1f);

            Vector3 position = warningFill.localPosition;
            position.x = -.5f + gutter + width * .5f;
            warningFill.localPosition = position;
        }

        // ---------------- Idle 모션 (배경 군중과 공유하는 공식) ----------------

        /// <summary>스폰 시 개체 편차를 뽑고 현재 단계 프로필로 즉시 맞춘다.</summary>
        void ResetMotion()
        {
            _motionStage = _snapshot.Stage;
            _motionTo = ProfileFor(_motionStage);
            _motionFrom = _motionTo;
            _motionBlend = 1f;

            // id 기반이라 같은 관객은 항상 같은 개성을 갖는다 (재배치돼도 튀지 않음)
            int seed = _boundId.IsValid ? _boundId.Value : GetInstanceID();
            _variance = CrowdMotionEvaluator.MakeVariance(seed, _motionTo.speedVariance);
        }

        /// <summary>몰입도 단계가 바뀌면 프로필을 갈아탄다. 전환 중이면 지금 보이는 값에서 출발한다.</summary>
        void SetMotionStage(AudienceEngagementStage stage, bool instant)
        {
            if (_motionStage == stage && _motionTo != null && !instant) return;

            _motionStage = stage;
            _motionFrom = _motionBlend >= 1f || _motionFrom == null ? _motionTo : _motionFrom;
            _motionTo = ProfileFor(stage);
            _motionBlend = instant || motionBlendDuration <= 0f ? 1f : 0f;

            if (_motionFrom == null) _motionFrom = _motionTo;
        }

        CrowdMotionProfile ProfileFor(AudienceEngagementStage stage)
        {
            switch (stage)
            {
                case AudienceEngagementStage.Middle:  return middleMotion;
                case AudienceEngagementStage.Excited: return excitedMotion;
                default:                              return calmMotion;
            }
        }

        void ApplyTransform()
        {
            // 개체별 위상·속도 편차를 곱해 같은 공식을 써도 군무처럼 보이지 않게 한다.
            float time = (Time.time + _phase) * _variance.SpeedMultiplier;

            // 반동과 착지는 유지하되, 공연 중에는 관객마다 뛰는 박자를 다르게 준다.
            CrowdMotionEvaluator.EvaluateBlended(
                _motionFrom,
                _motionTo,
                _motionBlend,
                time,
                out float bob,
                out float swayAngle,
                out float squashAmount,
                _tutorialPlacement ? (int?)null : _boundId.Value);

            float pulse = reactionPulseDuration > 0f
                ? Mathf.Sin(
                    Mathf.Clamp01(_reactionPulseRemaining / reactionPulseDuration) *
                    Mathf.PI) * reactionPulseScale
                : 0f;
            float reactionJump = loveItJumpDuration > 0f
                ? Mathf.Sin(
                    Mathf.Clamp01(_reactionJumpRemaining / loveItJumpDuration) *
                    Mathf.PI) * loveItJumpHeight
                : 0f;

            if (_snapshot.Stage == AudienceEngagementStage.Calm && _cardMotionRemaining <= 0f)
            { bob *= .12f; swayAngle *= .25f; squashAmount = 0f; }

            // 입장은 뒤에서 작게 다가오고, 퇴장은 뒤로 물러나며 사라진다. (기획서 §9)
            float exitProgress = _exiting ? 1f - _visibility : 0f;
            float arrivalProgress = Mathf.SmoothStep(0f, 1f, _visibility);
            Vector3 motionOffset;
            float sizeRatio;
            if (_exiting && _exitStyle == AudienceExitStyle.RivalStage)
            {
                float travel = Mathf.SmoothStep(0f, 1f, exitProgress);
                motionOffset = new Vector3(_exitDirection * travel * 0.25f,
                    travel * exitDistance * 2f, 0f);
                sizeRatio = Mathf.Lerp(0.8f, 1f, _visibility);
                transform.localRotation = Quaternion.Euler(0f, 0f, swayAngle * 0.5f);
            }
            else if (_exiting &&
                _exitStyle == AudienceExitStyle.NearbyConcert)
            {
                float travel = Mathf.Pow(exitProgress, 1.35f);
                motionOffset = new Vector3(
                    _exitDirection * crisisHorizontalTravel * travel,
                    Mathf.Sin(exitProgress * Mathf.PI * 5f) * 0.08f,
                    0f);
                sizeRatio = Mathf.Lerp(0.75f, 1f, _visibility);
                transform.localRotation = Quaternion.Euler(
                    0f,
                    0f,
                    -_exitDirection * exitProgress * 8f);
            }
            else
            {
                float depthOffset = _exiting
                    ? exitProgress * exitDistance
                    : (1f - arrivalProgress) * enterDistance * (_bossArrival ? 2.5f : 1f);
                float side = Mathf.Abs(_currentLayoutPosition.x) > 0.05f
                    ? Mathf.Sign(_currentLayoutPosition.x) : ((_boundId.Value & 1) == 0 ? -1f : 1f);
                motionOffset = new Vector3(side * (_exiting ? exitProgress * 0.7f : (1f - arrivalProgress) * 0.4f), depthOffset, 0f);
                sizeRatio = _exiting
                    ? Mathf.Lerp(0.75f, 1f, _visibility)
                    : Mathf.Lerp(enterStartScale, 1f, arrivalProgress);
                // 평상시에는 좌우로 기운다. (퇴장 연출은 위 분기가 자기 회전을 쓴다)
                transform.localRotation = Quaternion.Euler(0f, 0f, swayAngle * _variance.Flip);
            }

            if ((_tutorialInspectionPose || _inspectionHold) && !_exiting)
            {
                bob = pulse = reactionJump = squashAmount = 0f;
                // 입장 페이드와 배치 보간은 유지하되, 클릭할 위치는 움직이지 않는다.
                motionOffset = Vector3.zero;
                sizeRatio = 1f;
                transform.localRotation = Quaternion.identity;
            }

            float gestureSquash = 0f;
            float gestureRotation = 0f;
            // Compose with idle/entry/layout motion instead of competing transform tweens.
            if (!_tutorialInspectionPose && _cardMotionRemaining > 0f && _cardMotionRemaining <= cardMotionDuration && !_exiting)
            {
                float t = 1f - Mathf.Clamp01(_cardMotionRemaining / cardMotionDuration);
                float envelope = Mathf.Sin(t * Mathf.PI);
                if (_motionCardId == "open_mosh_pit")
                {
                    float spread = t < 0.28f ? Mathf.SmoothStep(0, 1, t / 0.28f)
                        : t < 0.4f ? 1f : 1f - Mathf.SmoothStep(0, 1, (t - 0.4f) / 0.35f);
                    motionOffset.x += _gestureSide * _gestureSpread * spread;
                    float leap = Mathf.Sin(Mathf.Clamp01((t - 0.4f) / 0.35f) * Mathf.PI) * 0.28f;
                    bob *= 0.15f; reactionJump = Mathf.Max(reactionJump, leap);
                    gestureRotation = -_gestureSide * envelope * 7f;
                    gestureSquash = t >= 0.7f ? Mathf.Sin(Mathf.Clamp01((t - 0.7f) / 0.3f) * Mathf.PI) * 0.05f : 0;
                }
                else if (_motionCardId == "tempo_up")
                {
                    float beat = Mathf.Max(0f, Mathf.Sin(t * Mathf.PI * 4f));
                    bob *= 0.15f; reactionJump *= 0.2f; pulse *= 0.25f;
                    gestureSquash = beat * 0.045f;
                    gestureRotation = beat * _gestureSide * 4f;
                    motionOffset.x += Mathf.Sin(t * Mathf.PI * 4f) * 0.08f * envelope;
                }
                else if (_motionCardId == "hands_up")
                {
                    float leap = Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI) * 0.2f;
                    bob *= 0.15f; reactionJump = Mathf.Max(reactionJump, leap);
                    float common = (Time.time - _gestureStartedAt) / Mathf.Max(0.1f, cardMotionDuration);
                    gestureRotation = Mathf.Sin(common * Mathf.PI * 4f) * 7f * envelope;
                    motionOffset.x += Mathf.Sin(common * Mathf.PI * 4f) * 0.1f * envelope;
                }
                else if (_motionCardId == "pass_mic" || _motionCardId == "response_call")
                {
                    motionOffset.y += envelope * (0.16f + 0.05f * Mathf.Sin(t * Mathf.PI * 4f + _phase));
                }
                else if (_snapshot.Preference == CrowdPreference.Chill)
                {
                    motionOffset.y += envelope * 0.06f;
                }
            }

            if (_shakeRemaining > 0f && _shakeDuration > 0f && !_exiting &&
                !_tutorialInspectionPose && !_inspectionHold)
            {
                float remaining = Mathf.Clamp01(_shakeRemaining / _shakeDuration);
                float wave = Mathf.Sin((1f - remaining) * Mathf.PI * 6f) * remaining;
                if (_shakeIsWorst) motionOffset.x += wave * worstShakeDistance;
                else gestureRotation += wave * headShakeAngle;
            }

            transform.localRotation *= Quaternion.Euler(0, 0, gestureRotation);
            squashAmount = Mathf.Clamp(squashAmount + gestureSquash, 0, 0.08f);

            Vector3 ground = _currentLayoutPosition + (Vector3)_wanderOffset;
            transform.localPosition = ground + Vector3.up * (bob + reactionJump) + motionOffset;
            // 착지 스쿼시: 눌리면 세로로 줄고 가로로 퍼진다 (점프에 무게감을 준다)
            float depthScale = _depthLayout != null
                ? _depthLayout.GetDepthScaleAtY(ground.y) : _currentLayoutScale;
            float visualScaleMultiplier = sizeRatio * (1f + pulse);
            float scale = depthScale * visualScaleMultiplier;
            bool flipCharacter =
                allowHorizontalFlip &&
                _variance.Flip < 0f;
            characterRenderer.flipX = flipCharacter;
            if (_snapshot.Stage != AudienceEngagementStage.Calm || _exiting)
            {
                _hasWalkFacing = false;
            }
            else if (!_tutorialInspectionPose && !_inspectionHold)
            {
                // 걷는 방향을 보고, 멈춰도 마지막으로 걷던 방향을 유지한다 (도착할 때마다 뒤집히지 않게).
                float direction = _layoutPosition.x - _currentLayoutPosition.x;
                if (Mathf.Abs(direction) < .05f) direction = _wanderTarget.x - _wanderOffset.x;
                if (Mathf.Abs(direction) >= .05f)
                {
                    _walkFacingFlip = FlipToFace(direction);
                    _hasWalkFacing = true;
                }
                if (_hasWalkFacing) characterRenderer.flipX = _walkFacingFlip;
            }
            transform.localScale = new Vector3(
                scale * (1f + squashAmount * 0.5f),
                scale * (1f - squashAmount),
                1f);
            // 크기·기울기가 바뀌어도 중앙 피벗 스프라이트의 발 위치는 기존 배치 기준에 고정한다.
            float bottom = characterRenderer.sprite != null ? characterRenderer.sprite.bounds.min.y : 0;
            Vector3 oldFoot = new Vector3(0, bottom * _currentLayoutScale * visualScaleMultiplier, 0);
            Vector3 newFoot = transform.localRotation * new Vector3(0, bottom * transform.localScale.y, 0);
            transform.localPosition += oldFoot - newFoot;
            if (_stageFloor.width > 0f && characterRenderer.sprite != null)
            {
                // Keep the landing point on the floor, without pinning airborne reactions to the ground.
                Vector3 at = transform.localPosition;
                float foot = at.y + newFoot.y - Mathf.Max(0, reactionJump + bob);
                at.y += Mathf.Clamp(foot, _stageFloor.yMin + .04f, _stageFloor.yMax - .12f) - foot;
                float side = characterRenderer.sprite.bounds.extents.x * transform.localScale.x;
                at.x = Mathf.Clamp(at.x, _stageFloor.xMin + side, _stageFloor.xMax - side);
                transform.localPosition = at;
            }
            warningRoot.transform.rotation = Quaternion.identity;
            reactionPopup.transform.rotation = Quaternion.identity;

            Color color = _characterColor;
            if (BossCameraDirector.RivalViewBlend > 0f)
                color = Color.Lerp(color, Color.black, BossCameraDirector.RivalViewBlend);
            // 정전 실루엣: 연출 담당이 정적 블렌드를 올리면 전 관객이 같은 검정으로 (색은 매 프레임 여기서 쓰므로 여기서 섞는다)
            if (SilhouetteBlend > 0f) color = Color.Lerp(color, SilhouetteColor, Mathf.Clamp01(SilhouetteBlend));
            color.a *= _visibility;
            characterRenderer.color = color;
            if (_engagementProperties == null) _engagementProperties = new MaterialPropertyBlock();
            characterRenderer.GetPropertyBlock(_engagementProperties);
            _engagementProperties.SetFloat(SaturationProperty, _saturation);
            characterRenderer.SetPropertyBlock(_engagementProperties);
        }

        /// <summary>[연출 전용] 0 = 평소, 1 = 완전 실루엣. BlackoutPresentation 이 올리고 끝나면 0 으로 되돌린다.</summary>
        public static float SilhouetteBlend { get; set; }
        public static Color SilhouetteColor { get; set; } = new Color(0.02f, 0.02f, 0.04f, 1f);
    }
}
