using System;
using GameJamKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 아트 화면이 준비되기 전 전체 투어 루프를 검증하기 위한 런타임 임시 UI.
    /// TourRunManager의 상태를 표시하고 버튼 입력만 전달한다.
    ///
    /// 맵 화면은 두 구현이 있다 (JWY_2 병합 시점 기준):
    ///   - TourMapView  : TourHub 씬에 게임오브젝트로 배치된 맵 (Tools/Tour/Setup Tour Map Scene). 노드·버스를 씬에서 편집
    ///   - TourMapScreen: mapArt 로 런타임 생성하는 Figma 맵 (증강 담당). 보유 증강 확인 버튼 포함
    /// preferSceneTourMap 이 켜져 있고 씬에 TourMapView 가 있으면 전자를, 아니면 후자를 쓴다.
    /// 대화(Dialogue)는 어느 쪽이든 DialoguePanel 이 맵 위에 블러로 뜬다.
    /// </summary>
    public sealed class TourPrototypeUI : MonoBehaviour
    {
        const string MainSceneName = "Main";

        [Header("Figma Tour Map (TourMapScreen)")]
        [SerializeField] private TourMapArt mapArt = new TourMapArt();

        [Header("Scene Tour Map (TourMapView)")]
        [SerializeField, Tooltip("씬에 배치된 TourMapView 가 있으면 그것을 맵 화면으로 쓴다. 끄면 항상 TourMapScreen")]
        private bool preferSceneTourMap = true;

        Text _titleText;
        Text _phaseText;
        Text _bodyText;
        RectTransform _mainPanel;
        RectTransform _buttonRoot;
        TourRunManager _manager;
        AugmentSelectionPopup _augmentPopup;
        AugmentSelectionCoordinator _augmentCoordinator;
        Image _background;
        TourMapView _mapView;
        TourMapScreen _mapScreen;
        Button _mapOwnedButton;
        Button _guideEntry, _bandEntry;
        bool _dialoguePlaying;
        string _travelKey = string.Empty;

        // 엔딩: 판정 → 엔딩 대사 1회 → 결말 요약(총점·랭크·가장 호응한 관객·이름 기록)
        bool _endingPlaying;
        string _endingShownFor = string.Empty;
        TourEndingVerdict _verdict;
        TourEndingSummaryView _endingSummary;
        TourEndingSummaryView.RankingStatus _rankingStatus;
        bool _resetEndingName;

        bool UsingSceneMap => _mapView != null;
        const string MenuBgmId = "tour_menu_jungle_trip";

        void Awake()
        {
            TourPrototypeUIFactory.EnsureEventSystem();
            BuildUI();
        }

        void OnEnable()
        {
            Bgm.StopPerformance();
            _manager = TourRunManager.Instance;
            if (_manager != null)
            {
                var acquisition = _manager.GetComponent<DeckAcquisitionFeedback>();
                if (acquisition == null) acquisition = _manager.gameObject.AddComponent<DeckAcquisitionFeedback>();
                // 기존 증강 화면의 글꼴을 사용한다. 우용의 데이터/적용 계약은 변경하지 않는다.
                var label = _augmentPopup != null ? _augmentPopup.GetComponentInChildren<Text>(true) : _bodyText;
                if (label != null) acquisition.ConfigureFont(label.font);
            }
            if (_manager != null) _manager.StateChanged += Refresh;
            _augmentCoordinator?.Bind(_manager);
            Refresh();
        }

        void OnDisable()
        {
            StopMenuBgm();
            if (_manager != null) _manager.StateChanged -= Refresh;
            _augmentCoordinator?.Unbind();
            if (_augmentPopup != null) _augmentPopup.HideOwnedModal();
            if (_mapOwnedButton != null) _mapOwnedButton.gameObject.SetActive(false);
            if (_guideEntry != null) _guideEntry.gameObject.SetActive(false);
            if (_bandEntry != null) _bandEntry.gameObject.SetActive(false);
            if (_mapScreen != null) _mapScreen.Hide();
            if (_mapView != null) _mapView.Hide();
            if (_endingSummary != null) _endingSummary.Hide();
        }

        void OnDestroy()
        {
            if (_mapOwnedButton != null)
            {
                _mapOwnedButton.onClick.RemoveListener(ShowOwnedAugments);
                Destroy(_mapOwnedButton.gameObject);
            }
            if (_mapScreen != null)
                _mapScreen.OwnedAugmentsRequested -= ShowOwnedAugments;
            if (_endingSummary != null) Destroy(_endingSummary.gameObject);
            _augmentCoordinator?.Dispose();
            if (_mapView != null)
            {
                _mapView.NodeSelected -= OnMapNodeSelected;
                _mapView.ReturnToTitleRequested -= ReturnToTitle;
            }
        }

        void BuildUI()
        {
            Canvas canvas = TourPrototypeUIFactory.CreateCanvas("TourPrototypeCanvas", 100);
            _background = TourPrototypeUIFactory.CreateFullscreenImage(
                canvas.transform,
                new Color32(0x16, 0x12, 0x1C, 0xFF));
            _guideEntry = PerformanceFieldGuide.MakeEntry(canvas.transform, CompendiumOrigin.TourMap);
            ((RectTransform)_guideEntry.transform).anchoredPosition = new Vector2(242, 28);
            _guideEntry.gameObject.SetActive(false);
            _bandEntry = PerformanceFieldGuide.MakeMenuButton(canvas.transform,
                GameLanguage.Pick("밴드 명성", "Band status"), () => BandStatusView.Show(_manager.CurrentRun, false),
                new Vector2(460, 28), 224);
            _bandEntry.name = "OpenBandStatus";
            RoadKit.Menu(_bandEntry,"crown");
            _bandEntry.gameObject.SetActive(false);

            // 씬 배치 맵 (Tools/Tour/Setup Tour Map Scene). 없으면 아래 TourMapScreen 을 쓴다
            if (preferSceneTourMap)
                _mapView = FindFirstObjectByType<TourMapView>(FindObjectsInactive.Include);
            if (_mapView != null)
            {
                _mapView.NodeSelected += OnMapNodeSelected;
                _mapView.ReturnToTitleRequested += ReturnToTitle;
                _mapView.Hide();
            }

            RectTransform panel = TourPrototypeUIFactory.CreatePanel(
                canvas.transform,
                "TourPanel",
                new Vector2(1120f, 820f),
                Vector2.zero,
                new Color32(0x2E, 0x22, 0x2F, 0xF8));
            _mainPanel = panel;

            _titleText = TourPrototypeUIFactory.CreateText(
                panel,
                "Title",
                44,
                TextAnchor.MiddleCenter,
                new Color32(0xF9, 0xC2, 0x2B, 0xFF));
            TourPrototypeUIFactory.SetRect(_titleText.rectTransform, new Vector2(0f, 335f), new Vector2(980f, 80f));

            _phaseText = TourPrototypeUIFactory.CreateText(
                panel,
                "Phase",
                22,
                TextAnchor.MiddleCenter,
                new Color32(0x9B, 0xAB, 0xB2, 0xFF));
            TourPrototypeUIFactory.SetRect(_phaseText.rectTransform, new Vector2(0f, 282f), new Vector2(980f, 42f));

            _bodyText = TourPrototypeUIFactory.CreateText(
                panel,
                "Body",
                26,
                TextAnchor.MiddleCenter,
                Color.white);
            _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            TourPrototypeUIFactory.SetRect(_bodyText.rectTransform, new Vector2(0f, 190f), new Vector2(940f, 130f));

            var buttonRootObject = new GameObject("Buttons", typeof(RectTransform), typeof(VerticalLayoutGroup));
            _buttonRoot = buttonRootObject.GetComponent<RectTransform>();
            _buttonRoot.SetParent(panel, false);
            TourPrototypeUIFactory.SetRect(_buttonRoot, new Vector2(0f, -100f), new Vector2(900f, 430f));

            VerticalLayoutGroup layout = buttonRootObject.GetComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 12f;
            layout.padding = new RectOffset(40, 40, 10, 10);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            _augmentPopup = PrototypeAugmentSelectionUIFactory.Create(canvas.transform);
            _augmentPopup.SetOwnedModalHost(canvas.transform);
            _augmentCoordinator = new AugmentSelectionCoordinator(_augmentPopup);

            if (UsingSceneMap)
            {
                _mapOwnedButton = _augmentPopup.CreateOwnedListButton(canvas.transform);
                if (_mapOwnedButton != null)
                    _mapOwnedButton.onClick.AddListener(ShowOwnedAugments);
            }

            // 씬 맵을 쓰지 않을 때만 Figma 맵 화면을 만든다 (두 지도가 겹치지 않게)
            if (!UsingSceneMap)
            {
                _mapScreen = TourMapScreen.Create(canvas.transform, mapArt);
                _mapScreen.OwnedAugmentsRequested += ShowOwnedAugments;
                _mapScreen.transform.SetSiblingIndex(1);
            }
        }

        void Refresh()
        {
            CancelStageDialogueIfLeft();
            _augmentPopup?.Hide();
            ClearButtons();
            RefreshMapOwnedButton();

            if (_manager == null || _manager.CurrentRun == null)
            {
                StopMenuBgm();
                if (_endingSummary != null) _endingSummary.Hide();
                _mapScreen?.Hide();
                _mapView?.Hide();
                if (_background != null) _background.enabled = true;
                if (_mainPanel != null) _mainPanel.gameObject.SetActive(true);
                SetHeader("NO ACTIVE TOUR", "NO RUN");
                _bodyText.text = "Start a new tour from the Title scene.";
                AddButton("RETURN TO TITLE", ReturnToTitle);
                return;
            }

            TourRunState run = _manager.CurrentRun;
            bool menuMusic = run.phase == RunPhase.Map || run.phase == RunPhase.Travel ||
                run.phase == RunPhase.Dialogue || run.phase == RunPhase.Reward;
            if (menuMusic)
            {
                if (Bgm.Current != MenuBgmId && AudioManager.HasInstance &&
                    AudioManager.Instance.Library?.Find(MenuBgmId) != null)
                    Bgm.Play(MenuBgmId, 0.45f);
            }
            else StopMenuBgm();
            if (run.phase == RunPhase.Map || run.phase == RunPhase.Travel || run.phase == RunPhase.Dialogue)
                TourPerformanceWarmupAsset.Begin();

            if (_endingSummary != null && run.phase != RunPhase.Completed && run.phase != RunPhase.Failed)
                _endingSummary.Hide();

            // Performance는 중간 화면이 아니라 Main 로딩 상태다. 맵은 페이드 아래에
            // 유지하고 임시 패널을 숨겨, 비동기 씬 전환 중 준비 화면이 번쩍이지 않게 한다.
            if (run.phase == RunPhase.Performance)
            {
                if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                if (_background != null) _background.enabled = false;
                EnterPerformance();
                return;
            }

            if (UsingSceneMap)
            {
                if (UpdateSceneMap(run)) return;
            }
            else
            {
                if (run.phase == RunPhase.Map || run.phase == RunPhase.Travel)
                {
                    if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                    _mapScreen?.Show(_manager, run);
                    return;
                }

                _mapScreen?.Hide();
            }

            if (_mainPanel != null) _mainPanel.gameObject.SetActive(true);

            switch (run.phase)
            {
                case RunPhase.Map:
                    ShowMap(run); // 맵 화면이 하나도 없을 때의 버튼 목록 폴백
                    break;
                case RunPhase.Travel:
                    _manager.CompleteTravel(); // 맵 화면이 없으면 이동 연출 없이 바로 다음 노드를 연다
                    break;
                case RunPhase.Dialogue:
                    ShowDialogue();
                    break;
                case RunPhase.Result:
                    ShowResultFallback(run);
                    break;
                case RunPhase.Reward:
                    ShowReward();
                    break;
                case RunPhase.Completed:
                    ShowCompleted(run);
                    break;
                case RunPhase.Failed:
                    ShowFailed(run);
                    break;
            }
        }

        // 노드를 누른 뒤 도착 연출이 끝날 때까지도 Map 단계이므로 IsBusy를 함께 확인한다.
        void LateUpdate()
        {
            RefreshMapOwnedButton();
            if (_guideEntry == null) return;
            var phase = _manager?.CurrentRun?.phase;
            bool visible = (phase == RunPhase.Map || phase == RunPhase.Travel) &&
                (_augmentPopup == null || !_augmentPopup.IsOwnedModalOpen) &&
                !CompendiumState.IsOpen && !SceneLoader.IsLoading && !(UIManager.HasInstance && UIManager.Instance.AnyPopupOpen);
            visible &= !BandStatusView.BlocksMap;
            if (_bandEntry.gameObject.activeSelf != visible)
            {
                _bandEntry.gameObject.SetActive(visible);
                if (visible) _bandEntry.transform.SetAsLastSibling();
            }
            if (_guideEntry.gameObject.activeSelf != visible)
            {
                _guideEntry.gameObject.SetActive(visible);
                if (visible) _guideEntry.transform.SetAsLastSibling();
            }
            bool ready = visible && phase == RunPhase.Map && (_mapView == null || !_mapView.IsBusy);
            _guideEntry.interactable = _bandEntry.interactable = ready;
            if (!ready) return;
            if (PerformanceFieldGuide.EscapePressed && CompendiumState.LastToggleFrame != Time.frameCount)
                PerformanceFieldGuide.Open(CompendiumOrigin.TourMap);
        }

        static void StopMenuBgm()
        {
            if (Bgm.Current == MenuBgmId) Bgm.Stop(0.35f);
        }

        void RefreshMapOwnedButton()
        {
            if (_mapOwnedButton == null) return;
            TourRunState run = _manager == null ? null : _manager.CurrentRun;
            bool visible = run != null && (run.phase == RunPhase.Map || run.phase == RunPhase.Travel);
            if (_mapOwnedButton.gameObject.activeSelf != visible)
                _mapOwnedButton.gameObject.SetActive(visible);

            bool interactable = visible && run.phase == RunPhase.Map && _mapView != null && !_mapView.IsBusy;
            if (_mapOwnedButton.interactable != interactable)
                _mapOwnedButton.interactable = interactable;
        }

        /// <summary>
        /// 씬 배치 맵(TourMapView)의 표시. Map·Travel·Dialogue 단계에만 보인다 (대화창은 맵 위에 블러로 뜬다).
        /// Map·Travel 은 여기서 화면을 끝내므로 true 를 돌려주고, 나머지는 임시 패널 쪽으로 넘긴다.
        /// </summary>
        bool UpdateSceneMap(TourRunState run)
        {
            bool showMap = run.phase == RunPhase.Map || run.phase == RunPhase.Travel || run.phase == RunPhase.Dialogue;
            if (_background != null) _background.enabled = !showMap;

            if (!showMap)
            {
                _travelKey = string.Empty;
                _mapView.Hide();
                return false;
            }

            if (run.phase == RunPhase.Travel)
            {
                // 증강 선택 뒤 자동 이동: 버스가 다음 노드로 가면 CompleteTravel → Map
                string key = $"{run.travelFromNodeId}->{run.travelToNodeId}";
                if (_travelKey != key)
                {
                    _travelKey = key;
                    if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                    _mapView.Show(run, _manager);
                    _mapView.PlayTravel(run, () => _manager.CompleteTravel());
                }
                return true;
            }

            _travelKey = string.Empty;
            if (run.phase == RunPhase.Map)
            {
                if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                _mapView.Show(run, _manager);
                return true;
            }

            // Dialogue: 맵은 그대로 두고(이미 켜져 있으면 다시 그리지 않는다) 대화창만 위에 띄운다
            if (!_mapView.gameObject.activeSelf) _mapView.Show(run, _manager);
            return false;
        }

        void OnMapNodeSelected(string nodeId)
        {
            if (_manager == null) return;
            _manager.SelectNode(nodeId);
        }

        void ShowMap(TourRunState run)
        {
            SetHeader("TOUR MAP", run.phase.ToString());
            _bodyText.text = "Select the next available performance.";

            for (int i = 0; i < run.map.nodes.Count; i++)
            {
                RunNodeState node = run.map.nodes[i];
                StageDefinition stage = _manager.FindStageDefinition(node.stageId);
                string displayName = stage == null ? node.stageId : stage.DisplayName;
                string prefix = node.nodeType == RunNodeType.ElitePerformance ? "ELITE" : $"STAGE {i + 1}";
                string label = $"{prefix}  ·  {displayName}  [{node.status}]";
                string selectedNodeId = node.nodeId;
                Button button = AddButton(label, () => _manager.SelectNode(selectedNodeId));
                button.interactable = node.status == RunNodeStatus.Available;
                if (!button.interactable)
                    button.GetComponent<Image>().color = new Color32(0x3E, 0x35, 0x46, 0xFF);
            }

            AddButton("ABANDON TOUR", ReturnToTitle, danger: true);
        }

        void ShowDialogue()
        {
            StageDefinition stage = _manager.CurrentStageDefinition;
            string displayName = stage == null ? "UNKNOWN STAGE" : stage.DisplayName;
            string dialogueId = stage == null ? "" : stage.PreDialogueId;

            // 실제 대화 시퀀스(DialogueCatalog)가 있으면 대화창으로 진행한다.
            if (!_dialoguePlaying && TryPlayStageDialogue(stage))
            {
                if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                return;
            }

            // 시퀀스가 없을 때의 임시 폴백 (Tools/Dialogue/Setup Dialogue Data 실행 전)
            SetHeader(displayName, RunPhase.Dialogue.ToString());
            _bodyText.text =
                $"The band arrives at {displayName}.\n" +
                $"Temporary dialogue: {dialogueId}";
            AddButton("CONTINUE TO PERFORMANCE", StartSelectedPerformance);
        }

        bool TryPlayStageDialogue(StageDefinition stage)
        {
            if (stage == null) return false;

            var context = new DialoguePresentationContext
            {
                venueName = stage.DisplayName,
                confirmLabel = GameLanguage.Pick("공연 시작", "Start Show"),
            };

            if (StageVisualCatalog.TryResolve(stage.StageId, out StageVisualEntry visual))
            {
                context.backdrop = visual.backgroundBase;
                context.ruleIcon = visual.ruleIcon;
                context.stagePoster = visual.stagePoster;
                if (context.stagePoster != null) context.confirmSoundId = "amp_connection";
                context.posterPresentation = visual.posterPresentation;
                context.ruleTitle = visual.ruleTitle;
                context.ruleBody = visual.ruleBody;
                if (GameLanguage.English)
                {
                    var (title, body) = StoryEnglish.StageGuide(stage.StageId, visual.stagePoster != null);
                    context.ruleTitle = title ?? context.ruleTitle;
                    context.ruleBody = body ?? context.ruleBody;
                }
            }

            if (!Dialogue.TryPlay(stage.PreDialogueId, context, OnStageDialogueFinished)) return false;
            _dialoguePlaying = true;
            return true;
        }

        void OnStageDialogueFinished()
        {
            _dialoguePlaying = false;
            StartSelectedPerformance();
        }

        /// <summary>Dialogue 단계가 아닌데 대화창이 남아 있으면(디버그 진행 등) 조용히 닫는다.</summary>
        void CancelStageDialogueIfLeft()
        {
            TourRunState run = _manager == null ? null : _manager.CurrentRun;
            if (run != null && run.phase == RunPhase.Dialogue) return;
            if (_endingPlaying && run != null && (run.phase == RunPhase.Completed || run.phase == RunPhase.Failed)) return;
            _dialoguePlaying = false;
            _endingPlaying = false;
            Dialogue.HideImmediate();
        }

        void ShowResultFallback(TourRunState run)
        {
            StageResult result = run.LatestStageResult;
            SetHeader("STAGE RESULT", run.phase.ToString());
            _bodyText.text = result == null
                ? "No stage result was found."
                : $"{result.rank}  ·  SCORE {result.score:N0}  ·  MAX COMBO {result.maxCombo}";
            AddButton("CONFIRM RESULT", ConfirmResultFromHub);
        }

        void ShowReward()
        {
            if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
            _augmentCoordinator?.Show();
        }

        void ShowOwnedAugments()
        {
            TourRunState run = _manager == null ? null : _manager.CurrentRun;
            if (run == null || run.phase != RunPhase.Map || _augmentPopup == null) return;
            if (_mapView != null && _mapView.IsBusy) return;

            AugmentCatalog catalog = AugmentCatalog.LoadDefault();
            _augmentPopup.ShowOwnedModal(AugmentOwnedViewModelBuilder.Build(run, catalog));
        }

        void ShowCompleted(TourRunState run) => ShowEnding(run);

        void ShowFailed(TourRunState run) => ShowEnding(run);

        // ---------------- 엔딩 ----------------

        /// <summary>
        /// 투어 완료·실패: 엔딩을 판정하고(TourEndingSelector) 엔딩 대사를 한 번 재생한 뒤 결말 요약을 보여준다.
        /// Refresh 가 다시 들어와도(상태 변경) 같은 런에서는 대사를 다시 틀지 않는다.
        /// </summary>
        void ShowEnding(TourRunState run)
        {
            if (_endingPlaying)
            {
                if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                return;
            }

            string key = $"{run.phase}:{run.seed}:{run.stageResults.Count}:{run.totalScore}";
            if (_endingShownFor != key)
            {
                _endingShownFor = key;
                _verdict = TourEndingSelector.Resolve(run);
                _rankingStatus = TourEndingSummaryView.RankingStatus.Ready;
                _resetEndingName = true;
                if (_endingSummary != null) _endingSummary.Hide();
                Debug.Log($"[TourEnding] {_verdict.kind} ({_verdict.sequenceId}) · 총점 {_verdict.totalScore:N0} · 랭크 {_verdict.ranks} · 성향 점수 C/S/M {_verdict.scoreByPreference[0]}/{_verdict.scoreByPreference[1]}/{_verdict.scoreByPreference[2]}");
                if (TryPlayEndingDialogue(run))
                {
                    _endingPlaying = true;
                    if (_mainPanel != null) _mainPanel.gameObject.SetActive(false);
                    return;
                }
            }

            ShowEndingSummary(run);
        }

        bool TryPlayEndingDialogue(TourRunState run)
        {
            if (_verdict == null || string.IsNullOrEmpty(_verdict.sequenceId)) return false;

            TourEndingCatalog catalog = TourEndingCatalog.LoadDefault();
            TourEndingCatalog.Entry entry = catalog != null ? catalog.Find(_verdict.kind) : null;

            var context = new DialoguePresentationContext
            {
                venueName = StoryEnglish.EndingTitle(_verdict.kind,
                    entry != null && !string.IsNullOrEmpty(entry.title) ? entry.title : _verdict.kind.ToString()),
                confirmLabel = GameLanguage.Pick(catalog != null ? catalog.DialogueConfirmLabel : "결말 보기", "View Ending"),
            };

            context.useBackdropImage = true; // 허브에는 뒤에 보여줄 화면이 없으므로 블러 대신 배경 그림
            context.backdrop = ResolveEndingArt(run, entry, out bool isEndingIllustration);
            if (isEndingIllustration)
            {
                context.brightBackdrop = true; // 일러스트가 주인공
                context.hidePortraits = true;
            }

            return Dialogue.TryPlay(_verdict.sequenceId, context, OnEndingDialogueFinished);
        }

        Sprite ResolveEndingArt(TourRunState run, TourEndingCatalog.Entry entry, out bool isEndingIllustration)
        {
            // 합류 전 실패에서는 3인 밴드를 그린 배드 엔딩 대신 마지막 공연장을 보여준다.
            isEndingIllustration = entry != null && entry.illustration != null &&
                                   _verdict?.sequenceId != TourEndingSelector.BadBeforeJoinId;
            if (isEndingIllustration) return entry.illustration;
            StageResult last = run.LatestStageResult;
            return last != null && StageVisualCatalog.TryResolve(last.stageId, out StageVisualEntry visual) &&
                visual != null ? visual.backgroundBase : null;
        }

        void OnEndingDialogueFinished()
        {
            _endingPlaying = false;
            TourRunState run = _manager == null ? null : _manager.CurrentRun;
            if (run == null || (run.phase != RunPhase.Completed && run.phase != RunPhase.Failed)) return;
            ShowEndingSummary(run);
        }

        void ShowEndingSummary(TourRunState run)
        {
            _mainPanel.gameObject.SetActive(false);
            if (_background != null) _background.enabled = true;
            if (_endingSummary == null)
                _endingSummary = TourEndingSummaryView.Create(_mainPanel.parent, RecordEndingScore, ReturnToTitle);

            TourEndingCatalog catalog = TourEndingCatalog.LoadDefault();
            TourEndingCatalog.Entry entry = catalog != null && _verdict != null ? catalog.Find(_verdict.kind) : null;
            ResultNewspaperCatalog newspaper = ResultNewspaperCatalog.LoadDefault();

            string title = entry != null && !string.IsNullOrEmpty(entry.title)
                ? entry.title
                : (run.phase == RunPhase.Failed ? GameLanguage.Pick("공연 중단","Show stopped") : GameLanguage.Pick("투어 완료","Tour complete"));

            string topLabel = _verdict != null
                ? (newspaper != null && !GameLanguage.English
                    ? newspaper.PreferenceLabel(_verdict.topPreference) : _verdict.topPreference.ToString())
                : "-";
            string summary = entry?.summary ?? "";
            if (_verdict != null)
            {
                title = StoryEnglish.EndingTitle(_verdict.kind, title);
                summary = StoryEnglish.EndingSummary(_verdict.kind, summary);
            }
            summary = string.Format(summary, run.totalScore.ToString("N0"), topLabel);
            Sprite art = ResolveEndingArt(run, entry, out bool isEndingIllustration);
            _endingSummary.Show(_verdict, title, summary, topLabel, run.totalScore,
                art, isEndingIllustration, _resetEndingName, _rankingStatus, run);
            _resetEndingName = false;
        }

        void RecordEndingScore()
        {
            TourRunState run = _manager == null ? null : _manager.CurrentRun;
            if (_rankingStatus != TourEndingSummaryView.RankingStatus.Ready || run == null ||
                (run.phase != RunPhase.Completed && run.phase != RunPhase.Failed) || _endingSummary == null) return;
            string name = RemoteLeaderboardClient.NormalizePlayerName(_endingSummary.PlayerName);
            int score = Mathf.Max(0, run.totalScore);

            LeaderboardStore.Add(name, score); // 네트워크 응답과 무관하게 로컬 기록부터
            SetEndingRankingStatus(TourEndingSummaryView.RankingStatus.Uploading);
            string runKey = _endingShownFor;
            StartCoroutine(RemoteLeaderboardClient.SubmitScore(name, score, succeeded =>
            {
                if (_endingShownFor != runKey) return;
                SetEndingRankingStatus(succeeded
                    ? TourEndingSummaryView.RankingStatus.Uploaded
                    : TourEndingSummaryView.RankingStatus.LocalOnly);
            }));
        }

        void SetEndingRankingStatus(TourEndingSummaryView.RankingStatus status)
        {
            _rankingStatus = status;
            if (_endingSummary != null) _endingSummary.SetRankingStatus(status);
        }

        void StartSelectedPerformance()
        {
            // StateChanged → Refresh가 패널을 숨긴 뒤 Main을 로드한다.
            _manager.CompleteDialogue();
        }

        void EnterPerformance()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (TourDebugInput.SkippingPerformance) return;
#endif
            if (!SceneLoader.IsLoading) SceneLoader.Load(MainSceneName);
        }

        void ConfirmResultFromHub()
        {
            _manager.ConfirmResult();
        }

        void ReturnToTitle()
        {
            if (_rankingStatus == TourEndingSummaryView.RankingStatus.Uploading) return;
            TitleReturn.Go();
        }

        Button AddButton(string label, Action onClick, bool danger = false)
        {
            Color32 color = danger
                ? new Color32(0x9E, 0x45, 0x39, 0xFF)
                : new Color32(0x0B, 0x8A, 0x8F, 0xFF);
            return TourPrototypeUIFactory.CreateButton(_buttonRoot, label, onClick, color);
        }

        void SetHeader(string title, string phase)
        {
            _titleText.text = title;
            TourRunState run = _manager == null ? null : _manager.CurrentRun;
            _phaseText.text = run == null
                ? $"PHASE: {phase}"
                : $"PHASE: {phase}   ·   TOTAL SCORE: {run.totalScore:N0}";
        }

        void ClearButtons()
        {
            if (_buttonRoot == null) return;
            for (int i = _buttonRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = _buttonRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }

    internal static class TourPrototypeUIFactory
    {
        static Font s_font;

        static Font RuntimeFont => s_font != null
            ? s_font
            : s_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;

            var eventSystemObject = new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(InputSystemUIInputModule));
            eventSystemObject.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        public static Canvas CreateCanvas(string name, int sortingOrder)
        {
            var canvasObject = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static Image CreateFullscreenImage(Transform parent, Color color)
        {
            var imageObject = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = imageObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = imageObject.GetComponent<Image>();
            image.color = color;
            return image;
        }

        public static RectTransform CreatePanel(
            Transform parent,
            string name,
            Vector2 size,
            Vector2 position,
            Color color)
        {
            var panelObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = panelObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            SetRect(rect, position, size);
            panelObject.GetComponent<Image>().color = color;
            return rect;
        }

        public static Text CreateText(
            Transform parent,
            string name,
            int fontSize,
            TextAnchor alignment,
            Color color)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Text text = textObject.GetComponent<Text>();
            text.font = RuntimeFont;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = true;
            return text;
        }

        public static Button CreateButton(Transform parent, string label, Action onClick, Color color)
        {
            var buttonObject = new GameObject(
                "Button",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(820f, 62f);

            Image image = buttonObject.GetComponent<Image>();
            image.color = color;

            LayoutElement layout = buttonObject.GetComponent<LayoutElement>();
            layout.preferredHeight = 62f;
            layout.minHeight = 54f;

            Button button = buttonObject.GetComponent<Button>();
            UIInteractionSfx.Ensure(button);
            if (onClick != null) button.onClick.AddListener(() => onClick());

            Text text = CreateText(rect, "Label", 25, TextAnchor.MiddleCenter, Color.white);
            text.text = label;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(18f, 4f);
            text.rectTransform.offsetMax = new Vector2(-18f, -4f);
            return button;
        }

        public static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
