using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextStage
{
    /// <summary>이 콤보 수 이상일 때 적용할 점수 배율 한 단계.</summary>
    [Serializable]
    public struct ComboMultiplierStep
    {
        [Min(1)] public int minCombo;
        [Min(1f)] public float multiplier;
    }

    [CreateAssetMenu(
        fileName = "ComboFeverConfig",
        menuName = "Context Stage/Combo Fever Config")]
    public sealed class ComboFeverConfig : ScriptableObject
    {
        [Header("Combo Score Multipliers")]
        [SerializeField, Tooltip("콤보 단계별 배율. 비어 있으면 아래 2·4·6 콤보 값을 사용한다")]
        List<ComboMultiplierStep> multiplierSteps = new List<ComboMultiplierStep>();
        [SerializeField, Min(1f)] float twoComboMultiplier = 1.35f;
        [SerializeField, Min(1f)] float fourComboMultiplier = 2f;
        [SerializeField, Min(1f)] float sixComboMultiplier = 3f;

        [Header("Fever")]
        [SerializeField, Min(1)] int feverComboInterval = 5;
        [SerializeField, Min(0.1f)] float feverDuration = 3f;
        [SerializeField, Min(0)] int feverScorePerAudience = 10;
        [SerializeField, Min(0f)] float feverEngagementGainPerAudience = 2f;
        [SerializeField, Min(1), Tooltip("피버 1회당 기존 보상을 전부 받는 공연 카드 장수")]
        int fullValueFeverCards = 5;
        [SerializeField, Range(0f, 1f), Tooltip("기준 장수 초과 시 한 장마다 줄이는 비율 (합산)")]
        float feverFalloffPerCard = .1f;
        [SerializeField, Range(0f, 1f), Tooltip("연속 사용해도 유지되는 피버 점수 비율")]
        float minimumFeverRate = .5f;

        public int FeverComboInterval => Mathf.Max(1, feverComboInterval);
        public float FeverDuration => Mathf.Max(0.1f, feverDuration);
        public int FeverScorePerAudience => Mathf.Max(0, feverScorePerAudience);
        public float FeverEngagementGainPerAudience =>
            Mathf.Max(0f, feverEngagementGainPerAudience);

        public int FullValueFeverCards => Mathf.Max(1, fullValueFeverCards);

        /// <summary>이번 피버에서 이미 득점한 공연 카드 수를 기준으로 다음 한 장의 보상을 구한다.</summary>
        public int FeverPayout(int audienceCount, float comboMultiplier, int paidCards)
        {
            int beyond = Mathf.Max(0, paidCards + 1 - FullValueFeverCards);
            float rate = Mathf.Max(Mathf.Clamp01(minimumFeverRate), 1f - beyond * Mathf.Clamp01(feverFalloffPerCard));
            return Mathf.RoundToInt(Mathf.Max(0, audienceCount) * FeverScorePerAudience * comboMultiplier * rate);
        }

        public float ResolveMultiplier(int combo)
        {
            if (multiplierSteps != null && multiplierSteps.Count > 0)
            {
                // 순서와 무관하게 조건을 만족하는 가장 높은 단계를 쓴다.
                int bestCombo = 0;
                float best = 1f;
                for (int i = 0; i < multiplierSteps.Count; i++)
                {
                    ComboMultiplierStep step = multiplierSteps[i];
                    if (combo < step.minCombo || step.minCombo < bestCombo) continue;
                    bestCombo = step.minCombo;
                    best = Mathf.Max(1f, step.multiplier);
                }
                return best;
            }

            if (combo >= 6) return Mathf.Max(1f, sixComboMultiplier);
            if (combo >= 4) return Mathf.Max(1f, fourComboMultiplier);
            if (combo >= 2) return Mathf.Max(1f, twoComboMultiplier);
            return 1f;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            twoComboMultiplier = Mathf.Max(1f, twoComboMultiplier);
            fourComboMultiplier = Mathf.Max(
                twoComboMultiplier,
                fourComboMultiplier);
            sixComboMultiplier = Mathf.Max(
                fourComboMultiplier,
                sixComboMultiplier);
            feverComboInterval = Mathf.Max(1, feverComboInterval);
            feverDuration = Mathf.Max(0.1f, feverDuration);
            feverScorePerAudience = Mathf.Max(0, feverScorePerAudience);
            feverEngagementGainPerAudience = Mathf.Max(
                0f,
                feverEngagementGainPerAudience);
        }
#endif
    }
}
