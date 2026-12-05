using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>Shared tour notebook. The filmstrip uses real Game View frames, not simulated inputs.</summary>
    public sealed class PerformanceFieldGuide : MonoBehaviour
    {
        static readonly Color Ink = new Color32(39, 29, 45, 255);
        static readonly Color Paper = new Color32(236, 224, 193, 255);
        static readonly Color Amber = new Color32(247, 181, 72, 255);
        static readonly string[] Films = { "Cards", "Fever", "Requests" };
        RectTransform _page;
        Text _title, _copy, _index;
        RawImage _film;
        TutorialRequestBadge _filmBadge;
        static readonly Vector2[] RequestMarks = {
            new Vector2(.67f,.78f), new Vector2(.69f,.81f), new Vector2(.65f,.76f), new Vector2(.70f,.78f),
            Vector2.zero, Vector2.zero, new Vector2(.67f,.78f), new Vector2(.68f,.80f)
        };
        RectTransform _demo;
        RectTransform _reading;
        Image _demoCard, _paw;
        Font _font;
        int _topic;
        float _clock;
        bool _closing;
        static PerformanceFieldGuide s_open;

        static string L(string ko, string en) => GameLanguage.Pick(ko, en);

        public static Button MakeEntry(Transform parent, CompendiumOrigin origin)
        {
            var button = MakeMenuButton(parent, L("공연 도감", "Gig guide"), () => Open(origin),
                new Vector2(32, 28), 188f);
            button.name = "OpenGigGuide";
            return button;
        }

        /// <summary>일시정지 메뉴 왼쪽 아래에 같은 모양의 보조 버튼을 만든다.</summary>
        public static Button MakeMenuButton(Transform parent, string text, System.Action onClick, Vector2 position, float width)
        {
            var button = TourPrototypeUIFactory.CreateButton(parent, text, onClick, Ink);
            var r = (RectTransform)button.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 0);
            r.anchoredPosition = position;
            r.sizeDelta = new Vector2(width, 56);
            var label = button.GetComponentInChildren<Text>();
            label.font = ResolveFont(); label.color = Amber;
            return button;
        }

        public static void Open(CompendiumOrigin origin)
        {
            if (!CompendiumState.Open(origin)) return;
            var canvas = TourPrototypeUIFactory.CreateCanvas("PerformanceFieldGuide", 31000);
            var view = canvas.gameObject.AddComponent<PerformanceFieldGuide>();
            s_open = view;
            view.Build();
        }

        static Font ResolveFont()
        {
            foreach (var f in Resources.FindObjectsOfTypeAll<Font>())
                if (f != null && f.name.IndexOf("DungGeun", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return f;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void Build()
        {
            _font = ResolveFont();
            TourPrototypeUIFactory.CreateFullscreenImage(transform, new Color32(18, 12, 23, 232));
            _page = TourPrototypeUIFactory.CreatePanel(transform, "GigNotebook", new Vector2(1340, 640), Vector2.zero, Paper);
            var frame = TourPrototypeUIFactory.CreatePanel(_page, "StageMonitor", new Vector2(728, 420), new Vector2(-266, 0), Ink);
            var film = new GameObject("PerformanceFrames", typeof(RectTransform), typeof(RawImage));
            _film = film.GetComponent<RawImage>(); _film.raycastTarget = false;
            _film.transform.SetParent(frame, false);
            TourPrototypeUIFactory.SetRect(_film.rectTransform, Vector2.zero, new Vector2(704,396));
            _filmBadge = new GameObject("MatchingRequestStamp",typeof(RectTransform),typeof(CanvasRenderer),typeof(TutorialRequestBadge)).GetComponent<TutorialRequestBadge>();
            _filmBadge.rectTransform.SetParent(_film.rectTransform,false);
            _filmBadge.rectTransform.sizeDelta=Vector2.one*48f;
            _filmBadge.raycastTarget=false;
            _filmBadge.SetStage(HeatStage.Chill); // The filmed practice is the sloth's response_call.
            _demo = TourPrototypeUIFactory.CreatePanel(frame, "CardExample", new Vector2(704,396), Vector2.zero, Ink);
            _demoCard = Picture(_demo, "Card", new Vector2(164,210));
            _paw = Picture(_demo, "Paw", new Vector2(85,85));
            _paw.sprite = Resources.Load<Sprite>("TutorialGuide/PawPoint");
            BuildReadingChart(frame);
            _index = Label("Page", 24, new Vector2(-250,251), new Vector2(760,42));
            Rule("HeaderRule", new Vector2(0,212), new Vector2(1258,3), Ink);
            Rule("PageAccent", new Vector2(153,103), new Vector2(46,6), Amber);
            _title = Label("Topic", 38, new Vector2(381,151), new Vector2(500,66));
            _copy = Label("Notes", 25, new Vector2(381,-18), new Vector2(500,257));
            Control("Previous", "◀", new Vector2(363,-249), new Vector2(80,52), () => ShowTopic((_topic + 2) % 3));
            Control("Next", "▶", new Vector2(458,-249), new Vector2(80,52), () => ShowTopic((_topic + 1) % 3));
            Control("Close", L("닫기", "Close"), new Vector2(553,251), new Vector2(140,52), Close);
            ShowTopic(0);
            FitPage();
        }

        void FitPage()
        {
            if (_page == null) return;
            var canvas = (RectTransform)transform;
            _page.localScale = Vector3.one * Mathf.Min(1f, (canvas.rect.width - 36f) / 1340f,
                (canvas.rect.height - 36f) / 640f);
        }
        void OnRectTransformDimensionsChange() => FitPage();

        Text Label(string id, int size, Vector2 pos, Vector2 extent)
        {
            Text t = TourPrototypeUIFactory.CreateText(_page, id, size, TextAnchor.MiddleLeft, Ink);
            t.font = _font; t.horizontalOverflow = HorizontalWrapMode.Wrap;
            TourPrototypeUIFactory.SetRect(t.rectTransform, pos, extent);
            return t;
        }
        void Rule(string id, Vector2 pos, Vector2 size, Color color)
        {
            var line=TourPrototypeUIFactory.CreatePanel(_page,id,size,pos,color);
            line.GetComponent<Image>().raycastTarget=false;
        }
        void Control(string id, string caption, Vector2 pos, Vector2 size, System.Action action)
        {
            var button = TourPrototypeUIFactory.CreateButton(_page, caption, action, Ink);
            button.name = id;
            var t = button.GetComponentInChildren<Text>(); t.font = _font; t.color = Paper;
            TourPrototypeUIFactory.SetRect((RectTransform)button.transform, pos, size);
        }
        static Image Picture(RectTransform parent, string name, Vector2 size)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent,false); image.preserveAspect = true; image.raycastTarget = false;
            image.rectTransform.sizeDelta = size;
            return image;
        }
        static Image Picture(RectTransform parent, string name, Vector2 size, Vector2 pos, Sprite sprite)
        {
            var image = Picture(parent, name, size);
            image.rectTransform.anchoredPosition = pos;
            image.sprite = sprite; image.enabled = sprite != null;
            return image;
        }
        Text ChartLabel(RectTransform parent, string id, string text, Vector2 pos, Vector2 extent)
        {
            Text t = TourPrototypeUIFactory.CreateText(parent, id, 22, TextAnchor.MiddleCenter, Paper);
            t.font = _font; t.text = text; t.raycastTarget = false;
            TourPrototypeUIFactory.SetRect(t.rectTransform, pos, extent);
            return t;
        }

        // B4: 옷 세 종 → 카드 색 세 칸, 자세 두 종 → 카드 기분 아이콘 두 개.
        // 그림이 없으면 기존 필름을 그대로 쓴다.
        void BuildReadingChart(RectTransform frame)
        {
            var art = PerformanceFieldGuideArt.Load();
            if (art == null || art.OutfitCount == 0) return;
            _reading = TourPrototypeUIFactory.CreatePanel(frame, "ReadTheRoomChart", new Vector2(704,396), Vector2.zero, Ink);
            _reading.GetComponent<Image>().raycastTarget = false;
            ChartLabel(_reading, "OutfitHeader", L("옷 색 = 좋아하는 카드 색", "Outfit color = favorite card color"),
                new Vector2(0,176), new Vector2(680,32));
            int count = Mathf.Min(3, art.OutfitCount);
            for (int i = 0; i < count; i++)
            {
                var outfit = art.GetOutfit(i);
                float x = (i - (count - 1) * .5f) * 228f;
                var tile = TourPrototypeUIFactory.CreatePanel(_reading, "Outfit" + i, new Vector2(204,136),
                    new Vector2(x,86), new Color32(58,46,66,255));
                tile.GetComponent<Image>().raycastTarget = false;
                Picture(_reading, "FirstAnimal", new Vector2(96,96), new Vector2(x-48,98), outfit.firstAnimal);
                Picture(_reading, "SecondAnimal", new Vector2(96,96), new Vector2(x+48,98), outfit.secondAnimal);
                var swatch = TourPrototypeUIFactory.CreatePanel(_reading, "CardColor" + i, new Vector2(150,20),
                    new Vector2(x,32), art.CardColor(outfit.preference));
                swatch.GetComponent<Image>().raycastTarget = false;
            }
            var rule = TourPrototypeUIFactory.CreatePanel(_reading, "Divider", new Vector2(640,2), new Vector2(0,4),
                new Color32(236,224,193,64));
            rule.GetComponent<Image>().raycastTarget = false;
            var pose = art.GetOutfit(0);
            Picture(_reading, "CalmPose", new Vector2(96,96), new Vector2(-222,-86), pose.secondAnimal);
            Picture(_reading, "CalmIcon", new Vector2(48,48), new Vector2(-118,-86), art.CalmMoodIcon);
            ChartLabel(_reading, "CalmCaption", L("차분하면 물결 카드", "Calm: wave cards"),
                new Vector2(-170,-160), new Vector2(320,32));
            Picture(_reading, "ExcitedPose", new Vector2(96,96), new Vector2(118,-86), pose.excited);
            Picture(_reading, "ExcitedIcon", new Vector2(48,48), new Vector2(222,-86), art.ExcitedMoodIcon);
            ChartLabel(_reading, "ExcitedCaption", L("신나면 불꽃 카드", "Hyped: flame cards"),
                new Vector2(170,-160), new Vector2(320,32));
        }

        void ShowTopic(int index)
        {
            _topic = index; _clock = 0f;
            _index.text = L("공연 수첩", "GIG NOTEBOOK") + $"   //   0{index + 1} / 03";
            string cardId;
            if (index == 0)
            {
                _title.text = L("관객 읽기", "Read the room");
                _copy.text = L("옷   동물이 달라도 옷이 같으면 취향이 같아요.\n\n규칙   같은 색은 +, 반대 색은 -, 이웃 색은 기분이 맞으면 +, 아니면 0.\n\n기분   자세를 보고 카드의 물결·불꽃 아이콘을 맞추세요.", "OUTFIT   Different animals, same outfit, same taste.\n\nRULE   Same color +, opposite color -, neighbor color + if the mood matches, else 0.\n\nMOOD   Read the pose and match the card's wave or flame icon.");
                cardId = "guitar_solo";
            }
            else if (index == 1)
            {
                _title.text = L("콤보와 피버", "Combo & Fever");
                int interval = FeverSystem.HasInstance && FeverSystem.Instance.Config != null
                    ? FeverSystem.Instance.Config.FeverComboInterval : 5;
                _copy.text = L($"언제   관객들의 호응이 좋을 때\n\n어떻게   전체 호응이 플러스가 되게 연주해 콤보를 쌓으세요.\n\n결과   {interval}콤보마다 피버! 마음껏 카드를 내세요.", $"WHEN   The crowd responds well\n\nHOW   Build a combo with positive total reactions.\n\nRESULT   Reach a multiple of {interval} to start Fever. Play away!");
                cardId = "open_mosh_pit";
            }
            else
            {
                _title.text = L("특별 관객 저격", "Special requests");
                _copy.text = L("언제   특별 관객이 요청할 때\n\n어떻게   같은 아이콘 카드를 관객에게 드래그하거나, 카드와 대상을 차례로 누르세요.\n\n결과   요청이 사라지기 전에 맞히면 전용 효과 발동!", "WHEN   A special fan makes a request\n\nHOW   Drag the matching card onto them, or tap the card and then the fan.\n\nRESULT   Answer in time to trigger its special effect!");
                cardId = "response_call";
            }
            var catalog = CardCatalog.LoadDefault();
            _demoCard.sprite = catalog != null && catalog.TryGetCard(cardId, out var card) ? card.Artwork : null;
            _demoCard.enabled = _demoCard.sprite != null;
            _film.texture = Resources.Load<Texture2D>("TutorialGuide/Gig" + Films[index]);
            _film.enabled = _film.texture != null;
            _demo.gameObject.SetActive(_film.texture == null);
            bool reading = index == 0 && _reading != null;
            if (_reading != null) _reading.gameObject.SetActive(reading);
            if (reading)
            {
                _film.enabled = false;
                _demo.gameObject.SetActive(false);
            }
            RenderFrame();
        }
        void Update()
        {
            if (_closing) return;
            if (!CompendiumState.IsOpen) { Destroy(gameObject); return; }
            if (EscapePressed && CompendiumState.LastToggleFrame != Time.frameCount) { Close(); return; }
            _clock += Time.unscaledDeltaTime;
            RenderFrame();
        }
        void RenderFrame()
        {
            int frame = (int)(_clock * 2.5f) % 8;
            _film.uvRect = new Rect((frame % 4) * .25f, frame < 4 ? .5f : 0, .25f, .5f);
            Vector2 mark = RequestMarks[frame];
            _filmBadge.enabled = _topic == 2 && _film.enabled && mark != Vector2.zero;
            if (_filmBadge.enabled) _filmBadge.rectTransform.anchorMin = _filmBadge.rectTransform.anchorMax = mark;
            if (!_demo.gameObject.activeSelf) return;
            float t = Mathf.PingPong(_clock * .55f, 1f);
            _demoCard.rectTransform.anchoredPosition = Vector2.Lerp(new Vector2(-90,-46),new Vector2(66,42),t);
            _paw.rectTransform.anchoredPosition = _demoCard.rectTransform.anchoredPosition + new Vector2(70,-57);
        }
        public static bool EscapePressed =>
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#else
            Input.GetKeyDown(KeyCode.Escape);
#endif
        public void Close()
        {
            if (_closing) return;
            _closing = true;
            CompendiumState.Close();
            Destroy(gameObject);
        }
        void OnDestroy()
        {
            if (s_open != this) return;
            s_open = null;
            if (!_closing && CompendiumState.IsOpen) CompendiumState.Close();
        }
    }
}
