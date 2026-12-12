using UnityEngine;
using UnityEngine.UI;
using TMPro;
using GameJamKit;

namespace ContextStage
{
    // One reusable, non-interactive receipt. A guest hit can overlap a boss mission;
    // keep its reward below the mission line instead of competing for the centre.
    internal sealed class ShowReceipt : MonoBehaviour
    {
        static readonly Color32 Gold = new(255, 209, 79, 255);
        static readonly Color32 Red = new(255, 102, 92, 255);
        static readonly Color32 Ink = new(22, 14, 29, 245);
        Image _flash;
        Material _material;
        UIPixelBurstEmitter _burst;
        RectTransform _ticket;
        CanvasGroup _fade;
        MissionAssistPixel _plate;
        TMP_Text _title, _detail, _extra;
        float _age, _hold, _flashDuration;
        bool _mission, _won;

        static RectTransform Node(Transform parent, string name, float w, float h, float y = 0)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(0, y);
            return rect;
        }

        public void Build(TMP_FontAsset font)
        {
            _burst = gameObject.AddComponent<UIPixelBurstEmitter>();
            var full = Node(transform, "RewardSweep", 0, 0);
            full.anchorMin = Vector2.zero;
            full.anchorMax = Vector2.one;
            _flash = full.gameObject.AddComponent<Image>();
            _flash.raycastTarget = false;
            Shader shader = Resources.Load<Shader>("Effects/ShowFlash");
            if (shader && shader.isSupported) _flash.material = _material = new Material(shader);
            _ticket = Node(transform, "Receipt", 616, 118);
            _ticket.anchorMin = _ticket.anchorMax = new Vector2(.5f, .836f);
            _fade = _ticket.gameObject.AddComponent<CanvasGroup>();
            _fade.blocksRaycasts = false;
            _plate = _ticket.gameObject.AddComponent<MissionAssistPixel>();
            _plate.raycastTarget = false;
            TMP_Text Line(string name, int y, int size)
            {
                var txt = Node(_ticket, name, 572, size+12, y).gameObject.AddComponent<TextMeshProUGUI>();
                if (font) txt.font = font;
                txt.alignment = TextAlignmentOptions.Center;
                txt.textWrappingMode = TextWrappingModes.NoWrap;
                txt.enableAutoSizing = true;
                txt.fontSizeMax = size;
                txt.fontSizeMin = 15;
                txt.raycastTarget = false;
                return txt;
            }
            _title = Line("Outcome", 25, 41);
            _detail = Line("Reward", -23, 32);
            _extra = Line("SecondReward", -46, 23);
            Clear();
        }

        public void Clear()
        {
            _ticket.gameObject.SetActive(false);
            _flash.enabled = false;
            enabled = false;
        }

        public void Play(string headline, string detail, bool won, bool mission, bool restored = false)
        {
            bool together = enabled && _mission != mission && _age < 1.1f;
            if (together && !mission)
            {
                Combine(headline, detail);
                return;
            }
            string prior = together ? _title.text : null;
            string reward = together ? _detail.text : null;
            _mission = mission;
            _won = won;
            _age = 0;
            _hold = restored ? 1.65f : mission ? 1.34f : 1.04f;
            _flashDuration = won ? restored ? .85f : .62f : .38f;
            _title.text = headline;
            _title.color = won ? Gold : Red;
            _title.rectTransform.anchoredPosition = Vector2.up * 25;
            _detail.text = detail;
            _detail.rectTransform.anchoredPosition = Vector2.down * 23;
            _ticket.sizeDelta = new Vector2(616,118);
            _extra.gameObject.SetActive(false);
            _plate.Set(MissionAssistPixel.Shape.Plate, Ink, won ? Gold : Red);
            _ticket.gameObject.SetActive(true);
            if (together) Combine(prior, reward);
            if (_material) _material.SetFloat("_Win", won ? 1 : 0);
            _flash.enabled = true;
            enabled = true;
            Animate();

            // VFX must not advance the gameplay random stream.
            var random = Random.state;
            try
            {
                int count = won ? restored ? 36 : 24 : 12;
                for (int i = 0; i < 2; i++)
                    _burst.EmitBurstAtNormalizedPoint(_ticket, new Vector2(i,.55f),
                        won ? Gold : Red, count, 145, 535, 5, 15, .32f, .91f);
                if (won) _burst.EmitBurst(_ticket, Color.white, 18, 220, 630, 4, 9, .25f, .64f);
            }
            finally { Random.state = random; }
            if (!won) CameraShake.Shake(mission ? .63f : .33f);
            else if (restored) CameraShake.Shake(.34f);
        }

        void Combine(string title, string reward)
        {
            _ticket.sizeDelta = new Vector2(616,146);
            _title.rectTransform.anchoredPosition = Vector2.up * 39;
            _detail.rectTransform.anchoredPosition = Vector2.down * 7;
            _extra.gameObject.SetActive(true);
            _extra.text = title + "  ·  " + reward;
            _extra.color = Gold;
            _hold = Mathf.Max(_age + 1.04f, _hold);
        }

        void Update()
        {
            if (GameManager.HasInstance && GameManager.Instance.State == GameState.Paused) return;
            // Importing the first material or audio clip can stall a frame in the editor.
            // Never spend the entire readable hold in a single frame.
            _age += Mathf.Min(.075f, Time.unscaledDeltaTime);
            if (_age >= _hold + .26f) { Clear(); return; }
            Animate();
        }

        void Animate()
        {
            float leave = Mathf.SmoothStep(0,1,(_age-_hold)/.26f);
            _fade.alpha = 1 - leave;
            float scale = _age < .1f ? Mathf.Lerp(.76f,1.08f,_age/.1f) :
                Mathf.SmoothStep(1.08f,1,(_age-.1f)/.18f);
            _ticket.localScale = Vector3.one * scale;
            float shake = _won ? 0 : Mathf.Sin(_age*87) * 13 * Mathf.Clamp01(1-_age/.24f);
            _ticket.anchoredPosition = new Vector2(shake, leave*48 - 22*Mathf.Clamp01(1-_age/.12f));
            if (!_flash.enabled) return;
            float phase = Mathf.Clamp01(_age/_flashDuration);
            float fade = 1 - Mathf.SmoothStep(0,1,phase);
            if (_material)
            {
                _material.SetFloat("_Phase", phase);
                _flash.color = new Color(1,1,1,fade);
            }
            else
            {
                Color flat = _won ? Gold : Red;
                flat.a = .13f * fade;
                _flash.color = flat;
            }
            if (phase >= 1) _flash.enabled = false;
        }

        void OnDestroy() { if (_material) Destroy(_material); }
    }
}
