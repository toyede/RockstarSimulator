using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>Presentation only: callers supply chips and eligible card RectTransforms.</summary>
    [DisallowMultipleComponent]
    public sealed class MissionAssistView : MonoBehaviour
    {
        public enum Icon { Chill, Singalong, Mosh, Card }
        public enum ChipState { Next, Waiting, Complete }

        public readonly struct Chip
        {
            public readonly Icon Symbol;
            public readonly ChipState State;
            public readonly string Label;
            public readonly Sprite Artwork;

            public Chip(Icon symbol, ChipState state, string label, Sprite artwork = null)
            {
                Symbol = symbol;
                State = state;
                Label = label;
                Artwork = artwork;
            }
        }

        static readonly Color32 Charcoal = new Color32(26, 22, 28, 255);
        static readonly Color32 DarkPaper = new Color32(42, 34, 44, 255);
        static readonly Color32 Paper = new Color32(242, 226, 192, 255);
        static readonly Color32 Muted = new Color32(146, 130, 122, 255);
        static readonly Color32 Gold = new Color32(249, 194, 43, 255);
        static readonly Color32 Ink = new Color32(21, 17, 27, 255);
        static readonly Color32 Success = new Color32(111, 209, 164, 255);
        static readonly Color32[] Accents =
        {
            new Color32(49, 223, 234, 255), new Color32(100, 49, 234, 255),
            new Color32(240, 31, 31, 255), Gold,
        };

        readonly List<ChipView> _chips = new List<ChipView>(6);
        readonly List<RectTransform> _markers = new List<RectTransform>(8);
        readonly List<RectTransform> _targets = new List<RectTransform>(8);
        MissionCueSheetView _cue;
        RectTransform _strip;
        TMP_Text _heading;
        TMP_FontAsset _font;
        bool _hasContent, _visible;
        string _action;
        public void SetHint(string hint, bool cycling = false)
        {
            _heading.text = hint ?? _action;
            _heading.color = cycling ? Gold : Paper;
            float pulse = cycling ? .5f - .5f * Mathf.Cos(Time.time * 10f) : 0f;
            _heading.rectTransform.localScale = Vector3.one * (1 + pulse * .08f);
            foreach (var marker in _markers)
                if (marker) marker.localScale = Vector3.one * (1 + pulse * .28f);
        }

        public static MissionAssistView Create(MissionCueSheetView cue, TMP_FontAsset font)
        {
            var go = new GameObject("MissionAssist", typeof(RectTransform), typeof(MissionAssistView));
            var view = go.GetComponent<MissionAssistView>();
            var rect = (RectTransform)go.transform;
            rect.SetParent(cue.transform, false);
            Place(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            view._cue = cue;
            view._font = font;
            view.Build();
            return view;
        }

        void Build()
        {
            _strip = Child(transform, "Objectives");
            Place(_strip, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _heading = Label(_strip, "Action", 21, Paper, TextAlignmentOptions.Center);
            Place(_heading.rectTransform, Vector2.one * .5f, Vector2.one * .5f, new Vector2(-74, 1), new Vector2(102, 46));
            _heading.enableAutoSizing = true;
            _heading.fontSizeMin = 14;
            _heading.fontSizeMax = 21;
            _strip.gameObject.SetActive(false);
        }

        public void Show(string heading, IReadOnlyList<Chip> chips, bool ordered)
        {
            _heading.text = _action = heading;
            int count = chips.Count;
            float spacing = Mathf.Min(86, 278f / Mathf.Max(1, count));
            while (_chips.Count < count) _chips.Add(BuildChip());
            for (int i = 0; i < _chips.Count; i++)
            {
                var view = _chips[i];
                view.Root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var center = Vector2.one * .5f;
                float x = 120 + (i - (count - 1) * .5f) * spacing;
                float size = Mathf.Min(44, spacing - (ordered ? 14 : 6));
                Place(view.Root, center, center, new Vector2(x, 1), new Vector2(size, 46));
                view.Bind(chips[i], ordered && i > 0, spacing);
                view.Root.localScale = Vector3.one * (chips[i].State == ChipState.Next ? 1.04f : .9f);
            }
            _hasContent = true;
            RefreshVisibility();
        }

        public void SetCardMarkers(IReadOnlyList<RectTransform> eligibleCards)
        {
            _targets.Clear();
            if (eligibleCards != null)
                for (int i = 0; i < eligibleCards.Count; i++)
                {
                    var target = eligibleCards[i];
                    if (target != null && !_targets.Contains(target)) _targets.Add(target);
                }
            RefreshMarkers();
        }

        public void Clear()
        {
            _hasContent = false;
            _targets.Clear();
            RefreshVisibility();
            RefreshMarkers();
        }

        void LateUpdate()
        {
            RefreshVisibility();
            if (_visible) RefreshMarkers();
        }

        void OnDisable()
        {
            _visible = false;
            if (_strip != null) _strip.gameObject.SetActive(false);
            RefreshMarkers();
        }

        void OnDestroy()
        {
            foreach (var marker in _markers)
                if (marker != null) Destroy(marker.gameObject);
        }

        void RefreshVisibility()
        {
            bool next = _hasContent && isActiveAndEnabled && _cue != null;
            if (_visible == next) return;
            _visible = next;
            _strip.gameObject.SetActive(next);
            RefreshMarkers();
        }

        void RefreshMarkers()
        {
            if (_visible)
            {
                while (_markers.Count < _targets.Count) _markers.Add(null);
                for (int i = 0; i < _targets.Count; i++)
                {
                    var target = _targets[i];
                    if (target == null || !target.gameObject.activeInHierarchy) continue;
                    var marker = _markers[i];
                    if (marker == null) marker = _markers[i] = BuildMarker();
                    // Never parent markers to pooled cards. Track their top edge from our own canvas.
                    var world = target.TransformPoint(new Vector3(target.rect.center.x, target.rect.yMax, 0f));
                    var local = ((RectTransform)transform).InverseTransformPoint(world);
                    marker.anchoredPosition = new Vector2(local.x, local.y + 31f + Mathf.Round(Mathf.Sin(Time.time * 7f) * 3f));
                    marker.gameObject.SetActive(true);
                }
            }
            for (int i = 0; i < _markers.Count; i++)
            {
                var marker = _markers[i];
                if (marker != null && (!_visible || i >= _targets.Count || _targets[i] == null ||
                    !_targets[i].gameObject.activeInHierarchy))
                {
                    marker.gameObject.SetActive(false);
                }
            }
        }

        RectTransform BuildMarker()
        {
            var marker = Child(transform, "MissionTargetArrow");
            var root = (RectTransform)transform;
            Place(marker, root.pivot, root.pivot, Vector2.zero, new Vector2(54, 54));
            var arrow = Child(marker, "DownGlyph");
            Place(arrow, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Pixel(arrow, MissionAssistPixel.Shape.Down, Gold, Ink);
            return marker;
        }


        ChipView BuildChip()
        {
            var root = Child(_strip, "MissionStep");
            var plate = Pixel(root, MissionAssistPixel.Shape.Plate, DarkPaper, Muted);
            var glyph = Child(root, "Symbol");
            Place(glyph, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-8, -10));
            var icon = Pixel(glyph, MissionAssistPixel.Shape.Card, Paper, Ink);
            var cover = Child(root, "CardThumbnail");
            Place(cover, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-6, -6));
            cover.gameObject.AddComponent<RectMask2D>();
            var crop = Child(cover, "Art");
            // 80x120: the centre is the illustration, not the title or role ribbon.
            Place(crop, new Vector2(0, -.25f), new Vector2(1, 1.25f), Vector2.zero, Vector2.zero);
            var art = crop.gameObject.AddComponent<Image>();
            art.raycastTarget = false;
            var arrow = Child(root, "Then");
            arrow.localRotation = Quaternion.Euler(0, 0, 90);
            Pixel(arrow, MissionAssistPixel.Shape.Down, Paper, Ink);
            return new ChipView(root, plate, icon, art, arrow);
        }

        TMP_Text Label(Transform parent, string name, float size, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        static RectTransform Child(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        static void Place(RectTransform rect, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        static MissionAssistPixel Pixel(RectTransform rect, MissionAssistPixel.Shape shape, Color32 fill, Color32 rim)
        {
            var graphic = rect.gameObject.AddComponent<MissionAssistPixel>();
            graphic.Set(shape, fill, rim);
            return graphic;
        }

        sealed class ChipView
        {
            public RectTransform Root { get; }
            readonly RectTransform _arrow;
            readonly MissionAssistPixel _plate, _glyph;
            readonly Image _artwork;
            public ChipView(RectTransform root, MissionAssistPixel plate, MissionAssistPixel glyph, Image artwork, RectTransform arrow)
            {
                Root = root;
                _plate = plate;
                _glyph = glyph;
                _artwork = artwork;
                _arrow = arrow;
            }

            public void Bind(Chip chip, bool then, float spacing)
            {
                _arrow.gameObject.SetActive(then);
                if (then)
                {
                    float size = Mathf.Min(18, spacing - Root.sizeDelta.x - 2);
                    Place(_arrow, Vector2.one * .5f, Vector2.one * .5f, new Vector2(-spacing * .5f, 0), Vector2.one * size);
                }
                Root.name = chip.State + " " + chip.Label;
                bool next = chip.State == ChipState.Next;
                bool done = chip.State == ChipState.Complete;
                Color32 accent = Accents[(int)chip.Symbol];
                _plate.Set(MissionAssistPixel.Shape.Plate, next && chip.Symbol != Icon.Card ? accent : Charcoal, next ? Paper : done ? Success : Muted);
                var shape = done ? MissionAssistPixel.Shape.Check : chip.Symbol switch
                {
                    Icon.Chill => MissionAssistPixel.Shape.Chill,
                    Icon.Singalong => MissionAssistPixel.Shape.Singalong,
                    Icon.Mosh => MissionAssistPixel.Shape.Mosh,
                    _ => MissionAssistPixel.Shape.Card,
                };
                bool hasArt = !done && chip.Artwork != null;
                _glyph.enabled = !hasArt;
                _artwork.enabled = hasArt;
                _artwork.sprite = chip.Artwork;
                _glyph.Set(shape, done ? Success : next ? Paper : accent, Ink);
            }
        }
    }
}
