using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlCaoXiJianxuanDrawChecks
{
    private const string CaoXi = "ol:cao-xi", Jianxuan = "ol:jianxuan", Zenrun = "ol:zenrun";
    private const string Mode = "identity:classic-jianxuan-draw", Deck = "fixture:jianxuan-draw-deck";
    private const string DrawReason = "skill-program.cao-xi.jianxuan.draw";
    private const string TakeReason = "skill-program.sun-hong.zenrun.obtain";
    private const int Owner = 0, Attacker = 1, Recipient = 2, Donor = 3;
    private static readonly string[] Generals = [CaoXi, "fixture:jianxuan-attacker", "fixture:jianxuan-zenrun", "fixture:jianxuan-donor"];

    internal static void ForeignDrawOffersZenrunOnOriginalJianxuanCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var slash = probe.CreateSnapshot(Attacker).Players[Attacker].Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Club, 5);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        EndPlay(game);
        Reach(game, IsAttackerPlay);

        var control = Cold(game, content);
        EndPlay(control);
        Reach(control, IsReplacementOffer);
        Require(control.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single() is
            { Context: { RecipientSeat: Recipient, ActualTurnOwnerSeat: Recipient, ActualPhase.Kind: ActualDiscardRecoveryPhaseKind.Draw },
                Return.Kind: NativeDrawAttemptReturnKind.DrawPhase },
            "The same recipient and registered Zenrun binding can replace a real ordinary Draw from this starting position.");

        var receivedBefore = HandIds(game, Recipient);
        var donorBefore = HandIds(game, Donor);
        Require(receivedBefore.Length == 1 && donorBefore.Length == 1 && game.GetLegalActions(Attacker).Any(action => action.CardId == slash &&
            action.TargetSeats.SequenceEqual([Owner])), "The fixed opening gives the recipient one card, the donor one card, and the attacker an adjacent Slash.");
        Accept(game, new PlayCardCommand(Attacker, slash, [Owner], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.RespondDodge });
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jianxuan } && HasChoice(prompt, "program-action", "activate"));
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jianxuan } && HasChoice(prompt, "recipient", "2"));

        var started = Facts<CaoXiJianxuanStartedEvent>(game).Single();
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slash);
        var damage = game.ResolutionStack.OfType<DamageFrame>().Single(frame => frame.Id == started.DamageFrameId);
        var phase = Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Single(fact => fact.Phase.TurnNumber == started.ActualTurn &&
            fact.Phase is { ActualTurnOwnerSeat: Attacker, ActorSeat: Attacker, Kind: ActualDiscardRecoveryPhaseKind.Play }).Phase;
        Require(damage is { SourceSeat: Attacker, TargetSeat: Owner, Amount: 1 } &&
            Facts<DamageAppliedEvent>(game).Count(fact => fact is { SourceSeat: Attacker, TargetSeat: Owner, Amount: 1 } &&
                fact.SourceCardUseResolutionId == use.ResolutionId) == 1 && Facts<ZenrunPaidEvent>(game).Length == 0,
            "One real Slash paid by the current Play actor has damaged Cao Xi and opened this original Jianxuan.");

        Answer(game, choice => choice.Targets.SequenceEqual([Recipient]));
        Reach(game, prompt => IsReplacementOffer(prompt) || IsAttackerPlay(prompt));
        Require(IsReplacementOffer(P(game)!),
            $"Jianxuan's first foreign Draw1 must offer the recipient's eligible Zenrun before paying from the pile. " +
            $"Observed {game.CardMovements.Count(move => move.Reason.Value == DrawReason && move.To == CardLocation.Hand(Recipient))} physical Jianxuan draw(s).");

        var attempt = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        var program = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == started.FrameId);
        Require(attempt is { Context: { RecipientSeat: Recipient, RequestedCount: 1, ActualTurnOwnerSeat: Attacker },
                Return.Kind: NativeDrawAttemptReturnKind.ProgramOperation } && attempt.Context.ParentFrameId == program.Id &&
            attempt.Context.ActualPhase == phase && attempt.Context.Reason.Value == DrawReason && program.OwnerSeat == Owner &&
            game.CreateSnapshot(Owner).PendingDecision is null && HandIds(game, Recipient).Order().SequenceEqual(receivedBefore.Order()),
            "The original skill owns the unpaid typed Draw1 on the attacker's actual Play phase, exposed only to the recipient.");
        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == Recipient && HasChoice(prompt, "branch", "target"));
        Answer(game, choice => choice.Targets.SequenceEqual([Donor]));
        Reach(game, prompt => prompt.PlayerSeat == Recipient && HasChoice(prompt, "branch", "pick"));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "pick" &&
            choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) &&
            choice.Parameters.GetValueOrDefault("slot-index") == "0" && choice.Cards.Count == 0);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "take");
        Reach(game, prompt => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Zenrun } && HasChoice(prompt, "branch", "block"));

        var material = Facts<ZenrunMaterialCommittedEvent>(game).Single();
        var choiceId = P(game)!.PromptId;
        var paid = Facts<ZenrunPaidEvent>(game).Single();
        Require(paid.AttemptFrameId == attempt.Id && paid.Phase == phase && paid.SourceSeat == Donor && paid.Count == 1 &&
            donorBefore.Contains(material.CardId) && material.From == CardLocation.Hand(Donor) &&
            game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Id == attempt.Id).Replacement?.GainedIds.SequenceEqual([material.CardId]) == true &&
            Facts<CaoXiJianxuanComparedEvent>(game).Length == 0,
            "The same original Draw1 owns one paid replacement entity while awaiting the donor's own choice.");

        game = Cold(game, content);
        Require(P(game)?.PromptId == choiceId && P(game)?.PlayerSeat == Donor &&
            game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Id == attempt.Id).Replacement?.GainedIds.SequenceEqual([material.CardId]) == true,
            "Cold restore keeps the original attempt, same physical gain and exact donor prompt.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "block");
        Reach(game, IsAttackerPlay);
        var returned = Facts<NativeDrawAttemptDecidedEvent>(game).Single(fact => fact.AttemptFrameId == attempt.Id);
        var sequence = game.Events.Select(entry => entry.Payload).Where(fact => fact is
            CaoXiJianxuanDrawPaidEvent or CaoXiJianxuanComparedEvent or CaoXiJianxuanCompletedEvent).ToArray();
        Require(returned == new NativeDrawAttemptDecidedEvent(attempt.Id, started.FrameId, Recipient, 1, true) &&
            sequence is [
                CaoXiJianxuanDrawPaidEvent { Cursor: 1, RecipientSeat: Recipient, ActualDrawCount: 0 } first,
                CaoXiJianxuanComparedEvent { Cursor: 1, RecipientSeat: Recipient, HandCount: 2, Numbers.DrawCount: 2, Repeat: true } firstCompare,
                CaoXiJianxuanDrawPaidEvent { Cursor: 2, RecipientSeat: Recipient, ActualDrawCount: 1 } second,
                CaoXiJianxuanComparedEvent { Cursor: 2, RecipientSeat: Recipient, HandCount: 3, Repeat: false } secondCompare,
                CaoXiJianxuanCompletedEvent completed] &&
            first.FrameId == started.FrameId && firstCompare.FrameId == started.FrameId && second.FrameId == started.FrameId &&
            secondCompare.FrameId == started.FrameId && first.After <= second.Before &&
            completed == new CaoXiJianxuanCompletedEvent(started.FrameId, Recipient, 2) &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId) == 1 && game.State.TurnNumber == started.ActualTurn,
            "One original Jianxuan sees two cards after a replacement with zero pile draws, then three after one normal Draw1, and returns to the original Slash.");
        var moved = game.CardMovements.Where(move => move.Reason.Value is TakeReason or DrawReason).ToArray();
        Require(moved is [var taken, var drawn] && taken.CardId == material.CardId && taken.Reason.Value == TakeReason &&
            taken.From == CardLocation.Hand(Donor) && taken.To == CardLocation.Hand(Recipient) && drawn.Reason.Value == DrawReason &&
            drawn.From == CardLocation.DrawPile && drawn.To == CardLocation.Hand(Recipient) && Facts<ZenrunPaidEvent>(game).Length == 1 &&
            HandIds(game, Recipient).Order().SequenceEqual(receivedBefore.Append(material.CardId).Append(drawn.CardId).Order()) &&
            HandIds(game, Donor).Order().SequenceEqual(donorBefore.Where(id => id != material.CardId).Order()),
            "The same recipient receives the exact replacement card and then one physical pile card during the same Play without a second Zenrun payment.");
    }

    private static bool IsAttackerPlay(PendingDecision prompt) => prompt is { PlayerSeat: Attacker, Kind: DecisionKind.PlayCard };
    private static bool IsReplacementOffer(PendingDecision prompt) => prompt is { PlayerSeat: Recipient, SkillPrompt.SkillId: Zenrun } &&
        HasChoice(prompt, "program-action", "activate");
    private static bool HasChoice(PendingDecision prompt, string key, string value) =>
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault(key) == value);
    private static int[] HandIds(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static void EndPlay(GameEngine game)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restore preserves physical movement and all four original player views.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanSeats = [Owner, Attacker, Recipient, Donor], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        Require(P(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "The fixed identity opening gives Cao Xi the first actual Play.");
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-jianxuan-draw", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, CaoXi);
            var bundle = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = bundle.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description) { Program = bundle.Programs[Zenrun], ProgramPresentation = zenrun });
            builder.AddGeneral(new(Generals[Attacker], "出杀者", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[Recipient], "谮润受领者", "supporter", Zenrun, "wu", 4));
            builder.AddGeneral(new(Generals[Donor], "被取牌者", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定谏旋实体牌", 1, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "谏旋原异席摸牌", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
