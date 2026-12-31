using System;
using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 보스 패턴 하나. 룰이 창(window) 동안 Tick 하고, Achieved 가 되면 즉시 성공, 창이 끝나면 실패로 처리한다.
    /// 점수·관객·UI 는 직접 건드리지 않는다 — 판정만 하고 결과는 룰이 적용한다.
    /// </summary>
    public abstract class BossPattern
    {
        protected BossBattleConfig Config { get; private set; }
        protected StageRuleContext Context { get; private set; }
        protected System.Random Random { get; private set; }

        public bool Enhanced { get; private set; }
        public bool Achieved { get; protected set; }

        /// <summary>창이 끝나기 전에 실패가 확정됐는가 (예: BEATMATCH 에서 콤보를 잃음).</summary>
        public bool Broken { get; protected set; }

        public abstract string Id { get; }
        public abstract string Title { get; }
        public abstract string Instruction { get; }
        public virtual MissionGoal Goal => default;
        public abstract string ProgressText { get; }
        public virtual float Window => Config.PatternWindow;

        /// <summary>성공 시 합류할 팬 성향. null 이면 룰이 가장 적은 성향을 고른다.</summary>
        public virtual CrowdPreference? RecruitPreference => null;

        public void Setup(BossBattleConfig config, StageRuleContext context, System.Random random, bool enhanced)
        {
            Config = config;
            Context = context;
            Random = random;
            Enhanced = enhanced;
            Achieved = false;
            Broken = false;
        }

        /// <summary>지금 시작할 수 있는가 (손패·시스템 상태). false 면 룰이 다른 패턴을 고른다.</summary>
        public virtual bool CanStart() => true;

        public virtual void Begin() { }
        public virtual void Tick(float deltaTime) { }
        public virtual void End(bool success) { }

        /// <summary>룰 해제로 결과 없이 끝날 때. 기본은 기존처럼 End(false) — 판정·보상 경로와 무관하다.</summary>
        public virtual void Cancel() => End(false);

        public virtual void OnCardResolved(CardResolved e) { }
        public virtual void OnComboChanged(ComboChanged e) { }
        public virtual void OnFeverChanged(FeverStateChanged e) { }
        public virtual void OnSpecialHit(SpecialHitLanded e) { }

        protected static bool IsPerformanceCard(CardRole role) =>
            role == CardRole.Normal || role == CardRole.Special;

        protected static string PreferenceLabel(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return "CHILL";
                case CrowdPreference.Singalong: return "SINGALONG";
                case CrowdPreference.Mosh: return "MOSH";
                default: return preference.ToString().ToUpperInvariant();
            }
        }
    }

    /// <summary>B2B — 라이벌이 트랙을 걸면 지목한 카드로 받아친다. 덱에 있는 Normal·Special 카드만 지목한다.</summary>
    public sealed class B2BPattern : BossPattern
    {
        readonly List<CardDefinition> _targets = new List<CardDefinition>(2);
        readonly HashSet<string> _played = new HashSet<string>(StringComparer.Ordinal);
        int _assistInstanceId; // 미션 도움 상태용. 0 = 진행 중인 B2B 없음

        public override string Id => "b2b";
        public override string Title => "B2B";
        public override string Instruction
        {
            get
            {
                if (_targets.Count == 0) return GameLanguage.Pick("라이벌의 트랙에 답하라!", "Answer the rival track!");
                var names = new List<string>(_targets.Count);
                for (int i = 0; i < _targets.Count; i++) names.Add(CardRuntimePresentation.Resolve(_targets[i]).DisplayName);
                return GameLanguage.Pick($"라이벌의 트랙에 답하라 — [{string.Join("] · [", names)}] 사용!", $"Answer with [{string.Join("] · [", names)}]!");
            }
        }
        public override string ProgressText => $"{_played.Count} / {_targets.Count}";

        public override bool CanStart()
        {
            return CardSystem.HasInstance && CollectCandidates().Count > 0;
        }

        public override void Begin()
        {
            _targets.Clear();
            _played.Clear();

            int count = Enhanced ? Config.B2BCardsEnhanced : Config.B2BCards;
            List<CardDefinition> candidates = CollectCandidates();

            // 손패에 있는 카드를 먼저 지목한다 (준비된 플레이어를 억지로 막지 않는다). 부족하면 덱에서 뽑는다.
            List<CardDefinition> hand = FilterPerformance(CardSystem.Instance.Hand);
            while (_targets.Count < count && hand.Count > 0)
            {
                CardDefinition pick = hand[Random.Next(hand.Count)];
                hand.RemoveAll(card => card.Id == pick.Id);
                candidates.RemoveAll(card => card.Id == pick.Id);
                _targets.Add(pick);
            }
            while (_targets.Count < count && candidates.Count > 0)
            {
                CardDefinition pick = candidates[Random.Next(candidates.Count)];
                candidates.RemoveAll(card => card.Id == pick.Id);
                _targets.Add(pick);
            }

            _assistInstanceId = MissionAssist.NextInstanceId();
            PublishAssist(MissionAssistStatus.Active);
        }

        public override void OnCardResolved(CardResolved e)
        {
            bool added = false;
            for (int i = 0; i < _targets.Count; i++)
            {
                if (!string.Equals(_targets[i].Id, e.CardId, StringComparison.Ordinal)) continue;
                added = _played.Add(e.CardId);
                break;
            }
            if (_targets.Count > 0 && _played.Count >= _targets.Count) Achieved = true;
            if (added) PublishAssist(MissionAssistStatus.Active);
        }

        public override void End(bool success) =>
            PublishAssist(success ? MissionAssistStatus.Succeeded : MissionAssistStatus.Failed);

        public override void Cancel()
        {
            PublishAssist(MissionAssistStatus.Cancelled);
            base.Cancel();
        }

        /// <summary>
        /// 지목 카드 전체와 완료 여부를 미션 도움 계약으로 올린다. 순서 없음: 미완료 = Current(화살표 후보), 완료 = Completed.
        /// 인정 조건은 OnCardResolved 와 같다: CardId 정확 일치 (역할 검사 없음, 지목 자체가 Normal·Special 만).
        /// </summary>
        void PublishAssist(MissionAssistStatus status)
        {
            if (_assistInstanceId == 0) return;
            MissionAssistTarget[] targets = null;
            if (status == MissionAssistStatus.Active)
            {
                targets = new MissionAssistTarget[_targets.Count];
                for (int i = 0; i < _targets.Count; i++)
                {
                    string id = _targets[i].Id;
                    MissionAssistTargetState state = _played.Contains(id)
                        ? MissionAssistTargetState.Completed
                        : MissionAssistTargetState.Current;
                    targets[i] = new MissionAssistTarget(MissionAssistMatch.CardId, _targets[i].TargetPreference, id, false, state);
                }
            }
            MissionAssist.Publish(new MissionAssistSnapshot(Id, _assistInstanceId, status, _played.Count, _targets.Count, targets));
            if (status != MissionAssistStatus.Active) _assistInstanceId = 0;
        }

        /// <summary>덱(카드 풀)의 Normal·Special. 유틸리티(드로우·리롤)는 제외.</summary>
        static List<CardDefinition> CollectCandidates()
        {
            var result = new List<CardDefinition>();
            if (!CardSystem.HasInstance || CardSystem.Instance.Config == null) return result;

            IReadOnlyList<CardPoolEntry> pool = CardSystem.Instance.Config.CardPool;
            for (int i = 0; i < pool.Count; i++)
            {
                CardPoolEntry entry = pool[i];
                if (entry == null || !entry.IsUsable) continue;
                CardDefinition card = entry.Prefab;
                if (!IsPerformanceCard(card.Role)) continue;
                if (result.Exists(existing => existing.Id == card.Id)) continue;
                result.Add(card);
            }
            return result;
        }

        static List<CardDefinition> FilterPerformance(IReadOnlyList<CardDefinition> cards)
        {
            var result = new List<CardDefinition>();
            for (int i = 0; i < cards.Count; i++)
            {
                CardDefinition card = cards[i];
                if (card == null || !IsPerformanceCard(card.Role)) continue;
                if (result.Exists(existing => existing.Id == card.Id)) continue;
                result.Add(card);
            }
            return result;
        }
    }

    /// <summary>GUEST LIST — 상대 팬이 특별 관객으로 기웃거린다. 요청 Special 카드를 드롭하면 합류.</summary>
    public sealed class GuestListPattern : BossPattern
    {
        HeatStage _request;
        bool _spawned;

        public override string Id => "guest_list";
        public override string Title => "GUEST LIST";
        public override string Instruction =>
            GameLanguage.Pick($"상대 팬이 {RequestLabel(_request)} 을(를) 요청한다 — Special 카드를 직접 드롭!", $"Play a {RequestLabel(_request)} Special on the rival fan!");
        public override string ProgressText => Achieved ? GameLanguage.Pick("합류!", "Joined!") : (_spawned ? GameLanguage.Pick("요청 대기 중", "Awaiting request") : GameLanguage.Pick("등장 중", "Arriving"));
        public override float Window
        {
            get
            {
                float request = SpecialAudienceManager.HasInstance
                    ? SpecialAudienceManager.Instance.RequestDuration
                    : Config.PatternWindow;
                if (Enhanced) request = Mathf.Min(request, Config.GuestListEnhancedWindow);
                return Mathf.Max(1f, request) + 1f;
            }
        }
        public override CrowdPreference? RecruitPreference => ToPreference(_request);
        public override MissionGoal Goal => new(0, 1, preference: RecruitPreference);

        public override bool CanStart()
        {
            if (!SpecialAudienceManager.HasInstance || SpecialAudienceManager.Instance.HasActiveRequest) return false;
            return TryPickRequestFromHand(out _);
        }

        public override void Begin()
        {
            _spawned = false;
            if (!TryPickRequestFromHand(out _request)) return;
            SpecialAudienceManager.Instance.ForceSpawn(_request);
            _spawned = true;
        }

        public override void OnSpecialHit(SpecialHitLanded e)
        {
            if (_spawned && e.RequestType == _request) Achieved = true;
        }

        /// <summary>손패의 Special 카드 중 하나의 요구 타입을 고른다. 없으면 시작하지 않는다.</summary>
        bool TryPickRequestFromHand(out HeatStage request)
        {
            request = HeatStage.Chill;
            if (!CardSystem.HasInstance) return false;

            var options = new List<HeatStage>(3);
            IReadOnlyList<CardDefinition> hand = CardSystem.Instance.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                CardDefinition card = hand[i];
                if (card == null || card.Role != CardRole.Special) continue;
                if (!options.Contains(card.TargetStage)) options.Add(card.TargetStage);
            }

            if (options.Count == 0) return false;
            request = options[Random.Next(options.Count)];
            return true;
        }

        static CrowdPreference ToPreference(HeatStage stage)
        {
            switch (stage)
            {
                case HeatStage.Singalong: return CrowdPreference.Singalong;
                case HeatStage.Mosh: return CrowdPreference.Mosh;
                default: return CrowdPreference.Chill;
            }
        }

        static string RequestLabel(HeatStage stage) => stage.ToString().ToUpperInvariant();
    }

    /// <summary>BEATMATCH — 창 동안 콤보를 잃지 않고 공연 카드를 N장 이상 낸다.</summary>
    public sealed class BeatmatchPattern : BossPattern
    {
        int _played;
        int Required => Enhanced ? Config.BeatmatchCardsEnhanced : Config.BeatmatchCards;

        public override string Id => "beatmatch";
        public override MissionGoal Goal => new(_played, Required, Broken);
        public override string Title => "BEATMATCH";
        public override string Instruction => GameLanguage.Pick($"박자를 놓치지 마 — 콤보를 지키며 카드 {Required}장!", $"Keep your combo for {Required} cards!");
        public override string ProgressText => Broken ? GameLanguage.Pick("콤보 끊김", "Combo broken") : $"{_played} / {Required}";

        public override void Begin() => _played = 0;

        public override void OnCardResolved(CardResolved e)
        {
            if (Broken || !IsPerformanceCard(e.Role)) return;
            _played++;
            if (_played >= Required) Achieved = true;
        }

        public override void OnComboChanged(ComboChanged e)
        {
            if (e.WasLost && !Achieved) Broken = true;
        }
    }

    /// <summary>KILL SWITCH — 성향 하나(강화: 둘)의 카드를 봉인. 남은 카드로 양수 반응을 N번 만든다.</summary>
    public sealed class KillSwitchPattern : BossPattern
    {
        static KillSwitchPattern _sealOwner;
        public static event Action SealPresentationChanged;
        public static bool IsCardSealed(CardDefinition card) => _sealOwner != null &&
            card != null && card.Role == CardRole.Normal && _sealOwner.IsBanned(card.TargetPreference);
        readonly List<CrowdPreference> _banned = new List<CrowdPreference>(2);
        int _positives;
        int Required => Enhanced ? Config.KillSwitchPositivesEnhanced : Config.KillSwitchPositives;

        public override string Id => "kill_switch";
        public override MissionGoal Goal => new(_positives, Required);
        public override string Title => "KILL SWITCH";
        public override string Instruction
        {
            get
            {
                if (_sealOwner != this)
                    return GameLanguage.Pick($"일부 성향의 일반 카드 봉인 — 나머지 카드로 좋은 반응 {Required}번!", $"Some cards sealed. Get {Required} good reactions!");
                var labels = new List<string>(_banned.Count);
                for (int i = 0; i < _banned.Count; i++) labels.Add(PreferenceLabel(_banned[i]));
                return GameLanguage.Pick($"{string.Join(" · ", labels)} 일반 카드 봉인 — 나머지 카드로 좋은 반응 {Required}번!", $"{string.Join(" · ", labels)} sealed. Get {Required} good reactions!");
            }
        }
        public override string ProgressText => $"{_positives} / {Required}";

        public override bool CanStart() => _sealOwner == null && CardInput.UseFilter == null;

        public override void Begin()
        {
            _positives = 0;
            _banned.Clear();

            var pool = new List<CrowdPreference> { CrowdPreference.Chill, CrowdPreference.Singalong, CrowdPreference.Mosh };
            int count = Mathf.Min(Enhanced ? Config.KillSwitchBannedPreferencesEnhanced : Config.KillSwitchBannedPreferences, 2);
            for (int i = 0; i < count; i++)
            {
                CrowdPreference pick = pool[Random.Next(pool.Count)];
                pool.Remove(pick);
                _banned.Add(pick);
            }

            // 튜토리얼/다른 연출의 입력 훅과 독립적으로 표시와 실제 카드 봉인을 유지한다.
            _sealOwner = this;
            SealPresentationChanged?.Invoke();
        }

        public override void End(bool success)
        {
            if (_sealOwner == this) { _sealOwner = null; SealPresentationChanged?.Invoke(); }
        }

        public override void OnCardResolved(CardResolved e)
        {
            if (!IsPerformanceCard(e.Role) || e.GainedScore <= 0) return;
            _positives++;
            if (_positives >= Required) Achieved = true;
        }

        public bool IsBanned(CrowdPreference preference) => _banned.Contains(preference);
    }

    /// <summary>DROP — 드롭 전에 피버에 진입한다. 이미 피버면 즉시 성공. 콤보는 건드리지 않는다.</summary>
    public sealed class DropPattern : BossPattern
    {
        public override string Id => "drop";
        public override string Title => "DROP";
        public override string Instruction => GameLanguage.Pick("빌드업이 끝나기 전에 FEVER 를 터뜨려라!", "Trigger Fever before the drop!");
        public override string ProgressText
        {
            get
            {
                if (Achieved) return "FEVER!";
                if (!ComboSystem.HasInstance || !FeverSystem.HasInstance || FeverSystem.Instance.Config == null) return "";
                int interval = FeverSystem.Instance.Config.FeverComboInterval;
                int combo = ComboSystem.Instance.CurrentCombo;
                int need = interval - (combo % interval);
                return GameLanguage.Pick($"피버까지 콤보 {need}", $"{need} combo to Fever");
            }
        }

        public override void Begin()
        {
            if (FeverSystem.HasInstance && FeverSystem.Instance.IsActive) Achieved = true;
        }

        public override void OnFeverChanged(FeverStateChanged e)
        {
            if (e.IsActive) Achieved = true;
        }
    }
}
