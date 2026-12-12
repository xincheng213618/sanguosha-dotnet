using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieLiuChenZhanjueChecks
{
    private const string Hero = "card:anniversary-jie-liu-chen", Zhanjue = "card:anniversary-jie-zhanjue";
    private const string Mode = "identity:classic-anniversary-zhanjue", Activation = "all-hand-duel";

    internal static void CountsOwnerDrawsAndResetsEachPlayCold()
    {
        Exercise(Hero, Zhanjue, 3);
        Exercise("classic:liu-chen", "classic:zhanjue", 2);
    }

    private static void Exercise(string hero, string skill, int threshold)
    {
        string[] generals = [hero, "fixture:zhanjue-opponent", "fixture:zhanjue-next", "fixture:zhanjue-last"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals));
        if (hero == Hero)
            Require(registry.Generals[hero] is { BaseHp: 4, FactionId: "shu", Gender: GeneralGender.Male } printed &&
                printed.SkillIds.SequenceEqual([skill, "card:anniversary-jie-qinwang"]), "Jie Liu Chen has both anniversary skills.");
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next() is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);

        // A wounded opponent also draws on every Duel. Only Liu Chen's draws count toward exhaustion.
        for (var drawn = 1; drawn <= threshold; drawn++)
        {
            Duel(opponentResponds: false, coldResponse: drawn == 2);
            CheckLimit(drawn);
        }
        for (var seat = 0; seat < 4; seat++)
        {
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
            Require(Next() is { Kind: DecisionKind.PlayCard } next && next.PlayerSeat == (seat + 1) % 4,
                "The four real turns reach Liu Chen's next Play phase.");
        }

        // With the whole hand committed, one opposing Slash makes Liu Chen the damaged participant.
        CheckLimit(0);
        Duel(opponentResponds: true);
        Cold();
        CheckLimit(2);
        if (threshold == 3)
        {
            Duel(opponentResponds: false);
            CheckLimit(3);
        }
        AssertSame(GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        PendingDecision Next()
        {
            Reach(game, _ => true);
            return P(game)!;
        }
        int[] Hand() => game.CreateSnapshot(0).Players[0].Hand.Select(card => card.Id).Order().ToArray();
        bool IsZhanjue(LegalAction action) => action.ProgramSkillId == skill && action.ProgramActivationId == Activation;
        UseProgramSkillCommand Use(int[] cards) => new(0, skill, Activation, cards, [], game.Revision, P(game)!.PromptId);

        void CheckLimit(int drawn)
        {
            Require(Hand().Length > 0 && game.GetLegalActions(0).Any(IsZhanjue) == (drawn < threshold),
                $"{skill} with {drawn} owner draws should exhaust at {threshold} this Play phase.");
            if (drawn >= threshold)
                Require(!game.Submit(Use(Hand())).Accepted, "An exhausted Zhanjue rejects even a complete hand.");
        }

        void Duel(bool opponentResponds, bool coldResponse = false)
        {
            var cards = Hand();
            var events = game.Events.Count;
            var movements = game.CardMovements.Count;
            Require(game.GetLegalActions(0).Single(IsZhanjue).SelectableCardIds.Order().SequenceEqual(cards),
                "Zhanjue offers the complete current hand.");
            if (cards.Length > 1)
                Require(!game.Submit(Use(cards[1..])).Accepted && game.CardMovements.Count == movements,
                    "An incomplete hand cannot pay for Zhanjue.");
            Accept(game, Use(cards));
            Require(Next().SkillPrompt?.SkillId == skill, "Zhanjue offers its own Duel targets.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "use-all-hand-as-ordinary-trick" &&
                choice.Parameters.GetValueOrDefault("card-kind") == nameof(CardKind.Duel) && choice.Targets.SequenceEqual([1]));
            Require(Next() is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 } && Hand().Length == 0,
                "The actual Duel spends the hand before asking the target for Slash.");
            if (coldResponse)
                Cold();
            Answer(game, choice => choice.Cards.Count == (opponentResponds ? 1 : 0));
            if (opponentResponds && Next() is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0 })
                Answer(game, choice => choice.Cards.Count == 0);
            Settle(game);

            var damaged = opponentResponds ? 0 : 1;
            var facts = game.Events.Skip(events).Select(entry => entry.Payload).ToArray();
            Require(facts.OfType<ProgramViewAsConvertedEvent>().Single() is { OwnerSeat: 0, OutputKind: CardKind.Duel, IsUse: true } use &&
                use.SkillId == skill && use.BindingId == Activation && use.PhysicalCardIds.Order().SequenceEqual(cards) &&
                facts.OfType<DamageAppliedEvent>().Single() is { Amount: 1 } damage && damage.TargetSeat == damaged,
                "One all-hand Duel deals exactly one damage to the participant who failed to answer.");
            var draws = game.CardMovements.Skip(movements)
                .Where(move => move.Reason.Value == $"skill-program.{skill}.completed-participant-draw").ToArray();
            Require(draws.All(move => move.From == CardLocation.DrawPile) &&
                draws.Select(move => move.To).SequenceEqual([CardLocation.Hand(0), CardLocation.Hand(damaged)]) &&
                Hand().SequenceEqual(draws.Where(move => move.To == CardLocation.Hand(0)).Select(move => move.CardId).Order()),
                "The owner and damaged participant each draw once, including two actual draws when both are Liu Chen.");
        }

        void Cold()
        {
            var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            AssertSame(copy);
            game = copy;
        }

        void AssertSame(GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
            Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
            "Cold recovery and replay preserve the physical cards, pending choices and all four views.");
    }

    private sealed class Fixture(string[] generals) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-zhanjue", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, generals[0]);
            foreach (var peer in generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:anniversary-zhanjue-deck";
            builder.AddDeck(new(deck, "战绝实牌", 3, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 32).ToArray()
            });
            builder.AddMode(new(Mode, "战绝摸牌上限", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
