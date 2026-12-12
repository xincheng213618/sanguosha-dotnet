using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record MaterialUseEntry(int CardId, CardLocation Source, long Entry);
internal sealed record MaterialUseOrigin(long FrameId, int InstructionIndex, CardConversionSource Source,
    string GameplayHash, MaterialUseEntry Material, long UseId, long ActionId);
internal sealed record MaterialUseOfferState(int InstructionIndex, IReadOnlyList<MaterialUseEntry> Entries,
    bool ForbidResponses, bool CanDecline, MaterialUseEntry? Selected = null, MaterialUseOrigin? Issued = null,
    bool AwaitingAttackCleanup = false);

public sealed partial record ProgramSkillFrame
{
    internal MaterialUseOfferState? MaterialUseOffer { get; init; }
}

public sealed partial record CardUseFrame
{
    internal MaterialUseOrigin? MaterialUse { get; init; }
}

internal interface IMaterialUseOffer : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Offer(ProgramSkillFrame frame, IReadOnlyList<MaterialUseEntry> entries,
        bool forbidResponses, bool canDecline = true);
    PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame);
}

internal interface IMaterialUseQueries : IProgramSelectionQuery
{
    Card? Find(int actor, int? cardId);
    bool HasHandUse(int actor);
    IReadOnlyList<MaterialUseEntry> HandEntries(int actor);
    IEnumerable<LegalAction> Actions(CharacterState actor, Card card);
}

// Only this one physical entry is playable. It never joins the actor's ordinary
// hand or conversion pool, even during the native executor's second legality check.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class MaterialUseQueries(IProgramRuntimeFrames frames, ICardZoneQueries zones,
    ICardZoneEntryQueries entries, IMatchParticipantStateAccess players, CoreNativeLegalActionsEntries legal)
    : IMaterialUseQueries
{
    // A synchronous preview has no accepting frame yet. Scope the native legality
    // query to this exact hand entry and release it before offering activation.
    private MaterialUseEntry? _preview;

    public IReadOnlyList<MaterialUseEntry> HandEntries(int actor)
    {
        var hand = CardLocation.Hand(actor);
        return zones.CardsAt(hand).Select(card => new MaterialUseEntry(card.Id, hand,
            entries.CurrentEntry(hand, card.Id) ?? throw new InvalidOperationException("Missing hand entry."))).ToArray();
    }

    public bool HasHandUse(int actor)
    {
        var previous = _preview;
        try
        {
            foreach (var entry in HandEntries(actor))
            {
                _preview = entry;
                if (Find(actor, entry.CardId) is { } card && Actions(players.At(actor), card).Any()) return true;
            }
            return false;
        }
        finally { _preview = previous; }
    }

    public IEnumerable<LegalAction> Actions(CharacterState actor, Card card) =>
        legal.BuildLegalActionsCore(actor, false, card.Id, card).Where(action =>
            action.CardId == card.Id && action.ConversionSource is null &&
            action.AdditionalConversionSources is not { Count: > 0 } &&
            action.Kind is not (LegalActionKind.Recast or LegalActionKind.UseProgramSkill or
                LegalActionKind.UseEquipmentEffect or LegalActionKind.RevealGeneral or LegalActionKind.EndPlay) &&
            (action.PlayedCardKind is not { } kind || kind == card.Kind ||
                card.Kind == CardKind.Slash && kind == CardKind.FireSlash));

    public Card? Find(int actor, int? cardId)
    {
        if (cardId is not > 0) return null;
        MaterialUseEntry? entry = _preview is { } preview && preview.Source.OwnerSeat == actor && preview.CardId == cardId
            ? preview : frames.Top switch
        {
            ProgramSkillFrame { MaterialUseOffer: { Issued: null } offer } parent
                when parent.OwnerSeat == actor && parent.InstructionIndex == offer.InstructionIndex =>
                offer.Selected ?? offer.Entries.FirstOrDefault(e => e.CardId == cardId),
            CardUseFrame { MaterialUse: { } origin } use when origin.Source.OwnerSeat == actor &&
                origin.UseId == use.Id && frames.ParentOf(use.Id) is ProgramSkillFrame parent &&
                parent.Id == origin.FrameId && parent.MaterialUseOffer?.Issued == origin => origin.Material,
            _ => null
        };
        if (entry is null || entry.CardId != cardId ||
            entries.CurrentEntry(entry.Source, entry.CardId) != entry.Entry) return null;
        return zones.CardsAt(entry.Source).Single(card => card.Id == entry.CardId);
    }

    [ProgramTargetRule(ProgramTargetRulePoint.SlashQuotaAfterLimit, 924561)]
    internal bool ExemptsQuota(ProgramSlashQuotaQuery query) => query.Source is null &&
        query.PhysicalCardIds is not { Count: > 1 } &&
        Find(query.Actor.Seat, query.PhysicalCardIds is [var id] ? id : query.PhysicalCard?.Id) is not null;

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeAlcoholDebit, 924561)]
    internal bool ExemptsAlcoholDebit(long useId, int actorSeat) =>
        frames.Find(useId) is CardUseFrame { MaterialUse: { } origin } &&
        origin.UseId == useId && origin.Source.OwnerSeat == actorSeat;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class MaterialUseOffers(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IProgramTurnQueries turns, IMatchParticipantStateAccess players,
    IMaterialUseQueries materials, INativeCursorSuspensions cursors,
    CoreNativeActionDispatchEntries dispatch, CoreGameEngineCardUseLifecycleEntries uses,
    ICoreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess phase, ICoreAiBrainsAiBrainsAccess brains,
    DeferredRuntime<CorePlayerViewProjectionRuntime> views) : IMaterialUseOffer
{
    private const int Order = 924561;
    private const string Use = "material-use", Skip = "material-use-skip";

    public SkillProgramStepOutcome Offer(ProgramSkillFrame frame, IReadOnlyList<MaterialUseEntry> entries,
        bool forbidResponses, bool canDecline = true)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || prompts.Current is not null || frame.MaterialUseOffer is not null ||
            entries.Any(e => e.CardId <= 0 || e.Entry < 0 || e.Source.Zone is not (CardZoneKind.DrawPile or CardZoneKind.Hand)) ||
            entries.DistinctBy(e => e.CardId).Count() != entries.Count)
            throw new InvalidOperationException("An optional use needs distinct physical entries on its active program.");
        if (entries.Count == 0 || !players.At(frame.OwnerSeat).IsAlive) return SkillProgramStepOutcome.Continue;
        var state = new MaterialUseOfferState(frame.InstructionIndex, Array.AsReadOnly(entries.ToArray()), forbidResponses, canDecline);
        frames.ReplaceTop(frame = frame with { MaterialUseOffer = state });
        var options = Options(frame, state);
        if (options.Count == 0)
        {
            frames.ReplaceTop(frame with { MaterialUseOffer = null });
            return SkillProgramStepOutcome.Continue;
        }

        var skill = content.Skill(frame.SkillId);
        var choices = options.Select(option => option.Choice).ToList();
        if (canDecline) choices.Add(Decline(frame));
        var message = canDecline ? $"【{skill.Name}】你可以使用其中一张牌。" : $"【{skill.Name}】请选择一张牌使用。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message,
            choices.SelectMany(c => c.Cards).Distinct().ToArray(), choices.SelectMany(c => c.Targets).Distinct().ToArray(),
            frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices.ToArray(),
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private sealed record Option(MaterialUseEntry Material, LegalAction Action, PromptChoice Choice);

    private List<Option> Options(ProgramSkillFrame frame, MaterialUseOfferState state)
    {
        var result = new List<Option>();
        var actor = players.At(frame.OwnerSeat);
        foreach (var entry in state.Entries)
        {
            if (materials.Find(actor.Seat, entry.CardId) is not { } card) continue;
            foreach (var action in materials.Actions(actor, card))
            {
                var choice = new PromptChoice(new(FormattableString.Invariant($"{Use}.{frame.Id}.{frame.InstructionIndex}.{result.Count}.{card.Id}")),
                    $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText} · {action.Description}",
                    [card.Id], action.TargetSeats,
                    new Dictionary<string, string> { ["program-action"] = Use });
                result.Add(new(entry, action, choice));
            }
        }
        return result;
    }

    private static PromptChoice Decline(ProgramSkillFrame frame) =>
        new(new(FormattableString.Invariant($"{Skip}.{frame.Id}.{frame.InstructionIndex}")), "放弃", [], [],
            new Dictionary<string, string> { ["program-action"] = Skip });

    public PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        var view = views.Value.CreateSnapshot(frame.OwnerSeat);
        var damage = new SkillProgramAiHint(0, 0, 0, 0, 0, 0, false, false) { TargetDamage = 1 };
        double Score(Option option) => option.Action.Kind switch
        {
            LegalActionKind.Peach or LegalActionKind.DrawTwo => 10,
            LegalActionKind.Equip => 3,
            LegalActionKind.Lightning => -1,
            _ when option.Action.TargetSeats.Count == 0 => 1,
            _ => option.Action.TargetSeats.Sum(seat => brains._aiBrains[frame.OwnerSeat].ScoreProgramTarget(view, seat, damage))
        };
        var state = frame.MaterialUseOffer!;
        var best = Options(frame, state).OrderByDescending(Score).First();
        var id = !state.CanDecline || Score(best) > 0 ? best.Choice.Id : Decline(frame).Id;
        return decision.Choices.Single(c => c.Id == id);
    }

    [ProgramAnswer(Use, Skip)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MaterialUseOffer: { Selected: null, Issued: null } state } frame ||
            frame.InstructionIndex != state.InstructionIndex || !players.At(frame.OwnerSeat).IsAlive ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || prompt.SkillPrompt?.SkillId != frame.SkillId)
            throw new InvalidOperationException("The material choice lost its original issuer.");
        if (state.CanDecline && supplied.Id == Decline(frame).Id && supplied.Cards.Count == 0 && supplied.Targets.Count == 0)
        {
            prompts.Clear();
            frames.ReplaceTop(frame with { MaterialUseOffer = null });
            frames.AdvanceProgram(frame.Id);
            return;
        }
        var option = Options(frame, state).SingleOrDefault(o => o.Choice.Id == supplied.Id);
        if (option is null || !option.Choice.Cards.SequenceEqual(supplied.Cards) ||
            !option.Choice.Targets.SequenceEqual(supplied.Targets))
            throw new InvalidOperationException("The selected original card or target is no longer available.");
        prompts.Clear();
        frames.ReplaceTop(frame with { MaterialUseOffer = state with { Selected = option.Material } });
        // A nested attack must never deactivate the damage producer or resume
        // an earlier Duel/group/Nullification before its own native return.
        for (var ancestor = frames.ParentOf(frame.Id); ancestor is not null; ancestor = frames.ParentOf(ancestor.Id))
        {
            var scope = ancestor switch
            {
                CardUseFrame or ProgramSkillFrame or JudgmentFrame => NativeCursorScope.AttackAndContinuations,
                NullificationWindowFrame => NativeCursorScope.Nullification,
                DyingFrame => NativeCursorScope.Dying,
                _ => NativeCursorScope.None
            };
            if (scope != NativeCursorScope.None && !cursors.IsSuspended(ancestor.Id, scope))
                cursors.Suspend(ancestor.Id, frame.Id, scope);
        }
        dispatch.ExecuteAction(players.At(frame.OwnerSeat), option.Action);
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Bind(CardUseDeclaredEvent declared)
    {
        if (frames.ParentOf(declared.ResolutionId) is not ProgramSkillFrame
            { MaterialUseOffer: { Selected: { } entry, Issued: null } state } parent) return;
        if (frames.Top is not CardUseFrame { Action: { Type: CardActionType.Use } action } use ||
            use.Id != declared.ResolutionId || parent.InstructionIndex != state.InstructionIndex ||
            use.CardId != entry.CardId || declared.SourceSeat != parent.OwnerSeat || action.ActorSeat != parent.OwnerSeat ||
            action.ProviderSeat != (entry.Source.OwnerSeat ?? parent.OwnerSeat) ||
            action.PhysicalCards is not [var cost] || cost.CardId != entry.CardId || cost.From != entry.Source ||
            use.PhysicalCardIds is not [var id] || id != entry.CardId)
            throw new InvalidOperationException("The authorized use changed its actor, payment or source zone.");
        var source = new CardConversionSource(parent.SkillId, parent.TriggerId ?? parent.ActivationId,
            parent.OwnerSeat, parent.SkillInstanceId);
        var origin = new MaterialUseOrigin(parent.Id, parent.InstructionIndex, source, parent.GameplayHash,
            entry, use.Id, action.ActionId);
        frames.Replace(parent.Id, parent with { MaterialUseOffer = state with { Issued = origin } });
        uses.UpdateLifecycleCardUse(use.Id, current => current with { MaterialUse = origin, UnlimitedUse = true });
        if (state.ForbidResponses)
            uses.IssueNoResponsePolicy(new(action.ActionId, use.Id, source, turns.TurnNumber, phase._cardUseDebitPhaseInstanceId));
    }

    [NativeUseValidation(Order)]
    internal void Validate(CardUseFrame use)
    {
        if (use.MaterialUse is not { } origin) return;
        if (use.Step != ResolutionFrameStep.Completed || use.Id != origin.UseId || use.Action?.ActionId != origin.ActionId ||
            use.CardId != origin.Material.CardId || frames.ParentOf(use.Id) is not ProgramSkillFrame parent ||
            parent.Id != origin.FrameId || parent.MaterialUseOffer?.Issued != origin ||
            parent.InstructionIndex != origin.InstructionIndex || parent.GameplayHash != origin.GameplayHash ||
            parent.SkillInstanceId != origin.Source.SkillInstanceId || parent.OwnerSeat != origin.Source.OwnerSeat)
            throw new InvalidOperationException("The physical use lost its exact original instruction.");
    }

    [NativeUseReturn(Order)]
    internal bool ReturnUse(CardUseFrame use)
    {
        if (use.MaterialUse is not { } origin) return false;
        if (frames.Top is not ProgramSkillFrame { MaterialUseOffer: { AwaitingAttackCleanup: false } state } parent ||
            parent.Id != origin.FrameId || state.Issued != origin || origin.UseId != use.Id)
            throw new InvalidOperationException("An optional material cannot return to a different issuer.");
        if (use.CardAttack is { Active: true })
            frames.ReplaceTop(parent with { MaterialUseOffer = state with { AwaitingAttackCleanup = true } });
        else Complete(parent);
        return true;
    }

    [NativeAttackReturn(NativeAttackReturnPhase.AfterCleanup, Order)]
    internal bool ReturnAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not ProgramSkillFrame { MaterialUseOffer: { AwaitingAttackCleanup: true, Issued: { } origin } } parent ||
            origin.UseId != completion.ResolutionId || parent.Id != origin.FrameId) return false;
        Complete(parent);
        return true;
    }

    private void Complete(ProgramSkillFrame parent)
    {
        cursors.Release(parent.Id);
        frames.ReplaceTop(parent with { MaterialUseOffer = null });
        frames.AdvanceProgram(parent.Id);
    }
}
