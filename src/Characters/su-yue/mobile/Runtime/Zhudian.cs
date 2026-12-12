using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public enum ZhudianStage { Source, Materials, Destination, Recasting }

public sealed record ZhudianDraft(int Instruction, ZhudianStage Stage, int? FromSeat, IReadOnlyList<int> Ids)
{
    public IReadOnlyList<int> Ids { get; init; } = Array.AsReadOnly(Ids.ToArray());
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ZhudianDraft? Zhudian { get; init; }
}

internal interface IZhudian : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Start(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ZhudianRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramBindingFacts bindings, IProgramPaidCardOperations operations, IMatchParticipantStateAccess participants,
    IKernelCardZoneStoreAccess store, ICoreGameEnginePublicPileSourcesPublicPersistentPilesAccess piles,
    CoreGameEngineProgramAtomicCardMovesEntries moves, IZhudianGrants grants, IBoundCardsRecastHost recast,
    IZhudianVictory victory) : IZhudian
{
    private const string Action = "zhudian";
    private const string Skill = "mobile:zhudian";
    private CardZoneStore Zones => store._cardZones;
    private IReadOnlyList<Card> Pile(int seat) => SuYueRules.Cards(Zones, seat);
    private IEnumerable<Card> Owned(int seat) =>
        Zones.CardsAt(CardLocation.Hand(seat)).Concat(Zones.CardsAt(CardLocation.Equipment(seat)))
            .Where(card => card.Rank is >= 1 and <= 13);

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, 924285, SkillProgramEffectOp.ResolveZhudian)]
    internal bool CanStart(ProgramActivationLegalityContext context) =>
        context.SkillId == Skill && context.Activation.Id == Action &&
        (Owned(context.OwnerSeat).Any() || participants.Players.Any(player => player.IsAlive && Pile(player.Seat).Count > 0));

    public SkillProgramStepOutcome Start(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.Zhudian is not null) throw new InvalidOperationException("Zhudian has already started.");
        Offer(frame, new(frame.InstructionIndex, ZhudianStage.Source, null, []));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private SkillProgramEffect Instruction(ProgramSkillFrame frame)
    {
        var plan = ProgramInstructionResolver.Default.Resolve(frame, bindings.Skill(frame.SkillId).Program!);
        var effect = plan.GetPausedInstruction(frame.InstructionIndex).Effect;
        if (frame.SkillId != Skill || plan.Activation?.Id != Action || !participants.At(frame.OwnerSeat).IsAlive ||
            frame.SelectedCardIds.Count != 0 || frame.SelectedTargetSeats.Count != 0 ||
            effect.Op != SkillProgramEffectOp.ResolveZhudian ||
            ProgramExpressionCapturedNumbers.Read(frame, effect.ResultBind!) is not null)
            throw new InvalidOperationException("Zhudian lost its original unpaid activation.");
        return effect;
    }

    private static string Option(PromptChoice choice) => choice.Parameters["option-id"];

    private PromptChoice[] Options(ProgramSkillFrame frame, ZhudianDraft draft)
    {
        if (draft.Instruction != frame.InstructionIndex || draft.Ids.Count > SuYueRules.Capacity ||
            draft.Ids.Distinct().Count() != draft.Ids.Count)
            throw new InvalidOperationException("The material draft is inconsistent with its instruction.");
        var choices = new List<PromptChoice>();
        void Add(string id, string label, int? card = null) =>
            choices.Add(new(new($"{Action}.{frame.Id}.{draft.Stage}.{id}"), label,
                card.HasValue ? [card.Value] : [], [],
                new Dictionary<string, string> { ["program-action"] = Action, ["option-id"] = id }));
        var living = participants.Players.Where(player => player.IsAlive).ToArray();
        if (draft.Stage == ZhudianStage.Source)
        {
            if (draft.FromSeat.HasValue || draft.Ids.Count != 0)
                throw new InvalidOperationException("A source must precede every material.");
            if (Owned(frame.OwnerSeat).Any()) Add("owned", "选择自己的手牌或装备");
            foreach (var player in living)
                if (Pile(player.Seat).Count > 0)
                    Add($"pile-{player.Seat}", $"{player.Name}的筑殿牌（{Pile(player.Seat).Count}张）");
            return choices.ToArray();
        }

        var cards = draft.FromSeat is { } from
            ? living.Any(p => p.Seat == from) ? Pile(from).ToArray() : []
            : Owned(frame.OwnerSeat).ToArray();
        var selected = cards.Where(card => draft.Ids.Contains(card.Id)).ToArray();
        var ranks = selected.Select(card => card.Rank).ToHashSet();
        if (selected.Length != draft.Ids.Count || ranks.Count != selected.Length ||
            ranks.Any(rank => rank is < 1 or > 13))
            throw new InvalidOperationException("Zhudian requires distinct ranks from one live source.");
        if (draft.Stage == ZhudianStage.Materials)
        {
            foreach (var card in cards)
            {
                var picked = draft.Ids.Contains(card.Id);
                if (!picked && ranks.Contains(card.Rank)) continue;
                var label = $"{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}【{card.DisplayName}】";
                Add($"card-{card.Id}", picked ? "取消选择 " + label : label, card.Id);
            }
            if (selected.Length > 0) Add("finish", $"选定这{selected.Length}张牌");
        }
        else if (draft.Stage == ZhudianStage.Destination && selected.Length > 0)
        {
            Add("recast", $"重铸{selected.Length}张牌");
            var high = ranks.Max();
            foreach (var player in living)
            {
                var stack = Pile(player.Seat);
                if (player.Seat == draft.FromSeat || stack.Any(old => old.Rank <= high)) continue;
                var count = stack.Count + selected.Length;
                var reward = count == SuYueRules.Capacity ? "己方获胜" : $"摸{SuYueRules.Benefits(count)}张牌";
                Add($"place-{player.Seat}", $"置于{player.Name}的武将牌上（共{count}张，{reward}）");
            }
        }
        return choices.ToArray();
    }

    private void Offer(ProgramSkillFrame frame, ZhudianDraft draft)
    {
        _ = Instruction(frame);
        var choices = Options(frame, draft);
        if (choices.Length == 0) throw new InvalidOperationException("Zhudian has no legal choice.");
        var question = draft.Stage switch
        {
            ZhudianStage.Source => "【筑殿】选择牌的来源",
            ZhudianStage.Materials => $"【筑殿】选择点数不同的牌，已选{draft.Ids.Count}张",
            _ => "【筑殿】重铸所选牌，或将其放到一名角色的武将牌上"
        };
        var skill = bindings.Skill(Skill);
        frames.ReplaceTop(frame with { Zhudian = draft });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, question,
            choices.SelectMany(choice => choice.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true,
            SkillPrompt = new(Skill, skill.Name, question, skill.Description), Choices = Array.AsReadOnly(choices)
        }, bindings.IsHuman(frame.OwnerSeat));
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame { Zhudian: { } draft } frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } pending ||
            pending.SkillPrompt?.SkillId != Skill || pending.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Zhudian lost its original private choice.");
        var effect = Instruction(frame);
        var options = Options(frame, draft);
        var expected = options.SingleOrDefault(c => c.Id == choice.Id);
        if (expected is null || choice.Targets.Count != 0 || !expected.Cards.SequenceEqual(choice.Cards) ||
            !options.Select(c => c.Id).SequenceEqual(pending.Choices.Select(c => c.Id)) ||
            expected.Parameters.Any(pair => choice.Parameters.GetValueOrDefault(pair.Key) != pair.Value))
            throw new InvalidOperationException("The material or destination is unavailable.");
        prompts.Clear();
        var id = Option(expected);
        if (draft.Stage == ZhudianStage.Source)
        {
            var seat = id == "owned" ? (int?)null : participants.Players.Single(p => id == $"pile-{p.Seat}").Seat;
            Offer(frame, draft with { Stage = ZhudianStage.Materials, FromSeat = seat });
        }
        else if (draft.Stage == ZhudianStage.Materials)
        {
            if (id == "finish")
                Offer(frame, draft with { Stage = ZhudianStage.Destination });
            else
            {
                var card = expected.Cards.Single();
                var ids = draft.Ids.Contains(card) ? draft.Ids.Where(i => i != card) : draft.Ids.Append(card);
                Offer(frame, draft with { Ids = Array.AsReadOnly(ids.ToArray()) });
            }
        }
        else if (id == "recast")
        {
            frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame, effect.ResultBind!, 0) with
                { Zhudian = draft with { Stage = ZhudianStage.Recasting } });
            operations.SetCardSet(frame.Id, SuYueRules.MaterialBind, draft.Ids, SkillProgramCardSetVisibility.Public,
                draft.Ids.Select(Zones.GetLocation).ToArray());
            recast.RecastBoundCards(frames.ActiveProgram(frame.Id), SuYueRules.MaterialBind,
                draft.FromSeat is { } from ? () => grants.Synchronize(from) : null);
        }
        else
            Place(frame, draft, effect.ResultBind!, participants.Players.Single(p => id == $"place-{p.Seat}").Seat);
    }

    private void Place(ProgramSkillFrame frame, ZhudianDraft draft, string result, int seat)
    {
        var pile = SuYueRules.Pile(seat);
        Zones.EnsurePublicPersistentPile(pile.Location);
        var key = (seat, pile.SkillId, pile.SkillInstanceId);
        if (!piles._publicPersistentPiles.TryAdd(key, pile) && piles._publicPersistentPiles[key] != pile)
            throw new InvalidOperationException("The destination pile has a different owner or source.");
        frames.ReplaceTop(frame with { Zhudian = null, PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        moves.MoveProgramCardsFromMultipleSources(draft.Ids, pile.Location, new("skill-program.zhudian"),
            disclosure: CardMovementDisclosure.FaceUp, producerFrameId: frame.Id);
        if (draft.FromSeat is { } from) grants.Synchronize(from);
        grants.Synchronize(seat);
        var count = Pile(seat).Count;
        var won = count == SuYueRules.Capacity;
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frames.ActiveProgram(frame.Id), result,
            won ? 0 : SuYueRules.Benefits(count)));
        if (won)
        {
            victory.Award(participants.At(frame.OwnerSeat));
            operations.ReturnMovement(frame.Id);
        }
        else if (!operations.BeginMovementWindow())
            operations.ReturnMovement(frame.Id);
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveZhudian)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        var draft = frame.Zhudian!;
        var choices = decision.Choices;
        if (draft.Stage == ZhudianStage.Source)
            return choices.FirstOrDefault(c => Option(c) == "owned") ?? choices[0];
        if (draft.Stage == ZhudianStage.Materials)
        {
            var available = choices.Where(c => c.Cards is [var id] && !draft.Ids.Contains(id)).ToArray();
            var finish = choices.SingleOrDefault(c => Option(c) == "finish");
            var next = Pile(frame.OwnerSeat).Count switch { < 1 => 1, < 5 => 5, < 9 => 9, _ => 13 };
            var needed = next - Pile(frame.OwnerSeat).Count;
            if (finish is not null && (draft.FromSeat.HasValue || draft.Ids.Count >= needed ||
                draft.Ids.Count + available.Length < needed || available.Length == 0)) return finish;
            Card Read(PromptChoice c)
            {
                int id = c.Cards.Single();
                return Zones.CardsAt(Zones.GetLocation(id)).Single(card => card.Id == id);
            }
            return available.OrderBy(c => Read(c).Kind == CardKind.Peach)
                .ThenByDescending(c => Read(c).Rank).ThenBy(c => c.Cards[0]).First();
        }
        return choices.FirstOrDefault(c => participants.Players.Any(p => Option(c) == $"place-{p.Seat}" &&
                Pile(p.Seat).Count + draft.Ids.Count == SuYueRules.Capacity))
            ?? choices.FirstOrDefault(c => Option(c) == $"place-{frame.OwnerSeat}")
            ?? choices.Single(c => Option(c) == "recast");
    }
}
