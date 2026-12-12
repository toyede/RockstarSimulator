using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// Stage 3 「깃발 웨이브」 (festival_flag_wave). 조건형: 콤보가 triggerCombo 에 닿으면 시작 (쿨다운·횟수 제한).
    /// 두 깃발 관객의 개별 양수 반응을 수집한다. 합계, 피버 점수 또는 콤보 판정으로 대체하지 않는다.
    /// </summary>
    public sealed class FlagWaveRule : StageEventRule
    {
        [Header("깃발 웨이브")]
        [SerializeField, Min(1), Tooltip("이 콤보에 닿으면 시작")] int triggerCombo = 10;
        [SerializeField, Min(0f), Tooltip("다음 발동까지 쿨다운(초)")] float cooldown = 25f;
        [SerializeField, Min(1), Tooltip("한 공연 최대 발동 횟수")] int maxTriggers = 3;
        [SerializeField, Min(0f), Tooltip("성공 시 전 관객 몰입도 회복")] float engagementGain = 8f;
        [SerializeField, Min(0), Tooltip("성공 시 합류하는 관객 수")] int joinCount = 2;

        readonly AudienceId[] _targets = new AudienceId[2];
        readonly float[] _lastX = new float[2];
        readonly System.Collections.Generic.List<(AudienceSnapshot fan, float x, float priority)> _candidates = new();
        AudienceRosterPresenter _presenter;
        int _cheers, _thisCard, _triggers;
        string _reactingCard;
        float _nextAllowedAt, _retryAt;
        bool _queued;

        internal AudienceId TargetAt(int index) => _targets[index];
        internal bool Cheered(int index) => (_cheers & (1 << index)) != 0;
        int Count => (Cheered(0) ? 1 : 0) + (Cheered(1) ? 1 : 0);
        protected override MissionGoal Goal => new(Count, 2);
        protected override string Instruction => "깃발 든 두 관객을 각각 한 번씩 환호시키세요!";
        protected override string ProgressText => $"{Count}/2";

        protected override void OnEventRuleActivate(StageRuleContext context)
        {
            _triggers = 0;
            _nextAllowedAt = _retryAt = 0f;
            _queued = false;
            _presenter = FindFirstObjectByType<AudienceRosterPresenter>();
            EventBus.Subscribe<AudienceCardReacted>(OnReaction);
        }

        protected override void OnEventRuleDeactivate()
        {
            EventBus.Unsubscribe<AudienceCardReacted>(OnReaction);
            _candidates.Clear();
        }

        protected override void OnComboChanged(ComboChanged e)
        {
            if (IsEventActive || _triggers >= maxTriggers) return;
            _queued = e.CurrentCombo >= triggerCombo && PerformanceTimer.Elapsed >= _nextAllowedAt;
        }

        // The triggering play is still resolving during ComboChanged. Pick against the refilled hand.
        protected override void OnIdleTick()
        {
            if (!_queued || PerformanceTimer.Elapsed < _retryAt) return;
            _retryAt = PerformanceTimer.Elapsed + .2f;
            if (TryBegin()) _triggers++;
        }

        bool CanCheer(AudienceSnapshot fan)
        {
            if (!CardSystem.HasInstance) return false;
            var cards = CardSystem.Instance;
            for (int i = 0; i < cards.HandCount; i++)
            {
                var card = cards.GetCard(i);
                if (card != null && card.Role != CardRole.Utility &&
                    cards.TryPreviewAudienceReaction(card, fan, out var result) && result.Value > 0) return true;
            }
            return false;
        }

        float Position(AudienceId id, float fallback) =>
            _presenter != null && _presenter.TryGetActor(id, out var actor) && actor != null
                ? actor.transform.position.x : fallback;

        void Gather()
        {
            _candidates.Clear();
            var roster = Context.AudienceRoster;
            if (roster == null) return;
            var camera = Camera.main;
            float threshold = roster.EngagementConfig != null ? roster.EngagementConfig.WarningUpperBound : 30f;
            for (int i = 0; i < roster.Count; i++)
            {
                var fan = roster.Members[i];
                if (fan.Engagement <= threshold) continue;
                float x = Position(fan.Id, i);
                float screenX = camera == null ? .5f : camera.WorldToViewportPoint(new Vector3(x, 0)).x;
                // Prefer the open sky between the clock and the score, even after a short walk.
                float priority = screenX >= .17f && screenX <= .66f ? 35 : 0;
                if (CanCheer(fan)) priority += 18;
                _candidates.Add((fan, x, priority));
            }
        }

        protected override bool CanBegin()
        {
            if (!base.CanBegin()) return false;
            Gather();
            return _candidates.Count >= 2;
        }

        protected override void OnEventBegin()
        {
            _queued = false;
            _cheers = _thisCard = 0;
            _reactingCard = null;
            float best = float.NegativeInfinity;
            for (int i = 0; i < _candidates.Count; i++)
            for (int j = i + 1; j < _candidates.Count; j++)
            {
                var a = _candidates[i];
                var b = _candidates[j];
                float distance = Mathf.Abs(a.x - b.x);
                float score = a.priority + b.priority
                    + (a.fan.Preference != b.fan.Preference ? 5 : 0) + Mathf.Min(distance, 10);
                if (score <= best) continue;
                best = score;
                if (a.x > b.x) (a, b) = (b, a);
                _targets[0] = a.fan.Id;
                _targets[1] = b.fan.Id;
                _lastX[0] = a.x;
                _lastX[1] = b.x;
            }
        }

        protected override void OnEventTick(float deltaTime)
        {
            for (int i = 0; i < 2; i++)
            {
                if (Cheered(i)) continue;
                if (Context.AudienceRoster.TryGet(_targets[i], out _))
                {
                    _lastX[i] = Position(_targets[i], _lastX[i]);
                    continue;
                }

                Gather();
                float nearest = float.PositiveInfinity;
                foreach (var candidate in _candidates)
                {
                    if (candidate.fan.Id == _targets[1 - i]) continue;
                    float distance = Mathf.Abs(candidate.x - _lastX[i]) - candidate.priority * .15f;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    _targets[i] = candidate.fan.Id;
                }
                if (!float.IsPositiveInfinity(nearest)) continue;
                // No fair replacement. Don't charge the player a failure.
                _nextAllowedAt = PerformanceTimer.Elapsed + cooldown;
                Cancel();
                return;
            }
        }

        void OnReaction(AudienceCardReacted e)
        {
            if (!IsEventActive || e.ReactionValue <= 0) return;
            if (e.CardId != _reactingCard) _thisCard = 0;
            _reactingCard = e.CardId;
            for (int i = 0; i < 2; i++)
                if (e.Current.Id == _targets[i]) _thisCard |= 1 << i;
        }

        protected override void OnCardResolved(CardResolved e)
        {
            if (!IsEventActive) return;
            if (e.Role != CardRole.Utility && e.CardId == _reactingCard) _cheers |= _thisCard;
            _thisCard = 0;
            _reactingCard = null;
        }

        protected override bool CheckSuccess() => Count == 2;

        protected override string OnEventEnd(bool success)
        {
            _nextAllowedAt = PerformanceTimer.Elapsed + cooldown;
            if (!success) return "웨이브가 흐지부지 끝났습니다.";

            AudienceRosterSystem roster = Context.AudienceRoster;
            int joined = 0;
            if (roster != null)
            {
                roster.ApplyFeverEngagementPulse(engagementGain);
                for (int i = 0; i < joinCount; i++)
                    if (roster.TryAddRandom(AudienceJoinReason.RuntimeCommand, out _)) joined++;
            }
            return joined > 0
                ? $"깃발이 물결쳤습니다! 관객 {joined}명이 합류했습니다."
                : "깃발이 물결쳤습니다! 관객 전원의 몰입도가 올랐습니다.";
        }
    }
}
