using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextStage
{
    /// <summary>엔딩 종류. ID 는 DialogueCatalog 의 시퀀스 ID 와 같다.</summary>
    public enum TourEndingKind
    {
        /// <summary>투어 실패 (공연장에서 쫓겨남)</summary>
        Bad,
        /// <summary>전 스테이지 S 랭크</summary>
        AllS,
        /// <summary>크라우드서핑</summary>
        Mosh,
        /// <summary>떼창</summary>
        Singalong,
        /// <summary>첫 싱글</summary>
        Chill,
    }

    /// <summary>판정된 엔딩과 그 근거. 결말 화면과 대화 재생이 이 값만 본다.</summary>
    public sealed class TourEndingVerdict
    {
        public TourEndingKind kind;
        /// <summary>DialogueCatalog 시퀀스 ID (배드 엔딩은 합류 전이면 ending_bad_before_join)</summary>
        public string sequenceId;
        public bool failed;
        /// <summary>실패한 노드 순번 (0부터). 성공이면 -1</summary>
        public int failedNodeIndex = -1;
        public bool allS;
        public CrowdPreference topPreference;
        public int topPreferenceScore;
        public int[] scoreByPreference = new int[PerformanceReport.PreferenceCount];
        public int[] cardsByPreference = new int[PerformanceReport.PreferenceCount];
        // 공연별로 정규화한 엔딩 점수. 결과창의 실제 최다 호응 관객(topPreference)과 구분한다.
        public float[] styleByPreference = new float[PerformanceReport.PreferenceCount];
        public int totalScore;
        public int clearedCount;
        public string ranks = "";
    }

    /// <summary>
    /// 엔딩 판정. 확정된 투어 상태(StageResult + PerformanceReport)만 읽는다.
    ///
    ///   1. 투어 실패 → Bad. 스컹크가 합류하기 전(첫 노드에서 실패)이면 ending_bad_before_join, 그 뒤면 ending_bad
    ///   2. 성공 + 모든 공연 S 랭크 → AllS
    ///   3. 일반 엔딩은 누적 연주력 / 교감력 / 장악력. 구버전 기록에만 종전 계산을 쓴다.
    ///
    /// 보스전 패배는 목표 점수 미달 = 공연 실패이므로 1번(Bad)으로 간다.
    /// </summary>
    public static class TourEndingSelector
    {
        public const string BadBeforeJoinId = "ending_bad_before_join";

        /// <summary>스컹크가 합류하는 노드 순번(0부터). 이 노드 이전에 실패하면 합류 전 배드 엔딩.</summary>
        public const int SkunkJoinNodeIndex = 1;

        public static TourEndingVerdict Resolve(TourRunState run)
        {
            var v = new TourEndingVerdict();
            if (run == null) { v.kind = TourEndingKind.Bad; v.failed = true; v.sequenceId = SequenceIdFor(TourEndingKind.Bad); return v; }

            v.totalScore = run.totalScore;
            var ranks = new List<string>();
            bool allS = true;
            for (int i = 0; run.stageResults != null && i < run.stageResults.Count; i++)
            {
                StageResult r = run.stageResults[i];
                if (r == null) continue;
                if (r.cleared) v.clearedCount++;
                ranks.Add(string.IsNullOrEmpty(r.rank) ? "F" : r.rank);
                if (!r.cleared || r.rank != "S") allS = false;
                if (r.report == null) continue;
                for (int p = 0; p < PerformanceReport.PreferenceCount; p++)
                {
                    v.scoreByPreference[p] += r.report.ScoreFor((CrowdPreference)p);
                    v.cardsByPreference[p] += r.report.CardsFor((CrowdPreference)p);
                }
            }
            v.ranks = string.Join(" ", ranks);
            PerformanceReport.TopPreference(v.scoreByPreference, v.cardsByPreference, out v.topPreference, out v.topPreferenceScore);

            BandReputation band = BandReputation.Read(run);
            if (band.shows > 0)
                for (int i = 0; i < 3; i++) v.styleByPreference[i] = band.points[i];

            v.failed = run.phase == RunPhase.Failed || FindFailedNodeIndex(run, out v.failedNodeIndex);
            if (v.failed)
            {
                if (v.failedNodeIndex < 0) FindFailedNodeIndex(run, out v.failedNodeIndex);
                v.kind = TourEndingKind.Bad;
                v.sequenceId = v.failedNodeIndex >= 0 && v.failedNodeIndex < SkunkJoinNodeIndex
                    ? BadBeforeJoinId
                    : SequenceIdFor(TourEndingKind.Bad);
                return v;
            }

            v.allS = allS && HasFullTour(run, v.clearedCount);
            if (v.allS)
            {
                v.kind = TourEndingKind.AllS;
            }
            else
            {
                switch (band.shows > 0 ? (CrowdPreference)band.Leader : ChooseStyle(run, v))
                {
                    case CrowdPreference.Chill: v.kind = TourEndingKind.Chill; break;
                    case CrowdPreference.Singalong: v.kind = TourEndingKind.Singalong; break;
                    default: v.kind = TourEndingKind.Mosh; break;
                }
            }
            v.sequenceId = SequenceIdFor(v.kind);
            return v;
        }

        static bool HasFullTour(TourRunState run, int cleared)
        {
            if (run.phase != RunPhase.Completed || cleared == 0) return false;
            var nodes = run.map?.nodes;
            // Legacy summaries may lack a map; the shipped tour has five shows.
            if (nodes == null || nodes.Count == 0) return cleared == 5;
            if (cleared != nodes.Count) return false;
            foreach (var node in nodes)
                if (node == null || run.FindStageResult(node.nodeId)?.stageId != node.stageId)
                    return false;
            return true;
        }

        // Base deck, 40 paired seeds per venue at 1 and 2 cards/sec: even random hands earn
        // these points per performance card from Singalong (central column, no negative scores).
        // The edge columns average roughly zero. This is an ending-only opportunity baseline;
        // remeasure if reaction floors, audience presets, preference rows or the base deck change.
        static float SingalongBaseline(string stageId) => stageId switch
        {
            "stage_01" => 36, "stage_02" => 38, "stage_03" => 45,
            "stage_04" => 46, "stage_05_boss" => 24, _ => 0
        };

        static CrowdPreference ChooseStyle(TourRunState run, TourEndingVerdict verdict)
        {
            var style = verdict.styleByPreference;
            float weightSum = 0;
            if (run.stageResults == null) return verdict.topPreference;
            foreach (var show in run.stageResults)
            {
                var report = show?.report;
                if (report == null || !show.cleared) continue;
                // A full stadium should not drown out the alley just by having more fans.
                // Keep negative reactions as evidence. Utilities are absent from CardsFor.
                float plays = 0;
                for (int p = 0; p < style.Length; p++)
                    plays += report.CardsFor((CrowdPreference)p);
                // A player deliberately building for Singalong should still be rewarded.
                // Neutral score-seeking hands reach ~39% Singalong; taper the correction
                // from 40% up to a clear majority (60%), instead of subtracting their focus.
                float singalongShare = report.CardsFor(CrowdPreference.Singalong) / Mathf.Max(1, plays);
                float baseline = SingalongBaseline(show.stageId) * plays *
                                 (1f - Mathf.InverseLerp(.40f, .60f, singalongShare));
                float singalong = report.ScoreFor(CrowdPreference.Singalong) - baseline;
                float magnitude = Mathf.Abs((float)report.ScoreFor(CrowdPreference.Chill)) +
                                  Mathf.Abs(singalong) + Mathf.Abs((float)report.ScoreFor(CrowdPreference.Mosh));
                if (magnitude == 0 && plays == 0) continue;
                int grade = show.rank switch { "S" => 4, "A" => 3, "B" => 2, "C" => 1, _ => 0 };
                float missions = report.MissionsTotal > 0
                    ? Mathf.Clamp01(report.MissionsWon / (float)report.MissionsTotal) : .5f;
                float activity = report.duration > 0 ? Mathf.Clamp01(plays / report.duration) : .5f;
                float weight = 1f + .05f * grade + .2f * missions + .1f * activity;
                float responseShare = magnitude == 0 ? 0 : plays == 0 ? 1 : .55f;
                for (int p = 0; p < style.Length; p++)
                {
                    var preference = (CrowdPreference)p;
                    // Small residuals after removing the floor should not become a landslide.
                    float net = preference == CrowdPreference.Singalong ? singalong : report.ScoreFor(preference);
                    float response = net / Mathf.Max(1, magnitude + 80f * plays);
                    float choices = report.CardsFor(preference) / Mathf.Max(1, plays);
                    style[p] += weight * Mathf.Lerp(choices, response, responseShare);
                }
                weightSum += weight;
            }

            if (weightSum == 0) return verdict.topPreference;
            for (int p = 0; p < style.Length; p++) style[p] /= weightSum;
            // Four picks on a full tour: a close result can shift by at most 12 points.
            for (int i = 0; run.ownedAugments != null && i < run.ownedAugments.Count; i++)
            {
                switch (run.ownedAugments[i]?.definitionId)
                {
                    case "preference_insight": case "breathing_room": case "high_risk_perfect_clear":
                    case "extra_hand": case "bandmate_cover":
                        style[(int)CrowdPreference.Chill] += .03f; break;
                    case "initial_audience": case "audience_promotion": case "stage_control":
                    case "draw_audience_boost": case "reroll_audience_boost":
                        style[(int)CrowdPreference.Singalong] += .03f; break;
                    case "fever_duration": case "performance_duration": case "high_risk_double_tempo":
                    case "high_risk_short_set": case "draw_plus": case "reroll_plus":
                        style[(int)CrowdPreference.Mosh] += .03f; break;
                }
            }
            int best = style.Length - 1;
            for (int p = best - 1; p >= 0; p--)
            {
                if (Mathf.Abs(style[p] - style[best]) > .00001f)
                {
                    if (style[p] > style[best]) best = p;
                }
                else if (verdict.scoreByPreference[p] > verdict.scoreByPreference[best] ||
                    (verdict.scoreByPreference[p] == verdict.scoreByPreference[best] &&
                     verdict.cardsByPreference[p] > verdict.cardsByPreference[best])) best = p;
            }
            return (CrowdPreference)best;
        }

        public static string SequenceIdFor(TourEndingKind kind)
        {
            switch (kind)
            {
                case TourEndingKind.AllS: return "ending_all_s";
                case TourEndingKind.Mosh: return "ending_mosh";
                case TourEndingKind.Singalong: return "ending_singalong";
                case TourEndingKind.Chill: return "ending_chill";
                default: return "ending_bad";
            }
        }

        static bool FindFailedNodeIndex(TourRunState run, out int index)
        {
            index = -1;
            if (run?.map?.nodes == null) return false;
            for (int i = 0; i < run.map.nodes.Count; i++)
            {
                if (run.map.nodes[i] != null && run.map.nodes[i].status == RunNodeStatus.Failed)
                {
                    index = i;
                    return true;
                }
            }
            return false;
        }
    }

    // 엔딩별 표시 자료는 TourEndingCatalog.cs (ScriptableObject 는 파일 이름과 클래스 이름이 같아야 한다)
}
