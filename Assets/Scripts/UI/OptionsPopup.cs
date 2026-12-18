using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 타이틀의 "옵션" 버튼으로 여는 설정 패널. 킷 UIPopup 상속.
    ///
    /// 볼륨 조절은 AudioVolumeSlider 가 슬라이더별로 알아서 처리하므로
    /// 이 클래스는 닫기 버튼 콜백만 있으면 된다.
    ///
    /// 씬 배치 규칙 (킷 UIPopup 공통):
    /// - 팝업 루트 오브젝트는 반드시 "활성 상태"로 둘 것 (startHidden 이 알아서 숨김)
    /// </summary>
    public class OptionsPopup : UIPopup
    {
        Dropdown _modeMenu;
        RectTransform _modeArrow;
        bool _wasOpen;
        void LateUpdate()
        {
            if (!_modeMenu || !_modeArrow || !_modeMenu.gameObject.activeInHierarchy) return;
            bool expanded = _modeMenu.transform.Find("Dropdown List") != null;
            if (_wasOpen == expanded) return;
            _wasOpen = expanded;
            _modeArrow.localEulerAngles = new Vector3(0, 0, _wasOpen ? 90 : -90);
        }
        PausePopup _coveredPause;
        Text _language, _metrics, _metricsNote;

        protected override void Awake()
        {
            base.Awake();
            OnClosed += RestorePauseMenu;
        }

        protected override void OnOpen()
        {
            _coveredPause = UIManager.Instance.Get<PausePopup>();
            if (_coveredPause != null && _coveredPause.IsOpen) _coveredPause.SetMenuCovered(true);
            PausePopup.RaiseOverlay(this);
            if (_language == null) BuildExtras();
            GameLanguage.RefreshMenus();
            RefreshExtras();
        }

        void BuildExtras()
        {
            RectTransform parent = transform.Find("Content") as RectTransform;
            if (parent == null) return;
            Font font = parent.Find("Title")?.GetComponent<Text>()?.font;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _language = CreateOption(parent, "GameLanguage", -377f, font, () =>
            {
                GameLanguage.SetEnglish(!GameLanguage.English);
                RefreshExtras();
            });
            _metrics = CreateOption(parent, "PlaytestMetrics", -436f, font, () =>
            {
                PlaytestMetrics.SetEnabled(!PlaytestMetrics.Enabled);
                RefreshExtras();
            });
            _metricsNote = CreateLabel(parent, "PlaytestMetricsNotice", -490f, 50f, font, 15);
            Dress(parent);
        }

        Image _lever;

        void Dress(RectTransform p)
        {
            p.sizeDelta = new Vector2(640,680);
            RoadKit.Skin(p,"O01",4);
            void Position(string name,float x,float y,float w,float h) =>
                RoadKit.Place(p.Find(name),x,340-y,w,h);
            Position("Title",0,63,544,56);
            Position("MasterVolumeLabel",0,126,544,40);
            Position("MasterVolumeSlider",-56,177,432,60);
            Position("MasterVolumeValueLabel",224,177,86,38);
            Position("DisplayModeLabel",0,244,544,42);
            Position("CurrentModeLabel",-175,301,188,52);
            Position("DisplayModeDropdown",106,301,332,60);
            Position("GameLanguage",0,383,544,60);
            Position("PlaytestMetrics",0,458,544,60);
            Position("PlaytestMetricsNotice",0,527,520,58);
            var close=p.GetComponentInChildren<Button>(true);
            foreach(var b in p.GetComponentsInChildren<Button>(true))
                if(b.name!="GameLanguage" && b.name!="PlaytestMetrics")close=b;
            if(close && close.transform.parent==p)
                {var r=(RectTransform)close.transform; r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;r.anchoredPosition=new Vector2(0,-270);}
            RoadKit.Key(_language.transform.parent.GetComponent<Button>(),"O08");
            RoadKit.Key(_metrics.transform.parent.GetComponent<Button>(),"O08");
            _metrics.rectTransform.sizeDelta=new Vector2(-120,0);
            _metrics.rectTransform.anchoredPosition=new Vector2(-36,0);
            _lever=RoadKit.Add(_metrics.transform.parent,"O091",72,36,200,2);
            _metricsNote.color=new Color32(201,192,218,255);
            _metricsNote.fontSize=18;
            var slider=p.GetComponentInChildren<Slider>(true);
            RoadKit.Place(RoadKit.Skin(slider.transform.Find("Background"),"O02"),0,0,432,48);
            var fill=slider.fillRect;
            RoadKit.Place(fill.parent,0,0,400,12);
            RoadKit.Skin(fill,"O03");
            fill.sizeDelta=Vector2.zero;fill.anchoredPosition=Vector2.zero;
            RoadKit.Place(slider.handleRect.parent,0,0,400,48);
            slider.handleRect.sizeDelta=new Vector2(32,0);
            slider.handleRect.anchoredPosition=Vector2.zero;
            var cap=RoadKit.Skin(slider.handleRect,"O04");
            slider.targetGraphic=cap;slider.transition=Selectable.Transition.SpriteSwap;
            slider.spriteState=new SpriteState {highlightedSprite=RoadKit.Art("O04h"),pressedSprite=RoadKit.Art("O04p")};
            RoadKit.Add(p,"O05",96,48,224,163).transform.SetSiblingIndex(p.Find("MasterVolumeValueLabel").GetSiblingIndex());
            var d=p.GetComponentInChildren<Dropdown>(true);
            RoadKit.Key(d,"O06");
            var arrow=RoadKit.Skin(d.transform.Find("Arrow"),"next");
            RoadKit.Place(arrow,132,0,26,26);
            _modeMenu=d;
            _modeArrow=arrow.rectTransform;
            _wasOpen=false;
            arrow.rectTransform.localEulerAngles=new Vector3(0,0,-90);
            d.captionText.color=RoadKit.Cream;
            RoadKit.Place(d.captionText,-10,2,238,44);
            var t=d.template;
            RoadKit.Skin(t,"O07",3);
            t.sizeDelta=new Vector2(0,128);
            t.anchoredPosition=Vector2.zero;
            var row=d.itemText.transform.parent as RectTransform;
            var body=(RectTransform)row.parent;
            body.sizeDelta=new Vector2(0,72);
            body.pivot=new Vector2(.5f,1);
            row.anchorMin=new Vector2(0,1);row.anchorMax=Vector2.one;
            row.pivot=new Vector2(.5f,.5f);
            row.sizeDelta=new Vector2(-16,56);row.anchoredPosition=new Vector2(0,-36);
            var toggle=row.GetComponent<Toggle>();
            var check=RoadKit.Skin(toggle.graphic,"tick");
            RoadKit.Place(check,-126,0,28,28);
            check.color=RoadKit.Gold;
            d.itemText.color=RoadKit.Cream;
            d.itemText.alignment=TextAnchor.MiddleCenter;
            RoadKit.Place(d.itemText,0,0,212,50);
            var bg=RoadKit.Skin(toggle.targetGraphic,"O08",2);
            toggle.colors=new ColorBlock{normalColor=Color.white,highlightedColor=new Color(1.5f,1.5f,2),selectedColor=Color.white,pressedColor=Color.gray,disabledColor=Color.gray,colorMultiplier=1,fadeDuration=.08f};
            var bar=t.GetComponent<ScrollRect>().verticalScrollbar;
            if(bar)
            {
                // Add the extra hit width on the outside, never over the option labels.
                var track=RoadKit.Skin(bar,"X03");
                var thumb=RoadKit.Skin(bar.handleRect,"X04");
                if(track)track.raycastPadding=new Vector4(0,0,-24,0);
                if(thumb)thumb.raycastPadding=new Vector4(0,0,-24,0);
            }
        }

        void RefreshExtras()
        {
            if (_language == null) return;
            _language.text = GameLanguage.Pick("언어: 한국어  /  English (Preview)", "Language: English (Preview)  /  한국어");
            bool remote = PlaytestMetrics.RemoteConfigured;
            bool enabled = PlaytestMetrics.Enabled;
            if(_lever) _lever.sprite=RoadKit.Art(enabled?"O091":"O090");
            string state = enabled ? GameLanguage.Pick("켜짐", "ON") : GameLanguage.Pick("꺼짐", "OFF");
            _metrics.text = (remote ? GameLanguage.Pick("플레이테스트 지표 공유", "Share playtest metrics")
                : GameLanguage.Pick("플레이테스트 지표 기록", "Record playtest metrics")) + ": " + state;
            _metricsNote.text = PlaytestMetrics.RemoteConfigured
                ? GameLanguage.Pick("카드 선택·튜토리얼 통계만 전송합니다. 이름은 수집하지 않습니다.",
                    "Sends card and tutorial statistics only. No player names.")
                : GameLanguage.Pick("서버 전송 미설정 · 동의 시 테스트 기기에만 기록합니다.",
                    "Uploads not configured. Opted-in metrics stay on this device.");
        }

        static Text CreateOption(RectTransform parent, string name, float y, Font font, UnityEngine.Events.UnityAction onClick)
        {
            var row = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform rect = (RectTransform)row.transform;
            rect.SetParent(parent, false);
            Place(rect, y, 47f);
            var image = row.GetComponent<Image>();
            image.color = new Color32(50, 41, 59, 255);
            var button = row.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            UIInteractionSfx.Ensure(button);
            Text label = CreateLabel(rect, "Label", 0f, 0f, font, 22);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.sizeDelta = Vector2.zero;
            label.rectTransform.anchoredPosition = Vector2.zero;
            return label;
        }

        static Text CreateLabel(RectTransform parent, string name, float y, float height, Font font, int size)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.rectTransform.SetParent(parent, false);
            Place(label.rectTransform, y, height);
            label.alignment = TextAnchor.MiddleCenter;
            label.font = font;
            label.fontSize = size;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        static void Place(RectTransform rect, float y, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(420f, height);
        }

        void OnDisable() => RestorePauseMenu();

        void RestorePauseMenu()
        {
            if (_coveredPause != null) _coveredPause.SetMenuCovered(false);
            _coveredPause = null;
        }
        public void OnClickClose() => Close();
    }
}
