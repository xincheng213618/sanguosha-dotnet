using System.Reflection;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    internal static void ZelieProgramDiscards()
    {
        foreach (var category in new[] { true, false })
        {
            var stock = Stock();
            var seats = Seats(1);
            if (category) seats[0] = "classic:li-ru";
            else
            {
                seats[2] = "boundary:cai-wen-ji";
                Array.Fill(stock, new("standard:dodge", Suit.Club, 7));
            }
            var (probe, _) = Opening(stock, hand: 2, draw: 2, seats: seats, owner: 1);
            var hand = Hand(probe, 0);
            var victim = Hand(probe, 3);
            stock[hand[0] - 1] = new("standard:indulgence", Suit.Club, 6);
            stock[hand[1] - 1] = new("standard:dismantlement", Suit.Spade, 4);
            stock[hand[2] - 1] = new(category ? "standard:duel" : "standard:slash", Suit.Spade, 1);
            if (category) stock[victim[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
            else stock[Hand(probe, 2)[0] - 1] = new("standard:dodge", Suit.Spade, 4);
            var (game, registry) = Opening(stock, hand: 2, draw: 2, seats: seats, owner: 1);
            Play(game, 0, hand[0], 1);
            AtPlay(game, 0);
            Dismantle(game, 0, hand[1], 1, hand[0]);
            Choose(game, "activate");
            var recipient = category ? 3 : 0;
            Choose(game, "zelie-target", c => c.Targets.SequenceEqual([recipient]));
            AtPlay(game, 0);
            Require(Grants(game) == 1, "The actual discard executor holds one unspent permission.");
            if (category)
            {
                Accept(game, new UseProgramSkillCommand(0, "classic:mieji", "topdeck-black-trick", [hand[2]], [3],
                    game.Revision, P(game)!.PromptId));
                Choose(game, "discard-challenge", c => c.Cards.SequenceEqual([victim[0]]));
                Require(Next(game) is { SkillPrompt.SkillId: Zelie, PlayerSeat: 3, IsPrivate: true,
                        Choices: [{ Cards: [var trick] }] } && trick == victim[1] &&
                    !game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any() &&
                    game.ResolutionStack.OfType<ProgramSkillFrame>().Single().SkillId == "classic:mieji",
                    "When Mieji runs out of non-tricks, Zelie can still discard the remaining trick.");
                game = Cold(game, registry);
                Choose(game, "zelie-discard", c => c.Cards.SequenceEqual([victim[1]]));
            }
            else
            {
                Play(game, 0, hand[2], 3);
                Answer(game, c => c.Cards.Count == 0);
                Choose(game, "activate");
                Answer(game, c => c.Parameters.GetValueOrDefault("payment-kind") == "owner-payment");
                Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "boundary:beige" } &&
                    Facts<JudgmentResolvedEvent>(game).Single().Suit == Suit.Club && Hand(game, 0).Length == 1,
                    "Club Beige requests two discards from an attacker with one card.");
                game = Cold(game, registry);
                Answer(game, c => c.Parameters.GetValueOrDefault("payment-kind") == "source-discard");
            }
            AtPlay(game, 0);
            Require(Hand(game, recipient).Length == 0 && Grants(game) == 0 &&
                Facts<NativeLogicalDiscardInvocationRecordedEvent>(game).Count(f =>
                    f.ExecutorSeat == recipient && f.Reason.Value == "skill-program.clan:zelie.discard") == (category ? 1 : 0),
                "A shortened program discard consumes the permission once, even with no further payable card.");
            ReplayAll(game, registry);

            int Grants(GameEngine branch) => ((IReadOnlyList<CharacterState>)FixtureRuntimeAccess.Engine
                .GetField("_players", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(branch)!)[recipient].ZelieGrants.Count;
        }
    }
}
