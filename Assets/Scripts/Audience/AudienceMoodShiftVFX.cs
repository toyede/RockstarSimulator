using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 개혁안 B2. 관객 자세가 바뀌는 순간 머리 옆에 짧은 프레임 연출(달아오름 불꽃·식음 김)을 띄운다.
    /// 점수와 몰입도에는 영향이 없다. AudienceMemberActor 가 자세 변화를 감지해 Play 를 부른다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudienceMoodShiftVFX : MonoBehaviour
    {
        [SerializeField] AudienceMoodShiftConfig config;

        // 여러 관객이 같은 프레임에 바뀌면 효과음은 종류별로 한 번만 낸다.
        static int _lastHeatUpSfxFrame = -1;
        static int _lastCoolDownSfxFrame = -1;

        SpriteRenderer _renderer;
        Sprite[] _frames;
        bool _heatUp;
        bool _pending;
        bool _playing;
        float _wait;
        float _elapsed;
        Vector3 _worldAnchor;
        int _sortingOrder;
        int _sortingLayerId;

        public AudienceMoodShiftConfig Config => config;
        public bool IsPlaying => _pending || _playing;
        public bool LastWasHeatUp => _heatUp;

        /// <param name="worldAnchor">반응 숫자가 뜨는 머리 위 기준점</param>
        public void Play(bool heatUp, Vector3 worldAnchor, int baseSortingOrder, int sortingLayerId)
        {
            if (config == null) return;
            Sprite[] frames = config.FramesFor(heatUp);
            if (frames == null || frames.Length == 0) return;

            _frames = frames;
            _heatUp = heatUp;
            _worldAnchor = worldAnchor;
            _sortingOrder = baseSortingOrder + config.SortingOrderOffset;
            _sortingLayerId = sortingLayerId;
            _wait = config.Delay;
            _elapsed = 0f;
            _pending = true;
            _playing = false;
            if (_wait <= 0f) Begin();
        }

        public void ResetVisual()
        {
            _pending = _playing = false;
            if (_renderer != null) _renderer.enabled = false;
        }

        void Begin()
        {
            _pending = false;
            _playing = true;
            EnsureRenderer();
            _renderer.sortingLayerID = _sortingLayerId;
            _renderer.sortingOrder = _sortingOrder;
            ApplyFrame(0);
            _renderer.enabled = true;
            PlaySfxOnce();
        }

        void LateUpdate()
        {
            if (_pending)
            {
                _wait -= Time.deltaTime;
                if (_wait > 0f) return;
                Begin();
            }
            if (!_playing) return;

            _elapsed += Time.deltaTime;
            int frame = Mathf.FloorToInt(_elapsed * config.FramesPerSecond);
            if (frame >= _frames.Length)
            {
                ResetVisual();
                return;
            }
            ApplyFrame(frame);
        }

        void ApplyFrame(int index)
        {
            Sprite sprite = _frames[Mathf.Clamp(index, 0, _frames.Length - 1)];
            _renderer.sprite = sprite;

            // 관객 루트를 따라가되, 흔들림·크기 변화에는 휘둘리지 않게 월드 기준으로 맞춘다.
            Transform t = _renderer.transform;
            t.position = _worldAnchor + (Vector3)config.WorldOffset;
            t.rotation = Quaternion.identity;
            float height = sprite != null ? sprite.bounds.size.y : 0f;
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
            float scale = height > 0f ? config.WorldHeight / height / parentScale : 1f;
            t.localScale = new Vector3(scale, scale, 1f);
        }

        void EnsureRenderer()
        {
            if (_renderer != null) return;
            var go = new GameObject("Mood Shift VFX", typeof(SpriteRenderer));
            go.transform.SetParent(transform, false);
            _renderer = go.GetComponent<SpriteRenderer>();
            Material unlit = AudienceReactionPopup.UnlitIconMaterial;
            if (unlit != null) _renderer.sharedMaterial = unlit;
            _renderer.enabled = false;
        }

        void PlaySfxOnce()
        {
            string id = config.SfxFor(_heatUp);
            if (string.IsNullOrEmpty(id)) return;
            int frame = Time.frameCount;
            if (_heatUp)
            {
                if (_lastHeatUpSfxFrame == frame) return;
                _lastHeatUpSfxFrame = frame;
            }
            else
            {
                if (_lastCoolDownSfxFrame == frame) return;
                _lastCoolDownSfxFrame = frame;
            }
            Sound.Play(id, config.VolumeFor(_heatUp));
        }

        void OnDisable() => ResetVisual();
    }
}
