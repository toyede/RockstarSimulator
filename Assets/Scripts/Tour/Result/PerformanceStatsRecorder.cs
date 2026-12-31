using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 기록 수집. 공연(Playing) 동안 EventBus 로 통계를 모으고, 종료 시점에 <see cref="Freeze"/> 로 확정한다.
    /// 판정(성공/실패·랭크)은 여기서 하지 않는다 — 랭크는 확정 점수와 공통 랭크 기준으로 <see cref="ComputeRank"/> 가 계산한다.
    /// TourPerformanceBridge 가 Awake 에서 붙여 두므로 씬 배치는 필요 없다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PerformanceStatsRecorder : MonoBehaviour
    {
        [Header("현재 집계 (읽기 전용)")]
        [SerializeField] int maxCombo;
        [SerializeField] int feverCount;
        [SerializeField] int audiencePeak;
        [SerializeField] int specialSuccess;
        [SerializeField] int specialEnded;
        [SerializeField] int crisisCount;
        [SerializeField] int crisisThreatened;
        [SerializeField] int crisisRetained;
        [SerializeField] int stageEventsSucceeded;
        [SerializeField] int stageEventsTotal;
        bool _flagWaveWon;
        [SerializeField] BossOutcome bossOutcome;
        [SerializeField] int[] scoreByPreference = new int[PerformanceReport.PreferenceCount];
        [SerializeField] int[] cardsByPreference = new int[PerformanceReport.PreferenceCount];

        readonly Dictionary<string, int> _plays = new Dictionary<string, int>();
        readonly HashSet<AudienceId> _risk = new();
        readonly HashSet<AudienceId> _resolved = new();
        BandPlayStats _band = new BandPlayStats { tracked = true };
        float _available;
        int _feverScore, _upgrade, _multiplier, _perfect, _combined, _total, _most;
        string _favorite;
        bool _feverActive;

        public int MaxCombo => maxCombo;
        public int FeverCount => feverCount;

        void OnEnable()
        {
            EventBus.Subscribe<BandCardPlayed>(OnMusic);
            EventBus.Subscribe<AudienceStateChanged>(OnRisk);
            EventBus.Subscribe<AudienceDeparted>(OnDeparture);
            EventBus.Subscribe<TutorialPlaybackChanged>(OnLesson);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<ComboChanged>(OnComboChanged);
            EventBus.Subscribe<FeverStateChanged>(OnFeverChanged);
            EventBus.Subscribe<AudienceSummaryChanged>(OnAudienceSummary);
            EventBus.Subscribe<SpecialHitLanded>(OnSpecialHit);
            EventBus.Subscribe<SpecialAudienceEnded>(OnSpecialEnded);
            EventBus.Subscribe<AudienceCrisisResolved>(OnCrisisResolved);
            EventBus.Subscribe<StageEventResolved>(OnStageEventResolved);
            EventBus.Subscribe<AudienceCardReacted>(OnAudienceReacted);
            EventBus.Subscribe<CardResolved>(OnCardResolved);
            EventBus.Subscribe<CardScoreApplied>(OnScore);
            EventBus.Subscribe<PerfectClearScoreApplied>(OnPerfect);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<BandCardPlayed>(OnMusic);
            EventBus.Unsubscribe<AudienceStateChanged>(OnRisk);
            EventBus.Unsubscribe<AudienceDeparted>(OnDeparture);
            EventBus.Unsubscribe<TutorialPlaybackChanged>(OnLesson);
            EventBus.Unsubscribe<AudienceCardReacted>(OnAudienceReacted);
            EventBus.Unsubscribe<CardResolved>(OnCardResolved);
            EventBus.Unsubscribe<CardScoreApplied>(OnScore);
            EventBus.Unsubscribe<PerfectClearScoreApplied>(OnPerfect);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<ComboChanged>(OnComboChanged);
            EventBus.Unsubscribe<FeverStateChanged>(OnFeverChanged);
            EventBus.Unsubscribe<AudienceSummaryChanged>(OnAudienceSummary);
            EventBus.Unsubscribe<SpecialHitLanded>(OnSpecialHit);
            EventBus.Unsubscribe<SpecialAudienceEnded>(OnSpecialEnded);
            EventBus.Unsubscribe<AudienceCrisisResolved>(OnCrisisResolved);
            EventBus.Unsubscribe<StageEventResolved>(OnStageEventResolved);
        }

        /// <summary>공연 시작(Ready) 마다 초기화. 종료·초기화 전에 Freeze 를 먼저 부른다.</summary>
        public void ResetStats()
        {
            _plays.Clear();
            ResetBand();
            _feverScore = _upgrade = _multiplier = _perfect = _combined = _total = _most = 0;
            _favorite = null;
            maxCombo = 0;
            feverCount = 0;
            audiencePeak = 0;
            specialSuccess = 0;
            specialEnded = 0;
            crisisCount = 0;
            crisisThreatened = 0;
            crisisRetained = 0;
            stageEventsSucceeded = 0;
            stageEventsTotal = 0;
            _flagWaveWon = false;
            bossOutcome = BossOutcome.None;
            _feverActive = false;
            scoreByPreference = new int[PerformanceReport.PreferenceCount];
            cardsByPreference = new int[PerformanceReport.PreferenceCount];
        }

        // 성향별 집계: 관객 한 명의 반응값을 그 관객의 성향에, 공연 카드 사용은 카드가 겨냥한 성향에
        void OnAudienceReacted(AudienceCardReacted e)
        {
            if (!TutorialFlow.IsRunning && _risk.Contains(e.Current.Id) &&
                e.EngagementDelta > 0 && e.Current.Engagement >= MaxEngagement * BandReputationRules.Current.rescueThresholds.y)
                ResolveRisk(e.Current.Id, true);
            int index = (int)e.Current.Preference;
            if (index < 0 || index >= scoreByPreference.Length) return;
            scoreByPreference[index] += e.ReactionValue;
        }

        void OnCardResolved(CardResolved e)
        {
            _total++;
            string id = string.IsNullOrEmpty(e.CardId) ? e.DisplayName : e.CardId;
            if (!string.IsNullOrEmpty(id))
            {
                _plays.TryGetValue(id, out int count);
                _plays[id] = ++count;
                if (count > _most)
                {
                    _most = count;
                    _favorite = e.DisplayName;
                }
            }
            if (e.Role == CardRole.Utility) return;
            int index = (int)e.TargetPreference;
            if (index < 0 || index >= cardsByPreference.Length) return;
            cardsByPreference[index]++;
        }

        // Separate successive deltas. Fever is an overlapping breakdown, not a second bonus.
        void OnScore(CardScoreApplied e)
        {
            if (e.Card.PlayedDuringFever) _feverScore += e.Delta;
            _upgrade += e.Card.UpgradeScoreDelta;
            _multiplier += e.Delta - e.Card.GainedScore;
            if (e.Card.UpgradeScoreDelta != 0 && e.Delta != e.Card.GainedScore) _combined++;
        }

        void OnPerfect(PerfectClearScoreApplied e) => _perfect += e.FinalScore - e.PreviousScore;

        // ---------------- 수집 ----------------

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready) ResetStats();
        }

        void OnComboChanged(ComboChanged e)
        {
            maxCombo = Mathf.Max(maxCombo, e.CurrentCombo);
            if (!TutorialFlow.IsRunning) _band.peakCombo = Mathf.Max(_band.peakCombo, e.CurrentCombo);
        }

        void OnFeverChanged(FeverStateChanged e)
        {
            // 연장으로 true 가 반복 발행될 수 있으므로 false → true 전환만 센다
            if (e.IsActive && !_feverActive)
            {
                feverCount++;
                if (!TutorialFlow.IsRunning) _band.fevers++;
            }
            _feverActive = e.IsActive;
        }

        void OnAudienceSummary(AudienceSummaryChanged e) => audiencePeak = Mathf.Max(audiencePeak, e.Summary.Count);

        void OnSpecialHit(SpecialHitLanded e) => specialSuccess++;

        void OnSpecialEnded(SpecialAudienceEnded e)
        {
            // 디버그 교체·공연 종료로 끊긴 요청은 "종료된 요청" 으로 세지 않는다
            if (e.Reason == SpecialAudienceEndReason.SpecialHit || e.Reason == SpecialAudienceEndReason.Expired)
                specialEnded++;
            if (!TutorialFlow.IsRunning)
            {
                if (e.Reason == SpecialAudienceEndReason.SpecialHit) { _band.hits++; _band.requests++; }
                else if (e.Reason == SpecialAudienceEndReason.Expired &&
                         _available >= BandReputationRules.Current.requestOpportunitySeconds)
                    _band.requests++;
            }
            _available = 0;
        }

        void ResetBand()
        {
            _band = new BandPlayStats { tracked = true };
            _available = 0;
            _risk.Clear();
            _resolved.Clear();
        }

        void OnLesson(TutorialPlaybackChanged e) => ResetBand();

        void Update()
        {
            if (!GameManager.HasInstance || !GameManager.Instance.IsPlaying || TutorialFlow.IsRunning || CardInput.Locked) return;
            float dt = Time.deltaTime;
            _band.playSeconds += dt;
            if (_feverActive) _band.feverSeconds += dt;
            if (!SpecialAudience.HasActiveRequest || !CardSystem.HasInstance) return;
            var cards = CardSystem.Instance;
            var target = SpecialAudienceManager.Instance.CurrentRequestType;
            for (int i = 0; i < cards.HandCount; i++)
            {
                var card = cards.GetCard(i);
                if (card == null || card.Role != CardRole.Special || card.TargetStage != target ||
                    CardUseRestriction.IsBlocked(card)) continue;
                _available += dt;
                break;
            }
        }

        void OnMusic(BandCardPlayed e)
        {
            if (e.fever) { _band.feverCards++; return; }
            if (e.best > 0)
            {
                _band.choices++;
                if (e.chosen >= e.best * BandReputationRules.Current.bestFraction) _band.bestChoices++;
            }
            if (e.audience < 3) return;
            _band.responses++;
            _band.positiveShare += e.positive / (float)e.audience;
        }

        static float MaxEngagement => AudienceRosterSystem.HasInstance
            ? AudienceRosterSystem.Instance.EngagementConfig?.MaxEngagement ?? 100f : 100f;

        void OnRisk(AudienceStateChanged e)
        {
            if (!TutorialFlow.IsRunning && !_resolved.Contains(e.Current.Id) &&
                e.Current.Engagement <= MaxEngagement * BandReputationRules.Current.rescueThresholds.x)
                _risk.Add(e.Current.Id);
        }

        void OnDeparture(AudienceDeparted e)
        {
            if (e.Reason == AudienceDepartureReason.EngagementDepleted)
                ResolveRisk(e.Audience.Id, false);
            else _risk.Remove(e.Audience.Id);
        }

        void ResolveRisk(AudienceId id, bool saved)
        {
            if (!_risk.Remove(id) || !_resolved.Add(id)) return;
            _band.atRisk++;
            if (saved) _band.rescued++;
        }

        void OnCrisisResolved(AudienceCrisisResolved e)
        {
            crisisCount++;
            crisisThreatened += e.ThreatenedCount;
            crisisRetained += e.RetainedCount;
        }

        void OnStageEventResolved(StageEventResolved e)
        {
            stageEventsTotal++;
            if (e.Success) stageEventsSucceeded++;
            if (e.Success && e.EventId == "festival_flag_wave") _flagWaveWon = true;
        }


        // ---------------- 확정 ----------------

        /// <summary>종료 시점 값(남은 관객·보스 통계·목표 점수)을 더해 기록을 확정한다.</summary>
        public PerformanceReport Freeze(StageDefinition stage)
        {
            var report = new PerformanceReport
            {
                band = _band,
                targetScore = PerformanceTimer.TargetScore,
                duration = PerformanceTimer.Duration,
                isBoss = stage != null && stage.IsBoss,
                feverCardScore = _feverScore,
                cardUpgradeDelta = _upgrade,
                multiplierDelta = _multiplier,
                perfectClearDelta = _perfect,
                combinedPlays = _combined,
                totalPlays = _total,
                topCardName = _favorite,
                topCardUses = _most,
                maxCombo = maxCombo,
                feverCount = feverCount,
                audiencePeak = audiencePeak,
                specialSuccess = specialSuccess,
                specialEnded = specialEnded,
                crisisCount = crisisCount,
                crisisThreatened = crisisThreatened,
                crisisRetained = crisisRetained,
                stageEventsSucceeded = stageEventsSucceeded,
                stageEventsTotal = stageEventsTotal,
                flagWaveWon = _flagWaveWon,
                scoreByPreference = (int[])scoreByPreference.Clone(),
                cardsByPreference = (int[])cardsByPreference.Clone(),
            };

            if (AudienceRosterSystem.HasInstance)
            {
                AudienceRosterSystem roster = AudienceRosterSystem.Instance;
                report.audienceRemaining = roster.Count;
                report.audienceCapacity = roster.Capacity;
                report.audiencePeak = Mathf.Max(report.audiencePeak, roster.Count);
            }

            BuskingWalkInRule busking = FindFirstObjectByType<BuskingWalkInRule>();
            if (busking != null && busking.IsActive) report.walkIns = busking.WalkInCount;

            BossBattleRule boss = FindFirstObjectByType<BossBattleRule>();
            if (boss != null && boss.IsActive)
            {
                report.isBoss = true;
                report.bossPatternsSucceeded = boss.PatternsSucceeded;
                report.bossPatternsResolved = boss.PatternsResolved;
                report.bossFansRecruited = boss.FansRecruited;
                report.bossFansLost = boss.FansLost;
                report.bossDrainTotal = boss.DrainTotal;
                // 승패는 시간 종료 시 점수 ≥ 목표 (타이머 판정) — 보스 시스템이 따로 정하지 않는다
                report.bossOutcome = PerformanceTimer.Failed ? BossOutcome.Lost : BossOutcome.Won;
            }

            return report;
        }

        // ---------------- 랭크 ----------------

        static ScoreRankUI.RankTier[] s_tiers;

        /// <summary>확정 점수와 공통 랭크 기준(ScoreRankUI 와 동일)으로 랭크 라벨을 계산한다.</summary>
        public static string ComputeRank(int score, int targetScore)
        {
            if (s_tiers == null)
            {
                s_tiers = new[]
                {
                    new ScoreRankUI.RankTier { label = "F", minRatio = 0f },
                    new ScoreRankUI.RankTier { label = "D", minRatio = 1f },
                    new ScoreRankUI.RankTier { label = "C", minRatio = 1.6f },
                    new ScoreRankUI.RankTier { label = "B", minRatio = 2.4f },
                    new ScoreRankUI.RankTier { label = "A", minRatio = 3.6f },
                    new ScoreRankUI.RankTier { label = "S", minRatio = 5f },
                };
                ScoreRankUI.ApplyCurrentBalance(s_tiers);
            }

            float ratio = targetScore > 0 ? (float)score / targetScore : 0f;
            int index = ScoreRankUI.GetRankIndex(ratio, s_tiers);
            return index >= 0 && index < s_tiers.Length ? s_tiers[index].label : "F";
        }
    }
}
