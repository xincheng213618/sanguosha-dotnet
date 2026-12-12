using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Treasures()
    {
        Check(21, "↓", "ol:map-wenxian", CardKind.DelusionCrown, Suit.Club, 4, 1);
        Check(11, "→↑", "ol:map-taishan", CardKind.ChiwenPendant, Suit.Heart, 5, 0);

        static void Check(int seed, string road, string skill, CardKind kind, Suit suit, int rank, int increase)
        {
            var (game, registry) = ToReward(seed, road);
            var pile = Pile(game);
            int hp = game.State.Players[0].Hp, max = game.State.Players[0].MaxHp;
            Answer(game, c => c.Parameters["map-skill"] == skill);
            AtPlay(game, 1);
            var owner = game.CreateSnapshot(0).Players[0];
            var card = owner.Hand.Single(c => c.Kind == kind);
            Require(card.Suit == suit && card.Rank == rank && owner.Equipment.All(c => c.Id != card.Id) &&
                game.CardMovements.Count(m => m.CardId == card.Id && m.From == CardLocation.OutsideGame &&
                    m.To == CardLocation.Hand(0)) == 1 && Pile(game).SequenceEqual(pile),
                "A map grants a new physical treasure to hand and leaves deck order untouched.");
            Require(game.State.Players[0].Hp == hp + increase && game.State.Players[0].MaxHp == max + increase,
                "Only Wenxian grants one permanent maximum HP followed by one recovery.");
            game = Cold(game, registry);
            for (int i = 1; i <= 3; i++) Pass(game, i);
            AtPlay(game, 0);
            var limit = game.CreateSnapshot(0).Players[0].HandLimit;
            Play(game, 0, card.Id);
            if (Next(game).SkillPrompt?.SkillId == Jinlan) Skip(game);
            AtPlay(game, 0);
            var equipped = game.CreateSnapshot(0).Players[0];
            Require(equipped.Equipment.Any(c => c.Id == card.Id) && equipped.HandLimit == limit - increase,
                "The generated treasure is usable and only the equipped crown reduces hand limit.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }
}
