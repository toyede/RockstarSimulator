using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ContextStage
{
    // Positions use top-left coordinates on map_background_v2, before the TourHub camera zoom.
    // Kept below the route and all of its hit areas. No prefab/scene changes required.
    internal sealed class TourNight : MonoBehaviour
    {
        const string Folder = "Show/Night/";
        const float X = 1920f / 3300f, Y = 1080f / 1856f;
        static readonly int Clock = Shader.PropertyToID("_TourTime");
        Material _light;
        RectTransform _decor;
        Image _map;
        int _previousTick = -1;
        readonly List<Motion> _moving = new List<Motion>(50);
        readonly Sprite[] _flagFrames = new Sprite[6];
        Image _banner;

        enum Act { Drift, Jump, Walk, Float, Spark, Leaf }
        struct Motion
        {
            public RectTransform item;
            public Vector2 home;
            public Act action;
            public float phase, speed, radius;
        }

        public void Build(Image map, TMP_FontAsset font)
        {
            _map = map;
            Shader shader = Resources.Load<Shader>("Lighting/TourNight");
            Texture2D relief = Resources.Load<Texture2D>(Folder+"TourRelief");
            if (shader && shader.isSupported && relief)
            {
                _light = new Material(shader) { name = "Tour • island lights" };
                _light.SetTexture("_Relief", relief);
                _map.material = _light;
            }
            _decor = new GameObject("Night life",typeof(RectTransform)).GetComponent<RectTransform>();
            _decor.SetParent(map.transform, false);
            _decor.anchorMin = Vector2.zero; _decor.anchorMax = Vector2.one;
            _decor.offsetMin = _decor.offsetMax = Vector2.zero;
            var art = PerformanceFieldGuideArt.Load();
            Landmark("Lamp", 431, 800, 73);
            foreach(int i in new[]{0,1})
                Landmark("Lamp", 545 + i*47, 855+i*9, 48);
            if (art && art.OutfitCount >= 3)
            {
                Move(Icon("Commuter",art.GetOutfit(0).firstAnimal,455,848,50),Act.Walk,0,.54f,14);
                Move(Icon("Commuter",art.GetOutfit(0).secondAnimal,587,808,44),Act.Walk,.5f,.74f,16);
                Move(Icon("Encore",art.RequestingFan,675,443,120),Act.Jump,.1f,3f,10);
                Move(Icon("Encore",art.RequestingFan,987,459,110),Act.Jump,.37f,3.2f,7);
                Move(Icon("Encore",art.GetOutfit(2).excited,824,476,67),Act.Jump,.66f,3f,9);
            }
            Landmark("Truck",1080,1073,67);
            Landmark("Tent",1408,997,98);
            Landmark("Tent",1340,1031,71);
            for(int k=0;k<_flagFrames.Length;k++)
                _flagFrames[k]=Resources.Load<Sprite>($"UI/MissionArt/mission_wave_{k:00}");
            var flag=Icon("Crown pennant",_flagFrames[0],1127,1012,47);
            _banner=flag ? flag.GetComponent<Image>() : null;
            if (art && art.OutfitCount >= 3)
            {
                for(int i=0;i<12;i++)
                {
                    var pose = art.GetOutfit((i*7+i/4)%3);
                    Sprite frame = (i%5==0) ? pose.firstAnimal : (i%3==1 ? pose.secondAnimal : pose.excited);
                    Move(Icon("Festival fan",frame,1142 + (i%6)*37 + (i/6)*22,1083+(i/6)*39+(i*13)%19,
                        41+(i%4)*3),Act.Jump,i*.23f,3.8f+(i%3)*.27f,5+i%6);
                }
            }
            Studio(font);
            var balloon = Landmark("Blimp",2624,743,217);
            if (balloon)
            {
                Tag(balloon, font, "LUX//FAUNA", .54f, .50f, .48f, .24f, new Color32(159,242,255,255));
                Move(balloon,Act.Float,0,.33f,166);
            }
            for(int i=0;i<32;i++)
            {
                int city=i%4;
                int x=city==0?490:city==1?847:city==2?1250:2690;
                int y=city==0?761:city==1?412:city==2?977:1340;
                var fleck = Icon("Air", RoadKit.Art("H02"),x+(i*117%327)-164,y+((i*41)%97),city==0?12:10+i%7);
                if (!fleck) continue;
                fleck.GetComponent<Image>().color = city==0 ? new Color32(228,138,63,215)
                    : (i%3==0 ? new Color32(96,234,255,230) : new Color32(255,211,103,220));
                Move(fleck,city==0?Act.Leaf:Act.Spark,i*.27f,.48f+(i%5)*.085f,city==0?65:115);
            }
        }

        void Studio(TMP_FontAsset font)
        {
            if (!StageVisualCatalog.TryResolve("stage_04", out var show) || !show.stagePoster) return;
            // Keep both the broadcast and its crew clear of the bus parked below the arena.
            var frame = Icon("Live monitor", RoadKit.Art("T07"), 1703, 335, 196);
            if (!frame) return;
            var panel = frame.GetComponent<Image>();
            panel.type=Image.Type.Sliced;
            panel.preserveAspect=false;
            frame.sizeDelta=new Vector2(83,111);
            var tv = new GameObject("Rabbit host",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            tv.raycastTarget=false;
            tv.rectTransform.SetParent(frame,false);
            tv.rectTransform.sizeDelta=new Vector2(62,77);
            tv.rectTransform.anchoredPosition=new Vector2(0,8);
            // The exact on-air host, desk, microphone and coffee from the printed Stage 4 cover.
            var sp=show.stagePoster;
            var rect=sp.rect;
            tv.texture=sp.texture;
            tv.uvRect=new Rect((rect.x+rect.width*.705f)/tv.texture.width,
                (rect.y+rect.height*.526f)/tv.texture.height,rect.width*.295f/tv.texture.width,rect.height*.29f/tv.texture.height);
            Tag(frame,font,"ON AIR",.5f,.13f,.78f,.16f,new Color32(255,104,128,255));
            Move(Landmark("Crew", 1805,397,84),Act.Drift,0,.75f,5);
        }

        static void Tag(RectTransform rt, TMP_FontAsset font, string text, float x,float y,float w,float h, Color color)
        {
            var label = new GameObject("Sign",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.raycastTarget=false;
            label.rectTransform.SetParent(rt,false);
            label.rectTransform.anchorMin=label.rectTransform.anchorMax=new Vector2(x,y);
            label.rectTransform.sizeDelta=Vector2.Scale(rt.sizeDelta,new Vector2(w,h));
            if (font) label.font=font;
            label.alignment=TextAlignmentOptions.Center;
            label.enableAutoSizing=true; label.fontSizeMin=5; label.fontSizeMax=19;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.color=color; label.text=text;
        }

        RectTransform Landmark(string asset,float x,float y,float height)
            => Icon(asset,Resources.Load<Sprite>(Folder+asset),x,y,height);

        RectTransform Icon(string name, Sprite sprite, float x, float y, float height)
        {
            if (!sprite) return null;
            var img=new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            img.raycastTarget=false; img.sprite=sprite; img.preserveAspect=true;
            var rt=img.rectTransform;
            rt.SetParent(_decor,false);
            rt.anchorMin=rt.anchorMax=new Vector2(x/3300f,1f-y/1856f);
            rt.anchoredPosition=Vector2.zero;
            rt.sizeDelta=new Vector2(Mathf.Round(height*X*sprite.rect.width/sprite.rect.height),Mathf.Round(height*Y));
            return rt;
        }

        void Move(RectTransform item, Act action,float phase,float speed,float radius)
        {
            if (item) _moving.Add(new Motion{item=item,home=item.anchoredPosition,action=action,phase=phase,speed=speed,radius=radius});
        }

        void Update()
        {
            int frame=Mathf.FloorToInt(Time.unscaledTime*14);
            if (frame==_previousTick) return;
            _previousTick=frame;
            if (_banner) _banner.sprite=_flagFrames[frame/2 % _flagFrames.Length];
            float t=frame/14f;
            if (_light) _light.SetFloat(Clock,t);
            foreach (var mover in _moving)
            {
                var tr=mover.item;
                float a=t*mover.speed+mover.phase*6.28318f;
                float r=mover.radius;
                float x=0,y=0;
                switch(mover.action)
                {
                    case Act.Float:
                        x=r*Mathf.Sin(a); y=16*Mathf.Cos(a*2); break;
                    case Act.Walk:
                        x=r*Mathf.Sin(a); y=3*Mathf.Abs(Mathf.Sin(a*9));
                        tr.localScale = new Vector3(Mathf.Cos(a)<0?-1:1,1,1); break;
                    case Act.Jump:
                        y=r*Mathf.Max(0,Mathf.Sin(a)); break;
                    case Act.Drift:
                        x=r*Mathf.Sin(a); y=2*Mathf.Sin(5*a); break;
                    case Act.Leaf:
                    case Act.Spark:
                        float f=Mathf.Repeat(a,1);
                        x=(mover.action==Act.Leaf ? 90*(f-.5f) : 0)+13*Mathf.Sin(f*6.28f+mover.phase);
                        y=(mover.action==Act.Leaf ? .5f-f : -f)*r;
                        tr.localScale=Vector3.one*Mathf.Sin(f*Mathf.PI);
                        break;
                }
                tr.anchoredPosition=mover.home+new Vector2(Mathf.Round(x*X),Mathf.Round(y*Y));
            }
        }

        void OnDestroy()
        {
            if (_map && _map.material==_light) _map.material=null;
            if (_light) Destroy(_light);
        }
    }
}
