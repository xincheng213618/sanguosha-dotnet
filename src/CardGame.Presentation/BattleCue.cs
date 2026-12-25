using CardGame.Core;

namespace CardGame.Presentation;

public enum BattleCueKind { Card, ResponseWindow, Response, Judgment, Damage, Recovery, Turn, Dying, Death, Skill, ChainPropagation, Weapon, Rescued, Draw, HpLoss, CardTransfer, CardDiscard, PublicReveal, Stage, DuelNotice, CardRemoved, ChainState, FaceState, LightningTransfer, FireAttackResult }
public enum JudgmentCueStage { Requested, Replaced, Resolved }
public enum FireAttackPaymentCue { None, Discard, Reveal, ColorDiscard }

/// <summary>Presentation data containing only actions and values that are already public.</summary>
public sealed record BattleCue(long Sequence, BattleCueKind Kind, int SourceSeat,
    IReadOnlyList<int> TargetSeats, string Label, string ActorName, DamageNature Nature = DamageNature.Normal,
    string? Detail = null)
{
    // An inquiry announces a pending response; it is not itself a played card or result.
    public bool IsInquiry { get; init; }
    public int ResponseCount { get; init; }
    public int RequiredResponseCount { get; init; }
    public CardKind? RequiredResponseCardKind { get; init; }
    public long? ResponseResolutionId { get; init; }
    // A paid Duel response has an opponent, not an offensive visual target.
    public int? DuelOpponentSeat { get; init; }
    public PlayCounters? Counters { get; init; }
    public CardKind? EffectCardKind { get; init; }
    public bool? EffectNullified { get; init; }
    public int? ChainDepth { get; init; }
    public bool? IsChained { get; init; }
    public bool? IsFaceDown { get; init; }
    public FireAttackPaymentCue? FireAttackPayment { get; init; }
    public Suit? RevealedSuit { get; init; }
    public long? SourceCardUseResolutionId { get; init; }
    public long? CompletedCardUseResolutionId { get; init; }
    public bool HasResponseProgress => Kind == BattleCueKind.ResponseWindow && !IsInquiry &&
        RequiredResponseCount > 1 && ResponseCount > 0 && ResponseCount <= RequiredResponseCount &&
        RequiredResponseCardKind is not null;
    public int DrawCount { get; init; }
    public bool HasDrawCards => Kind == BattleCueKind.Draw && !IsInquiry && DrawCount > 0 && SourceSeat >= 0;
    public CardZoneKind? OriginZone { get; init; }
    public bool IsTargetMovement { get; init; }
    public int TransferCount { get; init; }
    public long Revision { get; init; }
    public CardKind? CardKind { get; init; }
    public int? PublicCardId { get; init; }
    public CardSnapshot? PublicCard { get; init; }
    public IReadOnlyList<int> RevealedCardIds { get; init; } = [];
    public IReadOnlyList<CardSnapshot>? HarvestCards { get; init; }
    public CardKind? WeaponKind { get; init; }
    public long? WeaponResolutionId { get; init; }
    public bool IsWeaponActivated { get; init; }
    public bool IsUseCompletion { get; init; }
    public string? SkillId { get; init; }
    public int HpDelta { get; init; }
    public int? RemainingHp { get; init; }
    public int? MaximumHp { get; init; }
    public int? OriginSeat { get; init; }
    public long? LifeResolutionId { get; init; }
    public JudgmentCueStage? JudgmentStage { get; init; }
    public long? JudgmentResolutionId { get; init; }
    public string? JudgmentTitle { get; init; }
    public string? JudgmentOutcome { get; init; }
    // Public judgment values include effective suit changes; this is not a
    // printed physical face and must stay separate from ordinary played cards.
    public CardSnapshot? JudgmentCard { get; init; }
    public bool HasJudgmentCard => Kind == BattleCueKind.Judgment && !IsInquiry && JudgmentStage == JudgmentCueStage.Resolved &&
        JudgmentCard is { Id: > 0, Rank: >= 1 and <= 13 } card && Enum.IsDefined(card.Kind) &&
        card.Suit is Suit.Spade or Suit.Heart or Suit.Club or Suit.Diamond &&
        !string.IsNullOrWhiteSpace(card.DisplayName) && !string.IsNullOrWhiteSpace(card.RankText);
    public string CardActionLabel => Kind == BattleCueKind.Card ? Detail ?? "使用" : "打出";
}

/// <summary>Public identities and faces retained across committed presentation batches.</summary>
public sealed partial class BattleCueProjectionState
{
    private readonly HashSet<ProgramFeedbackActivation> _announced = [];
    private readonly Dictionary<int, CardSnapshot> _publicFaces = [];
    private readonly Dictionary<long, long> _publicDraftUses = [];
    internal void Remember(ProgramFeedbackActivation activation) => _announced.Add(activation);
    internal bool Complete(ProgramFeedbackActivation activation) => _announced.Remove(activation);
    internal void RememberPublicCards(IEnumerable<CardSnapshot> cards)
    {
        foreach (var card in cards)
        {
            if (card.Id <= 0) continue;
            _publicFaces[card.Id] = card;
            // Only previously exposed faces enter this bounded presentation cache.
            if (_publicFaces.Count > 256) _publicFaces.Remove(_publicFaces.Keys.First());
        }
    }
    internal CardSnapshot? PublicFace(int id) => _publicFaces.GetValueOrDefault(id);
    internal void RememberPublicDraftUse(long resolutionId, long sequence)
    {
        _publicDraftUses.TryAdd(resolutionId, sequence);
        // Completed uses normally leave immediately; keep partial event streams bounded too.
        if (_publicDraftUses.Count > 64)
            _publicDraftUses.Remove(_publicDraftUses.MinBy(entry => entry.Value).Key);
    }
    internal bool IsPublicDraftUse(long resolutionId) => _publicDraftUses.ContainsKey(resolutionId);
    internal void FinishPublicDraftUse(long resolutionId) => _publicDraftUses.Remove(resolutionId);
    public void ObservePublicView(GameSnapshot view)
    {
        RememberPublicCards(view.PublicRevealedCards);
        // A committed removal may no longer be in the board snapshot. Only
        // retain public faces, never a bone visible to its owner or a hand.
        foreach (var player in view.Players)
        {
            if (player.Equipment.Count > 0) RememberPublicCards(player.Equipment.Where(c => !c.IsBone));
            if (player.Judgment.Count > 0) RememberPublicCards(player.Judgment);
        }
    }
    public void Clear() { _announced.Clear(); _publicFaces.Clear(); _publicDraftUses.Clear(); ClearEffects(); }
}

internal readonly record struct ProgramFeedbackActivation(long FrameId, int OwnerSeat, string SkillId, string ActivationId);

public static class BattleCueProjector
{
    public static IReadOnlyList<BattleCue> Project(IEnumerable<EventEnvelope> source, GameSnapshot playerView,
        BattleCueProjectionState? projectionState = null, bool includeWholeBatch = false)
    {
        var events = source.ToArray();
        projectionState ??= new();
        projectionState.ObservePublicView(playerView);
        var programUsages = AssociateProgramUsages(events);
        var programIdentities = new Dictionary<long, ProgramFeedbackActivation>(programUsages);
        var completedPrograms = new HashSet<ProgramFeedbackActivation>();
        var targets = events.Select(item => item.Payload).OfType<TargetsConfirmedEvent>()
            .GroupBy(item => item.ResolutionId).ToDictionary(group => group.Key, group => group.Last().TargetSeats);
        var cues = new List<BattleCue>();
        var cardPlays = ProjectCardPlays(events, playerView).ToDictionary(cue => cue.Sequence);
        var shownSkills = new HashSet<(long Revision, int Seat, string Skill)>();
        var unassociatedSkills = new HashSet<(long Revision, int Seat, string Skill)>();
        string Name(int seat) => playerView.Players.FirstOrDefault(player => player.Seat == seat)?.GeneralName ?? "武将";
        string NullificationState(int? targetSeat, string state) => targetSeat is { } seat
            ? $"对{Name(seat)}的效果{state}" : $"锦囊{state}";
        string SkillName(int ownerSeat, string skillId)
        {
            var player = playerView.Players.FirstOrDefault(candidate => candidate.Seat == ownerSeat);
            var skills = (player?.Skills ?? []).Concat(player?.SecondarySkills ?? []);
            return skills.FirstOrDefault(skill => skill.ContentId == skillId)?.Name ?? skillId;
        }
        IReadOnlyList<int> Seats(IEnumerable<int> seats) => Array.AsReadOnly(seats.Where(seat => seat >= 0 && seat < playerView.Players.Count).Distinct().ToArray());

        bool CanNameJudgment(string reason, int seat) =>
            reason is JudgmentReasons.BaguaDefense or JudgmentReasons.Indulgence or JudgmentReasons.SupplyShortage or JudgmentReasons.Lightning ||
            playerView.Players.Any(p => p.Seat == seat && p.IsGeneralPublic && !p.IdentityConcealed);
        string PublicJudgmentName(string reason, int seat) => CanNameJudgment(reason, seat) ? JudgmentName(reason) : "判定";

        BattleCue Counterspell(long sequence, NullificationRespondedEvent response)
        {
            var unchanged = projectionState.CounterspellUnchanged(response);
            return new(sequence, BattleCueKind.Response, response.ResponderSeat,
                Seats(response.TargetSeat is { } target ? [target] : []),
                unchanged ? "打出无懈可击 · 未改变牌效" : $"打出无懈可击 · 第 {response.ChainDepth} 层",
                Name(response.ResponderSeat), Detail: NullificationState(response.TargetSeat,
                    unchanged ? "未改变" : response.EffectNullified ? "暂时失效" : "生效中"))
            {
                CardKind = CardKind.Nullification, EffectCardKind = response.EffectCardKind,
                EffectNullified = unchanged ? null : response.EffectNullified, ChainDepth = response.ChainDepth
            };
        }

        BattleCue ResolvedJudgment(long sequence, JudgmentResolvedEvent judgment)
        {
            var visible = CanNameJudgment(judgment.Reason, judgment.TargetSeat);
            var title = visible ? JudgmentName(judgment.Reason) : "判定";
            var outcome = !visible && judgment.CardId.HasValue ? "判定花色已确定" : JudgmentOutcome(judgment);
            return new(sequence, BattleCueKind.Judgment, judgment.TargetSeat, Seats([judgment.TargetSeat]),
                $"{title} · {JudgmentCard(judgment.Suit, judgment.Rank)}", Name(judgment.TargetSeat), Detail: outcome)
            {
                JudgmentStage = JudgmentCueStage.Resolved, JudgmentResolutionId = judgment.ResolutionId,
                JudgmentTitle = title, JudgmentCard = JudgmentResultCard(judgment), JudgmentOutcome = outcome
            };
        }

        BattleCue? TargetChange(long sequence, long? use, int? actor, int owner, CardZoneKind zone,
            int? publicId, CardKind? kind, BattleCueKind change)
        {
            var recipient = change == BattleCueKind.CardTransfer ? actor : null;
            if (zone is not (CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment) ||
                actor != null && !playerView.Players.Any(p => p.Seat == actor) ||
                !playerView.Players.Any(p => p.Seat == owner)) return null;
            // Both target events redact hands, even if a face was revealed
            // earlier. A field ID alone (e.g. a face-down bone) is not a face.
            if (zone == CardZoneKind.Hand || publicId is not > 0) publicId = null;
            if (publicId is null || kind is not { } visible || !Enum.IsDefined(visible)) kind = null;
            var face = publicId is { } id && kind.HasValue ? projectionState.PublicFace(id) : null;
            var label = change switch
            {
                BattleCueKind.CardTransfer => "获得一张牌",
                BattleCueKind.CardRemoved => "移出游戏",
                _ => "弃置一张牌"
            };
            return new(sequence, change, owner, recipient is { } seat ? Seats([seat]) : [],
                label, Name(owner), Detail: label)
            {
                IsTargetMovement = true, OriginSeat = actor, OriginZone = zone,
                TransferCount = 1, SourceCardUseResolutionId = use,
                PublicCardId = publicId, CardKind = kind,
                PublicCard = face is { IsBone: false } && face.Kind == kind ? face : null
            };
        }

        // These operations commit the actual movement without a separate
        // target-trick event. Never project a trusted hand identity or a
        // potentially face-down equipment kind from the movement stream.
        BattleCue? SelectedMovement(long sequence, CardMovedEvent move)
        {
            if (move.From is not { OwnerSeat: { } owner, Zone: CardZoneKind.Hand or CardZoneKind.Equipment })
                return null;
            var reason = move.Reason.Value;
            var discard = move.Reason == CardMoveReasons.IceSwordDiscard || reason == "damage.cold.discard";
            var take = reason is not null && reason.StartsWith("skill-program.", StringComparison.Ordinal) &&
                reason.EndsWith(".take-selected-target-cards", StringComparison.Ordinal);
            if (!discard && !take) return null;
            int? fieldId = move.From.Zone == CardZoneKind.Equipment ? move.CardId : null;
            if (move.To == CardLocation.OutsideGame && fieldId.HasValue)
                return TargetChange(sequence, null, null, owner, move.From.Zone, fieldId, null, BattleCueKind.CardRemoved);
            if (discard && move.To == CardLocation.DiscardPile)
                return TargetChange(sequence, null, null, owner, move.From.Zone, fieldId, null, BattleCueKind.CardDiscard);
            if (take && move.To is { Zone: CardZoneKind.Hand, OwnerSeat: { } seat } && seat != owner)
                return TargetChange(sequence, null, seat, owner, move.From.Zone, fieldId, null, BattleCueKind.CardTransfer);
            return null;
        }

        // Every producer publishes its actual public count at the draw boundary.
        // Do not inspect private movement faces or infer draws from requested
        // quantities, skill names, or replacement gains out of the draw pile.
        var drawn = events.Where(envelope => envelope.Payload is CardsDrawnEvent draw &&
                draw.Count > 0 && playerView.Players.Any(player => player.Seat == draw.PlayerSeat))
            .Select(envelope => (envelope.Sequence, envelope.Revision,
                OwnerSeat: ((CardsDrawnEvent)envelope.Payload).PlayerSeat,
                Count: ((CardsDrawnEvent)envelope.Payload).Count));
        // An entire AI burst may share a revision. Keep each committed draw in its original
        // position for an ordered feed instead of moving all draws to the last occurrence.
        var draws = drawn.GroupBy(item => (item.Revision, item.OwnerSeat, Group: includeWholeBatch ? item.Sequence : 0)).ToDictionary(
            group => group.Max(item => item.Sequence),
            group => new BattleCue(group.Max(item => item.Sequence), BattleCueKind.Draw, group.Key.OwnerSeat,
                Array.AsReadOnly(new[] { group.Key.OwnerSeat }), $"摸牌 +{group.Sum(item => item.Count)}", Name(group.Key.OwnerSeat))
                { DrawCount = group.Sum(item => item.Count) });

        // These two Rende activations publicly give hand cards to another seat.
        // The trusted movement payload also contains private faces: retain only
        // the actual public source, recipient and count, never card identities.
        var gifts = events.Where(envelope => envelope.Payload is CardMovedEvent
            {
                From: { Zone: CardZoneKind.Hand, OwnerSeat: { } giver },
                To: { Zone: CardZoneKind.Hand, OwnerSeat: { } recipient },
                Reason.Value: "skill-program.standard:rende.GiveSelected" or "skill-program.classic:rende.GiveSelected"
            } && giver != recipient && playerView.Players.Any(player => player.Seat == giver) &&
                playerView.Players.Any(player => player.Seat == recipient))
            .GroupBy(envelope => (envelope.Revision,
                Giver: ((CardMovedEvent)envelope.Payload).From.OwnerSeat!.Value,
                Recipient: ((CardMovedEvent)envelope.Payload).To.OwnerSeat!.Value))
            .ToDictionary(group => group.Max(envelope => envelope.Sequence), group =>
                new BattleCue(group.Max(envelope => envelope.Sequence), BattleCueKind.CardTransfer, group.Key.Giver,
                    Seats([group.Key.Recipient]), $"交给 {group.Count()} 张牌", Name(group.Key.Giver),
                    Detail: $"交给{Name(group.Key.Recipient)}")
                    { OriginZone = CardZoneKind.Hand, TransferCount = group.Count() });

        foreach (var envelope in events)
        {
            projectionState.ObserveEffect(envelope.Payload);
            if (envelope.Payload is GroupCardUsedEvent { CardKind: CardKind.FiveGrains } publicDraft)
                projectionState.RememberPublicDraftUse(publicDraft.ResolutionId, envelope.Sequence);
            if (envelope.Payload is CardsRevealedEvent revealedCards)
                projectionState.RememberPublicCards(revealedCards.Cards);
            if (envelope.Payload is ProgramSkillResolvedEvent completed)
            {
                var activation = new ProgramFeedbackActivation(completed.FrameId, completed.OwnerSeat, completed.SkillId, completed.ActivationId);
                completedPrograms.Add(activation);
                // Completed=false also closes the presentation lifetime. A
                // hidden/unreturned start never enters this set.
                if (projectionState.Complete(activation)) continue;
                if (completed.Completed) programIdentities[envelope.Sequence] = activation;
            }
            BattleCue? cue = envelope.Payload switch
            {
                // A whole AI effect can end in one batch. The public event attests
                // to kind and suit only. Never recover rank from a later hand.
                FireAttackCardRevealedEvent shown when Enum.IsDefined(shown.CardKind) &&
                    shown.Suit is Suit.Spade or Suit.Heart or Suit.Club or Suit.Diamond =>
                    new(envelope.Sequence, BattleCueKind.PublicReveal, shown.TargetSeat, [],
                        $"展示【{CardCatalog.Get(shown.CardKind).DisplayName}】", Name(shown.TargetSeat))
                    {
                        CardKind = shown.CardKind, RevealedSuit = shown.Suit, OriginSeat = shown.SourceSeat,
                        SourceCardUseResolutionId = shown.ResolutionId,
                        PublicCard = playerView.PublicRevealedCards.FirstOrDefault(card =>
                            card.Id == shown.CardId && card.Kind == shown.CardKind && card.Suit == shown.Suit && !card.IsBone)
                    },
                FireAttackResolvedEvent fire when projectionState.FinishFireAttack(fire) is { } payment =>
                    new(envelope.Sequence, BattleCueKind.FireAttackResult, fire.SourceSeat, Seats([fire.TargetSeat]),
                        payment switch
                        {
                            FireAttackPaymentCue.Discard => "火攻 · 弃置同花色牌",
                            FireAttackPaymentCue.ColorDiscard => "火攻 · 弃置同颜色牌",
                            FireAttackPaymentCue.Reveal => "火攻 · 展示同花色牌",
                            _ => "火攻 · 未造成伤害"
                        }, Name(fire.SourceSeat)) { CardKind = CardKind.FireAttack, FireAttackPayment = payment },
                CardsRevealedEvent revealed when projectionState.IsPublicDraftUse(revealed.ResolutionId) =>
                    new(envelope.Sequence, BattleCueKind.PublicReveal, -1, [], "五谷丰登", "亮牌")
                    { RevealedCardIds = Array.AsReadOnly(revealed.Cards.Select(card => card.Id).ToArray()),
                        HarvestCards = Array.AsReadOnly(revealed.Cards.ToArray()), SourceCardUseResolutionId = revealed.ResolutionId },
                CardUseFinishedEvent finished when projectionState.IsPublicDraftUse(finished.ResolutionId) =>
                    new(envelope.Sequence, BattleCueKind.PublicReveal, -1, [], "五谷丰登", "结算完毕")
                    { IsUseCompletion = true, SourceCardUseResolutionId = finished.ResolutionId },
                TargetCardTakenEvent taken => TargetChange(envelope.Sequence, taken.ResolutionId, taken.SourceSeat,
                    taken.TargetSeat, taken.FromZone, taken.PublicCardId, taken.PublicCardKind,
                    taken.LeftGame ? BattleCueKind.CardRemoved : BattleCueKind.CardTransfer),
                TargetCardDiscardedEvent discarded => TargetChange(envelope.Sequence, discarded.ResolutionId,
                    discarded.SourceSeat, discarded.TargetSeat, discarded.FromZone, discarded.PublicCardId,
                    discarded.PublicCardKind, discarded.LeftGame ? BattleCueKind.CardRemoved : BattleCueKind.CardDiscard),
                CardMovedEvent move => SelectedMovement(envelope.Sequence, move),
                HarvestCardSelectedEvent selected => new(envelope.Sequence, BattleCueKind.CardTransfer,
                    -1, Seats([selected.PlayerSeat]), "五谷丰登 · 获得牌", Name(selected.PlayerSeat),
                    Detail: "选取公开牌")
                    { OriginZone = CardZoneKind.Processing, TransferCount = 1, SourceCardUseResolutionId = selected.ResolutionId,
                        PublicCardId = selected.CardId, PublicCard = projectionState.PublicFace(selected.CardId),
                        CardKind = projectionState.PublicFace(selected.CardId)?.Kind },
                CardRecastEvent recast => new(envelope.Sequence, BattleCueKind.Card, recast.ActorSeat, [],
                    $"重铸{CardCatalog.Get(recast.CardKind).DisplayName}", Name(recast.ActorSeat), Detail: "重铸") { CardKind = recast.CardKind },
                MouSmTargetsDisclosedEvent revealed => new(envelope.Sequence, BattleCueKind.Card, revealed.Actor, Seats(revealed.Targets), CardCatalog.Get(revealed.Kind).DisplayName, Name(revealed.Actor), Detail: "指定目标") { CardKind = revealed.Kind },
                CardUseDeclaredEvent card => new(envelope.Sequence, BattleCueKind.Card, card.SourceSeat,
                    Seats(targets.GetValueOrDefault(card.ResolutionId) ?? []), CardCatalog.Get(card.CardKind).DisplayName, Name(card.SourceSeat)) { CardKind = card.CardKind },
                ResponseRequestedEvent request => new(envelope.Sequence, BattleCueKind.ResponseWindow, request.TargetSeat,
                    Seats([request.SourceSeat]), $"等待{CardCatalog.Get(request.RequiredCardKind ?? CardKind.Dodge).DisplayName}响应",
                    Name(request.TargetSeat), Detail: $"响应【{CardCatalog.Get(request.IncomingCard).DisplayName}】") { IsInquiry = true, CardKind = request.IncomingCard },
                RequiredResponseProgressEvent progress => new(envelope.Sequence, BattleCueKind.ResponseWindow, progress.ResponderSeat,
                    Seats([progress.SkillOwnerSeat]),
                    $"连续响应 {progress.ResponseCount} / {progress.RequiredResponseCount}", Name(progress.ResponderSeat),
                    Detail: ResponseProgressDetail(progress))
                    { ResponseCount = progress.ResponseCount, RequiredResponseCount = progress.RequiredResponseCount,
                        RequiredResponseCardKind = progress.RequiredCardKind, ResponseResolutionId = progress.ResolutionId },
                NullificationRequestedEvent nullification => new(envelope.Sequence, BattleCueKind.ResponseWindow,
                    nullification.ResponderSeat, Seats([nullification.TargetSeat ?? nullification.SourceSeat]),
                    $"无懈可击询问中 · 第 {nullification.ChainDepth + 1} 层", Name(nullification.ResponderSeat),
                    Detail: nullification.EffectCurrentlyNullified
                        ? $"{(nullification.TargetSeat is null ? "当前" : "")}{NullificationState(nullification.TargetSeat, "已失效")} · 可反制恢复"
                        : $"{(nullification.TargetSeat is null ? "当前" : "")}{NullificationState(nullification.TargetSeat, "生效中")} · 可令其失效") { IsInquiry = true },
                NullificationRespondedEvent nullification => Counterspell(envelope.Sequence, nullification),
                NullificationResolvedEvent nullification => new(envelope.Sequence, BattleCueKind.ResponseWindow, -1, Seats(nullification.TargetSeat is { } resolvedTarget ? [resolvedTarget] : []),
                    $"{CardCatalog.Get(nullification.EffectCardKind).DisplayName} · {(nullification.TargetSeat is { } effectTarget ? $"对{Name(effectTarget)}" : "")}{(nullification.EffectNullified ? "已失效" : "继续生效")}",
                    "响应链结束", Detail: nullification.TargetSeat is null ? $"无懈链共 {nullification.ChainDepth} 次响应" : $"{NullificationState(nullification.TargetSeat, nullification.EffectNullified ? "已失效" : "继续生效")} · 无懈链共 {nullification.ChainDepth} 次响应"),
                StoneAxeResolvedEvent axe => new(envelope.Sequence, BattleCueKind.Weapon, axe.SourceSeat,
                    Seats([axe.TargetSeat]), axe.Used ? "贯石斧 · 破闪" : "贯石斧 · 未发动", Name(axe.SourceSeat),
                    Detail: axe.Used ? $"弃置 {axe.DiscardedCardIds.Count} 张牌 · 此杀继续结算" : "此次未发动")
                    { WeaponKind = CardKind.StoneAxe, WeaponResolutionId = axe.ResolutionId, IsWeaponActivated = axe.Used },
                QinglongCrescentBladeResolvedEvent qinglong => new(envelope.Sequence, BattleCueKind.Weapon, qinglong.SourceSeat,
                    Seats([qinglong.TargetSeat]), qinglong.Used ? "青龙偃月刀 · 追击" : "青龙偃月刀 · 未发动", Name(qinglong.SourceSeat),
                    Detail: qinglong.Used ? $"已追加【{CardCatalog.Get(qinglong.EffectiveSlashKind ?? CardKind.Slash).DisplayName}】使用" : "此次放弃追击")
                    { WeaponKind = CardKind.QinglongCrescentBlade, WeaponResolutionId = qinglong.ResolutionId, IsWeaponActivated = qinglong.Used },
                ArmorEffectAppliedEvent armor => new(envelope.Sequence, BattleCueKind.Response, armor.TargetSeat,
                    Seats([armor.SourceSeat]), $"{CardCatalog.Get(armor.ArmorCard).DisplayName} · {CardCatalog.Get(armor.IncomingCard).DisplayName}无效", Name(armor.TargetSeat)),
                YizhongNullifiedEvent yizhong => new(envelope.Sequence, BattleCueKind.Response, yizhong.TargetSeat,
                    Seats([yizhong.SourceSeat]), "毅重 · 黑色杀无效", Name(yizhong.TargetSeat)),
                WuyanDamagePreventedEvent wuyan => new(envelope.Sequence, BattleCueKind.Response, wuyan.SkillOwnerSeat,
                    Seats([wuyan.SourceSeat, wuyan.TargetSeat]),
                    $"{SkillName(wuyan.SkillOwnerSeat, wuyan.SkillId)} · 锦囊伤害已防止", Name(wuyan.SkillOwnerSeat)),
                ProgramOptionChosenEvent option => new(envelope.Sequence, BattleCueKind.Response,
                    option.ChooserSeat, [],
                    $"{SkillName(option.OwnerSeat, option.SkillId)} · {option.OptionLabel}", Name(option.ChooserSeat)),
                ProgramCardsRevealedEvent revealed => new(envelope.Sequence, BattleCueKind.Response,
                    revealed.OwnerSeat, Seats([revealed.OwnerSeat]),
                    $"{SkillName(revealed.OwnerSeat, revealed.SkillId)} · 展示{revealed.Cards.Count}张",
                    Name(revealed.OwnerSeat)),
                GudingBladeDamageIncreasedEvent guding => new(envelope.Sequence, BattleCueKind.Response, guding.SourceSeat,
                    Seats([guding.TargetSeat]), "古锭刀 · 伤害+1", Name(guding.SourceSeat)),
                TengjiaFireDamageIncreasedEvent tengjia => new(envelope.Sequence, BattleCueKind.Response, tengjia.TargetSeat,
                    Seats([tengjia.SourceSeat]), "藤甲 · 火焰伤害+1", Name(tengjia.TargetSeat), DamageNature.Fire),
                SilverLionDamageCappedEvent silverLion => new(envelope.Sequence, BattleCueKind.Response, silverLion.TargetSeat,
                    Seats([silverLion.SourceSeat]), "白银狮子 · 伤害改为1", Name(silverLion.TargetSeat)),
                SilverLionRemovedRecoveryEvent silverLion => new(envelope.Sequence, BattleCueKind.ResponseWindow, silverLion.PlayerSeat,
                    Seats([silverLion.PlayerSeat]), "白银狮子 · 移除", Name(silverLion.PlayerSeat),
                    Detail: silverLion.RecoveredAmount > 0 ? "回复体力已结算" : "此次未回复体力"),
                ChunlaoStoredEvent chunlao => new(envelope.Sequence, BattleCueKind.Response,
                    chunlao.OwnerSeat, Seats([chunlao.OwnerSeat]), $"醇醪 · 醇 {chunlao.CardIds.Count}",
                    Name(chunlao.OwnerSeat), Detail: "公开置于武将牌上"),
                ChunlaoRescueEvent chunlao => new(envelope.Sequence, BattleCueKind.ResponseWindow,
                    chunlao.OwnerSeat, Seats([chunlao.VictimSeat]), "醇醪 · 酒救援",
                    Name(chunlao.OwnerSeat), Detail: chunlao.RecoveredHp > 0 ? "回复体力已结算" : "此次未回复体力"),
                ProgramDyingRescueEvent rescue => new(envelope.Sequence, BattleCueKind.ResponseWindow,
                    rescue.OwnerSeat, Seats([rescue.VictimSeat]),
                    $"{SkillName(rescue.OwnerSeat, rescue.SkillId)} · 酒救援",
                    Name(rescue.OwnerSeat), Detail: rescue.RecoveredHp > 0 ? "回复体力已结算" : "此次未回复体力"),
                GongqiResolvedEvent gongqi => new(envelope.Sequence, BattleCueKind.Response,
                    gongqi.OwnerSeat, Seats(gongqi.TargetSeat is { } target ? [target] : [gongqi.OwnerSeat]),
                    "弓骑 · 攻击范围无限", Name(gongqi.OwnerSeat),
                    Detail: gongqi.DiscardedCardId is null ? "未弃置其他角色的牌" : "弃置其他角色一张牌"),
                ProgramAttackRangeAidChoiceResolvedEvent aid => new(envelope.Sequence,
                    BattleCueKind.Response,
                    aid.ResponderSeat, Seats([aid.TargetSeat]),
                    $"{SkillName(aid.OwnerSeat, aid.SkillId)} · 响应",
                    Name(aid.ResponderSeat),
                    Detail: aid.DiscardedWeaponCardId is null ? "令目标摸一张牌" : "弃置一张武器"),
                ProgramDamagePreventedEvent prevented => new(envelope.Sequence,
                    BattleCueKind.Response, prevented.OwnerSeat, Seats([prevented.TargetSeat]),
                    $"{SkillName(prevented.OwnerSeat, prevented.SkillId)} · 防止{prevented.Amount}点伤害",
                    Name(prevented.OwnerSeat)),
                ProgramPhaseScheduledEvent { Started: true } phase => new(envelope.Sequence,
                    BattleCueKind.Turn, phase.OwnerSeat, Seats([phase.OwnerSeat]),
                    $"{SkillName(phase.OwnerSeat, phase.SkillId)} · {ScheduledPhaseName(phase)}",
                    Name(phase.OwnerSeat), Detail: phase.RepeatedPhase is null ? "正常回合流程前" : "结束阶段"),
                ProgramBindingResolvedEvent { Activated: true, Completed: true } program => new(envelope.Sequence,
                    BattleCueKind.Response, program.OwnerSeat, Seats([program.OwnerSeat]),
                    $"{SkillName(program.OwnerSeat, program.SkillId)} · 已发动", Name(program.OwnerSeat)),
                ProgramSkillResolvedEvent { Completed: true } program => new(envelope.Sequence,
                    BattleCueKind.Response, program.OwnerSeat, Seats([program.OwnerSeat]),
                    $"{SkillName(program.OwnerSeat, program.SkillId)} · 已发动", Name(program.OwnerSeat)),
                ProgramViewAsConvertedEvent converted => new(envelope.Sequence, BattleCueKind.Response,
                    converted.OwnerSeat, Seats(converted.TargetSeats),
                    $"{SkillName(converted.OwnerSeat, converted.SkillId)} · {converted.PhysicalCardIds.Count}牌化" +
                    CardCatalog.Get(converted.OutputKind).DisplayName,
                    Name(converted.OwnerSeat),
                    Detail: converted.IsUse ? $"作为【{CardCatalog.Get(converted.OutputKind).DisplayName}】使用" :
                        $"作为【{CardCatalog.Get(converted.OutputKind).DisplayName}】打出"),
                ProgramTurnSkillsGrantedEvent granted => new(envelope.Sequence, BattleCueKind.Response,
                    granted.OwnerSeat, Seats([granted.OwnerSeat]),
                    $"{SkillName(granted.OwnerSeat, granted.SkillId)} · 获得" +
                    string.Join("／", granted.GrantedSkillIds.Select(skillId => SkillName(granted.OwnerSeat, skillId))),
                    Name(granted.OwnerSeat),
                    Detail: "持续至本回合结束"),
                ZhuqueFanConvertedEvent zhuque => new(envelope.Sequence, BattleCueKind.Response, zhuque.SourceSeat,
                    Seats(zhuque.TargetSeats), "朱雀羽扇 · 火杀", Name(zhuque.SourceSeat)),
                JudgmentRequestedEvent judgment => new(envelope.Sequence, BattleCueKind.Judgment, judgment.TargetSeat,
                    Seats([judgment.TargetSeat]), $"{PublicJudgmentName(judgment.Reason, judgment.TargetSeat)} · 判定中", Name(judgment.TargetSeat))
                    { IsInquiry = true, JudgmentStage = JudgmentCueStage.Requested, JudgmentResolutionId = judgment.ResolutionId,
                        JudgmentTitle = PublicJudgmentName(judgment.Reason, judgment.TargetSeat),
                        JudgmentOutcome = judgment.Reason == JudgmentReasons.BaguaDefense ? "发动八卦阵" : null },
                JudgmentReplacementResolvedEvent { Used: true } replacement => new(envelope.Sequence, BattleCueKind.Judgment,
                    replacement.OwnerSeat, Seats([replacement.TargetSeat]),
                    "改判", Name(replacement.OwnerSeat), Detail: "判定牌已替换")
                    { JudgmentStage = JudgmentCueStage.Replaced, JudgmentResolutionId = replacement.JudgmentResolutionId,
                        JudgmentTitle = PublicJudgmentName(replacement.Reason, replacement.TargetSeat), JudgmentOutcome = "判定牌已替换" },
                JudgmentResolvedEvent judgment => ResolvedJudgment(envelope.Sequence, judgment),
                CardActionAcceptedEvent { Action: { Type: CardActionType.Response, EffectiveKind: CardKind.Dodge,
                    PhysicalCards.Count: 0, ConversionChain.Count: 0, RequesterSeat: null } dodge }
                    when dodge.ActorSeat == dodge.ProviderSeat && dodge.ResponderSeat == dodge.ActorSeat &&
                        projectionState.ConsumeBagua(dodge.ActorSeat) =>
                    new(envelope.Sequence, BattleCueKind.Response, dodge.ActorSeat, [], "视为打出闪", Name(dodge.ActorSeat))
                    { CardKind = CardKind.Dodge },
                FactionDefenseResolvedEvent { Succeeded: true, UsedBagua: true, ProviderSeat: { } provider }
                    when projectionState.ConsumeBagua(provider) =>
                    new(envelope.Sequence, BattleCueKind.Response, provider, [], "视为打出闪", Name(provider))
                    { CardKind = CardKind.Dodge },
                LightningResolvedEvent { Hit: false, NextTargetSeat: { } next } lightning
                    when next != lightning.JudgmentTargetSeat && playerView.Players.Any(p => p.Seat == next) =>
                    new(envelope.Sequence, BattleCueKind.LightningTransfer, lightning.JudgmentTargetSeat,
                        Seats([next]), "闪电转移", Name(lightning.JudgmentTargetSeat)) { CardKind = CardKind.Lightning },
                IronChainStateChangedEvent state => new(envelope.Sequence, BattleCueKind.ChainState, state.SourceSeat,
                    Seats([state.TargetSeat]), state.IsChained ? "横置" : "解除连环", Name(state.SourceSeat))
                    { IsChained = state.IsChained },
                CharacterStateChangedEvent state when projectionState.FaceChange(state.Change, envelope.Revision) is { } down =>
                    new(envelope.Sequence, BattleCueKind.FaceState, state.Change.TargetSeat, Seats([state.Change.TargetSeat]),
                        down ? "翻至背面" : "翻回正面", Name(state.Change.TargetSeat)) { IsFaceDown = down },
                ChainedDamagePropagatedEvent chain => new(envelope.Sequence, BattleCueKind.ChainPropagation, chain.SourceSeat,
                    Seats([chain.TargetSeat]), "连环传导", Name(chain.FromSeat), chain.Nature) { OriginSeat = chain.FromSeat },
                DamageAppliedEvent damage when damage.Amount > 0 => new(envelope.Sequence, BattleCueKind.Damage, damage.SourceLess ? -1 : damage.SourceSeat,
                    Seats([damage.TargetSeat]), $"−{damage.Amount}", Name(damage.TargetSeat), damage.Nature)
                    { HpDelta = -damage.Amount, RemainingHp = damage.RemainingHp,
                        SourceCardUseResolutionId = damage.SourceCardUseResolutionId,
                        MaximumHp = playerView.Players.FirstOrDefault(player => player.Seat == damage.TargetSeat)?.MaxHp },
                RecoveryAppliedEvent recovery when recovery.Amount > 0 => new(envelope.Sequence, BattleCueKind.Recovery, recovery.SourceSeat,
                    Seats([recovery.TargetSeat]), $"+{recovery.Amount}", Name(recovery.TargetSeat))
                    { HpDelta = recovery.Amount, RemainingHp = recovery.RemainingHp,
                        MaximumHp = playerView.Players.FirstOrDefault(player => player.Seat == recovery.TargetSeat)?.MaxHp },
                // The public loss fact identifies its recipient, not an attacker
                // or a publicly disclosed skill owner. Do not infer either.
                ProgramSkillHpLostEvent loss when loss.Amount > 0 => new(envelope.Sequence, BattleCueKind.HpLoss, -1,
                    Seats([loss.TargetSeat]), $"−{loss.Amount}", Name(loss.TargetSeat), Detail: "失去体力")
                    { HpDelta = -loss.Amount, RemainingHp = loss.RemainingHp,
                        CompletedCardUseResolutionId = loss.CompletedCardUseResolutionId,
                        MaximumHp = playerView.Players.FirstOrDefault(player => player.Seat == loss.TargetSeat)?.MaxHp },
                TurnStartedEvent turn => new(envelope.Sequence, BattleCueKind.Turn, turn.ActorSeat, [],
                    turn.ActorSeat == playerView.HumanSeat ? "轮 到 你 了" : $"{Name(turn.ActorSeat)}的回合", $"回合 {turn.TurnNumber}")
                    { Counters = turn.Counters },
                PlayerDyingEvent dying => new(envelope.Sequence, BattleCueKind.Dying, dying.VictimSeat, Seats([dying.VictimSeat]), "濒死 · 等待救援", Name(dying.VictimSeat))
                    { LifeResolutionId = dying.ResolutionId },
                DyingResolvedEvent { Survived: true } rescued => new(envelope.Sequence, BattleCueKind.Rescued, rescued.VictimSeat,
                    Seats([rescued.VictimSeat]), "脱离濒死", Name(rescued.VictimSeat))
                    { LifeResolutionId = rescued.ResolutionId },
                PlayerDiedEvent died => new(envelope.Sequence, BattleCueKind.Death, died.VictimSeat, Seats([died.VictimSeat]), died.IsResting ? "休 整" : "阵 亡", Name(died.VictimSeat)),
                _ => null
            };

            if (envelope.Payload is CardUseFinishedEvent finishedUse)
                projectionState.FinishPublicDraftUse(finishedUse.ResolutionId);
            if (draws.TryGetValue(envelope.Sequence, out var draw)) cue = draw;
            if (gifts.TryGetValue(envelope.Sequence, out var gift)) cue = gift;

            // A counterspell may suspend between payment and its chain result. Only the
            // completed response carries the real affected target and resulting state.
            if (envelope.Payload is not (NullificationRespondedEvent or CardRespondedEvent { EffectiveCardKind: CardKind.Nullification }) &&
                cardPlays.TryGetValue(envelope.Sequence, out var cardPlay))
            {
                if (cardPlay.PublicCard is { IsBone: false } played) projectionState.RememberPublicCards([played]);
                cue = cardPlay with { TargetSeats = cue?.TargetSeats ?? cardPlay.TargetSeats };
            }

            var (skillSeat, skillId) = envelope.Payload switch
            {
                ProgramSkillResolvedEvent { Completed: true } e => (e.OwnerSeat, e.SkillId),
                ProgramBindingResolvedEvent { Activated: true, Completed: true } e => (e.OwnerSeat, e.SkillId),
                ProgramJudgmentTriggerResolvedEvent { Activated: true } e => (e.OwnerSeat, e.SkillId),
                ProgramJudgmentReplacementResolvedEvent { Activated: true } e => (e.OwnerSeat, e.SkillId),
                ProgramCardPolicyResolvedEvent { Applied: true } e => (e.OwnerSeat, e.SkillId),
                ProgramCardTriggerResolvedEvent { Activated: true } e => (e.OwnerSeat, e.SkillId),
                ProgramRecoveryPolicyAppliedEvent e => (e.OwnerSeat, e.SkillId),
                ProgramViewAsConvertedEvent e => (e.OwnerSeat, e.SkillId),
                SkillUsageConsumedEvent { Count: > 0 } e => (e.SkillOwnerSeat, e.SkillId),
                SkillAwakenedEvent e => (e.PlayerSeat, e.SkillId),
                _ => (-1, (string?)null)
            };
            var owner = playerView.Players.FirstOrDefault(player => player.Seat == skillSeat);
            var publicSkill = skillId is null || owner is null ? null :
                (owner.IsGeneralPublic ? owner.Skills ?? [] : [])
                .Concat(owner.IsSecondaryGeneralPublic ? owner.SecondarySkills ?? [] : [])
                .FirstOrDefault(skill => skill.ContentId == skillId);
            if (publicSkill is not null)
            {
                var revisionSkill = (envelope.Revision, skillSeat, skillId!);
                var firstInRevision = shownSkills.Add(revisionSkill);
                // Exact program identities preserve separate real activations,
                // even within one command. Unlinked usage groups retain the
                // existing within-revision behavior rather than guessing a frame.
                var identifiedProgram = programIdentities.ContainsKey(envelope.Sequence) &&
                    !unassociatedSkills.Contains(revisionSkill);
                if (identifiedProgram || firstInRevision)
                {
                    cue = new(envelope.Sequence, BattleCueKind.Skill, skillSeat, Seats([skillSeat]),
                        publicSkill.Name, Name(skillSeat), Detail: cue?.Label) { SkillId = skillId };
                    if (!identifiedProgram) unassociatedSkills.Add(revisionSkill);
                }
                else if (cue?.Kind == BattleCueKind.Response && cue.CardKind is null)
                    cue = null;
            }
            else if (skillId is not null)
                cue = null; // An unrevealed general's skill identity is not a presentation cue.
            if (cue is not null) cues.Add(cue with { Revision = envelope.Revision });
        }

        var retainedPrograms = new HashSet<ProgramFeedbackActivation>();
        // A host advancing several AI turns must retain earlier actions and apply its own
        // network limit after selecting publicly visible cues. The desktop draws a short tail.
        var result = (includeWholeBatch ? cues : BoundFeedback(events, cues)).Where(cue => cue.Kind != BattleCueKind.Skill ||
            !programIdentities.TryGetValue(cue.Sequence, out var activation) || retainedPrograms.Add(activation)).ToArray();
        foreach (var cue in result)
            if (cue.Kind == BattleCueKind.Skill && programUsages.TryGetValue(cue.Sequence, out var activation) &&
                !completedPrograms.Contains(activation))
                projectionState.Remember(activation);
        return result;
    }

    private static Dictionary<long, ProgramFeedbackActivation> AssociateProgramUsages(EventEnvelope[] events)
    {
        var pending = new Dictionary<(long Revision, int Seat, string Skill, string Usage), List<long>>();
        var result = new Dictionary<long, ProgramFeedbackActivation>();
        foreach (var envelope in events)
        {
            if (envelope.Payload is SkillUsageConsumedEvent { Count: > 0 } usage)
            {
                var key = (envelope.Revision, usage.SkillOwnerSeat, usage.SkillId, usage.UsageId);
                if (!pending.TryGetValue(key, out var sequences)) pending[key] = sequences = [];
                sequences.Add(envelope.Sequence);
            }
            else if (envelope.Payload is ProgramSkillStartedEvent started)
            {
                // The activation's default usage id is its published activation
                // id. Shared/named usage groups expose no such identity: leave
                // them unlinked. Ambiguous multiple payments are unlinked too.
                var key = (envelope.Revision, started.OwnerSeat, started.SkillId, started.ActivationId);
                if (pending.Remove(key, out var sequences) && sequences.Count == 1)
                    result[sequences[0]] = new(started.FrameId, started.OwnerSeat, started.SkillId, started.ActivationId);
            }
        }
        return result;
    }

    private sealed record PublicDamageOccurrence(long RequestedSequence, DamageRequestedEvent Request,
        long? AppliedSequence = null, long? CompletedSequence = null);

    private static IReadOnlyList<BattleCue> BoundFeedback(EventEnvelope[] events, List<BattleCue> cues)
    {
        // A bulk operation can contain many resolutions under one revision. Keep
        // ordinary history short, while retaining the current eight-seat chain.
        var recent = cues.TakeLast(12).ToArray();
        var latestRelay = recent.LastOrDefault(cue => cue.Kind == BattleCueKind.ChainPropagation);
        if (latestRelay is null) return recent;
        var owner = (ChainedDamagePropagatedEvent)events.Single(envelope => envelope.Sequence == latestRelay.Sequence).Payload;
        var relays = events.Where(envelope => envelope.Payload is ChainedDamagePropagatedEvent chain &&
            chain.ResolutionId == owner.ResolutionId).ToArray();
        var protectedSequences = relays.Select(envelope => envelope.Sequence).ToHashSet();
        foreach (var declaration in events.Where(envelope => envelope.Payload is CardUseDeclaredEvent card &&
            card.ResolutionId == owner.ResolutionId)) protectedSequences.Add(declaration.Sequence);

        // Damage occurrence IDs belong to child frames, rather than the card/
        // program that owns the relay. Associate only published request/result
        // pairs, then close each occurrence at its typed public AfterDamage.
        var occurrences = new List<PublicDamageOccurrence>();
        var pending = new List<int>();
        var pendingById = new Dictionary<long, int>();
        foreach (var envelope in events)
        {
            switch (envelope.Payload)
            {
                case DamageRequestedEvent request:
                    pendingById[request.ResolutionId] = occurrences.Count;
                    pending.Add(occurrences.Count);
                    occurrences.Add(new(envelope.Sequence, request));
                    break;
                case DamageAppliedEvent result:
                    for (var index = pending.Count - 1; index >= 0; index--)
                    {
                        var occurrence = occurrences[pending[index]];
                        if (occurrence.AppliedSequence is not null || occurrence.Request.SourceSeat != result.SourceSeat ||
                            occurrence.Request.TargetSeat != result.TargetSeat || occurrence.Request.Nature != result.Nature ||
                            occurrence.Request.SourceLess != result.SourceLess) continue;
                        occurrences[pending[index]] = occurrence with { AppliedSequence = envelope.Sequence };
                        break;
                    }
                    break;
                case AfterDamageEvent completed when pendingById.Remove(completed.ResolutionId, out var completedIndex):
                    occurrences[completedIndex] = occurrences[completedIndex] with { CompletedSequence = envelope.Sequence };
                    pending.Remove(completedIndex);
                    break;
            }
        }
        static bool Matches(PublicDamageOccurrence occurrence, ChainedDamagePropagatedEvent chain, int target) =>
            occurrence.Request.SourceSeat == chain.SourceSeat && occurrence.Request.TargetSeat == target &&
            occurrence.Request.Nature == chain.Nature;
        var first = (ChainedDamagePropagatedEvent)relays[0].Payload;
        var origin = occurrences.Where(occurrence => occurrence.CompletedSequence is { } completed &&
            completed < relays[0].Sequence && Matches(occurrence, first, first.FromSeat)).MaxBy(occurrence => occurrence.CompletedSequence);
        if (origin?.AppliedSequence is { } originHit) protectedSequences.Add(originHit);
        for (var index = 0; index < relays.Length; index++)
        {
            var relay = relays[index]; var chain = (ChainedDamagePropagatedEvent)relay.Payload;
            var boundary = index + 1 < relays.Length ? relays[index + 1].Sequence : long.MaxValue;
            var completion = events.FirstOrDefault(envelope => envelope.Sequence > relay.Sequence && (envelope.Payload switch
            {
                CardUseFinishedEvent card => card.ResolutionId == owner.ResolutionId,
                ProgramSkillResolvedEvent program => program.FrameId == owner.ResolutionId && program.Completed,
                _ => false
            }));
            if (completion is not null) boundary = Math.Min(boundary, completion.Sequence);
            var recipient = occurrences.FirstOrDefault(occurrence => occurrence.RequestedSequence > relay.Sequence &&
                occurrence.RequestedSequence < boundary && Matches(occurrence, chain, chain.TargetSeat));
            if (recipient?.AppliedSequence is { } recipientHit) protectedSequences.Add(recipientHit);
        }

        // Structure comes first; auxiliary cues occupy the remaining slots.
        // The existing active layer stays capped at 24 and VM history at 32.
        var retained = cues.Where(cue => protectedSequences.Contains(cue.Sequence)).Take(24).Select(cue => cue.Sequence).ToHashSet();
        foreach (var cue in recent.Reverse().Where(cue => !retained.Contains(cue.Sequence)).Take(24 - retained.Count))
            retained.Add(cue.Sequence);
        return cues.Where(cue => retained.Contains(cue.Sequence)).ToArray();
    }

    /// <summary>Committed card faces only; never infer a face from a hidden hand or movement.</summary>
    public static IReadOnlyList<BattleCue> ProjectCardPlays(IEnumerable<EventEnvelope> source, GameSnapshot playerView)
    {
        var events = source.ToArray();
        // A debit follows the declaration. A free attack, a response or a
        // second player using the same kind must not consume this quota.
        var charged = events.Select(e => e.Payload).OfType<CardUseDebitRecordedEvent>()
            .Where(e => e.CardUseFrameId.HasValue && e.Debit.Query == SkillRuleQuery.SlashLimit)
            .Select(e => (e.CardUseFrameId, e.Debit.ActorSeat)).ToHashSet();
        var duelResponses = AssociateDuelResponses(events);
        var convertedResponses = AssociateConvertedResponses(events);
        var responses = events.Where(item => item.Payload is CardRespondedEvent)
            .Select(item => (item.Revision, Card: (CardRespondedEvent)item.Payload))
            .Select(item => (item.Revision, item.Card.ResponderSeat, item.Card.CardId)).ToHashSet();
        var uses = events.Where(item => item.Payload is CardUseDeclaredEvent)
            .Select(item => (item.Revision, Card: (CardUseDeclaredEvent)item.Payload))
            .Select(item => (item.Card.SourceSeat, item.Card.CardId)).ToHashSet();
        var result = new List<BattleCue>();
        foreach (var envelope in events)
        {
            var convertedResponse = convertedResponses.GetValueOrDefault(envelope.Sequence);
            if (convertedResponse.Count > 1 && convertedResponse.First != envelope.Sequence) continue;
            (int? Id, int Seat, CardKind? Kind, bool Use, string? Detail) play = envelope.Payload switch
            {
                CardUseDeclaredEvent use => (use.CardId, use.SourceSeat, use.CardKind, true, null),
                CardRecastEvent recast => (recast.CardId, recast.ActorSeat, recast.CardKind, true, "重铸"),
                CardRespondedEvent response => (response.CardId, response.ResponderSeat, response.EffectiveCardKind, false, null),
                DuelResponseEvent { UsedSlash: true } duel => (duel.SlashCardId, duel.ResponderSeat, duel.ResponseCardKind ?? CardKind.Slash, false, null),
                GroupResponseEvent { UsedResponse: true } group => (group.ResponseCardId, group.ResponderSeat, group.ResponseCardKind ?? group.RequiredCardKind, false, null),
                NullificationRespondedEvent counterspell => (counterspell.NullificationCardId, counterspell.ResponderSeat, CardKind.Nullification, false,
                    counterspell.EffectNullified ? "锦囊暂时失效" : "锦囊恢复生效"),
                // Modern rescues declare an effective Peach/Alcohol use. Retain the fallback
                // for older public events, without showing a converted physical cost as Peach.
                DyingResponseEvent { UsedPeach: true } rescue => (rescue.PeachCardId, rescue.ResponderSeat, CardKind.Peach, true, null),
                DyingResponseEvent { UsedAlcohol: true } rescue => (rescue.AlcoholCardId, rescue.ResponderSeat, CardKind.Alcohol, true, null),
                _ => (null, -1, null, false, null)
            };
            if (play.Id is not { } cardId) continue;
            if (envelope.Payload is not CardRespondedEvent && !play.Use && responses.Contains((envelope.Revision, play.Seat, cardId))) continue;
            if (envelope.Payload is DyingResponseEvent && uses.Contains((play.Seat, cardId))) continue;
            var name = playerView.Players.FirstOrDefault(player => player.Seat == play.Seat)?.GeneralName ?? "武将";
            var publicCard = envelope.Payload switch
            {
                CardUseDeclaredEvent use => use.PublicCard,
                CardRespondedEvent response => response.PublicCard,
                CardRecastEvent recast => recast.PublicCard,
                _ => null
            };
            if (cardId <= 0 || publicCard?.Id != cardId) publicCard = null;
            // Several paid entities form one virtual response, whose face must
            // not inherit an arbitrary material's printed suit and rank.
            if (convertedResponse.Count > 1) publicCard = null;
            var label = play.Kind is { } kind ? CardCatalog.Get(kind).DisplayName : "响应牌";
            if (!play.Use) label = "打出" + label;
            if (envelope.Payload is CardRecastEvent) label = "重铸" + label;
            if (envelope.Payload is NullificationRespondedEvent chainResponse) label += $" · 第 {chainResponse.ChainDepth} 层";
            var duelResponse = duelResponses.GetValueOrDefault(envelope.Sequence);
            var useEvent = envelope.Payload as CardUseDeclaredEvent;
            var counters = useEvent?.Counters;
            if (counters is not null && charged.Contains((useEvent!.ResolutionId, play.Seat)))
                counters = counters with { SlashCount = counters.SlashCount + 1 };
            result.Add(new(envelope.Sequence, play.Use ? BattleCueKind.Card : BattleCueKind.Response,
                play.Seat, [], label, name, Detail: convertedResponse.Count > 1 ? $"{convertedResponse.Count}张牌转化为一张【{CardCatalog.Get(play.Kind!.Value).DisplayName}】" : play.Detail)
                { CardKind = play.Kind, PublicCardId = convertedResponse.Count > 1 ? null : cardId, PublicCard = publicCard, Revision = envelope.Revision,
                    SourceCardUseResolutionId = useEvent?.ResolutionId, Counters = counters,
                    ResponseResolutionId = duelResponse?.ResolutionId, DuelOpponentSeat = duelResponse?.OpponentSeat,
                    IsUseCompletion = envelope.Payload is DyingResponseEvent });
        }
        return result;
    }

    private static Dictionary<long, (long First, int Count)> AssociateConvertedResponses(EventEnvelope[] events)
    {
        var result = new Dictionary<long, (long First, int Count)>();
        foreach (var envelope in events)
        {
            if (envelope.Payload is not ProgramViewAsConvertedEvent { IsUse: false, PhysicalCardIds.Count: > 1 } conversion) continue;
            var ids = conversion.PhysicalCardIds.ToHashSet();
            var materials = events.Where(item => item.Revision == envelope.Revision && item.Sequence < envelope.Sequence &&
                !result.ContainsKey(item.Sequence) && item.Payload is CardRespondedEvent response &&
                response.ResponderSeat == conversion.OwnerSeat && response.EffectiveCardKind == conversion.OutputKind &&
                ids.Contains(response.CardId)).TakeLast(ids.Count).ToArray();
            if (materials.Length != ids.Count || !ids.SetEquals(materials.Select(item => ((CardRespondedEvent)item.Payload).CardId))) continue;
            foreach (var material in materials) result[material.Sequence] = (materials[0].Sequence, ids.Count);
        }
        return result;
    }

    private sealed record PublicDuelResponse(long ResolutionId, int OpponentSeat);

    private static Dictionary<long, PublicDuelResponse> AssociateDuelResponses(EventEnvelope[] events)
    {
        var played = events.Where(envelope => envelope.Payload is CardRespondedEvent)
            .ToLookup(envelope => (envelope.Revision, ((CardRespondedEvent)envelope.Payload).ResponderSeat,
                ((CardRespondedEvent)envelope.Payload).CardId));
        var result = new Dictionary<long, PublicDuelResponse>();
        foreach (var group in events.Where(envelope => envelope.Payload is DuelResponseEvent { UsedSlash: true, SlashCardId: not null })
            .GroupBy(envelope => (envelope.Revision, ((DuelResponseEvent)envelope.Payload).ResponderSeat,
                ((DuelResponseEvent)envelope.Payload).SlashCardId!.Value)))
        {
            // Both facts name the same paid entity in the same commit. Leave
            // ambiguous recycled/virtual entities unlinked rather than guessing.
            var matching = played[group.Key];
            if (group.Count() != 1 || matching.Count() != 1) continue;
            var duel = group.Single();
            var play = matching.Single();
            var response = (CardRespondedEvent)play.Payload;
            if (play.Sequence >= duel.Sequence || response.EffectiveCardKind != CardKind.Slash ||
                response.SourceSeat < 0 || response.SourceSeat == response.ResponderSeat) continue;
            result[play.Sequence] = new(((DuelResponseEvent)duel.Payload).ResolutionId, response.SourceSeat);
        }
        return result;
    }


    private static string ResponseProgressDetail(RequiredResponseProgressEvent progress)
    {
        var cardName = CardCatalog.Get(progress.RequiredCardKind).DisplayName;
        if (progress.ResponseCount <= 0 || progress.RequiredResponseCount <= 0 || progress.ResponseCount > progress.RequiredResponseCount)
            return $"已打出【{cardName}】";
        return progress.ResponseCount < progress.RequiredResponseCount
            ? $"仍需 {progress.RequiredResponseCount - progress.ResponseCount} 张【{cardName}】"
            : $"所需【{cardName}】已打齐";
    }

    private static string ScheduledPhaseName(ProgramPhaseScheduledEvent phase) => phase.RepeatedPhase switch
    {
        ActualDiscardRecoveryPhaseKind.Judgment => "补行判定阶段",
        not null => $"补行{PhaseName(phase.Phase)}阶段",
        _ => $"额外{PhaseName(phase.Phase)}阶段"
    };

    private static string PhaseName(TurnPhase phase) => phase switch
    {
        TurnPhase.Draw => "摸牌",
        TurnPhase.Play => "出牌",
        TurnPhase.Discard => "弃牌",
        TurnPhase.Finished => "结束",
        _ => phase.ToString()
    };

    private static string JudgmentName(string reason) => reason switch
    {
        JudgmentReasons.BaguaDefense => "八卦阵",
        JudgmentReasons.Ganglie => "刚烈",
        JudgmentReasons.Leiji or "skill.classic.leiji" or "skill.national.leiji" or "skill.boundary.leiji" => "雷击",
        JudgmentReasons.Luoshen => "洛神",
        JudgmentReasons.Tieqi or "skill.slash-response-judgment" => "铁骑",
        JudgmentReasons.Indulgence => "乐不思蜀",
        JudgmentReasons.SupplyShortage => "兵粮寸断",
        JudgmentReasons.Lightning => "闪电",
        _ => "判定"
    };

    private static CardSnapshot? JudgmentResultCard(JudgmentResolvedEvent judgment)
    {
        if (judgment.CardId is not > 0 || judgment.CardKind is not { } kind ||
            judgment.Suit is not { } suit || judgment.Rank is not { } rank) return null;
        // The event supplies this judgment's public suit, including effective
        // suit changes. Never recover a printed face from a later player view.
        var card = new Card(judgment.CardId.Value, judgment.EffectiveCardKind ?? kind, suit, rank);
        return new(card.Id, card.Kind, card.Suit, card.Rank, card.DisplayName, card.RankText);
    }

    private static string JudgmentCard(Suit? suit, int? rank)
    {
        if (suit is null || rank is null) return "牌堆耗尽";
        var glyph = suit switch { Suit.Heart => "♥", Suit.Diamond => "♦", Suit.Club => "♣", Suit.Spade => "♠", _ => "?" };
        var rankText = rank switch { 1 => "A", 11 => "J", 12 => "Q", 13 => "K", _ => rank.Value.ToString() };
        return $"{glyph}{rankText}";
    }

    private static string JudgmentOutcome(JudgmentResolvedEvent judgment)
    {
        if (judgment.CardId is null) return "没有可用的判定牌";
        return judgment.Reason switch
        {
            JudgmentReasons.BaguaDefense => judgment.Succeeded ? "红色 · 判定成功" : "黑色 · 判定失败",
            JudgmentReasons.Indulgence => judgment.Succeeded ? "红桃 · 不跳过出牌阶段" : "非红桃 · 跳过出牌阶段",
            JudgmentReasons.SupplyShortage => judgment.Succeeded ? "梅花 · 不跳过摸牌阶段" : "非梅花 · 跳过摸牌阶段",
            JudgmentReasons.Lightning => judgment.Succeeded ? "黑桃 2–9 · 命中" : "未命中",
            JudgmentReasons.Luoshen => judgment.Suit switch
            {
                Suit.Spade or Suit.Club => "黑色 · 可继续判定",
                Suit.Heart or Suit.Diamond => "红色 · 结束",
                _ => "判定花色已确定"
            },
            // Standard and classic Ganglie share this reason but use different
            // suit conditions; the generic red-suit boolean is not their result.
            JudgmentReasons.Ganglie => "判定花色已确定",
            JudgmentReasons.Tieqi or "skill.slash-response-judgment" => judgment.Suit switch
            {
                Suit.Heart or Suit.Diamond => "红色 · 目标不能使用闪",
                Suit.Spade or Suit.Club => "黑色 · 可正常响应",
                _ => "判定花色已确定"
            },
            // These skills can still expose decisions or a separate damage
            // window after judging. Their HP results belong to later facts.
            JudgmentReasons.Leiji or "skill.classic.leiji" or "skill.national.leiji" or "skill.boundary.leiji" => "判定花色已确定",
            _ => "判定花色已确定"
        };
    }
}
