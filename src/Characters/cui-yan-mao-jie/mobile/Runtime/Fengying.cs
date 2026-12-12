using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record FengyingResolution(int Recipient, IReadOnlyList<int> Actors, int Cursor,
    IReadOnlyList<NativeHandDrawTwoMaterial> Offered);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FengyingResolution? Fengying { get; init; }
}

internal sealed class ResolveFengyingDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveFengying;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IFengying>().Begin(frame);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.EstimateFengying());
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new RequireSelectedTargetKind(SkillProgramTargetKind.AnyLiving)];

    [ProgramCatalogValidation(924335)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != FengyingRuntime.Skill &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveFengying)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveFengying))) return;
        if (program.Id != FengyingRuntime.Skill || program.Triggers.Count != 0 ||
            program.Activations is not [{ Id: "summon", MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1,
                TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: 1,
                MarkerCost: null, Condition.Kind: SkillProgramConditionKind.Always,
                Effects: [{ Op: SkillProgramEffectOp.ResolveFengying, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Fengying requires a single living beneficiary and a once-per-game activation.");
    }
}

internal sealed partial class ProgramAiEstimateContext
{
    internal void EstimateFengying()
    {
        // Price the likely two adjacent users without inspecting anyone else's hand.
        var draws = Math.Min(2, Math.Max(0, _publicContext.LivingPlayerCount - 1)) * 2;
        if (_publicContext.SelectedTarget?.Seat == _player.Seat)
            _ownerDraw += draws;
        else
            _targetDraw += draws;
        _otherAdjustment += 8d;
    }
}

internal interface IFengying : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class FengyingRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IAttackRangeQueries range, CoreGameEngineTableOrderEntries table,
    IProgramContentQueries content, ICardZoneQueries zones, INativeHandDrawTwoUses uses,
    CoreGameEngineSkillProgramsEntries programs, ICoreMatchOutcomeWinnerAccess outcome)
    : IFengying
{
    internal const string Skill = "mobile:fengying";
    private const string Activation = "summon", Use = "fengying-use";
    private const int Order = 924335;

    private static CardConversionSource Source(ProgramSkillFrame frame) =>
        new(Skill, Activation, frame.OwnerSeat, frame.SkillInstanceId);

    private bool Matches(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, ActivationId: Activation, TriggerId: null, InstructionIndex: 1,
            SelectedCardIds.Count: 0, SelectedTargetSeats: [var target] } &&
        (uint)target < participants.Players.Count && frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Matches(frame) || frames.Top?.Id != frame.Id || frame.Fengying is not null || frame.NativeHandDrawTwoChild is not null)
            throw new InvalidOperationException("Fengying requires the original limited activation.");
        var recipient = frame.SelectedTargetSeats[0];
        if (!participants.At(recipient).IsAlive || !participants.At(frame.OwnerSeat).IsAlive)
            return SkillProgramStepOutcome.Continue;

        // Freeze the range and table order once. Each participant chooses from
        // their current hand only after the preceding trick has fully settled.
        var actors = participants.Players.Where(p => p.IsAlive && p.Seat != recipient &&
            range.IsWithinAttackRange(recipient, p.Seat)).Select(p => p.Seat)
            .OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray();
        return Advance(frame, new(recipient, Array.AsReadOnly(actors), 0, []))
            ? SkillProgramStepOutcome.AwaitChoice : SkillProgramStepOutcome.Continue;
    }

    private bool Advance(ProgramSkillFrame frame, FengyingResolution state)
    {
        var recipient = participants.At(state.Recipient);
        while (state.Cursor < state.Actors.Count && recipient.IsAlive && outcome._winner == Winner.None)
        {
            var actor = participants.At(state.Actors[state.Cursor]);
            if (actor.IsAlive)
            {
                var hand = zones.CardsAt(CardLocation.Hand(actor.Seat));
                var available = hand.Select(c => uses.Prepare(actor.Seat, c.Id, Source(frame), recipient.Seat))
                    .OfType<NativeHandDrawTwoMaterial>().ToArray();
                if (available.Length > 0)
                {
                    state = state with { Offered = Array.AsReadOnly(available) };
                    frames.ReplaceTop(frame with { Fengying = state });
                    var choices = available.Select(material =>
                    {
                        var card = hand.Single(c => c.Id == material.CardId);
                        return new PromptChoice(Choice(frame, state, card.Id),
                            $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
                            [card.Id], [], new Dictionary<string, string> { ["program-action"] = Use });
                    }).ToArray();
                    var skill = content.Skill(Skill);
                    prompts.Set(new(DecisionKind.ProgramTrigger, actor.Seat,
                        $"奉迎：选择一张手牌当【无中生有】对{recipient.Name}使用。",
                        choices.Select(c => c.Cards[0]).ToArray(), [], frame.OwnerSeat)
                    {
                        PromptId = prompts.NextId(), TargetSeat = recipient.Seat, IsPrivate = true,
                        Choices = choices, SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
                    }, actor.IsHuman);
                    return true;
                }
            }
            state = state with { Cursor = state.Cursor + 1 };
        }

        if (frame.Fengying is not null)
            frames.ReplaceTop(frame = frame with { Fengying = null });
        if (recipient.IsAlive && recipient.HasHpValue && outcome._winner == Winner.None &&
            participants.Players.All(p => !p.IsAlive || !p.HasHpValue || p.MaxHp <= recipient.MaxHp))
            programs.PendProgramExtraTurn(frame, null);
        return false;
    }

    private static ChoiceId Choice(ProgramSkillFrame frame, FengyingResolution state, int cardId) =>
        new(FormattableString.Invariant($"{Use}.{frame.Id}.{state.Cursor}.{cardId}"));

    private bool IsOffered(ProgramSkillFrame frame, FengyingResolution state, NativeHandDrawTwoMaterial material) =>
        Matches(frame) && frame.SelectedTargetSeats[0] == state.Recipient &&
        (uint)state.Cursor < state.Actors.Count && state.Actors[state.Cursor] == material.ActorSeat &&
        material.TargetSeat == state.Recipient && material.Source == Source(frame) && state.Offered.Contains(material);

    [ProgramAnswer(Use)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame { Fengying: { } state, NativeHandDrawTwoChild: null } frame ||
            choice.Cards is not [var id] || choice.Targets.Count != 0 || choice.Id != Choice(frame, state, id) ||
            choice.Parameters.GetValueOrDefault("program-action") != Use ||
            state.Offered.SingleOrDefault(item => item.CardId == id) is not { } material ||
            prompts.Current?.PlayerSeat != material.ActorSeat || !IsOffered(frame, state, material) ||
            uses.Prepare(material.ActorSeat, id, material.Source, state.Recipient) != material)
            throw new InvalidOperationException("Fengying requires the issued hand entry, its original user and beneficiary.");
        prompts.Clear();
        uses.Begin(frame, material);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Fengying: { } state } frame || frame.Id != id) return false;
        if (frame.NativeHandDrawTwoChild is not { Result: { } result } ||
            !IsOffered(frame, state, result.Material) || uses.TakeResult(frame) != result)
            throw new InvalidOperationException("Fengying lost its exact converted Draw Two return.");
        return Advance(frames.ActiveProgram(id), state with { Cursor = state.Cursor + 1, Offered = [] });
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveFengying)]
    internal PromptChoice Choose(PendingDecision prompt)
    {
        var hand = zones.CardsAt(CardLocation.Hand(prompt.PlayerSeat));
        return prompt.Choices.OrderBy(c => hand.Single(card => card.Id == c.Cards[0]).Kind switch
        {
            CardKind.Peach => 3, CardKind.Nullification or CardKind.Dodge => 2, _ => 1
        }).First();
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainIssued(ProgramSkillFrame frame) => frame.Fengying is not null && Matches(frame);
}
