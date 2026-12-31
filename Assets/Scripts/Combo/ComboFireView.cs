using UnityEngine;
using UnityEngine.UI;
using GameJamKit;

namespace ContextStage
{
    // Read the score tier, not the multiplier charged for an individual card.
    internal sealed class ComboFireView
    {
        readonly Text _value;
        readonly RectTransform _slot;
        readonly RawImage _flame;
        readonly RawImage[] _sparks = new RawImage[3];
        readonly Texture2D _atlas;
        readonly Sprite _spark, _smoke;
        readonly StageShowDirector _show;
        readonly TextGenerator _glyphs = new TextGenerator(4);
        Vector2 _glyph;
        string _digits;
        float _scale, _age, _pulse, _burst;
        int _tier;
        bool _lost;

        internal ComboFireView(Text value, DialogueArt art, StageShowDirector show)
        {
            _show = show;
            _value = value;
            _atlas = Resources.Load<Texture2D>("Show/combo_fire");
            _spark = art.Get("Spark");
            _smoke = art.Get("Smoke");
            _slot = new GameObject("ComboFire", typeof(RectTransform)).GetComponent<RectTransform>();
            _slot.SetParent(value.transform.parent, false);
            _slot.sizeDelta = new Vector2(40,48);
            _slot.anchorMin = _slot.anchorMax = new Vector2(0,1);
            _slot.pivot = new Vector2(1,0);
            _slot.SetAsFirstSibling();
            RawImage Part(string name)
            {
                var img = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                img.rectTransform.SetParent(_slot, false);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(.5f,0);
                img.rectTransform.pivot = new Vector2(.5f,0);
                img.raycastTarget = false;
                img.enabled = false;
                return img;
            }
            _flame = Part("Flame");
            for (int i=0;i<_sparks.Length;i++) _sparks[i] = Part("Ember");
            Clear();
        }

        static void Still(RawImage image, Sprite sprite, float side)
        {
            image.enabled = sprite;
            if (!sprite) return;
            var tex = sprite.texture;
            var r = sprite.rect;
            image.texture = tex;
            image.uvRect = new Rect(r.x/tex.width,r.y/tex.height,r.width/tex.width,r.height/tex.height);
            image.rectTransform.sizeDelta = Vector2.one*side;
        }

        internal void Clear()
        {
            _slot.gameObject.SetActive(false);
            _age = _pulse = _burst = 0;
            _tier = 0;
            _lost = false;
            _digits = null;
        }

        internal void Dispose()
        {
            ((System.IDisposable)_glyphs).Dispose();
            if (_slot) Object.Destroy(_slot.gameObject);
        }

        // Each strength is tied to the actual configured multiplier. Never infer it from card counts.
        internal static int Heat(float multiplier) =>
            multiplier <= 1 ? 0 : Mathf.Clamp(Mathf.FloorToInt(multiplier), 1, 5);

        internal void Change(float multiplier, bool increased, bool lost)
        {
            int next = Heat(multiplier);
            _lost = lost && _tier > 0;
            _pulse = increased ? .09f : 0;
            if (_lost) _burst = .25f;
            else if (increased && next > _tier && next >= 2) _burst = .25f;
            else if (next < _tier) _burst = 0;
            _tier = next;
        }

        // Legacy Text uses best fit and right alignment; cache the first rendered quad on digit changes.
        void Place()
        {
            var rt = _value.rectTransform;
            float ppu = _value.pixelsPerUnit;
            if (_digits != _value.text || _scale != ppu)
            {
                _digits = _value.text;
                _scale = ppu;
                _glyph = new Vector2(-_value.preferredWidth, -16);
                if (_glyphs.Populate(_digits, _value.GetGenerationSettings(rt.rect.size)) && _glyphs.verts.Count >= 4)
                {
                    Vector3 left = _glyphs.verts[0].position;
                    for (int i=1;i<4;i++) left = Vector3.Min(left, _glyphs.verts[i].position);
                    _glyph = new Vector2(left.x, left.y) / Mathf.Max(.01f, ppu);
                }
            }
            var corner = (Vector2)rt.localPosition + Vector2.Scale(rt.localScale, _glyph);
            _slot.localPosition = new Vector3(Mathf.Round(corner.x)-8, Mathf.Round(corner.y),0);
        }

        internal void Tick(bool fever)
        {
            if (!_slot) return;
            bool on = _tier > 0 || _burst > 0;
            if (_slot.gameObject.activeSelf != on) _slot.gameObject.SetActive(on);
            if (!on || !GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            float dt = Time.deltaTime;
            bool calm = _show && _show.ReducedFlashes;
            _age += dt * (calm ? .5f : 1);
            _pulse = Mathf.Max(0, _pulse - dt);
            _burst = Mathf.Max(0, _burst - dt);
            Place();
            _flame.enabled = _tier > 0;
            if (_tier == 1)
                Still(_flame, _spark, (Mathf.FloorToInt(_age*6) & 1) == 0 ? 17 : 21);
            else if (_tier >= 2)
            {
                _flame.enabled = _atlas;
                int fps = _tier == 2 ? 8 : _tier == 3 ? 10 : 12;
                int frame = Mathf.FloorToInt(_age*fps) % 8;
                _flame.texture = _atlas;
                _flame.uvRect = new Rect(frame/8f,(5-_tier)/4f,1/8f,1/4f);
                _flame.rectTransform.sizeDelta = new Vector2(40, _pulse > 0 && !calm ? 52 : 48);
            }
            if (fever && !_lost) _burst = 0;
            for (int i=0;i<_sparks.Length;i++)
            {
                var img = _sparks[i];
                if (_burst <= 0 || calm || (_lost && i > 0)) { img.enabled = false; continue; }
                float t = 1 - _burst/.25f;
                Still(img, _lost ? _smoke : _spark, _lost ? 28 : 10);
                // Float away from the popup and digits on the right.
                img.rectTransform.anchoredPosition = _lost ? new Vector2(-5*t,8+22*t) :
                    new Vector2(-3-i*5-(6+i*3)*t,8*_tier-10+i*4+14*t);
                img.color = new Color(1,1,1,1-t*t);
            }
        }
    }
}
