using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    // A single, non-interactive cutout. It lives on the existing HUD canvas;
    // no dialogue session, second camera, time-scale change or audio ducking.
    internal sealed class BandTalkView
    {
        internal enum Voice { Regular, Shout, Shaky, Dry }

        readonly DialogueArt _art;
        readonly RectTransform _hud, _root, _panel;
        readonly CanvasGroup _fade, _words;
        readonly RawImage _cut, _face, _speed, _paper, _nameStrip;
        readonly TMP_Text _speaker, _line;
        readonly Texture2D[] _papers;
        readonly AudienceRosterPresenter _crowd;
        readonly Camera _camera;
        bool _right, _reduced;
        float _age;
        Vector2 _origin;
        const int Width = 320;
        const int Height = 144;
        const float TalkScale = 1.5f;
        static readonly Color32 Ink = new(20,16,26,255);
        static readonly Color32 Butter = new(255,231,167,255);

        internal bool Visible => _root && _root.gameObject.activeSelf;
        internal bool Readable => Visible && _age > .57f;

        public BandTalkView(Canvas canvas, DialogueArt art)
        {
            _art = art;
            _hud = (RectTransform)canvas.rootCanvas.transform;
            _root = Node(_hud, "BandTalk", Width, Height);
            _root.gameObject.SetActive(false);
            _fade = _root.gameObject.AddComponent<CanvasGroup>();
            _fade.blocksRaycasts = _fade.interactable = false;
            _panel = Node(_root, "CutIn", 144, 96);
            _cut = Image(_panel,"Tear",144,96);
            _cut.texture = Resources.Load<Texture2D>("Show/talk_cut");
            _speed = Image(_panel,"Speed",160,96);
            _speed.texture = Resources.Load<Texture2D>("Show/talk_speed");
            _face = Image(_panel,"Face",106,106);
            _face.rectTransform.anchoredPosition = new Vector2(0,6);
            var catalog = DialogueCatalog.LoadDefault();
            var font = catalog != null && catalog.Style != null ? catalog.Style.Font : null;
            _nameStrip = Image(_panel, "Label",122,32);
            _nameStrip.color = Ink;
            _nameStrip.rectTransform.localRotation = Quaternion.Euler(0,0,3);
            _speaker = Label(_panel,"Speaker",font,112,30,21);
            _paper = Image(_root,"Speech",320,56);
            _paper.rectTransform.anchoredPosition = new Vector2(0,-44);
            _words = _paper.gameObject.AddComponent<CanvasGroup>();
            _line = Label(_paper.rectTransform,"Bark",font,276,33,26);
            _line.color = Ink;
            _line.rectTransform.anchoredPosition = new Vector2(0,-1);
            _papers = new[] {
                Resources.Load<Texture2D>("Show/talk_paper"), Resources.Load<Texture2D>("Show/talk_shout"),
                Resources.Load<Texture2D>("Show/talk_shake"), Resources.Load<Texture2D>("Show/talk_dry") };
            _crowd = Object.FindFirstObjectByType<AudienceRosterPresenter>();
            _camera = Camera.main;
        }

        static RectTransform Node(RectTransform parent, string name, int width, int height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.sizeDelta = new Vector2(width,height);
            return rect;
        }

        static RawImage Image(RectTransform parent, string name, int width, int height)
        {
            var img = Node(parent,name,width,height).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            return img;
        }

        static TMP_Text Label(RectTransform parent, string name, TMP_FontAsset font,
            int width, int height, int size)
        {
            var label = Node(parent,name,width,height).gameObject.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            if (font) label.font = font;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = 16;
            label.fontSize = size;
            return label;
        }

        internal bool Show(string actor, string pose, string text, Voice voice, bool reduced)
        {
            _right = actor is "LUX" or "FAUNA";
            if (!_cut.texture || !_papers[(int)voice] || !ChoosePosition()) return false;
            Sprite portrait = _right
                ? DialoguePortraitCatalog.LoadDefault()?.Resolve("rival","")?.frames[0] : _art.Get(pose);
            if (!DialogueFaceTag.ApplyCrop(_face, actor, portrait)) return false;
            _speaker.text = actor switch {
                "raccoon" => GameLanguage.Pick("너구리","RACCOON"),
                "hedgehog" => GameLanguage.Pick("고슴도치","HEDGEHOG"),
                "skunk" => GameLanguage.Pick("스컹크","SKUNK"),
                _ => actor };
            _speaker.color = actor == "LUX" ? new Color32(105,225,246,255) :
                actor == "FAUNA" ? new Color32(250,140,209,255) : Butter;
            _line.text = text;
            _reduced = reduced;
            _paper.texture = _papers[(int)voice];
            var dir = _right ? -1 : 1;
            _panel.anchoredPosition = new Vector2(-76*dir,24);
            _speaker.rectTransform.anchoredPosition = _nameStrip.rectTransform.anchoredPosition = new Vector2(92*dir,-22);
            _paper.uvRect = _cut.uvRect = new Rect(_right ? 1 : 0,0,dir,1);
            _root.gameObject.SetActive(true);
            _age = 0;
            Tick(0);
            return true;
        }

        // Check the reserved corner once. Never move a live cut-in to chase an actor.
        bool ChoosePosition()
        {
            var canvas = _hud.rect;
            if (canvas.width < 960 || canvas.height < 640) return false;
            float scale = TalkScale * Mathf.Min(1f, Mathf.Min(canvas.width/1640f,canvas.height/930f));
            _root.localScale = Vector3.one * scale;
            _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(_right ? 1 : 0,1);
            // Keep both anchors above the hand even at short HUD heights.
            float laneScale = Mathf.Min(1f, canvas.height/1080f);
            float lastTop = canvas.height*.72f - Height*scale;
            for (int slot=0; slot<2; slot++)
            {
                float top = (_right ? 444 : 270) * laneScale;
                if (slot == 1) top = Mathf.Min((_right ? 596 : 426) * laneScale, lastTop);
                if (top > lastTop) continue;
                _origin = new Vector2(_right ? -24 : 24,-top);
                _root.anchoredPosition = _origin;
                var zone = new Rect(canvas.xMin + (_right ? canvas.width-24-Width*scale : 24),
                    canvas.yMax-top-Height*scale,Width*scale,Height*scale);
                if (!OverlapsCrowd(zone)) return true;
            }
            return false;
        }

        bool OverlapsCrowd(Rect zone)
        {
            if (!_crowd || !_camera || !AudienceRosterSystem.HasInstance) return false;
            var members = AudienceRosterSystem.Instance.Members;
            for (int i=0;i<members.Count;i++)
            {
                if (!_crowd.TryGetActor(members[i].Id,out var actor) || !actor ||
                    !actor.CharacterRenderer || !actor.CharacterRenderer.enabled) continue;
                Bounds b = actor.CharacterRenderer.bounds;
                Vector3 pos = _camera.WorldToScreenPoint(b.center);
                if (pos.z <= 0) continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_hud,pos,null,out var pt);
                if (zone.Contains(pt)) return true;
            }
            return false;
        }

        internal void Tick(float dt)
        {
            if (!Visible) return;
            _age += dt;
            if (_age >= 2.30f) { Hide(); return; }
            int side = _right ? 1 : -1;
            float travel = 1-Mathf.SmoothStep(0,1,_age/.14f);
            _root.anchoredPosition = _origin + Vector2.right * (_reduced ? 0 : side*Mathf.Round(24*travel));
            _fade.alpha = Mathf.Clamp01(_age/.07f) * Mathf.Clamp01((2.30f-_age)/.17f);
            _speed.enabled = !_reduced && _speed.texture && _age < .14f;
            if (_speed.enabled)
                _speed.uvRect = new Rect(Mathf.Floor(_age*3/.14f)/3f,0,1/3f,1);
            float reveal = Mathf.Clamp01((_age-.10f)/.12f);
            _words.alpha = reveal * Mathf.Clamp01((2.22f-_age)/.17f);
            _paper.rectTransform.localScale = new Vector3(_reduced ? 1 : .75f + .25f*reveal,1,1);
            _line.enabled = _age >= .21f;
            _face.rectTransform.anchoredPosition = new Vector2(
                _right && !_reduced && _age > .08f && _age < .14f ? 4 : 0,6);
        }

        internal void Hide() { if (_root) _root.gameObject.SetActive(false); }
        internal void Dispose() { if (_root) Object.Destroy(_root.gameObject); }
    }
}
