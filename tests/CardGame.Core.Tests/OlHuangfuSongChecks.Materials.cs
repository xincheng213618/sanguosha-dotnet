using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlHuangfuSongChecks
{
    internal static void FenyueMaterials()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3, targetHp: 6);
        var own = Hand(probe, 0);
        var slash = Hand(probe, 1)[0];
        stock[own[0] - 1] = new("standard:peach", Suit.Heart, 3);
        stock[own[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[own[2] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 3, targetHp: 6);
        Activate(game);
        Choose(game, "yanjing-target", c => c.Targets.SequenceEqual([1]));
        FenyueOffer(game, 0, SkillPolarity.Yang);
        Activate(game);
        AtPlay(game, 1);
        Hit(game, 1, slash, 0);
        EndToNext(game, 1);
        FenyueOffer(game, 1, SkillPolarity.Yin);
        Activate(game);
        var menu = Next(game);
        var before = Hand(game, 0);
        var pile = Pile(game);
        var hp = View(game, 0).Hp;
        Require(menu is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Fenyue } &&
            menu.Choices.All(c => c.Parameters.GetValueOrDefault("program-action") == "material-use") &&
            menu.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(own.Order()) &&
            before.Length == 5 && Polarity(game) == SkillPolarity.Yin,
            "The wounded owner can use exactly Peach, Crossbow or Draw Two. The two Dodges stay unavailable.");

        foreach (var (id, kind) in new[] { (own[0], CardKind.Peach), (own[1], CardKind.Crossbow), (own[2], CardKind.DrawTwo) })
        {
            var branch = Cold(game, registry);
            Choose(branch, "material-use", c => c.Cards.SequenceEqual([id]));
            AtPlay(branch, 2);
            var declared = Facts<CardUseDeclaredEvent>(branch).Single(e => e.CardId == id);
            var finished = Facts<CardUseFinishedEvent>(branch).Single(e => e.CardId == id);
            var changes = Facts<ProgramConversionPolarityCommittedEvent>(branch).Where(e => e.SkillId == Fenyue).ToArray();
            Require(declared.SourceSeat == 0 && declared.CardKind == kind && finished.CardKind == kind &&
                declared.ResolutionId == finished.ResolutionId &&
                changes is [{ CurrentState: SkillPolarity.Yin },
                    { PreviousState: SkillPolarity.Yin, CurrentState: SkillPolarity.Yang, TurnNumber: 2 }] &&
                branch.Events.SkipWhile(e => !Equals(e.Payload, finished)).Any(e => Equals(e.Payload, changes[1])) &&
                Polarity(branch) == SkillPolarity.Yang,
                $"{kind} completes one physical use before the original Yin activation changes back to Yang.");
            var destination = kind == CardKind.Crossbow ? CardLocation.Equipment(0) : CardLocation.DiscardPile;
            var drawn = kind == CardKind.DrawTwo ? 2 : 0;
            Require(branch.CardMovements.Count(m => m.CardId == id && m.From == CardLocation.Hand(0) &&
                    m.To == CardLocation.Processing) == 1 &&
                branch.CardMovements.Any(m => m.CardId == id && m.To == destination) &&
                View(branch, 0).Equipment.Any(c => c.Id == id) == (kind == CardKind.Crossbow) &&
                View(branch, 0).Hp == hp + (kind == CardKind.Peach ? 1 : 0) &&
                Pile(branch).SequenceEqual(pile.Skip(drawn)) &&
                Hand(branch, 0).Order().SequenceEqual(before.Except([id]).Concat(pile.Take(drawn)).Order()),
                $"{kind} resolves its native recovery, equipment placement or two-card draw.");
            ReplayAll(branch, registry);
        }
    }
}
