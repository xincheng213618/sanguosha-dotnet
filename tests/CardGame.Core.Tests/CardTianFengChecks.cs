using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardTianFengChecks
{
    private const string Hero = "card:tian-feng", Sijian = "card:sijian", Suishi = "card:suishi";
    private const string Mode = "identity:classic-tian-feng", Driver = "fixture:tf-driver";
    private const int Actor = 0, Owner = 1, Ally = 2, Other = 3;
    private static readonly string[] Seats = ["fixture:tf-actor", Hero, "fixture:tf-ally", "fixture:tf-other"];

    internal static void Rules()
    {
        DyingAndRescue();
        DeathAndLastHand();
        LastHandByUse();
    }

    private static void LastHandByUse()
    {
        var (game, registry) = Open("wei", "standard:crossbow");
        int weapon = Hand(game, Actor)[0];
        Play(game, Actor, weapon);
        AtPlay(game, Actor);
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, Next(game).PromptId));
        AtPlay(game, Owner);
        var hand = Hand(game, Owner);
        foreach (var id in hand)
        {
            AtPlay(game, Owner);
            Play(game, Owner, id);
        }
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Sijian } && Hand(game, Owner).Length == 0,
            "Playing the last card triggers Sijian. Earlier equipment replacements did not.");
        Activate(game);
        Next(game);
        Answer(game, c => c.Targets.SequenceEqual([Actor]));
        Require(Next(game).Choices.Count(c => c.Cards.SequenceEqual([weapon])) == 1,
            "The equipped weapon is a visible choice alongside hidden hand slots.");
        Answer(game, c => c.Cards.SequenceEqual([weapon]));
        AtPlay(game, Owner);
        Require(game.CardMovements.Any(m => m.CardId == weapon && m.From.Zone == CardZoneKind.Equipment &&
            m.To == CardLocation.DiscardPile) && Hand(game, Actor).Length == 3,
            "Discarding equipment leaves every card in the target's hand.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void DyingAndRescue()
    {
        var (game, registry) = Open("qun", "standard:peach");
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "qun" } hero &&
            hero.SkillIds.SequenceEqual([Sijian, Suishi]), "Classic Tian Feng has the original skill order.");
        var original = Hand(game, Owner);
        Use(game, "loss", Other);
        Save(game, Other);
        Require(Hand(game, Owner).SequenceEqual(original), "HP loss has no damage source.");
        var draw = Pile(game)[0];
        Use(game, "damage", Other);
        Require(Next(game).Kind == DecisionKind.RescueDying &&
            Hand(game, Owner).ToHashSet().SetEquals(original.Append(draw)),
            "The attacker's faction alone matters on entry. Draw before the first Peach.");
        game = Cold(game, registry);
        Save(game, Other);
        Use(game, "damage", Ally);
        Save(game, Ally);
        Require(Hand(game, Owner).Length == original.Length + 2, "Survival never pays a death cost.");
        for (int i = 0; i < 3; i++) Use(game, "damage", Owner);
        Save(game, Owner);
        Require(Hand(game, Owner).Length == original.Length + 1, "Tian Feng's own dying entry cannot draw.");
        ReplayFourViews(game, registry);
    }

    private static void Save(GameEngine game, int victim)
    {
        Require(Next(game) is { Kind: DecisionKind.RescueDying } ask && ask.PlayerSeat == victim,
            "The current victim can use a Peach.");
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
        AtPlay(game, Actor);
    }

    private static void DeathAndLastHand()
    {
        var (game, registry) = Open("wei", "standard:dodge");
        var hand = Hand(game, Owner);
        var foreign = Cold(game, registry);
        Use(foreign, "damage", Other);
        AtPlay(foreign, Actor);
        Require(!foreign.State.Players[Other].IsAlive && Hand(foreign, Owner).SequenceEqual(hand),
            "Neither the victim nor the damage source shares Tian Feng's faction.");
        ReplayFourViews(foreign, registry);

        Use(game, "damage", Ally);
        var payment = Next(game);
        Require(!game.State.Players[Ally].IsAlive && payment is { PlayerSeat: Owner, IsPrivate: true, SkillPrompt.SkillId: Suishi } &&
            payment.ValidCardIds.ToHashSet().SetEquals(hand) && payment.Choices.All(c => c.Cards.Count == 1) &&
            game.CreateSnapshot(Other).PendingDecision is null &&
            !game.Submit(new AnswerPromptCommand(Actor, payment.PromptId, payment.Choices[0].Id, game.Revision)).Accepted,
            "A same-faction victim compels a private discard. A different-faction killer grants no draw.");
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        Require(Next(game).Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "finish-owned-cards") &&
            Hand(game, Owner).SequenceEqual(hand), "The first choice enables finishing, leaving all cards untouched.");
        game = Cold(game, registry);
        var one = Cold(game, registry);
        Answer(one, c => c.Parameters.GetValueOrDefault("program-action") == "finish-owned-cards");
        AtPlay(one, Actor);
        Require(Hand(one, Owner).ToHashSet().SetEquals(hand.Skip(1)) && one.State.Players[Owner].Hp == 3,
            "Discarding just one card is legal. Keeping a hand does not offer Sijian.");
        ReplayFourViews(one, registry);

        foreach (var id in hand.Skip(1))
        {
            Next(game);
            Answer(game, c => c.Cards.SequenceEqual([id]));
        }
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Sijian } &&
            Hand(game, Owner).Length == 0 && game.State.Players[Owner].Hp == 3,
            "Losing the entire hand in a single discard produces one Sijian offer.");
        var discards = game.CardMovements.Where(m => m.From == CardLocation.Hand(Owner) &&
            m.To == CardLocation.DiscardPile).ToArray();
        Require(discards.Select(m => m.CardId).ToHashSet().SetEquals(hand) && discards.Select(m => m.BatchId).Distinct().Count() == 1,
            "Suishi discards every chosen card in the same batch.");
        var skip = Cold(game, registry);
        Skip(skip);
        AtPlay(skip, Actor);
        var before = Hand(game, Other);
        Require(Hand(skip, Other).SequenceEqual(before), "Declining Sijian leaves other hands intact.");
        Activate(game);
        Require(Next(game).Choices.All(c => c.Targets is [Actor or Other]), "Cannot target the owner or a dead character.");
        Answer(game, c => c.Targets.SequenceEqual([Other]));
        var slots = Next(game);
        Require(slots.PlayerSeat == Owner && slots.Choices.Count == before.Length && slots.Choices.All(c => c.Cards.Count == 0) &&
            game.CreateSnapshot(Owner).PrivateRevealedCards is null, "Choosing a foreign hand card gives only hidden slots.");
        game = Cold(game, registry);
        Answer(game, _ => true);
        AtPlay(game, Actor);
        Require(Hand(game, Other).Length == before.Length - 1 && game.CardMovements.Count(m =>
            m.From == CardLocation.Hand(Other) && m.To == CardLocation.DiscardPile) == 1,
            "One hidden slot is discarded. Return through the same death and damage frames.");
        ReplayFourViews(game, registry);
    }

    private static void Use(GameEngine game, string activation, int victim)
    {
        AtPlay(game, Actor);
        Accept(game, new UseProgramSkillCommand(Actor, Driver, activation, [], [victim], game.Revision, Next(game).PromptId));
    }

    private static (GameEngine, ContentRegistry) Open(string faction, string stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(faction, stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 13, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, Actor);
        return (game, registry);
    }

    private sealed class Fixture(string faction, string stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-tian-feng", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.LoadCurrent($$$"""
                {"skills":[{"id":"{{{Driver}}}","revision":1,"activations":[
                  {"id":"loss","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"loseHp","target":"selectedTarget","amount":1}]},
                  {"id":"damage","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}
                ]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                  "{{{Driver}}}":{"name":"田丰验证","description":"分别造成伤害或令目标失去体力。"}
                }}
                """);
            builder.AddSkill(new(Driver, Driver, Driver)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Seats[Actor], Seats[Actor], "", Driver, faction, 4));
            builder.AddGeneral(new(Seats[Ally], Seats[Ally], "", "standard:none", "qun", 1));
            builder.AddGeneral(new(Seats[Other], Seats[Other], "", "standard:none", "wei", 1));
            const string deck = "fixture:tf-deck";
            builder.AddDeck(new(deck, "田丰测试牌堆", 4, 0, [new(stock, 48)]));
            builder.AddMode(new(Mode, "田丰", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
