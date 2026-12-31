using GameJamKit;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ContextStage
{
    /// <summary>
    /// ESC 로 일시정지 패널을 열고 닫는 트리거. 열기/닫기를 이 스크립트가 전담한다.
    ///
    ///   ESC (Playing 중, 팝업 없음)     : PausePopup 열기 → pauseGameWhileOpen 이 자동으로 Pause()
    ///   ESC (Paused 중, 옵션 팝업 없음) : PausePopup 닫기 → pauseGameWhileOpen 이 자동으로 Resume()
    ///   ESC (옵션 팝업이 일시정지 위에 열려 있음) : 옵션만 닫는다 (일시정지는 유지)
    ///
    /// 주의: PausePopup 은 씬 인스펙터에서 closableByEscape 를 꺼둬야 한다.
    /// 켜져 있으면 킷의 UIManager.Update() 가 "같은 프레임"에 같은 ESC 입력으로 CloseTop() 을
    /// 먼저 실행해버릴 수 있고, 그 직후 이 스크립트가 (이미 Playing 으로 바뀐) State 를 보고
    /// 다시 Open() 을 호출해 즉시 재오픈되는 경합(같은 ESC 한 번에 닫혔다 열리는 버그)이 생긴다.
    /// 그래서 "닫기" 권한은 UIManager 의 자동 ESC 처리에 맡기지 않고 여기서만 갖는다.
    ///
    /// 같은 이유로 일시정지 위에서 여는 OptionsPopup 도 closableByEscape 를 꺼서(씬 오버라이드),
    /// UIManager 가 최상단 팝업을 자동으로 닫아버리는 것과 이 스크립트가 같은 프레임에
    /// PausePopup 까지 같이 닫아버리는 이중 닫힘을 막는다. 옵션이 열려 있으면 옵션부터 닫는다.
    /// </summary>
    public class PauseInput : MonoBehaviour
    {
        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;

            bool escPressed;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            escPressed = kb != null && kb.escapeKey.wasPressedThisFrame;
#else
            escPressed = Input.GetKeyDown(KeyCode.Escape);
#endif
            if (!escPressed) return;
            // 보유 증강 창이 열려 있으면 ESC 는 그 창만 닫는다 (OwnedAugmentHudButton 이 처리).
            if (OwnedAugmentHudButton.IsModalOpen) return;
            // 도감이 열려 있으면 ESC 는 도감 화면이 처리한다 (CompendiumState.Close). 아래 일시정지 메뉴까지 닫지 않는다.
            if (CompendiumState.IsOpen || CompendiumState.LastToggleFrame == Time.frameCount) return;

            var options = UIManager.Instance.Get<OptionsPopup>();
            if (options != null && options.IsOpen)
            {
                options.Close();
            }
            else if (gm.State == GameState.Paused)
            {
                UIManager.Instance.Close<PausePopup>();
            }
            else if (gm.State == GameState.Playing && !UIManager.Instance.AnyPopupOpen)
            {
                UIManager.Instance.Open<PausePopup>();
            }
        }
    }

    /// <summary>도감을 어디서 열었는지. 닫을 때 돌아갈 곳을 정한다.</summary>
    public enum CompendiumOrigin
    {
        None,
        Title,
        TourMap,
        /// <summary>공연 중 일시정지 메뉴에서 열었다. 닫으면 일시정지 메뉴로 돌아간다.</summary>
        PauseMenu,
        /// <summary>공연 중 일시정지 메뉴를 거치지 않고 열었다 (HUD 버튼 등). 닫으면 공연으로 돌아간다.</summary>
        InGame,
    }

    /// <summary>도감 열림/닫힘. 상태가 반영된 뒤 EventBus 로 발행한다.</summary>
    public readonly struct CompendiumStateChanged
    {
        public CompendiumStateChanged(bool isOpen, CompendiumOrigin origin, bool returnToPauseMenu)
        {
            IsOpen = isOpen;
            Origin = origin;
            ReturnToPauseMenu = returnToPauseMenu;
        }

        public bool IsOpen { get; }
        public CompendiumOrigin Origin { get; }

        /// <summary>닫힘 이벤트에서만 의미: true 면 UI 가 일시정지 메뉴를 다시 보여 줘야 한다 (게임은 여전히 Paused).</summary>
        public bool ReturnToPauseMenu { get; }
    }

    /// <summary>
    /// 도감 일시정지 상태 API. 화면(도감 UI)·투어맵/ESC 진입 연결은 UI 쪽이 맡고, 이 클래스는 상태만 가진다.
    ///
    ///   공연 중(Playing/Paused) 열면 GameManager.AcquirePause 로 자기 일시정지 소유권을 잡는다 →
    ///   timeScale 0 이라 공연 타이머·피버·미션·스페셜 요청 시간이 흐르지 않는다.
    ///   일시정지 메뉴가 이미 잡고 있는 소유권과 독립이라, 닫아도 일시정지 메뉴는 Paused 로 남는다.
    ///   관객 속마음 슬로 모션(SetGameplayTimeScale)은 Playing 일 때만 적용되므로 일시정지를 덮어쓰지 않는다.
    ///
    ///   투어맵·타이틀에서는 시간을 멈추지 않는다 (공연이 없다). TourRunManager 상태는 건드리지 않는다.
    ///   씬이 바뀌면 열린 상태를 조용히 정리한다 (닫힘 이벤트는 발행).
    /// </summary>
    public static class CompendiumState
    {
        static readonly object PauseOwner = new object();

        public static bool IsOpen { get; private set; }
        public static int LastToggleFrame { get; private set; } = -1;
        public static CompendiumOrigin Origin { get; private set; }

        /// <summary>도감이 공연 일시정지 소유권을 잡고 있는가.</summary>
        public static bool HoldsGameplayPause { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsOpen = false;
            LastToggleFrame = -1;
            Origin = CompendiumOrigin.None;
            HoldsGameplayPause = false;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>도감을 연다. 이미 열려 있으면 false.</summary>
        public static bool Open(CompendiumOrigin origin)
        {
            if (IsOpen) return false;
            IsOpen = true;
            LastToggleFrame = Time.frameCount;
            Origin = origin;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if ((origin == CompendiumOrigin.PauseMenu || origin == CompendiumOrigin.InGame) &&
                gm != null && (gm.State == GameState.Playing || gm.State == GameState.Paused))
            {
                gm.AcquirePause(PauseOwner);
                HoldsGameplayPause = true;
            }

            EventBus.Raise(new CompendiumStateChanged(true, origin, false));
            return true;
        }

        /// <summary>도감을 닫는다. 일시정지 메뉴에서 열었으면 ReturnToPauseMenu = true 로 알린다.</summary>
        public static void Close()
        {
            if (!IsOpen) return;
            CompendiumOrigin origin = Origin;
            IsOpen = false;
            LastToggleFrame = Time.frameCount;
            Origin = CompendiumOrigin.None;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (HoldsGameplayPause && gm != null) gm.ReleasePause(PauseOwner);
            HoldsGameplayPause = false;

            // 일시정지 메뉴의 소유권이 남아 있으면 여전히 Paused 다 → 메뉴로 돌아간다
            bool returnToPause = origin == CompendiumOrigin.PauseMenu && gm != null && gm.State == GameState.Paused;
            EventBus.Raise(new CompendiumStateChanged(false, origin, returnToPause));
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode != UnityEngine.SceneManagement.LoadSceneMode.Single || !IsOpen) return;
            // ResetGame 이 일시정지 소유권을 이미 비웠을 수 있다. ReleasePause 는 없는 소유권이면 아무것도 하지 않는다.
            Close();
        }
    }
}
