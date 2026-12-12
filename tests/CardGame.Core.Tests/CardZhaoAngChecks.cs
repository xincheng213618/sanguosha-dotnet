using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardZhaoAngChecks
{
    private const string Hero = "card:zhao-ang", Guard = "card:sushou", Rescue = "card:zhongjie";
    private const string Mode = "identity:classic-zhao-ang", Driver = "fixture:za-driver";
    private const int Actor = 0, Owner = 1;
    private static readonly string[] Seats = ["fixture:za-actor", Hero, "fixture:za-first", "fixture:za-second"];

    internal static void Rules()
    {
        var (tie, registry) = Open(0);
        AtPlay(tie, Actor);
        Require(tie.State.Players[Owner] is { Hp: 3, MaxHp: 4 } &&
            Enumerable.Range(0, 4).All(seat => Hand(tie, seat).Length == 4),
            "Zhao Ang starts wounded. A tie for the most cards does not qualify.");
        Dying(tie, registry);
        Exchange();
        SelfRescue();
    }

    private static void Exchange()
    {
        var (game, registry) = Open(3);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Guard }, "A sole lead opens Sushou.");
        var original = Hand(game, Actor);
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, Actor);
        Require(declined.State.Players[Owner].Hp == 3 && Hand(declined, Owner).Length == 4,
            "Declining the trigger has no cost.");

        Activate(game);
        var pending = Next(game);
        var hand = Hand(game, Owner);
        var viewed = game.CreateSnapshot(Owner).PrivateRevealedCards!.Select(c => c.Id).ToArray();
        Require(game.State.Players[Owner].Hp == 2 && hand.Length == 6 && original.Length == 7 &&
            pending is { PlayerSeat: Owner, SkillPrompt.SkillId: Guard, IsPrivate: true } &&
            viewed.Distinct().Count() == 3 && viewed.All(original.Contains) && pending.ValidCardIds.SequenceEqual(viewed) &&
            new[] { 0, 2, 3 }.All(s => game.CreateSnapshot(s) is { PendingDecision: null, PrivateRevealedCards: null }),
            "Lose HP first, draw two, then show only Zhao Ang three of the seven opposing cards.");
        Require(!game.Submit(new AnswerPromptCommand(Actor, pending.PromptId, pending.Choices[0].Id, game.Revision)).Accepted,
            "The observed player cannot answer for Zhao Ang.");
        var pass = Cold(game, registry);
        Finish(pass);
        Require(Hand(pass, Actor).SequenceEqual(original) && Hand(pass, Owner).SequenceEqual(hand),
            "Viewing permits zero swaps.");

        Pick(game, viewed[0]);
        Require(Next(game).ValidCardIds.Order().SequenceEqual(hand.Order()), "The payment must come from the owner's current hand.");
        game = Cold(game, registry);
        Pick(game, hand[0]);
        var one = Next(game);
        Require(!one.ValidCardIds.Contains(viewed[0]) && one.ValidCardIds.Count == 2 &&
            Hand(game, Actor).SequenceEqual(original) && Hand(game, Owner).SequenceEqual(hand),
            "A pending pair is reserved without movement or reuse.");
        var partial = Cold(game, registry);
        Finish(partial);
        Require(Hand(partial, Actor).Contains(hand[0]) && Hand(partial, Owner).Contains(viewed[0]),
            "The exchange may stop below the cap.");
        Pick(game, viewed[1]);
        Pick(game, hand[1]);
        Require(Next(game).Choices is [{ Cards.Count: 0 }], "X prevents a third exchange despite a third viewed card.");
        Finish(game);
        Require(Hand(game, Actor).Order().SequenceEqual(original.Except(viewed[..2]).Concat(hand[..2]).Order()) &&
            Hand(game, Owner).Order().SequenceEqual(hand.Except(hand[..2]).Concat(viewed[..2]).Order()) &&
            game.CreateSnapshot(Owner).PrivateRevealedCards is null, "Exactly the two selected pairs changed hands.");
        Replay(game, registry);
    }

    private static void Pick(GameEngine game, int id)
    {
        Next(game);
        Answer(game, c => c.Cards.SequenceEqual([id]));
    }

    private static void Finish(GameEngine game)
    {
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, Actor);
    }

    private static void Dying(GameEngine game, ContentRegistry registry)
    {
        Use(game, "damage", 2);
        Save(game, 2);
        Use(game, "loss", 2);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Rescue },
            "Only loss of HP offers Zhongjie, not the preceding damage.");
        var declined = Cold(game, registry);
        Skip(declined);
        Save(declined, 2);
        Use(declined, "loss", 3);
        Require(Next(declined).SkillPrompt?.SkillId == Rescue, "Declining does not spend the round quota.");

        var before = Hand(game, 2).Length;
        ActivateRescue(game, 2);
        AtPlay(game, Actor);
        Require(game.State.Players[2].Hp == 1 && Hand(game, 2).Length == before + 1 && Hand(game, Owner).Length == 4,
            "The dying player receives both recovery and the card.");
        Use(game, "loss", 3);
        Save(game, 3);
        for (int seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        if (Next(game).SkillPrompt?.SkillId == Guard) Skip(game);
        Use(game, "loss", 3);
        Require(Next(game).SkillPrompt?.SkillId == Rescue, "A new round renews the shared rescue.");
        ActivateRescue(game, 3);
        AtPlay(game, Actor);
        Replay(game, registry);
    }

    private static void SelfRescue()
    {
        var (game, registry) = Open(3);
        Skip(game);
        Use(game, "loss", Owner);
        Use(game, "loss", Owner);
        AtPlay(game, Actor);
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, Next(game).PromptId));
        Require(Next(game).SkillPrompt?.SkillId == Guard, "A unique lead on one's own Play also qualifies.");
        var before = Hand(game, Owner).Length;
        Activate(game);
        Require(Next(game).SkillPrompt?.SkillId == Rescue && game.State.Players[Owner].Hp == 0,
            "Sushou can put Zhao Ang into dying before its draw.");
        game = Cold(game, registry);
        ActivateRescue(game, Owner);
        AtPlay(game, Owner);
        Require(game.State.Players[Owner].Hp == 1 && Hand(game, Owner).Length == before + 1 + 3 &&
            game.CreateSnapshot(Owner).PrivateRevealedCards is null,
            "Self-rescue draws one. The resumed Sushou draws three using post-rescue HP, without viewing one's own hand.");
        Replay(game, registry);
    }

    private static void ActivateRescue(GameEngine game, int victim)
    {
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Rescue, Choices: [var choice] } &&
            choice.Targets.SequenceEqual([victim]), "Only the dying player may receive Zhongjie.");
        Answer(game, c => c.Targets.SequenceEqual([victim]));
    }

    private static void Use(GameEngine game, string id, int seat)
    {
        AtPlay(game, Actor);
        Accept(game, new UseProgramSkillCommand(Actor, Driver, id, [], [seat], game.Revision, Next(game).PromptId));
    }

    private static void Save(GameEngine game, int seat)
    {
        Require(Next(game) is { Kind: DecisionKind.RescueDying } p && p.PlayerSeat == seat, "Expected ordinary Peach rescue.");
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
        AtPlay(game, Actor);
    }

    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static (GameEngine, ContentRegistry) Open(int draw)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 13, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-zhao-ang", new(1, 0));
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
                  "{{{Driver}}}":{"name":"濒死验证","description":"发起体力流失或伤害。"}
                }}
                """);
            builder.AddSkill(new(Driver, Driver, Driver)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Seats[Actor], Seats[Actor], "", Driver, "wei", 3));
            foreach (var id in Seats[2..])
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 1));
            const string deck = "fixture:za-deck";
            builder.AddDeck(new(deck, "赵昂测试牌堆", 4, draw, [new("standard:peach", 48)]));
            builder.AddMode(new(Mode, "赵昂", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
