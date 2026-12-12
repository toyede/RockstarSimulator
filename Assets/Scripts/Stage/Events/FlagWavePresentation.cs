using System.Collections.Generic;
using UnityEngine;

namespace ContextStage
{
    // World-space props: the fan's own body/hand occludes the bottom of each staff.
    internal sealed class FlagWavePresentation
    {
        const string Root = "UI/MissionArt/wave_";
        readonly Sprite[] _ivory = new Sprite[6], _gold = new Sprite[6];
        readonly SpriteRenderer[] _staff = new SpriteRenderer[2], _cloth = new SpriteRenderer[2];
        readonly bool[] _answered = new bool[2];
        readonly float[] _pop = new float[2];
        readonly AudienceId[] _attached = new AudienceId[2];
        readonly float[] _arrival = new float[2];
        readonly List<(AudienceMemberActor actor, AudienceId id)> _wave = new();
        FlagWaveRule _rule;
        AudienceRosterPresenter _presenter;
        AudienceReactionPreview _preview;
        Camera _camera;
        float _age, _outro;
        int _nextJump;

        public FlagWavePresentation()
        {
            var pole = Resources.Load<Sprite>(Root + "staff");
            for (int i = 0; i < 6; i++)
            {
                _ivory[i] = Resources.Load<Sprite>(Root + $"ivory_{i:00}");
                _gold[i] = Resources.Load<Sprite>(Root + $"gold_{i:00}");
            }
            for (int i = 0; i < 2; i++)
            {
                var pivot = new GameObject("FlagBearer" + i).transform;
                _staff[i] = Part("Pole", pivot, new Vector3(0, .64f));
                _staff[i].sprite = pole;
                _cloth[i] = Part("Pennant", pivot, new Vector3(.33f, 1.005f));
                pivot.gameObject.SetActive(false);
            }
        }

        static SpriteRenderer Part(string name, Transform pivot, Vector3 offset)
        {
            var part = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            part.transform.SetParent(pivot, false);
            part.transform.localPosition = offset;
            return part;
        }

        public bool IsGold(int i) => _answered[i];

        public void Begin(FlagWaveRule rule)
        {
            _rule = rule;
            _presenter = Object.FindFirstObjectByType<AudienceRosterPresenter>();
            _preview = Object.FindFirstObjectByType<AudienceReactionPreview>();
            _camera = Camera.main;
            _wave.Clear();
            _nextJump = 0;
            _age = 0;
            _outro = -1;
            for (int i = 0; i < 2; i++)
            {
                _answered[i] = false;
                _pop[i] = 0;
                _arrival[i] = .15f * i;
                _attached[i] = rule.TargetAt(i);
            }
        }

        public void Finish(bool success)
        {
            _outro = 0;
            if (!success || _presenter == null || !AudienceRosterSystem.HasInstance) return;
            foreach (var member in AudienceRosterSystem.Instance.Members)
                if (_presenter.TryGetActor(member.Id, out var actor) && actor != null)
                    _wave.Add((actor, member.Id));
            _wave.Sort((a, b) => a.actor.transform.position.x.CompareTo(b.actor.transform.position.x));
        }

        public void Tick()
        {
            if (_rule == null || _presenter == null) { Hide(); return; }
            float dt = Time.deltaTime;
            _age += dt;
            if (_outro >= 0)
            {
                _outro += dt;
                while (_nextJump < _wave.Count && _outro >= .32f * _nextJump / _wave.Count)
                {
                    var (fan, id) = _wave[_nextJump++];
                    if (fan != null && fan.BoundId == id) fan.PlayFlagCheer();
                }
            }
            for (int i = 0; i < 2; i++) Draw(i, dt);
        }

        bool PreviewLikes(AudienceId id)
        {
            return _preview != null && _preview.CurrentCard != null && _preview.IsVisibleFor(id) &&
                AudienceRosterSystem.HasInstance && AudienceRosterSystem.Instance.TryGet(id, out var fan) &&
                CardSystem.HasInstance &&
                CardSystem.Instance.TryPreviewAudienceReaction(_preview.CurrentCard, fan, out var r) && r.Value > 0;
        }

        void Draw(int i, float dt)
        {
            var pivot = _staff[i].transform.parent;
            var id = _rule.TargetAt(i);
            if (id != _attached[i])
            {
                _arrival[i] = _age;
                _attached[i] = id;
            }
            bool justCheered = !_answered[i] && _rule.Cheered(i);
            _answered[i] = _rule.Cheered(i);
            if (!_presenter.TryGetActor(id, out var actor) || actor == null || actor.BoundId != id ||
                !actor.isActiveAndEnabled || !actor.CharacterRenderer.enabled || _age < _arrival[i])
            {
                pivot.gameObject.SetActive(false);
                return;
            }

            if (justCheered)
            {
                _pop[i] = .34f;
                actor.PlayFlagCheer();
            }
            _pop[i] = Mathf.Max(0, _pop[i] - dt);
            bool glint = !_answered[i] && PreviewLikes(id);
            bool urgent = !_answered[i] && _rule.Remaining < 2f;
            float amount = Mathf.SmoothStep(0, 1, (_age - _arrival[i]) / .18f)
                * (1 - Mathf.SmoothStep(0, 1, (_outro - .35f) / .28f));
            float bounce = Mathf.Sin(_pop[i] * Mathf.PI / .34f);
            var body = actor.CharacterRenderer;
            Bounds bounds = body.bounds;
            float side = i == 0 ? -1f : 1f;
            float screenX = _camera != null ? _camera.WorldToViewportPoint(bounds.center).x : .5f;
            if (screenX > .635f) side = -1;
            else if (screenX < .18f) side = 1;
            Vector3 grip = bounds.center;
            grip.y -= bounds.size.y * .14f;
            grip.x += side * bounds.size.x * .18f;
            float height = bounds.size.y * 1.72f;
            float lean = -side * 11f;
            if (_camera != null && _camera.orthographic)
            {
                var pos = _camera.WorldToViewportPoint(grip);
                float viewportHeight = _camera.orthographicSize * 2;
                float rise = Mathf.Clamp((.94f - pos.y) * viewportHeight, bounds.size.y, height);
                float reach = Mathf.Tan(lean * Mathf.Deg2Rad) * rise;
                float span = viewportHeight * _camera.aspect;
                // Tip leans toward the free space. Keep the lower end at the same shoulder.
                reach = Mathf.Clamp(reach, (pos.x - .60f) * span, (pos.x - .16f) * span);
                lean = Mathf.Clamp(Mathf.Atan2(reach, rise) * Mathf.Rad2Deg, -32, 46);
                height = rise / Mathf.Cos(lean * Mathf.Deg2Rad);
            }
            float flutter = Mathf.Sin(_age * (urgent ? 12 : 6) + i * 2);
            pivot.gameObject.SetActive(true);
            pivot.SetPositionAndRotation(grip, Quaternion.Euler(0, 0, lean + flutter * 2f));
            float scale = height / 1.28f * (.62f + amount * .38f) * (1 + bounce * .09f);
            pivot.localScale = Vector3.one * scale;
            _cloth[i].transform.localScale = Vector3.one * Mathf.Cos(lean * Mathf.Deg2Rad)
                * (glint ? 1.14f + .05f * flutter : 1);
            _cloth[i].transform.localPosition = new Vector3(.33f * _cloth[i].transform.localScale.x, 1.005f);
            _cloth[i].sprite = (_answered[i] ? _gold : _ivory)[((int)(_age * 11) + i * 2) % 6];
            _staff[i].sortingLayerID = _cloth[i].sortingLayerID = body.sortingLayerID;
            _staff[i].sortingOrder = _cloth[i].sortingOrder = body.sortingOrder - 1;
            float alpha = amount * body.color.a;
            _staff[i].color = new Color(1, 1, 1, alpha);
            _cloth[i].color = glint ? new Color(.67f, 1, .85f, alpha) :
                urgent ? new Color(1, .78f + .22f * flutter, .75f + .25f * flutter, alpha) : _staff[i].color;
        }

        public void Hide()
        {
            foreach (var part in _staff)
                if (part != null) part.transform.parent.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            foreach (var part in _staff)
                if (part != null) Object.Destroy(part.transform.parent.gameObject);
        }
    }
}
