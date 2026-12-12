namespace ContextStage
{
    // Counts come from the rule that actually awards the mission, never from its localized copy.
    public readonly struct MissionGoal
    {
        public readonly int Current, Required;
        public readonly bool Broken;
        public readonly CrowdPreference? Preference;

        public MissionGoal(int current, int required, bool broken = false, CrowdPreference? preference = null)
        {
            Current = current;
            Required = required;
            Broken = broken;
            Preference = preference;
        }
    }

    public readonly struct MissionCancelled
    {
        public readonly string Id;
        public MissionCancelled(string id) => Id = id;
    }

    /// <summary>스테이지 기믹 이벤트 시작. 알림 UI 가 구독한다.</summary>
    public readonly struct StageEventStarted
    {
        public MissionGoal Goal { get; }
        public StageEventStarted(string eventId, string title, string instruction, float duration, MissionGoal goal = default)
        {
            Goal = goal;
            EventId = eventId;
            Title = title;
            Instruction = instruction;
            Duration = duration;
        }

        public string EventId { get; }
        public string Title { get; }
        public string Instruction { get; }
        public float Duration { get; }
    }

    /// <summary>이벤트 진행 중 매 프레임 (남은 시간·진행도 문구).</summary>
    public readonly struct StageEventProgress
    {
        public MissionGoal Goal { get; }
        public StageEventProgress(string eventId, float remaining, float duration, string progressText, MissionGoal goal = default)
        {
            Goal = goal;
            EventId = eventId;
            Remaining = remaining;
            Duration = duration;
            ProgressText = progressText;
        }

        public string EventId { get; }
        public float Remaining { get; }
        public float Duration { get; }
        public string ProgressText { get; }
    }

    /// <summary>이벤트 결과. 보상·벌칙은 이미 적용된 뒤 발행된다. 기록 수집기가 성공/전체 수를 센다.</summary>
    public readonly struct StageEventResolved
    {
        public StageEventResolved(string eventId, string title, bool success, string resultText,
            int points = 0, int fans = 0, int boosted = 0, MissionGoal goal = default)
        {
            EventId = eventId;
            Title = title;
            Success = success;
            ResultText = resultText;
            Points = points;
            Fans = fans;
            Boosted = boosted;
            Goal = goal;
        }

        public string EventId { get; }
        public string Title { get; }
        public bool Success { get; }
        public string ResultText { get; }
        public int Points { get; }
        public int Fans { get; }
        public int Boosted { get; }
        public MissionGoal Goal { get; }
    }

    // ------------------------------------------------------------------
    // 미션 도움(Mission Assist) 상태 계약 — 대형 스크린(arena_big_screen)·보스 B2B(b2b).
    // 룰/패턴이 상태를 반영한 뒤 MissionAssist.Publish 로 올리고, UI 는 조회·구독만 한다.
    // 판정은 룰에만 있다. 스냅샷은 불변이며 조회는 점수·손패·RNG 를 건드리지 않는다.
    // ------------------------------------------------------------------

    /// <summary>미션 도움 상태. Active 외의 값은 종료(또는 없음)이며 목표 목록이 비어 있다.</summary>
    public enum MissionAssistStatus
    {
        None,
        Active,
        Succeeded,
        Failed,
        /// <summary>룰 해제·게임오버·Ready 재시작·스테이지 이동으로 결과 없이 끝남.</summary>
        Cancelled,
    }

    /// <summary>목표 한 칸. Current = 지금 조건에 맞는 카드를 내면 진행되는 칸 (화살표 후보).</summary>
    public enum MissionAssistTargetState
    {
        Completed,
        Current,
        Pending,
    }

    /// <summary>목표 카드 조건의 종류.</summary>
    public enum MissionAssistMatch
    {
        /// <summary>카드의 TargetPreference 일치 (+ ExcludesUtility 면 Utility 제외).</summary>
        Preference,
        /// <summary>카드 Id 정확 일치 (Ordinal).</summary>
        CardId,
    }

    /// <summary>목표 한 칸: 실제 룰이 인정하는 카드 조건 + 진행 상태.</summary>
    public readonly struct MissionAssistTarget
    {
        public MissionAssistTarget(MissionAssistMatch match, CrowdPreference preference, string cardId,
            bool excludesUtility, MissionAssistTargetState state)
        {
            Match = match;
            Preference = preference;
            CardId = cardId ?? string.Empty;
            ExcludesUtility = excludesUtility;
            State = state;
        }

        public MissionAssistMatch Match { get; }

        /// <summary>Match == Preference 일 때만 의미가 있다.</summary>
        public CrowdPreference Preference { get; }

        /// <summary>Match == CardId 일 때만 값이 있다. 아니면 빈 문자열.</summary>
        public string CardId { get; }

        /// <summary>true 면 Role == Utility 카드는 이 칸을 진행시키지 않는다.</summary>
        public bool ExcludesUtility { get; }

        public MissionAssistTargetState State { get; }

        /// <summary>
        /// 카드가 이 칸의 조건에 맞는지 (State 무관). 룰의 OnCardResolved 조건과 같다.
        /// 봉인·앙코르·튜토리얼 필터로 막힌 카드는 CardResolved 가 나지 않으므로 CardUseRestriction/CardInput 으로 따로 본다.
        /// </summary>
        public bool Accepts(CardRole role, CrowdPreference preference, string cardId)
        {
            if (ExcludesUtility && role == CardRole.Utility) return false;
            return Match == MissionAssistMatch.CardId
                ? string.Equals(CardId, cardId, System.StringComparison.Ordinal)
                : preference == Preference;
        }

        public bool Accepts(CardDefinition card) =>
            card != null && Accepts(card.Role, card.TargetPreference, card.Id);
    }

    /// <summary>미션 도움 불변 스냅샷. 원본 배열은 노출하지 않는다.</summary>
    public sealed class MissionAssistSnapshot
    {
        static readonly MissionAssistTarget[] s_noTargets = new MissionAssistTarget[0];

        readonly System.Collections.ObjectModel.ReadOnlyCollection<MissionAssistTarget> _targets;

        public MissionAssistSnapshot(string missionKey, int instanceId, MissionAssistStatus status,
            int progress, int required, System.Collections.Generic.IReadOnlyList<MissionAssistTarget> targets)
        {
            MissionKey = missionKey ?? string.Empty;
            InstanceId = instanceId;
            Status = status;
            Progress = progress;
            Required = required;

            MissionAssistTarget[] copy = s_noTargets;
            if (status == MissionAssistStatus.Active && targets != null && targets.Count > 0)
            {
                copy = new MissionAssistTarget[targets.Count];
                for (int i = 0; i < copy.Length; i++) copy[i] = targets[i];
            }
            _targets = System.Array.AsReadOnly(copy);
        }

        /// <summary>"arena_big_screen" 또는 "b2b".</summary>
        public string MissionKey { get; }

        /// <summary>같은 미션의 재시작을 구분하는 값. 시작마다 새로 발급, 0 은 없음.</summary>
        public int InstanceId { get; }

        public MissionAssistStatus Status { get; }
        public bool IsActive => Status == MissionAssistStatus.Active;

        /// <summary>화면 표시용 진행도 / 목표. 종료 스냅샷은 마지막 값을 유지한다.</summary>
        public int Progress { get; }
        public int Required { get; }

        /// <summary>전체 목표 (대형 스크린은 순서대로, B2B 는 지목 순). 활성이 아니면 빈 목록.</summary>
        public System.Collections.Generic.IReadOnlyList<MissionAssistTarget> Targets => _targets;

        public static MissionAssistSnapshot Empty(string missionKey) =>
            new MissionAssistSnapshot(missionKey, 0, MissionAssistStatus.None, 0, 0, null);
    }

    /// <summary>미션 도움 상태가 바뀐 뒤 발행 (시작·진행·리셋·성공·실패·취소).</summary>
    public readonly struct MissionAssistChanged
    {
        public MissionAssistChanged(MissionAssistSnapshot snapshot) => Snapshot = snapshot;

        public MissionAssistSnapshot Snapshot { get; }
        public string MissionKey => Snapshot != null ? Snapshot.MissionKey : string.Empty;
    }

    /// <summary>미션 도움 상태 조회 창구. 늦게 열린 UI 도 TryGetActive 로 현재 상태를 받는다.</summary>
    public static class MissionAssist
    {
        public const string BigScreenKey = "arena_big_screen";
        public const string B2BKey = "b2b";

        static readonly System.Collections.Generic.Dictionary<string, MissionAssistSnapshot> s_latest =
            new System.Collections.Generic.Dictionary<string, MissionAssistSnapshot>(System.StringComparer.Ordinal);
        static int s_lastInstanceId;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_latest.Clear();
            s_lastInstanceId = 0;
        }

        /// <summary>해당 미션이 진행 중이면 true. 종료·없음이면 false, snapshot 은 Empty.</summary>
        public static bool TryGetActive(string missionKey, out MissionAssistSnapshot snapshot)
        {
            if (missionKey != null && s_latest.TryGetValue(missionKey, out snapshot) && snapshot.IsActive) return true;
            snapshot = MissionAssistSnapshot.Empty(missionKey);
            return false;
        }

        /// <summary>마지막으로 발행된 스냅샷 (종료 포함). 없으면 Empty.</summary>
        public static MissionAssistSnapshot GetLatest(string missionKey)
        {
            if (missionKey != null && s_latest.TryGetValue(missionKey, out MissionAssistSnapshot snapshot)) return snapshot;
            return MissionAssistSnapshot.Empty(missionKey);
        }

        /// <summary>[룰 전용] 새 미션 인스턴스 Id.</summary>
        public static int NextInstanceId() => ++s_lastInstanceId;

        /// <summary>[룰 전용] 상태를 반영한 뒤 호출한다. 저장 후 MissionAssistChanged 를 발행한다.</summary>
        public static void Publish(MissionAssistSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrEmpty(snapshot.MissionKey)) return;
            s_latest[snapshot.MissionKey] = snapshot;
            GameJamKit.EventBus.Raise(new MissionAssistChanged(snapshot));
        }
    }
}
