using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryXiahouHuiJikunCandidateChecks
{
    private const string Hero = "anniversary:xiahou-hui", Dujun = "anniversary:dujun", Jikun = "anniversary:jikun";
    private const string Driver = "fixture:jikun-candidate-driver";
    private const string Deck = "fixture:jikun-candidate-deck", Mode = "identity:jikun-candidate";
    private const string Discard = "skill-program.fixture:jikun-candidate-driver.DiscardSelected";
    private const string Obtain = "skill-program.anniversary:jikun.random-obtain";
    private const int Owner = 0, Donor = 1, Recipient = 2;
    private static readonly string[] Generals = [Hero, "fixture:jikun-donor", "fixture:jikun-recipient", "fixture:jikun-peer"];

    internal static void FifthLossRequiresAnObtainablePairAndTenthLossCanPayCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Dujun }, "The registered Xiahou Hui chooses her original Dujun partner at setup.");
        Answer(game, choice => choice.Targets.SequenceEqual([Donor]));
        Settle(game);
        var turn = game.State.TurnNumber;

        Use(game, "supply");
        Settle(game);
        var first = PayFive(game);
        var afterFirst = Next(game);
        VerifyLosses(game, first);
        Require(game.CreateSnapshot(Owner).Players.All(player => player.IsAlive && player.HandCount == 0 && player.Equipment.Count == 0),
            "The fifth loss leaves every living participant with neither a hand card nor equipment to obtain.");
        Require(afterFirst is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } && !Facts<XiahouHuiStartedEvent>(game).Any(),
            $"Jikun must return to the original Play when its fifth loss leaves no obtainable pair. Next {afterFirst.Kind}/{afterFirst.SkillPrompt?.SkillId}.");

        Use(game, "stock-peer", targets: [Donor]);
        Settle(game);
        var available = Hand(game, Donor).Single();
        Use(game, "supply");
        Settle(game);
        var second = PayFive(game);
        var offer = Next(game);
        VerifyLosses(game, [.. first, .. second]);
        Require(game.CreateSnapshot(Owner).Players.Select(player => player.HandCount).SequenceEqual([0, 1, 0, 0]) &&
            game.State.TurnNumber == turn && offer is { PlayerSeat: Owner, SkillPrompt.SkillId: Jikun } &&
            offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            "The tenth loss still offers Jikun in the same actual Play, with a different participant holding the unique maximum hand.");
        var loss = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == second[^1].BatchId);
        Activate(game);
        var choose = Next(game);
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Jikun);
        var started = Facts<XiahouHuiStartedEvent>(game).Single();
        Require(choose is { PlayerSeat: Owner, SkillPrompt.SkillId: Jikun } && choose.Choices.Count == 2 &&
            choose.Choices.All(choice => choice.Targets is [var recipient, Donor] && recipient != Owner && recipient != Donor && choice.Cards.Count == 0) &&
            root.WindowContext?.ParentFrameId == loss.Id && root.XiahouHui?.ThresholdSequence == second[^1].Sequence &&
            started.FrameId == root.Id && started.ParentId == loss.Id && started.ThresholdSequence == second[^1].Sequence,
            "Jikun offers only actual recipients of the maximum-hand donor's card and binds the original tenth departure.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(Next(game).PromptId == choose.PromptId && Facts<XiahouHuiStartedEvent>(game).Single() == started &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id).XiahouHui?.ThresholdSequence == second[^1].Sequence &&
            Hand(game, Donor).SequenceEqual([available]),
            "Cold replay retains the same actual entity, loss occurrence and original recipient choice.");
        Answer(game, choice => choice.Targets.SequenceEqual([Recipient, Donor]));
        Settle(game);
        var moved = game.CardMovements.Single(move => move.Reason.Value == Obtain);
        var payment = Facts<XiahouHuiMovedEvent>(game).Single();
        Require(moved.CardId == available && moved.From == CardLocation.Hand(Donor) && moved.To == CardLocation.Hand(Recipient) &&
            payment is { Donor: Donor, Recipient: Recipient, Count: 1 } && payment.FrameId == root.Id && payment.BatchId == moved.BatchId &&
            Hand(game, Donor).Length == 0 && Hand(game, Recipient).SequenceEqual([available]) && game.State.TurnNumber == turn,
            "The original tenth departure produces exactly one physical obtain for the selected recipient and returns to Xiahou Hui's Play.");
        VerifyLosses(game, [.. first, .. second]);
    }

    private static CardMovementRecord[] PayFive(GameEngine game)
    {
        var cards = Hand(game, Owner);
        Require(cards.Length == 5, "The owner has five real physical hand cards before the paid discard.");
        var before = game.CardMovements.Count;
        Use(game, "empty-hand", cards);
        var paid = game.CardMovements.Skip(before).Where(move => move.Reason.Value == Discard).ToArray();
        Require(paid.Length == 5 && paid.Select(move => move.BatchId).Distinct().Count() == 1 &&
            paid.Select(move => move.CardId).Order().SequenceEqual(cards.Order()) &&
            paid.All(move => move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile),
            "The public command pays the five selected original hand entities in one native discard batch.");
        return paid;
    }

    private static void VerifyLosses(GameEngine game, IReadOnlyList<CardMovementRecord> paid)
    {
        var losses = Facts<XiahouHuiLossRecordedEvent>(game).ToArray();
        Require(losses.Select(fact => fact.Count).SequenceEqual(Enumerable.Range(1, paid.Count)) &&
            losses.Select(fact => fact.Sequence).SequenceEqual(paid.Select(move => move.Sequence)) && losses.All(fact => fact.Owner == Owner),
            "Jikun's loss count includes every exact departure independently of whether a benefit can be offered.");
    }

    private static void Use(GameEngine game, string activation, int[]? cards = null, int[]? targets = null) =>
        Accept(game, new UseProgramSkillCommand(Owner, Driver, activation, cards ?? [], targets ?? [], game.Revision, P(game)!.PromptId));

    private static int[] Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jikun-candidate", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"supply","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                   "effects":[{"op":"draw","target":"owner","amount":5}]},
                  {"id":"stock-peer","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                   "effects":[{"op":"draw","target":"selectedTarget","amount":1}]},
                  {"id":"empty-hand","minCards":5,"maxCards":5,"minTargets":0,"maxTargets":0,"sourceZones":["hand"],"targetKind":"anyLiving","usesPerTurn":null,
                   "effects":[{"op":"discardSelected","target":"owner","amount":5}]}]}]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Driver] = new { name = "济困实局准备", description = "摸固定牌并真实弃置五张手牌。" }
                    }
                }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            CharacterFixtureContent.Register(new HeroBuilder(builder), Hero);
            foreach (var general in Generals.Skip(1))
                builder.AddGeneral(new(general, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定实体闪", InitialHandSize: 0, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "济困可获得组合", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class HeroBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
