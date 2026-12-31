using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextStage.EditorTools
{
    // These commands only select an existing set, never rebuild it or run gameplay in Edit mode.
    public static class StageLayoutEditor
    {
        const string Menu = "Tools/Tour/Edit Stage/";
        const string Main = "Assets/Scenes/Main.unity";

        [MenuItem(Menu + "01 - 골목")] static void Alley() => Select("stage_01");
        [MenuItem(Menu + "02 - 라이브홀")] static void Hall() => Select("stage_02");
        [MenuItem(Menu + "03 - 페스티벌")] static void Festival() => Select("stage_03");
        [MenuItem(Menu + "04 - 방송국")] static void Broadcast() => Select("stage_04");
        [MenuItem(Menu + "05 - 스타디움")] static void Stadium() => Select("stage_05_boss");
        [MenuItem(Menu + "편집 미리보기 끄기", false, 40)] static void ResetView() => Select(null);

        internal static void Select(string id)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Play 모드를 종료한 뒤 무대를 편집하세요.");
                return;
            }
            if (SceneManager.GetActiveScene().path != Main)
            {
                if (id == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(Main, OpenSceneMode.Single);
            }

            StageBackgroundView view = null;
            foreach (var candidate in Object.FindObjectsByType<StageBackgroundView>(FindObjectsSortMode.None))
                if (candidate.isActiveAndEnabled && candidate.gameObject.scene.path == Main && candidate.EditorStageSetsRoot)
                    view = candidate;
            if (!view) { Debug.LogError("Main의 무대 배경 연결을 확인하세요."); return; }

            var sets = view.EditorStageSetsRoot.GetComponentsInChildren<StageSet>(true);
            var selected = System.Array.Find(sets, s => s.StageId == id);
            if (id != null && !selected) { Debug.LogError("무대가 없습니다: " + id); return; }

            const string label = "무대 편집 전환";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (var set in sets)
            {
                if (set.gameObject.activeSelf == (set == selected)) continue;
                Undo.RecordObject(set.gameObject, label);
                set.gameObject.SetActive(set == selected);
            }
            SetVisible(view.EditorBaseRenderer, !selected || !selected.SceneBackground);
            SetVisible(view.EditorDefaultLight, !selected || !selected.HasLights);
            Undo.CollapseUndoOperations(group);
            Selection.activeTransform = selected ? selected.transform : view.EditorStageSetsRoot;
            EditorGUIUtility.PingObject(Selection.activeTransform);
            SceneView.RepaintAll();

            static void SetVisible(SpriteRenderer renderer, bool visible)
            {
                if (!renderer || renderer.enabled == visible) return;
                Undo.RecordObject(renderer, label);
                renderer.enabled = visible;
            }
        }
    }
}
