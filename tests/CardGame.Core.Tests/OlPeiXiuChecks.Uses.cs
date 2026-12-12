using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Uses()
    {
        const string bingzhou = "ol:map-bingzhou", liangzhou = "ol:map-liangzhou-xi",
            guangling = "ol:map-guangling", nanfu = "ol:map-nanfu";
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var probe = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 0));
        int Seed(string id) => Enumerable.Range(1, 15).Append(21)
            .First(seed => Journey(Start(probe, seed)).Map.SkillId == id);

        var (game, registry) = ToReward(Seed(bingzhou), "");
        Grant(bingzhou);
        int hp = game.State.Players[2].Hp;
        var hand = Hand(game, 0);
        var declined = Cold(game, registry);
        Answer(declined, c => c.Targets.Count == 0);
        AtPlay(declined, 1);
        Require(declined.State.Players[2].Hp == hp, "Declining Bingzhou cannot issue a Duel.");
        Answer(game, c => c.Targets.SequenceEqual([2]));
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.State.Players[2].Hp == hp - 1 && Hand(game, 0).SequenceEqual(hand),
            "Bingzhou issues a material-free Duel even outside attack range.");
        ReplayUse();

        var seed = Seed(liangzhou);
        var black = Hand(Start(probe, seed), 0)[0];
        stock[black - 1] = new("standard:dodge", Suit.Club, 5);
        (game, registry) = Opening(stock, seed: seed);
        Pass(game, 0);
        Next(game);
        Grant(liangzhou);
        Require(P(game)!.ValidCardIds.SequenceEqual([black]), "Only black materials qualify for Liangzhou.");
        Answer(game, c => c.Cards.SequenceEqual([black]));
        Require(Next(game).ValidTargetSeats.Order().SequenceEqual([1, 3]), "Liangzhou respects attack range.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([1]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The black card is a real Slash.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Require(game.CardMovements.Count(m => m.CardId == black && m.From == CardLocation.Hand(0) &&
            m.To == CardLocation.Processing && m.Reason == CardMoveReasons.Use) == 1,
            "The single converted material enters processing only once.");
        ReplayUse();

        stock[black - 1] = new("fixture:pei-xiu-bow", Suit.Club, 5);
        (game, registry) = Opening(stock, seed: seed);
        Play(game, 0, black);
        Pass(game, 0);
        Next(game);
        Grant(liangzhou);
        Require(game.GetAttackRange(0) > 1, "A real equipped weapon currently extends the holder's range.");
        Answer(game, c => c.Cards.SequenceEqual([black]));
        Require(Next(game).ValidTargetSeats.Order().SequenceEqual([1, 3]),
            "The weapon used as Slash cannot extend its own range.");
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, 1);
        Require(game.GetAttackRange(0) > 1 && game.CreateSnapshot(0).Players[0].Equipment.Single().Id == black,
            "Cancelling the second choice leaves the selected equipment untouched.");
        ReplayUse();

        (game, registry) = ToReward(4, "↓");
        Grant(guangling);
        var equipment = game.CreateSnapshot(0).Players[0].Equipment.Single().Id;
        var second = Hand(game, 0)[0];
        var before = game.CardMovements.Count;
        Answer(game, c => c.Cards.SequenceEqual([equipment]));
        Require(!Next(game).ValidCardIds.Contains(equipment) && game.CardMovements.Count == before,
            "The first material is reserved privately without paying it early.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([second]));
        Require(Next(game).Kind == DecisionKind.SelectHarvestCard, "Guangling opens the native public harvest.");
        var paid = game.CardMovements.Skip(before).Where(m => m.Reason == CardMoveReasons.Use &&
            m.To == CardLocation.Processing && (m.CardId == equipment || m.CardId == second)).ToArray();
        Require(paid.Length == 2 && paid[0].BatchId == paid[1].BatchId && paid[0].BatchId > 0,
            "Equipment and hand pay for the same use in one batch.");
        game = Cold(game, registry);
        var pickers = new HashSet<int>();
        while (Next(game) is { Kind: DecisionKind.SelectHarvestCard } harvest)
        {
            Require(pickers.Add(harvest.PlayerSeat), "Each beneficiary picks once.");
            Answer(game, c => c.Cards.Count == 1);
        }
        AtPlay(game, 1);
        Require(pickers.SetEquals([0, 1, 2, 3]), "All four seats pick an actual card.");
        ReplayUse();

        (game, registry) = ToReward(2, "↓→↓←");
        Grant(nanfu);
        hp = game.State.Players[0].Hp;
        hand = Hand(game, 0);
        Answer(game, c => c.Targets.SequenceEqual([3]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 } &&
            game.State.Players[0].Hp == hp - 1 && Hand(game, 0).SequenceEqual(hand),
            "Nanfu pays one HP before the native zero-material Slash opens its Dodge window.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp - 1, "Nanfu never charges twice on return.");
        ReplayUse();

        void Grant(string id)
        {
            Answer(game, c => c.Parameters.GetValueOrDefault("map-skill") == id);
            Require(Next(game) is { IsPrivate: true, PlayerSeat: 0 } prompt && prompt.SkillPrompt?.SkillId == id &&
                Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision == null),
                $"{id} offers an optional use to the holder alone.");
        }
        void ReplayUse() => Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
