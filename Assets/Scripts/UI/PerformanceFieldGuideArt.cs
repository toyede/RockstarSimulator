using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 도감과 리허설이 공유하는 실제 공연 스프라이트. 무대가 없는 맵에서도 같은 판정표로 예시를 계산한다.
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
            [Tooltip("두 번째 동물이 같은 옷으로 신난 자세.")]
            public Sprite excited;
        }

        [Tooltip("옷 순서대로 둔다. 가운데가 양옆의 이웃 색이 되도록 Chill, Singalong, Mosh 순서를 권장한다.")]
        [SerializeField] Outfit[] outfits = new Outfit[0];
        [Tooltip("카드 색은 관객 취향 색과 같은 값을 쓴다.")]
        [SerializeField] AudiencePreferenceHoverConfig preferenceColors;
        [SerializeField] Sprite calmMoodIcon;
        [SerializeField] Sprite excitedMoodIcon;
        [SerializeField] Sprite requestingFan;
        [SerializeField] Sprite sight;
        [SerializeField] Sprite feverLogo;
        [SerializeField] CardDeckConfig deck;
        [SerializeField] ComboFeverConfig fever;
        [SerializeField] BossBattleConfig battle;

        public int OutfitCount => outfits != null ? outfits.Length : 0;
        public Outfit GetOutfit(int index) => outfits[index];
        public Sprite CalmMoodIcon => calmMoodIcon;
        public Sprite ExcitedMoodIcon => excitedMoodIcon;
        public Sprite RequestingFan => requestingFan;
        public Sprite Sight => sight;
        public Sprite FeverLogo => feverLogo;
        public int ComboGoal => fever != null ? fever.FeverComboInterval : 5;
        public int UnsealedGoal => battle != null ? battle.KillSwitchPositives : 2;

        public int BaseReaction(CardDefinition card, CrowdPreference preference, bool excited)
        {
            if (!deck || !card || card.AudienceReaction == null) return 0;
            var mood = excited ? AudienceEngagementStage.Excited : AudienceEngagementStage.Calm;
            var fan = new AudienceSnapshot(default, preference, 0, mood, 0);
            var reaction = AudienceReactionResolver.Resolve(card.AudienceReaction, fan, card.TargetPreference,
                deck.AudienceDistanceMultipliers);
            return deck.ApplyAudienceReactionFloor(preference, reaction.Value);
        }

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
