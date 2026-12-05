using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 공연 수첩 '관객 읽기' 쪽(B4)의 그림 묶음. 수첩은 타이틀·투어맵에서도 열리므로 Resources 에서 읽는다.
    /// 그림은 임시 아트(ART-04 초상, ART-01 기분 아이콘)이며 완성본이 오면 이 에셋의 참조만 바꾼다.
    /// </summary>
    [CreateAssetMenu(menuName = "ContextStage/UI/Performance Field Guide Art", fileName = "ReadTheRoomArt")]
    public sealed class PerformanceFieldGuideArt : ScriptableObject
    {
        public const string ResourcePath = "TutorialGuide/ReadTheRoomArt";

        [System.Serializable]
        public struct Outfit
        {
            public CrowdPreference preference;
            [Tooltip("같은 옷의 다른 동물 두 장. '동물이 달라도 옷이 같으면 취향이 같다'를 보여준다.")]
            public Sprite firstAnimal;
            public Sprite secondAnimal;
            [Tooltip("같은 옷의 신난 자세.")]
            public Sprite excited;
        }

        [Tooltip("옷 순서대로 둔다. 가운데가 양옆의 이웃 색이 되도록 Chill, Singalong, Mosh 순서를 권장한다.")]
        [SerializeField] Outfit[] outfits = new Outfit[0];
        [Tooltip("카드 색은 관객 취향 색과 같은 값을 쓴다.")]
        [SerializeField] AudiencePreferenceHoverConfig preferenceColors;
        [SerializeField] Sprite calmMoodIcon;
        [SerializeField] Sprite excitedMoodIcon;

        public int OutfitCount => outfits != null ? outfits.Length : 0;
        public Outfit GetOutfit(int index) => outfits[index];
        public Sprite CalmMoodIcon => calmMoodIcon;
        public Sprite ExcitedMoodIcon => excitedMoodIcon;

        public Color CardColor(CrowdPreference preference) =>
            preferenceColors != null ? preferenceColors.GetColor(preference) : Color.white;

        static PerformanceFieldGuideArt s_cached;

        // 수첩을 열 때 한 번 부른다. 못 찾으면 다음에 다시 찾는다.
        public static PerformanceFieldGuideArt Load()
        {
            if (s_cached == null) s_cached = Resources.Load<PerformanceFieldGuideArt>(ResourcePath);
            return s_cached;
        }
    }
}
