namespace ContextStage
{
    public readonly struct AudienceJoined
    {
        public AudienceJoined(AudienceSnapshot audience, AudienceJoinReason reason)
        {
            Audience = audience;
            Reason = reason;
        }

        public AudienceSnapshot Audience { get; }
        public AudienceJoinReason Reason { get; }
    }

    public readonly struct AudienceStateChanged
    {
        public AudienceStateChanged(AudienceStateChange change, AudienceChangeReason reason)
        {
            Previous = change.Previous;
            Current = change.Current;
            Reason = reason;
        }

        public AudienceSnapshot Previous { get; }
        public AudienceSnapshot Current { get; }
        public AudienceChangeReason Reason { get; }
        public bool StageChanged => Previous.Stage != Current.Stage;
    }

    /// <summary>
    /// 플레이어가 그 관객의 취향을 처음 알아냈다('알아냄' 도장). 튜토리얼이 읽는다.
    /// ByInspection: 카드 반응이 아니라 관객을 살펴봐서(마우스 올리기·꾹 누르기) 알아냈다.
    /// </summary>
    public readonly struct AudiencePreferenceDiscovered
    {
        public AudiencePreferenceDiscovered(AudienceId id, bool byInspection = false)
        {
            Id = id;
            ByInspection = byInspection;
        }
        public AudienceId Id { get; }
        public bool ByInspection { get; }
    }

    public readonly struct AudienceDeparted
    {
        public AudienceDeparted(AudienceSnapshot audience, AudienceDepartureReason reason)
        {
            Audience = audience;
            Reason = reason;
        }

        public AudienceSnapshot Audience { get; }
        public AudienceDepartureReason Reason { get; }
    }

    public readonly struct AudienceCardReacted
    {
        public AudienceCardReacted(
            string cardId,
            int reactionValue,
            float engagementDelta,
            AudienceSnapshot previous,
            AudienceSnapshot current)
            : this(cardId, reactionValue, engagementDelta, previous, current,
                AudienceReactionResult.NoColumnDistance, false)
        {
        }

        public AudienceCardReacted(
            string cardId,
            int reactionValue,
            float engagementDelta,
            AudienceSnapshot previous,
            AudienceSnapshot current,
            int columnDistance,
            bool moodMatched)
        {
            CardId = cardId;
            ReactionValue = reactionValue;
            EngagementDelta = engagementDelta;
            Previous = previous;
            Current = current;
            ColumnDistance = columnDistance;
            MoodMatched = moodMatched;
        }

        public string CardId { get; }
        public int ReactionValue { get; }
        public float EngagementDelta { get; }
        public AudienceSnapshot Previous { get; }
        public AudienceSnapshot Current { get; }
        /// <summary>판정에 쓴 성향 열 차이 (0 같은 색, 1 이웃, 2 반대). 표 거리 카드가 아니면 -1.</summary>
        public int ColumnDistance { get; }
        /// <summary>판정에 쓴 기분 일치 여부. 표시 쪽에서 다시 계산하지 않는다.</summary>
        public bool MoodMatched { get; }
        public bool HasGridContext => ColumnDistance >= 0;
        public AudienceReactionTier Tier => AudienceReactionTiers.From(ColumnDistance, MoodMatched);
    }

    public readonly struct AudienceSummaryChanged
    {
        public AudienceSummaryChanged(AudienceSummary summary)
        {
            Summary = summary;
        }

        public AudienceSummary Summary { get; }
    }
}
