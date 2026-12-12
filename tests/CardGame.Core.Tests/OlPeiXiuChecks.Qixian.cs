using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Qixian()
    {
        const string skill = "ol:map-qixian";
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 4, "qixian");
        var ids = Hand(probe, 0);
        stock[ids[0] - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        stock[ids[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[ids[2] - 1] = new("standard:slash", Suit.Spade, 8);
        var (game, registry) = WithMapSkills(stock, 4, "qixian");
        var revision = game.Revision;
        Require(!game.Submit(new UseProgramSkillCommand(0, skill, "recast", [ids[3]], [],
                revision, P(game)!.PromptId)).Accepted && game.Revision == revision,
            "Qixian rejects non-equipment before consuming the turn's use.");

        Play(game, 0, ids[0]);
        AtPlay(game, 0);
        Require(game.GetLegalActions(0).Any(a => a.CardId == ids[2] && a.TargetSeats.SequenceEqual([2])),
            "The equipped sword originally reaches the opposite seat.");
        Accept(game, new UseProgramSkillCommand(0, skill, "recast", [ids[0]], [], game.Revision, P(game)!.PromptId));
        var prompt = Next(game);
        Require(prompt.SkillPrompt?.SkillId == skill &&
            prompt.Choices.Where(c => c.Parameters.GetValueOrDefault("kind") == nameof(CardKind.Slash))
                .SelectMany(c => c.Targets).Order().SequenceEqual([1, 3]) &&
            game.CardMovements.Count(m => m.Reason == CardMoveReasons.RecastDiscard && m.CardId == ids[0] &&
                m.From == CardLocation.Equipment(0)) == 1 &&
            game.CardMovements.Count(m => m.Reason == CardMoveReasons.RecastDraw) == 1,
            $"Qixian offers targets after recasting the equipped sword. Got {prompt.Kind}/{prompt.SkillPrompt?.SkillId}.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters["kind"] == nameof(CardKind.Slash) && c.Targets.SequenceEqual([1]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 },
            "Qixian uses a real Slash response window.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == 3 && Hand(game, 0).Length == 4 &&
            game.GetLegalActions(0).All(a => a.CardId != ids[2] && a.ProgramSkillId != skill),
            "The Slash spends the normal use and the activation cannot repeat.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = WithMapSkills(stock, 4, "qixian");
        Play(game, 0, ids[2], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The first physical Slash is legal.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Accept(game, new UseProgramSkillCommand(0, skill, "recast", [ids[1]], [], game.Revision, P(game)!.PromptId));
        prompt = Next(game);
        Require(prompt.SkillPrompt?.SkillId == skill && prompt.Choices.All(c =>
            c.Parameters["kind"] == nameof(CardKind.Dismantlement) && !c.Targets.Contains(0)),
            "After spending the Slash quota, only legal Dismantlement options remain.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        if (Next(game).Kind == DecisionKind.SelectTargetCard) Answer(game, _ => true);
        AtPlay(game, 0);
        Require(Hand(game, 2).Length == 3 && Hand(game, 0).Length == 3 &&
            game.CardMovements.Count(m => m.CardId == ids[1] && m.Reason == CardMoveReasons.RecastDiscard) == 1,
            "Hand equipment is paid once and the distant target loses exactly one card.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
