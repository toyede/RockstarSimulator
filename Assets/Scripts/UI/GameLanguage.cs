using System.Collections.Generic;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ContextStage
{
    internal static class GameLanguage
    {
        const string LanguageKey = "ui_language_en";
        public static event System.Action Changed;
        public static bool English => Save.GetBool(LanguageKey, false);
        public static string Pick(string korean, string english) => English ? english : korean;

        // Exact matches are used only on menu labels; player-entered names and sprites are not translated.
        static readonly (string ko, string en)[] MenuLabels =
        {
            ("게임 시작", "Start Game"), ("투어 시작", "Start Tour"), ("계속하기", "Continue"),
            ("옵션", "Options"), ("옵 션", "Options"), ("설정", "Settings"), ("랭킹", "Rankings"), ("크레딧", "Credits"),
            ("종료", "Quit"), ("게임 종료", "Quit Game"), ("닫기", "Close"), ("뒤로", "Back"),
            ("일시정지", "Paused"), ("일시 정지", "Paused"), ("게임 재개", "Resume Game"),
            ("다시 시작", "Restart"), ("타이틀로 돌아가기", "Return to Title"),
            ("등록", "Submit"), ("타이틀로", "Back to Title"), ("마스터 볼륨", "Master Volume"),
            ("화면 모드", "Display Mode"), ("현재 모드", "Current Mode"), ("전체 화면", "Fullscreen"),
            ("전체화면", "Fullscreen"), ("창 모드", "Windowed"), ("창모드", "Windowed"),
            ("튜토리얼 건너뛰기", "Skip Tutorial"), ("튜토리얼 건너뛰기 ▶", "Skip Tutorial ▶"),
            ("보유 증강 확인하기", "Owned Augments"),
            ("공연 도감", "Gig guide"), ("튜토리얼 다시 보기", "Replay tutorial"),
            ("스킵하기", "Skip"), ("< 타이틀로", "< Back to Title"),
            ("▼ 클릭해서 계속", "▼ Click to continue"), ("튜토리얼", "Tutorial"),
            ("공연 가이드 · CUE SHEET", "PERFORMANCE GUIDE · CUE SHEET"),
            ("일시정지\n(ESC 로 재개)", "Paused\n(ESC to resume)"),
            ("열기", "Hype"), ("배율", "Multiplier"), ("특별 관객", "Special fan"),
        };
        static readonly Dictionary<Component, (string ko, string en)> Bound = new();

        public static void SetEnglish(bool english)
        {
            Save.SetBool(LanguageKey, english);
            Save.Flush();
            RefreshMenus();
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            Bound.Clear();
            Changed = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => RefreshMenus();

        public static void RefreshMenus()
        {
            var dead = new List<Component>();
            foreach (var entry in Bound)
                if (entry.Key == null) dead.Add(entry.Key);
            foreach (var component in dead) Bound.Remove(component);
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // Only fixed controls. Dynamic display-mode options are owned by their dropdown.
                foreach (var label in canvas.GetComponentsInChildren<Text>(true))
                {
                    if (label.GetComponentInParent<InputField>(true) != null) continue;
                    if (label.GetComponentInParent<Dropdown>(true) == null &&
                        (IsControl(label) || (label.gameObject.scene.name == "Title" &&
                            label.text?.StartsWith("[Raccoon Roll]") == true)))
                        label.text = MenuText(label, label.text);
                }
                foreach (var label in canvas.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (label.GetComponentInParent<TMP_InputField>(true) != null) continue;
                    if (IsControl(label)) label.text = MenuText(label, label.text);
                }
            }
        }

        static bool IsControl(Component c) =>
            c.GetComponentInParent<Button>(true) != null ||
            c.GetComponentInParent<TutorialOverlayUI>(true) != null && c.name != "MainText" && c.name != "SubText" ||
            c.transform.parent != null && (c.transform.parent.name == "HypeGauge" ||
                c.transform.parent.name == "SpecialAudiencePanel") ||
            c.GetComponentInParent<OptionsPopup>(true) != null || c.GetComponentInParent<PausePopup>(true) != null;

        static string MenuText(Component label, string original)
        {
            var value = original?.Trim();
            if (string.IsNullOrEmpty(value)) return original;
            if ((value is "Option" or "옵션" or "옵 션" or "Options") && IsTitleOptionButton(label))
                return Pick("옵션", "Options");
            if (Bound.TryGetValue(label, out var existing))
            {
                // A pooled button or tutorial caption can be rebound since the previous refresh.
                if (original == existing.ko || original == existing.en) return Pick(existing.ko, existing.en);
                Bound.Remove(label);
            }
            if (original?.StartsWith("[Raccoon Roll]") == true && original.Contains("개발기간"))
            {
                // Title overrides the prefab's original jam credits. Keep the music attribution intact.
                const string team = "스토리 감수 : 전상욱\n캐릭터 원화 : 카르멘";
                if (!original.Contains(team))
                    original = original.Replace("개발기간", team + "\n\n개발기간");
                string translated = original.Replace("2026 넥슨 재밌넥 13팀", "2026 Nexon Game Jam - Team 13")
                    .Replace(team, "Story Consultant : 전상욱\nCharacter Artist : 카르멘")
                    .Replace("개발기간", "Development dates");
                Bound[label] = (original, translated);
                return Pick(original, translated);
            }
            foreach (var pair in MenuLabels)
            {
                if (value != pair.ko && value != pair.en) continue;
                string ko = value == pair.ko ? original : pair.ko;
                Bound[label] = (ko, pair.en);
                return Pick(ko, pair.en);
            }
            return original;
        }

        static bool IsTitleOptionButton(Component label)
        {
            var button = label.GetComponentInParent<Button>(true);
            if (button == null) return false;
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentMethodName(i) == "OpenOptions") return true;
            return false;
        }
    }
}
