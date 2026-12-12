using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    // HUD-only: the card has already awarded the score before a flight starts.
    public sealed class AudienceScoreFlights : MonoBehaviour
    {
        const int Capacity = 18;
        sealed class Flight
        {
            public Text number;
            public readonly Image[] dots = new Image[3];
            public Vector2 start;
            public float time, arc;
        }
        readonly Flight[] flights = new Flight[Capacity];
        RectTransform layer, destination;
        int serial;

        internal bool TryLaunch(Text target, Vector3 world, int score, Color tint, float hold)
        {
            var cam = Camera.main;
            if (!cam || !target.canvas || !target.isActiveAndEnabled) return false;
            var screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0) return false;
            var canvas = target.canvas.rootCanvas;
            if (!layer)
            {
                layer = new GameObject("Audience score flights", typeof(RectTransform)).GetComponent<RectTransform>();
                layer.SetParent(canvas.transform, false);
                layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one;
                layer.offsetMin = layer.offsetMax = Vector2.zero;
            }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen,
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var from)) return false;
            destination = target.rectTransform;
            for (int i=0; i<Capacity; i++)
            {
                var f = flights[i];
                if (f != null && f.number.gameObject.activeSelf) continue;
                if (f == null)
                {
                    f = flights[i] = new Flight();
                    f.number = new GameObject("Flying gain", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                    var r = f.number.rectTransform;
                    r.SetParent(layer, false); r.sizeDelta = new Vector2(130,44);
                    f.number.font = target.font; f.number.fontSize = 24;
                    f.number.alignment = TextAnchor.MiddleCenter; f.number.raycastTarget = false;
                    f.number.horizontalOverflow = HorizontalWrapMode.Overflow;
                    f.number.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1,-2);
                    for (int j=0; j<f.dots.Length; j++)
                    {
                        var dot = f.dots[j] = new GameObject("Pixel wake", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                        dot.rectTransform.SetParent(layer,false); dot.rectTransform.SetAsFirstSibling();
                        dot.rectTransform.sizeDelta = Vector2.one * (6-j);
                        dot.raycastTarget = false;
                    }
                }
                int order = serial++ % 5;
                f.start = from; f.arc = 22f + 7f*order; f.time = -hold - order * .025f;
                tint.a = 1; f.number.color = tint; f.number.text = "+" + score;
                f.number.rectTransform.localScale = Vector3.one; f.number.rectTransform.anchoredPosition = from;
                f.number.gameObject.SetActive(true);
                for (int j=0;j<f.dots.Length;j++) {
                    Color c = tint; c.a = .8f - j * .2f;
                    f.dots[j].color = c; f.dots[j].enabled = false;
                }
                return true;
            }
            return false; // Saturated: keep the ordinary world-space popup.
        }

        static Vector2 Position(Flight f, Vector2 end, float t) =>
            Vector2.Lerp(f.start,end,t*t) + Vector2.up * (4f*t*(1f-t)*f.arc);

        void LateUpdate()
        {
            if (!layer || !destination || !GameManager.HasInstance || !GameManager.Instance.IsPlaying) return;
            Vector2 end = layer.InverseTransformPoint(destination.TransformPoint(destination.rect.center));
            bool arrived = false, inFlight = false;
            foreach (var f in flights)
            {
                if (f == null || !f.number.gameObject.activeSelf) continue;
                f.time += Time.deltaTime;
                float t = Mathf.Clamp01(f.time / .36f);
                f.number.rectTransform.anchoredPosition = Position(f,end,t);
                f.number.rectTransform.localScale = Vector3.one * Mathf.Lerp(1,.58f,t);
                for (int j=0; j<f.dots.Length; j++) {
                    f.dots[j].enabled = t > .08f && t < 1f;
                    f.dots[j].rectTransform.anchoredPosition = Position(f,end,Mathf.Max(0,t-(j+1)*.05f));
                }
                if (t >= 1f) { f.number.gameObject.SetActive(false); arrived = true; }
                else inFlight = true;
            }
            if (arrived && !inFlight) ScoreUI.OnAudienceScoresArrived();
        }
        internal void Clear()
        {
            foreach (var f in flights) if (f != null && f.number) {
                f.number.gameObject.SetActive(false);
                foreach (var dot in f.dots) dot.enabled = false;
            }
        }
        void OnDestroy() { if (layer) Destroy(layer.gameObject); }
    }
}
