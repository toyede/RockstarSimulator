using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextStage
{
    public enum AudienceReactionMode
    {
        PreferenceAndEngagement,
        FixedAllAudience,
        // (성향 점수 + 몰입도 점수) x 표 거리 배율. 프리팹에 번호로 저장되므로 뒤에만 추가한다.
        GridDistance
    }

    [Serializable]
    public sealed class AudienceReactionProfile
    {
        [SerializeField] private bool appliesToAudience = true;

        [Header("계산 방식")]
        [SerializeField] private AudienceReactionMode reactionMode;
        [SerializeField] private int fixedReactionValue = 1;

        [Header("성향별 값")]
        [SerializeField] private int chillScore = 1;
        [SerializeField] private int singalongScore = 1;
        [SerializeField] private int moshScore = 1;

        [Header("몰입도별 값")]
        [SerializeField] private int calmScore = 1;
        [SerializeField] private int middleScore = 2;
        [SerializeField] private int excitedScore = 3;

        [Header("표 거리 (GridDistance 모드)")]
        [SerializeField, Tooltip("정답 칸의 몰입도. 정답 열은 카드의 Target Preference. 하=Calm, 상=Excited")]
        private AudienceEngagementStage targetEngagement = AudienceEngagementStage.Excited;
        [SerializeField, Tooltip("켜면 이 카드의 관객별 음수 반응을 0으로 만든다 (감점·몰입도 하락 없음)")]
        private bool preventNegativeReaction;

        [Header("몰입도 적용")]
        [SerializeField, Min(0f)] private float engagementMultiplier = 1f;

        public AudienceReactionProfile()
        {
        }

        public AudienceReactionProfile(
            bool appliesToAudience,
            int chillScore,
            int singalongScore,
            int moshScore,
            int calmScore,
            int middleScore,
            int excitedScore,
            float engagementMultiplier)
        {
            this.appliesToAudience = appliesToAudience;
            this.chillScore = chillScore;
            this.singalongScore = singalongScore;
            this.moshScore = moshScore;
            this.calmScore = calmScore;
            this.middleScore = middleScore;
            this.excitedScore = excitedScore;
            this.engagementMultiplier = engagementMultiplier;
        }

        public bool AppliesToAudience => appliesToAudience;
        public AudienceReactionMode ReactionMode => reactionMode;
        public int FixedReactionValue => fixedReactionValue;
        public int ChillScore => chillScore;
        public int SingalongScore => singalongScore;
        public int MoshScore => moshScore;
        public int CalmScore => calmScore;
        public int MiddleScore => middleScore;
        public int ExcitedScore => excitedScore;
        public AudienceEngagementStage TargetEngagement => targetEngagement;
        public bool PreventNegativeReaction => preventNegativeReaction;
        public float EngagementMultiplier => Mathf.Max(0f, engagementMultiplier);

        public int ScoreFor(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return chillScore;
                case CrowdPreference.Singalong: return singalongScore;
                case CrowdPreference.Mosh: return moshScore;
                default: throw new ArgumentOutOfRangeException(nameof(preference), preference, null);
            }
        }

        public int ScoreFor(AudienceEngagementStage stage)
        {
            switch (stage)
            {
                case AudienceEngagementStage.Calm: return calmScore;
                case AudienceEngagementStage.Middle: return middleScore;
                case AudienceEngagementStage.Excited: return excitedScore;
                default: throw new ArgumentOutOfRangeException(nameof(stage), stage, null);
            }
        }

        public bool TryValidate(out string error)
        {
            if (!appliesToAudience)
            {
                error = string.Empty;
                return true;
            }

            if (engagementMultiplier < 0f)
            {
                error = "Engagement multiplier cannot be negative.";
                return false;
            }

            if (reactionMode == AudienceReactionMode.GridDistance)
            {
                // 부호는 거리 배율이 정한다. 점수는 크기만 담으므로 음수를 막는다.
                if (chillScore < 0 || singalongScore < 0 || moshScore < 0 ||
                    calmScore < 0 || excitedScore < 0)
                {
                    error = "GridDistance scores must be zero or positive.";
                    return false;
                }

                if (targetEngagement == AudienceEngagementStage.Middle)
                {
                    error = "GridDistance target engagement must be Calm or Excited.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }
    }

    public readonly struct AudienceReactionResult
    {
        public AudienceReactionResult(
            AudienceId audienceId,
            int preferenceScore,
            int stageScore)
        {
            AudienceId = audienceId;
            PreferenceScore = preferenceScore;
            StageScore = stageScore;
            Value = preferenceScore + stageScore;
            ColumnDistance = NoColumnDistance;
            MoodMatched = false;
            EngagementPenalty = 0f;
        }

        public AudienceReactionResult(AudienceId audienceId, int fixedValue)
            : this(audienceId, fixedValue, NoColumnDistance, false)
        {
        }

        /// <summary>
        /// 표 거리 계산 결과. columnDistance 는 성향 열 차이(0~2), 표 거리가 아니면 -1.
        /// </summary>
        public AudienceReactionResult(
            AudienceId audienceId,
            int value,
            int columnDistance,
            bool moodMatched)
        {
            AudienceId = audienceId;
            PreferenceScore = 0;
            StageScore = 0;
            Value = value;
            ColumnDistance = columnDistance;
            MoodMatched = moodMatched;
            EngagementPenalty = 0f;
        }

        AudienceReactionResult(
            AudienceId audienceId,
            int value,
            int columnDistance,
            bool moodMatched,
            float engagementPenalty)
            : this(audienceId, value, columnDistance, moodMatched)
        {
            EngagementPenalty = Mathf.Max(0f, engagementPenalty);
        }

        public const int NoColumnDistance = -1;

        public AudienceId AudienceId { get; }
        public int PreferenceScore { get; }
        public int StageScore { get; }
        public int Value { get; }
        /// <summary>카드 색과 관객 성향 열의 차이 (0 같은 색, 1 이웃, 2 반대). 표 거리가 아니면 -1.</summary>
        public int ColumnDistance { get; }
        /// <summary>카드가 노리는 기분과 관객의 현재 기분이 같은지. 표 거리가 아니면 false.</summary>
        public bool MoodMatched { get; }
        public bool HasGridContext => ColumnDistance >= 0;
        public AudienceReactionTier Tier => AudienceReactionTiers.From(ColumnDistance, MoodMatched);

        /// <summary>점수(Value)와 별개로 몰입도에서만 더 깎는 양 (0 이상). 점수 하한에 걸린 관객에게 쓴다.</summary>
        public float EngagementPenalty { get; }
        /// <summary>표정 예고용 값. 점수는 0이어도 몰입도가 깎이면 싫어하는 반응(음수)으로 본다.</summary>
        public int DisplayValue =>
            Value == 0 && EngagementPenalty > 0f ? -Mathf.CeilToInt(EngagementPenalty) : Value;

        /// <summary>같은 판정 문맥(거리·기분)을 유지한 채 최종 값만 바꾼다.</summary>
        public AudienceReactionResult WithValue(int value) =>
            new AudienceReactionResult(AudienceId, value, ColumnDistance, MoodMatched, EngagementPenalty);

        /// <summary>같은 판정 결과에 몰입도 전용 감소량만 얹는다.</summary>
        public AudienceReactionResult WithEngagementPenalty(float engagementPenalty) =>
            new AudienceReactionResult(AudienceId, Value, ColumnDistance, MoodMatched, engagementPenalty);
    }

    /// <summary>
    /// 결과 표시 단계(개혁안 A1). 점수가 아니라 규칙상 표 거리(성향 열 차이 + 기분 불일치)로 나눈다.
    /// </summary>
    public enum AudienceReactionTier
    {
        None = -1,
        Best = 0,
        Good = 1,
        Meh = 2,
        Worst = 3
    }

    public static class AudienceReactionTiers
    {
        public static AudienceReactionTier From(int columnDistance, bool moodMatched)
        {
            if (columnDistance < 0) return AudienceReactionTier.None;
            return (AudienceReactionTier)Mathf.Clamp(columnDistance + (moodMatched ? 0 : 1), 0, 3);
        }
    }

    public static class AudienceReactionResolver
    {
        public static AudienceReactionResult Resolve(
            AudienceReactionProfile profile,
            AudienceSnapshot audience)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));

            if (!profile.AppliesToAudience)
                return new AudienceReactionResult(audience.Id, 0, 0);

            if (profile.ReactionMode == AudienceReactionMode.FixedAllAudience)
                return new AudienceReactionResult(
                    audience.Id,
                    profile.FixedReactionValue);

            if (profile.ReactionMode == AudienceReactionMode.GridDistance)
                throw new InvalidOperationException(
                    "GridDistance needs the card's target preference and distance multipliers.");

            var result = new AudienceReactionResult(
                audience.Id,
                profile.ScoreFor(audience.Preference),
                profile.ScoreFor(audience.Stage));
            return profile.PreventNegativeReaction && result.Value < 0
                ? new AudienceReactionResult(audience.Id, 0)
                : result;
        }

        /// <summary>
        /// 카드 문맥(정답 열, 거리 배율표)이 필요한 계산. GridDistance 가 아니면 기본 계산과 같다.
        /// 반응 = (관객 성향 점수 + 관객 몰입도 점수) x 배율[정답 칸과의 거리].
        /// </summary>
        public static AudienceReactionResult Resolve(
            AudienceReactionProfile profile,
            AudienceSnapshot audience,
            CrowdPreference targetPreference,
            IReadOnlyList<float> distanceMultipliers)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));

            if (!profile.AppliesToAudience ||
                profile.ReactionMode != AudienceReactionMode.GridDistance)
                return Resolve(profile, audience);

            if (distanceMultipliers == null || distanceMultipliers.Count == 0)
                throw new ArgumentException(
                    "Distance multipliers are required for GridDistance.",
                    nameof(distanceMultipliers));

            int distance = GridDistance(
                targetPreference,
                profile.TargetEngagement,
                audience.Preference,
                audience.Stage);
            float multiplier =
                distanceMultipliers[Mathf.Min(distance, distanceMultipliers.Count - 1)];
            int magnitude =
                profile.ScoreFor(audience.Preference) + profile.ScoreFor(audience.Stage);
            int value = Mathf.RoundToInt(magnitude * multiplier);
            if (profile.PreventNegativeReaction && value < 0) value = 0;
            return new AudienceReactionResult(
                audience.Id,
                value,
                Mathf.Abs((int)targetPreference - (int)audience.Preference),
                audience.Stage == profile.TargetEngagement);
        }

        /// <summary>
        /// 성향 열(Chill-Singalong-Mosh)과 몰입도 행(상/하)으로 만든 표에서의 칸 거리 (0~3).
        /// </summary>
        public static int GridDistance(
            CrowdPreference cardPreference,
            AudienceEngagementStage cardEngagement,
            CrowdPreference audiencePreference,
            AudienceEngagementStage audienceStage)
        {
            int column = Mathf.Abs((int)cardPreference - (int)audiencePreference);
            int row = audienceStage == cardEngagement ? 0 : 1;
            return column + row;
        }
    }
}
