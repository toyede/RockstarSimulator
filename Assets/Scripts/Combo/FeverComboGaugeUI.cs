using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 콤보 아래 가로 게이지. 평소에는 피버까지 남은 콤보를 칸(기본 5칸)으로 채우고,
    /// 피버 중에는 꽉 찬 게이지가 남은 피버 시간에 맞춰 줄어든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FeverComboGaugeUI : MonoBehaviour
    {
        [SerializeField, Tooltip("Image Type = Filled 인 채움 이미지")] Image fill;
        [SerializeField, Min(0f), Tooltip("칸이 바뀔 때 채움이 따라가는 속도. 0 이면 즉시")] float fillLerpSpeed = 14f;

        [Header("피버")]
        [SerializeField, Tooltip("피버 중 채움 밝기가 맥동하는 주기(초)")] float feverPulsePeriod = 0.45f;
        [SerializeField, Range(0f, 1f)] float feverPulseMinAlpha = 0.7f;

        int _combo;
        float _target;
        Color _fillBaseColor = Color.white;
        bool _hasBaseColor;

        int Interval => FeverSystem.HasInstance && FeverSystem.Instance.Config != null
            ? Mathf.Max(1, FeverSystem.Instance.Config.FeverComboInterval) : 5;

        bool FeverActive => FeverSystem.HasInstance && FeverSystem.Instance.IsActive;

        void OnEnable()
        {
            if (fill != null && !_hasBaseColor)
            {
                _fillBaseColor = fill.color;
                _hasBaseColor = true;
            }
            EventBus.Subscribe<ComboChanged>(OnComboChanged);
            EventBus.Subscribe<FeverStateChanged>(OnFeverStateChanged);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            _combo = ComboSystem.HasInstance ? ComboSystem.Instance.CurrentCombo : 0;
            Refresh(instant: true);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<ComboChanged>(OnComboChanged);
            EventBus.Unsubscribe<FeverStateChanged>(OnFeverStateChanged);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            if (fill != null && _hasBaseColor) fill.color = _fillBaseColor;
        }

        void OnComboChanged(ComboChanged e)
        {
            _combo = Mathf.Max(0, e.CurrentCombo);
            Refresh(instant: false);
        }

        void OnFeverStateChanged(FeverStateChanged e) => Refresh(instant: !e.IsActive);

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current != GameState.Ready) return;
            _combo = 0;
            Refresh(instant: true);
        }

        void Refresh(bool instant)
        {
            bool fever = FeverActive;
            if (!fever)
            {
                // 콤보가 5의 배수에 닿으면 같은 프레임에 피버가 시작되어 바로 꽉 찬 피버 표시로 바뀐다.
                int interval = Interval;
                _target = _combo % interval / (float)interval;
            }
            if (fill == null) return;
            if (!fever) fill.color = _fillBaseColor;
            if (instant || fillLerpSpeed <= 0f) fill.fillAmount = fever ? FeverRatio() : _target;
        }

        static float FeverRatio()
        {
            if (!FeverSystem.HasInstance) return 0f;
            float duration = FeverSystem.Instance.ActiveDuration;
            return duration > 0f ? Mathf.Clamp01(FeverSystem.Instance.Remaining / duration) : 0f;
        }

        void Update()
        {
            if (fill == null) return;
            if (FeverActive)
            {
                // 피버 중에는 남은 시간을 그대로 보여 주고, 밝기만 맥동시킨다.
                fill.fillAmount = FeverRatio();
                float pulse = 0.5f + 0.5f * Mathf.Cos(Time.unscaledTime / Mathf.Max(0.05f, feverPulsePeriod) * Mathf.PI * 2f);
                Color c = _fillBaseColor;
                c.a *= Mathf.Lerp(feverPulseMinAlpha, 1f, pulse);
                fill.color = c;
                return;
            }
            fill.fillAmount = fillLerpSpeed <= 0f
                ? _target
                : Mathf.Lerp(fill.fillAmount, _target, 1f - Mathf.Exp(-fillLerpSpeed * Time.unscaledDeltaTime));
        }
    }
}
