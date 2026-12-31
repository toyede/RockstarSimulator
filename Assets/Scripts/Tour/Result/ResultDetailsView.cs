using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ContextStage.GameLanguage;

namespace ContextStage
{
    // Reused on the tour results canvas. Nothing in this view writes to the run or the score.
    internal sealed class ResultDetailsView
    {
        static readonly Color Ink = new Color32(24, 20, 38, 255);
        static readonly Color Gold = new Color32(255, 210, 118, 255);
        static readonly Color Ice = new Color32(115, 236, 208, 255);
        static readonly Color Paper = new Color32(248, 242, 224, 255);
        readonly TMP_FontAsset _font;
        readonly Button _tab;
        readonly GameObject _modal;
        readonly TMP_Text _style, _title, _close;
        readonly TMP_Text[] _labels = new TMP_Text[9], _values = new TMP_Text[9];
        readonly Action<bool> _reading;
        bool _bound;

        public bool IsOpen => _modal.activeSelf;

        public ResultDetailsView(Transform host, TMP_FontAsset font, Action<bool> reading)
        {
            _font = font;
            _reading = reading;
            _tab = ButtonAt("ShowDetails", host, 0, 0, () => Toggle(true));
            var tab = (RectTransform)_tab.transform;
            tab.anchorMin = tab.anchorMax = tab.pivot = Vector2.one;
            tab.anchoredPosition = new Vector2(-28, -26);

            Image mask = Box("ShowRecord", host, 0, 0, 0, 0, new Color32(10, 8, 18, 224));
            _modal = mask.gameObject;
            mask.raycastTarget = true;
            mask.rectTransform.anchorMin = Vector2.zero;
            mask.rectTransform.anchorMax = Vector2.one;
            var rim = Box("Edge", mask.transform, 0, 0, 820, 692, Gold).transform;
            var panel = Box("Setlist", rim, 0, 0, 810, 682, Ink).transform;
            RoadKit.Skin(rim,"R05",4); panel.GetComponent<Image>().color=Color.clear;
            _title = Label(panel, "Heading", -190, 282, 342, 38, Gold);
            _style = Label(panel, "Style", 172, 282, 378, 29, Ice, true);
            Box("Rule", panel, 0, 237, 728, 4, Gold);
            for (int i = 0; i < _labels.Length; ++i)
            {
                int y = 207 - i * 53;
                if (i % 2 == 0) Box("Stripe", panel, 0, y, 724, 50, new Color32(39, 33, 54, 255));
                _labels[i] = Label(panel, "Key", -196, y, 298, 25, Paper);
                _values[i] = Label(panel, "Value", 148, y, 394, 26, i < 2 ? Gold : Ice, true);
            }
            _close = ButtonAt("CloseDetails", panel, 0, -290, () => Toggle(false)).GetComponentInChildren<TMP_Text>();
            Reset();
        }

        public void Reset()
        {
            _bound = false;
            _tab.gameObject.SetActive(false);
            _modal.SetActive(false);
        }

        public void Reveal() => _tab.gameObject.SetActive(_bound);

        public void Toggle(bool open)
        {
            if (!_bound) return;
            _reading(open);
            _tab.gameObject.SetActive(!open);
            _modal.SetActive(open);
            if (open) _modal.transform.SetAsLastSibling();
        }

        public void Bind(PerformanceReport r)
        {
            _bound = true;
            _tab.GetComponentInChildren<TMP_Text>(true).text = Pick("상세 기록", "Show stats");
            _title.text = Pick("공연 기록", "SETLIST");
            _close.text = Pick("닫기", "Close");
            _style.text = r.totalPlays == 0 ? Pick("연주 기록 없음", "No cards played")
                : r.specialSuccess > 0 && r.specialSuccess == r.specialEnded ? Pick("요청 전부 명중", "Every request hit")
                : r.MissionsWon > 0 && r.MissionsWon == r.MissionsTotal ? Pick("미션 올 클리어", "Every mission cleared")
                : r.combinedPlays > 0 ? Pick("증강 연계형", "Stacked boosts")
                : r.feverCount > 0 ? Pick("피버 연주형", "Fever player")
                : r.maxCombo > 1 ? Pick("콤보 연주형", "Combo player") : Pick("자유 연주", "Freestyle");

            string audience = "-";
            if (r.TryGetTopPreference(out var pref, out int points) && points > 0)
                audience = (pref == CrowdPreference.Chill ? Pick("칠", "Chill") :
                    pref == CrowdPreference.Singalong ? Pick("싱어롱", "Singalong") : Pick("모쉬", "Mosh")) + "  " + Signed(points);
            Row(0, Pick("피버 중 카드 점수", "Fever cards"), $"{r.feverCardScore:N0}");
            Row(1, Pick("증강 점수 합계", "Net boost points"), Signed(r.AugmentNet));
            Row(2, Pick("강화 / 배율 / 정산", "Upgrade / Rate / End"),
                $"{Signed(r.cardUpgradeDelta)}  /  {Signed(r.multiplierDelta)}  /  {Signed(r.perfectClearDelta)}");
            Row(3, Pick("강화 + 배율 동시 적용", "Upgrade + rate"), $"{r.combinedPlays} / {r.totalPlays}" + Pick("장", " cards"));
            Row(4, Pick("미션 성공", "Missions"), r.MissionsTotal > 0 ? $"{r.MissionsWon} / {r.MissionsTotal}" : "-");
            Row(5, Pick("특별 요청 성공률", "Requests hit"), r.HasSpecialAudience
                ? $"{Mathf.RoundToInt(100f * r.specialSuccess / r.specialEnded)}%   ({r.specialSuccess}/{r.specialEnded})" : "-");
            Row(6, Pick("최다 사용 카드", "Most played"), string.IsNullOrEmpty(r.topCardName) ? "-" : $"{CardLingo.SavedName(r.topCardName)}  ×{r.topCardUses}");
            Row(7, Pick("최다 호응 성향", "Top crowd"), audience);
            Row(8, Pick("최고 콤보 / 피버", "Best combo / Fever"), $"{r.maxCombo}  /  {r.feverCount}");
        }

        static string Signed(int n) => n.ToString("+#,0;-#,0;0");

        void Row(int i, string key, string value)
        {
            _labels[i].text = key;
            _values[i].text = value;
        }

        static Image Box(string name, Transform host, int x, int y, int w, int h, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(host, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        TMP_Text Label(Transform host, string name, int x, int y, int width, int size, Color color, bool right = false)
        {
            var t = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            t.rectTransform.SetParent(host, false);
            t.rectTransform.sizeDelta = new Vector2(width, 50);
            t.rectTransform.anchoredPosition = new Vector2(x, y);
            t.font = _font;
            t.fontSize = t.fontSizeMax = size;
            t.fontSizeMin = 16;
            t.enableAutoSizing = true;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.richText = false;
            t.raycastTarget = false;
            t.color = color;
            t.alignment = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            return t;
        }

        Button ButtonAt(string name, Transform host, int x, int y, UnityEngine.Events.UnityAction action)
        {
            var bg = Box(name, host, x, y, 204, 60, Gold);
            bg.raycastTarget = true;
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(action);
            UIInteractionSfx.Ensure(b);
            RoadKit.Key(b,"R04");
            Label(bg.transform, "Label", 0, 0, 186, 27, Paper).alignment = TextAlignmentOptions.Center;
            return b;
        }
    }
}
