using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardChenWuDongXiChecks
{
    private const string Hero = "card:chen-wu-dong-xi", Duanxie = "card:duanxie", Fenming = "card:fenming";
    private const string Mode = "identity:classic-chen-wu-dong-xi";
    private static readonly string[] Seats = [Hero, "classic:lu-xun", "fixture:fenming-two", "fixture:fenming-three"];

    internal static void Rules()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        Require(registry.Generals[Hero] is { BaseHp: 4, FactionId: "wu", Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Duanxie, Fenming]), "Chen Wu and Dong Xi use one four-HP Wu general card.");
        var unchained = Cold(game, registry);
        End(unchained, 0);
        AtPlay(unchained, 1);

        var cards = Enumerable.Range(0, 4).Select(seat => Hand(game, seat).Single()).ToArray();
        Require(game.GetLegalActions(0).Single(a => a.ProgramSkillId == Duanxie).SelectableTargetSeats.SequenceEqual([1, 2, 3]) &&
            !game.Submit(Chain(game, 0)).Accepted, "Only the three unchained peers can be selected.");
        Accept(game, Chain(game, 1));
        AtPlay(game, 0);
        Require(game.Events.Select(e => e.Payload).OfType<ProgramChainedStateSetEvent>()
            .Where(e => e.SkillId == Duanxie && e.IsChained).Select(e => e.TargetSeat).SequenceEqual([1, 0]) &&
            Chained(game).SequenceEqual([0, 1]) && !game.Submit(Chain(game, 2)).Accepted,
            "The chosen player enters the chain before the owner, once per Play phase.");
        End(game, 0);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Fenming }, "Chaining enables the optional ending.");
        var ownHand = Cold(game, registry);
        Activate(ownHand);
        Require(Selection(ownHand, 0).Cards.SequenceEqual([cards[0]]), "The owner may inspect their own hand card.");

        Skip(game);
        for (int seat = 1; seat < 4; seat++)
        {
            AtPlay(game, seat);
            End(game, seat);
        }
        AtPlay(game, 0);
        Require(Enumerable.Range(0, 4).All(seat => Hand(game, seat).SequenceEqual([cards[seat]])) &&
            game.GetLegalActions(0).Single(a => a.ProgramSkillId == Duanxie).SelectableTargetSeats.SequenceEqual([2, 3]) &&
            !game.Submit(Chain(game, 1)).Accepted,
            "Declining Fenming leaves every card in place. A chained player cannot be chosen to enter the chain again.");
        Play(game, 0, cards[0]);
        AtPlay(game, 0);
        Accept(game, Chain(game, 2));
        AtPlay(game, 0);
        Require(Chained(game).SequenceEqual([0, 1, 2]), "A chained owner may chain another player on their next Play.");
        End(game, 0);
        Require(Next(game).SkillPrompt?.SkillId == Fenming, "The next ending offers a fresh decision.");
        Activate(game);
        var equipment = Selection(game, 0);
        Require(equipment.Cards.SequenceEqual([cards[0]]) && equipment.Parameters["source-zone"] == "Equipment",
            "The owner's equipment is a legal first discard.");
        Answer(game, _ => true);
        var hidden = Selection(game, 1);
        Require(hidden.Cards.Count == 0 && hidden.Parameters["source-zone"] == "Hand" &&
            game.CreateSnapshot(1).PendingDecision is null && game.CreateSnapshot(0).PrivateRevealedCards is null,
            "A foreign hand remains a private, faceless slot.");
        game = Cold(game, registry);
        Require(!game.Submit(new AnswerPromptCommand(0, Next(game).PromptId, equipment.Id, game.Revision)).Accepted,
            "A stale slot from an earlier holder cannot pay again.");
        Answer(game, _ => true);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "classic:lianying" } &&
            Hand(game, 1).Length == 0 && Hand(game, 2).Length == 1,
            "The second discard pauses for Lianying before the third holder loses a card.");
        game = Cold(game, registry);
        Activate(game);
        Require(Selection(game, 2).Cards.Count == 0, "The original order resumes at the unprocessed holder.");
        Answer(game, _ => true);
        AtPlay(game, 1);
        Require(Hand(game, 1) is [var replacement] && replacement != cards[1] && Hand(game, 2).Length == 0 &&
            Hand(game, 3).SequenceEqual([cards[3]]) && Chained(game).SequenceEqual([0, 1, 2]) &&
            game.CardMovements.Where(m => m.To == CardLocation.DiscardPile).Select(m => m.CardId).SequenceEqual(cards[..3]),
            "One card per chained player is discarded. A child draw does not create another visit.");
        ReplayFourViews(game, registry);
    }

    private static int[] Chained(GameEngine game) => Enumerable.Range(0, 4)
        .Where(seat => game.CreateSnapshot(0).Players[seat].IsChained).ToArray();

    private static PromptChoice Selection(GameEngine game, int holder)
    {
        var p = Next(game);
        Require(p is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Fenming, Choices.Count: 1 } &&
            p.Choices.Single().Parameters.GetValueOrDefault("card-owner-seat") == holder.ToString(),
            $"Expected Fenming at holder {holder}, received {p.Kind} {p.SkillPrompt?.SkillId}.");
        return p.Choices.Single();
    }

    private static UseProgramSkillCommand Chain(GameEngine game, int target) =>
        new(0, Duanxie, "chain", [], [target], game.Revision, Next(game).PromptId);

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-chen-wu-dong-xi", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Seats[1]);
            foreach (var id in Seats[2..])
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:fenming-deck";
            builder.AddDeck(new(deck, "奋命牌堆", 1, 0, [new("standard:crossbow", 36)]));
            builder.AddMode(new(Mode, "陈武董袭", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
