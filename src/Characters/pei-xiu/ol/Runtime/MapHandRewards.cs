using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuHandRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed record PeiXiuHandSelection(int? Target, IReadOnlyList<int> Selected);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuHandSelection? MapHand { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuHandRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IProgramContentQueries content,
    CoreGameEngineProgramCardPaymentsEntries payments, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost movements) : IPeiXiuHandRewards
{
    private const string Sizhou = "ol:map-sizhou", Jingzhou = "ol:map-jingzhou";
    private const string Target = "map-hand-target", Pick = "map-hand-card", Done = "map-hand-give",
        Cancel = "map-hand-cancel";

    internal static bool Supports(string skillId) => skillId is Sizhou or Jingzhou;

    private bool Current(ProgramSkillFrame frame, string skillId) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1, PendingMovementContinuation: null,
            MapReward: { GrantId.Length: > 0 } grant,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } context } &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId && frames.Top?.Id == frame.Id &&
        grant.SkillId == skillId && Supports(skillId) && grant.Turn == end.ActualTurn &&
        end.TurnOwnerSeat == frame.OwnerSeat && players.At(frame.OwnerSeat).IsAlive;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Current(frame, skillId) || frame.MapHand is not null)
            throw new InvalidOperationException("A hand reward requires its original committed province.");
        return Offer(frame, new(null, []), skillId);
    }

    private IReadOnlyList<PromptChoice> Materials(ProgramSkillFrame frame, int target, bool give) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, give ? frame.OwnerSeat : target,
            [CardZoneKind.Hand], OwnedCardMoveIntent.Transfer, canSelect: (_, card) => !card.IsGeneralWeapon,
            destination: give ? SkillProgramCardDestination.SelectedTargetHand : SkillProgramCardDestination.OwnerHand,
            destinationSeat: give ? target : frame.OwnerSeat);

    private PromptChoice[] Choices(ProgramSkillFrame frame, PeiXiuHandSelection state, bool give)
    {
        PromptChoice Option(string action, string label, int? seat = null) =>
            new(new($"{action}.{frame.Id}.{seat}.{state.Selected.Count}"), label, [], seat is { } s ? [s] : [],
                new Dictionary<string, string> { ["program-action"] = action });
        List<PromptChoice> choices = [];
        if (state.Target is not { } target)
        {
            foreach (var player in players.Players)
                if (player.IsAlive && player.Seat != frame.OwnerSeat && Materials(frame, player.Seat, give).Count != 0)
                    choices.Add(Option(Target, player.Name, player.Seat));
        }
        else
        {
            if (target == frame.OwnerSeat || !players.At(target).IsAlive) return [];
            var cards = Materials(frame, target, give);
            if (state.Selected.Distinct().Count() != state.Selected.Count ||
                state.Selected.Except(cards.SelectMany(c => c.Cards)).Any()) return [];
            // A foreign hand stays a set of anonymous slots until one is actually chosen.
            foreach (var card in cards.Where(c => !c.Cards.Intersect(state.Selected).Any()))
                choices.Add(card with
                {
                    Id = new($"{Pick}.{target}.{state.Selected.Count}.{card.Id.Value}"),
                    Parameters = new Dictionary<string, string>(card.Parameters) { ["program-action"] = Pick }
                });
            if (state.Selected.Count > 0)
                choices.Add(Option(Done, $"交给{players.At(target).Name}{state.Selected.Count}张手牌"));
        }
        if (choices.Count != 0) choices.Add(Option(Cancel, "放弃"));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, PeiXiuHandSelection state, string skillId)
    {
        var give = skillId == Jingzhou;
        var choices = Choices(frame, state, give);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(skillId);
        var label = state.Target is not { } seat ? skill.Description
            : give ? $"选择要交给{players.At(seat).Name}的手牌，已选{state.Selected.Count}张。"
            : $"选择{players.At(seat).Name}的一张手牌。";
        frames.ReplaceTop(frame with { MapHand = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, label, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices, TargetSeat = state.Target,
            SkillPrompt = new(skillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var give = frame.MapReward?.SkillId == Jingzhou;
        if (frame.MapHand?.Target is null)
        {
            var ownCount = zones.Count(CardLocation.Hand(frame.OwnerSeat));
            if (give && ownCount <= 1) return prompt.Choices.Single(c => c.Parameters["program-action"] == Cancel);
            return prompt.Choices.Where(c => c.Targets.Count == 1)
                .OrderBy(c => (give ? 1 : -1) * zones.Count(CardLocation.Hand(c.Targets[0]))).First();
        }
        if (!give) return prompt.Choices.First(c => c.Parameters["program-action"] == Pick);
        if (prompt.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Done) is { } finish) return finish;
        var hand = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).ToDictionary(c => c.Id);
        return prompt.Choices.Where(c => c.Cards.Count == 1)
            .OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(hand[c.Cards[0]], players.At(frame.OwnerSeat))).First();
    }

    [ProgramAnswer(Target, Pick, Done, Cancel)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapHand: { } state, MapReward.SkillId: { } skillId } frame ||
            !Current(frame, skillId) || prompts.Current is not { IsPrivate: true } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || prompt.SkillPrompt?.SkillId != skillId || prompt.TargetSeat != state.Target ||
            Choices(frame, state, skillId == Jingzhou).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("A hand reward requires the current target, hand slots and pending selection.");
        var action = choice.Parameters["program-action"];
        prompts.Clear();
        if (action == Target)
            state = state with { Target = choice.Targets.Single() };
        else if (action == Pick && skillId == Jingzhou)
            state = state with { Selected = Array.AsReadOnly<int>([.. state.Selected, choice.Cards.Single()]) };
        if (action == Target || action == Pick && skillId == Jingzhou)
        {
            if (Offer(frame, state, skillId) == SkillProgramStepOutcome.AwaitChoice) return;
        }
        frames.ReplaceTop(frame with { MapHand = null });
        if (action == Done || action == Pick && skillId == Sizhou)
        {
            var target = state.Target!.Value;
            var give = skillId == Jingzhou;
            var source = CardLocation.Hand(give ? frame.OwnerSeat : target);
            var recipient = give ? target : frame.OwnerSeat;
            var hand = zones.CardsAt(source);
            Card[] selected = give ? state.Selected.Select(id => hand.Single(card => card.Id == id)).ToArray()
                : [hand[int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture)]];
            moves.MoveCards(selected, source, CardLocation.Hand(recipient), new($"skill-program.{skillId}.{(give ? "give" : "take")}"),
                give ? new(frame.Id, frame.OwnerSeat, recipient, state.Selected, moves.Sequence) : null,
                CardMovementDisclosure.FaceDown);
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        frames.AdvanceProgram(frame.Id);
    }
}
