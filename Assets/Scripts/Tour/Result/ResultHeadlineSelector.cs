using System.Collections.Generic;
using UnityEngine;

namespace ContextStage
{
    /// <summary>다음 진행 버튼이 가리키는 곳.</summary>
    public enum ResultNextAction
    {
        /// <summary>일반 스테이지 성공 → 증강 선택</summary>
        Augment,
        /// <summary>최종 스테이지 성공 → 투어 결말</summary>
        Ending,
        /// <summary>실패 → 투어 결과 정리</summary>
        Failed,
    }

    /// <summary>결과창이 표시할 내용 전부. 기사 선택(ResultHeadlineSelector)이 만들고 결과 화면(ResultNewspaperView)은 표시만 한다.</summary>
    public sealed class ResultPresentation
    {
        public PerformanceReport report;
        public ResultNewspaperCatalog.Skin skin;
        public string mastheadInfo;     // 공연장 · 스테이지 번호
        public string headline;
        public string subtitle;
        public Sprite photoBackground;
        public int venue;
        public IReadOnlyList<Sprite> bandFrames;
        public float bandFrameInterval = 0.4f;
        public float bandSpriteScale = 3f;
        public string caption;

        public bool success;
        public bool isBoss;
        public string stampText;
        public Color stampColor;
        public bool showRank;
        public string rankLabel;
        public Sprite rankIcon;
        public int score;
        public int targetScore;
        public int achievedPercent;

        public string statCombo;
        public string statFever;
        public string statAudience;

        public string articleBody;
        public string outcomeLine;      // 보스전만

        public ResultNextAction nextAction;
        public string buttonLabel;
    }

    /// <summary>
    /// 기사 선택. 확정 기록(StageResult + PerformanceReport)으로 헤드라인·부제·사진·대표 기록·버튼 문구를 고른다.
    ///
    ///   1. 일반 공연인지 보스전인지 → 2. 실제 성공·실패(result.cleared, 보스는 룰이 확정한 값) →
    ///   3. 성공이면 등급별 문구 → 4. 특징적인 기록 하나만 부제로.
    /// 보스전은 등급을 표시하지만, 승패는 점수로 재계산하지 않고 게임에서 확정한 판정을 따른다.
    /// </summary>
    public static class ResultHeadlineSelector
    {
        public static ResultPresentation Compose(
            StageResult result,
            StageDefinition stage,
            int stageNumber,
            ResultNextAction nextAction,
            ResultNewspaperCatalog catalog)
        {
            PerformanceReport report = result.report ?? new PerformanceReport { maxCombo = result.maxCombo };
            bool isBoss = report.isBoss || (stage != null && stage.IsBoss) || result.stageId == "stage_05_boss";
            bool success = result.cleared;
            string rank = string.IsNullOrEmpty(result.rank) ? "F" : result.rank;
            int target = report.targetScore > 0 ? report.targetScore : (stage != null ? stage.TargetScore : 0);
            int percent = target > 0 ? Mathf.RoundToInt(100f * result.score / target) : 0;

            var p = new ResultPresentation
            {
                report = result.report,
                venue = isBoss ? 5 : result.stageId switch
                {
                    "stage_01" => 1, "stage_02" => 2, "stage_03" => 3, "stage_04" => 4,
                    _ => Mathf.Clamp(stageNumber, 1, 5)
                },
                skin = catalog != null ? catalog.ResolveSkin(result.stageId) : null,
                mastheadInfo = stage != null ? $"{stage.DisplayName}\nSTAGE {stageNumber}" : $"STAGE {stageNumber}",
                success = success,
                isBoss = isBoss,
                score = result.score,
                targetScore = target,
                achievedPercent = percent,
                showRank = true, // 보스전도 점수/목표 랭크를 그대로 쓴다 (관객 쟁탈전 v2)
                rankLabel = rank,
                rankIcon = catalog != null ? catalog.RankIconFor(rank) : null,
                nextAction = nextAction,
                bandSpriteScale = catalog != null ? catalog.BandSpriteScale : 3f,
                bandFrameInterval = catalog != null ? catalog.BandFrameInterval : 0.4f,
            };

            if (StageVisualCatalog.TryResolve(result.stageId, out StageVisualEntry visual) && visual != null)
                p.photoBackground = visual.backgroundBase;

            bool english = GameLanguage.English;
            if (!english && catalog == null)
            {
                p.headline = success ? "공연 성공" : "공연 실패";
                p.subtitle = "";
                p.caption = "";
                p.stampText = success ? "SUCCESS" : "FAILED";
                p.stampColor = Color.black;
                p.buttonLabel = "CONTINUE";
                p.statCombo = $"최고 콤보  {report.maxCombo}";
                p.statFever = $"피버  {report.feverCount}회";
                p.statAudience = $"남은 관객  {report.audienceRemaining} / {report.audienceCapacity}";
                return p;
            }

            Color accent = p.skin != null ? p.skin.accent : new Color32(0xB3, 0x38, 0x31, 0xFF);

            p.stampColor = success ? accent : catalog != null ? catalog.StampFailColor : Color.black;
            p.bandFrames = catalog == null ? null : success ? catalog.BandClearFrames : catalog.BandFailFrames;
            WriteEdition(p, isBoss ? "stage_05_boss" : result.stageId, report, catalog, english);
            if (english)
            {
                FillEnglish(p, report);
                return p;
            }
            p.stampText = isBoss ? (success ? catalog.StampBossWin : catalog.StampBossLose)
                                 : (success ? catalog.StampSuccess : catalog.StampFail);
            if (isBoss) p.outcomeLine = OutcomeLine(report.bossOutcome, success, catalog);

            // ---------------- 요약 기록 (라벨 / 값 두 줄) ----------------
            p.statCombo = Stat("최고 콤보", report.maxCombo.ToString());
            p.statFever = Stat("피버", $"{report.feverCount}회");
            p.statAudience = report.audienceCapacity > 0
                ? Stat("남은 관객 / 정원", $"{report.audienceRemaining} / {report.audienceCapacity}")
                : Stat("남은 관객", report.audienceRemaining.ToString());

            // ---------------- 하단 기사: 해당 공연의 대표 기록만 한 줄 ----------------
            if (isBoss && report.HasBoss)
            {
                p.articleBody = string.Format(catalog.ArticleBossBody,
                    report.bossPatternsSucceeded, report.bossPatternsResolved, report.bossFansRecruited, report.bossFansLost);
                if (report.bossDrainTotal > 0) p.articleBody += $" · 점수 -{report.bossDrainTotal:N0}";
            }
            else if (report.HasCrisis)
            {
                p.articleBody = string.Format(catalog.ArticleCrisisBody, report.crisisRetained, report.crisisThreatened);
            }
            else if (report.HasStageEvents)
            {
                p.articleBody = $"돌발 미션 {report.stageEventsSucceeded}/{report.stageEventsTotal}회 성공";
            }
            else if (report.HasSpecialAudience)
            {
                p.articleBody = string.Format(catalog.ArticleSpecialBody, report.specialSuccess, report.specialEnded);
            }
            else if (report.walkIns > 0)
            {
                p.articleBody = string.Format(catalog.ArticleBuskingBody, report.walkIns);
            }
            else
            {
                p.articleBody = string.Format(catalog.ArticleDefaultBody, report.audiencePeak);
            }

            // ---------------- 버튼 ----------------
            switch (nextAction)
            {
                case ResultNextAction.Ending: p.buttonLabel = catalog.ButtonEnding; break;
                case ResultNextAction.Failed: p.buttonLabel = catalog.ButtonFailed; break;
                default: p.buttonLabel = catalog.ButtonAugment; break;
            }

            return p;
        }

        static void WriteEdition(ResultPresentation page, string id, PerformanceReport r, ResultNewspaperCatalog catalog, bool english)
        {
            var edition = catalog != null ? catalog.Edition(id) : null;
            var headlines = english ? edition?.english : edition;
            var captions = english ? edition?.captionsEnglish : edition?.captions;
            var leads = english ? edition?.leadsEnglish : edition?.leads;
            string rank = page.rankLabel;
            bool won = page.success;
            page.headline = headlines?.For(rank, won);
            page.caption = captions?.For(rank, won);
            if (string.IsNullOrWhiteSpace(page.headline))
                page.headline = english ? (won ? "Raccoon Roll wins the crowd" : "The show falls short")
                    : page.isBoss ? (won ? catalog.HeadlineBossWin : catalog.HeadlineBossLose)
                    : catalog.HeadlineForStage(id, rank, won);
            if (string.IsNullOrWhiteSpace(page.caption))
                page.caption = english ? (won ? "Raccoon Roll takes a bow." : "The amps go quiet.")
                    : page.isBoss ? (won ? catalog.CaptionBossWin : catalog.CaptionBossLose)
                    : !won ? catalog.CaptionFail : rank is "S" or "A" ? catalog.CaptionHigh : catalog.CaptionNormal;

            if (leads != null)
            {
                int feature = page.venue switch
                {
                    1 => r.walkIns,
                    2 => r.specialSuccess >= catalog.SpecialSubtitleMin ? r.specialSuccess : 0,
                    3 => r.flagWaveWon ? 1 : 0,
                    4 => r.stageEventsSucceeded,
                    5 => r.bossFansRecruited,
                    _ => 0
                };
                // Rotate only among records this show earned. Reloads and language changes keep the same lead.
                var facts = new List<(string text, int value)>(4);
                void Add(string text, int value)
                {
                    if (value > 0 && !string.IsNullOrWhiteSpace(text)) facts.Add((text, value));
                }
                Add(leads.feature, feature);
                if (r.maxCombo >= catalog.ComboSubtitleMin) Add(leads.combo, r.maxCombo);
                if (r.feverCount >= catalog.FeverSubtitleMin) Add(leads.fever, r.feverCount);
                if (r.audienceRemaining == r.audienceCapacity) Add(leads.fullHouse, r.audienceRemaining);
                if (facts.Count > 0)
                {
                    var lead = facts[(Mathf.Max(0, page.score) / 10 + r.totalPlays + r.maxCombo) % facts.Count];
                    page.subtitle = string.Format(lead.text, lead.value);
                    return;
                }
                if (page.targetScore > 0 && !string.IsNullOrWhiteSpace(leads.percent))
                {
                    page.subtitle = string.Format(leads.percent, page.achievedPercent);
                    return;
                }
            }
            page.subtitle = english ? $"Score: {page.score:N0}" : PickRecordSubtitle(r, page.achievedPercent, catalog);
        }

        static void FillEnglish(ResultPresentation p, PerformanceReport r)
        {
            p.stampText = p.isBoss ? (p.success ? "RIVAL BEATEN" : "RIVAL WINS") : (p.success ? "SHOW CLEARED" : "SHOW FAILED");
            if (p.isBoss) p.outcomeLine = p.success ? "Encore: Raccoon Roll" : "Encore: LUX//FAUNA";
            p.statCombo = Stat("Best combo", r.maxCombo.ToString());
            p.statFever = Stat("Fever", r.feverCount.ToString());
            p.statAudience = r.audienceCapacity > 0
                ? Stat("Fans / Capacity", $"{r.audienceRemaining} / {r.audienceCapacity}")
                : Stat("Fans remaining", r.audienceRemaining.ToString());
            p.articleBody = p.isBoss && r.HasBoss ? $"Rival plays: {r.bossPatternsSucceeded}/{r.bossPatternsResolved} · Fans +{r.bossFansRecruited}/-{r.bossFansLost}"
                : r.HasCrisis ? $"Fans retained: {r.crisisRetained}/{r.crisisThreatened}"
                : r.HasStageEvents ? $"Missions cleared: {r.stageEventsSucceeded}/{r.stageEventsTotal}"
                : r.HasSpecialAudience ? $"Requests answered: {r.specialSuccess}/{r.specialEnded}"
                : r.walkIns > 0 ? $"New fans joined: {r.walkIns}"
                : $"Peak crowd: {r.audiencePeak}";
            if (p.isBoss && r.HasBoss && r.bossDrainTotal > 0) p.articleBody += $" · Drain: -{r.bossDrainTotal:N0}";
            p.buttonLabel = p.nextAction switch
            {
                ResultNextAction.Ending => "See Ending  >",
                ResultNextAction.Failed => "View Tour Record  >",
                _ => "Choose Augment  >",
            };
        }

        /// <summary>통계 칸 한 줄: 작은 라벨 위, 큰 값 아래. 폰트를 줄이지 않고 두 줄로 칸에 맞춘다.</summary>
        static string Stat(string label, string value) => $"<size=22>{label}</size>\n<size=30>{value}</size>";

        /// <summary>대표 기록 하나만 고른다. 우선순위: 콤보 → 피버 → 특별 관객 → 위기 방어 → (기본) 달성률.</summary>
        static string PickRecordSubtitle(PerformanceReport r, int percent, ResultNewspaperCatalog c, bool allowDefault = true)
        {
            if (r.maxCombo >= c.ComboSubtitleMin) return string.Format(c.ComboSubtitle, r.maxCombo);
            if (r.feverCount >= c.FeverSubtitleMin) return string.Format(c.FeverSubtitle, r.feverCount);
            if (r.specialSuccess >= c.SpecialSubtitleMin) return string.Format(c.SpecialSubtitle, r.specialSuccess);
            if (r.crisisRetained >= c.CrisisSubtitleMin) return string.Format(c.CrisisSubtitle, r.crisisRetained);
            return allowDefault ? string.Format(c.DefaultSubtitle, percent) : null;
        }

        static string OutcomeLine(BossOutcome outcome, bool success, ResultNewspaperCatalog c)
        {
            switch (outcome)
            {
                case BossOutcome.Defeated: return c.OutcomeDefeated;
                case BossOutcome.StreakWin: return c.OutcomeStreak;
                case BossOutcome.TimeOut: return c.OutcomeTimeOut;
                case BossOutcome.Won: return c.OutcomeWon;
                case BossOutcome.Lost: return c.OutcomeLost;
                default: return success ? c.OutcomeWon : c.OutcomeLost;
            }
        }
    }
}
