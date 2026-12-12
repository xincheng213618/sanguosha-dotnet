using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Projection()
    {
        static ActivePlayerEffectSnapshot? Map(GameEngine game, int viewer) =>
            game.CreateSnapshot(viewer).Players[0].ActiveEffects?.SingleOrDefault(e => e.SkillId == Maozhu);

        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var hand = Hand(Opening(stock).Game, 0);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:crossbow", Suit.Heart, 1);
        var (game, registry) = Opening(stock);
        var revision = game.Revision;
        var opening = Map(game, 0);
        Require(opening is { SkillName: "茂著", Expiry: ActivePlayerEffectExpiry.CurrentTurnEnd, SourceSeat: 0 } &&
            new[] { "荆州", "第 13 格", "第 3 行，第 3 列", "采风已用 0/1", "南阳（回复 1 点体力）",
                "上庸（摸 2 张牌）", "襄阳（向北至多 1 格）", "江夏（摸 1 张牌）",
                "♠ 向东 · 到第 14 格", "♥ 向西 · 到第 11 格，新绘上庸",
                "♣ 向南 · 到第 18 格", "♦ 向北 · 到第 8 格" }.All(opening.Description.Contains) &&
            Enumerable.Range(1, 3).All(s => Map(game, s) == opening) && game.Revision == revision,
            $"The public map must show current position, all cities and four routes without moving. {opening}");

        var hidden = Cold(game, registry);
        Holder(hidden).GeneralRevealed = false;
        Require(Map(hidden, 0) == opening && Enumerable.Range(1, 3).All(s => Map(hidden, s) is null),
            "Hiding the general removes its map from other seats without hiding it from the owner.");

        Play(game, 0, hand[0]);
        Require(Next(game).SkillPrompt?.SkillId == Jinlan && Map(game, 0) == opening,
            "Opening the optional slide prompt must not move the map.");
        Activate(game);
        AtPlay(game, 0);
        Require(Map(game, 0)?.Description is { } south && south.Contains("♣ 向南 · 无路") &&
            south.Contains("♥ 向西 · 到第 12 格，新绘襄阳"),
            "The preview follows the first unvisited arrow from the slide endpoint.");
        Play(game, 0, hand[1]);
        Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The westward slide is available.");
        Activate(game);
        AtPlay(game, 0);
        PayCaifeng(game, [hand[2]], [hand[0]]);
        game = Cold(game, registry);
        Require(Map(game, 1)?.Description is { } moved && moved.Contains("第 12 格（第 3 行，第 2 列）") &&
            moved.Contains("第 17 格 · 已绘 · 襄阳") && moved.Contains("采风已用 1/1") &&
            moved.Contains("♣ 向南 · 到第 17 格") && !moved.Contains("新绘襄阳"),
            "Restore retains the marker, exchange usage and the visited arrow's new route.");
        Pass(game, 0);
        PassJingzhou(game);
        AtPlay(game, 1);
        Require(Enumerable.Range(0, 4).All(s => Map(game, s) is null),
            "A journey is no longer displayed after its actual turn.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
