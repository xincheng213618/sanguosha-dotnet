using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieYuJinChecks
{
    private const string General = "card:anniversary-jie-yu-jin";
    private const string Zhenjun = "card:anniversary-jie-zhenjun";
    private const string Mode = "identity:classic-anniversary-jie-yu-jin";
    private const string Deck = "fixture:anniversary-jie-yu-jin-deck";
    private const string ChariotCard = "guandu:equipment-thunder-chariot", ChariotSkill = "guandu:thunder-chariot";
    private const int Owner = 0, PreparationTarget = 1, EndingTarget = 2;
    private static readonly string[] Generals = [General, "fixture:zhenjun-preparation", "fixture:zhenjun-ending", "fixture:zhenjun-last"];

    internal static void Run()
    {
        var stock = Enumerable.Range(0, 36)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var equipmentId = View(probe, EndingTarget).Hand[0].Id;
        var chariotId = View(probe, PreparationTarget).Hand[2].Id;
        stock[equipmentId - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[chariotId - 1] = new(ChariotCard, Suit.Diamond, 9);

        var (game, registry) = Start(stock);
        Require(registry.Generals[General] is { BaseHp: 4, FactionId: "wei" } definition &&
            definition.SkillIds.SequenceEqual([Zhenjun]), "The fixture selects the four-HP Jie Yu Jin edition.");
        var prep = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(window =>
            window.Window == SkillProgramTriggerWindow.TurnStartBeforeNormalFlow);
        Require(prep.OwnerSeat == Owner, "Zhenjun opens at the owner's actual Preparation.");
        Activate(game);
        DiscardFirstTwoHandCards(game, PreparationTarget);
        Reach(game, prompt => HasStep(prompt, "pay") && HasStep(prompt, "draw"));
        Require(Facts<PrepDiscardTargetFrozenEvent>(game).Single() is
                { ActualTurnOwnerSeat: Owner, TargetSeat: PreparationTarget, HandCount: 4, Hp: 2, RequestedCount: 2, RequiredCount: 2 } frozen &&
            frozen.PrepWindowId == prep.Id && Facts<PrepDiscardPaidEvent>(game).Single() is
                { PayerSeat: PreparationTarget, OwnerCost: false, ActualCount: 2, NonEquipmentCount: 2 },
            "Preparation pays the original hand-minus-HP amount before showing either reward.");

        var drawBranch = Cold(game, registry);
        ChooseStep(drawBranch, "draw");
        Reach(drawBranch, prompt => IsPlay(prompt, Owner));
        Require(Facts<PrepDiscardImmediateDrawPaidEvent>(drawBranch).Single() is
                { TargetSeat: PreparationTarget, RequestedCount: 2, ActualCount: 2 } &&
            View(drawBranch, PreparationTarget).HandCount == 4 &&
            !Facts<PrepDiscardEndingIssuedEvent>(drawBranch).Any(),
            "Zhenjun draws the actual discard count for the target before Play and issues no Ending promise.");
        Cold(drawBranch, registry);

        var ownerCard = View(game, Owner).Hand[0].Id;
        ChooseStep(game, "pay");
        Answer(game, choice => IsStep(choice, "card") && choice.Cards.SequenceEqual([ownerCard]));
        Require(P(game)!.Choices is [var finish] && IsStep(finish, "finish"),
            "The owner selects exactly one card even when the target paid two.");
        game = Cold(game, registry);
        ChooseStep(game, "finish");
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(Facts<PrepDiscardPaidEvent>(game).Single(fact => fact.OwnerCost) is
                { PayerSeat: Owner, ActualCount: 1 } &&
            game.CardMovements.Count(move => move.CardId == ownerCard && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile) == 1,
            "The restored payment discards the original one-card cost exactly once.");

        EndPlay(game, Owner);
        Reach(game, IsZhenjunOffer);
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        Require(ending.OwnerSeat == Owner && View(game, EndingTarget).Hand[0].Id == equipmentId,
            "The same turn offers Zhenjun again at the actual Ending and the target still holds the equipment card.");
        Activate(game);
        DiscardFirstTwoHandCards(game, EndingTarget);
        Reach(game, prompt => IsPlay(prompt, PreparationTarget) || HasStep(prompt, "pay") || HasStep(prompt, "draw"));
        Require(IsPlay(P(game)!, PreparationTarget) && Facts<PrepDiscardTargetFrozenEvent>(game).Last() is
                { ActualTurnOwnerSeat: Owner, TargetSeat: EndingTarget } endingTarget && endingTarget.PrepWindowId == ending.Id &&
            Facts<PrepDiscardPaidEvent>(game).Last() is
                { PayerSeat: EndingTarget, OwnerCost: false, ActualCount: 2, NonEquipmentCount: 1 } &&
            Facts<PrepDiscardImmediateBenefitChosenEvent>(game).Count() == 1 &&
            game.CardMovements.Any(move => move.CardId == equipmentId && move.From == CardLocation.Hand(EndingTarget) &&
                move.To == CardLocation.DiscardPile),
            "An actual mixed discard suppresses both rewards even when the equipment came from the target's hand.");

        var equip = game.GetLegalActions(PreparationTarget).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == chariotId);
        Accept(game, new PlayCardCommand(PreparationTarget, chariotId, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, PreparationTarget));
        EndPlay(game, PreparationTarget);
        Reach(game, prompt => IsPlay(prompt, EndingTarget) || IsZhenjunOffer(prompt));
        Require(IsPlay(P(game)!, EndingTarget), "Zhenjun is never offered during other players' actual boundaries.");
        EndPlay(game, EndingTarget);
        Reach(game, prompt => IsPlay(prompt, 3));
        EndPlay(game, 3);
        Reach(game, IsZhenjunOffer);

        Activate(game);
        Answer(game, choice => IsStep(choice, "target") && choice.Targets.SequenceEqual([PreparationTarget]));
        Answer(game, choice => IsStep(choice, "card") && choice.Cards.SequenceEqual([chariotId]));
        ChooseStep(game, "finish");
        Reach(game, prompt => IsPlay(prompt, Owner) || HasStep(prompt, "pay") || HasStep(prompt, "draw"));
        Require(IsPlay(P(game)!, Owner) && Facts<PrepDiscardPaidEvent>(game).Last() is
                { PayerSeat: PreparationTarget, ActualCount: 1, NonEquipmentCount: 0 } &&
            game.CardMovements.Any(move => move.CardId == chariotId && move.From == CardLocation.Equipment(PreparationTarget) &&
                move.To == CardLocation.OutsideGame),
            "Discarding equipped Thunder Chariot records its native destruction as equipment payment and closes without a reward.");
        Cold(game, registry);
    }

    private static void DiscardFirstTwoHandCards(GameEngine game, int target)
    {
        Answer(game, choice => IsStep(choice, "target") && choice.Targets.SequenceEqual([target]));
        Require(P(game)!.Choices.All(choice => choice.Cards.Count == 0) && game.CreateSnapshot(target).PendingDecision == null,
            "The other player's card identities and the private selection remain protected.");
        Answer(game, choice => IsHandSlot(choice, "0"));
        Answer(game, choice => IsHandSlot(choice, "1"));
        ChooseStep(game, "finish");
    }

    private static bool IsHandSlot(PromptChoice choice, string slot) => IsStep(choice, "card") &&
        choice.Parameters.GetValueOrDefault("source-zone") == "Hand" && choice.Parameters.GetValueOrDefault("slot-index") == slot;
    private static bool IsStep(PromptChoice choice, string step) => choice.Parameters.GetValueOrDefault("prep-discard-step") == step;
    private static bool HasStep(PendingDecision prompt, string step) => prompt.Choices.Any(choice => IsStep(choice, step));
    private static void ChooseStep(GameEngine game, string step) => Answer(game, choice => IsStep(choice, step));
    private static bool IsZhenjunOffer(PendingDecision prompt) => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Zhenjun &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Replay restores the same movements and player views at the pending payment or settled boundary.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 13, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < Generals.Length; seat++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral && prompt.PlayerSeat == seat);
            Accept(game, new SelectGeneralCommand(seat, Generals[seat], game.Revision, P(game)!.PromptId));
        }
        Reach(game, IsZhenjunOffer);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-yu-jin", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            foreach (var general in Generals.Skip(1))
                builder.AddGeneral(new(general, general, "", "standard:none", "qun", 2));
            var chariot = CardCatalog.Get(CardKind.ThunderChariot);
            builder.AddCard(new(ChariotCard, chariot.DisplayName, chariot.CategoryName, chariot.Description, chariot.Kind));
            var bundle = CharacterFixtureContent.EmbeddedProgramBundle("guandu-activity");
            var presentation = bundle.Presentations[ChariotSkill];
            builder.AddSkill(new(ChariotSkill, presentation.Name, presentation.Description)
                { Program = bundle.Programs[ChariotSkill], ProgramPresentation = presentation });
            builder.AddDeck(new(Deck, "固定牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界于禁回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
