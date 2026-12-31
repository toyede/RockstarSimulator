#if UNITY_EDITOR || DEVELOPMENT_BUILD
using GameJamKit;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ContextStage
{
    /// <summary>
    /// 투어 검증용 디버그 입력. 씬에 배치하지 않아도 에디터·개발 빌드에서 스스로 생긴다.
    ///
    ///   공연(Main, Playing)
    ///     Home        : 스테이지 클리어 — 점수를 목표 점수로 맞추고 공연 종료 (D 랭크)
    ///     Shift+Home  : S 랭크 클리어 — 점수를 목표 ×5 로 맞추고 공연 종료
    ///     Delete      : 스테이지 실패 — 점수 0 으로 공연 종료
    ///     (End 는 기존 DebugForceGameOverInput 이 "현재 점수 그대로 종료"로 처리한다)
    ///
    ///   투어 허브(TourHub)
    ///     F10         : 현재 단계를 자동으로 한 칸 진행
    ///                   (Map → 노드 선택 / Dialogue → 공연 없이 클리어 결과 / Result → 확인)
    ///                   증강 선택 화면은 직접 고른다.
    ///     F12         : 저장 데이터 전부 삭제 (튜토리얼 완료 기록·로컬 순위) — 테스트 빌드 첫 실행 확인용
    ///
    /// 정식 클리어 조건(제한시간·목표 점수)은 PerformanceTimerSystem 이 담당하며 이 스크립트는 그 판정을
    /// 흉내 내기만 한다. 릴리즈 빌드에서는 컴파일되지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TourDebugInput : MonoBehaviour
    {
        const float SRankRatio = 5f; // ScoreRankUI 기본 티어: S = 목표의 500%

        // 개발 중에는 기존 디버그 키·안내를 기본 제공한다.
        public static bool EnabledForTour { get; private set; } = true;
        // 동기 StateChanged 콜백 동안만 유지. 정상 대화 완료의 Main 진입은 막지 않는다.
        public static bool SkippingPerformance { get; private set; }
        public static bool AllowInCurrentContext => EnabledForTour ||
            !TourRunManager.HasInstance || TourRunManager.Instance.CurrentRun == null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDebugPermission()
        {
            EnabledForTour = true;
            SkippingPerformance = false;
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/Tour/Enable Debug Controls")]
        static void ToggleDebugPermission() => EnabledForTour = !EnabledForTour;

        [UnityEditor.MenuItem("Tools/Tour/Enable Debug Controls", true)]
        static bool ValidateDebugPermission()
        {
            UnityEditor.Menu.SetChecked("Tools/Tour/Enable Debug Controls", EnabledForTour);
            return UnityEditor.EditorApplication.isPlaying;
        }
#endif

        [SerializeField] bool showOnScreenHelp = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<TourDebugInput>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("[TourDebugInput]");
            DontDestroyOnLoad(go);
            go.AddComponent<TourDebugInput>();
        }

        void Update()
        {
            if (!EnabledForTour || BandStatusView.BlocksMap) return;
            if (IsUiInputFocused()) return;

            bool home, shift, delete, f10;
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            home = keyboard.homeKey.wasPressedThisFrame;
            shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            delete = keyboard.deleteKey.wasPressedThisFrame;
            f10 = keyboard.f10Key.wasPressedThisFrame;
#else
            home = Input.GetKeyDown(KeyCode.Home);
            shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            delete = Input.GetKeyDown(KeyCode.Delete);
            f10 = Input.GetKeyDown(KeyCode.F10);
#endif

            if (home) ClearStage(shift ? SRankRatio : 1f);
            if (delete) FailStage();
            if (f10) AdvanceTourStep();
#if ENABLE_INPUT_SYSTEM
            if (keyboard.f12Key.wasPressedThisFrame) ResetSaveData();
#else
            if (Input.GetKeyDown(KeyCode.F12)) ResetSaveData();
#endif

#if ENABLE_INPUT_SYSTEM
            if (keyboard.f4Key.wasPressedThisFrame) BossDebug(rule => rule.DebugDrainNow());
            if (keyboard.f5Key.wasPressedThisFrame) StageEventRule.DebugTriggerFirstIdle();
            if (keyboard.f6Key.wasPressedThisFrame) BossDebug(rule => rule.DebugPreviewCinematic());
            if (keyboard.f7Key.wasPressedThisFrame) BossDebug(rule => rule.DebugStealFans(2));
            if (keyboard.f8Key.wasPressedThisFrame) BossDebug(rule => rule.DebugStartPatternNow());
            if (keyboard.f9Key.wasPressedThisFrame) BossDebug(rule => rule.DebugSucceedPattern());
#else
            if (Input.GetKeyDown(KeyCode.F4)) BossDebug(rule => rule.DebugDrainNow());
            if (Input.GetKeyDown(KeyCode.F5)) StageEventRule.DebugTriggerFirstIdle();
            if (Input.GetKeyDown(KeyCode.F6)) BossDebug(rule => rule.DebugPreviewCinematic());
            if (Input.GetKeyDown(KeyCode.F7)) BossDebug(rule => rule.DebugStealFans(2));
            if (Input.GetKeyDown(KeyCode.F8)) BossDebug(rule => rule.DebugStartPatternNow());
            if (Input.GetKeyDown(KeyCode.F9)) BossDebug(rule => rule.DebugSucceedPattern());
#endif
        }

        /// <summary>보스 룰이 활성일 때만 동작하는 디버그 조작.</summary>
        static void BossDebug(System.Action<BossBattleRule> action)
        {
            BossBattleRule rule = FindFirstObjectByType<BossBattleRule>();
            if (rule == null || !rule.IsActive) return;
            action(rule);
        }

        // ---------------- 공연 중 ----------------

        /// <summary>점수를 목표 × ratio 로 맞추고 공연을 끝낸다. 타이머 시간 초과와 같은 종료 경로를 탄다.</summary>
        public static void ClearStage(float targetRatio)
        {
            if (!GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm.State != GameState.Playing && gm.State != GameState.Paused) return;

            int target = PerformanceTimer.TargetScore;
            int score = target > 0
                ? Mathf.CeilToInt(target * Mathf.Max(1f, targetRatio))
                : Mathf.Max(gm.Score, 1);

            gm.SetScore(score);
            gm.GameOver();
            Debug.Log($"[TourDebug] 스테이지 클리어 강제: 점수 {score:N0} / 목표 {target:N0}");
        }

        /// <summary>저장 데이터(튜토리얼 완료 기록·로컬 순위 등 PlayerPrefs) 전부 삭제. 테스트 빌드에서 "첫 실행" 상태를 다시 보기 위한 것.</summary>
        public static void ResetSaveData()
        {
            Save.DeleteAll();
            PlayerPrefs.Save();
            Debug.Log("[TourDebug] 저장 데이터 전부 삭제 (튜토리얼 완료 기록 포함). 다음 투어부터 첫 실행 상태.");
        }

        /// <summary>점수 0 으로 공연을 끝낸다 (실패).</summary>
        public static void FailStage()
        {
            if (!GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm.State != GameState.Playing && gm.State != GameState.Paused) return;

            gm.SetScore(0);
            gm.GameOver();
            Debug.Log("[TourDebug] 스테이지 실패 강제: 점수 0");
        }

        // ---------------- 허브 ----------------

        /// <summary>허브에서 투어 상태를 한 칸 자동 진행한다. 공연 단계는 실제 공연 없이 클리어로 처리한다.</summary>
        public static void AdvanceTourStep()
        {
            if (!TourRunManager.HasInstance) return;
            TourRunManager manager = TourRunManager.Instance;
            TourRunState run = manager.CurrentRun;
            if (run == null) return;

            // Main 씬에서 공연 중이면 허브 진행 대신 공연 클리어 키(Home)를 쓰게 한다
            if (GameManager.HasInstance && GameManager.Instance.IsPlaying) return;
            if (SceneLoader.IsLoading) return;

            switch (run.phase)
            {
                case RunPhase.Map:
                    for (int i = 0; i < run.map.nodes.Count; i++)
                    {
                        RunNodeState node = run.map.nodes[i];
                        if (node.status != RunNodeStatus.Available) continue;
                        manager.SelectNode(node.nodeId);
                        break;
                    }
                    break;

                case RunPhase.Dialogue:
                    Dialogue.HideImmediate();
                    SkippingPerformance = true;
                    try
                    {
                        if (manager.CompleteDialogue()) SubmitSkippedPerformance(manager);
                    }
                    finally { SkippingPerformance = false; }
                    break;

                case RunPhase.Performance:
                {
                    SubmitSkippedPerformance(manager);
                    break;
                }

                case RunPhase.Result:
                    manager.ConfirmResult();
                    break;

                case RunPhase.Travel:
                    manager.CompleteTravel();
                    break;
            }

            Debug.Log($"[TourDebug] 투어 단계 자동 진행 → {manager.CurrentRun?.phase}");
        }

        static void SubmitSkippedPerformance(TourRunManager manager)
        {
            RunNodeState node = manager.CurrentRun?.CurrentNode;
            if (node == null) return;
            int score = manager.CurrentStageDefinition != null ? manager.CurrentStageDefinition.TargetScore : 0;
            manager.ReceiveStageResult(new StageResult(node.nodeId, node.stageId, true, score, "D", 0));
        }

        // ---------------- 표시 ----------------

        void OnGUI()
        {
            if (!EnabledForTour || BandStatusView.BlocksMap) return;
            if (!showOnScreenHelp) return;

            string message = BuildHelpMessage();
            if (string.IsNullOrEmpty(message)) return;

            // 화면을 덜 가리도록 작은 글씨 한 상자, 높이는 줄 수에 맞춘다
            var style = new GUIStyle(GUI.skin.box)
            {
                fontSize = 12,
                alignment = TextAnchor.UpperLeft,
                wordWrap = false,
            };
            style.normal.textColor = new Color(1f, 1f, 1f, 0.8f);
            Vector2 size = style.CalcSize(new GUIContent(message));
            float width = size.x + 12f;
            float height = size.y + 6f;
            GUI.Box(new Rect(12f, Screen.height - height - 12f, width, height), message, style);
        }

        string BuildHelpMessage()
        {
            string stageName = "-";
            string phase = "-";
            if (TourRunManager.HasInstance && TourRunManager.Instance.CurrentRun != null)
            {
                TourRunState run = TourRunManager.Instance.CurrentRun;
                phase = run.phase.ToString();
                StageDefinition stage = TourRunManager.Instance.CurrentStageDefinition;
                if (stage != null) stageName = stage.DisplayName;
            }

            bool playing = GameManager.HasInstance && GameManager.Instance.IsPlaying;
            if (playing)
            {
                BossBattleRule boss = FindFirstObjectByType<BossBattleRule>();
                if (GameLanguage.English)
                    return $"[DEBUG] {stageName} · {phase}  |  Home: clear   Shift+Home: S rank   Delete: fail   End: finish   F5: event" +
                        (boss && boss.IsActive
                            ? $"\nBOSS Rivals {boss.RivalFans} / Us {boss.OurFans}{(boss.IsRevenge ? "  REVENGE" : "")}  F4: drain  F6: preview  F7: fans −2  F8: trigger  F9: win"
                            : "");
                string bossLine = boss != null && boss.IsActive
                    ? $"\nBOSS 라이벌 팬 {boss.RivalFans} / 우리 {boss.OurFans}{(boss.IsRevenge ? "  REVENGE" : "")}  F4: 드레인  F6: 연출  F7: 팬 −2  F8: 패턴 즉시  F9: 패턴 성공"
                    : "";
                return $"[DEBUG] {stageName} · {phase}  |  Home: 클리어  Shift+Home: S랭크  Delete: 실패  End: 현재 점수 종료  F5: 기믹 이벤트 즉시" + bossLine;
            }

            if (TourRunManager.HasInstance && TourRunManager.Instance.CurrentRun != null)
                return $"[DEBUG] {stageName} · {phase}  |  " +
                    GameLanguage.Pick("F10: 현재 단계 자동 진행 (공연은 클리어 처리)  F12: 저장 초기화", "F10: advance / clear show  F12: reset save");

            return null;
        }

        static bool IsUiInputFocused()
        {
            EventSystem eventSystem = EventSystem.current;
            return eventSystem != null && eventSystem.currentSelectedGameObject != null;
        }
    }
}
#endif
