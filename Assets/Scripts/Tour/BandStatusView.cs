using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using static ContextStage.GameLanguage;

namespace ContextStage
{
    // The same modal is opened from the map and the final ticket. No writes to the run.
    internal sealed class BandStatusView : MonoBehaviour
    {
        static BandStatusView _open;
        static int _closedFrame = -1;
        internal static bool BlocksMap => _open != null || _closedFrame == Time.frameCount;
        static readonly Color32 Ink = new(9, 7, 22, 255), Cream = new(255, 240, 210, 255),
            Gold = new(255, 207, 85, 255), Muted = new(173, 172, 204, 255);
        static readonly Color32[] Hue = { new(60,243,255,255), new(194,138,255,255), new(255,96,86,255) };
        static readonly Vector2Int[] Zones = { new(338,3), new(213,254), new(460,254) };
        static readonly Vector2Int[] Tips = { new(423,80), new(292,224), new(554,224) };
        static string Axis(int i) => i == 0 ? Pick("연주력","Skill") :
            i == 1 ? Pick("교감력","Bond") : Pick("장악력","Impact");
        static readonly string[,] Ranks = {
            { "아마추어","실력파","거장" }, { "언더그라운드","라이징 스타","슈퍼스타" }, { "듣보","감초","카리스마" }
        };
        static readonly string[,] EnglishRanks = {
            { "Amateur","Virtuoso","Maestro" }, { "Underground","Rising Star","Superstar" }, { "Nobody","Scene Stealer","Charisma" }
        };
        static string Rank(int i, int j) => Pick(Ranks[i,j], EnglishRanks[i,j]);

        internal static string EarnedTitles(Vector3Int xp)
        {
            var rules = BandReputationRules.Current;
            string Title(int i) => Rank(i, rules.Level(xp[i])-1);
            return $"{Title(0)}  ·  {Title(1)}  ·  {Title(2)}";
        }

        RectTransform _frame, _content, _help;
        TMP_FontAsset _font;
        TourRunState _run;
        BandReputationRules _rules;
        Texture2D _plot;
        Vector3Int _points, _from;
        float _elapsed;
        int _count, _total;
        bool _final;
        GameObject _returnSelection;

        static BandStatusView Open(string id)
        {
            Canvas canvas = TourPrototypeUIFactory.CreateCanvas(id, 31010);
            var view = canvas.gameObject.AddComponent<BandStatusView>();
            _open = view;
            if (EventSystem.current != null)
            {
                view._returnSelection = EventSystem.current.currentSelectedGameObject;
                EventSystem.current.SetSelectedGameObject(null);
            }
            TourPrototypeUIFactory.CreateFullscreenImage(canvas.transform, Color.black).raycastTarget = true;
            return view;
        }

        public static void ViewArt(Sprite art)
        {
            if (art == null || _open != null) return;
            var view = Open("ArtworkOnly");
            var image = TourPrototypeUIFactory.CreateFullscreenImage(view.transform, Color.white);
            image.name = "DismissArtwork";
            image.sprite = art;
            image.preserveAspect = true;
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(view.Close);
        }

        public static void Show(TourRunState run, bool final)
        {
            if (run == null || _open != null) return;
            var v = Open("BandStatus");
            v._font = DialogueCatalog.LoadDefault()?.Style?.Font;
            v._rules = BandReputationRules.Current;
            v._final = final;
            v._run = run;
            v._total = run.stageResults?.Count ?? 0;
            v._frame = new GameObject("Layout", typeof(RectTransform)).GetComponent<RectTransform>();
            v._frame.SetParent(v.transform,false);
            v._frame.sizeDelta = new Vector2(1920,1080);
            v.OnRectTransformDimensionsChange();
            v._points = BandReputation.Read(run, v._total - 1).points;
            v.Page(v._total);
        }

        void OnRectTransformDimensionsChange()
        {
            if (!_frame) return;
            var size = ((RectTransform)transform).rect.size;
            _frame.localScale = Vector3.one * Mathf.Min(size.x/1920f, size.y/1080f);
        }

        void Close()
        {
            _closedFrame = Time.frameCount;
            gameObject.SetActive(false);
            if (_returnSelection && _returnSelection.activeInHierarchy && EventSystem.current)
                EventSystem.current.SetSelectedGameObject(_returnSelection);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_plot) Destroy(_plot);
            if (_open == this) _open = null;
        }

        void Update()
        {
            if (PerformanceFieldGuide.EscapePressed)
            {
                if (_help) Clear(ref _help);
                else Close();
                return;
            }
            if (_plot && _elapsed < 1)
            {
                _elapsed = Mathf.Min(1, _elapsed + Time.unscaledDeltaTime / .42f);
                Draw(Vector3.Lerp(_from, _points, 1 - Mathf.Pow(1 - _elapsed, 3)));
            }
        }

        static void Clear(ref RectTransform item)
        {
            if (item) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
            item = null;
        }

        RectTransform Box(string id, int x, int y, int width, int height, Transform parent = null)
        {
            RectTransform r = new GameObject(id, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent ? parent : (_help ? _help : _content), false);
            r.anchorMin = r.anchorMax = Vector2.up;
            r.pivot = Vector2.up;
            r.sizeDelta = new Vector2(width,height)*3;
            r.anchoredPosition = new Vector2(x,-y)*3;
            return r;
        }

        RawImage Layer(string id, int x, int y, int w, int h, Texture t = null)
        {
            var img = Box(id,x,y,w,h).gameObject.AddComponent<RawImage>();
            img.texture = t ? t : Resources.Load<Texture2D>("Show/BandStatus/"+id);
            img.raycastTarget = false;
            return img;
        }

        Image Block(string id, int x, int y, int w, int h, Color color)
        {
            var img = Box(id,x,y,w,h).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        Button Hit(string id, int x, int y, int w, int h, System.Action click)
        {
            var img = Block(id,x,y,w,h,Color.white);
            img.raycastTarget = true;
            var button = img.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            button.transition=Selectable.Transition.None;
            if(id=="Back" || id=="HowToEarn" || id.EndsWith("Guide"))
            {
                var mark=RoadKit.Add(img.transform,"C04",24,24,w*1.5f-12,h*1.5f-12);
                mark.rectTransform.localScale=new Vector3(-1,-1,1);
                button.targetGraphic=mark;
                var states=button.colors;
                states.normalColor=Color.clear;
                states.selectedColor=states.highlightedColor=Color.white;
                states.pressedColor=Gold;
                button.colors=states;button.transition=Selectable.Transition.ColorTint;
            }
            img.color=Color.clear;
            if(id!="Dismiss"&&!id.StartsWith("Axis")&&!id.StartsWith("Lamp"))
                button.gameObject.AddComponent<RoadFocus>();
            button.onClick.AddListener(()=>click());
            UIInteractionSfx.Ensure(button);
            return button;
        }

        void Label(string value, int x, int y, int w, int h, int size, Color color)
        {
            var t = Box("Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font) t.font = _font;
            t.color = color;
            t.fontSizeMax = t.fontSize = size * 3;
            t.fontSizeMin = 18;
            t.enableAutoSizing = true;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.text = value;
        }

        void Page(int count)
        {
            Clear(ref _content);
            _count = count;
            int index = Mathf.Clamp(count - 1, 0, 4);
            var band = BandReputation.Read(_run,count);
            _from = _points;
            _points = band.points;
            _elapsed = 0;
            _content = Box("Show"+count,0,0,640,360,_frame);
            var rig=Layer("Rig",0,0,640,360);
            Layer("Poster"+index,0,0,229,360);
            if (!_plot) _plot = new Texture2D(W,H,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point };
            Layer("Growth",295,87,W,H,_plot);
            Draw(_from);
            bool max = Mathf.Min(_points.x, Mathf.Min(_points.y, _points.z)) >= _rules.maximum;
            Layer(max ? "Crown1" : "Crown0",370,123,106,106);
            for (int i=0; i<3; i++)
            {
                int slot = i;
                int x = Zones[i].x, y = Zones[i].y, level = _rules.Level(_points[i]);
                var tab=Layer("AxisInk"+i,x,y,172,53,rig.texture);
                tab.uvRect=new Rect(x/640f,1-(y+53)/360f,172/640f,53/360f);
                var panel=tab.rectTransform;
                panel.pivot=Vector2.one*.5f;
                panel.anchoredPosition+=new Vector2(258,-79.5f);
                int first=_content.childCount;
                Label(Axis(i),x+43,y+3,57,22,17,Ink);
                Label(level.ToString(),x+118,y+3,19,22,19,Ink);
                if (level == 3) Label("MAX",x+21,y+26,37,21,11,Gold);
                Label(Rank(i,level-1),x+(level==3 ? 58 : 22),y+25,level==3 ? 92 : 128,23,16,level==3 ? Gold : Color.white);
                int filled = Mathf.RoundToInt(18f * _points[i] / _rules.maximum);
                for (int j=0; j<Mathf.Min(filled,18); j++)
                    Block("Tick",x+24+7*j,y+49,6,2,level==3 ? Gold : Hue[i]);
                while(_content.childCount>first)
                {
                    var child=(RectTransform)_content.GetChild(first);
                    var pos=child.anchoredPosition;
                    child.SetParent(panel,false);
                    child.anchoredPosition=pos-new Vector2(x,-y)*3;
                }
                var axis=Hit("Axis"+i,x,y,172,53,()=>Help(slot)).gameObject.AddComponent<RigFocus>();
                var lamp=Hit("Lamp"+i,Tips[i].x-24,Tips[i].y-23,48,46,()=>Help(slot)).gameObject.AddComponent<RigFocus>();
                axis.panel=panel; axis.other=lamp;
                var rim=Box("SpotRim",Tips[i].x-24,Tips[i].y-23,48,46);
                for(int j=0;j<4;j++){
                    var tick=RoadKit.Add(rim,"C04",30,30);
                    tick.rectTransform.anchorMin=tick.rectTransform.anchorMax=new Vector2(j%2,j/2);
                    tick.rectTransform.anchoredPosition=new Vector2(j%2==0?14:-14,j/2==0?14:-14);
                    tick.rectTransform.localScale=new Vector3(j%2==0?1:-1,j/2==0?-1:1,1);
                }
                axis.rim=rim.gameObject;
                axis.rim.SetActive(false);
            }
            string title = count == 0 ? Pick("무명의 밴드","Unknown band") :
                max ? Pick("전설의 록스타","Rock legends") :
                Rank(band.Leader,_rules.Level(_points[band.Leader])-1);
            Label(title,5,243,192,26,17,Ink);
            string voice = count == 0 ? Pick("첫 공연을 기다리는 중","Ready for our debut") :
                max ? Pick("“골목 때부터 팬이야!”","“Fans since day one!”") :
                band.Leader == 0 ? Pick("“잠깐, 저 노래 뭐지?”","“What was that song?”") :
                band.Leader == 1 ? Pick("“다음 공연은 언제?”","“When’s the next gig?”") :
                Pick("“펜스가 들썩였어!”","“The floor shook!”");
            Label(voice,7,271,190,28,15,Cream);
            Label((_final && count == _total ? "FINAL" : "TOUR") + $"  {count:00} / 05",44,309,122,15,11,Gold);
            Label(count==0 ? Pick("공연 전","Pre-show") : Venue(index),42,324,125,23,16,Color.white);
            if (count > 1) PageArrow(false);
            if (count < _total) PageArrow(true);
            Label(_final ? Pick("최종 명성","Final stats") : Pick("밴드 명성","Band stats"),217,320,84,30,16,Cream);
            Label(Pick("획득 방법","How to earn"),327,320,86,30,15,Muted);
            Hit("HowToEarn",302,317,112,40,()=>Help(0));
            if (band.shows > 0 && _points[band.Leader] > 0)
                Label(Axis(band.Leader)+" "+_points[band.Leader],416,320,86,30,13,Hue[band.Leader]);
            Label(_final ? Pick("기록으로","Records") : Pick("투어로","Tour map"),510,322,101,27,16,Ink);
            Hit("Back",506,319,122,34,Close);
        }

        void PageArrow(bool next)
        {
            int x = next ? 184 : 26;
            Block("Arrow",x-8,318,16,16,Color.white).sprite=RoadKit.Art(next?"next":"back");
            Hit(next?"Next":"Prev",x-16,305,32,43,()=>Page(_count+(next ? 1 : -1)));
        }

        static string Venue(int i) => i switch
        {
            0 => Pick("골목","Alley"), 1 => Pick("라이브홀","Live hall"),
            2 => Pick("페스티벌","Festival"), 3 => Pick("방송국","TV studio"),
            _ => Pick("스타디움","Stadium")
        };


        void Help(int i)
        {
            Clear(ref _help);
            _help = Box("Guide"+i,0,0,640,360,_frame);
            Block("Shade",0,0,640,360,new Color32(6,5,18,201));
            Hit("Dismiss",0,0,640,360,()=>Clear(ref _help));
            Layer("Help"+i,120,86,400,196).raycastTarget = true;
            Label(Axis(i)+Pick(" 올리는 법"," tips"),165,100,156,32,17,Ink);
            int xp = _points[i], level = _rules.Level(xp);
            int begin = level == 1 ? 0 : _rules.rising, end = level==1 ? _rules.rising : _rules.maximum;
            Label(level == 3 ? "MAX" : "LV."+level,346,100,37,19,11,Hue[i]);
            Label(level == 3 ? xp+" EXP" : xp+" / "+end,384,100,74,19,11,Cream);
            Block("XP",349,121,Mathf.RoundToInt(106*Mathf.InverseLerp(begin,end,xp)),4,Hue[i]).sprite=RoadKit.Art("X08");
            Label(i==0 ? Pick("손패에서 호응이 가장 좋은 카드를 골라 봐.","Pick the card with the best reaction.") :
                i==1 ? Pick("특별 관객이 원하는 카드를 건네고,","Answer special requests. Win over the crowd.") :
                Pick("콤보를 이어 피버를 자주 터뜨려 봐.","Chain combos to trigger Fever often."),
                157,142,338,25,15,Cream);
            Label(i==0 ? Pick("미션을 깨고 높은 공연 등급을 받아 봐!","Clear missions and aim for high ranks!") :
                i==1 ? Pick("떠나려는 관객의 마음을 돌려 봐!","Bring wavering fans back before they leave!") :
                Pick("피버가 시작되면 카드를 마음껏 쏟아내!","Play lots of music cards during Fever!"),
                157,168,338,25,15,Cream);
            for (int j=0;j<3;j++)
            {
                int x = 210+110*j;
                bool active = j+1 == level;
                Label(j==2?"MAX":"LV."+(j+1),x-40,210,80,17,11,active ? Hue[i] : Muted);
                Label(Rank(i,j),x-52,225,104,24,15,active ? Color.white : Muted);
                if (active) Block("Current",x-28,251,56,2,Hue[i]);
            }
            Hit("CloseGuide",458,96,42,39,()=>Clear(ref _help));
            Hit("PrevGuide",128,207,30,54,()=>Help((i+2)%3));
            Hit("NextGuide",482,207,30,54,()=>Help((i+1)%3));
        }

        // Rasterize only the changing triangle at the resolution of the approved 640x360 art.
        const int W=256,H=150;
        readonly Color32[] _pixels = new Color32[W*H];
        readonly Vector2Int[] _vertices = new Vector2Int[3];

        void Dot(int x,int y,int radius,Color32 c)
        {
            for (int dy=-radius;dy<=radius;dy++)
                for (int dx=-radius;dx<=radius;dx++)
                    if (dx*dx+dy*dy <= radius*radius && (uint)(x+dx)<W && (uint)(y+dy)<H)
                        _pixels[(H-1-y-dy)*W+x+dx]=c;
        }

        void Outline(int radius,Color32 c)
        {
            for(int i=0;i<3;i++)
            {
                var a=_vertices[i];
                var b=_vertices[(i+1)%3];
                int n=Mathf.Max(Mathf.Abs(b.x-a.x),Mathf.Abs(b.y-a.y));
                for(int j=0;j<=n;j++)
                    Dot(a.x+(b.x-a.x)*j/n,a.y+(b.y-a.y)*j/n,radius,c);
            }
        }

        void Draw(Vector3 xp)
        {
            System.Array.Clear(_pixels,0,_pixels.Length);
            Vector2 center = new(423,176);
            bool max=true;
            for(int i=0;i<3;i++)
            {
                float t=Mathf.Clamp01(xp[i]/_rules.maximum);
                if(t<1)max=false;
                _vertices[i]=Vector2Int.RoundToInt(Vector2.Lerp(center,Tips[i],.24f+.56f*t))-new Vector2Int(295,87);
            }
            var a=_vertices[0]; var b=_vertices[1]; var c=_vertices[2];
            for(int y=a.y;y<=Mathf.Max(b.y,c.y);y++)
            {
                int left=a.x+(b.x-a.x)*(y-a.y)/(b.y-a.y);
                int right=a.x+(c.x-a.x)*(y-a.y)/(c.y-a.y);
                for(int x=left;x<=right;x++)
                {
                    float f=(x-left)/(float)Mathf.Max(1,right-left);
                    float t=(y-a.y)/Mathf.Lerp(b.y-a.y,c.y-a.y,f);
                    if(t>1)continue;
                    Color32 color=Color32.Lerp(Hue[0],Color32.Lerp(Hue[1],Hue[2],f),t);
                    color.a=133;
                    _pixels[(H-1-y)*W+x]=color;
                }
            }
            Outline(2,Ink);
            Outline(1,max?Gold:Color.white);
            Outline(0,max?Cream:Ink);
            for(int i=0;i<3;i++)
            {
                var p=_vertices[i];
                Dot(p.x,p.y,6,Ink); Dot(p.x,p.y,4,Hue[i]); Dot(p.x,p.y,2,Color.white);
            }
            _plot.SetPixels32(_pixels);
            _plot.Apply(false);
        }
    }
}
