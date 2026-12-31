using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    // Sample the exact current standing art. No extra portrait textures, even for a nested atlas rect.
    internal sealed class DialogueFaceTag
    {
        readonly Image frame;
        readonly RawImage face;
        string last;
        float age;

        public DialogueFaceTag(Transform parent)
        {
            var border = new GameObject("SpeakerBadge", typeof(RectTransform), typeof(Image));
            frame = border.GetComponent<Image>();
            frame.raycastTarget = false;
            var root = frame.rectTransform;
            root.SetParent(parent, false);
            root.anchoredPosition = new Vector2(-125, -6);
            root.sizeDelta=Vector2.one*80; RoadKit.Skin(frame,"D01");
            Image mat = new GameObject("Ink", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            mat.rectTransform.SetParent(root, false);
            mat.rectTransform.sizeDelta=Vector2.one*68; RoadKit.Skin(mat,"D02");
            mat.gameObject.AddComponent<Mask>().showMaskGraphic=true;
            mat.color = new Color32(22, 18, 33, 255);
            mat.raycastTarget = false;
            face = new GameObject("Expression", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            face.rectTransform.SetParent(mat.transform,false);
            face.rectTransform.sizeDelta=Vector2.one*68;
            face.raycastTarget = false;
            Clear();
        }

        public void Clear()
        {
            last = null;
            frame.gameObject.SetActive(false);
            face.texture = null;
        }

        public void Show(string speaker, DialogueLine line, Sprite sprite)
        {
            bool duo = speaker == "LUX" || speaker == "FAUNA";
            if (duo && (line.speakerId != "rival" || !sprite))
                sprite = DialoguePortraitCatalog.LoadDefault()?.Resolve("rival", "")?.frames[0];
            string id = duo ? speaker : line.speakerId;
            if (string.IsNullOrEmpty(speaker) || !ApplyCrop(face, id, sprite)) { Clear(); return; }
            frame.color = id == "LUX" ? new Color32(96, 221, 245, 255)
                : id == "FAUNA" ? new Color32(248, 124, 207, 255) : new Color32(255, 230, 181, 255);
            frame.gameObject.SetActive(true);
            if (id != last) { last = id; age = 0; Tick(0); }
        }

        internal static bool ApplyCrop(RawImage target, string id, Sprite sprite)
        {
            // Top-left coordinates as fractions of each sheet cell, not of the entire texture.
            Vector3 crop = id switch
            {
                "raccoon" => new Vector3(.267f, .005f, .505f),
                "hedgehog" => new Vector3(.247f, 0, .5f),
                "skunk" => new Vector3(.135f, .015f, .465f),
                "LUX" => new Vector3(.087f, .071f, .423f),
                "FAUNA" => new Vector3(.502f, .139f, .397f),
                _ => default
            };
            if (!sprite || crop.z == 0) return false;

            var r = sprite.rect;
            var t = sprite.texture;
            float side = r.width * crop.z;
            target.texture = t;
            target.uvRect = new Rect((r.x + r.width * crop.x) / t.width,
                (r.yMax - r.height * crop.y - side) / t.height, side / t.width, side / t.height);
            return true;
        }

        public void Tick(float dt)
        {
            if (last == null || age >= .16f) return;
            age += dt;
            float t = Mathf.Clamp01(age / .16f);
            frame.rectTransform.localScale = Vector3.one * (1 - .2f * (1 - t) * (1 - t) + Mathf.Sin(t * Mathf.PI) * .085f);
        }
    }
}
