using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 1스테이지 리허설(튜토리얼) 대본. 단계마다 정해진 손패와 관객 몰입도를 둔다.
    /// 에셋이 없으면 이 기본값으로 돈다. 카드 id 는 CardCatalog 기준이다.
    /// </summary>
    [CreateAssetMenu(menuName = "ContextStage/Tutorial/First Stage Tutorial Script", fileName = "FirstStageTutorialScript")]
    public sealed class FirstStageTutorialScript : ScriptableObject
    {
        public const string ResourcePath = "Tutorial/FirstStageTutorialScript";

        [System.Serializable]
        public struct LocalizedLabel
        {
            public string ko;
            public string en;
            public LocalizedLabel(string ko, string en) { this.ko = ko; this.en = en; }
            public string Pick() => GameLanguage.Pick(ko, en);
        }

        [Header("관객 (옷마다 한 명, 모두 차분)")]
        [SerializeField, Range(1f, 49f)] float startEngagement = 24f;
        [SerializeField, Tooltip("미리보기 단계 시작 때 맞출 몰입도. 표적 관객만 이 카드 한 장으로 신남이 되게 둔다")]
        float heatTargetEngagement = 44f;
        [SerializeField] float heatOthersEngagement = 30f;

        [Header("1. 첫 카드 (클릭하거나 위로 끌어올리기)")]
        [SerializeField] string[] firstHand = { "tempo_up", "hands_up", "guitar_solo" };
        [SerializeField] string firstCard = "tempo_up";
        [SerializeField, Min(0.5f), Tooltip("첫 카드로 관객을 알아냈을 때 '알아냄' 장면을 보여 주는 시간(초)")]
        float discoveredSeconds = 2.5f;

        [Header("2. 옷 읽기")]
        [SerializeField] CrowdPreference outfitTarget = CrowdPreference.Singalong;
        [SerializeField] string[] outfitHand = { "hands_up", "guitar_solo", "tempo_up" };
        [SerializeField] string outfitCard = "hands_up";
        [SerializeField, Tooltip("관객 머리 위 옷 이름 (CHILL)")]
        LocalizedLabel chillOutfit = new LocalizedLabel("정장", "Suit");
        [SerializeField, Tooltip("관객 머리 위 옷 이름 (SINGALONG)")]
        LocalizedLabel singalongOutfit = new LocalizedLabel("트레이닝복", "Tracksuit");
        [SerializeField, Tooltip("관객 머리 위 옷 이름 (MOSH)")]
        LocalizedLabel moshOutfit = new LocalizedLabel("검은색 옷", "Black outfit");

        [Header("3. 몰입 상태 (잔잔한 관객 → 신난 관객 → 모두)")]
        [SerializeField, Tooltip("물결 카드 둘 + 불꽃 카드 하나")]
        string[] moodHand = { "tempo_up", "open_mosh_pit", "hands_up" };
        [SerializeField, Tooltip("이 단계에 새로 들어와 리허설 끝까지 신난 채로 남는 관객")]
        CrowdPreference excitedFanPreference = CrowdPreference.Mosh;
        [SerializeField, Range(51f, 100f)] float excitedFanEngagement = 80f;
        [SerializeField, Min(2f), Tooltip("잔잔한 관객·신난 관객 박자마다 머무는 시간(초)")]
        float moodBeatSeconds = 4f;
        [SerializeField, Min(0f), Tooltip("설명 단계에서 '클릭해서 계속'이 뜨기까지 읽을 시간(초)")]
        float continueDelaySeconds = 1.5f;

        [Header("4. 미리보기 (표적 관객이 이 카드로 달아오른다)")]
        [SerializeField] string[] previewHand = { "hands_up", "tempo_up", "guitar_solo" };
        [SerializeField] string previewCard = "hands_up";
        [SerializeField, Min(0f), Tooltip("미리보기가 이만큼 보이면(또는 본 뒤 손을 떼면) 다음 설명으로 넘어간다")]
        float previewSeenSeconds = 0.6f;

        [Header("5. 불꽃 카드")]
        [SerializeField] string[] heatHand = { "pass_mic", "tempo_up", "guitar_solo" };
        [SerializeField] string heatCard = "pass_mic";

        [Header("6. 콤보 → 피버")]
        [SerializeField] string[] comboHand = { "tempo_up", "hands_up", "pass_mic" };
        [SerializeField, Min(1), Tooltip("이 단계에서 이만큼 내면 콤보가 모자라도 피버를 연다")]
        int comboMaxPlays = 2;

        [Header("7. 피버 (이만큼 낼 때까지 피버가 끝나지 않는다)")]
        [SerializeField] string[] feverHand = { "guitar_solo", "open_mosh_pit", "hands_up" };
        [SerializeField, Min(1)] int feverPlays = 3;

        [Header("끝")]
        [SerializeField, Min(0.1f)] float curtainFadeSeconds = 0.45f;
        [SerializeField, Min(0f)] float showTimeHoldSeconds = 0.9f;

        public float StartEngagement => startEngagement;
        public float HeatTargetEngagement => heatTargetEngagement;
        public float HeatOthersEngagement => heatOthersEngagement;
        public string[] FirstHand => firstHand;
        public string FirstCard => firstCard;
        public float DiscoveredSeconds => discoveredSeconds;
        public CrowdPreference OutfitTarget => outfitTarget;
        public string[] OutfitHand => outfitHand;
        public string OutfitCard => outfitCard;
        public string ChillOutfit => chillOutfit.Pick();
        public string SingalongOutfit => singalongOutfit.Pick();
        public string MoshOutfit => moshOutfit.Pick();
        public string[] MoodHand => moodHand;
        public CrowdPreference ExcitedFanPreference => excitedFanPreference;
        public float ExcitedFanEngagement => excitedFanEngagement;
        public float MoodBeatSeconds => moodBeatSeconds;
        public float ContinueDelaySeconds => continueDelaySeconds;
        public string[] PreviewHand => previewHand;
        public string PreviewCard => previewCard;
        public float PreviewSeenSeconds => previewSeenSeconds;
        public string[] HeatHand => heatHand;
        public string HeatCard => heatCard;
        public string[] ComboHand => comboHand;
        public int ComboMaxPlays => comboMaxPlays;
        public string[] FeverHand => feverHand;
        public int FeverPlays => feverPlays;
        public float CurtainFadeSeconds => curtainFadeSeconds;
        public float ShowTimeHoldSeconds => showTimeHoldSeconds;

        static FirstStageTutorialScript s_cached;

        /// <summary>Resources 에 에셋이 없으면 기본값 인스턴스를 쓴다.</summary>
        public static FirstStageTutorialScript Load()
        {
            if (s_cached != null) return s_cached;
            s_cached = Resources.Load<FirstStageTutorialScript>(ResourcePath);
            if (s_cached == null)
            {
                s_cached = CreateInstance<FirstStageTutorialScript>();
                s_cached.hideFlags = HideFlags.DontSave;
            }
            return s_cached;
        }
    }
}
