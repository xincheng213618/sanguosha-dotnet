using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardMiFuRenChecks
{
    private const string Hero = "card:mi-fu-ren", Mode = "identity:classic-mi-fu-ren";
    private const string Cunsi = "card:cunsi", Yongjue = "card:yongjue";
    private const int Owner = 1, Peer = 2;
    private static readonly string[] Seats = ["fixture:mf-lord", Hero, "fixture:mf-peer", "fixture:mf-other"];

    internal static void Rules()
    {
        var (game, registry) = Open();
        Require(registry.Generals[Hero].SkillIds.SequenceEqual(["card:guixiu", Cunsi]) &&
            Hand(game, Owner).Length == 2, "Yongjue is not a printed skill. Guixiu waits for its owner's turn.");
        Play(game, 0, Hand(game, 0)[0], Owner);
        ResolveSlash(game, 0);
        End(game, 0);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Length == 4 && game.State.Players[Owner].Hp == 2,
            "The first actual turn draws exactly two before granting a skill.");

        var share = Cold(game, registry);
        Appoint(share, Peer);
        Require(Hand(share, Owner).Length == 6 && Hand(share, Peer).Length == 2 && share.State.Players[Owner].Hp == 3,
            "Appointing a peer draws for Mi Furen and resolves Guixiu.");
        End(share, Owner);
        AtPlay(share, Peer);
        var granted = Hand(share, Peer)[0];
        Play(share, Peer, granted, 3);
        Offer(share, Peer);
        Skip(share);
        ResolveSlash(share, Peer);
        Require(!Hand(share, Peer).Contains(granted) && !CanSlash(share, Peer), "Declining leaves the ordinary Slash cost intact.");
        foreach (var seat in new[] { Peer, 3, 0 }) End(share, seat);
        AtPlay(share, Owner);
        Require(Hand(share, Owner).Length == 3 && !share.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Cunsi),
            "A second turn neither repeats Guixiu's draw nor restores the grant.");
        ReplayFourViews(share, registry);

        Appoint(game, Owner);
        Require(Hand(game, Owner).Length == 4 && game.State.Players[Owner].Hp == 3,
            "Self appointment has no draw, but Guixiu still recovers.");
        var used = Hand(game, Owner)[0];
        Play(game, Owner, used, Peer);
        Offer(game, Owner);
        Activate(game);
        var choice = Next(game);
        Require(choice.Choices.Select(Branch).ToHashSet().SetEquals(["refund", "obtain"]) &&
            !game.Submit(new AnswerPromptCommand(Peer, choice.PromptId, choice.Choices[0].Id, game.Revision)).Accepted,
            "Only the actual user can select a material return or quota refund.");
        var obtain = Cold(game, registry);
        Answer(obtain, c => Branch(c) == "obtain");
        ResolveSlash(obtain, Owner);
        Require(Hand(obtain, Owner).Contains(used) && !CanSlash(obtain, Owner) && obtain.State.Players[Peer].Hp == 3 &&
            obtain.CardMovements.Count(m => m.CardId == used && m.From == CardLocation.Processing &&
                m.To == CardLocation.Hand(Owner)) == 1, "Obtaining the original material preserves the hit and consumes one use.");
        ReplayFourViews(obtain, registry);

        Answer(game, c => Branch(c) == "refund");
        ResolveSlash(game, Owner);
        Require(!Hand(game, Owner).Contains(used) && CanSlash(game, Owner) &&
            game.Events.Select(e => e.Payload).OfType<CardUseDebitRefundedEvent>().Count() == 1,
            "A refunded Slash discards its card and permits another Slash.");
        Play(game, Owner, Hand(game, Owner)[0], Peer);
        ResolveSlash(game, Owner);
        Require(!CanSlash(game, Owner) && game.State.Players[Peer].Hp == 2, "A refunded first use is still the first Slash.");
        ReplayFourViews(game, registry);
        EarlierUse();
    }

    private static void EarlierUse()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 6), 48).ToArray();
        var (probe, _) = Open(stock);
        End(probe, 0);
        AtPlay(probe, Owner);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = Open(stock);
        End(game, 0);
        AtPlay(game, Owner);
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        var early = Cold(game, registry);
        Appoint(early, Owner);
        Play(early, Owner, hand[1], Peer);
        Offer(early, Owner);
        Skip(early);
        ResolveSlash(early, Owner);
        Play(early, Owner, hand[2], Peer);
        ResolveSlash(early, Owner);
        Require(early.State.Players[Peer].Hp == 2, "The first fire Slash counted even though the benefit was declined.");

        Play(game, Owner, hand[1], Peer);
        ResolveSlash(game, Owner);
        Appoint(game, Owner);
        Play(game, Owner, hand[2], Peer);
        ResolveSlash(game, Owner);
        Require(game.State.Players[Peer].Hp == 2, "Acquiring Yongjue mid-phase cannot reset the accepted Slash order.");
        ReplayFourViews(game, registry);
    }

    private static bool CanSlash(GameEngine game, int seat) =>
        game.GetLegalActions(seat).Any(a => a.Kind == LegalActionKind.Slash);
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");

    private static void Appoint(GameEngine game, int target)
    {
        UseProgramSkillCommand Grant() => new(Owner, Cunsi, "appoint", [], [target], game.Revision, Next(game).PromptId);
        Accept(game, Grant());
        AtPlay(game, Owner);
        Require(game.Events.Select(e => e.Payload).OfType<SkillsAcquiredEvent>().Any(e =>
            e.SourceSkillId == Cunsi && e.PlayerSeat == target && e.SkillIds.Contains(Yongjue)),
            "The appointed player must acquire Yongjue from Cunsi.");
        Require(!game.Submit(Grant()).Accepted, "Cunsi can only be used once.");
    }

    private static void Offer(GameEngine game, int actor)
    {
        var prompt = Next(game);
        Require(prompt is { SkillPrompt.SkillId: Yongjue } && prompt.PlayerSeat == actor,
            $"The first Slash must offer Yongjue to its user. Received {prompt.Kind}: {prompt.Prompt}.");
    }

    private static void ResolveSlash(GameEngine game, int actor)
    {
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, actor);
    }

    private static void End(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[]? stock = null)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[]? stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mi-fu-ren", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:mi-fu-ren-deck";
            builder.AddDeck(new(deck, "存嗣实牌", 2, 0, [])
            {
                PhysicalCards = stock ?? Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 6), 48).ToArray()
            });
            builder.AddMode(new(Mode, "糜夫人", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
