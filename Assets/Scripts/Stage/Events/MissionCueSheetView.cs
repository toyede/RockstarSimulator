using System.Collections.Generic;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    [DisallowMultipleComponent]
    public sealed class MissionCueSheetView : MonoBehaviour
    {
        internal const string StageMissionIntroSoundId = "mic_feedback";
        RectTransform _intro;
        TMP_Text _headline;
        Image _shade;
        FlagWavePresentation _bearers;
        bool _previewIntro, _enhanced, _won;
        string _sourceTitle;
        CanvasGroup _dock;
        const string Art = "UI/MissionArt/mission_";
        static readonly Color32 Paper = new(251, 240, 216, 255);
        static readonly Color32 Mint = new(108, 244, 199, 255);
        static readonly Color32 Gold = new(255, 208, 91, 255);
        static readonly Color32 Warning = new(255, 116, 101, 255);
        readonly Sprite[] _flags = new Sprite[6];
        readonly List<Image> _umbrellas = new();
        readonly List<(AudienceMemberActor actor, AudienceId id)> _rainAudience = new();
        Camera _rainCamera;
        Image _led, _icon, _arm, _line, _secondFlag;
        TMP_Text _state;
        TMP_Text Title, Body, Timer;
        internal string DisplayTitle => Title.text;
        string _id;
        internal static bool GuestClock { get; private set; }
        MissionGoal _goal;
        bool _result;
        float _age, _pulse;
        int _lastSecond = -1;
        float _resetNotice;
        bool _shownReset;
        MissionAssistView _assist;
        string _assistKey;
        MissionAssistSnapshot _assistState;
        CardHandUI _assistHand;
        CardCatalog _assistCatalog;
        readonly List<MissionAssistView.Chip> _assistChips = new(6);
        readonly List<RectTransform> _assistCards = new(8);
        public MissionAssistView GetOrCreateAssist() =>
            _assist != null ? _assist : (_assist = MissionAssistView.Create(this, Body.font));

        internal void SetAssistMission(string missionKey)
        {
            string key = missionKey is MissionAssist.BigScreenKey or MissionAssist.B2BKey ? missionKey : null;
            if (_assistKey == key) return;
            _assistKey = key;
            RefreshAssist();
        }

        void OnEnable()
        {
            GameLanguage.Changed += RefreshLanguage;
            GuestClock = _id == "guest_list" && !_result;
            EventBus.Subscribe<MissionAssistChanged>(OnAssistChanged);
            RefreshAssist();
            if (_assistHand != null) _assistHand.SetMissionVisible(true);
        }

        void OnDisable()
        {
            _bearers?.Hide();
            GameLanguage.Changed -= RefreshLanguage;
            GuestClock = false;
            EventBus.Unsubscribe<MissionAssistChanged>(OnAssistChanged);
            _assistState = null;
            if (_assist != null) _assist.Clear();
            if (_assistHand != null) _assistHand.SetMissionVisible(false);
        }

        void OnAssistChanged(MissionAssistChanged e)
        {
            if (e.MissionKey == _assistKey) RefreshAssist();
        }

        void RefreshAssist()
        {
            var previous = _assistState;
            if (Body == null || _assistKey == null || !isActiveAndEnabled ||
                !MissionAssist.TryGetActive(_assistKey, out _assistState))
            {
                _assistState = null;
                if (_assist != null) _assist.Clear();
                return;
            }

            if (previous == null || previous.Progress != _assistState.Progress) _pulse = .16f;
            if (_assistKey == MissionAssist.BigScreenKey && previous != null && previous.Progress > _assistState.Progress && !_shownReset)
            {
                _resetNotice = .65f;
                _shownReset = true;
            }
            if (_assistHand == null) _assistHand = FindFirstObjectByType<CardHandUI>();
            _assistChips.Clear();
            bool b2b = _assistState.MissionKey == MissionAssist.B2BKey;
            if (b2b && _assistCatalog == null) _assistCatalog = CardCatalog.LoadDefault();
            foreach (var target in _assistState.Targets)
            {
                var state = target.State switch
                {
                    MissionAssistTargetState.Completed => MissionAssistView.ChipState.Complete,
                    MissionAssistTargetState.Current => MissionAssistView.ChipState.Next,
                    _ => MissionAssistView.ChipState.Waiting
                };
                if (b2b && state == MissionAssistView.ChipState.Complete) continue;
                if (target.Match == MissionAssistMatch.CardId)
                {
                    CardDefinition card = null;
                    if (_assistCatalog != null) _assistCatalog.TryGetCard(target.CardId, out card);
                    var art = card != null ? CardRuntimePresentation.Resolve(card) : default;
                    _assistChips.Add(new(MissionAssistView.Icon.Card, state,
                        card != null ? art.DisplayName : target.CardId, art.Artwork));
                }
                else
                {
                    var icon = target.Preference switch
                    {
                        CrowdPreference.Chill => MissionAssistView.Icon.Chill,
                        CrowdPreference.Singalong => MissionAssistView.Icon.Singalong,
                        _ => MissionAssistView.Icon.Mosh
                    };
                    _assistChips.Add(new(icon, state, icon.ToString().ToUpperInvariant()));
                }
            }
            Body.text = "";
            GetOrCreateAssist().Show(b2b ? T("각 1장", "One each") : T("순서대로", "In order"), _assistChips, !b2b);
            RefreshAssistCards();
        }

        void LateUpdate()
        {
            if (_id == "festival_flag_wave") _bearers?.Tick();
            if (_assistState != null) RefreshAssistCards();
            if (_rainAudience.Count > 0) PositionRain();
        }

        void OnDestroy() => _bearers?.Dispose();

        void ResetRain()
        {
            _rainAudience.Clear();
            foreach (var mark in _umbrellas) mark.enabled = false;
            if (_result || _id != "festival_rain_shower") return;
            _rainCamera = Camera.main;
            foreach (var actor in FindObjectsByType<AudienceMemberActor>(FindObjectsSortMode.None))
            {
                if (!actor.IsBound || !AudienceRosterSystem.HasInstance ||
                    !AudienceRosterSystem.Instance.TryGet(actor.BoundId, out _)) continue;
                _rainAudience.Add((actor, actor.BoundId));
                if (_umbrellas.Count < _rainAudience.Count)
                {
                    var mark = ImageAt(transform, "RainAudience", 0, 0, 32, 32);
                    mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = ((RectTransform)transform).pivot;
                    mark.sprite = _icon.sprite;
                    _umbrellas.Add(mark);
                }
            }
        }

        void PositionRain()
        {
            for (int i = 0; i < _rainAudience.Count; i++)
            {
                var (actor, id) = _rainAudience[i];
                var mark = _umbrellas[i];
                mark.enabled = _rainCamera != null && actor != null && actor.isActiveAndEnabled &&
                    actor.BoundId.Equals(id) && actor.CharacterRenderer != null && actor.CharacterRenderer.enabled &&
                    (StageEventRule.ActiveReadingSeconds > 0 || actor.DepartureWarningVisible);
                if (!mark.enabled) continue;
                Bounds b = actor.CharacterRenderer.bounds;
                var feet = _rainCamera.WorldToScreenPoint(new Vector3(b.center.x, b.min.y, b.center.z));
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, feet, null, out var anchor);
                mark.rectTransform.anchoredPosition = anchor + new Vector2(0, -14);
                mark.rectTransform.localScale = Vector3.one * Mathf.Clamp01(_age / .12f);
            }
        }

        // A utility is a way to find the next colour, not another step of the cue.
        string CycleHint()
        {
            var cards = CardSystem.Instance;
            for (int pass = 0; pass < 2; pass++)
            {
                var effect = pass == 0 ? UtilityCardEffect.Reroll : UtilityCardEffect.Draw;
                for (int i = 0; i < cards.HandCount; i++)
                {
                    var c = cards.GetCard(i);
                    if (c == null || c.Role != CardRole.Utility || c.UtilityEffect != effect ||
                        !_assistHand.CanMarkMissionCard(i, c)) continue;
                    var slot = _assistHand.GetView(i);
                    if (slot == null || !slot.isActiveAndEnabled || !(slot.transform is RectTransform rect)) continue;
                    _assistCards.Add(rect);
                    return pass == 0 ? T("리롤!\n순서 유지", "REROLL!\nKeep order") : T("드로우!\n순서 유지", "DRAW!\nKeep order");
                }
            }
            return _assistState.Progress > 0 ? T("패 순환!\n초기화 주의", "Cycle!\nResets cue") : T("빠르게\n패 순환!", "Cycle\ncards!");
        }

        void RefreshAssistCards()
        {
            _assistCards.Clear();
            bool matched = false;
            if (CardDragHandler.TapArmed == null && _assistHand != null && !_assistHand.IsStowed &&
                CardSystem.HasInstance && CardDragHandler.Current == null)
            {
                var cards = CardSystem.Instance;
                for (int i = 0; i < cards.HandCount; i++)
                {
                    var card = cards.GetCard(i);
                    for (int j = 0; j < _assistState.Targets.Count; j++)
                    {
                        var target = _assistState.Targets[j];
                        if (target.State != MissionAssistTargetState.Current || !target.Accepts(card)) continue;
                        matched = true;
                        if (!_assistHand.CanMarkMissionCard(i, card)) break;
                        var slot = _assistHand.GetView(i);
                        if (slot != null && slot.isActiveAndEnabled && slot.transform is RectTransform rect)
                            _assistCards.Add(rect);
                        break;
                    }
                }
            }
            if (_assist == null) return;
            bool absent = !matched && _assistHand != null && !_assistHand.IsStowed &&
                CardDragHandler.Current == null && CardDragHandler.TapArmed == null && CardSystem.HasInstance;
            bool cycle = absent && _id == MissionAssist.BigScreenKey && _assistState.Progress < _assistState.Targets.Count;
            string hint = cycle ? CycleHint() : absent ? T("손패에 없음", "Not in hand") : null;
            _assist.SetCardMarkers(_assistCards);
            _assist.SetHint(_resetNotice > 0 ? T("순서 초기화", "Reset!") : hint, cycle);
        }

        static string T(string ko, string en) => GameLanguage.Pick(ko, en);
        static string Accent(string word) => $"<color=#FFD05B>{word}</color>";
        static string Preference(CrowdPreference? value) => value switch
        {
            CrowdPreference.Chill => "<color=#31DFEA>██</color> <color=#83F8FF>CHILL</color>",
            CrowdPreference.Singalong => "<color=#6431EA>██</color> <color=#C9A0FF>SINGALONG</color>",
            CrowdPreference.Mosh => "<color=#F01F1F>██</color> <color=#FF8585>MOSH</color>",
            _ => ""
        };

        static string NameOf(string id, string fallback) => id switch
        {
            "festival_rain_shower" => T("소나기", "DOWNPOUR"),
            "festival_flag_wave" => T("깃발 웨이브", "FLAG WAVE"),
            "arena_blackout" => T("정전", "BLACKOUT"),
            MissionAssist.BigScreenKey => T("카메라 큐", "CAMERA CUE"),
            "stadium_contested_fan" => T("팬 쟁탈", "WIN A FAN"),
            "arena_vip_entrance" => T("VIP석 입장", "VIP ARRIVAL"),
            _ => fallback
        };

        public void Begin(string id, string title, float duration, MissionGoal goal, bool enhanced, bool preview)
        {
            _id = id;
            GuestClock = id == "guest_list" && !preview;
            Body.rectTransform.localScale = Vector3.one;
            _result = false;
            _pulse = .16f;
            _age = _resetNotice = 0f;
            _shownReset = false;
            _lastSecond = -1;
            _state.color = preview ? Gold : Mint;
            _sourceTitle = title;
            _enhanced = enhanced;
            _previewIntro = preview;
            _line.color = _state.color;
            _line.rectTransform.sizeDelta = new Vector2(646, 4);
            Timer.text = "";
            _goal = goal;
            _bearers?.Hide();
            if (id == "festival_flag_wave" && StageEventRule.Running is FlagWaveRule wave)
            {
                _bearers ??= new FlagWavePresentation();
                _bearers.Begin(wave);
            }
            SetIcon();
            ResetRain();
            if (_assistHand == null) _assistHand = FindFirstObjectByType<CardHandUI>();
            if (_assistHand != null) _assistHand.SetMissionVisible(true);
            bool hasIntro = WriteCopy();
            SetAssistMission(preview ? null : id);
            if (!preview) Tick(goal, duration, duration);
            _intro.gameObject.SetActive(hasIntro && (preview || StageEventRule.ActiveReadingSeconds > 0));
            AnimateIntro();
        }

        void RefreshLanguage()
        {
            if (!Title || string.IsNullOrEmpty(_id)) return;
            WriteCopy();
            if (!_result && _assistKey != null) RefreshAssist();
        }

        // Relabel a live mission without calling Begin again (timer, intro, assistance and flags stay put).
        bool WriteCopy()
        {
            Title.text = NameOf(_id, _sourceTitle) + (_enhanced ? "+" : "");
            if (_result)
            {
                _state.text = _won ? T("성공", "CLEAR") : T("실패", "FAILED");
                return false;
            }
            var id = _id;
            var preview = _previewIntro;
            var goal = _goal;
            _state.text = preview ? T("잠시 후", "NEXT") : T("진행 중", "LIVE");
            Body.text = preview ? PreviewAction(id) : ActionText(goal);
            string action = preview ? PreviewAction(id) : id switch
            {
                "festival_flag_wave" => T("깃발 든 두 관객을 각각 환호시켜!", "Make both flag bearers cheer!"),
                "festival_rain_shower" => T($"기존 관객 {goal.Required}명 이상 유지!", $"Keep at least {goal.Required} original fans!"),
                "arena_blackout" => T($"공연 카드 {goal.Required}장 이상 · 끝까지 MISS 없이!", $"Play {goal.Required}+ cards · No MISS until the end!"),
                MissionAssist.BigScreenKey => T("표시된 색 순서대로 카드를 내세요!", "Play cards in the order shown!"),
                "stadium_contested_fan" => ActionText(goal),
                _ => ""
            };
            _headline.text = Accent(Title.text) + "   |   " + action;
            return action.Length > 0;
        }

        void AnimateIntro()
        {
            _dock.alpha = 1f;
            if (!_intro.gameObject.activeSelf) return;
            float remaining = _previewIntro ? StageEventRule.DefaultReadSeconds - _age : StageEventRule.ActiveReadingSeconds;
            if (_result || remaining <= 0) { _intro.gameObject.SetActive(false); return; }
            float slide = Mathf.SmoothStep(0, 1, 1 - remaining / .20f);
            // One instruction at a time; keep live progress visible once play starts.
            if (_previewIntro) _dock.alpha = slide;
            float pop = Mathf.Clamp01(_age / .18f);
            // Leave the slot immediately above the hand free for the recommended-card arrow.
            float y = ((RectTransform)transform.parent).rect.height * .41f;
            _intro.anchoredPosition = new Vector2(0, Mathf.Lerp(y - 42, 0, slide));
            _intro.localScale = Vector3.one * (1 + .06f * Mathf.Sin(pop * Mathf.PI) - .32f * slide);
            _shade.color = new Color(.05f, .03f, .10f, .29f * (1 - Mathf.SmoothStep(0, 1, (_age - .20f) / .58f)));
        }

        static string PreviewAction(string id) => id switch
        {
            "b2b" => T("지목 카드 한 장씩!", "Play each target card!"),
            "guest_list" => T("특별 관객을 찾아요!", "Find the special fan!"),
            "beatmatch" => T("콤보를 지켜요!", "Keep your combo!"),
            "kill_switch" => T("봉인되지 않은 카드로 득점!", "Score with unlocked cards!"),
            "drop" => T("피버를 준비해요!", "Get ready for FEVER!"),
            _ => ""
        };

        string ActionText(MissionGoal g)
        {
            string count = Accent($"{g.Current}/{g.Required}");
            switch (_id)
            {
                case "festival_rain_shower":
                    string keep = Accent(T($"{g.Required}명 이상", $"{g.Required}+"));
                    string now = g.Current < g.Required ? $"<color=#FF7465>{g.Current}</color>" : g.Current.ToString();
                    return T($"기존 관객 {keep} 유지!  현재 {now}명", $"Keep {keep} original fans!  Left: {now}");
                case "festival_flag_wave":
                    return T($"깃발 관객 환호  {count}명", $"Flag bearers cheering  {count}");
                case "arena_blackout":
                    if (g.Broken) return T($"공연 {count}장 · <color=#FF7465>MISS 발생</color>", $"Play {count} · <color=#FF7465>MISS</color>");
                    if (g.Current >= g.Required)
                        return T("<color=#6CF4C7>연주 완료</color> · 끝까지 MISS 없이!", "<color=#6CF4C7>Played</color> · No MISS until the end!");
                    return T($"공연 {count}장 · 끝까지 MISS 없이!", $"Play {count} · No MISS until the end!");
                case "stadium_contested_fan":
                    return Preference(g.Preference) + T(" 카드로 호응 얻기!", " · Win a cheer!");
                case "guest_list":
                    return Preference(g.Preference) + T(" 카드로 관객 저격!", " · Target the fan!");
                case "beatmatch":
                    return T($"콤보 유지 · 공연 {count}장", $"Keep combo · Play {count}");
                case "kill_switch":
                    return T($"봉인 외 카드로 득점  {count}회", $"Score with unlocked cards  {count}");
                case "drop":
                    return T("끝나기 전에 ", "Trigger ") + Accent("FEVER!") + T("", " in time!");
                default: return "";
            }
        }

        internal void Tick(MissionGoal goal, float remaining, float duration)
        {
            if (_goal.Current != goal.Current || _goal.Required != goal.Required || _goal.Broken != goal.Broken ||
                _goal.Preference != goal.Preference)
            {
                _goal = goal;
                if (_assistState == null) Body.text = ActionText(goal);
                _pulse = .16f;
            }
            if (_id == "guest_list" && SpecialAudience.HasActiveRequest)
                remaining = Mathf.Min(remaining, SpecialAudience.RemainingTime);
            _line.rectTransform.sizeDelta = new Vector2(646 * Mathf.Clamp01(remaining / Mathf.Max(.01f, duration)), 4);
            int seconds = Mathf.CeilToInt(remaining);
            if (_lastSecond == seconds) return;
            _lastSecond = seconds;
            Timer.text = $"{seconds}s";
            Timer.color = seconds <= 3 ? Warning : Paper;
            _line.color = seconds <= 3 ? Warning : Mint;
        }

        internal void Finish(bool won)
        {
            _intro.gameObject.SetActive(false);
            if (_id == "festival_flag_wave") _bearers?.Finish(won);
            if (won && _id == "festival_flag_wave") _goal = new MissionGoal(_goal.Required, _goal.Required);
            _result = true;
            ResetRain();
            GuestClock = false;
            SetAssistMission(null);
            _won = won;
            WriteCopy();
            _line.color = _state.color = won ? Mint : Warning;
            _line.rectTransform.sizeDelta = new Vector2(646, 4);
            Timer.text = "";
            Body.text = won ? "<color=#6CF4C7>SUCCESS!</color>" : "<color=#FF7465>FAILED</color>";
            _pulse = .16f;
        }

        void SetIcon()
        {
            bool cue = _id == MissionAssist.BigScreenKey;
            bool wave = _id == "festival_flag_wave";
            if (wave && _flags[0] == null)
                for (int i = 0; i < _flags.Length; i++) _flags[i] = Resources.Load<Sprite>(Art + $"wave_{i:00}");
            _icon.sprite = _id switch
            {
                "festival_flag_wave" => _flags[0],
                "festival_rain_shower" => Resources.Load<Sprite>(Art + "rain_keep"),
                "arena_blackout" => Resources.Load<Sprite>(Art + "blackout"),
                MissionAssist.BigScreenKey => Resources.Load<Sprite>(Art + "slate_body"),
                "kill_switch" => Resources.Load<Sprite>(Art + "boss_lock"),
                _ => null
            };
            _icon.color = Color.white;
            _secondFlag.enabled = wave && _goal.Required == 2;
            _icon.enabled = _icon.sprite != null;
            _arm.enabled = cue;
            _icon.rectTransform.sizeDelta = Vector2.one * (wave ? 52 : cue ? 50 : 40);
            _arm.rectTransform.localRotation = Quaternion.identity;
            Body.rectTransform.anchoredPosition = new Vector2(_icon.enabled ? 68 : 44, 2);
            Body.rectTransform.sizeDelta = new Vector2(_icon.enabled ? 386 : 434, 46);
        }

        void Update()
        {
            _age += Time.deltaTime;
            AnimateIntro();
            if (_resetNotice > 0) _resetNotice -= Time.deltaTime;
            _pulse = Mathf.Max(0, _pulse - Time.deltaTime);
            float kick = Mathf.Sin(_pulse * Mathf.PI / .16f);
            _led.color = _result ? _state.color : new Color(1, 1, 1, .82f + .18f * Mathf.Cos(_age * 6));
            if (_secondFlag.enabled)
            {
                int frame = (int)(_age * 10) % _flags.Length;
                ShowFlag(_icon, -170, frame, _bearers?.IsGold(0) ?? _goal.Current >= 1, kick);
                ShowFlag(_secondFlag, -129, (frame + 2) % _flags.Length, _bearers?.IsGold(1) ?? _goal.Current >= 2, kick);
            }
            if (_arm.enabled) _arm.rectTransform.localRotation = Quaternion.Euler(0, 0, -6.65f * kick);
            if (!_secondFlag.enabled)
                _icon.rectTransform.anchoredPosition = new Vector2(-165, 2 + (int)(kick * 2));
            if (_result) Body.rectTransform.localScale = Vector3.one * (1 + kick * .07f);
        }

        void ShowFlag(Image image, float x, int frame, bool raised, float kick)
        {
            image.color = raised ? Color.white : new Color32(153, 151, 161, 255);
            image.sprite = _flags[frame];
            image.rectTransform.anchoredPosition = new Vector2(x, raised ? 4 + (int)(kick * 3) : -4);
            image.rectTransform.sizeDelta = Vector2.one * (raised ? 44 : 36);
        }

        public static MissionCueSheetView Create(RectTransform root, TMP_FontAsset font)
        {
            var v = root.gameObject.AddComponent<MissionCueSheetView>();
            var host = root;
            root = new GameObject("CueDock", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            root.SetParent(host, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            v._dock = root.GetComponent<CanvasGroup>();
            v._dock.blocksRaycasts = false;
            RoadKit.Behind(root,"U01",0,0,2);
            v._led = ImageAt(root, "Live", -300, 15, 16, 16);
            v._led.sprite = Resources.Load<Sprite>(Art + "live");
            v._state = Label("State", -244, 16, 91, 22, 19);
            v.Title = Label("Mission", -263, -10, 130, 31, 23);
            v.Title.color = Gold;
            v.Body = Label("Action", 42, 2, 392, 46, 26);
            v.Timer = Label("Time", 298, 2, 57, 46, 25);
            v._line = ImageAt(root, "Countdown", 0, -29, 646, 4);
            v._line.rectTransform.pivot = new Vector2(0, .5f);
            v._line.rectTransform.anchoredPosition = new Vector2(-323, -29);
            v._icon = ImageAt(root, "MissionIcon", -165, 2, 48, 48);
            v._secondFlag = ImageAt(root, "SecondFlag", -129, 2, 44, 44);
            v._arm = ImageAt(v._icon.rectTransform, "SlateArm", 0, 0, 50, 50);
            v._arm.sprite = Resources.Load<Sprite>(Art + "slate_arm");
            var arm = v._arm.rectTransform;
            arm.pivot = arm.anchorMin = arm.anchorMax = new Vector2(.065f, .835f);
            arm.anchoredPosition = Vector2.zero;
            var intro = new GameObject("MissionCallout", typeof(RectTransform)).GetComponent<RectTransform>();
            intro.SetParent(host, false);
            intro.sizeDelta = new Vector2(920, 78);
            v._intro = intro;
            v._shade = ImageAt(intro, "CueDim", 0, 0, 5000, 3000);
            var strip = ImageAt(intro, "CueStrip", 0, 0, 920, 78);
            RoadKit.Skin(strip,"U02",2);
            v._headline = Label("Instruction", 0, 0, 884, 64, 36);
            v._headline.rectTransform.SetParent(intro, false);
            intro.gameObject.SetActive(false);
            return v;

            TMP_Text Label(string name, float x, float y, float width, float height, int size)
            {
                var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
                label.rectTransform.SetParent(root, false);
                label.rectTransform.anchoredPosition = new Vector2(x,y);
                label.rectTransform.sizeDelta = new Vector2(width,height);
                if (font != null) label.font = font;
                label.fontSizeMax = label.fontSize = size;
                label.fontSizeMin = 14;
                label.enableAutoSizing = true;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
                label.richText = true;
                label.color = Paper;
                return label;
            }
        }

        static Image ImageAt(Transform parent, string name, float x, float y, float width, float height)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.anchoredPosition = new Vector2(x,y);
            image.rectTransform.sizeDelta = new Vector2(width, height);
            image.raycastTarget = false;
            return image;
        }
    }
}
