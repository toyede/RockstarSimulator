using TMPro;
using UnityEngine;

namespace ContextStage
{
    public enum AudienceReactionPreviewMode
    {
        Off = 0,
        // 알아낸 관객(맞혔다·물어봤다·취향 간파 증강)에게만 예상 반응을 띄운다.
        KnownOnly = 1,
        // 비교 기준용. 출시 후보가 아니다.
        All = 2
    }

    /// <summary>
    /// 카드 꾹 누르기 미리보기(개혁안 D)와 '알아냄' 연출 설정. 그림은 임시 에셋이며 파일만 바꿔 끼운다.
    /// </summary>
    [CreateAssetMenu(
        fileName = "AudienceReactionPreviewConfig",
        menuName = "ContextStage/Audience Reaction Preview Config")]
    public sealed class AudienceReactionPreviewConfig : ScriptableObject
    {
        [Header("모드")]
        [SerializeField] AudienceReactionPreviewMode mode = AudienceReactionPreviewMode.KnownOnly;

        [Header("타이밍")]
        [SerializeField, Min(0.15f), Tooltip(
            "꾹 누름 기준(실시간 초). 카드를 이만큼 누르고 있으면 예상 반응이 뜨고, 그 뒤에 떼면 취소된다. " +
            "이보다 짧게 눌렀다 떼면 카드를 낸다")]
        float showDelay = 0.4f;
        [SerializeField, Min(0.01f), Tooltip("나타나고 사라지는 속도 (초당 알파)")]
        float fadeSpeed = 10f;

        [Header("아이콘 (ART-05)")]
        [SerializeField] Sprite likeSprite;
        [SerializeField] Sprite neutralSprite;
        [SerializeField] Sprite dislikeSprite;
        [SerializeField, Min(0.05f), Tooltip("아이콘 높이(월드 단위)")]
        float iconWorldHeight = 0.5f;
        [SerializeField, Tooltip("반응 팝업 기준 위치에서의 보정(월드 단위). 카드를 내면 같은 자리에 실제 숫자가 뜬다")]
        Vector2 worldOffset = Vector2.zero;
        [SerializeField, Range(0f, 1f)] float alpha = 0.6f;
        [SerializeField, Range(0f, 1f), Tooltip("0 반응(시큰둥)은 다른 둘보다 흐리게")]
        float neutralAlpha = 0.38f;
        [SerializeField] Color tint = Color.white;
        [SerializeField, Tooltip("관객 스프라이트 정렬 순서에 더하는 값")]
        int sortingOrderOffset = 60;

        [Header("'알아냈다' 번쩍임 (테두리가 숨은 무대)")]
        [SerializeField, Min(0f)] float discoverFlashDuration = 0.5f;
        [SerializeField, Min(1)] int discoverFlashCount = 2;

        [Header("'알아냄' 도장 (ART-08, 비우면 런타임 임시 그림)")]
        [SerializeField] Sprite stampPlateSprite;
        [SerializeField] Sprite sparkleSprite;
        [SerializeField, Tooltip("비우면 관객 반응 숫자와 같은 글꼴")] TMP_FontAsset stampFont;
        [SerializeField] Color stampColor = new Color32(0xFF, 0xD2, 0x4A, 0xFF);
        [SerializeField, Tooltip("도장이 찍히는 순간의 효과음 id")] string stampSfx = "hey_high";
        [SerializeField, Range(0f, 0.5f), Tooltip("한 번에 여럿을 알아내면 도장마다 음을 이만큼 올린다")]
        float stampPitchStep = 0.08f;
        [SerializeField, Min(0.3f), Tooltip("도장 연출 전체 길이(실시간 초)")] float stampSeconds = 1.3f;
        [SerializeField, Min(0f), Tooltip("도장 안에 '좋아함' 얼굴이 튀어나오는 시점")] float stampFaceAt = 0.35f;
        [SerializeField, Min(0f), Tooltip("도장이 줄어들며 몸통 가운데 표시로 내려앉기 시작하는 시점")]
        float stampLandAt = 0.9f;
        [SerializeField, Min(0.1f), Tooltip("도장 높이(월드 단위)")] float stampWorldHeight = 0.5f;
        [SerializeField, Tooltip("반응 숫자 자리에서 도장까지의 보정(월드 단위). 머리 위 'LOVE IT!' 글자를 가리지 않을 만큼 띄운다")]
        Vector2 stampOffset = new Vector2(0f, 0.85f);
        [SerializeField, Min(0f), Tooltip("여럿을 동시에 알아냈을 때 도장 사이 간격(초)")] float stampStagger = 0.12f;
        [SerializeField, Min(1), Tooltip("한 장으로 이보다 많이 알아내면 나머지는 도장 없이 표시만 붙는다")]
        int maxStampsAtOnce = 3;

        [Header("알아낸 관객 표시 (몸통 가운데, 항상)")]
        [SerializeField, Tooltip("비우면 런타임 임시 눈 그림")] Sprite knownMarkSprite;
        [SerializeField, Min(0.05f)] float knownMarkWorldHeight = 0.22f;
        [SerializeField, Range(0f, 1f)] float knownMarkAlpha = 0.85f;
        [SerializeField, Tooltip("관객 몸통 정렬 순서에 더하는 값. 몸통과 같은 레이어라 튜토리얼 딤을 함께 따른다")]
        int knownMarkSortingOffset = 2;

        [Header("튜토리얼을 건너뛴 플레이어 안내")]
        [SerializeField, Min(0f), Tooltip("처음 알아냈을 때 '꾹 누르면 미리보기' 안내를 한 번 띄우는 시간(초). 0이면 끈다")]
        float firstDiscoveryHintSeconds = 3.5f;

        public AudienceReactionPreviewMode Mode => mode;
        public float ShowDelay => Mathf.Max(0f, showDelay);
        public float FadeSpeed => Mathf.Max(0.01f, fadeSpeed);
        public float IconWorldHeight => Mathf.Max(0.05f, iconWorldHeight);
        public Vector2 WorldOffset => worldOffset;
        public float Alpha => alpha;
        public float NeutralAlpha => neutralAlpha;
        public Color Tint => tint;
        public int SortingOrderOffset => sortingOrderOffset;
        public float DiscoverFlashDuration => Mathf.Max(0f, discoverFlashDuration);
        public int DiscoverFlashCount => Mathf.Max(1, discoverFlashCount);
        public Sprite StampPlateSprite => stampPlateSprite;
        public Sprite SparkleSprite => sparkleSprite;
        public TMP_FontAsset StampFont => stampFont;
        public Color StampColor => stampColor;
        public string StampSfx => stampSfx;
        public float StampPitchStep => stampPitchStep;
        public float StampSeconds => Mathf.Max(0.3f, stampSeconds);
        public float StampFaceAt => Mathf.Clamp(stampFaceAt, 0f, StampSeconds);
        public float StampLandAt => Mathf.Clamp(stampLandAt, 0f, StampSeconds - 0.05f);
        public float StampWorldHeight => Mathf.Max(0.1f, stampWorldHeight);
        public Vector2 StampOffset => stampOffset;
        public float StampStagger => Mathf.Max(0f, stampStagger);
        public int MaxStampsAtOnce => Mathf.Max(1, maxStampsAtOnce);
        public Sprite KnownMarkSprite => knownMarkSprite;
        public float KnownMarkWorldHeight => Mathf.Max(0.05f, knownMarkWorldHeight);
        public float KnownMarkAlpha => knownMarkAlpha;
        public int KnownMarkSortingOffset => knownMarkSortingOffset;
        public float FirstDiscoveryHintSeconds => Mathf.Max(0f, firstDiscoveryHintSeconds);

        /// <summary>예상 반응의 부호로 얼굴을 고른다. +는 좋아함, 0은 시큰둥, −는 싫어함.</summary>
        public Sprite SpriteFor(int reactionValue) =>
            reactionValue > 0 ? likeSprite : reactionValue < 0 ? dislikeSprite : neutralSprite;

        public float AlphaFor(int reactionValue) => reactionValue == 0 ? neutralAlpha : alpha;
    }
}
