using System;
using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    [DisallowMultipleComponent]
    public sealed class AudienceRosterSystem : MonoSingleton<AudienceRosterSystem>
    {
        static readonly AudienceSnapshot[] EmptyMembers = Array.Empty<AudienceSnapshot>();

        [SerializeField] AudienceEngagementConfig engagementConfig;
        [SerializeField] AudienceFlowConfig flowConfig;

        readonly List<AudienceSnapshot> _added = new List<AudienceSnapshot>(10);
        readonly List<AudienceSnapshot> _removed = new List<AudienceSnapshot>(10);
        readonly List<AudienceStateChange> _changes = new List<AudienceStateChange>(10);

        AudienceRosterModel _model;
        bool _gameOverRequested;

        protected override bool Persistent => false;

        public AudienceEngagementConfig EngagementConfig => engagementConfig;
        public AudienceFlowConfig FlowConfig => flowConfig;
        public IReadOnlyList<AudienceSnapshot> Members =>
            _model != null ? _model.Members : EmptyMembers;
        public int Count => _model != null ? _model.Count : 0;
        public int Capacity => _model != null ? _model.Capacity : 0;
        public bool IsConfigured => _model != null;
        public AudienceSummary Summary =>
            _model != null ? _model.CreateSummary() : default;
        public float SecondsUntilArrivalCheck =>
            _model != null ? _model.SecondsUntilArrivalCheck : 0f;

        protected override void OnAwake()
        {
            if (!TryCreateModel())
            {
                enabled = false;
                return;
            }

            ResetRoster();
        }

        void OnEnable() => EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
        void OnDisable() => EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);

        void Update()
        {
            if (_model == null ||
                !GameManager.HasInstance ||
                !GameManager.Instance.IsPlaying)
                return;

            bool rosterChanged = false;

            // 1) 몰입도 자연 감소 → 상태 변화·이탈 이벤트
            // SuppressEngagementDecay: 튜토리얼이 관객 몰입도를 고정하는 동안만 true.
            // (TrySetEngagement/TryChangeEngagement 수동 호출은 계속 동작한다)
            if (!SuppressEngagementDecay &&
                !IsFeverActive &&
                _model.ApplyNaturalDecay(Time.deltaTime * Mathf.Max(0f, EngagementDecayMultiplier), _changes, _removed))
            {
                for (int i = 0; i < _changes.Count; i++)
                {
                    EventBus.Raise(new AudienceStateChanged(
                        _changes[i],
                        AudienceChangeReason.NaturalDecay));
                }

                for (int i = 0; i < _removed.Count; i++)
                {
                    EventBus.Raise(new AudienceDeparted(
                        _removed[i],
                        AudienceDepartureReason.EngagementDepleted));
                }

                rosterChanged = true;

                // 마지막 관객이 이탈한 프레임에는 유입보다 게임오버를 먼저 확정한다.
                RequestGameOverIfEmpty();
            }

            // 2) 신규 관객의 확률적 유입 (기획서 §4.2)
            // SuppressNaturalArrivals: 튜토리얼이 관객 구성을 고정하는 동안만 true.
            // (수동 TryAdd/TryRemove 는 계속 동작한다)
            if (!SuppressNaturalArrivals &&
                !_gameOverRequested &&
                _model.TryTickArrival(Time.deltaTime, Time.time, out AudienceSnapshot arrived))
            {
                EventBus.Raise(new AudienceJoined(arrived, AudienceJoinReason.NaturalArrival));
                rosterChanged = true;
            }

            if (rosterChanged) RaiseSummary();
        }

        /// <summary>[튜토리얼 전용] true 인 동안 자연 유입을 멈춘다. 평소에는 false.</summary>
        public bool SuppressNaturalArrivals { get; set; }

        /// <summary>[튜토리얼 전용] true인 동안 관객 개별 몰입도 자연 감소를 멈춘다. 평소에는 false.</summary>
        public bool SuppressEngagementDecay { get; set; }

        /// <summary>[튜토리얼 전용] true 인 동안 반응으로 몰입도가 0 이 되어 떠나는 일을 막는다(최소 1 로 남긴다).</summary>
        public bool SuppressDepartures { get; set; }

        const float TutorialMinimumEngagement = 1f;
        readonly HashSet<AudienceId> _moodLocks = new HashSet<AudienceId>();

        /// <summary>
        /// [튜토리얼 전용] 잠근 관객은 반응으로 기분(차분/신남)이 바뀌지 않는다. 몰입도는 그 구간 안에서만 움직인다.
        /// 무대마다 반응 크기가 달라도 대본이 정한 때에만 관객이 달아오르게 한다. 끝날 때 ClearMoodLocks.
        /// </summary>
        public void SetMoodLock(AudienceId id, bool locked)
        {
            if (locked) _moodLocks.Add(id);
            else _moodLocks.Remove(id);
        }

        public void ClearMoodLocks() => _moodLocks.Clear();

        /// <summary>이 값 이하는 차분, 초과는 신남. 무대(관객 프리셋)마다 다를 수 있다.</summary>
        public float CalmUpperBound => _model != null ? _model.EngagementRules.CalmUpperBound : 50f;

        bool HasTutorialGuard => SuppressDepartures || _moodLocks.Count > 0;

        float GuardTutorial(AudienceSnapshot before, float delta)
        {
            float engagement = before.Engagement;
            if (SuppressDepartures && engagement + delta < TutorialMinimumEngagement)
                delta = Mathf.Min(0f, TutorialMinimumEngagement - engagement);
            if (_model != null && _moodLocks.Contains(before.Id))
            {
                float bound = _model.EngagementRules.CalmUpperBound;
                // 차분은 bound 이하, 신남은 bound 초과. 경계에 걸리지 않게 조금 띄운다.
                delta = before.Stage == AudienceEngagementStage.Calm
                    ? Mathf.Min(delta, bound - 0.01f - engagement)
                    : Mathf.Max(delta, bound + 1f - engagement);
            }
            // 막혀서 남은 부동소수 찌꺼기는 0 으로 둔다. 모델은 아주 작은 변화를 '변화 없음'으로 거절한다.
            return Mathf.Abs(delta) < 0.001f ? 0f : delta;
        }

        /// <summary>[스테이지 이벤트 전용] 자연 감소 배율. 평소 1. 이벤트가 끝날 때 반드시 1 로 되돌린다.</summary>
        public float EngagementDecayMultiplier { get; set; } = 1f;

        static bool IsFeverActive =>
            FeverSystem.HasInstance && FeverSystem.Instance.IsActive;

        public bool ResetRoster()
        {
            if (_model == null) return false;

            _model.Reset(Time.time, _removed, _added);
            _gameOverRequested = false;

            for (int i = 0; i < _removed.Count; i++)
            {
                EventBus.Raise(new AudienceDeparted(
                    _removed[i],
                    AudienceDepartureReason.Reset));
            }

            for (int i = 0; i < _added.Count; i++)
            {
                EventBus.Raise(new AudienceJoined(
                    _added[i],
                    AudienceJoinReason.Initialization));
            }

            RaiseSummary();
            return true;
        }

        public bool TryGet(AudienceId id, out AudienceSnapshot audience)
        {
            if (_model != null) return _model.TryGet(id, out audience);
            audience = default;
            return false;
        }

        public bool TryAddRandom(
            AudienceJoinReason reason,
            out AudienceSnapshot audience)
        {
            audience = default;
            if (_model == null || !_model.TryAddRandom(Time.time, out audience))
                return false;

            EventBus.Raise(new AudienceJoined(audience, reason));
            RaiseSummary();
            return true;
        }

        public bool TryAdd(
            CrowdPreference preference,
            float engagement,
            AudienceJoinReason reason,
            out AudienceSnapshot audience)
        {
            audience = default;
            if (_model == null ||
                !_model.TryAdd(preference, engagement, Time.time, out audience))
                return false;

            EventBus.Raise(new AudienceJoined(audience, reason));
            RaiseSummary();
            return true;
        }

        public bool TryAdd(
            CrowdPreference preference,
            AudienceJoinReason reason,
            out AudienceSnapshot audience)
        {
            audience = default;
            if (_model == null ||
                !_model.TryAdd(preference, Time.time, out audience))
                return false;

            EventBus.Raise(new AudienceJoined(audience, reason));
            RaiseSummary();
            return true;
        }

        public bool TryChangeEngagement(
            AudienceId id,
            float delta,
            AudienceChangeReason reason,
            out AudienceSnapshot current)
        {
            if (IsFeverActive && delta < 0f)
                return TryGet(id, out current);

            if (HasTutorialGuard && _model != null && _model.TryGet(id, out AudienceSnapshot before))
                delta = GuardTutorial(before, delta);

            if (_model == null ||
                !_model.TryChangeEngagement(id, delta, out AudienceStateChange change, out bool departed))
            {
                current = default;
                return false;
            }

            current = change.Current;
            PublishStateMutation(change, reason, departed);
            return true;
        }

        public bool TrySetEngagement(
            AudienceId id,
            float engagement,
            AudienceChangeReason reason,
            out AudienceSnapshot current)
        {
            if (IsFeverActive &&
                _model != null &&
                _model.TryGet(id, out AudienceSnapshot previous) &&
                engagement < previous.Engagement)
            {
                current = previous;
                return true;
            }

            if (_model == null ||
                !_model.TrySetEngagement(
                    id,
                    engagement,
                    out AudienceStateChange change,
                    out bool departed))
            {
                current = default;
                return false;
            }

            current = change.Current;
            PublishStateMutation(change, reason, departed);
            return true;
        }

        public bool TryApplyCardReaction(
            AudienceId id,
            string cardId,
            int reactionValue,
            float cardEngagementMultiplier,
            out AudienceSnapshot current)
            => TryApplyCardReaction(
                new AudienceReactionResult(id, reactionValue),
                cardId,
                cardEngagementMultiplier,
                out current);

        /// <summary>판정 문맥(성향 칸 차이·기분 일치)을 AudienceCardReacted 에 함께 싣는다.</summary>
        public bool TryApplyCardReaction(
            AudienceReactionResult reaction,
            string cardId,
            float cardEngagementMultiplier,
            out AudienceSnapshot current)
        {
            AudienceId id = reaction.AudienceId;
            int reactionValue = reaction.Value;
            current = default;
            if (_model == null || !_model.TryGet(id, out AudienceSnapshot previous))
                return false;

            float multiplier = Mathf.Max(0f, cardEngagementMultiplier);
            // EngagementPenalty 는 점수 하한에 걸린 관객이 점수 대신 잃는 몰입도다 (반응값 배율과 무관한 고정량).
            float engagementDelta =
                reactionValue *
                _model.EngagementRules.EngagementPerReactionPoint *
                multiplier -
                reaction.EngagementPenalty;
            if (IsFeverActive && engagementDelta < 0f)
                engagementDelta = 0f;
            if (HasTutorialGuard) engagementDelta = GuardTutorial(previous, engagementDelta);

            float appliedDelta =
                _model.EngagementRules.Clamp(previous.Engagement + engagementDelta) -
                previous.Engagement;

            if (Mathf.Approximately(appliedDelta, 0f))
            {
                current = previous;
                EventBus.Raise(new AudienceCardReacted(
                    cardId ?? string.Empty,
                    reactionValue,
                    0f,
                    previous,
                    current,
                    reaction.ColumnDistance,
                    reaction.MoodMatched));
                return true;
            }

            if (!_model.TryChangeEngagement(
                    id,
                    appliedDelta,
                    out AudienceStateChange change,
                    out bool departed))
            {
                current = previous;
                return false;
            }

            current = change.Current;
            EventBus.Raise(new AudienceCardReacted(
                cardId ?? string.Empty,
                reactionValue,
                current.Engagement - previous.Engagement,
                previous,
                current,
                reaction.ColumnDistance,
                reaction.MoodMatched));
            PublishStateMutation(change, AudienceChangeReason.CardReaction, departed);
            return true;
        }

        public int ApplyFeverEngagementPulse(float engagementGain)
        {
            if (_model == null || !IsFeverActive || engagementGain <= 0f)
                return 0;

            int affectedCount = 0;
            for (int i = _model.Members.Count - 1; i >= 0; i--)
            {
                AudienceId id = _model.Members[i].Id;
                if (TryChangeEngagement(
                        id,
                        engagementGain,
                        AudienceChangeReason.CardReaction,
                        out _))
                {
                    affectedCount++;
                }
            }

            return affectedCount;
        }

        public bool TryRemove(
            AudienceId id,
            AudienceDepartureReason reason,
            out AudienceSnapshot removed)
        {
            removed = default;
            if (_model == null || !_model.TryRemove(id, out removed))
                return false;

            EventBus.Raise(new AudienceDeparted(removed, reason));
            RaiseSummary();
            RequestGameOverIfEmpty();
            return true;
        }

        void PublishStateMutation(
            AudienceStateChange change,
            AudienceChangeReason reason,
            bool departed)
        {
            if (departed)
            {
                EventBus.Raise(new AudienceDeparted(
                    change.Current,
                    AudienceDepartureReason.EngagementDepleted));
            }
            else
            {
                EventBus.Raise(new AudienceStateChanged(change, reason));
            }

            RaiseSummary();
            RequestGameOverIfEmpty();
        }

        void RequestGameOverIfEmpty()
        {
            if (_gameOverRequested || _model == null || _model.Count > 0)
                return;
            if (!GameManager.HasInstance || !GameManager.Instance.IsPlaying)
                return;

            _gameOverRequested = true;
            GameManager.Instance.GameOver();
        }

        void RaiseSummary() =>
            EventBus.Raise(new AudienceSummaryChanged(_model.CreateSummary()));

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready)
                ResetRoster();
            else if (e.Previous == GameState.Ready &&
                     e.Current == GameState.Playing &&
                     Count == 0)
                ResetRoster();
        }

        bool TryCreateModel()
        {
            if (engagementConfig == null)
            {
                Debug.LogError(
                    "[AudienceRoster] AudienceEngagementConfig is required.",
                    this);
                return false;
            }

            if (flowConfig == null)
            {
                Debug.LogError("[AudienceRoster] AudienceFlowConfig is required.", this);
                return false;
            }

            if (!engagementConfig.TryValidate(out string engagementError))
            {
                Debug.LogError(
                    $"[AudienceRoster] Invalid engagement config: {engagementError}",
                    engagementConfig);
                return false;
            }

            if (!flowConfig.TryValidate(out string flowError))
            {
                Debug.LogError(
                    $"[AudienceRoster] Invalid flow config: {flowError}",
                    flowConfig);
                return false;
            }

            AugmentRuntimeModifiers modifiers = AugmentRuntime.Current;
            _model = new AudienceRosterModel(
                engagementConfig.CreateRules(),
                flowConfig.CreateRules(
                    PerformanceIntroDirector.InitialAudienceBonus(modifiers),
                    modifiers.AudienceArrivalIntervalReduction));
            return true;
        }

        /// <summary>
        /// [스테이지 전용] 스테이지 프리셋으로 내부 모델을 다시 만들고 관객을 초기화한다.
        /// Playing 전(StageRuntimeDirector.Awake)에 한 번만 호출한다. 증강 보정은 프리셋 위에 합산된다.
        /// 전역 Config 에셋은 수정하지 않으며, 로스터는 씬 종속이라 다음 스테이지에 남지 않는다.
        /// </summary>
        public bool ConfigureForStage(AudienceStagePreset preset)
        {
            if (preset == null || engagementConfig == null) return false;

            AudienceEngagementRules engagement = preset.CreateEngagementRules(engagementConfig);
            AugmentRuntimeModifiers modifiers = AugmentRuntime.Current;
            AudienceFlowRules flow = preset.CreateFlowRules(
                PerformanceIntroDirector.InitialAudienceBonus(modifiers),
                modifiers.AudienceArrivalIntervalReduction);

            if (!engagement.TryValidate(out string engagementError))
            {
                Debug.LogError(
                    $"[AudienceRoster] Invalid stage preset '{preset.PresetId}': {engagementError}",
                    preset);
                return false;
            }

            if (!flow.TryValidate(out string flowError))
            {
                Debug.LogError(
                    $"[AudienceRoster] Invalid stage preset '{preset.PresetId}': {flowError}",
                    preset);
                return false;
            }

            _model = new AudienceRosterModel(engagement, flow);
            enabled = true;
            return ResetRoster();
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            if (engagementConfig == null)
                Debug.LogWarning(
                    "[AudienceRoster] AudienceEngagementConfig is not assigned.",
                    this);
            if (flowConfig == null)
                Debug.LogWarning("[AudienceRoster] AudienceFlowConfig is not assigned.", this);
        }
#endif
    }

    public static class AudienceRoster
    {
        static readonly AudienceSnapshot[] EmptyMembers = Array.Empty<AudienceSnapshot>();

        public static bool Exists => AudienceRosterSystem.HasInstance;
        public static int Count =>
            AudienceRosterSystem.HasInstance ? AudienceRosterSystem.Instance.Count : 0;
        public static IReadOnlyList<AudienceSnapshot> Members =>
            AudienceRosterSystem.HasInstance
                ? AudienceRosterSystem.Instance.Members
                : EmptyMembers;
        public static AudienceSummary Summary =>
            AudienceRosterSystem.HasInstance
                ? AudienceRosterSystem.Instance.Summary
                : default;

        public static bool TryGet(AudienceId id, out AudienceSnapshot audience)
        {
            if (AudienceRosterSystem.HasInstance)
                return AudienceRosterSystem.Instance.TryGet(id, out audience);

            audience = default;
            return false;
        }
    }
}
