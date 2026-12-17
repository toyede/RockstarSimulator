using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>One scene-authored house speaker. Duplicate, move or scale it directly in Main.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
    public sealed class VenueSpeakers : MonoBehaviour
    {
        [SerializeField, Range(0, .25f)] float peak = .045f;
        [SerializeField, Min(0), Tooltip("원본 이미지 위쪽 투명 여백(px)")] int topPadding;
        [SerializeField, Min(0), Tooltip("바닥 고정점까지 아래쪽 여백(px)")] int bottomPadding = 2;
        const float Attack = .035f, Duration = .23f;

        Vector3 _restPosition, _restScale, _toFoot;
        float _time = Duration;

        void OnEnable()
        {
            _restPosition = transform.localPosition;
            _restScale = transform.localScale;
            var sr = GetComponent<SpriteRenderer>();
            float bottom = sr.sprite ? sr.localBounds.min.y + bottomPadding / sr.sprite.pixelsPerUnit : 0;
            _toFoot = transform.localRotation * Vector3.up * (bottom * _restScale.y);
            EventBus.Subscribe<CardResolved>(OnCard);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<CardResolved>(OnCard);
            if (_time < Duration) SetPulse(0);
            _time = Duration;
        }

        // Calculate the upper edge at maximum excursion, even during a pulse.
        // Start from the backdrop on every application; never clamp a previous result twice.
        internal static Rect AudienceFloor(StageSet set, Rect floor)
        {
            if (!set || floor.width <= 0 || floor.height <= 0) return floor;
            float front = floor.yMin;
            foreach (var speaker in set.GetComponentsInChildren<VenueSpeakers>())
            {
                var sr = speaker.GetComponent<SpriteRenderer>();
                if (!speaker.enabled || !sr || !sr.enabled || !sr.sprite) continue;
                Bounds bounds = sr.localBounds;
                float top = bounds.max.y - speaker.topPadding / sr.sprite.pixelsPerUnit;
                float bottom = bounds.min.y + speaker.bottomPadding / sr.sprite.pixelsPerUnit;
                bounds.SetMinMax(new Vector3(bounds.min.x, bottom, 0),
                    new Vector3(bounds.max.x, Mathf.Max(top, bottom), 0));
                var t = speaker.transform;
                float scale = 1 + speaker.peak;
                var matrix = Matrix4x4.TRS(speaker._restPosition - speaker._toFoot * speaker.peak,
                    t.localRotation, speaker._restScale * scale);
                if (t.parent) matrix = t.parent.localToWorldMatrix * matrix;
                var center = matrix.MultiplyPoint3x4(bounds.center);
                var e = bounds.extents;
                float radiusX = Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y;
                if (center.x + radiusX < floor.xMin || center.x - radiusX > floor.xMax) continue;
                float radiusY = Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y;
                front = Mathf.Max(front, center.y + radiusY);
            }
            // Never invert the walk area if a speaker is dragged beyond the stage.
            floor.yMin = Mathf.Clamp(front, floor.yMin, Mathf.Max(floor.yMin, floor.yMax - 1f));
            return floor;
        }

        void OnCard(CardResolved card)
        {
            if (card.Role == CardRole.Normal || card.Role == CardRole.Special) _time = 0;
        }

        void LateUpdate()
        {
            if (_time >= Duration) return;
            _time = GameManager.HasInstance && !GameManager.Instance.IsPlaying
                ? Duration : Mathf.Min(_time + Time.deltaTime, Duration);
            float tail = (Duration - _time) / (Duration - Attack);
            SetPulse(_time < Attack ? _time / Attack : tail * tail);
        }

        void SetPulse(float amount)
        {
            float delta = peak * amount;
            transform.localPosition = _restPosition - _toFoot * delta;
            transform.localScale = Vector3.Scale(_restScale, new Vector3(1 + delta, 1 + delta, 1));
        }
    }
}
