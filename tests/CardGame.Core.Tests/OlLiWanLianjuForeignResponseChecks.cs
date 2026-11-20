using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLiWanLianjuForeignResponseChecks
{
    private const string Lianju = "ol:lianju", Haoshi = "mobile:shi-haoshi", Driver = "fixture:lianju-incoming-duel";
    private const string Mode = "identity:classic-lianju-foreign-response", Deck = "fixture:lianju-foreign-response-deck";
    private const string Gain = "skill-program.li-wan.lianju.gain";
    private const int Owner = 0, Provider = 1, Recipient = 2, TrickUser = 3;
    private static readonly string[] Generals = ["ol:li-wan", "mobile:shi-lu-su", "fixture:lianju-recipient", "fixture:lianju-trick-user"];

    internal static void IssuedOppositeColorReturnUsesRecipientsOwnOrBorrowedNullificationCold()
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

        EndPlay(game, Owner);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Lianju }, "Li Wan reaches Lianju in her own actual Ending.");
        Activate(game);
        Answer(game, choice => Branch(choice) == "red");
        Answer(game, choice => choice.Targets.SequenceEqual([Recipient]));
        Answer(game, choice => Branch(choice) == "finish");
        EndPlay(game, Provider);
        Require(Next(game) is { PlayerSeat: Provider, SkillPrompt.SkillId: Haoshi }, "Lu Su reaches his actual Haoshi offer.");
        var promise = Facts<LianjuPromiseGrantedEvent>(game).Single();
        var endings = Facts<LianjuEndingReachedEvent>(game);
        var gift = Facts<LiWanPaidEvent>(game).Single(fact => fact.FrameId == promise.FrameId);
        var consumed = Facts<LianjuPromiseConsumedEvent>(game);
        Require(promise is { Source.OwnerSeat: Owner, RecipientSeat: Recipient, IsRed: true } &&
            endings is [{ ActorSeat: Owner } first, { ActorSeat: Provider }] && promise.EndingSerial == first.Serial &&
            promise.ActualTurn == first.ActualTurn && gift is { RecipientSeat: Recipient, Count: 0 } && consumed.Length == 0,
            $"The zero-red gift must survive the intervening Ending. Promise {promise.Source.OwnerSeat}->{promise.RecipientSeat}, " +
            $"red={promise.IsRed}, turn/serial {promise.ActualTurn}/{promise.EndingSerial}, paid seat/count {gift.RecipientSeat}/{gift.Count}, " +
            $"consumed {consumed.Length}, actual seat/turn/serial [{string.Join(", ", endings.Select(ending => $"{ending.ActorSeat}/{ending.ActualTurn}/{ending.Serial}"))}].");

        Activate(game);
        Answer(game, choice => Branch(choice) == "share" && choice.Targets.SequenceEqual([Recipient]));
        var play = Next(game);
        var access = Facts<ShiLsHandGrantEvent>(game).Single();
        Require(play is { PlayerSeat: Recipient, Kind: DecisionKind.PlayCard } && access is { Source.OwnerSeat: Provider, Beneficiary: Recipient },
            "The original Lianju recipient has real Haoshi hand access before their own actual Play.");

        var turn = game.State.TurnNumber;
        var ownCard = game.CreateSnapshot(Recipient).Players[Recipient].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        var foreignCard = game.CreateSnapshot(Provider).Players[Provider].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        Accept(game, new UseProgramSkillCommand(Recipient, Driver, "foreign-duel", [], [TrickUser], game.Revision, play.PromptId));
        while (Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: not Recipient })
            Pass(game);
        var prompt = P(game)!;
        var window = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
        var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == window.ParentFrameId);
        Require(prompt is { PlayerSeat: Recipient, Kind: DecisionKind.Nullification } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([ownCard])) && prompt.Choices.Any(choice => choice.Cards.SequenceEqual([foreignCard])) &&
            duel.Action is { Type: CardActionType.Use, EffectiveKind: CardKind.Duel, ActorSeat: TrickUser } && duel.TargetSeats.SequenceEqual([Recipient]),
            "The original recipient can personally answer the same native foreign Duel with either exact physical cost on their own turn.");

        var beforeResponse = game.CreateCheckpoint();
        Finish(Cold(beforeResponse, content), ownCard, Recipient, foreignCard);
        Finish(Cold(beforeResponse, content), foreignCard, Provider, ownCard);

        void Finish(GameEngine branch, int paidCard, int provider, int otherCard)
        {
            Require(P(branch)?.PromptId == prompt.PromptId, "Cold restores the identical original native response offer.");
            Answer(branch, choice => choice.Parameters.GetValueOrDefault("response") == "nullification" && choice.Cards.SequenceEqual([paidCard]));
            while (Next(branch) is { Kind: DecisionKind.Nullification })
                Pass(branch);
            var action = Facts<CardActionAcceptedEvent>(branch).Single(fact => fact.Action is
                { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, ActorSeat: Recipient }).Action;
            var from = CardLocation.Hand(provider);
            var paid = branch.CardMovements.Single(move => move.CardId == paidCard && move.From == from &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Nullification);
            var discarded = branch.CardMovements.Single(move => move.CardId == paidCard && move.From == CardLocation.Processing &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.NullificationFinished);
            Require(action is { ResponderSeat: Recipient, RequesterSeat: null, PhysicalCards: [var material] } &&
                action.ProviderSeat == provider && action.ParentActionId == duel.Action!.ActionId && material.CardId == paidCard && material.From == from &&
                discarded.Sequence > paid.Sequence && branch.State.TurnNumber == turn &&
                Facts<NullificationRespondedEvent>(branch).Single(fact => fact.WindowFrameId == window.Id) is
                    { ResponderSeat: Recipient, EffectNullified: true, ChainDepth: 1, NullificationCardId: var offset } && offset == paidCard &&
                Facts<CardUseFinishedEvent>(branch).Count(fact => fact.ResolutionId == duel.Id) == 1 &&
                (provider == Recipient || Facts<ShiLsMaterialAuthorizedEvent>(branch).Single(fact => fact.ActionId == action.ActionId) is
                    { Actor: Recipient, CardId: var borrowed, GrantId: var grant } && borrowed == paidCard && grant == access.GrantId),
                "The exact black response belongs to the recipient, uses its original physical provider and truly offsets the original Duel before Ending.");

            EndPlay(branch, Recipient);
            var offer = Next(branch);
            var ending = branch.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
            var reached = Facts<LianjuEndingReachedEvent>(branch).Single(fact => fact.ActorSeat == Recipient);
            Require(offer is { PlayerSeat: Owner, SkillPrompt.SkillId: Lianju } && ending.OwnerSeat == Recipient && ending.TurnNumber == turn &&
                reached.ActualTurn == turn && reached.Serial == promise.EndingSerial + 2 &&
                !Facts<TurnEndedEvent>(branch).Any(fact => fact.TurnNumber == turn),
                "The same pledge is due in the chosen recipient's first actual Ending before that turn ends.");
            Activate(branch);
            var cards = Next(branch);
            Require(cards is { PlayerSeat: Owner, SkillPrompt.SkillId: Lianju } &&
                cards.Choices.SelectMany(choice => choice.Cards).SequenceEqual([paidCard]) &&
                Facts<LianjuPromiseConsumedEvent>(branch).Single() == new LianjuPromiseConsumedEvent(promise.FrameId, ending.Id, reached.Serial),
                $"The exact opposite-color return must offer the true user's black Nullification {paidCard} from provider {provider}. Available [{string.Join(",", cards.Choices.SelectMany(choice => choice.Cards))}].");

            branch = Cold(branch.CreateCheckpoint(), content);
            Require(P(branch)?.PromptId == cards.PromptId, "Cold preserves the exact original Ending and physical card choice.");
            Answer(branch, choice => choice.Cards.SequenceEqual([paidCard]));
            Answer(branch, choice => Branch(choice) == "finish");
            Next(branch);
            var gain = branch.CardMovements.Single(move => move.Reason.Value == Gain);
            Require(gain.CardId == paidCard && gain.From == CardLocation.DiscardPile && gain.To == CardLocation.Hand(Owner) && gain.Sequence > discarded.Sequence &&
                branch.CreateCardZoneDiagnostics().Single(card => card.CardId == otherCard).Location == CardLocation.Hand(provider == Recipient ? Provider : Recipient) &&
                Facts<LianjuPromiseConsumedEvent>(branch).Length == 1 && Facts<LiWanCompletedEvent>(branch).Length == 2,
                "The exact opposite-color entity returns to Li Wan once, while the unused alternative stays with its original holder.");
        }
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        var play = Next(game);
        Require(play.Kind == DecisionKind.PlayCard && play.PlayerSeat == seat, "Only the original turn owner ends their Play phase.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
    }

    private static void Pass(GameEngine game) => Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static GameEngine Cold(GameCheckpoint checkpoint, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), content);

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-li-wan-lianju-foreign-response", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"activations":[{"id":"foreign-duel","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,
                  "targetKind":"otherLiving","usesPerTurn":null,"usesPerPhase":2,"effects":[{"op":"useSelectedActorDuel","target":"owner"}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Driver] = new { name = "决斗见证", description = "令选中的角色向你使用决斗。" } } }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            CharacterFixtureContent.Register(builder, Generals[Owner], Generals[Provider]);
            builder.AddGeneral(new(Generals[Recipient], "联句受领者", "supporter", Driver, "wu", 5));
            builder.AddGeneral(new(Generals[TrickUser], "原决斗使用者", "supporter", "standard:none", "qun", 5));
            builder.AddDeck(new(Deck, "固定梅花无懈", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(1, 8).Select(rank => new ContentDeckPhysicalCard("standard:nullification", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "联句实际回合用牌", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
