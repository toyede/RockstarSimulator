using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using static ContextStage.GameLanguage;

namespace ContextStage
{
    /// <summary>엔딩 대화 뒤의 투어 기록. 저장과 화면 이동은 TourPrototypeUI가 담당한다.</summary>
    [DisallowMultipleComponent]
    internal sealed class TourEndingSummaryView : MonoBehaviour
    {
        public enum RankingStatus { Ready, Uploading, Uploaded, LocalOnly }

        static readonly Color32 Ink = new(9,7,22,255), Panel = new(25,20,40,255),
            Plum = new(40,36,68,255), Shadow = new(71,57,93,255),
            Cream = new(255,240,210,255), Gold = new(255,207,85,255),
            Muted = new(186,180,213,255), Pink = new(255,55,119,255);

        RectTransform _frame, _ticket;
        CanvasGroup _record;
        GameObject _entry;
        Image _art;
        TMP_FontAsset _font;
        TextMeshProUGUI _ending, _tag, _caption, _score, _grades, _fans, _titles, _expandLabel, _rankingLabel;
        TicketShape _tagPaper;
        InputField _nameInput;
        Button _ranking, _returnButton, _expand, _status;
        TourRunState _run;

        public string PlayerName => _nameInput.text;

        public static TourEndingSummaryView Create(Transform parent, Action onRecord, Action onReturn)
        {
            Image backdrop = TourPrototypeUIFactory.CreateFullscreenImage(parent, Ink);
            backdrop.name = "TourEndingSummary";
            backdrop.gameObject.SetActive(false);
            var view = backdrop.gameObject.AddComponent<TourEndingSummaryView>();
            view.Build(onRecord, onReturn);
            return view;
        }

        public void Show(TourEndingVerdict verdict, string title, string summary, string audience, int totalScore,
            Sprite art, bool isEndingIllustration, bool resetName, RankingStatus rankingStatus, TourRunState run = null)
        {
            _run = run;
            _art.sprite = art;
            _art.enabled = art;
            _expand.gameObject.SetActive(art);
            _expandLabel.text = isEndingIllustration ? Pick("일러스트 보기","View artwork") : Pick("공연장 보기","View venue");
            _status.interactable = run != null;
            _ending.text = title;
            // The ticket already shows the score & fans. Keep the story caption from the catalog.
            int stats = summary?.IndexOf(Pick(" 총점 ", " Total score: ") + totalScore.ToString("N0"),
                StringComparison.Ordinal) ?? -1;
            _caption.text = stats > 0 ? summary.Substring(0,stats) : summary;
            if (art)
            {
                // Cover the visible print even when the last venue is a narrower sprite.
                float width = Mathf.Max(1152,1080f * art.rect.width / art.rect.height);
                _art.rectTransform.sizeDelta = new Vector2(width, Mathf.Max(1080, width * art.rect.height / art.rect.width));
                _art.rectTransform.anchoredPosition = new Vector2(Mathf.Min(0,574-width*.5f),0);
            }
            _score.text = totalScore.ToString("N0");
            _grades.text = !string.IsNullOrEmpty(verdict?.ranks) ? verdict.ranks.Replace(" ", "    ") : "-";
            _fans.text = verdict != null ? $"{audience}   {verdict.topPreferenceScore:N0}" : "-";
            _tag.text = "ENDING  /  " + (verdict?.kind switch
            {
                TourEndingKind.Chill => "CHILL", TourEndingKind.Singalong => "SINGALONG",
                TourEndingKind.Mosh => "MOSH", TourEndingKind.AllS => "ALL S", _ => "BAD"
            });
            _tagPaper.color = verdict?.kind switch
            {
                TourEndingKind.Chill => new Color32(0,119,143,255),
                TourEndingKind.Singalong => new Color32(103,56,198,255),
                TourEndingKind.AllS => Gold, TourEndingKind.Bad => new Color32(149,43,74,255), _ => Pink
            };
            _tag.color = verdict?.kind == TourEndingKind.AllS ? Ink : Color.white;
            var band = BandReputation.Read(run);
            _titles.text = band.shows > 0 ? BandStatusView.EarnedTitles(band.points) : "";
            if (resetName) { _nameInput.SetTextWithoutNotify(""); ShowEntry(false); }
            SetRankingStatus(rankingStatus);
            gameObject.SetActive(true);
            FitFrame();
        }

        public void Hide() => gameObject.SetActive(false);

        public void SetRankingStatus(RankingStatus status)
        {
            bool ready = status == RankingStatus.Ready;
            if (!ready && _entry.activeSelf) ShowEntry(false);
            _nameInput.interactable = _ranking.interactable = ready;
            _returnButton.interactable = status != RankingStatus.Uploading;
            _rankingLabel.text = status switch
            {
                RankingStatus.Uploading => Pick("온라인 랭킹 등록 중…","Submitting score..."),
                RankingStatus.Uploaded => Pick("온라인 랭킹 등록 완료","Score submitted"),
                RankingStatus.LocalOnly => Pick("로컬 저장 완료 · 온라인 등록 실패","Saved locally; upload failed"),
                _ => Pick("랭킹 등록","Submit score"),
            };
        }

        // All coordinates use the top-left of the same 1920 x 1080 artboard.
        void Build(Action onRecord, Action onReturn)
        {
            _font = DialogueCatalog.LoadDefault()?.Style?.Font;
            _frame = Rect(transform, "TourRecordFrame", 0,0,1920,1080);
            _frame.anchorMin = _frame.anchorMax = _frame.pivot = Vector2.one * .5f;
            _record = _frame.gameObject.AddComponent<CanvasGroup>();
            _art = Rect(_frame,"EndingIllustration",0,0,1920,1080).gameObject.AddComponent<Image>();
            _art.preserveAspect = true;
            _art.raycastTarget = false;
            _art.color = new Color32(228,220,230,255);

            // The mat cuts the print at an angle. Preserve the source aspect and move the subject
            // towards the visible side; ViewArt displays the uncropped sprite at full brightness.
            Strip(_frame,"SeamShadow",982,0,938,1080,Ink,96,true);
            Strip(_frame,"Seam",995,0,925,1080,Cream,96,true);
            _ticket = Strip(_frame,"ScoreTicket",1004,0,916,1080,Panel,96,true).rectTransform;
            TextAt(_ticket,"RecordTitle","TOUR RECORD",111,66,714,88,76,Cream).fontStyle = FontStyles.Bold | FontStyles.Italic;
            TextAt(_ticket,"TotalLabel",Pick("투어 총점","Total score"),120,174,696,48,36,Gold);
            Strip(_ticket,"DashL",266,198,98,3,Gold);
            Strip(_ticket,"DashR",574,198,98,3,Gold);
            _score = TextAt(_ticket,"TotalScore","",94,213,748,124,116,Color.white);
            Strip(_ticket,"Rule",148,355,640,3,Shadow);
            TextAt(_ticket,"RanksLabel",Pick("공연별 등급","Show ranks"),110,379,716,52,39,Muted);
            _grades = TextAt(_ticket,"Ranks","",130,433,676,81,72,Color.white);
            _titles = TextAt(_ticket,"RankTitles","",102,533,732,60,44,Gold);
            TextAt(_ticket,"FansLabel",Pick("최다 호응","Top fans"),174,599,222,47,32,Muted);
            _fans = TextAt(_ticket,"Audience","",394,599,386,47,34,Cream);
            _status = ActionStrip(_ticket,"FinalBandStatus",Pick("밴드 명성 다시보기","View band status"),
                114,688,708,104,true,()=>BandStatusView.Show(_run,true),out _);
            _ranking = ActionStrip(_ticket,"OpenRanking","",114,814,708,82,false,()=>ShowEntry(true),out _rankingLabel);
            _returnButton = ActionStrip(_ticket,"ReturnToTitle",Pick("타이틀로 돌아가기","Return to title"),
                114,918,708,82,false,onReturn,out _);

            _expand = ActionStrip(_frame,"ViewArtwork","",50,46,328,73,false,
                ()=>BandStatusView.ViewArt(_art.sprite),out _expandLabel);
            Strip(_frame,"TitleInk",12,811,782,145,Ink,27);
            _ending = TextAt(_frame,"EndingTitle","",36,832,729,106,95,Color.white);
            _tagPaper = Strip(_frame,"EndingTag",55,769,396,59,Pink,12);
            _tag = TextAt(_frame,"ArchiveTitle","",62,769,380,59,36,Color.white);
            _tag.fontStyle = FontStyles.Bold | FontStyles.Italic;
            Strip(_frame,"CaptionInk",0,961,917,72,new Color32(9,7,22,235),15);
            _caption = TextAt(_frame,"EndingSummary","",41,962,837,68,35,Cream);
            _caption.alignment = TextAlignmentOptions.MidlineLeft;
            BuildEntry(onRecord);
        }

        void BuildEntry(Action onRecord)
        {
            var shade = TourPrototypeUIFactory.CreateFullscreenImage(transform, new Color32(6,5,18,204));
            shade.name = "RankingOverlay";
            shade.raycastTarget = true;
            _entry = shade.gameObject;
            var panel = Strip(shade.transform,"RankingPanel",0,0,990,486,Gold,39).rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one * .5f;
            Strip(panel,"Paper",6,6,978,474,Panel,39);
            TextAt(panel,"Heading",Pick("랭킹에 남길 이름","Leaderboard name"),95,44,800,62,48,Cream);
            _nameInput = CreateNameInput(panel);
            ActionStrip(panel,"CancelRanking",Pick("취소","Cancel"),115,243,365,80,false,()=>ShowEntry(false),out _);
            ActionStrip(panel,"RecordRanking",Pick("등록하기","Submit"),500,243,365,80,true,onRecord,out _);
            TextAt(panel,"Thanks",Pick("라쿤롤을 플레이해 주셔서 감사합니다!","Thank you for playing Raccoon Roll!"),
                88,358,800,46,31,Gold);
            TextAt(panel,"FeedbackAddress",Pick("피드백","Feedback")+"  /  proveprove2023@gmail.com",88,403,800,40,27,Muted);
            ShowEntry(false);
        }

        void ShowEntry(bool visible)
        {
            _record.interactable = _record.blocksRaycasts = !visible;
            if (visible == _entry.activeSelf) return;
            _entry.SetActive(visible);
            if (visible) _nameInput.ActivateInputField();
            else if (EventSystem.current && _ranking.isActiveAndEnabled)
                EventSystem.current.SetSelectedGameObject(_ranking.gameObject);
        }

        void Update()
        {
            if (_entry.activeSelf && PerformanceFieldGuide.EscapePressed) ShowEntry(false);
        }

        InputField CreateNameInput(RectTransform parent)
        {
            var field = Rect(parent,"RankingName",124,130,742,82);
            var bg = field.gameObject.AddComponent<Image>();
            RoadKit.Skin(bg,"O12");
            var viewport = Rect(field,"NameViewport",22,5,698,72);
            viewport.gameObject.AddComponent<RectMask2D>();
            // Preserve the current InputField's Korean IME and character limit.
            Text EntryText(string id, string value, Color color)
            {
                var label = TourPrototypeUIFactory.CreateText(viewport,id,36,TextAnchor.MiddleLeft,color);
                if (_font && _font.sourceFontFile) label.font = _font.sourceFontFile;
                label.supportRichText = false;
                label.raycastTarget = false;
                label.text = value;
                TourPrototypeUIFactory.SetRect(label.rectTransform,Vector2.zero,new Vector2(698,72));
                return label;
            }
            var input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = bg;
            input.textComponent = EntryText("Value","",Cream);
            input.placeholder = EntryText("Placeholder",Pick("닉네임 입력","Enter nickname"),Muted);
            input.characterLimit = 12;
            input.lineType = InputField.LineType.SingleLine;
            return input;
        }

        TextMeshProUGUI TextAt(Transform parent,string id,string text,int x,int y,int w,int h,int size,
            Color color,bool wrap=false)
        {
            var t = Rect(parent,id,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font) t.font = _font;
            t.fontSizeMax = t.fontSize = size;
            t.fontSizeMin = Mathf.Max(21,size*.52f);
            t.enableAutoSizing = true;
            t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.richText = false;
            t.color = color;
            t.text = text;
            return t;
        }

        static RectTransform Rect(Transform parent,string id,int x,int y,int w,int h)
        {
            var r = new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent,false);
            r.anchorMin = r.anchorMax = r.pivot = Vector2.up;
            r.anchoredPosition = new Vector2(x,-y);
            r.sizeDelta = new Vector2(w,h);
            return r;
        }

        static TicketShape Strip(Transform parent,string id,int x,int y,int w,int h,Color color,int slant=0,bool seam=false)
        {
            var strip = Rect(parent,id,x,y,w,h).gameObject.AddComponent<TicketShape>();
            strip.color = color;
            strip.Slant = slant;
            strip.Seam = seam;
            strip.raycastTarget = false;
            return strip;
        }

        Button ActionStrip(Transform parent,string name,string value,int x,int y,int w,int h,
            bool primary,Action action,out TextMeshProUGUI label)
        {
            Strip(parent,name+"Edge",x,y+7,w,h,primary?new Color32(148,52,78,255):Shadow,18);
            var top = Strip(parent,name,x,y,w,h,Color.white,18);
            top.raycastTarget = true;
            var b = top.gameObject.AddComponent<Button>();
            b.targetGraphic = top;
            var color = b.colors;
            color.normalColor = primary ? Cream : Plum;
            color.highlightedColor = primary ? Gold : new Color32(78,64,125,255);
            color.selectedColor = color.highlightedColor;
            color.pressedColor = primary ? new Color32(235,172,71,255) : Shadow;
            color.disabledColor = primary ? Muted : Ink;
            color.fadeDuration = .09f;
            b.colors = color;
            b.onClick.AddListener(()=>action());
            UIInteractionSfx.Ensure(b);
            label = TextAt(top.transform,"Label",value,24,0,w-82,h,h>90 ? 52 : 40,primary ? Ink : Color.white);
            Strip(top.transform,"Arrow",w-59,h/2-15,18,30,primary ? Ink : Gold).Arrow = true;
            b.gameObject.AddComponent<TitleMenuButtonMotion>();
            b.gameObject.AddComponent<RoadFocus>();
            return b;
        }

        void OnRectTransformDimensionsChange() => FitFrame();

        void FitFrame()
        {
            if (!_frame || !_entry) return;
            var area = ((RectTransform)transform).rect.size;
            float fit = Mathf.Min(area.x/1920, area.y/1080);
            if (fit <= 0) return;
            _frame.localScale = _entry.transform.GetChild(0).localScale = Vector3.one * fit;
        }
    }

    // Three screen pixels per stair in the 1920x1080 reference, matching the 640x360 rig.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class TicketShape : MaskableGraphic
    {
        public int Slant;
        public bool Seam, Arrow;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            int rows = Slant == 0 && !Arrow ? 1 : Mathf.CeilToInt(r.height/3);
            for (int i=0; i<rows; i++)
            {
                float y = r.yMax - r.height*i/rows;
                float bottom = r.yMax - r.height*(i+1)/rows;
                float offset = 3*Mathf.Round((1-i/(float)rows)*Slant/3);
                float left = r.xMin + offset + (Seam && i%7==0 ? 6 : 0);
                float right = Seam ? r.xMax : r.xMax-Slant+offset;
                if (Arrow) right = r.xMin + 3*(1+Mathf.Min(i,rows-i-1));
                int n = mesh.currentVertCount;
                mesh.AddVert(new Vector3(left,bottom),color,Vector2.zero);
                mesh.AddVert(new Vector3(left,y),color,Vector2.zero);
                mesh.AddVert(new Vector3(right,y),color,Vector2.zero);
                mesh.AddVert(new Vector3(right,bottom),color,Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);
                mesh.AddTriangle(n,n+2,n+3);
            }
        }
    }
}
