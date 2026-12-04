#if UNITY_EDITOR
using System.Collections.Generic;
using ContextStage;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStageEditor
{
    /// <summary>Play Mode visual-only preview. Does not dispatch mission/card events or save the scene.</summary>
    public static class MissionAssistPreview
    {
        const string PreviewName = "__MissionAssistEditorPreview";
        static GameObject _preview;
        static readonly List<Canvas> HiddenCanvases = new List<Canvas>();
        static readonly List<GameObject> HiddenTutorialEffects = new List<GameObject>();

        static MissionAssistPreview()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Remove;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) Remove();
            };
        }

        [MenuItem("Tools/UI/Mission Assist Preview/Big Screen")]
        public static void ShowBigScreen() => Show(false);

        [MenuItem("Tools/UI/Mission Assist Preview/B2B")]
        public static void ShowB2B() => Show(true);

        [MenuItem("Tools/UI/Mission Assist Preview/Remove")]
        public static void Remove()
        {
            if (_preview != null) Object.DestroyImmediate(_preview);
            foreach (var canvas in Resources.FindObjectsOfTypeAll<Canvas>())
            {
                if (canvas == null || EditorUtility.IsPersistent(canvas) ||
                    (canvas.name != PreviewName && canvas.name != "MissionAssistPreview") ||
                    (canvas.gameObject.hideFlags & HideFlags.DontSave) == 0) continue;
                Object.DestroyImmediate(canvas.gameObject);
            }
            _preview = null;
            foreach (var canvas in HiddenCanvases)
                if (canvas != null) canvas.enabled = true;
            HiddenCanvases.Clear();
            foreach (var effect in HiddenTutorialEffects)
                if (effect != null) effect.SetActive(true);
            HiddenTutorialEffects.Clear();
        }

        static void Show(bool b2b)
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            {
                Debug.LogWarning("[Mission Assist] Open the Game view in unpaused Play Mode to use this preview.");
                return;
            }

            Remove();
            HideScenePresentation();
            _preview = new GameObject(PreviewName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _preview.hideFlags = HideFlags.DontSave;
            var canvas = _preview.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 220;
            var scaler = _preview.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;

            TMP_FontAsset font = DialogueCatalog.LoadDefault()?.Style?.Font;
            var panel = Rect("CueSheet", _preview.transform);
            MissionCueSheetLayout.Apply(panel, MissionCueSheetLayout.Position, MissionCueSheetLayout.Size);
            var cue = MissionCueSheetView.Create(panel, font);
            cue.SetTitle(b2b ? "B2B" : "대형 스크린");
            cue.SetBody(b2b
                ? "지목된 카드로 라이벌의 연주에 답하세요."
                : "큐시트 순서대로 공연 카드를 내세요.");
            cue.Timer.text = "08.0s";
            cue.SetProgress(b2b ? "1 / 2" : "1 / 3");
            cue.SetSecondary("");

            Sprite tempo = Artwork("Card_01_TempoUp");
            Sprite hands = Artwork("Card_03_HandsUp");
            Sprite solo = Artwork("Card_05_GuitarSolo");
            var hand = Rect("SampleHands", _preview.transform);
            hand.anchorMin = hand.anchorMax = new Vector2(.5f, 0);
            hand.anchoredPosition = new Vector2(0, 132);
            hand.sizeDelta = new Vector2(490, 214);
            MakeCard(hand, tempo, -156);
            RectTransform sings = MakeCard(hand, hands, 0);
            RectTransform shreds = MakeCard(hand, solo, 156);

            var chips = b2b
                ? new[]
                {
                    new MissionAssistView.Chip(MissionAssistView.Icon.Card, MissionAssistView.ChipState.Complete,
                        "템포 올려!", tempo),
                    new MissionAssistView.Chip(MissionAssistView.Icon.Card, MissionAssistView.ChipState.Next,
                        "기타 솔로", solo),
                }
                : new[]
                {
                    new MissionAssistView.Chip(MissionAssistView.Icon.Chill, MissionAssistView.ChipState.Complete, "CHILL"),
                    new MissionAssistView.Chip(MissionAssistView.Icon.Singalong, MissionAssistView.ChipState.Next, "SINGALONG"),
                    new MissionAssistView.Chip(MissionAssistView.Icon.Mosh, MissionAssistView.ChipState.Waiting, "MOSH"),
                };
            // Show the docked design even if a tutorial currently owns the gameplay clock.
            var assist = cue.GetOrCreateAssist();
            assist.Show("다음 큐", chips, "화살표가 뜬 카드를 내세요");
            assist.SetCardMarkers(new[] { b2b ? shreds : sings });
        }

        static void HideScenePresentation()
        {
            // This only changes editor preview visibility, not hand/input/mission state.
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isActiveAndEnabled ||
                    (canvas.name != "CardCanvas" && canvas.name != "TutorialCanvas")) continue;
                canvas.enabled = false;
                HiddenCanvases.Add(canvas);
            }

            foreach (var effectName in new[] { "TutorialDim", "TutorialGlow" })
            {
                var effect = GameObject.Find(effectName);
                if (effect == null) continue;
                effect.SetActive(false);
                HiddenTutorialEffects.Add(effect);
            }
        }

        static Sprite Artwork(string prefab)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Card_Prefab/{prefab}.prefab");
            return asset != null ? asset.GetComponent<CardDefinition>()?.Artwork : null;
        }

        static RectTransform MakeCard(Transform parent, Sprite art, float x)
        {
            var rect = Rect("SampleCard", parent);
            rect.anchoredPosition = new Vector2(x, 0);
            rect.sizeDelta = new Vector2(140, 214);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = art;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return rect;
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
#endif
