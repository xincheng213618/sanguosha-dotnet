using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardGongSunDuChecks
{
    private const string Hero = "card:gongsun-du", Anliao = "card:anliao", Zhenze = "card:zhenze";
    private const string Mode = "identity:classic-gongsun-du";
    private const int Owner = 1;
    private static readonly string[] Seats = ["fixture:gsd-lord", Hero, "fixture:gsd-high", "fixture:gsd-low"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Open(stock);
        var lord = Hand(probe, 0);
        stock[lord[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[lord[1] - 1] = new("standard:peach", Suit.Heart, 3);
        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero].SkillIds.SequenceEqual([Zhenze, Anliao]),
            "Gongsun Du has both classic abilities in printed order.");
        Play(game, 0, lord[0]);
        End(game, 0);
        AtPlay(game, Owner);
        Recasts(Cold(game, registry), registry, lord[0]);

        // Owner and lord have exactly as many cards as HP. The other two represent < and >.
        Require(game.State.Players.Select(p => p.Hp).SequenceEqual([3, 4, 5, 1]) &&
            Enumerable.Range(0, 4).Select(s => Hand(game, s).Length).SequenceEqual([3, 4, 4, 4]),
            "Each relation must be evaluated before any discard or change in HP.");
        End(game, Owner);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhenze },
            "The start of Discard offers Zhenze even when no normal discard is required.");
        var skip = Cold(game, registry);
        Skip(skip);
        AtPlay(skip, 2);
        Require(skip.State.Players.Select(p => p.Hp).SequenceEqual([3, 4, 5, 1]), "The comparison is optional.");

        Activate(game);
        Require(Next(game).Choices.Select(c => c.Parameters.GetValueOrDefault("option-id")).ToHashSet()
            .SetEquals(["different", "same"]), "Both comparison modes are legal.");
        var heal = Cold(game, registry);
        Answer(heal, c => c.Parameters.GetValueOrDefault("option-id") == "same");
        AtPlay(heal, 2);
        Require(heal.State.Players.Select(p => p.Hp).SequenceEqual([4, 4, 5, 1]),
            "The wounded lord shares Gongsun Du's relation. Neither unequal peer recovers.");
        ReplayFourViews(heal, registry);

        Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == "different");
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 0 } &&
            game.State.Players.Select(p => p.Hp).SequenceEqual([3, 4, 4, 0]),
            "Resolve losses in seat order and wait for the original rescue.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([lord[1]]));
        AtPlay(game, 2);
        Require(game.State.Players.Select(p => p.Hp).SequenceEqual([3, 4, 4, 1]) && Hand(game, 0).Length == 2 &&
            game.Events.Select(e => e.Payload).OfType<ProgramSkillHpLostEvent>()
                .Where(e => e.SkillId == Zhenze).Select(e => e.TargetSeat).SequenceEqual([2, 3]) &&
            !game.Events.Any(e => e.Payload is DamageAppliedEvent),
            "The Peach changes the lord's hand without adding the lord to the already selected group.");
        ReplayFourViews(game, registry);
    }

    private static void Recasts(GameEngine game, ContentRegistry registry, int equipment)
    {
        var before = Hand(game, Owner);
        Require(!game.Submit(Use(game, 2, before[0])).Accepted,
            "A direct activation cannot substitute an actor's supplied material for a target's card.");
        Accept(game, Use(game, 0));
        var offer = Next(game);
        Require(offer is { SkillPrompt.SkillId: Anliao, PlayerSeat: Owner, IsPrivate: true } &&
            offer.Choices.Count(c => c.Cards.Count == 0) == 3 && offer.Choices.SelectMany(c => c.Cards).SequenceEqual([equipment]) &&
            game.CreateSnapshot(0).PendingDecision is null &&
            !game.Submit(new AnswerPromptCommand(0, offer.PromptId, offer.Choices[0].Id, game.Revision)).Accepted,
            "Foreign hand slots stay opaque while the equipment is visible. Only the actor selects a card.");

        var hidden = Cold(game, registry);
        Answer(hidden, c => c.Cards.Count == 0);
        AtPlay(hidden, Owner);
        Require(Hand(hidden, 0).Length == 2 && Hand(hidden, Owner).Length == before.Length + 1 &&
            hidden.CardMovements.Count(m => m.From == CardLocation.Hand(0) && m.Reason == CardMoveReasons.RecastDiscard) == 1,
            "The hidden card leaves its actual holder. The recast draw goes to the actor.");
        ReplayFourViews(hidden, registry);

        Answer(game, c => c.Cards.SequenceEqual([equipment]));
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Length == before.Length + 1 && game.Events.Any(e => e.Payload is CardRecastEvent
            { ActorSeat: Owner, DrawCount: 1 } result && result.CardId == equipment), "The equipment paid for a native recast.");
        Accept(game, Use(game, Owner));
        Require(Next(game).Choices.All(c => c.Cards.Count == 1), "The owner can identify all of their own cards.");
        Answer(game, c => c.Cards.SequenceEqual([before[0]]));
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Length == before.Length + 1 && !Hand(game, Owner).Contains(before[0]) &&
            game.Events.Count(e => e.Payload is NativeRecastInvocationRecordedEvent
                { InitiatorSeat: Owner, ExecutorSeat: Owner, PrimaryCount: 1, ActualDrawCount: 1 }) == 2 &&
            !game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Anliao) && !game.Submit(Use(game, 2)).Accepted,
            "Two living Qun players allow exactly two actions, even against different holders.");
        End(game, Owner);
        Require(Next(game).SkillPrompt?.SkillId == Zhenze, "Anliao ends at the usual discard boundary.");
        Skip(game);
        foreach (var seat in new[] { 2, 3, 0 })
        {
            AtPlay(game, seat);
            End(game, seat);
        }
        AtPlay(game, Owner);
        Require(game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Anliao),
            "A new Play phase refreshes the two-use allowance.");
        ReplayFourViews(game, registry);
    }

    private static UseProgramSkillCommand Use(GameEngine game, int target, params int[] cards) =>
        new(Owner, Anliao, "recast", cards, [target], game.Revision, Next(game).PromptId);

    private static void End(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], PlayerCount = 4, HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } prompt)
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Seats[prompt.PlayerSeat], game.Revision, prompt.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-gongsun-du", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            // Loading a consumer enables semantic native recast facts without giving its skills to any seat.
            CharacterFixtureContent.Register(builder, Hero, "ol:li-yi");
            builder.AddGeneral(new(Seats[0], Seats[0], "", "standard:none", "wei", 4) { InitialHp = 2 });
            builder.AddGeneral(new(Seats[2], Seats[2], "", "standard:none", "qun", 5));
            builder.AddGeneral(new(Seats[3], Seats[3], "", "standard:none", "shu", 4) { InitialHp = 1 });
            const string deck = "fixture:gsd-deck";
            builder.AddDeck(new(deck, "公孙度牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "公孙度", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
