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

    /// <summary>Stage 1 teaches during the real show. Stage 2 owns an isolated three-request rehearsal.</summary>
    [DisallowMultipleComponent]
    public sealed class TutorialFlow : MonoBehaviour
    {
        static string L(string ko, string en) => GameLanguage.Pick(ko, en);
        enum Phase { Idle, FirstCard, CrowdResponse, BuildFever, FirstFever, SpecialIntro, SpecialUse, SpecialExplain }
        public const string TutorialDoneKey = "tutorial_done";
        public const string SpecialTutorialDoneKey = "tutorial_special_done";
        bool _specialLesson;
        int _specialLessonIndex;
        TutorialDragGuideUI _dragGuide;
        System.Func<int, bool> _previousUseFilter;
        System.Func<int, SpecialCardRequest, bool> _previousRequestFilter;
        [Header("연결")]
        [SerializeField, Tooltip("표시 담당. 비워두면 씬에서 찾는다")]
        TutorialOverlayUI overlay;

        [Header("실행")]
        [SerializeField, Tooltip("첫 공연 시작 시 자동 실행 (완료 기록이 있으면 안 뜬다)")]
        bool autoRunOnFirstPlay = true;

        [SerializeField, Tooltip("공연 시작 후 튜토리얼이 뜨기까지의 여유(초). 시스템 초기화 대기")]
        float startDelay = 0.6f;

        [SerializeField, Tooltip(
            "투어에서는 Stage 1 기본 교육과 Stage 2 특별 관객 교육만 실행한다")]
        bool skipDuringTourStage = true;

        [Header("관객 몰입도 프리셋 (0~100)")]
        [SerializeField, Tooltip("지루(Calm) 상태로 만들 값")] float calmEngagement = 16f;
        [SerializeField, Tooltip("튜토리얼 기본 관객 값. 하(Calm)이면서 경고 바 기준보다 높게 둔다")] float middleEngagement = 40f;
        [SerializeField, Tooltip("흥분(Excited) 상태로 만들 값")] float excitedEngagement = 88f;
        public static bool IsRunning { get; private set; }
        public static bool IsOutfitFocusActive => IsRunning &&
            (CurrentStepId == nameof(Phase.FirstCard) || CurrentStepId == nameof(Phase.CrowdResponse) || CurrentStepId == nameof(Phase.BuildFever));
        public static bool IsOpeningCardStep => IsRunning && CurrentStepId == nameof(Phase.FirstCard);
        public enum StepAction { None, Click, PlayCard, Inspect }
        public static StepAction CurrentAction { get; private set; }
        public static string CurrentStepId { get; private set; } = "Idle";
        public static event System.Action StepChanged;
        Phase _phase;
        float _phaseTimer;
        float _pendingStartAt = -1f;
        bool _hasStartedThisScene, _holdingOpening, _previousTimer, _previousDecay, _previousArrivals, _previousEngagement;
        bool _hoverHintShown;
        int _strongestReaction;
        AudienceId _reactedId;
        AudienceMemberActor _reactedActor;
        string _blockedHint = "";
        NearbyConcertCrisisDirector _crisis;
        bool _crisisWasEnabled;
        AudienceRosterPresenter _presenter;
        AudiencePreferenceHoverController _hoverController;
        void Awake()
        {
            if (overlay == null) overlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<CardResolved>(OnCardResolved);
            EventBus.Subscribe<FeverStateChanged>(OnFeverChanged);
            EventBus.Subscribe<AudienceCardReacted>(OnFanReacted);
            CardInput.UseBlocked += OnCardBlocked;

            if (overlay != null)
            {
                overlay.ContinueClicked += OnContinueClicked;
                overlay.SkipClicked += SkipTutorial;
            }
        }

        void OnDisable()
        {
            _pendingStartAt = -1f;
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<CardResolved>(OnCardResolved);
            EventBus.Unsubscribe<FeverStateChanged>(OnFeverChanged);
            EventBus.Unsubscribe<AudienceCardReacted>(OnFanReacted);
            CardInput.UseBlocked -= OnCardBlocked;

            if (overlay != null)
            {
                overlay.ContinueClicked -= OnContinueClicked;
                overlay.SkipClicked -= SkipTutorial;
            }

            if (IsRunning)
            {
                PlaytestMetrics.EndTutorial("abandoned");
                ReleaseControl(); // Disable 로도 훅이 남지 않게
            }
        }

        void Update()
        {
            if (_pendingStartAt >= 0f && Time.unscaledTime >= _pendingStartAt && GameManager.HasInstance && GameManager.Instance.IsPlaying)
            {
                _pendingStartAt = -1;
                StartTutorial();
            }
            if (!IsRunning || _specialLesson || !GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            _phaseTimer += Time.deltaTime;
            if (_phase == Phase.BuildFever)
            {
                if (_hoverController != null && _hoverController.RevealedActor != null)
                {
                    _hoverHintShown = true;
                    _dragGuide.Hide();
                }
                else if (!_hoverHintShown && _phaseTimer >= 5f)
                {
                    _hoverHintShown = true;
                    if (_reactedActor != null)
                        _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Inspect,
                            L("궁금하면 관객 위에 마우스를 올려보세요.", "Curious? Hover over a fan."), _reactedActor);
                }
                else if (_phaseTimer >= 9f) _dragGuide.Hide();
            }
        }
        public static bool SuppressForTests;

        [SerializeField, Tooltip("에디터·개발 빌드에서는 완료 기록과 상관없이 Stage 1/2의 해당 교육을 띄운다")]
        bool forceInDebugBuilds = true;

        /// <summary>
        /// Stage 1 기본 교육 / Stage 2 특별 관객 교육의 독립적인 완료 기록을 확인한다.
        /// 에디터·개발 빌드는 forceInDebugBuilds 로 항상. 투어 밖(Main 직접 실행)은 예전처럼 매번.
        /// </summary>
        /// <summary>이 씬의 첫 공연 시작 때 튜토리얼이 자동으로 뜨는지. 시작 연출 순서 판단용.</summary>
        public bool WillAutoRunOnStart =>
            autoRunOnFirstPlay && !SuppressForTests && !_hasStartedThisScene && ShouldAutoRunInTour();

        bool ShouldAutoRunInTour()
        {
            StageDefinition stage = StageRuntimeDirector.CurrentStage;
            if (stage == null) return true; // 투어가 아니다
            if (stage.StageId != "stage_01" && stage.StageId != "stage_02") return false;

            bool force = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            force = forceInDebugBuilds;
#endif
            return !skipDuringTourStage || force || !Save.GetBool(
                stage.StageId == "stage_02" ? SpecialTutorialDoneKey : TutorialDoneKey, false);
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready || e.Current == GameState.GameOver)
            {
                _pendingStartAt = -1;
                if (IsRunning) EndTutorial(_phase == Phase.FirstFever, false);
            }
            else if (e.Previous == GameState.Ready && e.Current == GameState.Playing && WillAutoRunOnStart)
                _pendingStartAt = Time.unscaledTime + (StageRuntimeDirector.CurrentStage?.StageId == "stage_02" ? startDelay : 0f);
        }

        public void StartTutorial() => StartGuide(false);

        void StartGuide(bool cardAlreadyPlayed)
        {
            if (IsRunning || overlay == null || !GameManager.HasInstance || !GameManager.Instance.IsPlaying ||
                !AudienceRosterSystem.HasInstance || !AudienceRosterSystem.Instance.IsConfigured) return;
            _pendingStartAt = -1;
            _specialLesson = StageRuntimeDirector.CurrentStage?.StageId == "stage_02";
            IsRunning = true;
            _hasStartedThisScene = true;
            _hoverHintShown = false;
            if (!cardAlreadyPlayed) { _strongestReaction = int.MinValue; _reactedId = default; }
            _reactedActor = null;
            _presenter = FindFirstObjectByType<AudienceRosterPresenter>();
            _hoverController = FindFirstObjectByType<AudiencePreferenceHoverController>();
            if (_dragGuide == null) _dragGuide = overlay.gameObject.GetComponent<TutorialDragGuideUI>() ??
                overlay.gameObject.AddComponent<TutorialDragGuideUI>();
            PlaytestMetrics.StartTutorial(_specialLesson ? "stage_02" : "stage_01");
            EventBus.Raise(new TutorialPlaybackChanged(true));
            overlay.SetSkipVisible(true);
            if (_specialLesson) { TakeControl(); EnterSpecialIntro(); return; }
            overlay.HideAll();
            overlay.SetSkipVisible(true);
            SetPhase(Phase.FirstCard);
            if (cardAlreadyPlayed) return;
            HoldOpening();
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.FirstCard,
                L("카드를 톡! 또는 위로 드래그", "Tap a card or drag it up."));
        }

        void HoldOpening()
        {
            var roster = AudienceRosterSystem.Instance;
            _previousTimer = PerformanceTimer.IsPaused;
            _previousDecay = Hype.IsDecayPaused;
            _previousArrivals = roster.SuppressNaturalArrivals;
            _previousEngagement = roster.SuppressEngagementDecay;
            _holdingOpening = true;
            PerformanceTimer.SetPaused(true);
            Hype.SetDecayPaused(true);
            roster.SuppressNaturalArrivals = roster.SuppressEngagementDecay = true;
            // The first hand is the lesson: any performance card should elicit real applause.
            // Keep good cards and utility cards, and never alter the roster or the judgement.
            if (!CardSystem.HasInstance || roster.Count == 0) return;
            var cards = CardSystem.Instance;
            if (cards.Config == null || cards.HandCount == 0) return;
            var openers = new List<CardDefinition>();
            foreach (var entry in cards.Config.CardPool)
            {
                if (entry == null || !entry.IsUsable || entry.Prefab.Role != CardRole.Normal) continue;
                int score = TutorialDragGuideUI.OpeningResponse(entry.Prefab);
                if (score > 0 && !openers.Contains(entry.Prefab)) openers.Add(entry.Prefab);
            }
            if (openers.Count == 0) return;
            var opening = new List<CardDefinition>(cards.Hand);
            int replaced = 0;
            bool hasPerformance = false;
            for (int i = 0; i < opening.Count; i++)
            {
                if (opening[i] == null || opening[i].Role == CardRole.Utility) continue;
                hasPerformance = true;
                if (TutorialDragGuideUI.OpeningResponse(opening[i]) <= 0)
                    opening[i] = openers[replaced++ % openers.Count];
            }
            if (!hasPerformance) { opening[0] = openers[0]; replaced++; }
            if (replaced > 0) cards.SetHand(opening);
        }

        void ReleaseOpening()
        {
            if (!_holdingOpening) return;
            _holdingOpening = false;
            PerformanceTimer.SetPaused(_previousTimer);
            Hype.SetDecayPaused(_previousDecay);
            if (!AudienceRosterSystem.HasInstance) return;
            AudienceRosterSystem.Instance.SuppressNaturalArrivals = _previousArrivals;
            AudienceRosterSystem.Instance.SuppressEngagementDecay = _previousEngagement;
        }

        public void SkipTutorial() => EndTutorial(true, _specialLesson, true);
        void TakeControl()
        {
            var roster = AudienceRosterSystem.Instance;
            roster.SuppressNaturalArrivals = true;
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

            _presenter = FindFirstObjectByType<AudienceRosterPresenter>();
            _hoverController = FindFirstObjectByType<AudiencePreferenceHoverController>();

            roster.SuppressEngagementDecay = true;

            _previousUseFilter = CardInput.UseFilter;
            _previousRequestFilter = CardInput.RequestFilter;
            CardInput.UseFilter = FilterCard;
            CardInput.RequestFilter = FilterRequest;

            overlay?.SetSkipVisible(true);
        }

        void ReleaseControl()
        {
            ReleaseOpening();
            IsRunning = false;
            if (_specialLesson)
            {
                if (AudienceRosterSystem.HasInstance)
                {
                    AudienceRosterSystem.Instance.SuppressNaturalArrivals = false;
                    AudienceRosterSystem.Instance.SuppressEngagementDecay = false;
                }
                Hype.SetDecayPaused(false);
                PerformanceTimer.SetPaused(false);
                if (_crisis != null) _crisis.enabled = _crisisWasEnabled;
                if (SpecialAudienceManager.HasInstance) SpecialAudienceManager.Instance.StopSystem();
                if (FeverSystem.HasInstance)
                {
                    FeverSystem.Instance.CancelFever();
                    FeverSystem.Instance.SetAutomaticTriggerEnabled(true);
                }
                if (CardInput.UseFilter == FilterCard) CardInput.UseFilter = _previousUseFilter;
                if (CardInput.RequestFilter == FilterRequest) CardInput.RequestFilter = _previousRequestFilter;
            }
            _dragGuide?.Hide();
            overlay?.SetSpecialLessonLayout(false);
            overlay?.HideAll();
            overlay?.SetSkipVisible(false);
            SetPhase(Phase.Idle);
            EventBus.Raise(new TutorialPlaybackChanged(false));
        }
        void EndTutorial(bool markDone, bool restartRun, bool skipped = false)
        {
            if (!IsRunning) return;
            PlaytestMetrics.EndTutorial(skipped ? "skipped" : markDone ? "completed" : "abandoned");
            _pendingStartAt = -1f;
            _phase = Phase.Idle;
            ReleaseControl();

            // 완료(끝까지 보거나 건너뜀)를 기록해 두면 투어 첫 스테이지에서 다시 뜨지 않는다 (에디터·개발 빌드는 forceInDebugBuilds 로 항상)
            if (markDone) Save.SetBool(_specialLesson ? SpecialTutorialDoneKey : TutorialDoneKey, true);

            if (_specialLesson && restartRun && GameManager.HasInstance && GameManager.Instance.IsPlaying)
            {
                // Ready 이벤트에서 덱·관객·콤보 자원·공연 결과 집계를 초기화하고,
                // Playing 이벤트에서 타이머·호응도·공연 시스템을 새로 시작한다.
                GameManager.Instance.ResetGame();
                // 미뤄 둔 증강 시작 연출이 있으면 연출이 끝난 뒤 그쪽이 공연을 시작한다.
                if (!PerformanceIntroDirector.TryRunAfterTutorial())
                    GameManager.Instance.StartGame();
            }
        }

        // ---------------- 관객 구성 헬퍼 ----------------

        readonly List<AudienceId> _spawned = new List<AudienceId>();

        static readonly (HeatStage stage, string cardId, string cardName, string effect)[] SpecialLessons =
        {
            (HeatStage.Chill, "response_call", "호응 유도",
                "몰입도가 낮은 관객을 회복시켜요. 관심이 식은 관객이 많을수록 점수가 커져요."),
            (HeatStage.Singalong, "pass_mic", "마이크 넘기기",
                "모든 관객의 몰입도를 높여요. 관객이 많이 모였을수록 점수가 커져요."),
            (HeatStage.Mosh, "open_mosh_pit", "모쉬핏 열어!",
                "이미 신난 관객의 열기를 점수로 바꿔요. 몰입도를 더 올리는 카드는 아니에요.")
        };
        readonly CardDefinition[] _specialCards = new CardDefinition[SpecialLessons.Length];

        bool FindSpecialLessonCards()
        {
            if (!CardSystem.HasInstance) return false;
            var config = CardSystem.Instance.Config;
            var catalog = CardCatalog.LoadDefault();
            for (int i = 0; i < SpecialLessons.Length; i++)
            {
                var lesson = SpecialLessons[i];
                CardDefinition card = null;
                if (config != null)
                {
                    foreach (var entry in config.CardPool)
                    {
                        if (entry == null || !entry.IsUsable || entry.Prefab.Id != lesson.cardId) continue;
                        card = entry.Prefab;
                        break;
                    }
                }
                // 카드가 실제 투어 덱에 없어도 연습 손패로만 빌려 쓴다.
                if (card == null && catalog != null) catalog.TryGetCard(lesson.cardId, out card);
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
            var card = CardSystem.HasInstance ? CardSystem.Instance.GetCard(index) : null;
            return _phase == Phase.SpecialUse && card != null && card.Id == SpecialLessons[_specialLessonIndex].cardId;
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

        void OnCardBlocked(int handIndex)
        {
            if (IsRunning) PlaytestMetrics.RecordTutorialBlock();
            if (!IsRunning || string.IsNullOrEmpty(_blockedHint)) return;
            if (CurrentAction == StepAction.Click) return; // 이전 단계의 카드 힌트가 클릭 화면에 섞이지 않게
            overlay?.FlashSub(_blockedHint);
        }

        void OnContinueClicked()
        {
            if (!IsRunning || !_specialLesson) return;
            if (_phase == Phase.SpecialIntro) EnterSpecialUse();
            else if (_phase == Phase.SpecialExplain) AdvanceSpecialLesson();
        }

        void OnFanReacted(AudienceCardReacted e)
        {
            if ((!IsRunning || _phase != Phase.FirstCard) && _pendingStartAt < 0) return;
            if (_reactedId.IsValid && e.ReactionValue <= _strongestReaction) return;
            _strongestReaction = e.ReactionValue;
            _reactedId = e.Current.Id;
        }

        void OnCardResolved(CardResolved e)
        {
            if (!IsRunning && _pendingStartAt >= 0 && StageRuntimeDirector.CurrentStage?.StageId != "stage_02")
                StartGuide(true);
            if (!IsRunning) return;
            if (_phase == Phase.FirstCard)
            {
                ReleaseOpening();
                // Drawing or rerolling is a valid first input, but doesn't make a fan cheer.
                if (e.Role == CardRole.Utility)
                {
                    _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.FirstCard,
                        L("이제 연주 카드를 내보세요.", "Now play a music card."));
                    return;
                }
                SetPhase(Phase.CrowdResponse);
                if (_presenter != null)
                {
                    if (_reactedId.IsValid) _presenter.TryGetActor(_reactedId, out _reactedActor);
                }
                _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Response,
                    L("취향과 기분에 따라 반응이 달라요.", "Different fans, different moods, different reactions."), _reactedActor);
            }
            else if (_phase == Phase.CrowdResponse) EnterBuildFever();
            else if (_phase == Phase.SpecialUse)
            {
                if (e.IsSpecialHit && e.CardId == SpecialLessons[_specialLessonIndex].cardId) EnterSpecialExplain();
                else
                {
                    CardSystem.Instance.SetHand(new[] { _specialCards[_specialLessonIndex] });
                    overlay?.FlashSub(_blockedHint);
                }
            }
        }

        void EnterBuildFever()
        {
            SetPhase(Phase.BuildFever);
            int n = FeverInterval();
            _dragGuide.ShowCue(overlay, TutorialDragGuideUI.Cue.Meter,
                L($"좋은 호응 {n}번 연속이면 피버!", $"Chain {n} good reactions for Fever!"));
        }

        void OnFeverChanged(FeverStateChanged e)
        {
            if (!IsRunning || _specialLesson) return;
            if (e.IsActive && _phase != Phase.FirstFever)
            {
                SetPhase(Phase.FirstFever);
                // The live Fever HUD takes over. Never cancel the Fever, refill the hand or restart the clock.
                EndTutorial(true, false);
                _dragGuide?.ShowCue(overlay, TutorialDragGuideUI.Cue.Fever,
                    L("FEVER! 마음껏 연주하세요!", "FEVER! Play away!"));
            }
        }

        void SetPhase(Phase phase)
        {
            _dragGuide?.Hide();
            _phase = phase;
            _phaseTimer = 0f;
            var next = !IsRunning || phase == Phase.Idle ? StepAction.None :
                phase == Phase.SpecialIntro || phase == Phase.SpecialExplain ? StepAction.Click : StepAction.PlayCard;
            string id = IsRunning ? phase.ToString() : "Idle";
            if (id == CurrentStepId && next == CurrentAction) return;
            CurrentAction = next;
            CurrentStepId = id;
            StepChanged?.Invoke();
        }

        void EnterSpecialIntro()
        {
            SetPhase(Phase.SpecialIntro);
            _specialLessonIndex = 0;
            if (FeverSystem.HasInstance) FeverSystem.Instance.CancelFever();
            if (!SpecialAudienceManager.HasInstance || SpecialAudienceManager.Instance.Config == null ||
                overlay == null || !FindSpecialLessonCards() || !PrepareSpecialLesson())
            {
                AbortSpecialLesson();
                return;
            }

            overlay.SetSpecialLessonLayout(true);
            overlay.SetDim(false);
            overlay.Spotlight(null);
            overlay.ShowMessage(
                L("특별 관객의 요청에 응답해 보세요.", "Answer a special fan's request."),
                L("요청 아이콘과 같은 SPECIAL 카드를 관객에게 전달해 세 가지 효과를 익혀요.",
                  "Drop a matching SPECIAL card on the fan to learn all three effects."),
                true);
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
                    SetRoster((CrowdPreference.Mosh, excitedEngagement), (CrowdPreference.Singalong, excitedEngagement));
                    break;
            }
            CardSystem.Instance.SetHand(new[] { _specialCards[_specialLessonIndex] });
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

        void EnterSpecialUse()
        {
            SetPhase(Phase.SpecialUse);
            var lesson = SpecialLessons[_specialLessonIndex];
            _blockedHint = L("카드와 관객을 차례로 클릭하거나, 관객에게 끌어다 놓으세요.", "Tap the card, then the marked fan, or drag it onto them.");
            string cardName = L(lesson.cardName, EnglishSpecialName(lesson.stage));
            overlay.ShowMessage(
                $"{_specialLessonIndex + 1}/{SpecialLessons.Length}  {cardName}",
                L($"{lesson.stage.ToString().ToUpperInvariant()} 관객에게 전달하세요. 클릭 두 번 또는 드래그!",
                  $"Tap the card then the {lesson.stage.ToString().ToUpperInvariant()} fan, or drag to them."),
                false);
            if (_dragGuide == null) _dragGuide = overlay.gameObject.AddComponent<TutorialDragGuideUI>();
            _dragGuide.ShowSpecial(overlay, _specialLessonIndex == 0);
        }

        void EnterSpecialExplain()
        {
            SetPhase(Phase.SpecialExplain);
            var lesson = SpecialLessons[_specialLessonIndex];
            bool last = _specialLessonIndex == SpecialLessons.Length - 1;
            overlay?.ShowMessage(
                L($"성공! {lesson.cardName}", $"Nice! {EnglishSpecialName(lesson.stage)}"),
                L(lesson.effect, EnglishSpecialEffect(lesson.stage)) + (last ?
                    L("\n본 공연에서는 요청 게이지가 끝나기 전에 전달하세요.", "\nIn a real show, answer before the request expires.") : ""),
                true);
        }

        static string EnglishSpecialName(HeatStage type) => type switch
        {
            HeatStage.Chill => "Get a Response",
            HeatStage.Singalong => "Pass the Mic",
            _ => "Open the Mosh Pit!"
        };

        static string EnglishSpecialEffect(HeatStage type) => type switch
        {
            HeatStage.Chill => "Revives disengaged fans. The more fans are losing interest, the more it scores.",
            HeatStage.Singalong => "Raises everyone's engagement. Scores more with a bigger crowd.",
            _ => "Turns the energy of excited fans into points. It doesn't raise engagement further."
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

        int FeverInterval() =>
            FeverSystem.HasInstance && FeverSystem.Instance.Config != null
                ? Mathf.Max(1, FeverSystem.Instance.Config.FeverComboInterval)
                : 5;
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
