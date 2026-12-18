using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    // Stage events and boss patterns are mutually exclusive. Keep one persistent HUD.
    [DisallowMultipleComponent]
    public sealed class StageEventNoticeUI : MonoBehaviour
    {
        const string BlackoutEventId = "arena_blackout";
        const float BlackoutIntroDelay = 0.75f;

        [SerializeField, Tooltip("한글 폰트. 비우면 DialogueCatalog 스타일 폰트")] TMP_FontAsset font;
        Canvas _canvas;
        MissionCueSheetView _view;
        ShowReceipt _receipt;
        string _id;
        float _result, _soundDelay;
        bool _running;

        void OnEnable()
        {
            EventBus.Subscribe<StageEventStarted>(OnStarted);
            EventBus.Subscribe<StageEventProgress>(OnProgress);
            EventBus.Subscribe<StageEventResolved>(OnResolved);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<StageRuntimeApplied>(OnStageApplied);
            EventBus.Subscribe<BossPatternAnnounced>(Announce);
            EventBus.Subscribe<BossPatternStarted>(StartBoss);
            EventBus.Subscribe<BossPatternProgress>(TickBoss);
            EventBus.Subscribe<BossPatternResolved>(EndBoss);
            EventBus.Subscribe<MissionCancelled>(Cancel);
            EventBus.Subscribe<SpecialAudienceEnded>(RequestEnded);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<StageEventStarted>(OnStarted);
            EventBus.Unsubscribe<StageEventProgress>(OnProgress);
            EventBus.Unsubscribe<StageEventResolved>(OnResolved);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<StageRuntimeApplied>(OnStageApplied);
            EventBus.Unsubscribe<BossPatternAnnounced>(Announce);
            EventBus.Unsubscribe<BossPatternStarted>(StartBoss);
            EventBus.Unsubscribe<BossPatternProgress>(TickBoss);
            EventBus.Unsubscribe<BossPatternResolved>(EndBoss);
            EventBus.Unsubscribe<MissionCancelled>(Cancel);
            EventBus.Unsubscribe<SpecialAudienceEnded>(RequestEnded);
            if (_receipt) _receipt.Clear();
            Hide();
        }

        void Cancel(MissionCancelled e) { if (e.Id == _id) Hide(); }
        void Update()
        {
            if (_id == null || !_canvas.gameObject.activeSelf) return;
            if (_soundDelay > 0 && (_soundDelay -= Time.deltaTime) <= 0)
                Sound.Play(MissionCueSheetView.StageMissionIntroSoundId);
            if (_result > 0 && (_result -= Time.deltaTime) <= 0) Hide();
        }

        void Open(string id, string title, float duration, MissionGoal goal, bool enhanced = false, bool preview = false)
        {
            EnsureView();
            _id = id;
            _running = !preview;
            _result = _soundDelay = 0;
            _view.gameObject.SetActive(true);
            _view.Begin(id, title, duration, goal, enhanced, preview);
        }

        void OnStarted(StageEventStarted e)
        {
            Open(e.EventId, e.Title, e.Duration, e.Goal);
            if (e.EventId == BlackoutEventId) _soundDelay = BlackoutIntroDelay;
            else Sound.Play(MissionCueSheetView.StageMissionIntroSoundId);
        }

        void Announce(BossPatternAnnounced e) => Open(e.PatternId, e.Title, e.DisplaySeconds, default, e.Enhanced, true);
        void StartBoss(BossPatternStarted e) => Open(e.PatternId, e.Title, e.Duration, e.Goal, e.Enhanced);
        void TickBoss(BossPatternProgress e) => Tick(e.PatternId, e.Goal, e.Remaining, e.Duration);
        void OnProgress(StageEventProgress e) => Tick(e.EventId, e.Goal, e.Remaining, e.Duration);
        void Tick(string id, MissionGoal goal, float remaining, float duration)
        {
            if (_running && _id == id) _view.Tick(goal, remaining, duration);
        }

        static string T(string ko, string en) => GameLanguage.Pick(ko, en);
        static string Gains(int score, int fans, int boosted, string fallback, int calmed = 0)
        {
            string text = "";
            void Add(string term) => text += (text.Length > 0 ? "   ·   " : "") + term;
            if (score != 0) Add(T($"{score:+#,0;-#,0}점", $"{score:+#,0;-#,0} PTS"));
            if (fans != 0) Add(T($"관객 {fans:+0;-0}명", $"Fans {fans:+0;-0}"));
            if (boosted > 0) Add(T($"{boosted}명 몰입도 상승", $"{boosted} more engaged"));
            if (calmed > 0) Add(T($"{calmed}명 진정", $"{calmed} calmed"));
            return text.Length > 0 ? text : fallback;
        }

        internal void SpecialHit(int score, int joined, int boosted, int calmed)
        {
            EnsureView();
            _receipt.Play(T("특별 관객 저격 성공!", "SPECIAL HIT!"),
                Gains(score, joined, boosted, T("요청 달성!", "Request fulfilled!"), calmed), true, false);
            ShowAudio.Hit();
        }

        void RequestEnded(SpecialAudienceEnded e)
        {
            if (e.Reason != SpecialAudienceEndReason.Expired || _id == "guest_list" ||
                !GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            EnsureView();
            _receipt.Play(T("특별 관객 이탈", "REQUEST EXPIRED"),
                T("저격 시간 종료", "Time ran out"), false, false);
            ShowAudio.Miss(.32f);
        }

        void EndBoss(BossPatternResolved e)
        {
            Finish(e.PatternId, e.Success, Gains(e.BonusScore, e.Success ? e.FansMoved : -e.FansMoved, 0,
                e.Success ? T("패턴 돌파!", "Pattern beaten!") : T("패턴을 놓쳤어요", "Pattern missed")));
        }

        void OnResolved(StageEventResolved e)
        {
            string fallback = e.Success ? T("미션 달성!", "Objective met!") : T("목표 미달", "Target missed");
            if (e.EventId == "festival_rain_shower")
                fallback = T($"기존 관객 {e.Goal.Current}명 유지 · 목표 {e.Goal.Required}명",
                    $"Kept {e.Goal.Current} fans · Goal {e.Goal.Required}");
            if (!e.Success && e.EventId == BlackoutEventId)
                fallback = e.Goal.Broken ? T("MISS 발생 · 보너스 무산", "MISS · No bonus") :
                    T($"공연 카드 {e.Goal.Current}/{e.Goal.Required}장", $"Cards {e.Goal.Current}/{e.Goal.Required}");
            Finish(e.EventId, e.Success, Gains(e.Points, e.Fans, e.Boosted, fallback));
        }

        void Finish(string id, bool success, string reward)
        {
            if (!_running || _id != id) return;
            _running = false;
            _soundDelay = 0;
            _result = 1.05f;
            _view.Finish(success);
            bool restored = success && id == BlackoutEventId;
            string heading = restored ? T("방송 복구 성공!", "POWER RESTORED!") :
                _view.DisplayTitle + (success ? T(" 성공!", " CLEAR!") : T(" 실패", " FAILED"));
            _receipt.Play(heading, reward, success, true, restored);
            if (success) Sound.Play("mission_complete");
            else ShowAudio.Miss(.7f);
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready || e.Current == GameState.GameOver) ResetDisplay();
            else if (_canvas != null) _canvas.gameObject.SetActive(e.Current != GameState.Paused);
        }

        void OnStageApplied(StageRuntimeApplied e) => ResetDisplay();

        void ResetDisplay()
        {
            Hide();
            if (_receipt) _receipt.Clear();
        }

        void Hide()
        {
            _running = false;
            _id = null;
            if (_view != null) _view.gameObject.SetActive(false);
            if (_canvas != null) _canvas.gameObject.SetActive(true);
        }

        void EnsureView()
        {
            if (_canvas != null) return;

            TMP_FontAsset resolvedFont = font;
            if (resolvedFont == null)
            {
                DialogueCatalog catalog = DialogueCatalog.LoadDefault();
                if (catalog != null && catalog.Style != null) resolvedFont = catalog.Style.Font;
            }

            var canvasObject = new GameObject("StageEventNoticeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 152;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("MissionRibbon", typeof(RectTransform)).GetComponent<RectTransform>();
            // Special requests also create this canvas for receipts. Only Open() owns the ribbon.
            panel.gameObject.SetActive(false);
            panel.SetParent(canvasObject.transform, false);
            MissionCueSheetLayout.Apply(panel, MissionCueSheetLayout.Position, MissionCueSheetLayout.Size);
            _view = MissionCueSheetView.Create(panel, resolvedFont);
            _receipt = canvasObject.AddComponent<ShowReceipt>();
            _receipt.Build(resolvedFont);
        }

#if UNITY_EDITOR
        /// <summary>[에디터 셋업 전용]</summary>
        public void EditorSetFont(TMP_FontAsset fontAsset) => font = fontAsset;
#endif
    }
}
