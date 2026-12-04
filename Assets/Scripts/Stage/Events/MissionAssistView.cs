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
            new Color32(86, 220, 229, 255), new Color32(201, 160, 255, 255),
            new Color32(255, 120, 130, 255), Gold,
        };

        readonly List<ChipView> _chips = new List<ChipView>(6);
        readonly List<RectTransform> _markers = new List<RectTransform>(8);
        readonly List<RectTransform> _targets = new List<RectTransform>(8);
        MissionCueSheetView _cue;
        RectTransform _strip, _row;
        TMP_Text _heading, _note;
        TMP_FontAsset _font;
        bool _hasContent;
        bool _visible;

        public static MissionAssistView Create(MissionCueSheetView cue, TMP_FontAsset font)
        {
            var go = new GameObject("MissionAssist", typeof(RectTransform), typeof(MissionAssistView));
            var view = go.GetComponent<MissionAssistView>();
            var rect = (RectTransform)go.transform;
            rect.SetParent(cue.transform, false);
            Place(rect, new Vector2(.026f, 0), new Vector2(.974f, 0), new Vector2(0f, -54f), new Vector2(0f, 94f));
            view._cue = cue;
            view._font = font;
            view.Build();
            return view;
        }

        void Build()
        {
            _strip = Child(transform, "MissionAssistSlate");
            Place(_strip, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Pixel(_strip, MissionAssistPixel.Shape.Plate, Charcoal, Paper);
            _heading = Label(_strip, "Heading", 15f, Gold, TextAlignmentOptions.MidlineLeft);
            Place(_heading.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(13, -15), new Vector2(-26, 17));
            _row = Child(_strip, "Steps");
            Place(_row, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(-24, -49));
            _note = Label(_strip, "Status", 15f, Paper, TextAlignmentOptions.MidlineLeft);
            Place(_note.rectTransform, Vector2.zero, Vector2.right, new Vector2(13, 12), new Vector2(-26, 17));
            _strip.gameObject.SetActive(false);
        }

        // heading and status are localized by the presenter. This class does not inspect mission text or types.
        public void Show(string heading, IReadOnlyList<Chip> chips, string status = null)
        {
            _heading.text = heading ?? string.Empty;
            _note.text = status ?? string.Empty;
            int count = chips?.Count ?? 0;
            while (_chips.Count < count) _chips.Add(BuildChip());
            for (int i = 0; i < _chips.Count; i++)
            {
                var view = _chips[i];
                view.Root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                float left = i / (float)count;
                float right = (i + 1) / (float)count;
                Place(view.Root, new Vector2(left, 0), new Vector2(right, 1), Vector2.zero, new Vector2(-5, 0));
                view.Bind(chips[i], count >= 5);
            }
            _hasContent = true;
            RefreshVisibility();
        }

        public void SetCardMarkers(IReadOnlyList<RectTransform> eligibleCards)
        {
            _targets.Clear();
            if (eligibleCards != null)
                foreach (var target in eligibleCards)
                    if (target != null && !_targets.Contains(target)) _targets.Add(target);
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
            bool next = _hasContent && isActiveAndEnabled && _cue != null && !_cue.IsPresenting;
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
                    marker.anchoredPosition = new Vector2(local.x, local.y + 29f);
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
            marker.gameObject.SetActive(false);
            var root = (RectTransform)transform;
            Place(marker, root.pivot, root.pivot, Vector2.zero, new Vector2(54, 48));
            var arrow = Child(marker, "DownGlyph");
            Place(arrow, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Pixel(arrow, MissionAssistPixel.Shape.Down, Gold, Ink);
            return marker;
        }

        ChipView BuildChip()
        {
            var root = Child(_row, "MissionStep");
            var plate = Pixel(root, MissionAssistPixel.Shape.Plate, DarkPaper, Muted);
            var iconSlot = Child(root, "Icon");
            Place(iconSlot, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(16, 0), new Vector2(23, 28));
            var glyph = Pixel(iconSlot, MissionAssistPixel.Shape.Card, Paper, Ink);
            var cover = Child(root, "CardThumbnail");
            Place(cover, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(17, 0), new Vector2(19, 30));
            var artwork = cover.gameObject.AddComponent<Image>();
            artwork.raycastTarget = false;
            artwork.preserveAspect = true;
            var label = Label(root, "StepLabel", 16f, Paper, TextAlignmentOptions.MidlineLeft);
            Place(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(13, 0), new Vector2(-38, -4));
            return new ChipView(root, plate, glyph, artwork, label);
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
            readonly MissionAssistPixel _plate, _glyph;
            readonly Image _artwork;
            readonly TMP_Text _label;

            public ChipView(RectTransform root, MissionAssistPixel plate, MissionAssistPixel glyph, Image artwork, TMP_Text label)
            {
                Root = root; _plate = plate; _glyph = glyph; _artwork = artwork; _label = label;
            }

            public void Bind(Chip chip, bool compact)
            {
                bool next = chip.State == ChipState.Next;
                bool done = chip.State == ChipState.Complete;
                Color32 accent = Accents[(int)chip.Symbol];
                _plate.Set(MissionAssistPixel.Shape.Plate, next ? DarkPaper : Charcoal, next ? accent : done ? Success : Muted);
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
                _glyph.Set(shape, done ? Success : accent, Ink);
                _label.fontSize = compact ? 13f : 16f;
                _label.color = next ? Paper : done ? Success : Muted;
                _label.text = chip.Label ?? string.Empty;
            }
        }
    }
}
