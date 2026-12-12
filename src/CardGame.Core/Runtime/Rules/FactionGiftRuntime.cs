using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class CollectFactionGiftsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CollectFactionGifts;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Activated: ProgramTrackedFact.NativeGive);

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "providerFactionId", "requiredKind", "excludeFromAllHandSkill");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0,
            reader.Condition(), providerFactionId: reader.RequiredIdentifier("providerFactionId"),
            outputKind: reader.RequiredEnum<CardKind>("requiredKind"),
            skillIds: reader.OptionalIdentifier("excludeFromAllHandSkill") is { } id ? [id] : []);
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry()];

    internal static void ValidatePrograms(IReadOnlyDictionary<string, SkillProgram> programs)
    {
        foreach (var activation in programs.Values.SelectMany(program => program.Activations))
        foreach (var effect in activation.Effects.Where(effect => effect.Op == SkillProgramEffectOp.CollectFactionGifts))
        {
            if (activation is not { MaxCards: 0, MaxTargets: 0, Condition.Kind: SkillProgramConditionKind.ClassicIdentityMode,
                    Effects.Count: 1 } ||
                effect.SkillIds is [var id] && (!programs.TryGetValue(id, out var excluded) ||
                !excluded.Activations.Any(binding => binding.Effects.Any(op => op.Op == SkillProgramEffectOp.UseAllHandCardsAsOrdinaryTrick))))
                throw new InvalidOperationException($"Invalid faction gift activation or all-hand exclusion in {activation.Id}.");
        }
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IFactionGiftCollection>().Begin(frame, effect);
}

internal interface IFactionGiftCollection : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, SkillProgramEffect effect);
}

public enum FactionGiftStage { Offer, GiftChildren, Reward, Drawing, DrawChildren }

public sealed record FactionGiftCollection(IReadOnlyList<int> Providers, IReadOnlyList<int> Donors,
    int Cursor = 0, FactionGiftStage Stage = FactionGiftStage.Offer);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FactionGiftCollection? FactionGifts { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class FactionGiftRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IProgramDrawFacts facts, ICardZoneQueries zones,
    IKernelContentRegistryAccess content, ICoreMatchOutcomeWinnerAccess outcome, CoreGameEngineTableOrderEntries table,
    INativeGivenCardOperations gifts, ICardMovementHistoryQueries movements, CoreGameEngineProgramAtomicCardMovesEntries moves,
    IProgramOperationDraws draws, IProgramChildWindows children) : IFactionGiftCollection
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.CollectFactionGifts;
    private const int Order = 924241;
    private const string Action = "collect-faction-gifts";

    private bool Eligible(int owner, int seat, SkillProgramEffect effect) =>
        seat != owner && participants.At(seat).IsAlive && facts.EffectiveFaction(seat) == effect.ProviderFactionId;

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, Order, Operation)]
    internal bool CanStart(ProgramActivationLegalityContext context) =>
        context.Owner.Role == Role.Lord && context.Features.Single(Operation) is { } effect &&
        participants.Players.Any(player => Eligible(context.OwnerSeat, player.Seat, effect));

    private SkillProgramEffect Instruction(ProgramSkillFrame frame)
    {
        var program = content._contentRegistry.GetSkill(frame.SkillId).Program!;
        if (frame.TriggerId is not null || frame.InstructionIndex != 1 || frame.GameplayHash != program.GameplayHash ||
            ProgramInstructionResolver.Default.Resolve(frame, program).GetPausedInstruction(frame.InstructionIndex).Effect
                is not { Op: Operation } effect)
            throw new InvalidOperationException("Faction gifts lost the original activation.");
        return effect;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.FactionGifts is not null || Instruction(frame) != effect ||
            frame.SelectedCardIds.Count != 0 || frame.SelectedTargetSeats.Count != 0 || participants.At(frame.OwnerSeat).Role != Role.Lord)
            throw new InvalidOperationException("Faction gifts require a lord's original empty selection.");

        var providers = participants.Players.Select(player => player.Seat).Where(seat => Eligible(frame.OwnerSeat, seat, effect))
            .OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray();
        frames.ReplaceTop(frame with { FactionGifts = new(Array.AsReadOnly(providers), []) });
        Resume(frame.Id);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { FactionGifts: { } state } frame || frame.Id != id)
            return false;
        var effect = Instruction(frame);
        if (state.Stage is FactionGiftStage.GiftChildren or FactionGiftStage.DrawChildren)
        {
            if (frame.PendingMovementContinuation is null)
                throw new InvalidOperationException("The faction gift settlement lost its movement continuation.");
            if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
            frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
            state = state with { Cursor = state.Cursor + 1, Stage = state.Stage == FactionGiftStage.GiftChildren
                ? FactionGiftStage.Offer : FactionGiftStage.Drawing };
        }

        if (outcome._winner == Winner.None && state.Stage == FactionGiftStage.Drawing)
        {
            while (state.Cursor < state.Donors.Count && !participants.At(state.Donors[state.Cursor]).IsAlive)
                state = state with { Cursor = state.Cursor + 1 };
            if (state.Cursor < state.Donors.Count)
            {
                frames.ReplaceTop(frame = frame with { FactionGifts = state });
                draws.BeginOperationProgramDraw(frame, state.Donors[state.Cursor], 1, new($"skill-program.{frame.SkillId}.reward"));
                return true;
            }
        }
        else if (outcome._winner == Winner.None && participants.At(frame.OwnerSeat).IsAlive)
        {
            while (state.Cursor < state.Providers.Count)
            {
                var provider = state.Providers[state.Cursor];
                if (Eligible(frame.OwnerSeat, provider, effect) && Choices(state, frame.Id, effect) is { Length: > 1 } choices)
                {
                    Publish(frame, state, effect, provider, choices);
                    return true;
                }
                state = state with { Cursor = state.Cursor + 1 };
            }
            if (state.Donors.Any(seat => participants.At(seat).IsAlive))
            {
                state = state with { Stage = FactionGiftStage.Reward };
                Publish(frame, state, effect, frame.OwnerSeat, Choices(state, frame.Id, effect));
                return true;
            }
        }
        frames.ReplaceTop(frame with { FactionGifts = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnMovement(ProgramSkillFrame frame) =>
        frame.FactionGifts?.Stage is FactionGiftStage.GiftChildren or FactionGiftStage.DrawChildren && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepIssuedCollection(ProgramSkillFrame frame) => frame.FactionGifts is not null;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainPayments(ProgramSkillFrame frame) =>
        frame.FactionGifts?.Stage is FactionGiftStage.GiftChildren or FactionGiftStage.Drawing or FactionGiftStage.DrawChildren;

    private void Publish(ProgramSkillFrame frame, FactionGiftCollection state, SkillProgramEffect effect, int actor,
        PromptChoice[] choices)
    {
        frames.ReplaceTop(frame with { FactionGifts = state });
        var skill = content._contentRegistry.GetSkill(frame.SkillId);
        var message = state.Stage == FactionGiftStage.Reward ? "是否令所有交牌的角色各摸一张牌？" :
            $"是否交给{participants.At(frame.OwnerSeat).Name}一张【{CardCatalog.Get(effect.OutputKind!.Value).DisplayName}】？";
        prompts.Set(new(DecisionKind.ProgramTrigger, actor, message, choices.SelectMany(choice => choice.Cards).ToArray(),
            [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description), Choices = choices
        }, participants.At(actor).IsHuman);
    }

    private PromptChoice[] Choices(FactionGiftCollection state, long frameId, SkillProgramEffect effect)
    {
        PromptChoice Choice(string option, string label, params int[] ids) =>
            new(new(FormattableString.Invariant($"{Action}.{frameId}.{state.Cursor}.{option}.{ids.FirstOrDefault()}")),
                label, ids, [], new Dictionary<string, string> { ["program-action"] = Action, ["option"] = option });
        var decline = Choice("decline", "放弃");
        if (state.Stage == FactionGiftStage.Reward)
            return [Choice("draw", "令交牌的角色各摸一张牌"), decline];
        return zones.CardsAt(CardLocation.Hand(state.Providers[state.Cursor]))
            .Where(card => effect.OutputKind == CardKind.Slash ? CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind)
                : card.Kind == effect.OutputKind).OrderBy(card => card.Id)
            .Select(card => Choice("give", $"交给【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}", card.Id)).Append(decline).ToArray();
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame) =>
        decision.PlayerSeat == frame.OwnerSeat || participants.At(decision.PlayerSeat).Role == Role.Loyalist
            ? decision.Choices[0] : decision.Choices.Single(choice => choice.Parameters["option"] == "decline");

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame { FactionGifts: { } state } frame ||
            state.Stage is not (FactionGiftStage.Offer or FactionGiftStage.Reward) ||
            !participants.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("Faction gifts require an open decision.");
        var effect = Instruction(frame);
        var reward = state.Stage == FactionGiftStage.Reward;
        var actor = reward ? frame.OwnerSeat : state.Providers[state.Cursor];
        if (prompts.Current?.PlayerSeat != actor || !reward && !Eligible(frame.OwnerSeat, actor, effect) ||
            Choices(state, frame.Id, effect).SingleOrDefault(item => item.Id == choice.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(choice.Cards) || choice.Targets.Count != 0)
            throw new InvalidOperationException("Faction gifts require the original actor and a current matching hand card.");
        prompts.Clear();
        if (reward)
        {
            if (accepted.Parameters["option"] == "decline")
            {
                frames.ReplaceTop(frame with { FactionGifts = null });
                frames.AdvanceProgram(frame.Id);
                return;
            }
            frames.ReplaceTop(frame with { FactionGifts = state with { Stage = FactionGiftStage.Drawing, Cursor = 0 } });
        }
        else if (accepted.Cards is [var cardId])
            Give(frame, state, actor, cardId, effect);
        else
            frames.ReplaceTop(frame with { FactionGifts = state with { Cursor = state.Cursor + 1 } });
        Resume(frame.Id);
    }

    private void Give(ProgramSkillFrame frame, FactionGiftCollection state, int provider, int cardId, SkillProgramEffect effect)
    {
        var destination = CardLocation.Hand(frame.OwnerSeat);
        var before = movements.Last()?.Sequence ?? 0;
        moves.MoveProgramCardsFromMultipleSources([cardId], destination, new($"skill-program.{frame.SkillId}.gift"),
            disclosure: CardMovementDisclosure.FaceDown, producerFrameId: frame.Id,
            afterRequestSettled: gifts.RequestCompletion(frame.Id, provider, frame.OwnerSeat, [cardId], before, settled =>
            {
                var live = frames.ActiveProgram(frame.Id);
                var delivered = settled.Movements is [var movement] && movement.From == CardLocation.Hand(provider) &&
                    movement.To == destination;
                frames.Replace(live.Id, live with
                {
                    PendingMovementContinuation = new(provider, 0, null),
                    FactionGifts = state with { Stage = FactionGiftStage.GiftChildren,
                        Donors = delivered ? Array.AsReadOnly(state.Donors.Append(provider).ToArray()) : state.Donors }
                });
            }, effect.SkillIds.SingleOrDefault()));
    }

    [ProgramNativeDrawReturn(Operation)]
    internal void ReturnDraw(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        if (frame.FactionGifts is not { Stage: FactionGiftStage.Drawing } state || frame.NativeDraw is not null ||
            draw.RecipientSeat != state.Donors[state.Cursor] || draw.RequestedCount != 1 ||
            frame.NativeOperationDrawReturns.LastOrDefault() is not { Operation: Operation } paid ||
            paid.InstructionIndex != frame.InstructionIndex || paid.Outcome != draw)
            throw new InvalidOperationException("Faction gifts require the current donor's issued draw.");
        frames.ReplaceTop(frame with { FactionGifts = state with { Stage = FactionGiftStage.DrawChildren },
            PendingMovementContinuation = new(draw.RecipientSeat, 0, null) });
        Resume(frame.Id);
    }
}
