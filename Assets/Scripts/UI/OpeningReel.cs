using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using GameJamKit;
using static ContextStage.TourBillboard;

namespace ContextStage
{
    /// <summary>First visit and voluntary replays. The tour is not created until StartTour.</summary>
    [DisallowMultipleComponent]
    public sealed class OpeningReel : MonoBehaviour
    {
        const string Seen = "RR.Opening.v1";
        const float End = 20f;
        const int W = 480, H = 270;
        RectTransform _film;
        Canvas _controls;
        CanvasGroup _black;
        GameObject _cover, _replay;
        Image _irisTop, _irisBottom, _wash, _alley, _supports, _stage, _dj, _fan, _wall;
        Image _raccoon, _hedgehog, _poster, _tape, _curl, _tab, _logo, _shade;
        TourBillboard _board;
        readonly Image[] _lights = new Image[4], _glints = new Image[9], _walk = new Image[3];
        readonly Sprite[] _djFrames = new Sprite[6], _strides = new Sprite[12];
        Sprite _puzzled,_proud,_deadpan,_stern;
        GameObject _oldSelection;
        bool _nav;
        float _time;
        int _began, _cue;
        public bool Playing => _cover && _cover.activeSelf;

        void Start()
        {
            var overlay = new GameObject("Opening",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            // TourTitleLauncher lives on the Start button. An independent root canvas is
            // essential: nesting it there would inherit that button's rect and hover scale.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(overlay,gameObject.scene);
            _controls = overlay.GetComponent<Canvas>();
            _controls.renderMode = RenderMode.ScreenSpaceOverlay;
            _controls.sortingOrder = 1;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = .5f;
            _replay = Chip(overlay.transform,"INTRO",true,Play);
            if (PlayerPrefs.GetInt(Seen,0)==0) Play();
        }

        static GameObject Chip(Transform canvas,string label,bool left,UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(label,typeof(RectTransform),typeof(Image),typeof(Button));
            var r = (RectTransform)go.transform;
            r.SetParent(canvas,false);
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(left?0:1,left?0:1);
            r.anchoredPosition=new Vector2(left?28:-28,left?26:-26);
            r.sizeDelta=new Vector2(154,54);
            var btn=go.GetComponent<Button>();
            btn.targetGraphic=go.GetComponent<Image>();
            btn.targetGraphic.color=new Color32(31,22,56,235);
            var colors=btn.colors;
            colors.highlightedColor=new Color(1.8f,1.6f,1.45f,1);
            btn.colors=colors;
            btn.onClick.AddListener(action);
            var stripe=Picture(r,"#stripe",-74,0,5,54);
            stripe.color=new Color32(255,79,129,255);
            var text=new GameObject("Caption",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(r,false);
            text.rectTransform.sizeDelta=r.sizeDelta;
            text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize=24;
            text.fontStyle=FontStyle.Bold;
            text.alignment=TextAnchor.MiddleCenter;
            text.text=left?">  "+label:label+"  >>";
            text.color=new Color32(255,229,171,255);
            text.raycastTarget=false;
            return go;
        }

        void Play()
        {
            if(Playing || SceneLoader.IsLoading) return;
            if(!_cover) Prepare();
            if(!_logo.sprite || !_poster.sprite || !_djFrames[0]) { _replay.SetActive(false); return; }
            _replay.SetActive(false);
            _controls.sortingOrder=200;
            _cover.SetActive(true);
            _time=0; _cue=0; _began=Time.frameCount;
            if(EventSystem.current) {
                _oldSelection=EventSystem.current.currentSelectedGameObject;
                _nav=EventSystem.current.sendNavigationEvents;
                EventSystem.current.SetSelectedGameObject(null);
                EventSystem.current.sendNavigationEvents=false;
            }
            Render(0);
        }

        void Close()
        {
            if(!Playing) return;
            EndCheer();
            _cover.SetActive(false);
            _controls.sortingOrder=1;
            _replay.SetActive(true);
            RestoreNavigation();
            if(PlayerPrefs.GetInt(Seen,0)==0){
                PlayerPrefs.SetInt(Seen,1);
                PlayerPrefs.Save();
            }
        }

        void RestoreNavigation()
        {
            if(!EventSystem.current) return;
            EventSystem.current.sendNavigationEvents=_nav;
            if(_oldSelection && _oldSelection.activeInHierarchy) EventSystem.current.SetSelectedGameObject(_oldSelection);
        }

        void OnDisable()
        {
            EndCheer();
            if(Playing) RestoreNavigation();
            if(_controls) _controls.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            if(_controls) _controls.gameObject.SetActive(true);
        }

        void OnDestroy()
        {
            if(_controls) Destroy(_controls.gameObject);
        }

        Image Art(string key,int w,int h) => Picture(_film,key,0,0,w,h);

        void Prepare()
        {
            var cover = Picture(_controls.transform,"#opening",0,0,1,1);
            _cover=cover.gameObject;
            cover.color = new Color32(10,8,22,255);
            cover.raycastTarget = true;
            cover.rectTransform.anchorMin=Vector2.zero;
            cover.rectTransform.anchorMax=Vector2.one;
            cover.rectTransform.sizeDelta=Vector2.zero;
            _black=_cover.AddComponent<CanvasGroup>();
            _film=new GameObject("480x270",typeof(RectTransform),typeof(RectMask2D)).GetComponent<RectTransform>();
            _film.SetParent(cover.transform,false);
            _film.sizeDelta=new Vector2(W,H);
            _alley=Art("Alley",W,H);
            _supports=Art("Support",W,H);
            _board=new TourBillboard(_film);
            _stage=Art("Arena",W,H);

            for(int i=0;i<6;i++)_djFrames[i]=Plate("Dj"+i);
            for(int i=0;i<12;i++)_strides[i]=Plate("Walker"+(i/4)+(i%4));
            for(int i=0;i<4;i++){
                _lights[i]=Art("Beam",142,254);
                if(i%2!=0)_lights[i].rectTransform.localScale=new Vector3(-1,1,1);
                _lights[i].color=i%2==0?new Color32(46,222,255,50):new Color32(255,54,155,55);
            }
            _dj=Art("Dj0",274,140);_dj.preserveAspect=true;
            _fan=Art("Crowd",W,H);
            _wall=Art("Wall",W,H);
            _poster=Art("Poster",128,192);
            _tab=Art("Stub",12,29);
            _curl=Art("Curl",17,21);
            _tape=Art("Tape",22,11);
            _tape.rectTransform.localScale=new Vector3(-1,1,1);
            _raccoon=Art("Question",160,240);
            _hedgehog=Art("Dry",160,240);
            _puzzled=_raccoon.sprite; _proud=Plate("Proud");
            _deadpan=_hedgehog.sprite; _stern=Plate("Focus");
            for(int i=0;i<3;i++)_walk[i]=Art("Walker00",64,96);
            _shade=Art("#iris",W,H);
            _logo=Art("Crown",300,152);_logo.preserveAspect=true;
            for(int i=0;i<_glints.Length;i++) _glints[i]=Art("Spark",17,17);
            _wash=Art("#flash",W,H);
            _irisTop=Art("#top",W,140); _irisBottom=Art("#bottom",W,140);
            _irisTop.color=_irisBottom.color=cover.color;
            Chip(cover.transform,"SKIP",false,Close);
            _cover.SetActive(false);
        }

        static float Ramp(float t,float at,float length) => Mathf.SmoothStep(0,1,(t-at)/length);
        static float Pulse(float t,float at,float length) => 1-Ramp(Mathf.Abs(t-at),0,length);
        static void Pose(RectTransform r,float x,float y,float scale=1)
        {
            r.anchoredPosition = new Vector2(Mathf.Round(x),Mathf.Round(y));
            r.localScale = new Vector3(scale,scale,1);
        }
        static void Put(Image i,bool visible,float x=0,float y=0,float scale=1)
        {
            i.enabled=visible;
            if(visible) Pose(i.rectTransform,x,y,scale);
        }

        // The title has no live audience. Cut the long stadium ambience on the
        // billboard reveal (or on skip) without touching menu music or UI sounds.
        void EndCheer()
        {
            if (_cue != 1) return;
            if (AudioManager.HasInstance) AudioManager.Instance.StopSfx(AudioBus.Crowd);
            _cue++;
        }

        void Update()
        {
            if(!Playing) return;
            var k = Keyboard.current;
            if(Time.frameCount>_began && (k!=null && (k.escapeKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame ||
               k.enterKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame) ||
               Mouse.current?.leftButton.wasReleasedThisFrame==true ||
               Touchscreen.current?.primaryTouch.press.wasReleasedThisFrame==true)){
                Close();return;
            }
            _time+=Mathf.Min(.1f, Time.unscaledDeltaTime);
            if(_time>=End){Close();return;}
            Render(_time);
            if(_cue==0 && _time>.6f){Sound.Play("crowd_high",.55f); _cue++;}
            if(_time>4.69f) EndCheer();
            if(_cue==2 && _time>7.35f){Sound.Play("ui_click_wooden",.48f); _cue++;}
            if(_cue==3 && _time>10.1f){Sound.Play("ui_click_wooden",.62f); _cue++;}
            if(_cue==4 && _time>15.15f){Sound.Play("card_reroll_hand",.42f); _cue++;}
        }

        // The opening never advances gameplay, loads another scene or constructs a run.
        void Render(float t)
        {
            var area=((RectTransform)_cover.transform).rect.size;
            float scale=Mathf.Min(area.x/W,area.y/H);
            float unit=scale*_controls.scaleFactor;
            float snap= Mathf.Round(unit);
            if (snap>=1 && Mathf.Abs(unit-snap)<.025f) scale=snap/_controls.scaleFactor;
            _film.localScale=new Vector3(scale,scale,1);

            bool stadium=t<4.7f,street=t>=3.6f&&t<6.9f,room=t>=6.9f&&t<16.9f;
            float pull=Ramp(t,3.6f,1.1f);
            float z=1.06f-.06f*Ramp(t,.6f,2.9f);
            float aperture=Ramp(t,.04f,.64f)*(1f-.24f*Ramp(t,5.8f,1.1f));
            aperture+=.24f*Ramp(t,16.5f,.6f);
            Put(_irisTop,true,0,70+135*aperture);
            Put(_irisBottom,true,0,-70-135*aperture);
            Put(_alley,street);
            Put(_supports,street);
            _board.Root.gameObject.SetActive(street);
            if(street){Pose(_board.Root,0,29,1+.015f*Ramp(t,4.7f,2));_board.Tick(t);}

            Put(_stage,stadium,0,31*pull,z*(1-.3f*pull));
            if(stadium) _stage.rectTransform.sizeDelta = new Vector2(480,270-110*pull);
            Put(_dj,stadium,-83*pull,38-7*pull,z*(1-.37f*pull));
            _dj.sprite=_djFrames[(int)(t*8)%6];
            Put(_fan,t<3.86f,0,-32+Mathf.Round(5*Mathf.Abs(Mathf.Sin(t*6))),1.4f);
            for(int i=0;i<4;i++) {
                _lights[i].enabled=t<3.86f;
                if(_lights[i].enabled)
                    _lights[i].rectTransform.anchoredPosition=new Vector2(Mathf.Round((i-1.5f)*121+46*Mathf.Cos(t*2+i)),20);
            }

            // A street handbill, read as discrete reaction shots. Never articulate the stills.
            bool close=t>=11.95f;
            Put(_wall,room,0,close?6:0,close?1.69f:1);
            float stick=Ramp(t,7, .38f);
            float sheetScale=close?1:.5f;
            float y=close?0:-18+25*stick;
            Put(_poster,room,0,y,sheetScale+.026f*Pulse(t,7.35f,.13f));
            float peel=Ramp(t,8.05f,.24f)*(1-Ramp(t,10.01f,.11f));
            Put(_curl,room&&peel>0,28,y+42,.6f*peel);
            bool taped=room&&t>=10.1f;
            _tape.enabled=taped;
            if(taped) {
                Pose(_tape.rectTransform,59*sheetScale,y+91*sheetScale);
                float s=sheetScale+.22f*Pulse(t,10.12f,.13f);
                _tape.rectTransform.localScale=new Vector3(-s,s,1);
            }
            // Mask the empty perforation until a passer-by takes the slip.
            float rip=Ramp(t,15.08f,.28f);
            Put(_tab,room && t<15.4f,10*sheetScale+16*rip,y-79*sheetScale-58*rip,sheetScale);
            _raccoon.sprite=t>=10.65f?_proud:_puzzled;
            _hedgehog.sprite=t>=9.25f&&t<10.6f?_stern:_deadpan;
            Put(_raccoon,room&&!close,-126-200*(1-Ramp(t,6.95f,.4f)), -30+5*Pulse(t,10.76f,.2f));
            Put(_hedgehog,room&&!close,129+218*(1-Ramp(t,8.62f,.43f)), -30+3*Pulse(t,10.14f,.18f));

            for(int i=0;i<3;i++){
                bool pass=street || (close&&room);
                float q=street?(t-4.32f-i*.47f)/1.75f:(t-11.48f-i*.88f)/1.55f;
                if(!street&&i==2) q=t<14.52f?(t-13.34f)*.48f:.5664f+Mathf.Max(0,t-15.16f)*.45f;
                var w=_walk[i];
                w.enabled=pass&&q>=0&&q<=1;
                if(!w.enabled)continue;
                int flip=i==1?-1:1;
                w.sprite=_strides[4*i+(int)(q*18)%4];
                float size=street?1f+.12f*i:2.55f;
                Pose(w.rectTransform,flip*(q-.5f)*(street?600:712),street?-86:-103+4*i);
                w.rectTransform.localScale=new Vector3(flip*size,size,1);
            }

            float logo=Ramp(t,16.88f,.33f);
            _shade.color=new Color(.043f,.025f,.094f,Ramp(t,16.23f,.65f));
            Put(_logo,t>=16.88f,0,0,logo*(1+.13f*Pulse(t,17.23f,.25f)));
            for(int i=0;i<_glints.Length;i++){
                float size=stadium?Pulse(t,1.1f+i*.29f,.14f):Pulse(t,17.1f+i*.13f,.19f);
                Put(_glints[i],size>0,(i*109%315)-153,stadium?-52-i*11%62:i*43%139-68,size);
            }
            float hit=.35f*Pulse(t,3.85f,.1f)+.44f*Pulse(t,4.69f,.07f)+.19f*Pulse(t,17.17f,.17f);
            _wash.color=new Color(1,.925f,.855f,hit);
            _black.alpha=1-Ramp(t,18.9f,1.1f);
        }
    }
}
