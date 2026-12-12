using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class InspectOppositePileEndDescriptor : ProgramOwnerChoiceDescriptor<InspectOppositePileEndDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.InspectOppositePileEnd;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind", "condition");
        var condition = reader.Condition();
        var source = reader.RequiredIdentifier("sourceBind");
        if (condition is not { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "end", OptionId: "top" or "bottom" } ||
            source != "from-" + condition.OptionId)
            throw new InvalidOperationException(reader.Path + ": inspect only the chosen end's draw.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, condition, sourceBind: source);
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry(), new ReadCardSet(effect.SourceBind!), new CreateNumberBinding("missed-" + effect.Condition.OptionId)];
}

public sealed partial record ProgramSkillFrame
{
    internal IReadOnlyList<int>? ShicaoViewed { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Shicao(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IProgramCardSnapshotQueries snapshots)
    : IProgramFrameOperation<InspectOppositePileEndDescriptor>
{
    private const string Skill = "card:shicao", Action = "shicao-view";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.InspectOppositePileEnd;

    [ProgramCatalogValidation(927401)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        static bool Draw(SkillProgramEffect e, string end) =>
            e is { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                AwaitMovementTriggers: true, TargetReference: null, ReplacementSuits.Count: 0,
                Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "end" } } &&
            e.Condition.OptionId == end && e.ResultBind == "from-" + end && e.FromBottom == (end == "bottom");
        static bool Miss(SkillProgramCondition c, string end) =>
            c is { Kind: SkillProgramConditionKind.All, Children: [
                { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "end", OptionId: var option },
                { Kind: SkillProgramConditionKind.Expression, Expression: { Op: "==", Args:
                    [{ Op: "number", Name: var name }, { Op: "int", Literal: 1 }] } }] } &&
            option == end && name == "missed-" + end;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: "declare", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
               UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: null,
               Condition.Kind: SkillProgramConditionKind.Always,
               Effects: [
                 { Op: SkillProgramEffectOp.ChooseOption, Target: SkillProgramEffectTarget.Owner, ResultBind: "category",
                   Options: [{ Id: "basic" }, { Id: "trick" }, { Id: "equipment" }] },
                 { Op: SkillProgramEffectOp.ChooseOption, Target: SkillProgramEffectTarget.Owner, ResultBind: "end",
                   Options: [{ Id: "top" }, { Id: "bottom" }] },
                 var top, var bottom, { Op: Op, SourceBind: "from-top" }, { Op: Op, SourceBind: "from-bottom" },
                 { Op: SkillProgramEffectOp.SkillState, Target: SkillProgramEffectTarget.Owner,
                   SkillState: { Action: SkillStateAction.Suppress, Match: { SkillIds: [Skill], Filter: null },
                     While: null, ChooseOne: false, Until: [{ Event: SkillStateBoundaryEvent.TurnCleanup,
                       Participant: SkillStateSubject.TurnOwner, Timing: SkillStateBoundaryTiming.Before }] },
                   Condition: { Kind: SkillProgramConditionKind.Any, Children: [var topMiss, var bottomMiss] } }
               ] }] || !Draw(top, "top") || !Draw(bottom, "bottom") || !Miss(topMiss, "top") || !Miss(bottomMiss, "bottom"))
            throw new InvalidOperationException($"{path}: Shicao requires a declaration, one chosen draw and a turn-only restriction.");
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCardCount, 927401, Op)]
    internal bool CanDraw(CharacterState owner) => owner.IsAlive &&
        (zones.Count(CardLocation.DrawPile) > 0 || zones.Count(CardLocation.DiscardPile) > 0);

    private (bool Bottom, bool Missed) Read(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, ActivationId: "declare", TriggerId: null,
                NativeDraw: null, PendingMovementContinuation: null } ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frame.ChoiceBindings.SingleOrDefault(b => b.Name == "category" && b.ChooserSeat == frame.OwnerSeat)
                is not { OptionId: "basic" or "trick" or "equipment" } declaration ||
            frame.ChoiceBindings.SingleOrDefault(b => b.Name == "end" && b.ChooserSeat == frame.OwnerSeat)
                is not { OptionId: "top" or "bottom" } end ||
            frame.InstructionIndex != (end.OptionId == "top" ? 5 : 6) ||
            frame.CardSetBindings.SingleOrDefault(b => b.Name == "from-" + end.OptionId) is not { CardIds.Count: <= 1 } drawn)
            throw new InvalidOperationException("Shicao lost its original declaration or the actual draw return.");

        bool bottom = end.OptionId == "bottom";
        if (drawn.CardIds is not [var id]) return (bottom, false);
        // The card may have left the hand in a gain trigger. Compare the bound entity.
        var card = zones.CardsAt(zones.GetLocation(id)).Single(c => c.Id == id);
        var category = CardUseCategoryCatalog.Get(card.Kind) switch
        {
            CardUseCategories.Basic => "basic",
            CardUseCategories.Equipment => "equipment",
            CardUseCategories.InstantTrick or CardUseCategories.DelayedTrick => "trick",
            _ => throw new InvalidOperationException("Missing category of the drawn card.")
        };
        return (bottom, declaration.OptionId != category);
    }

    private Card[] Opposite(bool drewBottom)
    {
        var pile = zones.CardsAt(CardLocation.DrawPile);
        return (drewBottom ? pile.Reverse() : pile).Take(2).ToArray();
    }

    private static PromptChoice Confirm(ProgramSkillFrame frame) => new(new($"{Action}.{frame.Id}"), "确定", [], [],
        new Dictionary<string, string> { ["program-action"] = Action });

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var (bottom, missed) = Read(frame);
        frames.ReplaceTop(frame = ProgramExpressionCapturedNumbers.Bind(frame, bottom ? "missed-bottom" : "missed-top", missed ? 1 : 0));
        if (!missed) return SkillProgramStepOutcome.Continue;
        var cards = Opposite(bottom);
        if (cards.Length == 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame with { ShicaoViewed = Array.AsReadOnly(cards.Select(c => c.Id).ToArray()) });
        var skill = content.Skill(Skill);
        var text = $"声明不符，观看牌堆{(bottom ? "顶" : "底")}的{cards.Length}张牌。识草本回合失效。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text, [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = [Confirm(frame)],
            SkillPrompt = new(Skill, skill.Name, skill.Name, text)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramViewContributor(ProgramViewContribution.PrivateCards, 927401)]
    internal IEnumerable<CardSnapshot> Viewed(int viewer)
    {
        if (frames.Top is not ProgramSkillFrame { ShicaoViewed: { } ids } frame || frame.OwnerSeat != viewer ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } pending || pending.PlayerSeat != viewer)
            return [];
        var cards = Opposite(Read(frame).Bottom);
        return ids.SequenceEqual(cards.Select(c => c.Id)) ? cards.Select(snapshots.Snapshot) : [];
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => prompt.Choices.Single();

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { ShicaoViewed: { Count: > 0 } ids } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            supplied.Id != Confirm(frame).Id || supplied.Cards.Count != 0 || supplied.Targets.Count != 0 ||
            supplied.Parameters.Count != 1 || supplied.Parameters.GetValueOrDefault("program-action") != Action ||
            Read(frame) is not (var bottom, true) || ProgramExpressionCapturedNumbers.Read(frame, bottom ? "missed-bottom" : "missed-top") != 1 ||
            !ids.SequenceEqual(Opposite(bottom).Select(c => c.Id)))
            throw new InvalidOperationException("Only the owner can confirm the cards viewed by Shicao.");
        prompts.Clear();
        frames.ReplaceTop(frame with { ShicaoViewed = null });
        frames.AdvanceProgram(frame.Id);
    }
}
