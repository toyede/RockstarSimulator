using System;
using UnityEngine;

namespace ContextStage
{
    public readonly struct AudienceEngagementRules
    {
        public AudienceEngagementRules(
            float maxEngagement,
            float initialEngagementMin,
            float initialEngagementMax,
            float calmUpperBound,
            float middleUpperBound,
            float naturalDecayPerSecond,
            float engagementPerReactionPoint)
        {
            MaxEngagement = maxEngagement;
            InitialEngagementMin = initialEngagementMin;
            InitialEngagementMax = initialEngagementMax;
            CalmUpperBound = calmUpperBound;
            MiddleUpperBound = middleUpperBound;
            NaturalDecayPerSecond = naturalDecayPerSecond;
            EngagementPerReactionPoint = engagementPerReactionPoint;
        }

        public float MaxEngagement { get; }
        public float InitialEngagementMin { get; }
        public float InitialEngagementMax { get; }
        public float CalmUpperBound { get; }
        public float MiddleUpperBound { get; }
        public float NaturalDecayPerSecond { get; }
        public float EngagementPerReactionPoint { get; }

        public bool TryValidate(out string error)
        {
            if (MaxEngagement <= 0f)
            {
                error = "Max engagement must be greater than zero.";
                return false;
            }

            if (InitialEngagementMin < 0f ||
                InitialEngagementMax < InitialEngagementMin ||
                InitialEngagementMax > MaxEngagement)
            {
                error = "Initial engagement range must stay within 0..max.";
                return false;
            }

            // 몰입도는 하(Calm)/상(Excited) 2단계다. MiddleUpperBound 는 더 이상 판정에 쓰지 않는다.
            if (CalmUpperBound <= 0f || CalmUpperBound >= MaxEngagement)
            {
                error = "Stage boundary must satisfy 0 < low/high boundary < max.";
                return false;
            }

            if (NaturalDecayPerSecond < 0f)
            {
                error = "Natural decay cannot be negative.";
                return false;
            }

            if (EngagementPerReactionPoint < 0f)
            {
                error = "Engagement per reaction point cannot be negative.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public float Clamp(float engagement) =>
            Mathf.Clamp(engagement, 0f, MaxEngagement);

        /// <summary>경계 이하는 하(Calm), 초과는 상(Excited). Middle 은 반환하지 않는다.</summary>
        public AudienceEngagementStage ResolveStage(float engagement)
        {
            return Clamp(engagement) <= CalmUpperBound
                ? AudienceEngagementStage.Calm
                : AudienceEngagementStage.Excited;
        }

        public float DrawInitialEngagement(System.Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            return Mathf.Lerp(
                InitialEngagementMin,
                InitialEngagementMax,
                (float)random.NextDouble());
        }
    }

    public readonly struct AudienceFlowRules
    {
        public AudienceFlowRules(
            int initialAudienceCount,
            int maximumAudienceCount,
            float chillWeight,
            float singalongWeight,
            float moshWeight,
            int randomSeed,
            float arrivalCheckInterval,
            float arrivalChance,
            bool balancedInitialComposition = false)
        {
            BalancedInitialComposition = balancedInitialComposition;
            InitialAudienceCount = initialAudienceCount;
            MaximumAudienceCount = maximumAudienceCount;
            ChillWeight = chillWeight;
            SingalongWeight = singalongWeight;
            MoshWeight = moshWeight;
            RandomSeed = randomSeed;
            ArrivalCheckInterval = arrivalCheckInterval;
            ArrivalChance = arrivalChance;
        }

        public int InitialAudienceCount { get; }
        public int MaximumAudienceCount { get; }
        public float ChillWeight { get; }
        public float SingalongWeight { get; }
        public float MoshWeight { get; }
        public int RandomSeed { get; }
        public float ArrivalCheckInterval { get; }
        public float ArrivalChance { get; }

        /// <summary>
        /// true 면 시작 관객을 가중치 추첨 대신 성향별 같은 수(나머지는 무작위 성향에 1명씩)로 만든다.
        /// 공연 중 유입은 이 값과 무관하게 가중치 추첨이다.
        /// </summary>
        public bool BalancedInitialComposition { get; }

        public bool TryValidate(out string error)
        {
            if (InitialAudienceCount < 1 ||
                MaximumAudienceCount < InitialAudienceCount)
            {
                error = "Audience counts must satisfy 1 <= initial <= maximum.";
                return false;
            }

            if (ChillWeight < 0f || SingalongWeight < 0f || MoshWeight < 0f ||
                ChillWeight + SingalongWeight + MoshWeight <= 0f)
            {
                error = "Preference weights must be non-negative with a positive total.";
                return false;
            }

            if (ArrivalCheckInterval < 0f)
            {
                error = "Arrival check interval cannot be negative.";
                return false;
            }

            if (ArrivalChance < 0f || ArrivalChance > 1f)
            {
                error = "Arrival chance must stay within 0..1.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public CrowdPreference DrawPreference(System.Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));

            double total = ChillWeight + SingalongWeight + MoshWeight;
            double roll = random.NextDouble() * total;
            if (roll < ChillWeight) return CrowdPreference.Chill;
            if (roll < ChillWeight + SingalongWeight) return CrowdPreference.Singalong;
            return CrowdPreference.Mosh;
        }
    }
}
