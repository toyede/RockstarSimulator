using System.Collections;
using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 우측 상단의 랭크 아이콘 + 목표 달성 게이지.
    ///
    /// 현재 점수를 목표 점수(PerformanceTimer.TargetScore)로 나눈 비율로 랭크를 정한다.
    /// 목표를 못 넘기면 F, 넘기면 D, 그 위로 C/B/A/S 순.
    ///
    /// 점수 숫자("4200 / 5000")는 기존 ScoreUI 가 그대로 담당한다 — 여기서는 랭크와 막대만 그린다.
    /// ScoreChanged 이벤트만 구독하므로 점수 시스템을 직접 참조하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScoreRankUI : MonoBehaviour
    {
        /// <summary>랭크 한 칸. minRatio(목표 대비 비율) 이상이면 이 랭크.</summary>
        [System.Serializable]
        public struct RankTier
        {
            [Tooltip("표시용 이름 (F/D/C/B/A/S)")]
            public string label;

            [Tooltip("목표 점수 대비 비율. 1.0 = 목표 정확히 달성, 1.1 = 110%")]
            public float minRatio;

            [Tooltip("이 랭크의 아이콘")]
            public Sprite icon;
        }

        [Header("표시 대상")]
        [SerializeField, Tooltip("랭크 아이콘을 그릴 Image")]
        Image rankImage;
        [SerializeField] Sprite fProgressSprite;
        Image _letterFill;

        [SerializeField, Tooltip("게이지 채움. Image Type = Filled, Fill Method = Vertical 이어야 한다")]
        Image gaugeFill;

        [Header("랭크 구간 (minRatio 오름차순)")]
        [SerializeField]
        RankTier[] rankTiers =
        {
            new RankTier { label = "F", minRatio = 0f },     // 목표 미달
            new RankTier { label = "D", minRatio = 1.00f },  // 목표 달성
            new RankTier { label = "C", minRatio = 1.60f },
            new RankTier { label = "B", minRatio = 2.40f },
            new RankTier { label = "A", minRatio = 3.60f },
            new RankTier { label = "S", minRatio = 5.00f },
        };

        [Header("게이지")]
        [SerializeField, Tooltip("체크하면 목표(100%)에서 게이지가 가득 찬 상태로 멈춘다. 랭크는 계속 올라간다")]
        bool clampFillAtTarget = true;

        [SerializeField, Min(0f), Tooltip("게이지가 목표값을 따라가는 속도. 0 이면 즉시")]
        float fillLerpSpeed = 6f;

        int _score;
        float _targetFill;
        int _rankIndex = -1;
        [SerializeField, Min(0f)] float cardPresentationDelay = 0.085f;
        float _lastCardPresentationAt = float.NegativeInfinity;
        Coroutine _scoreRoutine;
        UIPixelBurstEmitter _pixelVfx;

        /// <summary>지금 랭크 이름. 결과 화면에서 읽어 쓸 수 있다.</summary>
        public string CurrentRankLabel =>
            _rankIndex >= 0 && _rankIndex < rankTiers.Length ? rankTiers[_rankIndex].label : "F";

        /// <summary>목표 점수 대비 달성 비율. 목표가 0이면 0.</summary>
        public float AchievedRatio
        {
            get
            {
                int target = PerformanceTimer.TargetScore;
                return target > 0 ? (float)_score / target : 0f;
            }
        }

        void OnEnable()
        {
            ApplyCurrentBalance(rankTiers);
            if (_letterFill == null && rankImage != null && fProgressSprite != null)
            {
                _letterFill = new GameObject("F progress", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                var rect = _letterFill.rectTransform;
                rect.SetParent(rankImage.transform, false);
                // PreserveAspect pads a non-square rect according to its pivot.
                rect.pivot = rankImage.rectTransform.pivot;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _letterFill.sprite = fProgressSprite;
                _letterFill.type = Image.Type.Filled;
                _letterFill.fillMethod = Image.FillMethod.Vertical;
                _letterFill.fillOrigin = (int)Image.OriginVertical.Bottom;
                _letterFill.preserveAspect = rankImage.preserveAspect;
                _letterFill.raycastTarget = false;
            }

            if (_pixelVfx == null)
            {
                _pixelVfx = GetComponent<UIPixelBurstEmitter>();
                if (_pixelVfx == null)
                    _pixelVfx = gameObject.AddComponent<UIPixelBurstEmitter>();
            }

            EventBus.Subscribe<ScoreChanged>(OnScoreChanged);
            EventBus.Subscribe<CardPresentationStarted>(OnCardPresentationStarted);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);

            // 씬 로드 직후 이벤트가 오기 전에도 현재 점수와 맞춘다
            _score = GameManager.HasInstance ? GameManager.Instance.Score : 0;
            Refresh(instant: true);
        }

        void OnDisable()
        {
            RestoreRank();
            EventBus.Unsubscribe<ScoreChanged>(OnScoreChanged);
            EventBus.Unsubscribe<CardPresentationStarted>(OnCardPresentationStarted);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            _scoreRoutine = null;
        }

        float _rankPulse;
        Vector3 _rankRest;
        void RestoreRank()
        {
            if (rankImage && _rankPulse > 0) rankImage.rectTransform.localScale = _rankRest;
            _rankPulse = 0;
        }

        void Update()
        {
            if (_rankPulse > 0 && rankImage && GameManager.HasInstance && GameManager.Instance.IsPlaying)
            {
                _rankPulse = Mathf.Max(0, _rankPulse - Time.unscaledDeltaTime);
                float t = 1 - _rankPulse / .49f;
                float kick = Mathf.Sin(Mathf.PI * t * 3) * (1-t)*(1-t);
                rankImage.rectTransform.localScale = _rankRest * (1 + kick * .255f);
                if (_rankPulse == 0) rankImage.rectTransform.localScale = _rankRest;
            }
            if (_letterFill != null && _letterFill.enabled)
            {
                float target = Mathf.Clamp01(_targetFill);
                _letterFill.fillAmount = fillLerpSpeed <= 0 ? target : Mathf.Lerp(
                    _letterFill.fillAmount, target, 1f - Mathf.Exp(-fillLerpSpeed * Time.unscaledDeltaTime));
            }
            if (gaugeFill == null) return;

            gaugeFill.fillAmount = fillLerpSpeed <= 0f
                ? _targetFill
                : Mathf.Lerp(gaugeFill.fillAmount, _targetFill, 1f - Mathf.Exp(-fillLerpSpeed * Time.unscaledDeltaTime));
        }

        void OnScoreChanged(ScoreChanged e)
        {
            if (_scoreRoutine != null) StopCoroutine(_scoreRoutine);
            _scoreRoutine = null;
            bool followsCard =
                Time.unscaledTime - _lastCardPresentationAt < 0.1f;
            if (!followsCard || cardPresentationDelay <= 0f)
            {
                ApplyScore(e.Score, e.Delta, true);
                return;
            }

            _scoreRoutine = StartCoroutine(ApplyScoreAfterDelay(e.Score, e.Delta));
        }

        void OnCardPresentationStarted(CardPresentationStarted _) =>
            _lastCardPresentationAt = Time.unscaledTime;

        IEnumerator ApplyScoreAfterDelay(int score, int delta)
        {
            yield return new WaitForSecondsRealtime(cardPresentationDelay);
            _scoreRoutine = null;
            ApplyScore(score, delta, true);
        }

        void ApplyScore(int score, int delta, bool showVfx)
        {
            int previousRank = _rankIndex;
            _score = score;
            Refresh(instant: false);

            if (!showVfx || delta == 0 || _pixelVfx == null) return;

            RectTransform scoreOrigin = gaugeFill != null
                ? gaugeFill.rectTransform
                : rankImage != null ? rankImage.rectTransform : null;
            Color scoreColor = delta > 0
                ? new Color32(0xF9, 0xC2, 0x2B, 0xFF)
                : new Color32(0xEA, 0x4F, 0x36, 0xFF);
            int magnitude = Mathf.Abs(delta);
            int particleCount = delta > 0
                ? Mathf.Clamp(14 + magnitude / 100, 14, 24)
                : Mathf.Clamp(9 + magnitude / 150, 9, 15);
            Vector2 gaugeTip = gaugeFill != null
                ? new Vector2(0.5f, Mathf.Clamp01(_targetFill))
                : new Vector2(0.5f, 0.5f);

            _pixelVfx.EmitBurstAtNormalizedPoint(
                scoreOrigin,
                gaugeTip,
                scoreColor,
                particleCount,
                delta > 0 ? 105f : 70f,
                delta > 0 ? 245f : 165f,
                6f,
                delta > 0 ? 13f : 11f,
                0.4f,
                delta > 0 ? 0.75f : 0.62f);

            if (delta > 0)
            {
                _pixelVfx.EmitBurstAtNormalizedPoint(
                    scoreOrigin,
                    gaugeTip,
                    Color.white,
                    6,
                    145f,
                    285f,
                    4f,
                    8f,
                    0.22f,
                    0.46f);
            }

            if (_rankIndex > previousRank && rankImage != null)
            {
                RestoreRank();
                _rankRest = rankImage.rectTransform.localScale;
                _rankPulse = .49f;
                ShowAudio.Rank(_rankIndex);
                _pixelVfx.EmitBurst(
                    rankImage.rectTransform,
                    new Color32(0xFB, 0xFF, 0x86, 0xFF),
                    30,
                    145f,
                    325f,
                    8f,
                    16f,
                    0.55f,
                    0.9f);
                _pixelVfx.EmitBurst(
                    rankImage.rectTransform,
                    Color.white,
                    10,
                    190f,
                    360f,
                    5f,
                    10f,
                    0.28f,
                    0.55f);
            }
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            // 새 공연 준비에는 게이지를 즉시 0으로 되돌린다 (이전 판 잔상 제거)
            if (e.Current == GameState.Ready || e.Current == GameState.GameOver) RestoreRank();
            if (e.Current != GameState.Ready) return;
            if (_scoreRoutine != null)
            {
                StopCoroutine(_scoreRoutine);
                _scoreRoutine = null;
            }
            _score = 0;
            Refresh(instant: true);
        }

        internal bool TryNextRank(int score, int target, out string label, out int remaining)
        {
            label = null;
            remaining = 0;
            if (target <= 0 || rankTiers == null || rankTiers.Length == 0) return false;
            float ratio = (float)score / target;
            float next = float.PositiveInfinity;
            foreach (var tier in rankTiers)
            {
                if (tier.minRatio <= ratio || tier.minRatio >= next || tier.minRatio <= 0) continue;
                next = tier.minRatio;
                label = tier.label;
            }
            if (label == null) return false;
            int threshold = Mathf.RoundToInt(next * target);
            // Compare via the same float parameter as the actual rank check.
            if (rankTiers[GetRankIndex((float)threshold / target, rankTiers)].minRatio < next)
                ++threshold;
            remaining = threshold - score;
            return true;
        }

        void Refresh(bool instant)
        {
            float ratio = AchievedRatio;

            // 게이지
            _targetFill = clampFillAtTarget ? Mathf.Clamp01(ratio) : Mathf.Max(0f, ratio);
            if (instant && gaugeFill != null) gaugeFill.fillAmount = _targetFill;

            // 랭크 — 조건을 만족하는 가장 높은 구간
            int index = GetRankIndex(ratio, rankTiers);
            if (_letterFill != null)
            {
                _letterFill.enabled = rankTiers[index].label == "F";
                if (instant || index != _rankIndex) _letterFill.fillAmount = Mathf.Clamp01(ratio);
            }

            if (index == _rankIndex) return; // 같은 랭크면 스프라이트를 다시 꽂지 않는다
            _rankIndex = index;

            if (rankImage == null) return;
            Sprite icon = rankTiers[index].icon;
            rankImage.sprite = icon;
            rankImage.enabled = icon != null;
        }

        /// <summary>비율을 만족하는 가장 높은 랭크 구간의 인덱스를 고른다. 다른 UI(게임오버 팝업 등)에서도 재사용한다.</summary>
        public static int GetRankIndex(float ratio, RankTier[] tiers)
        {
            int index = 0;
            for (int i = 0; i < tiers.Length; i++)
                if (ratio >= tiers[i].minRatio && tiers[i].minRatio >= tiers[index].minRatio)
                    index = i;
            return index;
        }

        /// <summary>
        /// 랭크 아이콘 배열은 씬/프리팹에 직렬화되어 있으므로 아이콘은 보존하고
        /// 현재 공통 밸런스의 점수 경계만 라벨 기준으로 동기화한다.
        /// </summary>
        public static void ApplyCurrentBalance(RankTier[] tiers)
        {
            if (tiers == null) return;

            for (int i = 0; i < tiers.Length; i++)
            {
                RankTier tier = tiers[i];
                switch (tier.label)
                {
                    case "F": tier.minRatio = 0f; break;
                    case "D": tier.minRatio = 1f; break;
                    case "C": tier.minRatio = 1.6f; break;
                    case "B": tier.minRatio = 2.4f; break;
                    case "A": tier.minRatio = 3.6f; break;
                    case "S": tier.minRatio = 5f; break;
                    default: continue;
                }
                tiers[i] = tier;
            }
        }

#if UNITY_EDITOR
        void OnValidate() => ApplyCurrentBalance(rankTiers);
#endif
    }
}
