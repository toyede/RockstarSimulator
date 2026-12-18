using System;
using TMPro;
using UnityEngine;

namespace ContextStage
{
    [CreateAssetMenu(
        fileName = "AudiencePreferenceHoverConfig",
        menuName = "ContextStage/Audience/Preference Hover Config")]
    public sealed class AudiencePreferenceHoverConfig : ScriptableObject
    {
        [Header("Timing")]
        [SerializeField, Min(0f)] float revealDelay = 1f;
        [SerializeField, Min(0f)] float dialogueDelay = 0.45f;

        [Header("Dialogue Presentation")]
        [SerializeField] TMP_FontAsset dialogueFont;
        [SerializeField] Color dialogueBackground =
            new Color32(0x2E, 0x22, 0x2F, 0xF0);
        [SerializeField, Min(0f)] float dialogueWorldOffset = 1.15f;
        [SerializeField] Vector2 dialogueSize = new Vector2(460f, 100f);
        [SerializeField, Min(12f)] float dialogueFontSize = 25f;
        [SerializeField, Min(0f)] float dialogueFadeSpeed = 12f;
        [SerializeField] bool useHangulTypewriter = true;
        [SerializeField] string typingSoundId = "ui_text";
        [SerializeField, Min(1), Tooltip("완성된 글자 몇 개마다 타이핑 효과음을 낼지 (공백·문장부호 제외)")]
        int typingSoundEvery = 1;
        [SerializeField, Min(0.005f)] float dialogueTypingInterval = 0.035f;
        [SerializeField, Min(0f)] float dialoguePunctuationDelay = 0.08f;

        [Header("Card-matched Preference Colors")]
        [SerializeField] Color chillColor =
            new Color32(0x31, 0xDF, 0xEA, 0xFF);
        [SerializeField] Color singalongColor =
            new Color32(0x64, 0x31, 0xEA, 0xFF);
        [SerializeField] Color moshColor =
            new Color32(0xF0, 0x1F, 0x1F, 0xFF);

        [Header("Outline")]
        [SerializeField, Min(0f)] float outlineThickness = 2f;

        [Header("카드 호버 미리보기 (개혁안 D)")]
        [SerializeField, Tooltip("비우면 미리보기를 끈다")]
        AudienceReactionPreviewConfig reactionPreview;

        public AudienceReactionPreviewConfig ReactionPreview => reactionPreview;

        [Header("색 칩 (개혁안 B3 첫 무대 수업)")]
        [SerializeField, Tooltip("흰색 칩. 성향 색으로 물들여 '옷 = 카드 색'을 잇는다. 임시 에셋(ART-03)")]
        Sprite colorChip;

        public Sprite ColorChip => colorChip;

        [Header("살펴본 관객의 기분 아이콘")]
        [SerializeField, Tooltip("잔잔한 관객 (~). 카드 모서리의 기분 아이콘과 같은 그림(ART-01)")]
        Sprite calmMoodIcon;
        [SerializeField, Tooltip("신난 관객 (불꽃). 카드 모서리의 기분 아이콘과 같은 그림(ART-01)")]
        Sprite excitedMoodIcon;
        [SerializeField, Min(0.1f), Tooltip("아이콘 높이(월드 단위)")]
        float inspectMoodIconHeight = 0.46f;
        [SerializeField, Tooltip("몸통 오른쪽 끝에서 띄우는 거리(월드 단위)")]
        float inspectMoodIconGap = 0.1f;

        public float InspectMoodIconHeight => Mathf.Max(0.1f, inspectMoodIconHeight);
        public float InspectMoodIconGap => inspectMoodIconGap;

        /// <summary>몰입 상태에 맞는 기분 아이콘. 잔잔·신남 두 단계만 있다.</summary>
        public Sprite MoodIconFor(AudienceEngagementStage stage) =>
            stage == AudienceEngagementStage.Excited ? excitedMoodIcon : calmMoodIcon;

        public float RevealDelay => Mathf.Max(0f, revealDelay);
        public float DialogueDelay => Mathf.Max(RevealDelay, dialogueDelay);
        public float OutlineThickness => Mathf.Max(0f, outlineThickness);
        public TMP_FontAsset DialogueFont => dialogueFont;
        public Color DialogueBackground => dialogueBackground;
        public float DialogueWorldOffset => Mathf.Max(0f, dialogueWorldOffset);
        public Vector2 DialogueSize => new Vector2(
            Mathf.Max(240f, dialogueSize.x),
            Mathf.Max(64f, dialogueSize.y));
        public float DialogueFontSize => Mathf.Max(12f, dialogueFontSize);
        public float DialogueFadeSpeed => Mathf.Max(0f, dialogueFadeSpeed);
        public bool UseHangulTypewriter => useHangulTypewriter;
        public string TypingSoundId => typingSoundId;
        public int TypingSoundEvery => Mathf.Max(1, typingSoundEvery);
        public float DialogueTypingInterval => Mathf.Max(0.005f, dialogueTypingInterval);
        public float DialoguePunctuationDelay => Mathf.Max(0f, dialoguePunctuationDelay);

        public Color GetColor(CrowdPreference preference)
        {
            switch (preference)
            {
                case CrowdPreference.Chill: return chillColor;
                case CrowdPreference.Singalong: return singalongColor;
                case CrowdPreference.Mosh: return moshColor;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(preference),
                        preference,
                        null);
            }
        }

        // Per-fan dialogue state lives with the hover controller (FanVoices), never on this shared asset.

#if UNITY_EDITOR
        void OnValidate()
        {
            revealDelay = Mathf.Max(0f, revealDelay);
            dialogueDelay = Mathf.Max(revealDelay, dialogueDelay);
            outlineThickness = Mathf.Max(0f, outlineThickness);
            dialogueWorldOffset = Mathf.Max(0f, dialogueWorldOffset);
            dialogueSize.x = Mathf.Max(240f, dialogueSize.x);
            dialogueSize.y = Mathf.Max(64f, dialogueSize.y);
            dialogueFontSize = Mathf.Max(12f, dialogueFontSize);
            dialogueFadeSpeed = Mathf.Max(0f, dialogueFadeSpeed);
            dialogueTypingInterval = Mathf.Max(0.005f, dialogueTypingInterval);
            dialoguePunctuationDelay = Mathf.Max(0f, dialoguePunctuationDelay);
        }
#endif
    }
}
