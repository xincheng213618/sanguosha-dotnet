using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieCaoChongChecks
{
    private const string General = "card:anniversary-jie-cao-chong", Chengxiang = "card:anniversary-jie-chengxiang", Renxin = "classic:renxin";
    private const string Witness = "fixture:jie-cao-gain-watch", Driver = "fixture:jie-cao-driver", Gujing = "happy:gujing";
    private const string Award = "skill-program." + Chengxiang + ".MoveBoundCards";
    private const string Mode = "identity:classic-fixture-jie-cao-chong", Deck = "fixture:jie-cao-deck";
    private const int Actor = 0, Owner = 1, Protected = 2;
    private static readonly string[] Generals = ["fixture:jie-cao-actor", "fixture:jie-cao-with-watcher", "fixture:jie-cao-protected", "fixture:jie-cao-peer"];

    public static void ExactThirteenAwardRestoresAfterNativeGainCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        Require(classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General) &&
            classic.Generals[General] is { CharacterId: "character:cao-chong", FactionId: "wei", BaseHp: 3, SkillId: Chengxiang } edition &&
            edition.SkillIds.SequenceEqual([Chengxiang, Renxin]), "Classic identity offers the anniversary edition with its exact two skills.");

        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 4), 36).ToArray();
        var (probe, _) = Start(stock);
        var actorHand = View(probe, Actor).Hand.Select(card => card.Id).ToArray();
        var cost = View(probe, Owner).Hand[0].Id;
        stock[actorHand[0] - 1] = new("standard:iron_chain", Suit.Club, 9);
        stock[actorHand[1] - 1] = new("standard:alcohol", Suit.Heart, 8);
        stock[actorHand[2] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[cost - 1] = new("standard:crossbow", Suit.Club, 1);
        var top = Pile(probe).Take(4).ToArray();
        int[] ranks = [6, 7, 8, 9];
        for (var index = 0; index < ranks.Length; index++)
            stock[top[index] - 1] = new(index == 0 ? "standard:crossbow" : "standard:dodge", Suit.Club, ranks[index]);

        var (game, registry) = Start(stock);
        var redirected = Cold(game, registry);
        ReachWeighing(game, redirect: false);
        CheckBranch(Cold(game, registry), [top[0], top[1]], 13, true);
        CheckBranch(game, [top[1]], 7, false);
        ReachWeighing(redirected, redirect: true);
        CheckBranch(redirected, [top[0], top[1]], 13, false, redirectedCard: top[0]);

        void ReachWeighing(GameEngine branch, bool redirect)
        {
            Accept(branch, new UseProgramSkillCommand(Actor, Driver, "strike", [], [Protected], branch.Revision, P(branch)!.PromptId));
            Reach(branch, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Renxin);
            Activate(branch);
            Reach(branch, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => choice.Cards.SequenceEqual([cost])));
            Answer(branch, choice => choice.Cards.SequenceEqual([cost]));
            Settle(branch);
            Require(View(branch, Owner).IsFaceDown && View(branch, Protected).Hp == 1 &&
                branch.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile) == 1,
                "The shared Renxin prevents the actual damage at one HP, discards the original hand equipment and leaves Cao Chong face-down.");

            if (redirect)
            {
                var bone = actorHand[3];
                Accept(branch, new UseProgramSkillCommand(Actor, Gujing, "bone-path", [], [Owner], branch.Revision, P(branch)!.PromptId));
                foreach (var option in new[] { $"card:{bone}", "slot:Weapon", $"abolish:{bone}", "finish" })
                {
                    Reach(branch, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                    Answer(branch, choice => choice.Parameters.GetValueOrDefault("option") == option);
                }
                Settle(branch);
                Require(View(branch, Owner).EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon, 1) == 0,
                    "The actual Gujing payment abolishes Cao Chong's Weapon slot before Chengxiang.");
            }

            Play(branch, actorHand[0], LegalActionKind.IronChain, [Owner]);
            Settle(branch);
            Play(branch, actorHand[1], LegalActionKind.Alcohol, []);
            Settle(branch);
            Play(branch, actorHand[2], LegalActionKind.Slash, [Owner]);
            Reach(branch, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner });
            Answer(branch, choice => choice.Cards.Count == 0);
            Reach(branch, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Chengxiang);
            Require(View(branch, Owner) is { IsFaceDown: true, IsChained: true, Hp: 1 } &&
                branch.Events.Select(entry => entry.Payload).OfType<DamageAppliedEvent>().Single(damage => damage.TargetSeat == Owner) is
                    { SourceSeat: Actor, Amount: 2, Nature: DamageNature.Normal, SourceCardUseResolutionId: not null },
                "Physical Alcohol and Slash apply one native two-point normal damage event without breaking the target's chain.");

            Activate(branch);
            Reach(branch, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => Action(choice) == "select-subset"));
            var reveal = branch.Events.Select(entry => entry.Payload).OfType<ProgramCardsRevealedEvent>().Single(entry => entry.SkillId == Chengxiang);
            var revealedRanks = reveal.Cards.ToDictionary(card => card.Id, card => card.Rank);
            Require(reveal.Cards.Select(card => card.Id).ToHashSet().SetEquals(top) &&
                P(branch)!.Choices.All(choice => choice.Cards.Count > 0 && choice.Cards.Sum(id => revealedRanks[id]) <= 13),
                "One accepted damage trigger reveals exactly the four physical top cards and publishes only nonempty legal subsets.");
        }

        void CheckBranch(GameEngine branch, int[] selected, int total, bool restores, int? redirectedCard = null)
        {
            var frameId = branch.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Chengxiang).Id;
            Answer(branch, choice => Action(choice) == "select-subset" && choice.Cards.ToHashSet().SetEquals(selected));
            Reach(branch, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Witness);
            var awaiting = branch.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == frameId);
            var watcher = branch.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Witness);
            var gain = branch.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>()
                .SingleOrDefault(frame => frame.Id == watcher.WindowContext?.ParentFrameId);
            Require(gain is not null && watcher.TriggerId == "after-gain" && gain.Batch.ParentFrameId == frameId &&
                awaiting.PendingMovementContinuation is { SubjectSeat: Owner } &&
                gain.Batch.Movements.Where(move => move.From == CardLocation.Processing && move.To == CardLocation.Hand(Owner))
                    .Select(move => move.CardId).ToHashSet().SetEquals(selected.Where(id => id != redirectedCard)) &&
                View(branch, Owner) is { IsFaceDown: true, IsChained: true },
                "The actual selected-card gain child pauses on the original Chengxiang frame before state restoration.");
            if (redirectedCard is int weapon)
                Require(branch.CardMovements.Single(move => move.CardId == weapon && move.From == CardLocation.Processing) is
                    { To: var destination, HappyWeiYanGainDestination.RequestedTo: var requested } &&
                    destination == CardLocation.Hand(Actor) && requested == CardLocation.Hand(Owner),
                    "Gujing redirects the selected rank-six weapon to the actor, leaving only seven points actually awarded to Cao Chong.");
            branch = Cold(branch, registry);
            Answer(branch, _ => true);
            if (restores)
            {
                Reach(branch, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Witness);
                var face = branch.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(frame =>
                    frame.ResumeProgramFrameId == frameId && frame.Window == SkillProgramTriggerWindow.CharacterTurnedFaceUp);
                Require(face.OwnerSeat == Owner && View(branch, Owner) is { IsFaceDown: false, IsChained: true },
                    "The native face-up return keeps the character chained until the original binding advances to unchain.");
                branch = Cold(branch, registry);
                Answer(branch, _ => true);
            }
            Settle(branch);

            var result = branch.Events.Select(entry => entry.Payload).OfType<ProgramCardSubsetSelectedEvent>().Single(entry => entry.SkillId == Chengxiang);
            Require(result.RankSum == total && result.CardIds.ToHashSet().SetEquals(selected) &&
                View(branch, Owner).IsFaceDown == !restores && View(branch, Owner).IsChained == !restores &&
                branch.Events.Select(entry => entry.Payload).OfType<ProgramBindingResolvedEvent>().Single(entry =>
                    entry.SkillId == Chengxiang && entry.Window == SkillProgramTriggerWindow.AfterDamageApplied) is { Activated: true, Completed: true },
                "The exact rank threshold restores both states and two damage points still complete only one trigger.");
            Require(top.All(id => branch.CardMovements.Count(move => move.CardId == id && move.From == CardLocation.Processing &&
                move.To == (id == redirectedCard ? CardLocation.Hand(Actor) : selected.Contains(id) ? CardLocation.Hand(Owner) : CardLocation.DiscardPile)) == 1),
                "Selected physical cards enter the hand once and every unselected revealed card is discarded once.");
            AssertSame(branch, GameReplay.Replay(branch.CreateCheckpoint().Options, branch.AcceptedCommands, registry));
        }
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static void Play(GameEngine game, int cardId, LegalActionKind kind, int[] targets)
    {
        var action = game.GetLegalActions(Actor).Single(action => action.CardId == cardId && action.Kind == kind &&
            action.ConversionSource is null && action.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(Actor, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine original, GameEngine replay) => Require(
        original.CardMovements.SequenceEqual(replay.CardMovements) && Enumerable.Range(0, original.PlayerCount).All(seat =>
            SnapshotJson.Serialize(original.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Cold restore and command replay preserve every physical movement and viewer projection.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Actor,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-cao-chong", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General, "classic:cao-chong", "happy:shen-wei-yan");
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{Driver}}","revision":1,"activations":[{"id":"strike","minCards":0,"maxCards":0,
                    "minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                    "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]},
                  {"id":"{{Witness}}","revision":1,"triggers":[
                    {"id":"after-gain","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                     "movementOccurrence":"perBatch","movementReasons":["{{Award}}"],"optional":false,
                     "effects":[{"op":"chooseOption","target":"owner","resultBind":"gain-child","options":[{"id":"continue"}]}]},
                    {"id":"after-face-up","window":"characterTurnedFaceUp","subject":"owner","optional":false,
                     "effects":[{"op":"chooseOption","target":"owner","resultBind":"face-child","options":[{"id":"continue"}]}]}]}]}
                """;
            var presentation = $$"""
                {"schemaVersion":3,"skills":{
                    "{{Driver}}":{"name":"Strike","description":"Fixture damage"},
                    "{{Witness}}":{"name":"Observe","description":"Fixture result pause","optionLabels":{"continue":"继续"} }
                } }
                """;
            var programs = SkillProgramCatalog.Load(rules, presentation).Programs;
            builder.AddSkill(new(Driver, "Strike", "Fixture damage") { Program = programs[Driver] });
            builder.AddSkill(new(Witness, "Observe", "Fixture result pause") { Program = programs[Witness] });
            builder.AddGeneral(new(Generals[Actor], "Actor", "", Driver, "wei", 4, [Gujing]));
            builder.AddGeneral(new(Generals[Owner], "Cao Chong", "", Chengxiang, "wei", 3, [Renxin, Witness]));
            builder.AddGeneral(new(Generals[Protected], "Protected", "", "standard:none", "qun", 3) { InitialHp = 1 });
            builder.AddGeneral(new(Generals[3], "Witness", "", "standard:none", "wu", 4));
            builder.AddDeck(new(Deck, "称象回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "称象回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
