using System.Collections;
using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    public readonly struct TutorialPlaybackChanged
    {
        public TutorialPlaybackChanged(bool isRunning) { IsRunning = isRunning; }
        public bool IsRunning { get; }
    }

    /// <summary>
    /// Stage 1: 정해진 관객·손패로 한 단계씩 시연하는 리허설. Stage 2: 특별 관객 세 요청 실습.
    /// 리허설이 끝나거나 건너뛰면 막을 내렸다 올리며 본 공연을 처음부터 시작한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialFlow : MonoBehaviour
    {
        static string L(string ko, string en) => GameLanguage.Pick(ko, en);
        enum Phase
        {
            Idle,
            FirstCard, Discovered, OutfitRead, MoodRead, Inspect, Preview, PreviewPlay, FirstHeat, ComboFever, FeverPlay,
            Graduation, LightRead, SpecialUse, SpecialExplain
        }
        public const string TutorialDoneKey = "tutorial_done";
        public const string SpecialTutorialDoneKey = "tutorial_special_done";
        const float SpecialExplainSeconds = 2.5f;
        const float PreviewUnlockFallbackSeconds = 15f;
        const float StartRetrySeconds = 3f;
        const float HeatFallbackMargin = 10f;

        static TutorialFlow s_active;

        [Header("연결")]
        [SerializeField, Tooltip("표시 담당. 비워두면 씬에서 찾는다")]
        TutorialOverlayUI overlay;

        [Header("실행")]
        [SerializeField, Tooltip("첫 공연 시작 시 자동 실행 (완료 기록이 있으면 안 뜬다)")]
        bool autoRunOnFirstPlay = true;

        [SerializeField, Tooltip("Stage 2 실습이 뜨기까지의 여유(초). 시스템 초기화 대기")]
        float startDelay = 0.6f;

        [SerializeField, Tooltip(
            "투어에서는 Stage 1 기본 교육과 Stage 2 특별 관객 교육만 실행한다")]
        bool skipDuringTourStage = true;

        [Header("Stage 2 관객 몰입도 프리셋 (0~100)")]
        [SerializeField, Tooltip("지루(Calm) 상태로 만들 값")] float calmEngagement = 16f;
        [SerializeField, Tooltip("튜토리얼 기본 관객 값. 하(Calm)이면서 경고 바 기준보다 높게 둔다")] float middleEngagement = 40f;
        [SerializeField, Tooltip("흥분(Excited) 상태로 만들 값")] float excitedEngagement = 88f;

        [SerializeField, Tooltip("에디터·개발 빌드에서는 완료 기록과 상관없이 Stage 1/2의 해당 교육을 띄운다")]
        bool forceInDebugBuilds = true;

        public static bool IsRunning { get; private set; }
        public static bool IsOutfitFocusActive => IsRunning && s_active != null &&
            s_active._phase >= Phase.FirstCard && s_active._phase <= Phase.ComboFever;
        /// <summary>리허설 딤이 켜진 동안 딤 위에 그려지는 무대 조명(빔·워시)을 약하게 한다.</summary>
        public static bool SoftenStageLights => IsRunning && s_active != null &&
            s_active.overlay != null && s_active.overlay.IsWorldDimmed;
        /// <summary>SoftenStageLights 동안 무대 조명 세기 배율(대본 에셋 값).</summary>
        public static float FocusLightOpacity => s_active != null && s_active._script != null
            ? s_active._script.StageLightOpacity
            : StageLightingRig.OutfitBeamOpacity;
        public enum StepAction { None, Click, PlayCard, Inspect }
        public static StepAction CurrentAction { get; private set; }
        public static string CurrentStepId { get; private set; } = "Idle";
        public static event System.Action StepChanged;
        public static bool SuppressForTests;

        Phase _phase;
        float _phaseTimer;
        float _pendingStartAt = -1f, _pendingGiveUpAt;
        bool _hasStartedThisScene, _replayRequested, _restarting, _controlHeld;
        bool _previousTimer, _previousDecay, _previousArrivals, _previousEngagement, _previousDepartures;
        Coroutine _restartRoutine;

        TutorialDragGuideUI _dragGuide;
        System.Func<int, bool> _previousUseFilter;
        System.Func<int, SpecialCardRequest, bool> _previousRequestFilter;
        NearbyConcertCrisisDirector _crisis;
        bool _crisisWasEnabled;
        AudienceRosterPresenter _presenter;
        AudienceReactionPreview _reactionPreview;

        // ---- Stage 1 리허설 ----
        FirstStageTutorialScript _script;
        readonly List<CardDefinition> _scriptHand = new List<CardDefinition>(5);
        readonly Dictionary<string, CardDefinition> _cardCache = new Dictionary<string, CardDefinition>();
        bool _handPending, _inCardResolve, _continueArmed;
        float _previewSeenFor;
        int _stepPlays, _moodBeat;
        bool _moodSpotPending;
        AudienceId _targetId, _heatedId, _discoveredId, _excitedId, _inspectedId;
        float _inspectSeenFor;
        AudiencePreferenceHoverController _hoverController;
        readonly List<AudienceMemberActor> _spotActors = new List<AudienceMemberActor>(5);

        // ---- Stage 2 실습 ----
        bool _specialLesson;
        int _specialLessonIndex;

        void Awake()
        {
            if (overlay == null) overlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
            _script = FirstStageTutorialScript.Load();
        }

        void OnEnable()
        {
            s_active = this;
            GameLanguage.Changed += RefreshLanguage;
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<CardResolved>(OnCardResolved);
            EventBus.Subscribe<FeverStateChanged>(OnFeverChanged);
            EventBus.Subscribe<AudienceStateChanged>(OnFanStateChanged);
            EventBus.Subscribe<AudiencePreferenceDiscovered>(OnDiscovered);
            CardInput.UseBlocked += OnCardBlocked;

            if (overlay != null)
            {
                overlay.ContinueClicked += OnContinueClicked;
                overlay.SkipClicked += SkipTutorial;
            }
        }

        void OnDisable()
        {
            GameLanguage.Changed -= RefreshLanguage;
            if (s_active == this) s_active = null;
            _pendingStartAt = -1f;
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<CardResolved>(OnCardResolved);
            EventBus.Unsubscribe<FeverStateChanged>(OnFeverChanged);
            EventBus.Unsubscribe<AudienceStateChanged>(OnFanStateChanged);
            EventBus.Unsubscribe<AudiencePreferenceDiscovered>(OnDiscovered);
            CardInput.UseBlocked -= OnCardBlocked;

            if (overlay != null)
            {
                overlay.ContinueClicked -= OnContinueClicked;
                overlay.SkipClicked -= SkipTutorial;
            }

            if (_restartRoutine != null)
            {
                StopCoroutine(_restartRoutine);
                _restartRoutine = null;
                if (overlay != null) overlay.HideCurtain();
            }
            _restarting = false;
            if (IsRunning)
            {
                PlaytestMetrics.EndTutorial("abandoned");
                ReleaseControl(); // Disable 로도 훅이 남지 않게
            }
        }

        void Update()
        {
            if (_pendingStartAt >= 0f && Time.unscaledTime >= _pendingStartAt &&
                GameManager.HasInstance && GameManager.Instance.IsPlaying)
            {
                // 관객·손패가 아직 준비되지 않았으면 잠깐 다시 시도한다.
                if (StartGuide() || Time.unscaledTime >= _pendingGiveUpAt) _pendingStartAt = -1f;
            }
            if (!IsRunning || _restarting || !GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            _phaseTimer += Time.unscaledDeltaTime;
            switch (_phase)
            {
                case Phase.Discovered:
                    if (_phaseTimer >= _script.DiscoveredSeconds) EnterOutfitRead();
                    break;
                case Phase.MoodRead:
                    UpdateMoodBeats();
                    break;
                case Phase.LightRead:
                    if (_phaseTimer >= 1.5f) ShowLightExample(_lightExample + 1);
                    break;
                case Phase.Inspect:
                    UpdateInspectGate();
                    break;
                case Phase.Preview:
                    UpdatePreviewGate();
                    break;
                case Phase.SpecialExplain:
                    if (_phaseTimer >= SpecialExplainSeconds) AdvanceSpecialLesson();
                    break;
            }
        }

        // 카드를 낸 뒤 손패 보충(무작위 카드)이 끝난 다음에 대본 손패로 되돌린다. 렌더 전에 바뀌므로 깜빡이지 않는다.
        void LateUpdate()
        {
            if (!_handPending) return;
            _handPending = false;
            if (IsRunning && CardSystem.HasInstance) CardSystem.Instance.SetHand(_scriptHand);
        }

        /// <summary>
        /// Stage 1 기본 교육 / Stage 2 특별 관객 교육의 독립적인 완료 기록을 확인한다.
        /// 에디터·개발 빌드는 forceInDebugBuilds 로 항상. 투어 밖(Main 직접 실행)은 예전처럼 매번.
        /// 이 씬의 첫 공연 시작 때 튜토리얼이 자동으로 뜨는지. 시작 연출 순서 판단용.
        /// </summary>
        public bool WillAutoRunOnStart =>
            autoRunOnFirstPlay && !SuppressForTests && !_hasStartedThisScene && ShouldAutoRunInTour();

        static bool IsTutorialStage(StageDefinition stage) =>
            stage == null || stage.StageId == "stage_01" || stage.StageId == "stage_02";

        static bool IsSpecialStage => StageRuntimeDirector.CurrentStage?.StageId == "stage_02";

        bool ShouldAutoRunInTour()
        {
            StageDefinition stage = StageRuntimeDirector.CurrentStage;
            if (stage == null) return true; // 투어가 아니다
            if (!IsTutorialStage(stage)) return false;

            bool force = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            force = forceInDebugBuilds;
#endif
            return !skipDuringTourStage || force || !Save.GetBool(
                stage.StageId == "stage_02" ? SpecialTutorialDoneKey : TutorialDoneKey, false);
        }

        // ---------------- 다시 보기 (일시정지 메뉴) ----------------

        /// <summary>지금 이 스테이지의 튜토리얼을 다시 볼 수 있는지. Stage 1·2(또는 투어 밖)에서만.</summary>
        public static bool CanReplay => s_active != null && s_active.CanReplayHere;

        bool CanReplayHere =>
            isActiveAndEnabled && overlay != null && !_restarting && GameManager.HasInstance &&
            (GameManager.Instance.State == GameState.Playing || GameManager.Instance.State == GameState.Paused) &&
            IsTutorialStage(StageRuntimeDirector.CurrentStage);

        /// <summary>막을 내리고 공연을 처음부터 다시 시작해 이 스테이지의 튜토리얼을 다시 띄운다.</summary>
        public static bool RequestReplay()
        {
            if (!CanReplay) return false;
            if (IsRunning) PlaytestMetrics.EndTutorial("abandoned");
            s_active._restartRoutine = s_active.StartCoroutine(s_active.CurtainRestart(true));
            return true;
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready || e.Current == GameState.GameOver)
            {
                _pendingStartAt = -1;
                if (IsRunning && !_restarting) EndTutorial(false, false);
            }
            else if (e.Previous == GameState.Ready && e.Current == GameState.Playing &&
                     (_replayRequested || WillAutoRunOnStart))
            {
                _pendingStartAt = Time.unscaledTime + (IsSpecialStage ? startDelay : 0f);
                _pendingGiveUpAt = _pendingStartAt + StartRetrySeconds;
            }
        }

        public void StartTutorial() => StartGuide();

        bool StartGuide()
        {
            if (IsRunning || overlay == null || !GameManager.HasInstance || !GameManager.Instance.IsPlaying ||
                !AudienceRosterSystem.HasInstance || !AudienceRosterSystem.Instance.IsConfigured ||
                !CardSystem.HasInstance) return false;
            _specialLesson = IsSpecialStage;
            _pendingStartAt = -1f;
            _replayRequested = false;
            _hasStartedThisScene = true;
            if (!_specialLesson && !ResolveScript())
            {
                Debug.LogWarning("[Tutorial] 1스테이지 리허설 카드 구성을 확인하세요. 튜토리얼 없이 공연을 진행합니다.");
                return true;
            }

            IsRunning = true;
            _presenter = FindFirstObjectByType<AudienceRosterPresenter>();
            _reactionPreview = FindFirstObjectByType<AudienceReactionPreview>();
            _hoverController = FindFirstObjectByType<AudiencePreferenceHoverController>();
            if (_dragGuide == null)
            {
                _dragGuide = overlay.GetComponent<TutorialDragGuideUI>();
                if (_dragGuide == null) _dragGuide = overlay.gameObject.AddComponent<TutorialDragGuideUI>();
            }
            // 중요한 것만 밝고 나머지는 확실히 어둡게: 대비 값은 대본 에셋에 둔다.
            overlay.SetContrast(_script.WorldDimAlpha, _script.HudDimAlpha, _script.FanHighlight, _script.FanHighlightScale);
            overlay.SetFanLift(_script.FanUnlit, _script.FanBrighten);
            _dragGuide.SetContrast(_script.QuietCardShade, _script.CardBacklight, _script.CardBacklightScale);
            PlaytestMetrics.StartTutorial(_specialLesson ? "stage_02" : "stage_01");
            EventBus.Raise(new TutorialPlaybackChanged(true));
            TakeControl();
            overlay.HideAll();
            overlay.SetSkipVisible(true);
            overlay.SetRehearsal(true);
            if (_specialLesson) EnterGraduation();
            else StartRehearsal();
            return true;
        }

        public void SkipTutorial() => EndTutorial(true, true, true);

        void TakeControl()
        {
            var roster = AudienceRosterSystem.Instance;
            _previousArrivals = roster.SuppressNaturalArrivals;
            _previousEngagement = roster.SuppressEngagementDecay;
            _previousDepartures = roster.SuppressDepartures;
            _previousTimer = PerformanceTimer.IsPaused;
            _previousDecay = Hype.IsDecayPaused;
            roster.SuppressNaturalArrivals = true;
            roster.SuppressEngagementDecay = true;
            roster.SuppressDepartures = true;
            Hype.SetDecayPaused(true);
            PerformanceTimer.SetPaused(true);
            if (SpecialAudienceManager.HasInstance) SpecialAudienceManager.Instance.StopSystem();
            if (FeverSystem.HasInstance)
            {
                FeverSystem.Instance.SetAutomaticTriggerEnabled(false);
                FeverSystem.Instance.CancelFever();
            }

            _crisis = FindFirstObjectByType<NearbyConcertCrisisDirector>();
            _crisisWasEnabled = _crisis != null && _crisis.enabled;
            if (_crisis != null) _crisis.enabled = false;

            _previousUseFilter = CardInput.UseFilter;
            _previousRequestFilter = CardInput.RequestFilter;
            CardInput.UseFilter = FilterCard;
            CardInput.RequestFilter = FilterRequest;
            _controlHeld = true;
        }

        void ReleaseControl()
        {
            IsRunning = false;
            _handPending = false;
            if (_controlHeld)
            {
                _controlHeld = false;
                if (AudienceRosterSystem.HasInstance)
                {
                    var roster = AudienceRosterSystem.Instance;
                    roster.ClearMoodLocks();
                    roster.SuppressNaturalArrivals = _previousArrivals;
                    roster.SuppressEngagementDecay = _previousEngagement;
                    roster.SuppressDepartures = _previousDepartures;
                }
                Hype.SetDecayPaused(_previousDecay);
                PerformanceTimer.SetPaused(_previousTimer);
                if (_crisis != null) _crisis.enabled = _crisisWasEnabled;
                if (SpecialAudienceManager.HasInstance)
                {
                    SpecialAudienceManager.Instance.SetTutorialHold(false);
                    SpecialAudienceManager.Instance.StopSystem();
                }
                if (FeverSystem.HasInstance)
                {
                    FeverSystem.Instance.SetTutorialHold(false);
                    FeverSystem.Instance.CancelFever();
                    FeverSystem.Instance.SetAutomaticTriggerEnabled(true);
                }
                if (CardInput.UseFilter == FilterCard) CardInput.UseFilter = _previousUseFilter;
                if (CardInput.RequestFilter == FilterRequest) CardInput.RequestFilter = _previousRequestFilter;
            }
            if (_dragGuide != null) _dragGuide.Hide();
            if (overlay != null)
            {
                overlay.HideAll();
                overlay.SetSkipVisible(false);
                overlay.SetRehearsal(false);
            }
            SetPhase(Phase.Idle);
            EventBus.Raise(new TutorialPlaybackChanged(false));
        }

        void EndTutorial(bool markDone, bool restartRun, bool skipped = false)
        {
            if (!IsRunning || _restarting) return;
            PlaytestMetrics.EndTutorial(skipped ? "skipped" : markDone ? "completed" : "abandoned");
            _pendingStartAt = -1f;

            // 완료(끝까지 보거나 건너뜀)를 기록해 두면 투어 첫 스테이지에서 다시 뜨지 않는다 (에디터·개발 빌드는 forceInDebugBuilds 로 항상)
            if (markDone) Save.SetBool(_specialLesson ? SpecialTutorialDoneKey : TutorialDoneKey, true);

            if (restartRun && overlay != null && GameManager.HasInstance && GameManager.Instance.IsPlaying)
            {
                _restartRoutine = StartCoroutine(CurtainRestart(false));
                return;
            }
            ReleaseControl();
        }

        /// <summary>
        /// 막이 다 내려간 뒤에야 통제를 풀고 공연을 초기화한다. 리허설과 본 공연 사이에 시간이 흐르는 틈이 없다.
        /// Ready 이벤트에서 덱·관객·콤보 자원·공연 결과 집계를 초기화하고, Playing 이벤트에서 새로 시작한다.
        /// </summary>
        IEnumerator CurtainRestart(bool replay)
        {
            _restarting = true;
            _pendingStartAt = -1f;
            if (_dragGuide != null) _dragGuide.Hide();
            float fade = _script.CurtainFadeSeconds;
            yield return overlay.FadeCurtain(true, fade);

            if (IsRunning) ReleaseControl();
            if (GameManager.HasInstance && GameManager.Instance.State != GameState.GameOver)
            {
                _replayRequested = replay;
                GameManager.Instance.ResetGame();
                overlay.SetCurtainTitle(replay ? "REHEARSAL" : _specialLesson ? "SHOW TIME" :
                    L($"본공연  /  목표 {PerformanceTimer.TargetScore:N0}점", $"SHOW TIME  /  GOAL {PerformanceTimer.TargetScore:N0}"));
                yield return new WaitForSecondsRealtime(_script.ShowTimeHoldSeconds);
                // 미뤄 둔 증강 시작 연출이 있으면 연출이 끝난 뒤 그쪽이 공연을 시작한다.
                if (replay || !PerformanceIntroDirector.TryRunAfterTutorial())
                    GameManager.Instance.StartGame();
            }

            yield return overlay.FadeCurtain(false, fade);
            overlay.HideCurtain();
            _restarting = false;
            _restartRoutine = null;
        }

        // ---------------- 손패 ----------------

        CardDefinition FindCard(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_cardCache.TryGetValue(id, out CardDefinition cached) && cached != null) return cached;
            CardDefinition card = null;
            var config = CardSystem.HasInstance ? CardSystem.Instance.Config : null;
            if (config != null)
            {
                foreach (var entry in config.CardPool)
                {
                    if (entry == null || !entry.IsUsable || entry.Prefab.Id != id) continue;
                    card = entry.Prefab;
                    break;
                }
            }
            // 카드가 실제 투어 덱에 없어도 연습 손패로만 빌려 쓴다.
            if (card == null)
            {
                var catalog = CardCatalog.LoadDefault();
                if (catalog != null) catalog.TryGetCard(id, out card);
            }
            if (card != null) _cardCache[id] = card;
            return card;
        }

        bool ResolveScript()
        {
            string[][] hands =
            {
                _script.FirstHand, _script.OutfitHand, _script.MoodHand, _script.PreviewHand,
                _script.HeatHand, _script.ComboHand, _script.FeverHand
            };
            foreach (var hand in hands)
            {
                if (hand == null || hand.Length == 0) return false;
                foreach (var id in hand)
                    if (FindCard(id) == null) return false;
            }
            return FindCard(_script.FirstCard) != null && FindCard(_script.OutfitCard) != null &&
                   FindCard(_script.PreviewCard) != null && FindCard(_script.HeatCard) != null;
        }

        void UseHand(string[] ids)
        {
            _scriptHand.Clear();
            foreach (var id in ids)
            {
                var card = FindCard(id);
                if (card != null) _scriptHand.Add(card);
            }
            ApplyScriptHand();
        }

        void ApplyScriptHand()
        {
            // 카드 처리 중이면 손패 보충이 끝난 뒤(LateUpdate)에 바꾼다.
            if (_inCardResolve) { _handPending = true; return; }
            _handPending = false;
            CardSystem.Instance.SetHand(_scriptHand);
        }

        // ---------------- 관객 구성 헬퍼 ----------------

        readonly List<AudienceId> _spawned = new List<AudienceId>();

        static readonly (HeatStage stage, string cardId, string cardName, string effect)[] SpecialLessons =
        {
            (HeatStage.Chill, "response_call", "호응 유도", "식은 관객 회복"),
            (HeatStage.Singalong, "pass_mic", "마이크 넘기기", "모두 몰입도 업"),
            (HeatStage.Mosh, "open_mosh_pit", "모쉬핏 열어!", "신난 관객 → 점수")
        };
        readonly CardDefinition[] _specialCards = new CardDefinition[SpecialLessons.Length];

        bool FindSpecialLessonCards()
        {
            for (int i = 0; i < SpecialLessons.Length; i++)
            {
                var lesson = SpecialLessons[i];
                CardDefinition card = FindCard(lesson.cardId);
                if (card == null || card.Role != CardRole.Special || card.TargetStage != lesson.stage ||
                    card.SpecialTargetEffect == null || !card.SpecialTargetEffect.TryValidate(out _))
                {
                    Debug.LogWarning($"[Tutorial] 연습 카드 {lesson.cardId}의 설정을 확인하세요.");
                    return false;
                }
                _specialCards[i] = card;
            }
            return true;
        }

        /// <summary>교체 중 빈 로스터가 되지 않도록 기존 관객 한 명 이상을 첫 입장까지 남긴다.</summary>
        void SetRoster(params (CrowdPreference pref, float engagement)[] members)
        {
            var roster = AudienceRosterSystem.Instance;

            var previous = new List<AudienceId>();
            foreach (var m in roster.Members) previous.Add(m.Id);

            int nextRemoval = 0;
            while (previous.Count - nextRemoval > 1 && roster.Capacity - roster.Count < members.Length)
                roster.TryRemove(previous[nextRemoval++], AudienceDepartureReason.RuntimeRemoval, out _);

            _spawned.Clear();
            foreach (var (pref, engagement) in members)
            {
                // 정원까지 채우는 연습 구성이라면 새 관객 입장 후에 마지막 기존 관객도 정리한다.
                if (_spawned.Count > 0 && roster.Count >= roster.Capacity && nextRemoval < previous.Count)
                    roster.TryRemove(previous[nextRemoval++], AudienceDepartureReason.RuntimeRemoval, out _);
                if (roster.TryAdd(pref, engagement, AudienceJoinReason.RuntimeCommand, out var snapshot))
                    _spawned.Add(snapshot.Id);
            }

            if (_spawned.Count == 0) return;
            for (int i = nextRemoval; i < previous.Count; i++)
                roster.TryRemove(previous[i], AudienceDepartureReason.RuntimeRemoval, out _);
        }

        bool FilterCard(int index)
        {
            if (_previousUseFilter != null && !_previousUseFilter(index)) return false;
            if (_restarting) return false;
            var card = CardSystem.HasInstance ? CardSystem.Instance.GetCard(index) : null;
            if (card == null) return false;
            switch (_phase)
            {
                case Phase.FirstCard: return card.Id == _script.FirstCard;
                case Phase.OutfitRead: return card.Id == _script.OutfitCard;
                case Phase.PreviewPlay: return card.Id == _script.PreviewCard;
                case Phase.FirstHeat: return card.Id == _script.HeatCard;
                case Phase.ComboFever:
                    return card.Role != CardRole.Utility && TutorialDragGuideUI.OpeningResponse(card) > 0;
                case Phase.FeverPlay: return card.Role != CardRole.Utility;
                case Phase.SpecialUse: return card.Id == SpecialLessons[_specialLessonIndex].cardId;
                default: return false;
            }
        }

        bool FilterRequest(int handIndex, SpecialCardRequest request)
        {
            if (_previousRequestFilter != null && !_previousRequestFilter(handIndex, request)) return false;
            if (CurrentAction != StepAction.PlayCard) return false;
            if (!_specialLesson) return true;
            return _phase == Phase.SpecialUse && request.IsActive &&
                   request.RequestedStage == SpecialLessons[_specialLessonIndex].stage &&
                   SpecialAudienceManager.HasInstance &&
                   SpecialAudienceManager.Instance.HasActiveRequest &&
                   SpecialAudienceManager.Instance.CurrentRequestType == request.RequestedStage;
        }

        // 막힌 카드는 글 대신 카드를 흔들어 알린다. 옷 읽기에서는 화살표를 표적 관객에게 되돌려 누구를 볼지 다시 짚는다.
        void OnCardBlocked(int handIndex)
        {
            if (!IsRunning) return;
            PlaytestMetrics.RecordTutorialBlock();
            if (_dragGuide == null) return;
            _dragGuide.Wobble(handIndex);
            if (_phase == Phase.OutfitRead) _dragGuide.RemindOutfit();
        }

        void OnContinueClicked()
        {
            if (!IsRunning || _restarting) return;
            if (_specialLesson && _phase == Phase.Graduation)
            {
                overlay.ShowOutfitChart(false);
                SetPhase(Phase.LightRead);
                overlay.HideAll();
                ShowLightExample(0);
            }
            else if (_phase == Phase.MoodRead && _continueArmed)
            {
                if (_moodBeat < 2) ApplyMoodBeat(_moodBeat + 1);
                else EnterInspect();
            }
        }

        // 첫 카드로 알아낸 관객을 기억해 두었다가 '알아냄' 장면에서 비춘다.
        void OnDiscovered(AudiencePreferenceDiscovered e)
        {
            if (!IsRunning || _specialLesson) return;
            if (e.ByInspection)
            {
                if (_phase == Phase.Inspect) _inspectedId = e.Id;
                return;
            }
            if (_phase == Phase.FirstCard && !_discoveredId.IsValid) _discoveredId = e.Id;
        }

        // 일반 반응은 물론 조준 카드(SpecialCardTarget)로 달아오른 경우도 같은 상태 이벤트로 들어온다.
        void OnFanStateChanged(AudienceStateChanged e)
        {
            if (!IsRunning || _specialLesson || _heatedId.IsValid ||
                (_phase != Phase.Preview && _phase != Phase.PreviewPlay)) return;
            if (e.Reason != AudienceChangeReason.CardReaction && e.Reason != AudienceChangeReason.SpecialCardTarget) return;
            if (e.Previous.Stage != AudienceEngagementStage.Excited &&
                e.Current.Stage == AudienceEngagementStage.Excited)
                _heatedId = e.Current.Id;
        }

        void OnCardResolved(CardResolved e)
        {
            if (!IsRunning || _restarting) return;
            _inCardResolve = true;
            try { AdvanceAfterCard(e); }
            finally { _inCardResolve = false; }
        }

        void AdvanceAfterCard(CardResolved e)
        {
            switch (_phase)
            {
                case Phase.FirstCard:
                    if (FindDiscovered()) EnterDiscovered();
                    else EnterOutfitRead();
                    break;
                case Phase.OutfitRead: EnterMoodRead(); break;
                case Phase.PreviewPlay: EnterFirstHeat(); break;
                case Phase.FirstHeat: EnterComboFever(); break;
                case Phase.ComboFever:
                    _stepPlays++;
                    if (e.ComboCount >= FeverInterval() || _stepPlays >= _script.ComboMaxPlays) StartScriptedFever();
                    else ApplyScriptHand();
                    break;
                case Phase.FeverPlay:
                    _stepPlays++;
                    if (_stepPlays >= _script.FeverPlays) EndTutorial(true, true);
                    else
                    {
                        ApplyScriptHand();
                        _dragGuide.SetCaption(FeverCaption());
                    }
                    break;
                case Phase.SpecialUse:
                    if (e.IsSpecialHit && e.CardId == SpecialLessons[_specialLessonIndex].cardId) EnterSpecialExplain();
                    else ApplyScriptHand(); // 관객에게 닿지 않고 쓰였다. 같은 카드를 다시 쥐여 준다.
                    break;
                default:
                    if (_scriptHand.Count > 0) ApplyScriptHand();
                    break;
            }
        }

        void OnFeverChanged(FeverStateChanged e)
        {
            if (!IsRunning || _specialLesson || _restarting) return;
            if (e.IsActive && _phase != Phase.FeverPlay) EnterFeverPlay();
            else if (!e.IsActive && _phase == Phase.FeverPlay) EndTutorial(true, true);
        }

        // Changing the language of a paused lesson must not deal new cards,
        // respawn fans, change timers, or replay the current demonstration.
        void RefreshLanguage()
        {
            if (!IsRunning || _restarting || s_active != this || _dragGuide == null) return;
            _dragGuide.RefreshPrompt();
            _dragGuide.SetOutfitLabels(_script.ChillOutfit, _script.SingalongOutfit, _script.MoshOutfit);
            if (_phase == Phase.Graduation) ShowGraduationText();
            else _dragGuide.SetCaption(Caption());
        }

        string Caption()
        {
            switch (_phase)
            {
                case Phase.FirstCard: return L("카드를 *클릭*하거나 *위로 드래그*해 보세요", "*Click* a card or *drag it up*");
                case Phase.Discovered: return L("*알아냈어요!* 이 관객의 취향을 파악했어요", "*Got it!* You read this fan's taste");
                case Phase.OutfitRead:
                    string outfit = OutfitLabel(_script.OutfitTarget);
                    return L($"*{outfit}* 관객이 좋아하는 *색*의 카드를 내 보세요",
                        $"Play the card in the *{outfit}* fan's favorite *color*");
                case Phase.MoodRead:
                    return _moodBeat == 0
                        ? L("{calm} *잔잔한* 관객", "{calm} *Calm* fans")
                        : _moodBeat == 1
                            ? L("{hot} *신난* 관객", "{hot} *Excited* fans")
                            : L("{calm} 잔잔할 땐 *물결*  /  {hot} 신나면 *불꽃*",
                                "{calm} *Waves* for calm fans  /  {hot} *Flames* for excited fans");
                case Phase.Inspect:
                    return _inspectSeenFor < 0
                        ? L("관객에게 마우스를 *올리거나* *꾹* 누르면 속마음이 보여요",
                            "*Hover* over a fan, or *press and hold*, to see what they think")
                        : L("관객의 기분 {calm}{hot}과 *속마음*이 보여요",
                            "You can see the fan's mood {calm}{hot} and *thoughts*");
                case Phase.Preview: return L("같은 카드, 다른 반응!  *마우스를 올려* {mark} 표정을 비교하세요 (터치: 꾹)",
                    "*Hover* to compare {mark} faces for the same card (touch: hold)");
                case Phase.PreviewPlay: return L("{like} 좋아요   {meh} 보통   {dislike} 싫어요\n*클릭* 또는 *위로 드래그*해서 연주하세요",
                    "{like} Like   {meh} Neutral   {dislike} Dislike\n*Click* or *drag up* to play");
                case Phase.FirstHeat: return L("{hot} 신난 관객에게 {hot} 카드!", "{hot} cards for {hot} excited fans!");
                case Phase.ComboFever:
                    int n = FeverInterval();
                    return L($"*{n}콤보* → *FEVER*", $"*{n} combo* → *FEVER*");
                case Phase.FeverPlay: return FeverCaption();
                case Phase.LightRead:
                    return _lightExample == 0
                        ? L("정장이 많으면 *하늘색* 조명", "More suits · *cyan* lights")
                        : _lightExample == 1 ? L("트레이닝복이 많으면 *보라색* 조명", "More tracksuits · *purple* lights")
                        : L("펑크룩이 많으면 *빨간색* 조명", "More punk outfits · *red* lights");
                case Phase.SpecialUse:
                    return _specialLessonIndex == 0
                        ? L("저격 카드를 누르고, 스페셜 관객을 *클릭*하세요", "Select the target card, then *click* the special fan")
                        : "";
                case Phase.SpecialExplain:
                    var lesson = SpecialLessons[_specialLessonIndex];
                    return $"*{CardLingo.Name(lesson.cardId, lesson.cardName)}* · {L(lesson.effect, EnglishSpecialEffect(lesson.stage))}";
                default: return "";
            }
        }

        void SetPhase(Phase phase)
        {
            if (_dragGuide != null) _dragGuide.Hide();
            if (_continueArmed && overlay != null) overlay.ArmContinue(false);
            _continueArmed = false;
            _phase = phase;
            _phaseTimer = 0f;
            StepAction next;
            if (!IsRunning || phase == Phase.Idle) next = StepAction.None;
            else if (phase == Phase.Graduation) next = StepAction.Click;
            else if (phase == Phase.Preview || phase == Phase.Inspect) next = StepAction.Inspect;
            else if (phase == Phase.Discovered || phase == Phase.MoodRead || phase == Phase.LightRead || phase == Phase.SpecialExplain)
                next = StepAction.None;
            else next = StepAction.PlayCard;
            SetAction(IsRunning ? phase.ToString() : "Idle", next);
        }

        static void SetAction(string id, StepAction next)
        {
            if (id == CurrentStepId && next == CurrentAction) return;
            CurrentAction = next;
            CurrentStepId = id;
            StepChanged?.Invoke();
        }

        // 설명 단계: 읽을 시간이 지나면 '클릭해서 계속'을 띄우고 화면 아무 곳이나 누르면 넘어간다.
        void ArmContinue()
        {
            _continueArmed = true;
            overlay.ArmContinue(true);
            _dragGuide.SetContinuePrompt(true);
            SetAction(CurrentStepId, StepAction.Click);
        }

        // 이번 단계에서 볼 것만 밝힌다: 월드 딤 + 밝힐 관객 + 밝힐 HUD.
        void Focus(bool dimWorld, TutorialOverlayUI.HudPart hud, IReadOnlyList<AudienceMemberActor> fans)
        {
            overlay.SetDim(dimWorld);
            overlay.SpotlightFans(fans);
            overlay.SetHudLit(hud);
        }

        List<AudienceMemberActor> FanActors(System.Func<AudienceSnapshot, bool> include)
        {
            _spotActors.Clear();
            if (_presenter == null || !AudienceRosterSystem.HasInstance) return _spotActors;
            foreach (var fan in AudienceRosterSystem.Instance.Members)
                if ((include == null || include(fan)) && _presenter.TryGetActor(fan.Id, out AudienceMemberActor actor) &&
                    actor != null)
                    _spotActors.Add(actor);
            return _spotActors;
        }

        // ================ Stage 1 리허설 ================

        void StartRehearsal()
        {
            if (ComboSystem.HasInstance) ComboSystem.Instance.ResetCombo();
            if (_reactionPreview != null) _reactionPreview.ClearKnown();
            var roster = AudienceRosterSystem.Instance;
            float start = CalmValue(_script.StartEngagement);
            SetRoster((CrowdPreference.Chill, start), (CrowdPreference.Singalong, start), (CrowdPreference.Mosh, start));
            _heatedId = default;
            _targetId = default;
            _discoveredId = default;
            _excitedId = default;
            _dragGuide.SetOutfitLabels(_script.ChillOutfit, _script.SingalongOutfit, _script.MoshOutfit);
            // 무대마다 반응 크기가 달라도 대본이 정한 단계(미리보기)에서만 표적 관객이 달아오르게 한다.
            foreach (var id in _spawned)
            {
                roster.SetMoodLock(id, true);
                if (!_targetId.IsValid && roster.TryGet(id, out AudienceSnapshot fan) && fan.Preference == _script.OutfitTarget)
                    _targetId = id;
            }
            EnterFirstCard();
        }

        // 1. 카드를 클릭하거나 위로 끌어올린다. 손패만 밝다.
        void EnterFirstCard()
        {
            SetPhase(Phase.FirstCard);
            _discoveredId = default;
            UseHand(_script.FirstHand);
            Focus(true, TutorialOverlayUI.HudPart.None, null);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.FirstCard, Caption(),
                cardId: _script.FirstCard);
        }

        // 첫 카드가 관객의 취향을 맞혔는지. 도장 이벤트를 놓쳤다면 알아낸 관객 목록에서 찾는다.
        bool FindDiscovered()
        {
            if (_discoveredId.IsValid) return true;
            if (_reactionPreview == null) return false;
            foreach (var id in _spawned)
            {
                if (!_reactionPreview.IsKnown(id)) continue;
                _discoveredId = id;
                return true;
            }
            return false;
        }

        // 1+. '알아냄!' 도장이 찍힌 관객만 밝히고 잠깐 보여 준다.
        void EnterDiscovered()
        {
            SetPhase(Phase.Discovered);
            ApplyScriptHand();
            AudienceMemberActor actor = null;
            if (_presenter != null) _presenter.TryGetActor(_discoveredId, out actor);
            _spotActors.Clear();
            if (actor != null) _spotActors.Add(actor);
            Focus(true, TutorialOverlayUI.HudPart.None, _spotActors);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Discovered, Caption(), actor);
        }

        // 2. 옷차림 = 좋아하는 색. 관객 머리 위에 옷 이름, 관객 옆과 손패에 같은 색 칩. 관객과 손패만 밝다.
        // 자막은 누구에게 낼지를 말하고, 화살표는 그 관객 → 같은 색 카드 순서로 짚는다.
        void EnterOutfitRead()
        {
            SetPhase(Phase.OutfitRead);
            UseHand(_script.OutfitHand);
            Focus(true, TutorialOverlayUI.HudPart.None, FanActors(null));
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Outfit, Caption(),
                cardId: _script.OutfitCard);
            _dragGuide.SetOutfitTarget(_script.OutfitTarget);
        }

        string OutfitLabel(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return _script.ChillOutfit;
                case CrowdPreference.Singalong: return _script.SingalongOutfit;
                default: return _script.MoshOutfit;
            }
        }

        // 3. 몰입 상태. ① 잔잔한 관객 + 물결 카드 ② 신난 관객이 들어와 불꽃 카드와 짝 ③ 모두. 천천히 보여 주고 클릭해서 넘어간다.
        void EnterMoodRead()
        {
            SetPhase(Phase.MoodRead);
            UseHand(_script.MoodHand);
            _moodBeat = -1;
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Mood, "");
            ApplyMoodBeat(0);
        }

        void UpdateMoodBeats()
        {
            if (_moodSpotPending && _phaseTimer < 2f)
            {
                SpotlightMoodFans();
                if (!_moodSpotPending) _phaseTimer = 0f;
                return;
            }
            if (_moodBeat < 2 && _phaseTimer >= Mathf.Min(2f, _script.MoodBeatSeconds))
                ApplyMoodBeat(_moodBeat + 1);
            else if (!_continueArmed && _phaseTimer >= Mathf.Min(_script.ContinueDelaySeconds, .75f))
                ArmContinue();
        }

        void ApplyMoodBeat(int beat)
        {
            _moodBeat = beat;
            _phaseTimer = 0;
            _continueArmed = false;
            overlay.ArmContinue(false);
            _dragGuide.SetContinuePrompt(false);
            SetAction(CurrentStepId, StepAction.None);
            if (beat == 1) AddExcitedFan();
            SpotlightMoodFans();
            _dragGuide.SetCaption(Caption());
            _dragGuide.SetMoodBeat(beat);
        }

        void SpotlightMoodFans()
        {
            var fans = FanActors(_moodBeat == 0 ? IsCalmFan : _moodBeat == 1 ? IsExcitedFan : null);
            _moodSpotPending = _moodBeat >= 1 && _excitedId.IsValid &&
                               (_presenter == null || !_presenter.TryGetActor(_excitedId, out _));
            if (_moodBeat == 1 && !_moodSpotPending && _presenter != null &&
                _presenter.TryGetActor(_excitedId, out var bear) && bear != null)
                bear.CastRehearsalBear();
            Focus(true, TutorialOverlayUI.HudPart.None, fans);
        }

        static bool IsCalmFan(AudienceSnapshot fan) => fan.Stage == AudienceEngagementStage.Calm;
        static bool IsExcitedFan(AudienceSnapshot fan) => fan.Stage == AudienceEngagementStage.Excited;

        // 신나서 뛰는 관객 한 명. 리허설이 끝날 때까지 신난 채로 남는다.
        void AddExcitedFan()
        {
            if (_excitedId.IsValid) return;
            var roster = AudienceRosterSystem.Instance;
            float engagement = Mathf.Max(_script.ExcitedFanEngagement, roster.CalmUpperBound + HeatFallbackMargin);
            if (!roster.TryAdd(_script.ExcitedFanPreference, engagement, AudienceJoinReason.RuntimeCommand,
                    out AudienceSnapshot snapshot)) return;
            _excitedId = snapshot.Id;
            roster.SetMoodLock(_excitedId, true);
        }

        // 3b. 관객 살펴보기: 마우스를 올리거나(터치는 꾹) 관객의 기분·속마음이 보인다. 처음 살펴본 관객은 '알아냄!'.
        // 직접 살펴봐야 넘어간다. 살펴보는 동안 '클릭해서 계속' 화면 버튼을 깔지 않는다(UI 가 호버를 막는다).
        void EnterInspect()
        {
            SetPhase(Phase.Inspect);
            _inspectedId = default;
            _inspectSeenFor = -1f;
            AudienceMemberActor demo = InspectDemoActor();
            Focus(true, TutorialOverlayUI.HudPart.None, FanActors(null));
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Inspect, Caption(), demo);
        }

        // 시연은 아직 모르는 관객에게 한다. 3단계에서 들어온 신난 관객이 우선이다.
        AudienceMemberActor InspectDemoActor()
        {
            if (_presenter == null || !AudienceRosterSystem.HasInstance) return null;
            AudienceMemberActor fallback = null;
            if (_excitedId.IsValid && _presenter.TryGetActor(_excitedId, out AudienceMemberActor excited) && excited != null)
            {
                if (_reactionPreview == null || !_reactionPreview.IsKnown(_excitedId)) return excited;
                fallback = excited;
            }
            foreach (var fan in AudienceRosterSystem.Instance.Members)
            {
                if (!_presenter.TryGetActor(fan.Id, out AudienceMemberActor actor) || actor == null) continue;
                if (_reactionPreview == null || !_reactionPreview.IsKnown(fan.Id)) return actor;
                if (fallback == null) fallback = actor;
            }
            return fallback;
        }

        void UpdateInspectGate()
        {
            bool revealed = _inspectedId.IsValid ||
                             (_hoverController != null && _hoverController.RevealedActor != null);
            if (_inspectSeenFor < 0f)
            {
                if (revealed)
                {
                    _inspectSeenFor = 0f;
                    _dragGuide.SetCaption(Caption());
                }
                // 살펴보지 못하는 환경(입력 없음 등)에서 멈추지 않게 한참 뒤에는 넘어간다.
                else if (_phaseTimer >= PreviewUnlockFallbackSeconds * 2f) EnterPreview();
                return;
            }
            _inspectSeenFor += Time.unscaledDeltaTime;
            if (_inspectSeenFor >= _script.InspectSeenSeconds) EnterPreview();
        }

        // 4a. 표시가 있는 관객은 카드를 꾹 누르면 반응이 보인다. 직접 꾹 눌러 미리보기를 봐야 넘어간다.
        void EnterPreview()
        {
            SetPhase(Phase.Preview);
            _previewSeenFor = 0f;
            _heatedId = default;
            var roster = AudienceRosterSystem.Instance;
            // 표적 관객만 이 카드 한 장으로 달아오르게 몰입도를 맞춘다.
            foreach (var id in _spawned)
                roster.TrySetEngagement(id,
                    CalmValue(id.Equals(_targetId) ? _script.HeatTargetEngagement : _script.HeatOthersEngagement),
                    AudienceChangeReason.RuntimeCommand, out _);
            roster.SetMoodLock(_targetId, false);
            // The player has just met these fans. Contrast the same card on two real reactions.
            if (_reactionPreview != null)
            {
                _reactionPreview.MarkKnown(_targetId);
                var cards = CardSystem.Instance;
                var demo = FindCard(_script.PreviewCard);
                if (roster.TryGet(_targetId, out var main) && cards.TryPreviewAudienceReaction(demo, main, out var first))
                {
                    foreach (var fan in roster.Members)
                    {
                        if (!cards.TryPreviewAudienceReaction(demo, fan, out var other) ||
                            System.Math.Sign(first.Value) == System.Math.Sign(other.Value)) continue;
                        _reactionPreview.MarkKnown(fan.Id);
                        break;
                    }
                }
            }
            UseHand(_script.PreviewHand);
            Focus(true, TutorialOverlayUI.HudPart.None, FanActors(null));
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Preview, Caption(),
                cardId: _script.PreviewCard);
        }

        void UpdatePreviewGate()
        {
            var shown = _reactionPreview != null ? _reactionPreview.CurrentCard : null;
            if (shown != null && shown.Id == _script.PreviewCard && _reactionPreview.VisibleIconCount > 0)
                _previewSeenFor += Time.unscaledDeltaTime;
            bool released = shown == null;
            bool seen = _previewSeenFor >= _script.PreviewSeenSeconds || (_previewSeenFor > 0f && released);
            if (!seen && _phaseTimer < PreviewUnlockFallbackSeconds) return;
            // 직접 해 봤으면 건너뛴 플레이어용 첫 안내는 다시 띄우지 않는다.
            if (seen) Save.SetBool(AudienceReactionPreview.HoldHintSeenKey, true);
            EnterPreviewPlay();
        }

        // 4b. 세 얼굴의 뜻과 '짧게 누르면 낸다'. 이제 카드를 낸다.
        void EnterPreviewPlay()
        {
            SetPhase(Phase.PreviewPlay);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.PreviewPlay, Caption(),
                cardId: _script.PreviewCard);
        }

        // 5. 달아오른 관객 + 불꽃 카드. 주변을 어둡게 하고 그 관객만 밝힌다.
        void EnterFirstHeat()
        {
            SetPhase(Phase.FirstHeat);
            var roster = AudienceRosterSystem.Instance;
            AudienceId id = _heatedId.IsValid ? _heatedId : _targetId;
            // 밸런스가 바뀌어 한 장으로 달아오르지 않았다면 여기서 맞춰 둔다.
            if (roster.TryGet(id, out AudienceSnapshot fan) && fan.Stage != AudienceEngagementStage.Excited)
                roster.TrySetEngagement(id, roster.CalmUpperBound + HeatFallbackMargin, AudienceChangeReason.RuntimeCommand, out _);
            roster.SetMoodLock(id, true); // 이 단계 동안 신난 채로 둔다
            AudienceMemberActor actor = null;
            if (_presenter != null) _presenter.TryGetActor(id, out actor);
            UseHand(_script.HeatHand);
            overlay.SetHudLit(TutorialOverlayUI.HudPart.None);
            overlay.SetDim(true);
            overlay.Spotlight(actor);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Heat, Caption(), actor, _script.HeatCard);
        }

        // 6. 콤보를 채우면 피버. 콤보 게이지와 손패만 밝다.
        void EnterComboFever()
        {
            SetPhase(Phase.ComboFever);
            _stepPlays = 0;
            // 여기서부터는 실제 공연처럼 반응한다. 3단계에서 들어온 신난 관객만 끝까지 신난 채로 둔다.
            var roster = AudienceRosterSystem.Instance;
            foreach (var id in _spawned) roster.SetMoodLock(id, false);
            Focus(true, TutorialOverlayUI.HudPart.Combo, null);
            UseHand(_script.ComboHand);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Meter, Caption());
        }

        void StartScriptedFever()
        {
            if (FeverSystem.HasInstance) FeverSystem.Instance.ForceStart();
            if (_phase != Phase.FeverPlay) EnterFeverPlay(); // 피버 시스템이 없으면 그대로 진행
        }

        // 7. 피버 중엔 공연 카드로 득점. 정해진 장수를 낼 때까지 피버가 끝나지 않는다.
        void EnterFeverPlay()
        {
            SetPhase(Phase.FeverPlay);
            _stepPlays = 0;
            if (FeverSystem.HasInstance) FeverSystem.Instance.SetTutorialHold(true);
            UseHand(_script.FeverHand);
            Focus(false, TutorialOverlayUI.HudPart.Combo | TutorialOverlayUI.HudPart.Score, null);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Fever, Caption());
        }

        // 남은 장수는 꽉 찬 점, 낸 장수는 빈 고리.
        string FeverCaption()
        {
            var text = new System.Text.StringBuilder(L("*FEVER* 중엔 공연 카드로 득점!", "In *FEVER*, play music cards to score!"));
            text.Append('\n');
            for (int i = 0; i < _script.FeverPlays; i++) text.Append(i < _stepPlays ? "{ring}" : "{dot}");
            return text.ToString();
        }

        // 대본의 몰입도를 이 무대의 '차분' 구간 안으로 맞춘다.
        static float CalmValue(float engagement) =>
            Mathf.Min(engagement, AudienceRosterSystem.Instance.CalmUpperBound - 1f);

        int FeverInterval() =>
            FeverSystem.HasInstance && FeverSystem.Instance.Config != null
                ? Mathf.Max(1, FeverSystem.Instance.Config.FeverComboInterval)
                : 5;

        // ================ Stage 2 특별 관객 실습 ================

        // B5: 2스테이지 특별 관객 실습 전에 '이제 테두리 없이 옷을 읽는다'를 옷·카드 색 표와 함께 알려준다.
        void EnterGraduation()
        {
            SetPhase(Phase.Graduation);
            overlay.SetDim(false);
            overlay.Spotlight(null);
            ShowGraduationText();
        }

        void ShowGraduationText()
        {
            bool outlinesStay = AugmentRuntime.Current.RevealAudiencePreferences;
            overlay.ShowMessage(
                L("가장 많은 취향이 조명 색이 돼요", "The biggest fan group sets the lights"),
                outlinesStay
                    ? L("취향 간파로 테두리도 계속 보여요.\n조명과 같은 색 카드를 찾아보세요.",
                        "Preference Insight keeps the outlines on.\nLook for cards that match the lights.")
                    : L("이제 테두리 대신 옷차림을 보세요.\n한 명씩 궁금하면 마우스를 올려보세요.",
                        "Read the outfits without outlines.\nHover over a fan to check their taste."),
                true);
            overlay.ShowOutfitChart(true);
        }

        int _lightExample;
        void ShowLightExample(int index)
        {
            if (index >= 3)
            {
                BeginSpecialLessons();
                return;
            }
            _lightExample = index;
            _phaseTimer = 0f;
            var type = index == 0 ? CrowdPreference.Chill : index == 1 ? CrowdPreference.Singalong : CrowdPreference.Mosh;
            // Even columns keep the crown clear. Put the examples on both sides of the singer.
            SetRoster((type, middleEngagement), (type, middleEngagement),
                (index == 0 ? CrowdPreference.Mosh : CrowdPreference.Chill, middleEngagement),
                (type, middleEngagement));
            FindFirstObjectByType<StageLightController>()?.SetHeatStage(type.ToHeatStage(), true);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Caption, Caption());
        }

        void BeginSpecialLessons()
        {
            _specialLessonIndex = 0;
            if (!SpecialAudienceManager.HasInstance || SpecialAudienceManager.Instance.Config == null ||
                overlay == null || !FindSpecialLessonCards() || !PrepareSpecialLesson())
            {
                AbortSpecialLesson();
                return;
            }
            EnterSpecialUse();
        }

        bool PrepareSpecialLesson()
        {
            var manager = SpecialAudienceManager.Instance;
            var lesson = SpecialLessons[_specialLessonIndex];
            manager.StopSystem();
            switch (lesson.stage)
            {
                case HeatStage.Chill:
                    SetRoster((CrowdPreference.Chill, calmEngagement), (CrowdPreference.Chill, middleEngagement),
                        (CrowdPreference.Mosh, middleEngagement));
                    break;
                case HeatStage.Singalong:
                    SetRoster((CrowdPreference.Chill, middleEngagement), (CrowdPreference.Singalong, middleEngagement),
                        (CrowdPreference.Mosh, middleEngagement), (CrowdPreference.Singalong, excitedEngagement));
                    break;
                case HeatStage.Mosh:
                    SetRoster((CrowdPreference.Mosh, excitedEngagement), (CrowdPreference.Singalong, excitedEngagement),
                        (CrowdPreference.Mosh, middleEngagement));
                    break;
            }
            _scriptHand.Clear();
            _scriptHand.Add(_specialCards[_specialLessonIndex]);
            ApplyScriptHand();
            manager.ForceSpawn(lesson.stage);
            manager.SetTutorialHold(true);
            var target = SpecialAudience.CurrentDropTarget;
            return manager.HasActiveRequest && target != null && target.HitCollider != null;
        }

        void AbortSpecialLesson()
        {
            Debug.LogWarning("[Tutorial] 특별 관객 교육 연결을 확인하세요. 완료 기록 없이 본 공연을 시작합니다.");
            EndTutorial(markDone: false, restartRun: true);
        }

        // 저격 카드를 누르고 → 특별 관객을 클릭. 주변을 어둡게 하고 특별 관객만 밝힌다.
        void EnterSpecialUse()
        {
            SetPhase(Phase.SpecialUse);
            var lesson = SpecialLessons[_specialLessonIndex];
            overlay.HideAll();
            overlay.SetDim(true);
            var target = SpecialAudience.CurrentDropTarget;
            Transform fan = null;
            if (target != null) fan = target.FollowTarget != null ? target.FollowTarget : target.transform;
            overlay.SpotlightRoot(fan, PreferenceOf(lesson.stage));
            _dragGuide.ShowSpecial(overlay, Caption());
        }

        static CrowdPreference PreferenceOf(HeatStage stage) => stage switch
        {
            HeatStage.Singalong => CrowdPreference.Singalong,
            HeatStage.Mosh => CrowdPreference.Mosh,
            _ => CrowdPreference.Chill
        };

        // 효과는 '카드 이름 · 짧은 효과' 한 줄. 잠깐 보여 준 뒤 다음 요청으로 넘어간다.
        void EnterSpecialExplain()
        {
            SetPhase(Phase.SpecialExplain);
            overlay.SetDim(false);
            overlay.Spotlight(null);
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Caption, Caption());
        }

        static string EnglishSpecialEffect(HeatStage type) => type switch
        {
            HeatStage.Chill => "Revives cooled fans",
            HeatStage.Singalong => "Everyone gets into it",
            _ => "Excited fans → points"
        };

        void AdvanceSpecialLesson()
        {
            if (_specialLessonIndex == SpecialLessons.Length - 1)
            {
                EndTutorial(markDone: true, restartRun: true);
                return;
            }

            _specialLessonIndex++;
            if (PrepareSpecialLesson()) EnterSpecialUse();
            else AbortSpecialLesson();
        }

        [ContextMenu("Debug/Start Tutorial")]
        void DebugStart()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Tutorial] Play Mode 전용."); return; }
            StartTutorial();
        }

        [ContextMenu("Debug/Reset Tutorial Done Flag")]
        void DebugResetFlag()
        {
            Save.SetBool(TutorialDoneKey, false);
            Save.SetBool(SpecialTutorialDoneKey, false);
            Debug.Log("[Tutorial] 완료 기록을 지웠습니다. 다음 공연 시작 시 다시 뜹니다.");
        }
    }
}
