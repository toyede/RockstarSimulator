using UnityEngine;

namespace ContextStage
{
    /// <summary>카드 힌트와 같은 공간을 사용하는 1줄 미션 띠.</summary>
    public static class MissionCueSheetLayout
    {
        public static readonly Vector2 Position = new Vector2(0f, 8f);
        public static readonly Vector2 Size = new Vector2(666f, 68f);

        public static void Apply(RectTransform panel, Vector2 position, Vector2 size)
        {
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0f);
            panel.pivot = new Vector2(.5f, 0f);
            panel.anchoredPosition = position;
            panel.sizeDelta = size;
        }
    }
}
