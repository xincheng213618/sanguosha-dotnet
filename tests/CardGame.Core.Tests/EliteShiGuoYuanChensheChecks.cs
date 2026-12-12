using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class EliteShiGuoYuanChensheChecks
{
    private const string First = "card:elite-i-shi-chenshe", Second = "card:elite-ii-shi-chenshe", Mobile = "mobile:shi-chenshe";
    private const string Mode = "identity:classic-elite-shi-guo-yuan", Deck = "fixture:elite-chenshe-deck";
    private const int Source = 0, Victim = 1, Helper = 2, Owner = 3;

    internal static void SuitColorAndLimitedAttemptCold()
    {
        Check("card:elite-i-shi-guo-yuan", First, Suit.Heart, succeeds: true);
        Check("card:elite-i-shi-guo-yuan", First, Suit.Diamond, succeeds: false);
        Check("card:elite-ii-shi-guo-yuan", Second, Suit.Diamond, succeeds: true);
        Check("card:elite-iii-shi-guo-yuan", Second, Suit.Diamond, succeeds: true);
        Check("card:elite-ii-shi-guo-yuan", Second, Suit.Spade, succeeds: false);
        Check("mobile:shi-guo-yuan", Mobile, Suit.Diamond, succeeds: false);
    }

    private static void Check(string hero, string skill, Suit victimSuit, bool succeeds)
    {
        var (game, registry) = Start(hero, victimSuit);
        var limited = skill != Mobile;
        var definition = registry.Skills[skill];
        var initialSkills = Skills();
        Require(initialSkills.Contains(skill) && definition.Tags.HasFlag(SkillTag.Limited) == limited &&
            definition.Program!.Triggers.Single().Id == "other-dying",
            $"{hero} must expose the correct Chenshe edition and limited-skill tag.");
        Duel(game, Source);
        Settle(game);
        Require(View(game, Victim).Hp == 1, "The first Duel wounds a two-HP victim without entering dying.");
        Duel(game, Source);
        Require(Next(game) is { PlayerSeat: Owner } offer && offer.SkillPrompt?.SkillId == skill &&
            View(game, Victim).Hp == 0, "Chenshe is offered on another player's actual dying entry.");
        Activate(game);
        Next(game);
        var started = Facts<ShiGyStartedEvent>(game).Single(e => e.TriggerId == "other-dying");
        Require(started.Source.SkillId == skill && started.Source.OwnerSeat == Owner,
            "The offer must run on the edition's real skill instance.");
        int[] payers = [Owner, Victim, Source];
        foreach (var payer in payers)
        {
            var prompt = Next(game);
            Require(prompt.IsPrivate && prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill &&
                prompt.Choices.Count > 0 && prompt.Choices.All(choice => choice.Parameters["branch"] == "discard" &&
                    choice.Parameters["card-owner-seat"] == payer.ToString() && choice.Cards.Count == (payer == Owner ? 1 : 0)),
                "Guo Yuan selects his own visible card, then opaque hand slots of the victim and actual source.");
            if (payer == Source) game = Cold(game, registry);
            Answer(game, choice => choice.Parameters["slot-index"] == "0");
        }

        Next(game);
        var paid = Facts<ShiGyDiscardPaidEvent>(game).Where(e => e.FrameId == started.FrameId).Select(e => e.Card).ToArray();
        Require(paid.Select(card => card.OwnerSeat).SequenceEqual(payers) &&
            paid.Select(card => card.Suit).SequenceEqual([Suit.Heart, victimSuit, Suit.Heart]) &&
            paid.All(card => game.CardMovements.Count(move => move.Sequence == card.Sequence && move.CardId == card.CardId &&
                move.From == CardLocation.Hand(card.OwnerSeat) && move.To == CardLocation.DiscardPile) == 1),
            "The restored request must retain both earlier costs and discard the third real card once.");
        if (succeeds)
        {
            Settle(game);
            Require(View(game, Victim) is { Hp: 2, MaxHp: 2 } && Skills().SetEquals(initialSkills.Except([skill])) &&
                Facts<ShiGyRescueIssuedEvent>(game).Single() == new ShiGyRescueIssuedEvent(started.FrameId, Victim, 2) &&
                Facts<ShiGyChensheLostEvent>(game).Single() == new ShiGyChensheLostEvent(started.FrameId, Owner) &&
                !Facts<DyingResponseEvent>(game).Any(e => e.UsedPeach),
                $"{hero} must heal to maximum HP and lose exactly its own Chenshe without consuming a Peach.");
        }
        else
        {
            RescueWithPeach(game);
            Settle(game);
            Require(View(game, Victim).Hp == 1 && Skills().SetEquals(initialSkills) && !Facts<ShiGyRescueIssuedEvent>(game).Any() &&
                !Facts<ShiGyChensheLostEvent>(game).Any(),
                "Failing the comparison leaves the skill in place and only the helper's Peach heals the victim.");
            game = Cold(game, registry);
            for (var seat = Source; seat < Helper; seat++)
            {
                Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
                Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat + 1,
                    "The next attack must take place on a different actual turn.");
            }
            Duel(game, Helper);
            if (!limited)
            {
                Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Mobile },
                    "The ordinary mobile skill remains available after a failed suit match.");
                Skip(game);
            }
            RescueWithPeach(game);
            Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Helper } &&
                Facts<DyingResolvedEvent>(game).Count(e => e.VictimSeat == Victim && e.Survived) == 2 &&
                Facts<ShiGyDiscardPaidEvent>(game).Count() == 3 && Facts<DyingResponseEvent>(game).Count(e => e.UsedPeach) == 2,
                "An elite failure spends the whole-game attempt even after the turn and damage source change.");
        }
        game = Cold(game, registry);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        HashSet<string> Skills() => View(game, Owner).Skills!.Select(s => s.ContentId!).ToHashSet();
    }

    private static void Duel(GameEngine game, int actor)
    {
        var duel = game.GetLegalActions(actor).First(a => a.Kind == LegalActionKind.Duel && a.TargetSeats.SequenceEqual([Victim]));
        Accept(game, new PlayCardCommand(actor, duel.CardId!.Value, [Victim], game.Revision, P(game)!.PromptId));
        if (Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Victim })
            Answer(game, choice => choice.Cards.Count == 0);
    }

    private static void RescueWithPeach(GameEngine game)
    {
        while (Next(game) is { Kind: DecisionKind.RescueDying } prompt && prompt.PlayerSeat != Helper)
            Answer(game, choice => choice.Cards.Count == 0);
        Require(P(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: Helper } && View(game, Victim).Hp == 0,
            "The next decision must be an ordinary Peach rescue without another elite Chenshe offer.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "peach");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }
    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve all four views, discard payments, healing and skill ownership.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string hero, Suit victimSuit)
    {
        string[] generals = ["fixture:chenshe-source", "fixture:chenshe-victim", "fixture:chenshe-helper", hero];
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:duel", Suit.Heart, 1), 32).ToArray();
        var (probe, _) = Deal();
        foreach (var card in View(probe, Victim).Hand) stock[card.Id - 1] = new("standard:duel", victimSuit, 1);
        foreach (var card in View(probe, Helper).Hand.Take(2)) stock[card.Id - 1] = new("standard:peach", Suit.Heart, 7);
        return Deal();

        (GameEngine, ContentRegistry) Deal()
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
            var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Source,
                HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
                UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
            Accept(game, new StartGameCommand());
            while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Settle(game);
            return (game, registry);
        }
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-chenshe", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "mobile:shi-guo-yuan", "card:elite-i-shi-guo-yuan",
                "card:elite-ii-shi-guo-yuan", "card:elite-iii-shi-guo-yuan");
            for (var seat = 0; seat < Owner; seat++)
                builder.AddGeneral(new(generals[seat], generals[seat], "", "standard:none", "qun", seat == Victim ? 2 : 4));
            builder.AddDeck(new(Deck, "陈赦实体牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "陈赦花色与颜色", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
