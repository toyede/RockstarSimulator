using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 프리팹 카드 손패와 10장 단위 현재/대기 덱을 관리한다.
    /// 공연 카드는 현재 관객을 개별 계산해 몰입도를 갱신하고 반응값 합계를 점수로 발행한다.
    /// 사용한 카드는 사라지고, 덱 묶음이 소진되면 미리 만든 다음 묶음으로 이어서 뽑는다.
    /// </summary>
    public sealed class CardSystem : MonoSingleton<CardSystem>
    {
        const int MaximumBaseHandSize = 4;
        const int MaxDrawAttempts = 32; // 중복 앙코르를 버리며 다시 뽑을 때의 안전 상한

        [SerializeField] CardDeckConfig config;
        [SerializeField] AudienceRosterSystem audienceRoster;

        readonly List<CardDefinition> _hand = new List<CardDefinition>();
        readonly List<AudienceReactionResult> _audienceReactions =
            new List<AudienceReactionResult>(10);
        readonly List<AudienceId> _audienceIds = new List<AudienceId>(10);
        readonly List<CardDefinition> _runAddedCards =
            new List<CardDefinition>();
        PreparedDeck<CardDefinition> _deck;
        int _minimumHandSize;

        bool _selecting;
        bool _warnedInvalidPool;
        bool _missLocked;
        float _missLockUntil;

        protected override bool Persistent => false;

        /// <summary>
        /// 콤보가 끊긴 직후 카드를 낼 수 없는 상태. 플레이어 입력(CardInput.CanUseCard)과 손패 표시가 이 값을 본다.
        /// SelectCard 직접 호출(에디터 스모크 테스트 등)은 막지 않는다.
        /// </summary>
        public bool IsMissLocked => _missLocked;

        public CardDeckConfig Config => config;
        public IReadOnlyList<CardDefinition> Hand => _hand;
        public int HandCount => _hand.Count;
        public int MinimumHandSize => _minimumHandSize;
        public int MaximumHandSize => config != null ? config.MaximumHandSize : 0;
        public bool IsHandFull => HandCount >= MaximumHandSize;
        public int BonusCardCount => Mathf.Max(0, HandCount - MinimumHandSize);
        public int PreparedDeckCount => _deck != null ? _deck.PreparedBatchCount : 0;
        public int CurrentDeckRemaining => _deck != null ? _deck.CurrentRemaining : 0;
        public int RunAddedCardCount => _runAddedCards.Count;
        public int EffectiveDeckBatchSize =>
            config == null ? 0 : config.GeneratedDeckSize + _runAddedCards.Count;
        public AudienceRosterSystem AudienceRoster => audienceRoster;

        protected override void OnAwake()
        {
            // 씬/프리팹을 다시 생성하지 않아도 기존 CardSystem에 연출이 붙는다.
            // 런타임에 한 번만 만들고 모든 카드 사용에서 재사용한다.
            if (GetComponent<CardImpactVFX>() == null)
                gameObject.AddComponent<CardImpactVFX>();
            if (GetComponent<BreathingRoomSystem>() == null)
                gameObject.AddComponent<BreathingRoomSystem>();

            if (audienceRoster == null)
            {
                Debug.LogError(
                    "[CardSystem] An AudienceRosterSystem reference is required.",
                    this);
            }
            StartRun();
        }

        void Start()
        {
            // 시작형 증강 연출이 있으면 연출이 끝난 뒤 PerformanceIntroDirector 가 시작한다.
            if (PerformanceIntroDirector.IsHolding) return;
            if (GameManager.HasInstance &&
                GameManager.Instance.State == GameState.Ready)
            {
                GameManager.Instance.StartGame();
            }
        }

        void OnEnable() => EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
        void OnDisable() => EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);

        void Update()
        {
            // 잠금 중에만 만료를 확인한다. 일시정지(timeScale 0) 동안에는 시간이 흐르지 않는다.
            if (_missLocked && Time.time >= _missLockUntil) SetMissLock(false, 0f);
        }

        void SetMissLock(bool locked, float seconds)
        {
            if (!locked && !_missLocked) return;
            _missLocked = locked;
            _missLockUntil = locked ? Time.time + seconds : 0f;
            EventBus.Raise(new CardMissLockChanged(locked, locked ? seconds : 0f));
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.Ready)
                StartRun();
            else if (e.Previous == GameState.Ready && e.Current == GameState.Playing)
            {
                if (_hand.Count == 0) StartRun();
                if (ProtectOpeningHand(true)) RaiseHandChanged();
            }
        }

        // Only the alley's live deck. Never invent a score, insert a card, or edit scripted hands.
        bool ProtectOpeningHand(bool opening)
        {
            if (_deck == null || _hand.Count == 0 || TutorialFlow.IsRunning ||
                StageRuntimeDirector.CurrentStage?.StageId != "stage_01") return false;
            int swap = -1;
            bool hasMusic = false;
            for (int i = 0; i < _hand.Count; i++)
            {
                CardDefinition card = _hand[i];
                if (card == null || card.IsEncoreFever) continue;
                if (card.Role != CardRole.Utility)
                {
                    if (!opening || PositiveStart(card)) return false;
                    hasMusic = true;
                }
                if (swap < 0 || card.Role == CardRole.Utility) swap = i;
            }
            if (swap < 0) return false;
            var held = _hand[swap];
            if (!(opening && _deck.TryExchange(ref held, PositiveStart)) &&
                (hasMusic || !_deck.TryExchange(ref held, c => c != null && c.Role == CardRole.Normal)))
                return false;
            _hand[swap] = held;
            return true;
        }

        int BestAlternativeScore()
        {
            if (!AudienceRosterSystem.HasInstance ||
                MissionAssist.TryGetActive(MissionAssist.BigScreenKey, out _) ||
                MissionAssist.TryGetActive(MissionAssist.B2BKey, out _)) return 0;
            var fans = AudienceRosterSystem.Instance.Members;
            int min = int.MaxValue, max = 0;
            foreach (var option in _hand)
            {
                if (option == null || option.Role == CardRole.Utility || CardUseRestriction.IsBlocked(option)) continue;
                int sum = 0;
                for (int i = 0; i < fans.Count; i++)
                    if (TryPreviewAudienceReaction(option, fans[i], out var result)) sum += result.Value;
                min = Mathf.Min(min, sum);
                max = Mathf.Max(max, sum);
            }
            return min < max * BandReputationRules.Current.bestFraction ? max : 0;
        }

        bool PositiveStart(CardDefinition card)
        {
            if (!AudienceRosterSystem.HasInstance || card == null || card.Role != CardRole.Normal) return false;
            int sum = 0;
            var fans = AudienceRosterSystem.Instance.Members;
            for (int i = 0; i < fans.Count; i++)
                if (TryPreviewAudienceReaction(card, fans[i], out var preview)) sum += preview.Value;
            return sum > 0;
        }

        /// <summary>새 공연용 현재 덱과 대기 덱을 만들고 기본 손패를 준비한다.</summary>
        public void StartRun()
        {
            _minimumHandSize = ResolveMinimumHandSize();
            _deck = null;
            _hand.Clear();
            _runAddedCards.Clear();
            _selecting = false;
            _warnedInvalidPool = false;
            SetMissLock(false, 0f);

            if (config == null || !config.HasUsableCards)
            {
                Debug.LogWarning("[CardSystem] 사용할 카드 프리팹이 없습니다. Tools/Cards/Setup Prefab Card System을 실행하세요.");
                RaiseHandChanged();
                return;
            }

            if (!TryResolveRunAddedCards())
            {
                RaiseHandChanged();
                return;
            }

            _deck = new PreparedDeck<CardDefinition>(
                config.PreparedDeckCount,
                BuildDeckBatch);
            _deck.Reset();
            RefillToMinimumHand();
            RaiseHandChanged();
        }

        int ResolveMinimumHandSize()
        {
            if (config == null) return 0;

            int delta = PerformanceIntroDirector.DefersHandSize
                ? 0
                : AugmentRuntime.Current.MinimumHandSizeDelta;
            return Mathf.Clamp(
                config.MinimumHandSize + delta,
                1,
                MaximumBaseHandSize);
        }

        /// <summary>
        /// [시작 연출 전용] 기본 손패로 시작한 뒤 증강의 손패 증감을 적용한다.
        /// 늘어나면 덱에서 뽑고, 줄어들면 마지막 카드를 사용 없이 뺀다.
        /// </summary>
        public void ApplyAugmentHandSize()
        {
            _minimumHandSize = ResolveMinimumHandSize();
            int missing = _minimumHandSize - _hand.Count;
            if (missing > 0)
            {
                AddCards(missing);
                return;
            }

            if (missing == 0) return;
            for (int i = 0; i < -missing && _hand.Count > 0; i++)
            {
                int index = _hand.Count - 1;
                EventBus.Raise(new HandCardDiscarded(index));
                _hand.RemoveAt(index);
            }
            RaiseHandChanged();
        }

        /// <summary>손패를 지정한 카드로 강제 교체한다. 덱은 건드리지 않는다. (튜토리얼 등 고정 손패용)</summary>
        public void SetHand(IReadOnlyList<CardDefinition> cards)
        {
            _hand.Clear();
            if (cards != null)
                for (int i = 0; i < cards.Count && !IsHandFull; i++)
                    _hand.Add(cards[i]);
            RaiseHandChanged();
        }

        /// <summary>현재 손패의 index 카드를 사용한다. 성공했을 때만 true를 반환한다.</summary>
        public bool SelectCard(int index)
            => SelectCard(index, SpecialCardRequest.None);

        /// <summary>
        /// 드롭 순간 확정한 특별 관객 요청과 함께 카드를 사용한다.
        /// 위치 정보가 없는 호출은 None을 사용하므로 특수 카드가 임의의 위치에서 성공하지 않는다.
        /// </summary>
        public bool SelectCard(int index, SpecialCardRequest specialRequest)
        {
            if (_selecting) return false;
            if (!GameManager.HasInstance || !GameManager.Instance.IsPlaying) return false;
            if (audienceRoster == null ||
                !audienceRoster.isActiveAndEnabled ||
                !audienceRoster.IsConfigured)
            {
                Debug.LogError(
                    "[CardSystem] Active configured AudienceRosterSystem is required.",
                    this);
                return false;
            }
            if (index < 0 || index >= _hand.Count) return false;
            var card = _hand[index];
            if (card == null || CardUseRestriction.IsBlocked(card)) return false;

            _selecting = true;
            try
            {
                int handCountBeforeUse = _hand.Count;
                CardUpgradeModifiers cardUpgrade =
                    AugmentRuntime.Current.ResolveCardUpgrade(card.Id);
                bool countsAsPerformance =
                    cardUpgrade.HasAudienceReactionBonus;
                CardRuntimePresentation cardPresentation =
                    CardRuntimePresentation.Resolve(card, cardUpgrade);
                AudienceReactionProfile profile = card.AudienceReaction;
                if (profile == null)
                {
                    Debug.LogError(
                        $"[CardSystem] Card '{card.Id}' has no audience reaction data.",
                        card);
                    return false;
                }
                if (!profile.TryValidate(out string profileError))
                {
                    Debug.LogError(
                        $"[CardSystem] Card '{card.Id}' has invalid audience reaction data: " +
                        $"{profileError}",
                        this);
                    return false;
                }
                if (card.Role != CardRole.Utility && !profile.AppliesToAudience)
                {
                    Debug.LogError(
                        $"[CardSystem] Performance card '{card.Id}' must apply an audience reaction.",
                        card);
                    return false;
                }

                int gainedScore = 0;
                int positiveReactionCount = 0;
                int reactionAudienceCount = 0;
                int upgradeReaction = 0;
                bool isSpecialHit = false;
                int specialBonusScore = 0;
                bool isFeverActive =
                    FeverSystem.HasInstance &&
                    FeverSystem.Instance.IsActive;
                bool earnsFever = isFeverActive && card.Role != CardRole.Utility;

                bool requestWasActive = SpecialAudience.HasActiveRequest;
                bool matchesTargetedRequest =
                    card.Role == CardRole.Special &&
                    specialRequest.IsActive &&
                    card.TargetStage == specialRequest.RequestedStage;
                if (matchesTargetedRequest)
                {
                    SpecialCardTargetEffect targetEffect =
                        card.SpecialTargetEffect;
                    string targetError = targetEffect == null
                        ? "Target effect data is missing."
                        : string.Empty;
                    if (targetEffect == null ||
                        !targetEffect.TryValidate(out targetError))
                    {
                        Debug.LogError(
                            $"[CardSystem] Special card '{card.Id}' has invalid " +
                            $"target effect data: {targetError}",
                            card);
                        return false;
                    }

                    // 드롭과 카드 사용은 같은 프레임에 동기적으로 처리된다.
                    // 요청 소비에 성공한 경우에만 저격 효과를 적용하고, 만료 등으로
                    // 소비하지 못했다면 일반 사용으로 자연스럽게 처리한다.
                    if (SpecialAudience.ConsumeRequest(
                            card.TargetStage,
                            targetEffect.TargetScoreBonus,
                            0f))
                    {
                        if (!SpecialCardTargetEffectExecutor.TryExecute(
                                targetEffect,
                                audienceRoster,
                                _audienceIds,
                                card.TargetPreference,
                                out SpecialCardTargetEffectResult targetResult,
                                out string executionError))
                        {
                            Debug.LogError(
                                $"[CardSystem] Failed to execute targeted effect " +
                                $"for '{card.Id}': {executionError}",
                                card);
                            return false;
                        }

                        isSpecialHit = true;
                        // 고정 보너스 + 효과가 계산한 점수. 콤보 배율은 아래에서 함께 곱한다 (피버 중엔 피버 점수로 대체).
                        specialBonusScore = targetEffect.TargetScoreBonus + targetResult.Score;
                    }
                }

                // Compare only legal alternatives against the same pre-play audience.
                bool trackMusic = !TutorialFlow.IsRunning && card.Role != CardRole.Utility;
                int best = trackMusic && !isFeverActive && !isSpecialHit ? BestAlternativeScore() : 0;
                if (!isSpecialHit &&
                    !TryApplyGeneralAudienceReaction(
                        card,
                        profile,
                        cardUpgrade.AudienceReactionBonus,
                        out gainedScore,
                        out positiveReactionCount,
                        out reactionAudienceCount,
                        out upgradeReaction))
                {
                    return false;
                }

                if (trackMusic)
                    EventBus.Raise(new BandCardPlayed
                    {
                        fever = isFeverActive, best = best, chosen = gainedScore,
                        positive = positiveReactionCount, audience = reactionAudienceCount
                    });

                if (earnsFever)
                {
                    float engagementGain =
                        FeverSystem.Instance.Config != null
                            ? FeverSystem.Instance.Config
                                .FeverEngagementGainPerAudience
                            : 0f;
                    audienceRoster.ApplyFeverEngagementPulse(engagementGain);
                }

                // 수치 계산은 끝났지만 점수·콤보 이벤트는 아직 발행하지 않은 시점이다.
                // 중앙 임팩트를 먼저 보여주고, 관객/HUD 쪽은 각자 짧게 지연해
                // "카드 → 관객 반응 → 결과" 순서만 연출 계층에서 만든다.
                EventBus.Raise(new CardPresentationStarted(
                    card.Id,
                    card.Role,
                    card.TargetStage,
                    card.CardColor,
                    cardUpgrade.AudienceReactionBonus));

                _hand.RemoveAt(index);
                if (card.IsEncoreFever) ApplyEncoreCost(card);
                int rawScore = gainedScore + specialBonusScore;
                int comboBefore = ComboSystem.HasInstance ? ComboSystem.Instance.CurrentCombo : 0;
                ComboResolution combo = ComboSystem.HasInstance
                    ? ComboSystem.Instance.ResolveCard(
                        card.Role,
                        rawScore,
                        isSpecialHit,
                        countsAsPerformance)
                    : new ComboResolution(0, 1f, isSpecialHit || rawScore > 0);
                int comboScore = card.Role == CardRole.Utility && !countsAsPerformance
                    ? 0
                    : Mathf.RoundToInt(rawScore * combo.Multiplier);
                int feverAudienceCount = earnsFever ? audienceRoster.Members.Count : 0;
                int feverBonusScore = earnsFever
                    ? FeverSystem.Instance.CalculateCardBonus(feverAudienceCount)
                    : 0;
                // Utility effects still resolve, including explicit reaction upgrades.
                // They neither earn a Fever payout nor spend a full-value music play.
                int finalScore = earnsFever
                    ? feverBonusScore
                    : comboScore;
                HypeJudgement feedback = isSpecialHit
                    ? HypeJudgement.Perfect
                    : ResolveFeedback(
                        gainedScore,
                        positiveReactionCount,
                        reactionAudienceCount);

                // CardSelected is retained as the input/audio/visual notification contract.
                // Gameplay score and engagement use the per-audience result above.
                EventBus.Raise(new CardSelected
                {
                    CardId = card.Id,
                    DisplayName = cardPresentation.DisplayName,
                    HandIndex = index,
                    Judgement = feedback,
                    Delta = 0f,
                    BaseScore = rawScore,
                    Multiplier = combo.Multiplier
                });

                PlaytestMetrics.RecordCard(card.TargetPreference, card.Role, requestWasActive,
                    specialRequest.IsActive, isSpecialHit, finalScore);
                EventBus.Raise(new CardResolved
                {
                    CardId = card.Id,
                    DisplayName = cardPresentation.DisplayName,
                    HandIndex = index,
                    Role = card.Role,
                    TargetPreference = card.TargetPreference,
                    CrowdReaction = isSpecialHit || gainedScore > 0
                        ? CrowdReactionGrade.Good
                        : CrowdReactionGrade.Weak,
                    Judgement = feedback,
                    BaseScore = rawScore,
                    HypeMultiplier = combo.Multiplier,
                    CrowdMultiplier = 1f,
                    GainedScore = finalScore,
                    UpgradeScoreDelta = earnsFever || isSpecialHit || upgradeReaction == 0 ? 0 :
                        comboScore - (card.Role == CardRole.Utility ? 0 :
                            Mathf.RoundToInt((rawScore - upgradeReaction) * combo.Multiplier)),
                    HypeDelta = 0f,
                    IsSpecialHit = isSpecialHit,
                    RawAudienceScore = gainedScore,
                    SpecialBonusScore = specialBonusScore,
                    RawScore = rawScore,
                    ComboCount = combo.Combo,
                    ComboMultiplier = combo.Multiplier,
                    FeverAudienceCount = feverAudienceCount,
                    FeverBonusScore = feverBonusScore,
                    PlayedDuringFever = isFeverActive,
                    ComboBroken = comboBefore > 0 && combo.Combo == 0
                });

                ResolveHandEffect(
                    card,
                    handCountBeforeUse,
                    cardUpgrade.ExtraCardsAfterUse);
                ProtectOpeningHand(false);
                RaiseHandChanged();

                // 이 카드로 콤보가 끊기면 잠깐 카드를 못 낸다. 손패 갱신 뒤에 걸어야 새 카드에도 표시된다.
                // 피버 중에는 콤보가 멈춰 있어 끊기지 않고, 튜토리얼은 대본대로 진행하므로 제외한다.
                bool comboBroken = comboBefore > 0 && combo.Combo == 0;
                if (comboBroken && !isFeverActive && !TutorialFlow.IsRunning &&
                    config != null && config.MissLockSeconds > 0f)
                    SetMissLock(true, config.MissLockSeconds);
                return true;
            }
            finally
            {
                _selecting = false;
            }
        }

        bool TryApplyGeneralAudienceReaction(
            CardDefinition card,
            AudienceReactionProfile profile,
            int audienceReactionBonus,
            out int gainedScore,
            out int positiveReactionCount,
            out int audienceCount,
            out int upgradeReaction)
        {
            upgradeReaction = 0;
            _audienceReactions.Clear();
            IReadOnlyList<AudienceSnapshot> members = audienceRoster.Members;
            gainedScore = 0;
            positiveReactionCount = 0;
            audienceCount = members.Count;

            for (int i = 0; i < members.Count; i++)
            {
                AudienceReactionResult reaction = ResolveAudienceReaction(
                    card,
                    profile,
                    members[i],
                    audienceReactionBonus);
                _audienceReactions.Add(reaction);
                // Replay only the pure lookup on the same snapshot: flooring can mask part of the boost.
                if (audienceReactionBonus != 0)
                    upgradeReaction += reaction.Value - ResolveAudienceReaction(card, profile, members[i], 0).Value;
                gainedScore += reaction.Value;
                if (reaction.Value > 0) positiveReactionCount++;
            }

            float engagementMultiplier = audienceReactionBonus > 0 &&
                profile.EngagementMultiplier <= 0f
                ? 1f
                : profile.EngagementMultiplier;

            for (int i = 0; i < _audienceReactions.Count; i++)
            {
                AudienceReactionResult reaction = _audienceReactions[i];
                if (audienceRoster.TryApplyCardReaction(
                        reaction,
                        card.Id,
                        engagementMultiplier,
                        out _))
                    continue;

                Debug.LogError(
                    $"[CardSystem] Failed to apply '{card.Id}' to audience " +
                    $"{reaction.AudienceId}.",
                    this);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 판정과 미리보기가 함께 쓰는 관객 한 명의 반응 계산.
        /// 표 거리 반응 + 증강 보너스 + 성향별 음수 하한(현재 Singalong).
        /// </summary>
        AudienceReactionResult ResolveAudienceReaction(
            CardDefinition card,
            AudienceReactionProfile profile,
            AudienceSnapshot member,
            int audienceReactionBonus)
        {
            AudienceReactionResult reaction = AudienceReactionResolver.Resolve(
                profile,
                member,
                card.TargetPreference,
                config != null ? config.AudienceDistanceMultipliers : null);
            int value = reaction.Value + audienceReactionBonus;
            float engagementPenalty = 0f;
            if (config != null)
            {
                // 하한에 걸린 관객은 점수는 0으로 두고, 대가는 몰입도로 치른다.
                engagementPenalty = config.FlooredReactionEngagementPenalty(member.Preference, value);
                value = config.ApplyAudienceReactionFloor(member.Preference, value);
            }
            return reaction.WithValue(value).WithEngagementPenalty(engagementPenalty);
        }

        /// <summary>
        /// 카드를 내지 않고 관객 한 명의 반응을 계산한다. 상태를 바꾸거나 이벤트를 발행하지 않는다.
        /// 실제 판정(SelectCard)의 일반 반응과 같은 값이다. 저격 성공 보너스와 피버 점수는 포함하지 않는다.
        /// </summary>
        public bool TryPreviewAudienceReaction(
            CardDefinition card,
            AudienceSnapshot member,
            out AudienceReactionResult reaction)
        {
            reaction = default;
            if (card == null || card.Role == CardRole.Utility || config == null) return false;
            AudienceReactionProfile profile = card.AudienceReaction;
            if (profile == null || !profile.AppliesToAudience ||
                !profile.TryValidate(out _))
                return false;

            int bonus = AugmentRuntime.Current.ResolveCardUpgrade(card.Id).AudienceReactionBonus;
            reaction = ResolveAudienceReaction(card, profile, member, bonus);
            return true;
        }

        /// <summary>
        /// 앙코르: 콤보를 비용만큼 줄이고, 이 카드의 CardResolved 직후 피버가 시작되도록 예약한다.
        /// 콤보 감소(ComboChanged)가 카드 결과보다 먼저 발행되어 HUD가 줄어든 콤보를 결과로 표시한다.
        /// </summary>
        void ApplyEncoreCost(CardDefinition card)
        {
            if (!ComboSystem.HasInstance || !ComboSystem.Instance.ConsumeCombo(card.EncoreComboCost))
                Debug.LogWarning($"[CardSystem] Encore '{card.Id}' could not consume its combo cost.", card);
            if (!FeverSystem.HasInstance || !FeverSystem.Instance.ReserveEncoreFever(card.EncoreFeverDuration))
                Debug.LogWarning($"[CardSystem] Encore '{card.Id}' could not reserve its fever.", card);
        }

        static HypeJudgement ResolveFeedback(
            int totalReaction,
            int positiveReactionCount,
            int audienceCount)
        {
            if (totalReaction <= 0 || positiveReactionCount <= 0)
                return HypeJudgement.Miss;
            if (audienceCount > 0 &&
                positiveReactionCount == audienceCount &&
                totalReaction >= audienceCount * 5)
                return HypeJudgement.Perfect;
            return HypeJudgement.Good;
        }

        public CardDefinition GetCard(int index)
            => index >= 0 && index < _hand.Count ? _hand[index] : null;

        /// <summary>외부 카드 효과로 손패에 카드를 추가할 때 사용하는 API.</summary>
        public int AddCards(int count)
        {
            int drawn = DrawCards(count);
            if (drawn > 0 && !_selecting) RaiseHandChanged();
            return drawn;
        }

        void ResolveHandEffect(
            CardDefinition card,
            int handCountBeforeUse,
            int extraCardsAfterUse)
        {
            if (card.Role != CardRole.Utility)
            {
                RefillToMinimumHand();
                return;
            }

            switch (card.UtilityEffect)
            {
                case UtilityCardEffect.Draw:
                    DrawCards(card.DrawCount + extraCardsAfterUse);
                    break;
                case UtilityCardEffect.Reroll:
                {
                    // 앙코르는 손패 칸으로 세지 않으므로 리롤로 버리지 않고 남긴다.
                    int kept = 0;
                    for (int i = 0; i < _hand.Count; i++)
                        if (_hand[i] != null && _hand[i].IsEncoreFever)
                            _hand[kept++] = _hand[i];
                    _hand.RemoveRange(kept, _hand.Count - kept);
                    DrawCards(handCountBeforeUse - kept + extraCardsAfterUse);
                    break;
                }
                case UtilityCardEffect.ExtendPerformanceTime:
                    PerformanceTimer.ExtendDuration(
                        card.PerformanceTimeBonusSeconds);
                    RefillToMinimumHand();
                    break;
                default:
                    RefillToMinimumHand();
                    break;
            }
        }

        int RefillToMinimumHand()
        {
            // 앙코르는 손패 칸으로 세지 않는다. 앙코르가 더 뽑히면 그만큼 계속 보충한다.
            int drawn = 0;
            while (CountHandSlotCards() < MinimumHandSize && DrawOne())
                drawn++;
            return drawn;
        }

        bool HandHasEncore()
        {
            for (int i = 0; i < _hand.Count; i++)
                if (_hand[i] != null && _hand[i].IsEncoreFever) return true;
            return false;
        }

        int CountHandSlotCards()
        {
            int count = 0;
            for (int i = 0; i < _hand.Count; i++)
                if (_hand[i] == null || !_hand[i].IsEncoreFever) count++;
            return count;
        }

        int DrawCards(int count)
        {
            if (count <= 0) return 0;

            int drawn = 0;
            while (drawn < count && DrawOne())
                drawn++;

            return drawn;
        }

        bool DrawOne()
        {
            // 상한에서 덱을 소모하거나 CardDrawn 이벤트를 발행하지 않는다.
            if (IsHandFull) return false;
            if (_deck == null)
            {
                if (!_warnedInvalidPool)
                {
                    Debug.LogWarning("[CardSystem] 카드 풀에서 새 덱을 만들 수 없습니다.");
                    _warnedInvalidPool = true;
                }
                return false;
            }

            CardDefinition card = null;
            bool holdsEncore = HandHasEncore();
            // 손패에 앙코르가 있으면 덱에서 나온 앙코르는 손에 넣지 않고 버린다 (손패의 앙코르는 최대 1장).
            // 묶음마다 앙코르가 섞여 있으므로 무한 반복을 막는 상한을 둔다.
            for (int attempt = 0; attempt < MaxDrawAttempts; attempt++)
            {
                card = _deck.Draw();
                if (card == null || !holdsEncore || !card.IsEncoreFever) break;
                card = null;
            }
            if (card == null)
            {
                if (!_warnedInvalidPool)
                {
                    Debug.LogWarning("[CardSystem] 카드 풀에서 새 덱을 만들 수 없습니다.");
                    _warnedInvalidPool = true;
                }
                return false;
            }

            _hand.Add(card);
            EventBus.Raise(new CardDrawn
            {
                CardId = card.Id,
                DisplayName = CardRuntimePresentation.Resolve(card).DisplayName,
                HandIndex = _hand.Count - 1,
                IsEncoreBonus = false
            });

            return true;
        }

        List<CardDefinition> BuildDeckBatch()
        {
            if (CardDeckBatchBuilder.TryBuild(
                    config,
                    _runAddedCards,
                    out var cards,
                    out string error))
                return cards;

            if (!_warnedInvalidPool)
            {
                Debug.LogError($"[CardSystem] Invalid generated deck: {error}", this);
                _warnedInvalidPool = true;
            }

            return null;
        }

        bool TryResolveRunAddedCards()
        {
            if (!TourRunManager.HasInstance ||
                TourRunManager.Instance.CurrentRun?.deck?.addedCards == null)
                return true;

            IReadOnlyList<RunCardState> runCards =
                TourRunManager.Instance.CurrentRun.deck.addedCards;
            if (runCards.Count == 0) return true;

            CardCatalog catalog = CardCatalog.LoadDefault();
            string catalogError = string.Empty;
            if (catalog == null || !catalog.TryValidate(out catalogError))
            {
                Debug.LogError(
                    $"[CardSystem] 런 덱 카드 카탈로그를 불러올 수 없습니다: " +
                    $"{(catalog == null ? CardCatalog.ResourcesPath : catalogError)}",
                    this);
                return false;
            }

            for (int i = 0; i < runCards.Count; i++)
            {
                RunCardState runCard = runCards[i];
                if (runCard == null ||
                    !catalog.TryGetCard(runCard.cardId, out CardDefinition card))
                {
                    Debug.LogError(
                        $"[CardSystem] 런 덱 카드 {i}를 찾을 수 없습니다: " +
                        $"{runCard?.cardId ?? "<null>"}",
                        this);
                    _runAddedCards.Clear();
                    return false;
                }

                _runAddedCards.Add(card);
            }

            return true;
        }

        void RaiseHandChanged()
        {
            EventBus.Raise(new HandChanged
            {
                Count = _hand.Count,
                BaseHandSize = MinimumHandSize,
                BonusCardCount = BonusCardCount
            });
        }
    }
}
