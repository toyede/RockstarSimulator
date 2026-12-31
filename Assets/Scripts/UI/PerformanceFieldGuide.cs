using GameJamKit;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using Button = UnityEngine.UI.Button;

namespace ContextStage
{
    /// <summary>Tour notebook. Demonstrations use the normal deck and never submit plays to the run.</summary>
    public sealed class PerformanceFieldGuide : MonoBehaviour
    {
        static readonly Color Ink = new Color32(39, 29, 45, 255);
        static readonly Color Paper = new Color32(236, 224, 193, 255);
        static readonly Color Amber = new Color32(247, 181, 72, 255);
        readonly Button[] _tabs = new Button[5];
        readonly Image[] _steps = new Image[8];
        readonly Button[] _examples = new Button[5];
        static readonly Color Mint = new Color32(124, 243, 209, 255);
        static readonly Color Warning = new Color32(255, 146, 147, 255);
        static readonly Color Dim = new Color32(105, 98, 126, 255);
        const float LoopSeconds = 6.4f;
        const string MissionRoot = "UI/MissionArt/";
        static readonly string[] CalmCards = {"tempo_up", "hands_up", "guitar_solo"};
        static readonly string[] ExcitedCards = {"response_call", "pass_mic", "open_mosh_pit"};
        static readonly string[] Tags = {"CHILL", "SINGALONG", "MOSH"};
        RectTransform _screen, _scene;
        PerformanceFieldGuideArt _art;
        CardCatalog _cards;
        System.Action<float> _animate;
        Text _caption;
        string[] _beats;
        int _lastStep;
        Image _playIcon;
        Text _playLabel;
        bool _paused;
        void RefreshPlayer()
        {
            _playLabel.text=_paused?L("재생","Play"):L("일시정지","Pause");
            _playIcon.sprite=RoadKit.Art(_paused?"play":"pause");
        }
        RectTransform _page;
        Text _title, _copy, _index;
        Font _font;
        int _topic;
        float _clock;
        bool _closing;
        static PerformanceFieldGuide s_open;

        static string L(string ko, string en) => GameLanguage.Pick(ko, en);

        public static Button MakeEntry(Transform parent, CompendiumOrigin origin)
        {
            var button = MakeMenuButton(parent, L("공연 도감", "Gig guide"), () => Open(origin),
                new Vector2(32, 28), 204f);
            button.name = "OpenGigGuide";
            RoadKit.Menu(button,"book");
            return button;
        }

        /// <summary>일시정지 메뉴 왼쪽 아래에 같은 모양의 보조 버튼을 만든다.</summary>
        public static Button MakeMenuButton(Transform parent, string text, System.Action onClick, Vector2 position, float width)
        {
            var button = TourPrototypeUIFactory.CreateButton(parent, text, onClick, Ink);
            var r = (RectTransform)button.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 0);
            r.anchoredPosition = position;
            r.sizeDelta = new Vector2(width, 64);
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
            _page = TourPrototypeUIFactory.CreatePanel(transform, "GigNotebook", new Vector2(1568, 864), Vector2.zero, Paper);
            var frame = TourPrototypeUIFactory.CreatePanel(_page, "StageMonitor", new Vector2(800, 464), new Vector2(-320, -32), Ink);
            _screen = frame;
            _art = PerformanceFieldGuideArt.Load();
            _cards = CardCatalog.LoadDefault();
            for (int i = 0; i < _examples.Length; i++)
            {
                int n = i;
                var choice = Control("Example" + n, "", Vector2.zero, new Vector2(134,54),
                    () => ShowExample(n), "G03");
                choice.transform.SetParent(frame, false);
                RoadKit.Key(choice, "G03", 1.9f);
                var text = choice.GetComponentInChildren<Text>();
                text.resizeTextMaxSize = 22;
                _examples[i] = choice;
            }
            RoadKit.Skin(_page,"G01",5);
            RoadKit.Skin(frame,"G02");
            _index=Label("Page",32,new Vector2(-150,367),new Vector2(1030,52));
            _index.color=RoadKit.Cream;
            RoadKit.Add(_page,"book",44,44,-690,367);
            RoadKit.Add(_page,"G04",568,464,436,-32);
            _title=Label("Topic",36,new Vector2(438,138),new Vector2(482,56));
            _copy=Label("Notes",26,new Vector2(438,-77),new Vector2(482,294));
            _copy.resizeTextForBestFit=true;
            _copy.resizeTextMinSize=19; _copy.resizeTextMaxSize=27;
            _copy.lineSpacing=1.12f;
            var names=GameLanguage.English ?
                new[]{"Play cards","Read fans","Combo","Requests","Missions"} :
                new[]{"카드 내기","관객 읽기","콤보와 피버","특별 요청","미션"};
            for(int i=0;i<5;i++)
            {
                int n=i;
                var tab=Control("Topic"+n,names[i],new Vector2(-584+i*292,268),new Vector2(272,64),()=>ShowTopic(n),"G03");
                RoadKit.Add(tab.transform,"G05"+i,40,40,-96,2);
                var txt=tab.GetComponentInChildren<Text>();
                RoadKit.Place(txt,20,2,184,48);
                _tabs[i]=tab;
            }
            Control("Previous",L("이전","Prev"),new Vector2(390,-340),new Vector2(190,60),()=>ShowTopic((_topic+4)%5));
            Control("Next",L("다음","Next"),new Vector2(620,-340),new Vector2(190,60),()=>ShowTopic((_topic+1)%5));
            Control("Close",L("닫기","Close"),new Vector2(636,362),new Vector2(168,60),Close);
            var play=Control("Playback","",new Vector2(-596,-340),new Vector2(248,60),()=>{_paused=!_paused;RefreshPlayer();});
            _playLabel=play.GetComponentInChildren<Text>();
            RoadKit.Place(_playLabel,18,2,168,44);
            _playIcon=RoadKit.Add(play.transform,"pause",28,28,-84,2);
            var reset=Control("Restart",L("처음부터","Restart"),new Vector2(-330,-340),new Vector2(228,60),
                ()=>{_clock=0;_paused=false;RefreshPlayer();RenderFrame();});
            RoadKit.Add(reset.transform,"rewind",26,26,-75,2);
            RoadKit.Place(reset.GetComponentInChildren<Text>(),18,2,150,42);
            for(int i=0;i<8;i++)_steps[i]=RoadKit.Add(_page,"O03",32,8,-137+40*i,-340);
            ShowTopic(0);
            FitPage();
        }

        void FitPage()
        {
            if (_page == null) return;
            var canvas = (RectTransform)transform;
            _page.localScale = Vector3.one * Mathf.Min(1f, (canvas.rect.width - 36f) / 1568f,
                (canvas.rect.height - 36f) / 864f);
        }
        void OnRectTransformDimensionsChange() => FitPage();

        Text Label(string id, int size, Vector2 pos, Vector2 extent)
        {
            Text t = TourPrototypeUIFactory.CreateText(_page, id, size, TextAnchor.MiddleLeft, Ink);
            t.font = _font; t.horizontalOverflow = HorizontalWrapMode.Wrap;
            TourPrototypeUIFactory.SetRect(t.rectTransform, pos, extent);
            return t;
        }
        Button Control(string id, string caption, Vector2 pos, Vector2 size, System.Action action,string style="C03")
        {
            var button = TourPrototypeUIFactory.CreateButton(_page, caption, action, Ink);
            button.name = id;
            var t = button.GetComponentInChildren<Text>(); t.font = _font; t.color = Paper;
            TourPrototypeUIFactory.SetRect((RectTransform)button.transform, pos, size);
            RoadKit.Key(button,style,2.6f);
            t.resizeTextForBestFit=true;t.resizeTextMinSize=16;t.resizeTextMaxSize=26;
            return button;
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
        void ShowTopic(int index)
        {
            _topic=index; _clock=0; _paused=false;
            RefreshPlayer();
            for(int i=0;i<5;i++)
            {
                _tabs[i].GetComponentInChildren<Text>().color=i==index?RoadKit.Gold:RoadKit.Cream;
                _tabs[i].image.sprite=RoadKit.Art(i==index?"G03h":"G03");
                _tabs[i].GetComponent<RectTransform>().anchoredPosition=new Vector2(-584+i*292,i==index?275:268);
            }
            _index.text=L("공연 도감","GIG GUIDE")+"    /    "+L("투어 리허설 노트","REHEARSAL NOTES")+$"   0{index+1} / 05";
            string[] choices = index switch
            {
                0 => new[] {L("클릭", "Click"), L("위로 드래그", "Drag up")},
                1 => new[] {L("정장", "Suit"), L("트레이닝복", "Tracksuit"), L("펑크룩", "Punk"), L("비교", "Compare")},
                2 => new[] {L("피버 발동", "Fever"), L("콤보 유지", "Hold"), L("콤보 끊김", "Break")},
                3 => new[] {L("카드 > 관객", "Card > fan"), L("드래그", "Drag")},
                _ => new[] {L("소나기", "Rain"), L("깃발", "Flags"), L("정전", "Blackout"), L("카메라", "Cue"), L("보스", "Boss")}
            };
            float pitch = Mathf.Min(212, 720f / choices.Length);
            for(int i=0; i<_examples.Length; i++)
            {
                var b = _examples[i];
                b.gameObject.SetActive(i < choices.Length);
                if (!b.gameObject.activeSelf) continue;
                RoadKit.Place(b, (i - (choices.Length - 1) * .5f) * pitch, -163, pitch-10, 54);
                var t = b.GetComponentInChildren<Text>();
                t.text = choices[i];
                RoadKit.Place(t, 0, 2, pitch-28, 38);
            }
            ShowExample(0);
        }

        void ShowExample(int n)
        {
            _paused = false;
            RefreshPlayer();
            for (int i = 0; i < _examples.Length; i++)
                if (_examples[i].gameObject.activeSelf)
                {
                    _examples[i].image.sprite = RoadKit.Art(i == n ? "G03h" : "G03");
                    _examples[i].GetComponentInChildren<Text>().color = i == n ? RoadKit.Gold : RoadKit.Cream;
                }
            if (_scene) { _scene.gameObject.SetActive(false); Destroy(_scene.gameObject); }
            _scene = new GameObject("ExampleReel", typeof(RectTransform)).GetComponent<RectTransform>();
            _scene.SetParent(_screen, false);
            _scene.sizeDelta = new Vector2(736,400);
            _clock = 0;
            _lastStep = -1;
            _animate = null;
            if (!_art || _art.OutfitCount < 3 || !_cards)
            {
                _title.text = L("도감", "Guide");
                _copy.text = L("예시를 불러올 수 없습니다.", "Example unavailable.");
                return;
            }
            _caption = Note("Action", "", 0,-92,720,28, RoadKit.Gold);
            switch (_topic)
            {
                case 0: PlayCard(n == 1); break;
                case 1: ReadFans(n); break;
                case 2: Combo(n); break;
                case 3: Request(n == 1); break;
                default: Mission(n); break;
            }
            RenderFrame();
        }
        void Update()
        {
            if (_closing) return;
            if (!CompendiumState.IsOpen) { Destroy(gameObject); return; }
            if (EscapePressed && CompendiumState.LastToggleFrame != Time.frameCount) { Close(); return; }
            if (_paused)return;
            _clock += Time.unscaledDeltaTime;
            RenderFrame();
        }
        void RenderFrame()
        {
            if (!_caption) return;
            float progress = Mathf.Repeat(_clock / LoopSeconds, 1f);
            int frame = (int)(progress * _steps.Length);
            if (frame != _lastStep)
            {
                _lastStep = frame;
                for(int i=0; i<_steps.Length; i++) _steps[i].color = i<=frame ? RoadKit.Gold : Ink;
                _caption.text = _beats[frame < 2 ? 0 : frame < 5 ? 1 : 2];
            }
            _animate?.Invoke(progress);
        }

        Text Note(string name, string value, float x, float y, float width, int size, Color color)
        {
            var t = TourPrototypeUIFactory.CreateText(_scene, name, size, TextAnchor.MiddleCenter, color);
            t.font = _font;
            t.text = value;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 16;
            t.resizeTextMaxSize = size;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            RoadKit.Place(t, x, y, width, size+14);
            return t;
        }

        void Lesson(string title, string tip, string start, string action, string result)
        {
            _title.text = title;
            _copy.text = tip;
            _beats = new[] {start, action, result};
        }

        Image Icon(string id, Sprite sprite, float x, float y, float w, float h) =>
            Picture(_scene, id, new Vector2(w, h), new Vector2(x, y), sprite);

        Image Arrow(float x, float y) =>
            Icon("Then", Resources.Load<Sprite>("TutorialGuide/GoArrow"), x, y, 56, 34);

        CardDefinition Definition(string id) => _cards.TryGetCard(id, out var card) ? card : null;

        Image Card(string id, float x, float y, float width, bool showSight = false)
        {
            var card = Definition(id);
            var pic = Icon("Card_" + id, card ? card.Artwork : null, x, y, width, width*1.5f);
            if (!card) return pic;
            var r = pic.rectTransform;
            if (CardSlotUI.TryGetTargetMood(card, out var mood))
            {
                var badge = RoadKit.Add(r,"M031",width*.33f,width*.33f,width*.346f,width*.592f);
                Picture(badge.rectTransform,"Mood",Vector2.one*width*.20f,Vector2.zero,
                    mood == AudienceEngagementStage.Calm ? _art.CalmMoodIcon : _art.ExcitedMoodIcon);
            }
            if (showSight && card.Role == CardRole.Special)
                Picture(r,"Aim",Vector2.one*width*.25f,new Vector2(-.34f,.59f)*width,_art.Sight);
            if (width >= 85)
            {
                var label = TourPrototypeUIFactory.CreateText(r, "CardName", 17, TextAnchor.MiddleCenter, Color.white);
                label.font = _font;
                label.text = CardLingo.Name(id, card.DisplayName);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 13;
                label.resizeTextMaxSize = 18;
                RoadKit.Place(label,0,-width*.595f,width*.89f,width*.24f);
            }
            return pic;
        }

        Text Reaction(string id,int outfit,bool excited,float x,float y)
        {
            int value = _art.BaseReaction(Definition(id), _art.GetOutfit(outfit).preference, excited);
            return Note("Reaction", value.ToString("+0;-0;0"), x,y,142,36,
                value > 0 ? Mint : value < 0 ? Warning : Paper);
        }

        static void Pop(Transform target, float time, float trigger)
        {
            float t = Mathf.Clamp01((time-trigger)*7);
            target.localScale = Vector3.one * (1f + .16f * Mathf.Sin(Mathf.PI*t));
        }

        void PlayCard(bool drag)
        {
            Lesson(L("첫 카드 고르기","Your first card"),
                L("정장 입은 강아지가 가만히 듣고 있어요. 민트색 물결 카드를 찾아보세요.\n\n카드에 마우스를 올리면 반응을 미리 볼 수 있어요.\n\n클릭하거나 위로 끌어 놓으면 바로 연주해요.",
                  "A dog in a suit is listening quietly. Look for the mint card with a wave.\n\nHover to preview reactions.\n\nClick the card or drag it up and release to play it."),
                L("정장 + 잔잔한 자세","Suit + calm pose"),
                drag ? L("민트 카드를 위로 끌어 놓기","Drag up and release") : L("민트 카드를 클릭","Click the mint card"),
                L("강아지의 호응이 점수에 더해져요!","The dog cheers and adds to your score!"));
            var fan = Icon("Listener", _art.GetOutfit(0).firstAnimal, -258,46,152,162);
            Arrow(-132,46);
            string[] hand = {"guitar_solo", "tempo_up", "hands_up"};
            var cards = new Image[hand.Length];
            for (int i=0; i<hand.Length; i++)
            {
                cards[i] = Card(hand[i], i*128-16,26,102);
                if(i!=1) cards[i].color = Dim;
            }
            var result = Reaction(hand[1],0,false,-258,156);
            var name = Note("Selected",CardLingo.Name(hand[1],Definition(hand[1])?.DisplayName),112,156,314,26,Mint);
            var paw = Icon("Pointer", Resources.Load<Sprite>(drag ? "TutorialGuide/PawPoint" : "TutorialGuide/PawTap"),172,-14,94,62);
            _animate = t =>
            {
                float move = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.3f,.58f,t));
                float y = 26 + (drag ? 76 : 20)*move;
                cards[1].rectTransform.anchoredPosition = new Vector2(112,y);
                paw.rectTransform.anchoredPosition = new Vector2(180, y-28);
                paw.enabled = t < .625f;
                result.enabled = t >= .625f;
                name.enabled = !drag || t < .4f;
                Pop(cards[1].transform, t, .26f);
                Pop(fan.transform, t, .625f);
                Pop(result.transform, t, .625f);
            };
        }

        void ReadFans(int n)
        {
            if (n == 3)
            {
                Lesson(L("한 장, 세 가지 반응","One card, three fans"),
                    L("모두 잔잔한데 왜 점수가 다를까요?\n\n민트색 물결 카드를 냈을 때 정장 차림은 크게 호응하고 트레이닝복은 조금 호응해요.\n\n펑크룩은 오히려 점수가 깎여요.",
                      "All three bears are calm. Play a mint wave card.\n\nThe suit loves it, the tracksuit likes it a little.\n\nThe punk fan costs you points. Read the whole crowd."),
                    L("모두 같은 기분, 다른 옷차림","Same mood, different outfits"),
                    L("민트색 물결 카드 한 장을 내면?","Play one mint wave card"),
                    L("세 반응을 더한 값이 기본 점수예요","Add all three reactions for your base score"));
                Card(CalmCards[0],-278,52,109);
                Arrow(-165,52);
                var values = new Text[3];
                for(int i=0;i<3;i++)
                {
                    int x=-50+148*i;
                    Icon("Bear",_art.GetOutfit(i).secondAnimal,x,56,119,148);
                    Note("Taste",Tags[i],x,-34,142,19, RoadKit.Cream);
                    values[i] = Reaction(CalmCards[0],i,false,x,157);
                }
                _animate=t=>
                {
                    for(int i=0;i<values.Length;i++)
                    {
                        values[i].enabled=t>=.38f+i*.09f;
                        Pop(values[i].transform,t,.38f+i*.09f);
                    }
                };
                return;
            }
            string outfit = n == 0 ? L("정장","Suit") : n == 1 ? L("트레이닝복","Tracksuit") : L("펑크룩","Punk");
            string color = n == 0 ? L("민트","Mint") : n == 1 ? L("보라","Purple") : L("빨강","Red");
            Lesson(outfit + "  /  " + Tags[n],
                L("1. 옷 종류로 카드 색을 고르세요.\n정장 = 민트 / 트레이닝복 = 보라\n펑크룩 = 빨강\n\n2. 같은 곰도 자세가 달라져요.\n가만히 들으면 물결, 뛰면 불꽃!\n\n다른 옷을 눌러 비교해 보세요.",
                  "1. The outfit tells you the card color. Suit: mint. Tracksuit: purple. Punk: red.\n\n2. The same bear can change moods. Wave for calm, flame for excited.\n\nTry another outfit below."),
                L($"옷 종류는 {outfit}, 카드 색은 {color}!",$"{outfit} outfit: pick {color.ToLowerInvariant()} cards"),
                L("잔잔할 때는 물결 카드","Calm? Pick the wave"),
                L("신났을 때는 불꽃 카드","Excited? Pick the flame"));
            var sprites=_art.GetOutfit(n);
            var pair = new Image[2];
            var points = new Text[2];
            for(int i=0; i<2; i++)
            {
                int x=i==0?-180:180;
                bool hot=i==1;
                string id=hot?ExcitedCards[n]:CalmCards[n];
                Icon("Bear",hot?sprites.excited:sprites.secondAnimal,x-83,46,144,152);
                pair[i]=Card(id,x+60,46,105);
                Icon("BigMood",hot?_art.ExcitedMoodIcon:_art.CalmMoodIcon,x-120,159,38,38);
                Note("Pose",hot?L("신난","Excited"):L("잔잔한","Calm"),x-37,158,121,24,RoadKit.Cream);
                points[i]=Reaction(id,n,hot,x+77,158);
            }
            _animate=t=>
            {
                for(int i=0;i<2;i++)
                {
                    bool active=t<.25f || (t<.625f)==(i==0);
                    pair[i].color=active?Color.white:Dim;
                    points[i].enabled=active;
                    Pop(pair[i].transform,t,i==0?.25f:.625f);
                }
            };
        }

        void Combo(int n)
        {
            int goal = _art.ComboGoal;
            int before = Mathf.Max(0,goal-1);
            int after = n == 0 ? goal : n == 1 ? before : 0;
            string result = n == 0 ? L("호응이 플러스! 피버 시작","Positive! Fever starts") :
                n == 1 ? L("합계 0, 콤보 유지","Zero: your combo holds") : L("합계가 마이너스, 콤보 끊김","Negative: combo lost");
            Lesson(L("콤보와 피버", "Combo & Fever"),
                L($"관객 전체의 호응을 더해요.\n플러스면 콤보가 올라가고,\n0이면 유지, 마이너스면 끊겨요.\n\n{goal}콤보마다 피버가 시작돼요.\n피버 중에는 공연 카드로 보너스 점수를 노리세요.",
                  $"Add up the crowd's reactions. Positive builds your combo, zero holds it, negative breaks it.\n\nEvery {goal} combos starts Fever. Play performance cards for bonus points."),
                L($"현재 {before}콤보, 관객은 한 명",$"One fan and a combo of {before}"),
                L("민트색 물결 카드 한 장!","Play a mint wave card"),result);
            var first=Note("ComboBefore",before+" COMBO", -191,150,306,34,RoadKit.Cream);
            Arrow(0,150);
            var next=Note("ComboAfter",after+" COMBO",191,150,306,34,n==0?RoadKit.Gold:n==1?Paper:Warning);
            var fan = _art.GetOutfit(n);
            Icon("Bear",n==0?fan.secondAnimal:fan.excited,-248,24,158,150);
            var card = Card(CalmCards[0],-76,20,101);
            var score = Reaction(CalmCards[0],n,n!=0,59,24);
            var logo = n==0 ? Icon("Fever",_art.FeverLogo,223,26,216,103) : null;
            var verdict = n==0 ? null : Note("ComboResult",n==1?L("유지","HOLD"):L("끊김","BREAK"),223,26,212,34,n==1?Paper:Warning);
            _animate=t=>
            {
                first.color=t<.625f?RoadKit.Cream:Dim;
                score.enabled=t>=.33f;
                next.enabled=t>=.625f;
                if(logo)logo.enabled=next.enabled;
                if(verdict)verdict.enabled=next.enabled;
                Pop(card.transform,t,.25f);
                Pop(next.transform,t,.625f);
                if(logo)Pop(logo.transform,t,.625f);
            };
        }

        void Request(bool drag)
        {
            Lesson(L("특별 관객 저격","Special requests"),
                L("앵무새 옆 작은 카드와 같은 그림을 손패에서 찾으세요.\n\n카드를 누른 뒤 앵무새를 누르거나, 카드를 앵무새에게 끌어 놓으세요.\n\n마이크를 넘기면 보너스 점수와 관객 전체의 몰입도를 얻어요.",
                  "Find the card pictured beside the parrot.\n\nClick the card, then the parrot. Or drag the card onto the parrot.\n\nPass the Mic earns bonus points and boosts everyone's engagement."),
                L("요청 그림과 같은 카드를 찾으세요","Match the picture next to the fan"),
                drag?L("앵무새까지 끌어서 놓기","Drag onto the parrot"):L("카드 클릭 후 앵무새 클릭","Click the card, then the parrot"),
                L("요청 성공! 보너스 점수 + 전원 몰입도 상승","Hit! Bonus points and more engagement"));
            var parrot=Icon("Parrot",_art.RequestingFan,211,63,325,325);
            var ask=Card("pass_mic",81,119,67);
            Arrow(93,28);
            var card=Card("pass_mic",-186,49,129,true);
            var sight=Icon("Aim",TutorialDragGuideUI.Reticle(),211,47,160,160);
            var paw=Icon("Pointer",Resources.Load<Sprite>(drag?"TutorialGuide/PawPoint":"TutorialGuide/PawTap"),-135,23,113,57);
            var check=Icon("Hit",RoadKit.Art("tick"),126,130,72,58);
            check.color=Mint;
            _animate=t=>
            {
                float x=Mathf.Lerp(-186,211,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.28f,.54f,t)));
                card.rectTransform.anchoredPosition=new Vector2(drag?Mathf.Min(x,124): -186,49);
                paw.rectTransform.anchoredPosition=new Vector2(x+66,26);
                sight.enabled=t>=.26f&&t<.625f;
                paw.enabled=t<.625f;
                ask.enabled=paw.enabled;
                check.enabled=!paw.enabled;
                card.gameObject.SetActive(!drag||paw.enabled);
                if(drag) card.transform.localScale=Vector3.one*Mathf.Lerp(1f,.55f,Mathf.InverseLerp(.3f,.54f,t));
                else Pop(card.transform,t,.24f);
                Pop(parrot.transform,t,.625f);
            };
        }

        void Mission(int example)
        {
            switch (example)
            {
                case 0: Rain(); break;
                case 1: Flags(); break;
                case 2: Blackout(); break;
                case 3: CameraCue(); break;
                default: Battle(); break;
            }
        }

        void Rain()
        {
            Lesson(L("소나기","Rain shower"),
                L("비가 오면 몰입도가 빨리 떨어져요. 우산이 뜬 관객의 옷과 자세를 보세요.\n\n비가 그칠 때 목표 인원만큼 남아 있어야 해요.\n\n새로 들어온 관객은 세지 않아요.",
                  "Engagement drops faster in the rain. Look at the fans with umbrellas and match their outfits and poses.\n\nKeep enough of them until the rain stops. New arrivals don't count."),
                L("예시: 원래 있던 다섯 명 중 넷 지키기","Example: keep four of the original five"),
                L("한 명 이탈! 남은 관객의 취향을 맞춰요","One left! Match the remaining fans"),
                L("네 명이 남아 소나기 통과!","Four fans stayed. Mission clear!"));
            var umbrella=Resources.Load<Sprite>(MissionRoot+"mission_rain_keep");
            var crowd=new Image[5];
            var markers=new Image[5];
            for(int i=0;i<5;i++)
            {
                var suit=_art.GetOutfit(i==4 ? 2 : i%2);
                int x=105*i-294;
                crowd[i]=Icon("OriginalFan",i<2 || i==4?suit.firstAnimal:suit.secondAnimal,x,21,99,133);
                markers[i]=Icon("Umbrella",umbrella,x,128,52,52);
            }
            var card=Card("hands_up",270,35,116);
            var count=Note("FansLeft","",270,159,170,30,Mint);
            _animate=t=>
            {
                crowd[4].enabled=markers[4].enabled=t<.25f;
                count.text=t<.25f?"5 / 4":"4 / 4";
                Pop(card.transform,t,.3f);
                for(int i=0;i<4;i++)Pop(crowd[i].transform,t,.46f+.025f*i);
                Pop(count.transform,t,.625f);
            };
        }

        void Flags()
        {
            Lesson(L("깃발 웨이브","Flag wave"),
                L("흰 깃발 두 개를 찾아보세요.\n\n여기서는 정장 관객에게 민트 카드를, 펑크룩 관객에게 빨간 카드를 내면 돼요.\n\n두 명이 각각 한 번씩 호응하면 깃발이 모두 금색이 돼요.",
                  "Find the two white flags.\n\nHere, play mint for the suit and red for the punk fan.\n\nEach flag turns gold when its fan cheers. Get both, not the same fan twice."),
                L("서로 다른 두 관객을 찾으세요","Find both flag bearers"),
                L("정장 관객 호응! 이제 반대쪽도","The suit cheered! Now the other flag"),
                L("두 깃발 모두 금색!","Both flags turned gold!"));
            var white=new Sprite[6];
            var gold=new Sprite[6];
            for(int i=0;i<6;i++)
            {
                white[i]=Resources.Load<Sprite>(MissionRoot+$"wave_ivory_{i:00}");
                gold[i]=Resources.Load<Sprite>(MissionRoot+$"wave_gold_{i:00}");
            }
            var flags=new Image[2];
            var plays=new Image[2];
            for(int i=0;i<2;i++)
            {
                int x=i==0?-187:171;
                int taste=i*2;
                Icon("Staff",Resources.Load<Sprite>(MissionRoot+"wave_staff"),x-18,73,12,184);
                flags[i]=Icon("Flag",white[0],x+25,129,92,61);
                Icon("Bearer",_art.GetOutfit(taste).firstAnimal,x-65,7,140,143);
                plays[i]=Card(CalmCards[taste],x+76,10,89);
            }
            _animate=t=>
            {
                int frame=(int)(t*48)%6;
                for(int i=0;i<2;i++)
                {
                    float when=i==0?.3f:.625f;
                    flags[i].sprite=t>=when?gold[frame]:white[frame];
                    plays[i].color=t<when-.18f?Dim:Color.white;
                    Pop(plays[i].transform,t,when-.12f);
                    Pop(flags[i].transform,t,when);
                }
            };
        }

        void Blackout()
        {
            Lesson(L("정전","Blackout"),
                L("불이 꺼지기 전, 어떤 옷이 많았는지 기억해 두세요.\n\n목표 장수만큼 공연 카드를 내고, 불이 켜질 때까지 MISS가 없어야 보너스를 받아요.\n\n드로우와 리롤은 장수에서 빠져요.",
                  "Remember the outfits before the lights go out.\n\nPlay enough performance cards and avoid a MISS until the lights return for a bonus.\n\nDraw and Reroll don't count."),
                L("불이 꺼지기 전: 정장 두 명","Remember the suits before blackout"),
                L("정전! 기억해 둔 민트 카드 사용","Lights out! Play mint for the suits"),
                L("불이 켜질 때까지 MISS 0!","Lights back on! No misses."));
            var suit=_art.GetOutfit(0);
            var a=Icon("Suit",suit.firstAnimal,-252,47,150,168);
            var b=Icon("Suit",suit.secondAnimal,-91,47,150,168);
            Icon("Power",Resources.Load<Sprite>(MissionRoot+"mission_blackout"),63,47,75,75);
            var card=Card("tempo_up",225,33,114);
            var verdict=Note("Miss","MISS 0",225,154,227,30,Mint);
            _animate=t=>
            {
                a.color=b.color=t>=.25f&&t<.76f?Dim:Color.white;
                verdict.enabled=t>=.49f;
                Pop(card.transform,t,.35f);
                Pop(verdict.transform,t,.625f);
            };
        }

        void CameraCue()
        {
            Lesson(L("카메라 큐","Camera cue"),
                L("왼쪽부터 표시된 순서대로 카드 색을 맞추세요.\n\n필요한 색이 없나요? 드로우나 리롤을 쓰면 순서를 유지할 수 있어요.\n\n다른 색을 내면 처음부터 다시!",
                  "Follow the colors from left to right.\n\nMissing a color? Use Draw or Reroll to keep your place.\n\nA wrong color sends you back to the start."),
                L("민트부터 시작","Start with mint"),
                L("두 번째는 빨강","Red is second"),
                L("마지막은 보라! 큐 완료","Purple last! Cue complete"));
            int[] order={0,2,1};
            var row=new Image[3];
            var checks=new Image[3];
            for(int i=0;i<3;i++)
            {
                int x=-221+i*221;
                int taste=order[i];
                row[i]=Card(CalmCards[taste],x,37,114);
                Note("Cue",Tags[taste],x,159,212,24,RoadKit.Cream);
                checks[i]=Icon("Check",RoadKit.Art("tick"),x+66,117,54,45);
                checks[i].color=Mint;
                if(i<2)Arrow(x+110,37);
            }
            _animate=t=>
            {
                for(int i=0;i<3;i++)
                {
                    float start=i==0?0:i==1?.25f:.625f;
                    row[i].color=t>=start?Color.white:Dim;
                    checks[i].enabled=t>=start+.18f;
                    Pop(row[i].transform,t,start+.04f);
                }
            };
        }

        void Battle()
        {
            int target=_art.UnsealedGoal;
            Lesson(L("보스전 / 카드 봉인","Boss / Kill Switch"),
                L($"봉인되지 않은 공연 카드로 점수를 내세요. 기본 패턴은 {target}번!\n\nB2B : 지정 카드마다 한 장씩\nGUEST LIST : 특별 관객 저격\nBEATMATCH : 콤보 지키며 연주\nDROP : 시간 안에 피버 발동",
                 $"Score {target} times with unlocked cards in a normal Kill Switch.\n\nB2B: Play each pictured card.\nGUEST LIST: Hit the request.\nBEATMATCH: Keep your combo.\nDROP: Trigger Fever in time."),
                L("예시: 민트색 일반 카드가 봉인됐어요","Example: normal mint cards are locked"),
                L("나머지 카드로 호응을 얻으세요","Score with the other cards"),
                L("패턴 돌파! 상대 관객 합류","Pattern cleared! Win fans from your rival"));
            var locked=Card("tempo_up",-245,48,114);
            locked.color=Dim;
            Icon("Lock",Resources.Load<Sprite>(MissionRoot+"mission_boss_lock"),-245,48,76,76);
            var first=Card("hands_up",-59,48,114);
            var second=Card("guitar_solo",111,48,114);
            Note("Pattern","KILL SWITCH",-59,158,371,27,RoadKit.Gold);
            var count=Note("Unlock","",272,44,146,36,Mint);
            var zero=$"0 / {target}";
            var one=$"1 / {target}";
            var all=$"{target} / {target}";
            _animate=t=>
            {
                count.text=t<.31f?zero:t<.625f?one:all;
                Pop(first.transform,t,.25f);
                Pop(second.transform,t,.55f);
                Pop(count.transform,t,.625f);
            };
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
