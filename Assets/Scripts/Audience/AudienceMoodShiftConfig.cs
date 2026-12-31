using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 개혁안 B2. 관객 자세가 바뀌는 순간(하→상 달아오름, 상→하 식음)의 짧은 연출 설정.
    /// 머리 위에 기분을 상시 표시하지 않고, 바뀌는 순간만 알린다. 그림은 임시 에셋(ART-02)이다.
    /// </summary>
    [CreateAssetMenu(
        fileName = "AudienceMoodShiftConfig",
        menuName = "ContextStage/Audience Mood Shift Config")]
    public sealed class AudienceMoodShiftConfig : ScriptableObject
    {
        [Header("프레임 (ART-02)")]
        [SerializeField] Sprite[] heatUpFrames = new Sprite[0];
        [SerializeField] Sprite[] coolDownFrames = new Sprite[0];
        [SerializeField, Min(1f)] float framesPerSecond = 12f;

        [Header("배치")]
        [SerializeField, Min(0.05f), Tooltip("연출 높이(월드 단위)")]
        float worldHeight = 1.1f;
        [SerializeField, Tooltip("반응 숫자 자리(머리 위) 기준 보정. 숫자와 겹치지 않게 옆으로 비킨다")]
        Vector2 worldOffset = new Vector2(0.55f, -0.35f);
        [SerializeField, Tooltip("관객 스프라이트 정렬 순서에 더하는 값")]
        int sortingOrderOffset = 40;
        [SerializeField, Min(0f), Tooltip("카드 반응 숫자와 박자를 맞추는 지연(초)")]
        float delay = 0.05f;

        [Header("효과음 (여러 명이 한꺼번에 바뀌면 한 번만)")]
        [SerializeField] string heatUpSfx = "hey_high";
        [SerializeField, Range(0f, 1f)] float heatUpVolume = 0.6f;
        [SerializeField] string coolDownSfx = "";
        [SerializeField, Range(0f, 1f)] float coolDownVolume = 0.5f;

        public float FramesPerSecond => Mathf.Max(1f, framesPerSecond);
        public float WorldHeight => Mathf.Max(0.05f, worldHeight);
        public Vector2 WorldOffset => worldOffset;
        public int SortingOrderOffset => sortingOrderOffset;
        public float Delay => Mathf.Max(0f, delay);

        public Sprite[] FramesFor(bool heatUp) => heatUp ? heatUpFrames : coolDownFrames;
        public string SfxFor(bool heatUp) => heatUp ? heatUpSfx : coolDownSfx;
        public float VolumeFor(bool heatUp) => heatUp ? heatUpVolume : coolDownVolume;
    }
}
