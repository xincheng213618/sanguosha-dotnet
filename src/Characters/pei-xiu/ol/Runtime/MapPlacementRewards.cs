using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;
using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_ProgramCardPayments;

namespace CardGame.Core;

internal interface IPeiXiuPlacementRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed class ObtainTopByDistinctCategoryDescriptor : ProgramOwnerChoiceDescriptor<ObtainTopByDistinctCategoryDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ObtainTopByDistinctCategory;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];

    [ProgramCatalogValidation(925680)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp take = SkillProgramEffectOp.ObtainTopByDistinctCategory;
        const string id = PeiXiuPlacementRewards.Mianzhu;
        if (program.Id != id && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == take)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == take))) return;
        if (program.Id != id || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "take", Window: SkillProgramTriggerWindow.TurnEnding, Subject: SkillProgramTriggerSubject.Owner,
               TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Optional: false, IsSkillInvocation: true,
               MarkerCost: null, UsageLimit: null, UsageScope: null, DynamicUsageLimit: null,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: take, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: viewing three cards must precede the optional gain at the owner's ending phase.");
    }
}

public sealed partial record ProgramSkillFrame
{
    internal IReadOnlyList<int>? MapViewedTop { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuPlacementRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, IProgramTargetFacts facts, IProgramContentQueries content,
    IProgramTurnQueries turn, ICardZoneQueries zones, IProgramCardSnapshotQueries snapshots,
    CoreGameEngineEquipmentPlacementAndHpPairEntries equipment, CoreGameEngineProgramCardPaymentsEntries payments,
    CorePhysicalDrawFacadesEntries draws, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost movements)
    : IPeiXiuPlacementRewards, IProgramFrameOperation<ObtainTopByDistinctCategoryDescriptor>
{
    internal const string Mianzhu = "ol:map-mianzhu";
    private const string Xiangyang = "ol:map-xiangyang";
    private const string Move = "map-field-move", Take = "map-top-obtain", Pass = "map-placement-pass";
    private static CardMoveReason MoveReason => new($"skill-program.{Xiangyang}.move");

    internal static bool Supports(string id) => id == Xiangyang;

    private bool Current(ProgramSkillFrame frame, string id) =>
        frames.Top?.Id == frame.Id && frame is { InstructionIndex: 1, PendingMovementContinuation: null,
            WindowContext: { } context } && context.OwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId && players.At(frame.OwnerSeat).IsAlive &&
        (id == Mianzhu
            ? frame is { SkillId: Mianzhu, TriggerId: "take" } && context.Window == SkillProgramTriggerWindow.TurnEnding &&
                turn.TurnOwnerSeat == frame.OwnerSeat
            : id == Xiangyang && frame is { SkillId: Maozhu.Skill, TriggerId: "reward", MapViewedTop: null,
                MapReward: { SkillId: Xiangyang, GrantId.Length: > 0 } grant } &&
                context is { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } &&
                grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Supports(skillId) || !Current(frame, skillId))
            throw new InvalidOperationException("A map field move requires the newly acquired skill.");
        return Offer(frame, skillId);
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame, Mianzhu) || frame.MapViewedTop is not null)
            throw new InvalidOperationException("Mianzhu must inspect the deck once in its owner's ending phase.");
        if (!draws.EnsureDrawPile()) return SkillProgramStepOutcome.Continue;
        var ids = Top().Select(c => c.Id).ToArray();
        frames.ReplaceTop(frame = frame with { MapViewedTop = Array.AsReadOnly(ids) });
        return Offer(frame, Mianzhu);
    }

    private Card[] Top() => zones.CardsAt(CardLocation.DrawPile).TakeLast(3).Reverse().ToArray();

    private static PromptChoice Option(string action, long frame, string key, string label, int[] cards, int[] targets) =>
        new(new($"{action}.{frame}.{key}"), label, cards, targets,
            new Dictionary<string, string> { ["program-action"] = action });

    private IEnumerable<PromptChoice> FieldMoves(ProgramSkillFrame frame)
    {
        foreach (var owner in players.Players.Where(p => p.IsAlive))
        foreach (var from in new[] { CardLocation.Equipment(owner.Seat), CardLocation.Judgment(owner.Seat) })
        foreach (var card in zones.CardsAt(from))
        {
            bool equip = from.Zone == CardZoneKind.Equipment;
            var face = equip ? snapshots.EquipmentSnapshot(card, frame.OwnerSeat, false) : snapshots.JudgmentSnapshot(card);
            foreach (var target in players.Players.Where(p => p.IsAlive && p.Seat != owner.Seat))
            {
                bool legal = equip ? equipment.CanTransferOwnedEquipmentToFreeSlot(card, from, target.Seat, MoveReason)
                    : payments.CanMoveProgramCardToCorrespondingZone(card, from.Zone, target.Seat);
                if (!legal) continue;
                yield return Option(Move, frame.Id, $"{owner.Seat}.{from.Zone}.{card.Id}.{target.Seat}",
                    $"将{owner.Name}{(equip ? "装备区" : "判定区")}的【{face.DisplayName}】移至{target.Name}",
                    [card.Id], [target.Seat]);
            }
        }
    }

    // At most seven nonempty subsets. A single answer commits the whole selection,
    // so gain reactions cannot change what the owner saw between individual picks.
    private IEnumerable<PromptChoice> TopChoices(ProgramSkillFrame frame)
    {
        var top = Top();
        if (frame.MapViewedTop is not { } viewed || !viewed.SequenceEqual(top.Select(c => c.Id))) yield break;
        for (int mask = 1; mask < (1 << top.Length); mask++)
        {
            var cards = top.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
            if (cards.DistinctBy(c => GetProgramCardCategory(c.Kind)).Count() != cards.Length) continue;
            var ids = cards.Select(c => c.Id).ToArray();
            var names = cards.Select(c => $"第{Array.IndexOf(top, c) + 1}张【{c.DisplayName}】");
            yield return Option(Take, frame.Id, string.Join(".", ids), $"获得{string.Join("、", names)}", ids, []);
        }
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, string id)
    {
        var choices = (id == Mianzhu ? TopChoices(frame) : FieldMoves(frame)).ToList();
        if (choices.Count > 0)
            choices.Add(Option(Pass, frame.Id, id, id == Mianzhu ? "不获得牌" : "不移动", [], []));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id)
    {
        var choices = Options(frame, id);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(id);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, skill.Description,
            choices.SelectMany(c => c.Cards).Distinct().ToArray(), choices.SelectMany(c => c.Targets).Distinct().ToArray(),
            frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramViewContributor(ProgramViewContribution.PrivateCards, 925680)]
    internal IEnumerable<CardSnapshot> Viewed(int viewer)
    {
        if (frames.Top is not ProgramSkillFrame { MapViewedTop: { } viewed } frame || frame.OwnerSeat != viewer ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Mianzhu } prompt ||
            prompt.PlayerSeat != viewer || !Current(frame, Mianzhu)) return [];
        var cards = Top();
        return viewed.SequenceEqual(cards.Select(c => c.Id)) ? cards.Select(snapshots.Snapshot) : [];
    }

    [ProgramAiChoice(SkillProgramEffectOp.ObtainTopByDistinctCategory)]
    internal PromptChoice ChooseTop(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        var values = Top().ToDictionary(c => c.Id, c => CoreNativeAiDecisionsRuntime.GetKeepValue(c, owner));
        return prompt.Choices.OrderByDescending(c => c.Cards.Count).ThenByDescending(c => c.Cards.Sum(id => values[id])).First();
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        bool Ally(int seat) => seat == owner.Seat || facts.SamePublicTeam(owner, players.At(seat));
        return prompt.Choices.FirstOrDefault(c => c.Cards is [var card] && c.Targets is [var target] &&
            zones.GetLocation(card) is { OwnerSeat: { } source } from && Ally(source) != Ally(target) &&
            Ally(target) == (from.Zone == CardZoneKind.Equipment)) ?? prompt.Choices.Single(c => c.Cards.Count == 0);
    }

    [ProgramAnswer(Move, Take, Pass)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: { } id } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || !Current(frame, id) ||
            Options(frame, id).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("The original owner must choose an available field move or a legal viewed subset.");

        prompts.Clear();
        if (id == Mianzhu) frames.ReplaceTop(frame with { MapViewedTop = null });
        if (choice.Cards.Count > 0)
        {
            if (id == Mianzhu)
            {
                var cards = Top().Where(c => choice.Cards.Contains(c.Id)).ToArray();
                moves.MoveCards(cards, CardLocation.DrawPile, CardLocation.Hand(frame.OwnerSeat),
                    new($"skill-program.{id}.obtain"), disclosure: CardMovementDisclosure.FaceDown);
            }
            else
            {
                int cardId = choice.Cards.Single();
                var from = zones.GetLocation(cardId);
                var card = zones.CardsAt(from).Single(c => c.Id == cardId);
                var disclosure = from.Zone == CardZoneKind.Equipment
                    ? equipment.FieldEquipmentTransferDisclosure(card) : CardMovementDisclosure.FaceUp;
                moves.Move(card, from, new(from.Zone, choice.Targets.Single()), MoveReason, disclosure: disclosure);
            }
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        frames.AdvanceProgram(frame.Id);
    }
}
