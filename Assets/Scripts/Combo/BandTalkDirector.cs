using GameJamKit;
using UnityEngine;
using Voice = ContextStage.BandTalkView.Voice;

namespace ContextStage
{
    // Presentation only. A result can wait for its own receipt to exit, but there is
    // deliberately no queue of stale comments to play after another interruption.
    [DisallowMultipleComponent]
    internal sealed class BandTalkDirector : MonoBehaviour
    {
        enum Cue
        {
            None, Walker, Encore, CloseUp, FullHeat, Rain, Flags, Camera, Lights,
            LuxLead, LeadAnswer, FaunaTie, TieAnswer, LuxDrop, DropAnswer, FaunaB2B, B2BAnswer
        }

        readonly struct Line
        {
            public readonly string Actor, Pose, Ko, En;
            public readonly Voice Voice;
            public Line(string actor, string pose, string ko, string en, Voice voice = Voice.Regular)
            { Actor = actor; Pose = pose; Ko = ko; En = en; Voice = voice; }
        }

        static Line Script(Cue cue) => cue switch
        {
            Cue.Walker => new("raccoon","Raccoon_Starstruck","어? 진짜 멈췄어!","They stopped!",Voice.Shaky),
            Cue.Encore => new("hedgehog","Hedgehog_Count","야, 한 번 더 해봐.","Do that again.",Voice.Shout),
            Cue.CloseUp => new("skunk","Skunk_Smirk","맨 앞줄, 봤냐?","See the front row?"),
            Cue.FullHeat => new("hedgehog","Hedgehog_Dry","이제 좀 맞네.","Now we're in sync.",Voice.Dry),
            Cue.Rain => new("hedgehog","Hedgehog_Stern","내 드럼은 누가 닦냐.","Who's drying my kit?",Voice.Dry),
            Cue.Flags => new("raccoon","Raccoon_Joy","저기, 둘 다 흔들어!","Both flags are up!",Voice.Shout),
            Cue.Camera => new("raccoon","Raccoon_Tease","나 방금 잘 나왔냐?","How'd I look?"),
            Cue.Lights => new("skunk","Skunk_Soft","안 보여도 맞네, 우리.","In sync in the dark.",Voice.Dry),
            Cue.LuxLead => new("LUX",null,"시선이 다 이쪽인데.","All eyes on us.",Voice.Dry),
            Cue.LeadAnswer => new("skunk","Skunk_SideEye","저쪽, 조용해졌네.","They've gone quiet.",Voice.Dry),
            Cue.FaunaTie => new("FAUNA",null,"뒤쪽도 보이긴 해?","See the back row?"),
            Cue.TieAnswer => new("raccoon","Raccoon_Joy","맨 뒤도 뛰잖아!","They're jumping!",Voice.Shout),
            Cue.LuxDrop => new("LUX",null,"따라올 수 있겠어?","Can you keep up?"),
            Cue.DropAnswer => new("hedgehog","Hedgehog_Dry","그게 다야?","That all?",Voice.Dry),
            Cue.FaunaB2B => new("FAUNA",null,"한 번 받아 봐.","Catch this!",Voice.Shout),
            Cue.B2BAnswer => new("raccoon","Raccoon_Steady","이번엔 우리 차례!","Our turn!",Voice.Shout),
            _ => default
        };

        const string Boss = "stage_05_boss";
        static readonly System.Collections.Generic.Dictionary<string,Cue> LastOpening = new();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearHistory() => LastOpening.Clear();

        BandTalkView _view;
        StageShowDirector _show;
        BlackoutPresentation _blackout;
        ShowReceipt _receipt;
        string _stage, _pattern;
        int _seen, _count, _priority, _specialFrame, _margin, _pairMargin, _responseMargin;
        float _clock, _last, _rewardAge, _steady, _intro, _hush;
        bool _findReceipt, _waitReward, _cinematic, _holding, _patternPlayed, _fired,
            _heatAfterFever, _sawFever, _pairUsed, _checkedLead, _sawSupport;
        Cue _pending, _pair, _spoken;

        internal void Bind(DialogueArt art, StageShowDirector show)
        {
            _show = show;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas) _view = new BandTalkView(canvas,art);
        }

        void OnEnable()
        {
            ResetShow(StageRuntimeDirector.CurrentStage?.StageId);
            EventBus.Subscribe<StageRuntimeApplied>(Stage);
            EventBus.Subscribe<GameStateChanged>(State);
            EventBus.Subscribe<AudienceJoined>(Joined);
            EventBus.Subscribe<ComboChanged>(Combo);
            EventBus.Subscribe<FeverStateChanged>(Fever);
            EventBus.Subscribe<SpecialHitLanded>(Special);
            EventBus.Subscribe<SpecialAudienceEnded>(RequestEnded);
            EventBus.Subscribe<CardResolved>(Card);
            EventBus.Subscribe<StageEventResolved>(Mission);
            EventBus.Subscribe<MissionCancelled>(Cancelled);
            EventBus.Subscribe<BossFanBalanceChanged>(Balance);
            EventBus.Subscribe<BossFanMoved>(Moved);
            EventBus.Subscribe<BossRevengeChanged>(Revenge);
            EventBus.Subscribe<BossPatternAnnounced>(Announce);
            EventBus.Subscribe<BossPatternStarted>(PatternStart);
            EventBus.Subscribe<BossPatternResolved>(PatternEnd);
            EventBus.Subscribe<BossCinematicStarted>(Pan);
            EventBus.Subscribe<BossCinematicEnded>(Return);
            EventBus.Subscribe<BossLightingHoldProgress>(Hold);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<StageRuntimeApplied>(Stage);
            EventBus.Unsubscribe<GameStateChanged>(State);
            EventBus.Unsubscribe<AudienceJoined>(Joined);
            EventBus.Unsubscribe<ComboChanged>(Combo);
            EventBus.Unsubscribe<FeverStateChanged>(Fever);
            EventBus.Unsubscribe<SpecialHitLanded>(Special);
            EventBus.Unsubscribe<SpecialAudienceEnded>(RequestEnded);
            EventBus.Unsubscribe<CardResolved>(Card);
            EventBus.Unsubscribe<StageEventResolved>(Mission);
            EventBus.Unsubscribe<MissionCancelled>(Cancelled);
            EventBus.Unsubscribe<BossFanBalanceChanged>(Balance);
            EventBus.Unsubscribe<BossFanMoved>(Moved);
            EventBus.Unsubscribe<BossRevengeChanged>(Revenge);
            EventBus.Unsubscribe<BossPatternAnnounced>(Announce);
            EventBus.Unsubscribe<BossPatternStarted>(PatternStart);
            EventBus.Unsubscribe<BossPatternResolved>(PatternEnd);
            EventBus.Unsubscribe<BossCinematicStarted>(Pan);
            EventBus.Unsubscribe<BossCinematicEnded>(Return);
            EventBus.Unsubscribe<BossLightingHoldProgress>(Hold);
            Silence();
        }

        void OnDestroy() => _view?.Dispose();

        void ResetShow(string stage)
        {
            Silence();
            _stage = stage;
            _pattern = null;
            _seen = _count = _margin = 0;
            _specialFrame = -1;
            _steady = _intro = _clock = _hush = 0;
            _last = -25;
            _pairUsed = _cinematic = _holding = _patternPlayed = _fired = _checkedLead = _sawSupport = false;
            _blackout = stage == "stage_04" ? FindFirstObjectByType<BlackoutPresentation>(FindObjectsInactive.Include) : null;
            if (stage == Boss && StageRuntimeDirector.Active)
                foreach (var rule in StageRuntimeDirector.Active.ActiveRules)
                    if (rule is BossBattleRule boss) _margin = boss.OurFans - boss.RivalFans;
        }

        void Stage(StageRuntimeApplied e) => ResetShow(e.StageId);
        void State(GameStateChanged e)
        {
            if (e.Current is GameState.Ready or GameState.GameOver)
                ResetShow(StageRuntimeDirector.CurrentStage?.StageId);
            else if (e.Current == GameState.Paused) Silence();
        }

        void DropCandidate()
        {
            _pending = Cue.None;
            _priority = 0;
        }

        void Silence()
        {
            _view?.Hide();
            DropCandidate();
            _spoken = _pair = Cue.None;
            _waitReward = _findReceipt = _heatAfterFever = _sawFever = false;
        }

        void Offer(Cue cue, int priority)
        {
            if (cue == Cue.None || priority <= _priority || TutorialFlow.IsRunning ||
                _view == null || _view.Visible || (_seen & (1 << (int)cue)) != 0) return;
            _pending = cue;
            _priority = priority;
        }

        void Joined(AudienceJoined e)
        {
            if (_stage == "stage_01" && e.Reason == AudienceJoinReason.NaturalArrival)
                Offer(Cue.Walker,1);
        }

        void Fever(FeverStateChanged e)
        {
            if (TutorialFlow.IsRunning) return;
            if (e.IsActive)
            {
                _sawFever = true;
                _view?.Hide();
                return;
            }
            if (_stage == "stage_01" && _sawFever) Offer(Cue.Encore,1);
            if (_stage == "stage_02" && _heatAfterFever && ComboSystem.HasInstance &&
                ComboFireView.Heat(ComboSystem.Instance.CurrentMultiplier) == 5) Offer(Cue.FullHeat,1);
            _sawFever = _heatAfterFever = false;
        }

        void Combo(ComboChanged e)
        {
            if (_stage != "stage_02" || TutorialFlow.IsRunning) return;
            bool max = ComboFireView.Heat(e.Multiplier) == 5;
            if (max && !_fired) Offer(Cue.FullHeat,1);
            _fired = max;
        }

        void WaitForReceipt()
        {
            _view?.Hide();
            _waitReward = _findReceipt = true;
            _rewardAge = 0;
        }

        void Special(SpecialHitLanded e) => _specialFrame = Time.frameCount;

        void RequestEnded(SpecialAudienceEnded e)
        {
            if (e.Reason == SpecialAudienceEndReason.Expired) WaitForReceipt();
        }

        void Card(CardResolved e)
        {
            if (!e.IsSpecialHit || _specialFrame != Time.frameCount) return;
            _specialFrame = -1;
            WaitForReceipt();
            if (_stage == "stage_02") Offer(Cue.CloseUp,2);
        }

        void Mission(StageEventResolved e)
        {
            WaitForReceipt();
            if (!e.Success) return;
            Offer((_stage,e.EventId) switch
            {
                ("stage_03","festival_rain_shower") => Cue.Rain,
                ("stage_03","festival_flag_wave") => Cue.Flags,
                ("stage_04",MissionAssist.BigScreenKey) => Cue.Camera,
                ("stage_04","arena_blackout") => Cue.Lights,
                _ => Cue.None
            },3);
        }

        void Balance(BossFanBalanceChanged e)
        {
            int next = e.Ours - e.Rival;
            if (System.Math.Sign(next) != System.Math.Sign(_margin))
            {
                _steady = 0;
                _checkedLead = false;
                if (next < 0) _sawSupport = false;
            }
            _margin = next;
        }

        void Moved(BossFanMoved e)
        {
            if (!e.ToRival && e.Count > 0) _sawSupport = true;
        }

        void StableLead(float dt)
        {
            if (_checkedLead || (_steady += dt) < .7f) return;
            _checkedLead = true;
            if (_margin <= 0)
            {
                if (_pair == Cue.None && !_waitReward)
                    Offer(_margin < 0 ? Cue.LuxLead : Cue.FaunaTie,4);
            }
            else if (_pair == Cue.LuxLead && _pairMargin < 0)
                Offer(Cue.LeadAnswer,4);
            else if (_pair == Cue.FaunaTie && _sawSupport)
                Offer(Cue.TieAnswer,4);
        }

        void Revenge(BossRevengeChanged e) { if (e.Active) _hush = 1.65f; }

        void Announce(BossPatternAnnounced e)
        {
            DropCandidate();
            _view?.Hide();
            if (_pair is Cue.LuxDrop or Cue.FaunaB2B) _pair = Cue.None;
            _pattern = e.PatternId;
            _intro = 0;
            _patternPlayed = false;
        }

        void Pan(BossCinematicStarted e)
        {
            _cinematic = true;
            _holding = false;
            _view?.Hide();
            DropCandidate();
        }

        void Hold(BossLightingHoldProgress e)
        {
            _holding = e.Active;
            if (!e.Active && _cinematic) _view?.Hide();
        }

        void Return(BossCinematicEnded e)
        {
            _cinematic = _holding = false;
            _view?.Hide();
        }

        void PatternStart(BossPatternStarted e)
        {
            _view?.Hide();
            DropCandidate();
            if (_pattern != e.PatternId || _patternPlayed)
            {
                if (_pair is Cue.LuxDrop or Cue.FaunaB2B) _pair = Cue.None;
            }
            _pattern = e.PatternId;
            _patternPlayed = true;
        }

        void PatternEnd(BossPatternResolved e)
        {
            bool same = e.PatternId == _pattern && _patternPlayed;
            _pattern = null;
            _patternPlayed = false;
            WaitForReceipt();
            if (_pair is not (Cue.LuxDrop or Cue.FaunaB2B)) return;
            if (same && e.Success)
            {
                _responseMargin = System.Math.Sign(_margin);
                Offer(_pair == Cue.LuxDrop ? Cue.DropAnswer : Cue.B2BAnswer,3);
            }
            else _pair = Cue.None;
        }

        void Cancelled(MissionCancelled e)
        {
            if (_pattern == e.Id) _pattern = null;
            _patternPlayed = false;
            Silence();
        }

        bool CanContinue(bool intro)
        {
            if (_hush > 0 || (FeverSystem.HasInstance && FeverSystem.Instance.IsActive) ||
                AudienceThoughtFocus.CurrentPreference.HasValue || CardDragHandler.TapArmed ||
                CardDragHandler.Current || SpecialAudience.HasActiveRequest || StageEventRule.AnyRunning ||
                (_blackout && (_blackout.IsActive || _blackout.IsRestoring)) ||
                (_receipt && _receipt.isActiveAndEnabled)) return false;
            if (intro) return _cinematic && _holding && !_patternPlayed;
            return !_cinematic && _pattern == null && !CardInput.Locked && !PerformanceTimer.IsPaused;
        }

        static bool Answer(Cue cue) =>
            cue is Cue.TieAnswer or Cue.LeadAnswer or Cue.DropAnswer or Cue.B2BAnswer;

        void TrySpeak(Cue cue, bool intro = false)
        {
            bool reply = Answer(cue);
            if (_stage == null || _count >= (_stage == "stage_01" ? 2 : 3) ||
                _clock - _last < (reply && !_pairUsed ? 4 : 25) ||
                (_seen & (1 << (int)cue)) != 0 || !CanContinue(intro)) return;
            if (_count == 0 && LastOpening.TryGetValue(_stage,out Cue recent) && recent == cue)
            {
                LastOpening.Remove(_stage);
                _seen |= 1 << (int)cue;
                return;
            }
            if (cue is Cue.TieAnswer or Cue.LeadAnswer && _margin <= 0) return;
            if (cue is Cue.DropAnswer or Cue.B2BAnswer && System.Math.Sign(_margin) != _responseMargin) return;
            var line = Script(cue);
            if (line.Actor == null || !_view.Show(line.Actor,line.Pose,GameLanguage.Pick(line.Ko,line.En),line.Voice,
                _show && _show.ReducedFlashes)) return;
            if (_count++ == 0) LastOpening[_stage] = cue;
            _last = _clock;
            _seen |= 1 << (int)cue;
            _spoken = cue;
            if (reply) _pairUsed = true;
            if (cue is Cue.LuxLead or Cue.FaunaTie or Cue.FaunaB2B or Cue.LuxDrop)
            {
                _pair = cue;
                _pairMargin = _margin;
                _sawSupport = false;
            }
            else _pair = Cue.None;
        }

        void LateUpdate()
        {
            if (_view == null) return;
            if (!GameManager.HasInstance || !GameManager.Instance.IsPlaying || Time.timeScale <= 0 ||
                TutorialFlow.IsRunning || CompendiumState.IsOpen || PerformanceIntroDirector.IsHolding ||
                PerfectClearFinishDirector.IsHolding || UIManager.HasInstance && UIManager.Instance.AnyPopupOpen ||
                PerformanceTimer.Duration - PerformanceTimer.Elapsed <= 8f)
            {
                Silence();
                return;
            }

            float dt = Time.deltaTime;
            _hush = Mathf.Max(0,_hush-dt);
            if (!CardInput.Locked && !PerformanceTimer.IsPaused) _clock += dt;
            if (_findReceipt)
            {
                _findReceipt = false;
                if (!_receipt) _receipt = FindFirstObjectByType<ShowReceipt>(FindObjectsInactive.Include);
            }
            if (_waitReward)
            {
                _rewardAge += dt;
                if (_receipt && _receipt.isActiveAndEnabled && _rewardAge < 2.6f) return;
                _waitReward = false;
            }

            if (_view.Visible)
            {
                bool intro = _spoken is Cue.LuxDrop or Cue.FaunaB2B;
                if (!CanContinue(intro))
                {
                    if (!_view.Readable) _pair = Cue.None;
                    _view.Hide();
                }
                else _view.Tick(dt);
            }

            if (_stage == Boss)
            {
                if (_cinematic)
                {
                    // Only the stationary rival shot, after the original cue has docked.
                    // Never delay the pan or start reading during the player's turn.
                    _intro += dt;
                    if (_holding && _pattern != null && !_patternPlayed &&
                        _intro >= StageEventRule.DefaultReadSeconds && _pair == Cue.None)
                    {
                        _intro = -100;
                        if (_pattern == "b2b") TrySpeak(Cue.FaunaB2B,true);
                        if (_pattern == "drop") TrySpeak(Cue.LuxDrop,true);
                    }
                    return;
                }
                if (_pattern == null) StableLead(dt);
            }

            if (_pending == Cue.None) return;
            var next = _pending;
            DropCandidate();
            if (next == Cue.FullHeat && FeverSystem.HasInstance && FeverSystem.Instance.IsActive)
                _heatAfterFever = true;
            else if (!_view.Visible) TrySpeak(next);
            if (Answer(next)) _pair = Cue.None;
        }
    }
}
