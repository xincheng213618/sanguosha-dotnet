using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuTransferRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    SkillProgramStepOutcome AfterDraw(ProgramSkillFrame frame, int target);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal enum PeiXiuTransferStep { Target, Drawing, Card, Paid }
internal sealed record PeiXiuTransfer(PeiXiuTransferStep Step, int? Target = null, int? CardId = null);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuTransfer? MapTransfer { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuTransferRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ICardZoneQueries zones,
    CoreGameEngineProgramCardPaymentsEntries payments, INativeGivenCardOperations gifts, ICardMovementHistoryQueries records,
    CoreGameEngineProgramAtomicCardMovesEntries atomic, IBoundCardMovementContinuationHost movements,
    IPeiXiuDrawRewards draws, IProgramChildWindows children, ICoreMatchOutcomeWinnerAccess outcome,
    IKernelCreateProgramSkillHostOperations host, IProgramTargetFacts facts) : IPeiXiuTransferRewards
{
    private const string Hanzhong = "ol:map-hanzhong", Pengcheng = "ol:map-pengcheng", Jiangxia = "ol:map-jiangxia";
    private const string Select = "map-transfer-target", Give = "map-transfer-card", Pass = "map-transfer-pass";
    private const int Order = 925610;

    internal static bool Supports(string id) => id is Hanzhong or Pengcheng or Jiangxia;

    private bool Current(ProgramSkillFrame frame, string id) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1, MapDraw: null,
            MapReward: { GrantId.Length: > 0 } grant,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } context } &&
        frames.Top?.Id == frame.Id && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        grant.SkillId == id && Supports(id) && grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Current(frame, skillId) || frame.MapTransfer is not null || frame.PendingMovementContinuation is not null ||
            !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("A map transfer requires its new grant.");
        return Offer(frame, skillId, new(PeiXiuTransferStep.Target));
    }

    private IReadOnlyList<PromptChoice> Materials(ProgramSkillFrame frame, int giver) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, giver, giver, [CardZoneKind.Hand, CardZoneKind.Equipment],
            OwnedCardMoveIntent.Transfer, canSelect: (_, card) => !card.IsGeneralWeapon,
            destination: SkillProgramCardDestination.OwnerHand, destinationSeat: frame.OwnerSeat);

    private PromptChoice[] Options(ProgramSkillFrame frame, string id, PeiXiuTransfer state)
    {
        if (state.CardId is not null || !players.At(frame.OwnerSeat).IsAlive || outcome._winner != Winner.None) return [];
        if (state is { Step: PeiXiuTransferStep.Card, Target: { } giver } && id is Pengcheng or Jiangxia &&
            players.Players.Any(p => p.Seat == giver && p.IsAlive && giver != frame.OwnerSeat))
            return Materials(frame, giver).Select(c => c with
            {
                Id = new($"{Give}.{giver}.{c.Id.Value}"),
                Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Give }
            }).ToArray();
        if (state is not { Step: PeiXiuTransferStep.Target, Target: null }) return [];

        List<PromptChoice> choices = [];
        foreach (var player in players.Players)
        {
            if (!player.IsAlive || player.Seat == frame.OwnerSeat ||
                id == Pengcheng && Materials(frame, player.Seat).Count == 0) continue;
            choices.Add(new(new($"{Select}.{frame.Id}.{player.Seat}"), player.Name,
                [], [player.Seat], new Dictionary<string, string> { ["program-action"] = Select }));
        }
        if (choices.Count > 0)
            choices.Add(new(new($"{Pass}.{frame.Id}"), "不发动", [], [],
                new Dictionary<string, string> { ["program-action"] = Pass }));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id, PeiXiuTransfer state)
    {
        var choices = Options(frame, id, state);
        if (choices.Length == 0)
        {
            frames.ReplaceTop(frame with { MapTransfer = null });
            return SkillProgramStepOutcome.Continue;
        }
        var chooser = state.Target ?? frame.OwnerSeat;
        var skill = content.Skill(id);
        var label = state.Target is null ? skill.Description : $"选择一张牌交给{players.At(frame.OwnerSeat).Name}。";
        frames.ReplaceTop(frame with { MapTransfer = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser, label, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices, TargetSeat = state.Target,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(chooser).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var actor = players.At(prompt.PlayerSeat);
        if (frame.MapTransfer?.Step == PeiXiuTransferStep.Card)
        {
            var owned = zones.CardsAt(CardLocation.Hand(actor.Seat))
                .Concat(zones.CardsAt(CardLocation.Equipment(actor.Seat))).ToDictionary(c => c.Id);
            return prompt.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(owned[c.Cards.Single()], actor)).First();
        }
        var targets = prompt.Choices.Where(c => c.Targets.Count == 1);
        int HandSize(PromptChoice c) => zones.Count(CardLocation.Hand(c.Targets.Single()));
        return frame.MapReward?.SkillId switch
        {
            Hanzhong => targets.Where(c => HandSize(c) > zones.Count(CardLocation.Hand(actor.Seat)))
                .OrderByDescending(HandSize).FirstOrDefault() ?? prompt.Choices.Single(c => c.Targets.Count == 0),
            Jiangxia => targets.OrderByDescending(c => facts.SamePublicTeam(actor, players.At(c.Targets.Single())))
                .ThenBy(HandSize).First(),
            _ => targets.OrderByDescending(c => facts.SamePublicTeam(actor, players.At(c.Targets.Single())) &&
                facts.IsRuleWounded(players.At(c.Targets.Single()))).ThenByDescending(HandSize).First()
        };
    }

    [ProgramAnswer(Select, Give, Pass)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapTransfer: { } state, MapReward.SkillId: { } id,
                PendingMovementContinuation: null } frame || !Current(frame, id) ||
            prompts.Current is not { IsPrivate: true } prompt || prompt.SkillPrompt?.SkillId != id ||
            prompt.PlayerSeat != (state.Target ?? frame.OwnerSeat) || prompt.TargetSeat != state.Target ||
            Options(frame, id, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("A map transfer requires the original chooser, target and current card.");
        prompts.Clear();
        if (choice.Parameters["program-action"] == Give)
        {
            var giver = state.Target!.Value;
            var cardId = choice.Cards.Single();
            var disclosure = choice.Parameters["source-zone"] == nameof(CardZoneKind.Hand)
                ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.FaceUp;
            ProgramStageRuntime.Issue(frames, frame with
            {
                MapTransfer = state with { Step = PeiXiuTransferStep.Paid, CardId = cardId },
                PendingMovementContinuation = new(giver, zones.Count(CardLocation.Hand(giver)), null)
            }, active => atomic.MoveProgramCardsFromMultipleSources([cardId], CardLocation.Hand(active.OwnerSeat),
                new($"skill-program.{id}.give"), disclosure: disclosure, producerFrameId: active.Id,
                afterRequestSettled: gifts.RequestCompletion(active.Id, giver, active.OwnerSeat, [cardId],
                    records.Last()?.Sequence ?? 0)));
            Resume(frame.Id);
            return;
        }
        if (choice.Targets is [var target])
        {
            if (id == Jiangxia)
            {
                frames.ReplaceTop(frame = frame with { MapTransfer = new(PeiXiuTransferStep.Drawing, target) });
                if (draws.DrawFor(frame, target, 2) != SkillProgramStepOutcome.Continue ||
                    AfterDraw(frames.ActiveProgram(frame.Id), target) != SkillProgramStepOutcome.Continue) return;
            }
            else if (id == Pengcheng)
            {
                if (Offer(frame, id, new(PeiXiuTransferStep.Card, target)) != SkillProgramStepOutcome.Continue) return;
            }
            else
            {
                frames.ReplaceTop(frame with { MapTransfer = null });
                var own = CardLocation.Hand(frame.OwnerSeat);
                var other = CardLocation.Hand(target);
                // Swap both complete hands before any movement reaction. Neither side is a Give.
                var ids = zones.CardsAt(own).Concat(zones.CardsAt(other)).Select(c => c.Id).ToArray();
                atomic.MoveProgramCardsFromMultipleSources(ids, other, new($"skill-program.{id}.swap"),
                    destinationForCard: (_, source) => source == own ? other : own,
                    disclosure: CardMovementDisclosure.FaceDown, producerFrameId: frame.Id);
                if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
            }
        }
        else frames.ReplaceTop(frame with { MapTransfer = null });
        frames.AdvanceProgram(frame.Id);
    }

    public SkillProgramStepOutcome AfterDraw(ProgramSkillFrame frame, int target)
    {
        if (!Current(frame, Jiangxia) || frame.PendingMovementContinuation is not null ||
            frame.MapTransfer is not { Step: PeiXiuTransferStep.Drawing, Target: { } giver, CardId: null } || target != giver)
            throw new InvalidOperationException("Jiangxia must return to its original draw recipient.");
        return Offer(frame, Jiangxia, new(PeiXiuTransferStep.Card, target));
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { MapTransfer: { Step: PeiXiuTransferStep.Paid, Target: { } giver,
                CardId: { } }, MapReward.SkillId: { } id } frame || frame.Id != frameId) return false;
        if (!Current(frame, id) || id is not (Pengcheng or Jiangxia) || giver == frame.OwnerSeat ||
            frame.PendingMovementContinuation?.SubjectSeat != giver)
            throw new InvalidOperationException("The map transfer lost its accepted gift.");
        if (children.Begin(frameId, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(frameId) with { MapTransfer = null, PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        if (id == Pengcheng && outcome._winner == Winner.None && players.At(giver) is { IsAlive: true, HasHpValue: true } player &&
            facts.IsRuleWounded(player))
            host.CreateProgramSkillHost().Recover(frameId, frame.OwnerSeat, giver, 1, null, null);
        frames.AdvanceProgram(frameId);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.MapTransfer?.Step == PeiXiuTransferStep.Paid && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapTransfer?.Step == PeiXiuTransferStep.Paid;
}
