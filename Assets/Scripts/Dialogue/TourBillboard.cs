using System;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    // The glass and housing occupy exactly the same pixels in both the prologue and the finale.
    internal sealed class TourBillboard
    {
        public readonly RectTransform Root;
        readonly Image _duo, _lux, _copy, _band, _other, _scan;
        readonly Sprite[] _frames = new Sprite[6];

        public static Sprite Plate(string id) => Resources.Load<Sprite>("Show/Opening/" + id);

        public static Image Picture(Transform parent, string id, int x, int y, int width, int height)
        {
            var image = new GameObject(id, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.raycastTarget = false;
            if (id[0] != '#') image.sprite = Plate(id);
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
            rect.sizeDelta = new Vector2(width,height);
            rect.anchoredPosition = new Vector2(x,y);
            return image;
        }

        public TourBillboard(Transform parent)
        {
            Root = new GameObject("Street display", typeof(RectTransform)).GetComponent<RectTransform>();
            Root.SetParent(parent, false);
            Root.sizeDelta = new Vector2(368,144);
            Picture(Root,"Arena",0,2,336,112);
            for (int i=0;i<_frames.Length;i++) _frames[i] = Plate("Dj"+i);
            _duo = Picture(Root,"Dj0",-83,0,172,88);
            _lux = Picture(Root,"Lux",83,0,154,68);
            _lux.preserveAspect = true;
            _band = Picture(Root,"Band",-83,2,166,90);
            _copy = Picture(Root,"Crown",80,2,158,84);
            _copy.preserveAspect = true;
            _other = Picture(Root,"OffAir",0,2,336,112);
            _scan = Picture(Root,"#scan",0,2,336,3);
            _scan.color = new Color(1,1,1,.10f);
            Picture(Root,"Cabinet",0,0,368,144);
            Show(false,false);
        }

        public void Show(bool band, bool other)
        {
            _duo.enabled = _lux.enabled = !band && !other;
            _copy.enabled = _band.enabled = band && !other;
            _other.enabled = other;
        }

        public void Tick(float seconds)
        {
            if(_duo.enabled) _duo.sprite = _frames[(int)(seconds * 8) % _frames.Length];
            _scan.rectTransform.anchoredPosition = new Vector2(0,56 - Mathf.Floor(seconds * 63) % 108);
        }

        // Only the four narration inserts use the street display.
        public static bool IsFinale(string id) => id is "ALLS-01" or "ALLS-06" or "ALLS-11" or "ALLS-15";
    }
}
