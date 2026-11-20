using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileFenyinCounterspellColorChecks
{
    private const string Hero = "mobile:liu-zan", Fenyin = "mobile:fenyin", Driver = "fixture:fenyin-duel";
    private const string Mode = "identity:classic-fenyin-counterspell-color", Deck = "fixture:fenyin-counterspell-deck";
    private const string Draw = "skill-program.mobile:fenyin.Draw";
    private const int Owner = 0, Opponent = 1;
    private static readonly string[] Generals = [Hero, "fixture:fenyin-peer-one", "fixture:fenyin-peer-two", "fixture:fenyin-peer-three"];

    internal static void OwnCounterspellKeepsFrozenColorAndPredecessorCold()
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

        var play = Next(game);
        var hand = game.CreateSnapshot(Owner).Players[Owner].Hand;
        var black = hand.Where(card => card is { Kind: CardKind.Nullification, Suit: Suit.Club }).ToArray();
        var red = hand.Where(card => card is { Kind: CardKind.Nullification, Suit: Suit.Heart }).ToArray();
        Require(play is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } && black.Length >= 2 && red.Length >= 1,
            $"The fixed initial Play supplies the root black material and both reply colors. Initial black/red {black.Length}/{red.Length}.");
        var duelMaterial = black[0].Id;
        var blackReply = black[1].Id;
        var redReply = red[0].Id;
        var firstReply = game.CreateSnapshot(Opponent).Players[Opponent].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        var turn = game.State.TurnNumber;
        var duelAction = game.GetLegalActions(Owner).Single(choice => choice.Kind == LegalActionKind.Duel && choice.CardId == duelMaterial &&
            choice.ConversionSource?.SkillId == Driver && choice.TargetSeats.SequenceEqual([Opponent]));
        Accept(game, new PlayCardCommand(Owner, duelMaterial, duelAction.TargetSeats, game.Revision, play.PromptId, CardKind.Duel)
            { ConversionSource = duelAction.ConversionSource });

        var firstOffer = SeekCounterspell(game, Opponent);
        var chain = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
        var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == chain.ParentFrameId);
        var rootAction = duel.Action ?? throw new InvalidOperationException("The original native Duel lost its accepted action.");
        Require(chain.ChainDepth == 0 && firstOffer.Choices.Any(choice => choice.Cards.SequenceEqual([firstReply])) &&
            rootAction is { Type: CardActionType.Use, ActorSeat: Owner, EffectiveKind: CardKind.Duel, EffectiveIsRed: false,
                PhysicalCards: [{ CardId: var material, EffectiveIsRed: false }] } && material == duelMaterial &&
            Facts<AlternateActualUseColorRecordedEvent>(game) is [{ PreviousActionId: null } record] && record.ActionId == rootAction.ActionId,
            "Liu Zan commits a real black Duel in their own Play as the first use in the color chain.");
        Counterspell(game, firstReply);
        var replyOffer = SeekCounterspell(game, Owner);
        var replyingChain = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
        Require(replyingChain.Id == chain.Id && replyingChain is { ChainDepth: 1, EffectNullified: true, ResponseRuleNode.Action.ActorSeat: Opponent } &&
            replyOffer.Choices.Any(choice => choice.Cards.SequenceEqual([blackReply])) && replyOffer.Choices.Any(choice => choice.Cards.SequenceEqual([redReply])),
            "Another seat offsets the original Duel and the same native chain offers both printed replies to Liu Zan.");

        var beforeReply = game.CreateCheckpoint();
        Verify(Cold(beforeReply, content), blackReply, expectedRed: false);
        Verify(Cold(beforeReply, content), redReply, expectedRed: true);

        void Verify(GameEngine branch, int replyCard, bool expectedRed)
        {
            Require(P(branch)?.PromptId == replyOffer.PromptId, "Cold replay preserves the same counter-counterspell prompt.");
            Counterspell(branch, replyCard);
            var next = Next(branch);
            while (next.Kind is DecisionKind.Nullification or DecisionKind.RespondSlash)
            {
                Answer(branch, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
                next = Next(branch);
            }

            var actual = Facts<CardActionAcceptedEvent>(branch).Single(fact => fact.Action is
                { Type: CardActionType.Response, ActorSeat: Owner, EffectiveKind: CardKind.Nullification }).Action;
            Require(actual is { ProviderSeat: Owner, ResponderSeat: Owner, RequesterSeat: null,
                PhysicalCards: [{ CardId: var id, EffectiveIsRed: var physicalColor, From: var from }] } &&
                actual.ParentActionId == rootAction.ActionId && id == replyCard && physicalColor == expectedRed && from == CardLocation.Hand(Owner) &&
                Facts<NullificationRespondedEvent>(branch).Count(fact => fact is { ChainDepth: 2, EffectNullified: false, ResponderSeat: Owner } &&
                    fact.WindowFrameId == chain.Id && fact.NullificationCardId == replyCard) == 1 &&
                branch.CardMovements.Count(move => move.CardId == replyCard && move.From == from &&
                    move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Nullification) == 1 &&
                branch.CardMovements.Count(move => move.CardId == replyCard && move.From == CardLocation.Processing &&
                    move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.NullificationFinished) == 1 &&
                next is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } && branch.State.TurnNumber == turn &&
                Facts<CardUseFinishedEvent>(branch).Count(fact => fact.ResolutionId == duel.Id) == 1,
                "The exact known-color physical reply truly offsets the first response and returns once to the original Play.");

            var uses = Facts<AlternateActualUseColorRecordedEvent>(branch);
            var grants = Facts<AlternateActualUseColorDrawGrantedEvent>(branch);
            var draws = branch.CardMovements.Where(move => move.Reason.Value == Draw).ToArray();
            Require(uses is [{ PreviousActionId: null } first, { PreviousActionId: not null } second] &&
                first.ActionId == rootAction.ActionId && second.ActionId == actual.ActionId && second.PreviousActionId == first.ActionId &&
                uses.All(use => use.ActualTurn == turn && use.TurnOwnerSeat == Owner && use.ActorSeat == Owner),
                "Only Liu Zan's two real uses enter this exact actual-turn chain. The other actor's intervening response does not become the predecessor.");
            Require(actual.EffectiveIsRed == expectedRed && uses[1].IsRed == expectedRed &&
                (expectedRed ? grants is [var grant] && grant.ActionId == actual.ActionId && grant.PreviousActionId == uses[0].ActionId &&
                    draws is [{ From.Zone: CardZoneKind.DrawPile, To.OwnerSeat: Owner, To.Zone: CardZoneKind.Hand }] : grants.Length == 0 && draws.Length == 0),
                $"The printed {(expectedRed ? "red" : "black")} counterspell must keep its real color on the action and Fenyin record. " +
                $"Action color {actual.EffectiveIsRed?.ToString() ?? "no color"}, recorded color {uses[1].IsRed?.ToString() ?? "no color"}, grants {grants.Length}, ordinary draws {draws.Length}.");
        }
    }

    private static PendingDecision SeekCounterspell(GameEngine game, int seat)
    {
        while (Next(game) is { Kind: DecisionKind.Nullification } prompt)
        {
            if (prompt.PlayerSeat == seat)
                return prompt;
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
        }
        throw new InvalidOperationException($"The native counterspell chain did not reach seat {seat}. Observed {P(game)?.Kind}.");
    }

    private static void Counterspell(GameEngine game, int card) => Answer(game, choice =>
        choice.Parameters.GetValueOrDefault("response") == "nullification" && choice.Cards.SequenceEqual([card]));
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static GameEngine Cold(GameCheckpoint checkpoint, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), content);

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-fenyin-counterspell-color", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"viewAs":[{"id":"duel","inputKinds":["nullification"],"inputSuits":[],
                    "outputKind":"duel","forPlay":true,"forResponse":false,"useOnly":true,"singleCardTrickUse":true}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Driver] = new { name = "实体决斗", description = "将一张手牌当决斗使用。" } } }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            CharacterFixtureContent.Register(new WithDuel(builder), Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "固定同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "固定双色无懈", InitialHandSize: 10, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 52).Select(index =>
                    new ContentDeckPhysicalCard("standard:nullification", index % 2 == 0 ? Suit.Club : Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "奋音实际无懈颜色", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WithDuel(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
