using System;
using UnityEngine;

namespace ContextStage
{
    internal struct BandCardPlayed
    {
        public bool fever;
        public int best, chosen, positive, audience;
    }

    // Stored with each frozen report, never incremented by opening a UI.
    [Serializable]
    public struct BandPlayStats
    {
        public bool tracked;
        public int choices, bestChoices, responses, requests, hits, atRisk, rescued;
        public float positiveShare, playSeconds, feverSeconds;
        public int feverCards, fevers, peakCombo;
    }

    public struct BandReputation
    {
        public Vector3Int points;
        public int shows;
        Vector3 primary;
        Vector3Int last;

        public static BandReputation Read(TourRunState run, int count = int.MaxValue)
        {
            BandReputation total = default;
            if (run?.stageResults != null)
                for (int i = 0; i < Mathf.Min(count, run.stageResults.Count); i++)
                    total.Add(run.stageResults[i]);
            return total;
        }

        static float Scale(Vector2 range, float value) => Mathf.InverseLerp(range.x, range.y, value);

        // Unavailable measures carry no weight. A single opportunity should not decide a tour.
        static float Rate(int successes, int n, int confidence) => n <= 0 ? -1 :
            Mathf.Lerp(.5f, successes / (float)n, n / (float)Mathf.Max(1, confidence));

        static int Award(Vector3 weights, float a, float b, float c)
        {
            if (a < 0) weights.x = 0;
            if (b < 0) weights.y = 0;
            if (c < 0) weights.z = 0;
            float sum = weights.x + weights.y + weights.z;
            return sum <= 0 ? 0 : Mathf.RoundToInt(100 * Mathf.Clamp01(
                Vector3.Dot(weights, new Vector3(a,b,c)) / sum));
        }

        void Add(StageResult show)
        {
            PerformanceReport report = show?.report;
            if (report == null || !report.band.tracked) return;
            var s = report.band;
            var rules = BandReputationRules.Current;
            float choice = s.choices == 0 ? -1 :
                Scale(rules.choiceRange, Rate(s.bestChoices, s.choices, rules.confidenceSamples));
            float missions = report.MissionsTotal == 0 ? -1 : report.MissionsWon / (float)report.MissionsTotal;
            float grade = show.rank switch { "S" => 1, "A" => .75f, "B" => .5f, "C" => .25f, _ => 0 };
            float hit = Rate(s.hits, s.requests, rules.confidenceSamples);
            float reach = s.responses == 0 ? -1 : Scale(rules.responseRange, s.positiveShare / s.responses);
            float rescue = Rate(s.rescued, s.atRisk, rules.confidenceSamples);
            float burst = s.feverSeconds > 0 ? Scale(rules.burstRange, s.feverCards / s.feverSeconds) : 0;
            float frequency = s.playSeconds > 0 ? Scale(rules.feverRange, 60 * s.fevers / s.playSeconds) : 0;
            last = new Vector3Int(
                Award(rules.musicianship, choice, missions, grade),
                Award(rules.rapport, hit, reach, rescue),
                Award(rules.presence, burst, frequency, Scale(rules.comboRange, s.peakCombo)));
            points += last;
            primary += new Vector3(choice < 0 ? .5f : choice, hit < 0 ? .5f : hit, burst);
            shows++;
        }

        // XP remains uncapped even when the display reaches MAX. No random draw or quota.
        public int Leader
        {
            get
            {
                int best = 0;
                for (int i = 1; i < 3; i++)
                {
                    if (points[i] != points[best]) { if (points[i] > points[best]) best = i; }
                    else if (!Mathf.Approximately(primary[i], primary[best]))
                    { if (primary[i] > primary[best]) best = i; }
                    else if (last[i] > last[best]) best = i;
                }
                return best;
            }
        }
    }
}
