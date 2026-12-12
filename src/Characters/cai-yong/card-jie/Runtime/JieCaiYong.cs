using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class JieBizhuanUse : IProgramCommittedUseContract
{
    public string SkillId => JieCaiYong.Bizhuan;
    public bool AllowsSingleActionInstance => true;

    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger is not { Id: "used-spade", Window: SkillProgramTriggerWindow.CardUseCommitted,
            OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, SingleActionInstance: true,
            IncludeResponseUses: true, Optional: true, IsSkillInvocation: true, UsageLimit: null,
            Condition: { Kind: SkillProgramTriggerConditionKind.CardActionSuitIs, Suits: [Suit.Spade] },
            Effects: [{ Op: SkillProgramEffectOp.StoreTopCardInPublicPile, Amount: JieCaiYong.Storage }] })
            throw new InvalidOperationException("Bizhuan observes a single committed spade use, including response uses.");
    }
}

internal sealed class SelectFourPublicPileGiftsDescriptor : ProgramOwnerChoiceDescriptor<SelectFourPublicPileGiftsDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SelectFourPublicPileGifts;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DrawPhaseEnded), new ReadCardSet(JieCaiYong.Books)];
}

internal sealed class ResolveFourSuitGiftDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveFourSuitGift;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeGive);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Recover,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DrawPhaseEnded)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (host.GetCapability<IJieTongboReturn>().Complete(frame))
            host.Recover(frame.Id, frame.OwnerSeat, frame.OwnerSeat, 1, null, null);
        return SkillProgramStepOutcome.Continue;
    }
}

internal interface IJieTongboReturn : IProgramRuntimeOperations
{
    bool Complete(ProgramSkillFrame frame);
}

public sealed partial class CharacterState
{
    // The permanent gain belongs to this participant for the game, not to a particular pile.
    internal int TongboZhuan { get; set; }
}

internal sealed record TongboSelection(IReadOnlyList<int> Selected, IReadOnlyList<int>? Delivered = null);
public sealed partial record ProgramSkillFrame
{
    internal TongboSelection? Tongbo { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class JieCaiYong(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts teams,
    ICardZoneEntryQueries entries, CoreGameEnginePublicPileSourcesEntries piles)
    : IProgramFrameOperation<SelectFourPublicPileGiftsDescriptor>, IJieTongboReturn
{
    internal const string Bizhuan = "card:jie-bizhuan", Books = "books";
    // Static physical storage ceiling of the shared exchange and distribution protocol.
    // The lower gameplay limit is checked separately against the exact issuing skill instance.
    internal const int Storage = 16;
    private const string Tongbo = "card:jie-tongbo", Pick = "tongbo-pick";
    private const SkillProgramEffectOp Select = SkillProgramEffectOp.SelectFourPublicPileGifts;
    private const SkillProgramEffectOp Reward = SkillProgramEffectOp.ResolveFourSuitGift;
    private const int Order = 926100;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id == Bizhuan)
        {
            if (program.Triggers is not [{ Id: "used-spade" },
                { Id: "targeted-spade", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, Optional: true,
                  OwnerRelation: SkillProgramCardActionOwnerRelation.Target, OnlyDesignatedCardTargets: true,
                  Condition: { Kind: SkillProgramTriggerConditionKind.All, Children: [
                    { Kind: SkillProgramTriggerConditionKind.CardActionSuitIs, Suits: [Suit.Spade] },
                    { Kind: SkillProgramTriggerConditionKind.Not, Children: [{ Kind: SkillProgramTriggerConditionKind.CardActionActorIsOwner }] }] },
                  Effects: [{ Op: SkillProgramEffectOp.StoreTopCardInPublicPile, Amount: Storage }] }])
                throw new InvalidOperationException($"{path}: Bizhuan requires spade uses and incoming spade targets.");
            new JieBizhuanUse().ValidateTrigger(program.Triggers[0]);
        }
        if (program.Id != Tongbo && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Select or Reward)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Select or Reward))) return;
        if (program.Id != Tongbo || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers is not [{ Id: "exchange-books", Window: SkillProgramTriggerWindow.DrawPhaseEnded,
                Subject: SkillProgramTriggerSubject.Owner, Optional: true, IsSkillInvocation: true, UsageLimit: null,
                Condition: { Kind: SkillProgramTriggerConditionKind.Compare,
                    Left: { Kind: SkillProgramTriggerValueKind.CurrentOwnedZoneCount, Zone: CardZoneKind.PublicPersistentPile },
                    Comparison: SkillProgramComparisonOperator.GreaterThan,
                    Right: { Kind: SkillProgramTriggerValueKind.IntegerConstant, Value: 0 } },
                Effects: [
                    { Op: SkillProgramEffectOp.ExchangePublicPile, Amount: Storage, MinimumCards: 1, SkillIds: [Bizhuan] },
                    { Op: SkillProgramEffectOp.SelectPublicPile, Amount: Storage, SkillIds: [Bizhuan], ResultBind: Books },
                    { Op: Select },
                    { Op: SkillProgramEffectOp.DistributeBoundCards, SourceBind: Books,
                        TargetKind: SkillProgramTargetKind.OtherLiving, Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: Reward }] }])
            throw new InvalidOperationException($"{path}: Tongbo requires an exchange, selection, distribution and reward on the same pile.");
    }

    private int Limit(CharacterState owner) => 4 + Math.Min(owner.TongboZhuan, players.Players.Count(p => p.IsAlive));

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order + 1, SkillProgramEffectOp.StoreTopCardInPublicPile)]
    internal bool Room(ProgramTriggerLegalityContext gate) => gate.SkillId != Bizhuan ||
        piles.PublicPileProgramCount(gate.OwnerSeat, Bizhuan, gate.Candidate.SkillInstanceId) < Limit(gate.Owner);

    [ProgramViewContributor(ProgramViewContribution.VisibleSkillEffect, Order)]
    internal ActivePlayerEffectSnapshot? Capacity(VisiblePlayerSkills skills)
    {
        var owner = players.At(skills.Seat);
        return owner.TongboZhuan == 0 || !skills.Contains(Bizhuan) ? null :
            new(Bizhuan, content.SkillName(Bizhuan), $"“撰”数为{owner.TongboZhuan}，“书”的当前上限为{Limit(owner)}张。",
                skills.Seat, ActivePlayerEffectExpiry.RuleCleared);
    }

    private bool Current(ProgramSkillFrame frame, int step) => frame is { SkillId: Tongbo, TriggerId: "exchange-books",
        WindowContext.Window: SkillProgramTriggerWindow.DrawPhaseEnded } &&
        frame.InstructionIndex == step && frames.Top?.Id == frame.Id && frame.GameplayHash == content.Skill(Tongbo).Program!.GameplayHash;

    private static ProgramSkillCardSetBinding Binding(ProgramSkillFrame frame) =>
        frame.CardSetBindings.Single(b => b.Name == Books);

    private IReadOnlyList<Card> Available(ProgramSkillFrame frame)
    {
        var binding = Binding(frame);
        if (binding.CardIds.Count == 0) return [];
        var source = piles.ReferencedPublicPileSources(frame.OwnerSeat, Bizhuan, frame.SkillInstanceId)
            .SingleOrDefault(s => s.Location == binding.SourceLocations[0] && s.Capacity == Storage);
        if (source is null || binding.Visibility != SkillProgramCardSetVisibility.Public ||
            binding.SourceLocations.Count != binding.CardIds.Count || binding.SourceLocations.Any(l => l != source.Location))
            throw new InvalidOperationException("Tongbo lost the selected public pile.");
        var cards = piles.PublicPileCards(source);
        if (!cards.Select(c => c.Id).SequenceEqual(binding.CardIds) ||
            binding.FrozenSelectedSuits is not { } suits || !cards.Select(c => c.Suit).SequenceEqual(suits) ||
            binding.SourceEntrySequences is { } ids && !cards.Select(c => entries.CurrentEntry(source.Location, c.Id)).SequenceEqual(ids))
            throw new InvalidOperationException("Tongbo must select from the same post-exchange books.");
        return cards;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame, 3) || frame.Tongbo is not null)
            throw new InvalidOperationException("Tongbo must select gifts exactly once after the exchange.");
        var books = Available(frame);
        if (books.Count < 4 || !players.Players.Any(p => p.Seat != frame.OwnerSeat && p.IsAlive))
        {
            Commit(frame, []);
            return SkillProgramStepOutcome.Continue;
        }
        frames.ReplaceTop(frame = frame with { Tongbo = new([]) });
        Publish(frame, books);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private static PromptChoice[] Options(ProgramSkillFrame frame, IReadOnlyList<Card> books)
    {
        var chosen = frame.Tongbo!.Selected;
        var args = new Dictionary<string, string> { ["program-action"] = Pick };
        var prefix = $"{Pick}.{frame.Id}.{chosen.Count}";
        var options = new List<PromptChoice>();
        if (books.Count == 4)
            options.Add(new(new($"{prefix}.all"), "分配这四张“书”", books.Select(c => c.Id).ToArray(), [], args));
        else
            foreach (var card in books.Where(c => !chosen.Contains(c.Id)))
                options.Add(new(new($"{prefix}.{card.Id}"), CoreGameEnginePublicPersistentPilesRuntime.PublicPileCardLabel(card), [card.Id], [], args));
        options.Add(new(new($"{prefix}.keep"), "保留所有“书”", [], [], args));
        return options.ToArray();
    }

    private void Publish(ProgramSkillFrame frame, IReadOnlyList<Card> books)
    {
        var choices = Options(frame, books);
        var skill = content.Skill(Tongbo);
        var text = $"是否分配四张“书”？已选择{frame.Tongbo!.Selected.Count}张。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text, choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(skill.Id, skill.Name, skill.Name, text)
        }, players.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Select)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        if (!players.Players.Any(p => p.IsAlive && p.Seat != owner.Seat && teams.SamePublicTeam(owner, p)))
            return prompt.Choices.Single(c => c.Cards.Count == 0);
        var cards = Available(frame).ToDictionary(c => c.Id);
        var used = frame.Tongbo!.Selected.Select(id => cards[id].Suit).ToHashSet();
        return prompt.Choices.Where(c => c.Cards.Count > 0)
            .OrderByDescending(c => c.Cards.Count(id => !used.Contains(cards[id].Suit))).First();
    }

    [ProgramAnswer(Pick)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Tongbo: { Delivered: null } state } frame || !Current(frame, 3) ||
            prompts.Current is not { IsPrivate: true, Kind: DecisionKind.ProgramTrigger } pending ||
            pending.PlayerSeat != frame.OwnerSeat || pending.SkillPrompt?.SkillId != Tongbo ||
            !players.At(frame.OwnerSeat).IsAlive || state.Selected.Count >= 4 || state.Selected.Distinct().Count() != state.Selected.Count)
            throw new InvalidOperationException("No current Tongbo selection for this owner.");
        var books = Available(frame);
        if (books.Count < 4 || state.Selected.Except(books.Select(c => c.Id)).Any() ||
            Options(frame, books).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || supplied.Targets.Count != 0 ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Invalid public pile selection.");
        prompts.Clear();
        int[] selected = choice.Cards.Count == 0 ? [] : [.. state.Selected, .. choice.Cards];
        if (selected.Length is > 0 and < 4)
        {
            frames.ReplaceTop(frame = frame with { Tongbo = new(selected) });
            Publish(frame, books);
            return;
        }
        Commit(frame, selected);
        frames.AdvanceProgram(frame.Id);
    }

    // Narrow the selected binding with its original location, entry and suit at each index.
    // The ordinary distributor then validates and pays exactly these cards.
    private void Commit(ProgramSkillFrame frame, IReadOnlyList<int> selected)
    {
        var bound = Binding(frame);
        var indices = Enumerable.Range(0, bound.CardIds.Count).Where(i => selected.Contains(bound.CardIds[i])).ToArray();
        if (indices.Length != selected.Count || selected.Count is not (0 or 4))
            throw new InvalidOperationException("Tongbo gifts consist of exactly four selected books.");
        var subset = bound with
        {
            CardIds = Array.AsReadOnly(indices.Select(i => bound.CardIds[i]).ToArray()),
            SourceLocations = Array.AsReadOnly(indices.Select(i => bound.SourceLocations[i]).ToArray()),
            SourceEntrySequences = bound.SourceEntrySequences is { } entriesAtSelection
                ? indices.Select(i => entriesAtSelection[i]).ToArray() : null,
            FrozenSelectedSuits = indices.Select(i => bound.FrozenSelectedSuits![i]).ToArray()
        };
        frames.ReplaceTop(frame with
        {
            Tongbo = selected.Count == 0 ? null : new(selected, []),
            CardSetBindings = Array.AsReadOnly(frame.CardSetBindings.Select(b => b.Name == Books ? subset : b).ToArray())
        });
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Given(NativeCardsGivenEvent gift)
    {
        if (gift.Receipt is not { Movements: [var move] } || frames.Find(gift.ProducerId) is not ProgramSkillFrame
            { SkillId: Tongbo, InstructionIndex: 4, Tongbo: { Delivered: { } delivered } state } frame ||
            frame.OwnerSeat != gift.Giver || gift.Recipient == gift.Giver || !state.Selected.Contains(move.CardId) ||
            delivered.Contains(move.CardId) || move.From != Binding(frame).SourceLocations[0] ||
            move.To != CardLocation.Hand(gift.Recipient)) return;
        frames.Replace(frame.Id, frame with { Tongbo = state with { Delivered = [.. delivered, move.CardId] } });
    }

    public bool Complete(ProgramSkillFrame frame)
    {
        if (!Current(frame, 5) || frame.PublicPileDraft is not null)
            throw new InvalidOperationException("Tongbo requires its original completed distribution.");
        var binding = Binding(frame);
        frames.ReplaceTop(frame with { Tongbo = null });
        if (frame.Tongbo is not { Delivered: { Count: 4 } delivered } || binding.CardIds.Count != 4 ||
            binding.CardIds.Except(delivered).Any() || binding.FrozenSelectedSuits is not { Count: 4 } suits ||
            suits.Contains(Suit.None) || suits.Distinct().Count() != 4 || !players.At(frame.OwnerSeat).IsAlive)
            return false;
        players.At(frame.OwnerSeat).TongboZhuan++;
        return true;
    }
}
