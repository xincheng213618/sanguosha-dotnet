using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;
using static DongWanJielingChecks;

internal static class DongWanMultipleTargetChecks
{
    private const int Owner = 0, Original = 1, Added = 3;
    private const string Aid = "boundary:qiuyuan-current", Skill = "card:jieling";

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = AtTurnStart(stock, 0, Aid);
        var hand = Hand(probe, Owner);
        stock[hand[1] - 1] = new("standard:dodge", Suit.Diamond, 4);
        var (game, registry) = AtTurnStart(stock, 0, Aid);
        Require(Next(game).SkillPrompt?.SkillId == "card:shengdu", "The turn opens with an independent Shengdu offer.");
        Skip(game);
        AtPlay(game, Owner);
        var before = game.CreateSnapshot(Owner).Players;

        Accept(game, new UseProgramSkillCommand(Owner, Skill, "jieling", [hand[0], hand[1]], [Original],
            game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: Original, SkillPrompt.SkillId: Aid },
            "The first target can seek aid on the converted Slash.");
        Activate(game);
        Next(game);
        Answer(game, choice => choice.Targets.SequenceEqual([Added]));
        Require(Next(game) is { PlayerSeat: Added, IsPrivate: true }, "The helper can refuse the gift privately.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("aid-option") == "target");
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Original },
            "Both targets retain their Dodge opportunities.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single();
        Require(use.TargetSeats.SequenceEqual([Original, Added]) && use.Action is
            { EffectiveKind: CardKind.Slash, ConversionChain: [{ SkillId: Skill, BindingId: "jieling" }] },
            "Refusing Qiuyuan appends the helper to the original Jieling Slash.");

        foreach (var dodger in new[] { Original, Added })
        {
            var hit = dodger == Original ? Added : Original;
            var branch = Cold(game, registry);
            Answer(branch, choice => choice.Cards.Count == (dodger == Original ? 1 : 0));
            Require(Next(branch) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Added } &&
                branch.CreateSnapshot(Owner).Players[Original].Hp == before[Original].Hp - (hit == Original ? 1 : 0) &&
                Marks(branch, Original) == 0, "The first target receives no completion effect before the second responds.");
            branch = Cold(branch, registry);
            Answer(branch, choice => choice.Cards.Count == (dodger == Added ? 1 : 0));
            AtPlay(branch, Owner);

            var after = branch.CreateSnapshot(Owner).Players;
            Require(after[hit].Hp == before[hit].Hp - 2 && after[dodger].Hp == before[dodger].Hp &&
                Enumerable.Range(0, 4).All(seat => Marks(branch, seat) == (seat == dodger ? 1 : 0)),
                "Only the damaged target loses another HP. Only the target that dodged receives Shengdu.");
            var events = branch.Events.Select(e => e.Payload).ToArray();
            Require(events.OfType<DamageAppliedEvent>().Single() is { SourceSeat: Owner, Amount: 1 } damage &&
                damage.TargetSeat == hit && damage.SourceCardUseResolutionId == use.Id &&
                events.OfType<ProgramSkillHpLostEvent>().Single() is { SkillId: Skill, Amount: 1 } loss &&
                loss.TargetSeat == hit && loss.CompletedCardUseResolutionId == use.Id &&
                events.OfType<CardUseFinishedEvent>().Count(e => e.ResolutionId == use.Id) == 1,
                "One native use owns the one damage and the separate HP loss on the same seat.");
            Same(branch, GameReplay.Replay(branch.CreateCheckpoint().Options, branch.AcceptedCommands, registry));
        }
    }
}
