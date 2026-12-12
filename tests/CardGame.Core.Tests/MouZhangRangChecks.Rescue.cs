using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    internal static void LucunRescue()
    {
        RescueWithLucun(owner: 0, CardKind.Peach);
        RescueWithLucun(owner: 1, CardKind.Alcohol);
    }

    private static void RescueWithLucun(int owner, CardKind kind)
    {
        const int victim = 1;
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3, hp: 1, owner: owner);
        var duels = Hand(probe, 0).Take(View(probe, victim).Hp).ToArray();
        foreach (var id in duels) stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock, hand: 3, hp: 1, owner: owner);
        foreach (var id in duels)
        {
            AtPlay(game, 0);
            Play(game, 0, id, victim);
            if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        }
        if (Next(game).SkillPrompt?.SkillId == Tuisheng) Skip(game);
        Require(Next(game) is { Kind: DecisionKind.RescueDying } rescue && rescue.PlayerSeat == owner &&
            View(game, victim).Hp == 0, "The final Duel leaves the victim at zero HP for a normal rescue.");
        var before = Hand(game, victim);
        Answer(game, c => c.Parameters.GetValueOrDefault("skill-id") == Lucun &&
            c.Parameters.GetValueOrDefault("binding-id") == "rescue");
        var menu = Next(game);
        Require(menu is { SkillPrompt.SkillId: Lucun, IsPrivate: true } && menu.PlayerSeat == owner &&
            menu.Choices.All(c => c.Cards.Count == 0 && c.Targets.SequenceEqual([victim])) &&
            menu.Choices.Any(c => LucunName(c, CardKind.Peach)) &&
            menu.Choices.Any(c => LucunName(c, CardKind.Alcohol)) == (owner == victim) &&
            menu.Choices.Count == (owner == victim ? 2 : 1),
            "Lucun offers Peach for the victim and permits Alcohol only to save oneself.");
        game = Cold(game, registry);
        Answer(game, c => LucunName(c, kind));
        Require(Next(game) is { PlayerSeat: victim, IsPrivate: true } && View(game, victim).Hp == 1 &&
            Hand(game, victim).SequenceEqual(before) && Facts<CardUseDeclaredEvent>(game).Any(e =>
                e.SourceSeat == owner && e.CardKind == kind && e.CardId == 0),
            "The virtual rescue restores HP before asking the saved character for a hand card.");
        game = Cold(game, registry);
        Choose(game, "lucun-offer", c => c.Cards.SequenceEqual([before[0]]));
        AtPlay(game, 0);
        Require(Hand(game, victim).SequenceEqual(before.Skip(1)) && View(game, victim).Hp == 1 &&
            Facts<DyingResolvedEvent>(game).Count(e => e.VictimSeat == victim && e.Survived) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(e => e.CardKind == kind && e.CardId == 0) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(e => e.CardKind == CardKind.Duel) == duels.Length,
            "The saved victim pays once, the dying episode ends and the interrupted Duel finishes.");
        if (owner != 0)
        {
            EndToNext(game, 0);
            if (Next(game).SkillPrompt?.SkillId == Tuisheng) Skip(game);
        }
        var remaining = OpenLucun(game, owner);
        Require(remaining.Choices.Any(c => LucunName(c, CardKind.Duel)) &&
            !remaining.Choices.Any(c => LucunName(c, CardKind.Slash) || LucunName(c, CardKind.Alcohol) ||
                LucunName(c, CardKind.Peach)), "A rescue spends this round's basic allowance but leaves the trick available.");
        ReplayAll(game, registry);
    }
}
