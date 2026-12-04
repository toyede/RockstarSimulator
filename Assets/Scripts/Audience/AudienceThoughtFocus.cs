using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    internal readonly struct AudienceThoughtFocusChanged
    {
        internal AudienceThoughtFocusChanged(CrowdPreference? preference) => Preference = preference;
        internal CrowdPreference? Preference { get; }
    }

    [DefaultExecutionOrder(250)]
    internal sealed class AudienceThoughtFocus : MonoBehaviour
    {
        internal const int ForegroundOrder = 31000;
        const float FocusTimeScale = 0.5f;
        const float FocusAudioGain = 0.32f;
        static readonly int WindowId = Shader.PropertyToID("_FocusWindow");

        Camera _camera;
        AudienceMemberActor _actor;
        MeshRenderer _screen;
        Material _material;
        float _weight;
        float _age;
        Vector2 _centre;
        static AudienceThoughtFocus _handFocusOwner;
        internal static CrowdPreference? CurrentPreference { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHandFocus()
        {
            _handFocusOwner = null;
            CurrentPreference = null;
        }

        internal void Begin(Camera camera, AudienceMemberActor actor)
        {
            if (actor == null || camera == null || !GameManager.HasInstance ||
                !GameManager.Instance.IsPlaying) return;
            if (_actor == actor && _handFocusOwner == this) return;
            _camera = camera;
            _actor = actor;
            _age = 0f;
            GameManager.Instance.SetGameplayTimeScale(this, FocusTimeScale);
            if (EnsureScreen())
                actor.SetThoughtForeground(true);
            _handFocusOwner = this;
            CurrentPreference = actor.Snapshot.Preference;
            EventBus.Raise(new AudienceThoughtFocusChanged(CurrentPreference));
        }

        internal void End()
        {
            if (_actor != null) _actor.SetThoughtForeground(false);
            _actor = null;
            if (GameManager.HasInstance) GameManager.Instance.ReleaseGameplayTimeScale(this);
            if (_handFocusOwner != this) return;
            ResetHandFocus();
            EventBus.Raise(new AudienceThoughtFocusChanged(null));
        }

        void LateUpdate()
        {
            if (_handFocusOwner == this && _actor == null) End();
            if (_actor == null && _weight <= 0f) return;
            if (_actor != null && (!_actor.isActiveAndEnabled || _camera == null ||
                !GameManager.HasInstance || !GameManager.Instance.IsPlaying)) End();

            float dt = Time.unscaledDeltaTime;
            _weight = Mathf.MoveTowards(_weight, _actor != null ? 1f : 0f, dt * 9f);
            _age += dt;
            if (AudioManager.HasInstance)
                AudioManager.Instance.SetFocusGain(Mathf.Lerp(1f, FocusAudioGain, _weight));
            if (_screen == null) return;
            _screen.enabled = _camera != null && _weight > 0f;
            if (!_screen.enabled) return;

            if (_actor != null)
            {
                var sr = _actor.CharacterRenderer;
                var point = _camera.WorldToViewportPoint(sr != null ? sr.bounds.center : _actor.transform.position);
                _centre = new Vector2(point.x, point.y);
            }

            float depth = _camera.nearClipPlane + 0.5f;
            Vector3 corner = _camera.ViewportToWorldPoint(new Vector3(0f, 0f, depth));
            Vector3 farCorner = _camera.ViewportToWorldPoint(new Vector3(1f, 1f, depth));
            Vector3 extent = _camera.transform.InverseTransformVector(farCorner - corner);
            _screen.transform.SetPositionAndRotation((corner + farCorner) * 0.5f, _camera.transform.rotation);
            _screen.transform.localScale = new Vector3(Mathf.Abs(extent.x) * 1.025f, Mathf.Abs(extent.y) * 1.025f, 1f);
            _material.SetVector(WindowId, new Vector4(_centre.x, _centre.y, _weight, _age));
        }

        bool EnsureScreen()
        {
            if (_screen != null) return true;
            Shader shader = Resources.Load<Shader>("Effects/AudienceThoughtFocus");
            if (shader == null || !shader.isSupported) return false;
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            var go = new GameObject("Audience Thought Screen", typeof(MeshFilter), typeof(MeshRenderer));
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = _camera.gameObject.layer;
            go.GetComponent<MeshFilter>().sharedMesh = LocalScreenEffectShader.SharedQuad;
            _screen = go.GetComponent<MeshRenderer>();
            _screen.sharedMaterial = _material;
            _screen.sortingLayerName = LocalScreenEffectShader.SortingLayerName;
            _screen.sortingOrder = ForegroundOrder - 1;
            _screen.enabled = false;
            return true;
        }

        void OnDisable()
        {
            End();
            _weight = 0f;
            if (_screen != null) _screen.enabled = false;
            if (AudioManager.HasInstance) AudioManager.Instance.SetFocusGain(1f);
        }

        void OnDestroy()
        {
            if (_screen != null) Destroy(_screen.gameObject);
            if (_material != null) Destroy(_material);
        }
    }
}
