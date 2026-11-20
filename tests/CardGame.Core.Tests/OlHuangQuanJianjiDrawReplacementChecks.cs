using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlHuangQuanJianjiDrawReplacementChecks
{
    private const string Hero = "ol:huang-quan", Dianhu = "ol:dianhu", Jianji = "ol:jianji", Zenrun = "ol:zenrun";
    private const string Activation = "draw-and-offer-exact-card", Mode = "identity:classic-jianji-draw", Deck = "fixture:jianji-draw-deck";
    private const string Draw = "program.jianji.draw", Take = "skill-program.sun-hong.zenrun.obtain", Compensation = "skill-program.sun-hong.zenrun.compensation";
    private const int Owner = 0, Recipient = 1, Donor = 2, Marked = 3;
    private static readonly string[] Generals = [Hero, "fixture:jianji-recipient", "fixture:jianji-donor", "fixture:jianji-marked"];

    internal static void RecipientMayReplaceDrawWithoutUseRightForObtainedCardCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Dianhu }, "OL Huang Quan opens the actual Dianhu designation.");
        Answer(game, choice => choice.Targets.SequenceEqual([Marked]));
        Settle(game);

        var existing = Player(game, Recipient).Hand.Single().Id;
        var original = Player(game, Donor).Hand.Single().Id;
        var start = game.CreateCheckpoint();
        Invoke(game);
        if (Next(game) is { PlayerSeat: Recipient, SkillPrompt.SkillId: Zenrun })
            Skip(game);
        var offer = Next(game);
        var paid = Facts<HuangQuanDrawPaidEvent>(game).Single(fact => fact.Source.SkillId == Jianji);
        var drawn = Moves(game, Draw).Single();
        Require(offer is { PlayerSeat: Recipient, SkillPrompt.SkillId: Jianji } && offer.IsPrivate &&
            paid is { RecipientSeat: Recipient, CardCount: 1 } && drawn.From == CardLocation.DrawPile &&
            drawn.To == CardLocation.Hand(Recipient) && drawn.CardId != existing &&
            offer.Choices.Where(choice => choice.Cards.Count != 0).All(choice => choice.Cards.SequenceEqual([drawn.CardId])),
            "Declining replacement lets the recipient use only the actual newly drawn card, even with another printed Slash in hand.");

        game = Cold(game.CreateCheckpoint(), content);
        Require(P(game)?.PromptId == offer.PromptId, "Cold restore preserves the recipient's original exact-card offer.");
        Answer(game, choice => choice.Cards.SequenceEqual([drawn.CardId]) && choice.Targets.SequenceEqual([Donor]));
        if (Next(game) is { PlayerSeat: Donor, Kind: DecisionKind.RespondDodge })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        Settle(game);
        var used = Facts<JianjiUseIssuedEvent>(game).Single().Receipt;
        var action = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action.ActionId == used.ActionId).Action;
        Require(used.ProgramFrameId == paid.FrameId && action is { ActorSeat: Recipient, ProviderSeat: Recipient, Type: CardActionType.Use } &&
            action.PhysicalCards is [var material] && material.CardId == drawn.CardId &&
            Facts<JianjiUseReturnedEvent>(game).Single().Receipt.ActionId == used.ActionId &&
            Facts<HuangQuanCompletedEvent>(game).Count(fact => fact.FrameId == paid.FrameId) == 1 &&
            !game.GetLegalActions(Owner).Any(choice => choice.ProgramSkillId == Jianji),
            "The recipient accepts one real native Slash with the exact card and returns to Huang Quan's once-used Play activation.");

        game = Cold(start, content);
        Invoke(game);
        var replacement = Next(game);
        Require(replacement is { PlayerSeat: Recipient, SkillPrompt.SkillId: Zenrun } && Moves(game, Draw).Length == 0,
            $"OL Jianji must offer the recipient their own native Draw1 replacement before paying any physical draw. Observed {replacement.Kind}/{replacement.SkillPrompt?.SkillId} at seat {replacement.PlayerSeat}, physical draws {Moves(game, Draw).Length}.");
        var attempt = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == attempt.Context.ParentFrameId);
        Require(parent is { OwnerSeat: Owner, SkillId: Jianji } && parent.SelectedTargetSeats.SequenceEqual([Recipient]) &&
            attempt.Context is { RecipientSeat: Recipient, RequestedCount: 1 } && attempt.Context.Reason.Value == Draw &&
            attempt.Return.Kind == NativeDrawAttemptReturnKind.ProgramOperation,
            "The requested Draw belongs to the original Huang Quan activation while the other seat owns its replacement.");
        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == Recipient && prompt.Choices.Any(choice => Branch(choice) == "target"));
        Answer(game, choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([Donor]));
        Reach(game, prompt => prompt.PlayerSeat == Recipient && prompt.Choices.Any(choice => Branch(choice) == "pick"));
        Answer(game, choice => Branch(choice) == "pick" && choice.Cards.Count == 0 &&
            choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand));
        Reach(game, prompt => prompt.PlayerSeat == Recipient && prompt.Choices.Any(choice => Branch(choice) == "take"));
        Answer(game, choice => Branch(choice) == "take");
        Reach(game, prompt => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Zenrun } && prompt.Choices.Any(choice => Branch(choice) == "draw"));
        var compensation = P(game)!;
        game = Cold(game.CreateCheckpoint(), content);
        Require(P(game)?.PromptId == compensation.PromptId && game.ResolutionStack.OfType<NativeDrawAttemptFrame>()
            .Single(frame => frame.Id == attempt.Id).Replacement?.GainedIds.SequenceEqual([original]) == true,
            "Cold restore keeps the paid replacement's original physical card and its donor's compensation decision.");
        Answer(game, choice => Branch(choice) == "draw");
        var resumed = Next(game);
        var taken = Moves(game, Take).Single();
        var compensated = Moves(game, Compensation).Single();
        Require(resumed is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } && taken.CardId == original &&
            taken.From == CardLocation.Hand(Donor) && taken.To == CardLocation.Hand(Recipient) &&
            compensated.From == CardLocation.DrawPile && compensated.To == CardLocation.Hand(Donor) &&
            Player(game, Recipient).Hand.Any(card => card.Id == original && card.Kind == CardKind.Slash) && Moves(game, Draw).Length == 0 &&
            Facts<NativeDrawAttemptDecidedEvent>(game).Single(fact => fact.AttemptFrameId == attempt.Id) ==
                new NativeDrawAttemptDecidedEvent(attempt.Id, parent.Id, Recipient, 1, true) &&
            Facts<HuangQuanDrawPaidEvent>(game).Single(fact => fact.FrameId == parent.Id) is { RecipientSeat: Recipient, CardCount: 0 } &&
            Facts<HuangQuanCompletedEvent>(game).Count(fact => fact.FrameId == parent.Id) == 1 &&
            Facts<JianjiUseIssuedEvent>(game).Length == 0 && !game.GetLegalActions(Owner).Any(choice => choice.ProgramSkillId == Jianji),
            "The restored replacement compensates the donor once, keeps the obtained Slash and returns without publishing an exact-drawn-card use.");
    }

    private static void Invoke(GameEngine game)
    {
        var action = game.GetLegalActions(Owner).Single(choice => choice.ProgramSkillId == Jianji && choice.ProgramActivationId == Activation);
        Require(action.SelectableTargetSeats.Order().SequenceEqual([Recipient, Donor, Marked]), "OL Jianji publishes every other living seat in the actual Play phase.");
        Accept(game, new UseProgramSkillCommand(Owner, Jianji, Activation, [], [Recipient], game.Revision, P(game)!.PromptId));
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static CardMovementRecord[] Moves(GameEngine game, string reason) => game.CardMovements.Where(move => move.Reason.Value == reason).ToArray();
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static GameEngine Cold(GameCheckpoint checkpoint, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), content);

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-jianji-draw", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var bundle = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = bundle.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description) { Program = bundle.Programs[Zenrun], ProgramPresentation = zenrun });
            builder.AddGeneral(new(Generals[Recipient], "摸牌受领者", "supporter", Zenrun, "wu", 6));
            builder.AddGeneral(new(Generals[Donor], "原牌持有者", "supporter", "standard:none", "wei", 6));
            builder.AddGeneral(new(Generals[Marked], "点虎目标", "supporter", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "固定杀", InitialHandSize: 1, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 12).Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "谏计原生摸牌", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
