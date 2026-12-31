using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 공연 시간(제한시간) 바 UI. PerformanceTimeChanged 이벤트만 구독하므로
    /// PerformanceTimerSystem 을 직접 참조하지 않는다.
    ///
    /// Slider 컴포넌트를 쓰지 않는다 — Fill Area/Handle Slide Area 중첩 구조가 커스텀 스프라이트와
    /// 계속 기준점이 어긋나서, fillImage 와 handleRect 를 코드로 직접 갱신하는 방식으로 대체했다.
    ///
    /// - fillImage: Background 와 동일하게 부모에 꽉 채워 겹쳐두고, Image Type 을 Filled/Horizontal/Origin Left 로 설정.
    ///   fillAmount 만 갱신하므로 앵커가 어긋날 여지가 없다.
    /// - handleRect: 기타 아이콘. fillImage 와 같은 부모 밑에 두고 anchorMin/Max.x 를 진행률로 직접 옮긴다
    ///   (0 = 부모 좌측 끝, 1 = 부모 우측 끝. Slider 의 handleRect 이동 방식과 동일한 원리).
    /// - valueText: 남은 시간을 mm:ss 형식으로 표시
    /// </summary>
    public class PerformanceTimerUI : MonoBehaviour
    {
        [SerializeField] Image fillImage;
        [SerializeField] RectTransform handleRect;
        [SerializeField] Text valueText;

        [Header("표시 방식")]
        [SerializeField, Tooltip("켜면 가득 찬 상태로 시작해 시간이 지날수록 줄어든다. 끄면(기본) 빈 상태로 시작해 차오른다.")]
        bool countDown = false;

        UIPixelBurstEmitter _pixelVfx;
        float _nextDustAt;
        AugmentCardVFX _extensionVfx;
        RectTransform _pulseRoot;
        Vector3 _baseScale;
        Quaternion _baseRotation;
        Color _baseFillColor;
        Color _baseTextColor;
        float _pulseStart = -1f;
        bool _pulsing;
        [Header("마지막 시간 경고 (BGM 속도는 유지)")]
        [SerializeField] bool urgencyVisual = true;
        float _remaining;
        [Header("제한시간 단축 연출 (전력 질주)")]
        [SerializeField, Min(0.1f), Tooltip("전력 질주 문구가 사라지기 시작하기 전에 끝나도록 짧게 둔다")] float shortenDuration = 0.4f;
        [SerializeField] Color shortenColor = new Color32(0xEA, 0x4F, 0x36, 255);
        float _shortenFrom, _shortenTo, _shortenAge = -1f;
        Quaternion _shortenBaseRotation;
        // 전력 질주처럼 시간이 줄면 게이지는 줄기 전 길이를 기준으로 그린다. 0이면 현재 길이 기준.
        float _gaugeFullDuration;
        bool _urgentCaptured;
        Vector3 _urgentScale;
        Color _urgentFillColor;
        Color _urgentTextColor;
        public RectTransform VisualAnchor => valueText != null
            ? valueText.rectTransform : handleRect != null ? handleRect : transform as RectTransform;

        void OnEnable()
        {
            if (!_urgentCaptured)
            {
                _urgentScale = transform.localScale;
                _urgentFillColor = fillImage != null ? fillImage.color : Color.white;
                _urgentTextColor = valueText != null ? valueText.color : Color.white;
                _urgentCaptured = true;
            }
            if (_pixelVfx == null)
            {
                _pixelVfx = GetComponent<UIPixelBurstEmitter>();
                if (_pixelVfx == null)
                    _pixelVfx = gameObject.AddComponent<UIPixelBurstEmitter>();
            }
            _nextDustAt = 0f;

            EventBus.Subscribe<PerformanceTimeChanged>(OnTimeChanged);
            EventBus.Subscribe<PerformanceTimeExtended>(OnTimeExtended);
            EventBus.Subscribe<PerformanceTimeShortened>(OnTimeShortened);
            EventBus.Subscribe<GameStateChanged>(OnVisualStateChanged);

            // 씬 로드 직후 이벤트가 오기 전에도 현재값과 동기화
            if (PerformanceTimerSystem.HasInstance)
            {
                var t = PerformanceTimerSystem.Instance;
                Refresh(t.Elapsed, t.Duration, t.Normalized);
            }
            else
            {
                Refresh(0f, 0f, 0f);
            }
        }

        void OnDisable()
        {
            if (_clock) _clock.Stop();
            EventBus.Unsubscribe<PerformanceTimeChanged>(OnTimeChanged);
            EventBus.Unsubscribe<PerformanceTimeExtended>(OnTimeExtended);
            EventBus.Unsubscribe<PerformanceTimeShortened>(OnTimeShortened);
            EventBus.Unsubscribe<GameStateChanged>(OnVisualStateChanged);
            ResetExtensionVisual();
            EndShorten();
        }

        void OnDestroy()
        {
            if (_extensionVfx != null) Destroy(_extensionVfx.gameObject);
        }

        void OnVisualStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready || e.Current == GameState.GameOver) ResetExtensionVisual();
            if (e.Current == GameState.Ready) _gaugeFullDuration = 0f;
        }

        void OnTimeExtended(PerformanceTimeExtended e)
        {
            if (e.Seconds <= 0f) return;
            RestorePulse();
            RestoreUrgency();
            if (_extensionVfx == null) _extensionVfx = AugmentCardVFX.Create(transform);
            if (_extensionVfx != null)
                _extensionVfx.FloatPluses(VisualAnchor, Mathf.RoundToInt(e.Seconds), 0.48f);
            if (!_pulsing)
            {
                _pulseRoot = transform as RectTransform;
                if (_pulseRoot == null) return;
                _baseScale = _pulseRoot.localScale;
                _baseRotation = _pulseRoot.localRotation;
                if (fillImage != null) _baseFillColor = fillImage.color;
                if (valueText != null) _baseTextColor = valueText.color;
            }
            _pulsing = true;
            _pulseStart = Time.unscaledTime + 0.48f;
        }

        void OnTimeShortened(PerformanceTimeShortened e)
        {
            if (e.ToSeconds >= e.FromSeconds) return;
            RestorePulse();
            RestoreUrgency();
            _shortenFrom = e.FromSeconds;
            _shortenTo = e.ToSeconds;
            _gaugeFullDuration = e.FromSeconds;
            if (_shortenAge < 0f) _shortenBaseRotation = transform.localRotation;
            _shortenAge = 0f;
        }

        /// <summary>남은 시간 숫자를 굴려 내리며 시계를 붉게 흔든다. 실제 시간은 이미 줄어 있다.</summary>
        void UpdateShorten()
        {
            _shortenAge += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_shortenAge / shortenDuration);
            float eased = 1f - (1f - t) * (1f - t);
            if (valueText != null)
            {
                int totalSeconds = Mathf.CeilToInt(Mathf.Lerp(_shortenFrom, _shortenTo, eased));
                valueText.text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
                valueText.color = Color.Lerp(shortenColor, _urgentTextColor, t * t);
            }
            // 숫자가 굴러 내려가는 만큼 게이지도 함께 움직여, 공연이 줄어든 지점에서 시작하게 보인다.
            float shown = Mathf.Lerp(_shortenFrom, _shortenTo, eased);
            ApplyGauge(GaugeFill(shown, _shortenTo));
            if (fillImage != null) fillImage.color = Color.Lerp(shortenColor, _urgentFillColor, t * t);
            float shake = Mathf.Sin(t * Mathf.PI * 10f) * 6f * (1f - t);
            transform.localRotation = _shortenBaseRotation * Quaternion.Euler(0f, 0f, shake);
            transform.localScale = _urgentScale * (1f + Mathf.Sin(t * Mathf.PI) * 0.12f);
            if (t >= 1f) EndShorten();
        }

        void EndShorten()
        {
            if (_shortenAge < 0f) return;
            _shortenAge = -1f;
            transform.localRotation = _shortenBaseRotation;
            RestoreUrgency();
            if (PerformanceTimerSystem.HasInstance)
            {
                var timer = PerformanceTimerSystem.Instance;
                Refresh(timer.Elapsed, timer.Duration, timer.Normalized);
            }
        }

        void Update()
        {
            UpdateClock();
            if (_shortenAge >= 0f)
            {
                UpdateShorten();
                return;
            }
            if (!_pulsing || _pulseRoot == null)
            {
                UpdateUrgency();
                return;
            }
            float elapsed = Time.unscaledTime - _pulseStart;
            if (elapsed < 0f) return;
            float t = Mathf.Clamp01(elapsed / 0.85f);
            float envelope = Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 2f)) * (1f - t);
            _pulseRoot.localScale = _baseScale * (1f + envelope * 0.2f);
            _pulseRoot.localRotation = _baseRotation * Quaternion.Euler(0f, 0f,
                Mathf.Sin(t * Mathf.PI * 8f) * 4f * (1f - t));
            Color flash = Color.Lerp(Color.white, AugmentCardVFX.Gold,
                0.5f + Mathf.Sin(elapsed * 24f) * 0.5f);
            if (fillImage != null) fillImage.color = Color.Lerp(_baseFillColor, flash, (1f - t) * 0.8f);
            if (valueText != null) valueText.color = Color.Lerp(_baseTextColor, flash, 1f - t);
            if (t >= 1f) RestorePulse();
        }

        void RestorePulse()
        {
            if (!_pulsing) return;
            if (_pulseRoot != null)
            {
                _pulseRoot.localScale = _baseScale;
                _pulseRoot.localRotation = _baseRotation;
            }
            if (fillImage != null) fillImage.color = _baseFillColor;
            if (valueText != null) valueText.color = _baseTextColor;
            _pulsing = false;
        }

        void ResetExtensionVisual()
        {
            RestorePulse();
            RestoreUrgency();
            if (_extensionVfx != null) _extensionVfx.Clear();
        }

        void RestoreUrgency()
        {
            if (!_urgentCaptured) return;
            transform.localScale = _urgentScale;
            if (fillImage != null) fillImage.color = _urgentFillColor;
            if (valueText != null) valueText.color = _urgentTextColor;
        }

        void UpdateUrgency()
        {
            if (!GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            if (!urgencyVisual || _remaining <= 0f || _remaining > 15f || TutorialFlow.IsRunning)
            {
                RestoreUrgency();
                return;
            }
            bool critical = _remaining <= 5f;
            float pulse = 0.5f + Mathf.Sin(Time.time * (critical ? 12f : 6f)) * 0.5f;
            transform.localScale = _urgentScale * (1f + pulse * (critical ? 0.09f : 0.035f));
            Color warning = critical ? new Color32(0xEA, 0x4F, 0x36, 255) : new Color32(0xF9, 0xC2, 0x2B, 255);
            if (fillImage != null) fillImage.color = Color.Lerp(_urgentFillColor, warning, pulse * 0.7f);
            if (valueText != null) valueText.color = Color.Lerp(_urgentTextColor, warning, pulse * 0.85f);
        }

        AudioSource _clock;
        static readonly AnimationCurve ClockRate = new AnimationCurve(
            new Keyframe(1, 2.2f), new Keyframe(2, 2f), new Keyframe(3, 1.85f),
            new Keyframe(5, 1.6f), new Keyframe(6, 1.45f), new Keyframe(8, 1.3f),
            new Keyframe(10, 1.15f), new Keyframe(12, 1.05f), new Keyframe(15, 1f));

        void UpdateClock()
        {
            if (_remaining <= 0 || _remaining > 15 || TutorialFlow.IsRunning ||
                !GameManager.HasInstance || !AudioManager.HasInstance || _shortenAge >= 0)
            {
                if (_clock && (_clock.isPlaying || _clock.timeSamples != 0)) _clock.Stop();
                return;
            }
            if (!GameManager.Instance.IsPlaying || PerformanceTimer.IsPaused || Time.timeScale <= 0)
            {
                if (_clock && _clock.isPlaying) _clock.Pause();
                return;
            }
            if (!_clock)
            {
                _clock = gameObject.AddComponent<AudioSource>();
                _clock.playOnAwake = false;
                _clock.loop = true;
                _clock.spatialBlend = 0;
                _clock.clip = Resources.Load<AudioClip>("Show/Night/LastSeconds");
            }
            if (!_clock.clip) return;
            _clock.pitch = ClockRate.Evaluate(_remaining);
            _clock.volume = Mathf.Lerp(.85f, .45f, _remaining / 15f) * Sound.SfxVolume * Sound.MasterVolume;
            if (!_clock.isPlaying)
            {
                if (_clock.timeSamples > 0) _clock.UnPause();
                else _clock.Play();
            }
        }

        void OnTimeChanged(PerformanceTimeChanged e)
        {
            Refresh(e.Elapsed, e.Duration, e.Normalized);
        }

        void Refresh(float elapsed, float duration, float normalized)
        {
            _remaining = Mathf.Max(0f, duration - elapsed);
            ApplyGauge(GaugeFill(_remaining, duration));

            if (valueText != null)
            {
                float remaining = Mathf.Max(0f, duration - elapsed);
                int totalSeconds = Mathf.CeilToInt(remaining);
                int minutes = totalSeconds / 60;
                int seconds = totalSeconds % 60;
                valueText.text = $"{minutes:00}:{seconds:00}";
            }

            EmitTimerDust(elapsed, duration);
        }

        float GaugeFill(float remaining, float duration)
        {
            float full = Mathf.Max(duration, _gaugeFullDuration);
            float left = full > 0f ? Mathf.Clamp01(remaining / full) : 0f;
            return countDown ? left : 1f - left;
        }

        void ApplyGauge(float t)
        {
            if (fillImage != null) fillImage.fillAmount = t;
            if (handleRect != null)
            {
                handleRect.anchorMin = new Vector2(t, handleRect.anchorMin.y);
                handleRect.anchorMax = new Vector2(t, handleRect.anchorMax.y);
            }
        }

        void EmitTimerDust(float elapsed, float duration)
        {
            if (_pixelVfx == null || handleRect == null || duration <= 0f) return;
            if (!GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            if (TutorialFlow.IsRunning) return;

            float remaining = Mathf.Max(0f, duration - elapsed);
            if (remaining <= 0f || Time.unscaledTime < _nextDustAt) return;

            float interval = remaining <= 5f ? 0.06f : remaining <= 15f ? 0.08f : 0.12f;
            _nextDustAt = Time.unscaledTime + interval;

            Color color = remaining <= 5f
                ? new Color32(0xEA, 0x4F, 0x36, 0xE6)
                : remaining <= 15f
                    ? new Color32(0xF9, 0xC2, 0x2B, 0xD9)
                    : new Color32(0xC7, 0xDC, 0xD0, 0xA6);
            _pixelVfx.EmitDust(handleRect, color, remaining <= 5f ? 2 : 1);
        }
    }
}
