using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    private static (GameEngine Game, ContentRegistry Registry) ToReward(int seed, string path, int count = 4)
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var ids = Hand(Opening(stock, count, seed: seed).Game, 0);
        for (int i = 0; i < path.Length; i++)
            stock[ids[i] - 1] = new("standard:crossbow", OlPeiXiuMapChecks.Direction(path[i]), 1);
        if (seed == 11) stock[ids[^1] - 1] = new("standard:slash", Suit.Heart, 7);
        var (game, registry) = Opening(stock, count, seed: seed);
        foreach (var id in ids.Take(path.Length))
        {
            Play(game, 0, id);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The slide uses a known road.");
            Activate(game);
            AtPlay(game, 0);
        }
        Pass(game, 0);
        Require(Next(game) is { SkillPrompt.SkillId: Maozhu, IsPrivate: true, PlayerSeat: 0 },
            "The map owner chooses privately after the actual turn.");
        return (game, registry);
    }

    internal static void Grants()
    {
        const string rencheng = "ol:map-rencheng";
        var (game, registry) = ToReward(11, "→↑←", 6);
        var places = PeiXiuAtlas.Maps.SelectMany(m => m.Cities.Select(c => (c.SkillId, c.Name))
            .Prepend((m.SkillId, m.Name))).ToDictionary(p => p.SkillId, p => p.Name);
        Require(places.Count == 80 && places.Keys.All(registry.Skills.ContainsKey), "Every province and city has its own stable skill identity.");
        foreach (var skill in registry.Skills.Values.Where(s => s.Id.StartsWith("ol:map-", StringComparison.Ordinal)))
        {
            int handlers = new[] { PeiXiuCardRewards.Supports(skill.Id), PeiXiuDrawRewards.Supports(skill.Id),
                PeiXiuHandRewards.Supports(skill.Id), PeiXiuHealthRewards.Supports(skill.Id),
                PeiXiuExchangeRewards.Supports(skill.Id), PeiXiuTransferRewards.Supports(skill.Id),
                PeiXiuRecastRewards.Supports(skill.Id), PeiXiuUseRewards.Supports(skill.Id),
                PeiXiuContestRewards.Supports(skill.Id), PeiXiuPlacementRewards.Supports(skill.Id),
                PeiXiuTreasureRewards.Supports(skill.Id),
                PeiXiuDiscardRewards.Supports(skill.Id), PeiXiuVitalityRewards.Supports(skill.Id), PeiXiuSupportRewards.Supports(skill.Id),
                skill.Program != null && skill.Id != "ol:map-xuzhou",
                skill.Id is rencheng or "ol:map-langya" or "ol:map-yumen" or "ol:map-daifang" or "ol:map-jingzhao" }.Count(x => x);
            Require(handlers == 1 && places.GetValueOrDefault(skill.Id) == skill.Name,
                $"{skill.Id} requires one implementation and its original place name.");
        }
        var offer = P(game)!;
        var ids = offer.Choices.Select(c => c.Parameters["map-skill"]).ToArray();
        Require(ids.Length == 3 && ids.ToHashSet().SetEquals(["ol:map-yanzhou", "ol:map-chenliu", rencheng]) &&
            Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "Only this turn's province and eligible visited cities are offered.");
        var choice = offer.Choices.Single(c => c.Parameters["map-skill"] == rencheng);
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(1, offer.PromptId, choice.Id, revision)).Accepted &&
            !game.Submit(new AnswerPromptCommand(0, offer.PromptId, new("ol:map-wenxi"), revision)).Accepted &&
            revision == game.Revision && P(game)?.PromptId == offer.PromptId,
            "An unrelated seat or unoffered skill cannot spend or reroll the offer.");
        game = Cold(game, registry);
        var limit = game.State.Players[0].Hp;
        Answer(game, c => c.Id == choice.Id);
        AtPlay(game, 1);
        var holding = game.CreateSnapshot(0).Players[0];
        Require(holding.Skills?.Count(s => s.Id == rencheng) == 1 &&
            !game.Submit(new AnswerPromptCommand(0, offer.PromptId, choice.Id, game.Revision)).Accepted,
            "Rencheng is acquired once and the expired choice cannot be repeated.");
        game = Cold(game, registry);
        for (int i = 1; i <= 3; i++) Pass(game, i);
        AtPlay(game, 0);
        var active = game.CreateSnapshot(0).Players[0];
        Require(active.Skills?.Any(s => s.Id == rencheng) == true && active.HandLimit == limit + 1,
            "The grant survives other turns and counts the one retained Slash on the next turn.");
        Pass(game, 0);
        Next(game);
        var expired = game.CreateSnapshot(0).Players[0];
        Require(expired.Skills?.Any(s => s.Id == rencheng) != true &&
            (expired.HandLimit == null || expired.HandLimit == limit),
            "The old grant expires when its holder ends the next turn, before another choice.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void RepeatedGrant()
    {
        const string skill = "ol:map-youzhou";
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(Stock(), 4, 0, true, skill));
        var game = Start(registry, 1, Wounded);
        var original = Holder(game).SkillGrants.Grants.Single(g => g.SkillId == skill);
        var maxHp = game.State.Players[0].MaxHp;
        Pass(game, 0);
        Require(Next(game).SkillPrompt?.SkillId == Maozhu, "Youzhou was opened in the current turn.");
        Answer(game, c => c.Parameters["map-skill"] == skill);
        AtPlay(game, 1);
        var granted = Holder(game).SkillGrants.Grants.Where(g => g.SkillId == skill).ToArray();
        Require(granted.Length == 2 && granted.All(g => g.SkillInstanceId == original.SkillInstanceId) &&
            game.State.Players[0].MaxHp == maxHp && !game.Events.Any(e => e.Payload is
                SkillsAcquiredEvent { SourceSkillId: Maozhu }),
            "An additional source must not fire the same acquisition again.");
        game = Cold(game, registry);
        for (int i = 1; i <= 3; i++) Pass(game, i);
        Pass(game, 0);
        Next(game);
        Require(Holder(game).SkillGrants.Grants.Single(g => g.SkillId == skill) == original &&
            game.State.Players[0].MaxHp == maxHp, "Expiry removes only the temporary source.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void MapDraws()
    {
        var (game, registry) = ToReward(8, "→");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-beihai");
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == game.State.Players[0].MaxHp, "Beihai refills to maximum HP.");
        Cold(game, registry);

        (game, registry) = ToReward(7, "←");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-shangyong");
        Require(Next(game) is { SkillPrompt.SkillId: "ol:map-shangyong", ValidTargetSeats.Count: 3 } share &&
            !share.ValidTargetSeats.Contains(0), "Shangyong requires another player.");
        game = Cold(game, registry);
        var self = Hand(game, 0).Length;
        var other = Hand(game, 2).Length;
        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == self + 1 && Hand(game, 2).Length == other + 1,
            "Shangyong pays both draws on the selected grant.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = ToReward(15, "↓←");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-runan");
        Require(Next(game) is { SkillPrompt.SkillId: "ol:map-runan", ValidTargetSeats.Count: 4 },
            "Runan includes the owner.");
        var declined = Cold(game, registry);
        var before = Hand(game, 3).Length;
        Answer(declined, c => c.Targets.Count == 0);
        AtPlay(declined, 1);
        Require(Hand(declined, 3).Length == before, "Runan may be declined.");
        var amount = game.CreateSnapshot(0).Players[0].HandLimit;
        Answer(game, c => c.Targets.SequenceEqual([3]));
        AtPlay(game, 1);
        Require(Hand(game, 3).Length == before + amount, "Runan uses the holder's hand limit.");
        Cold(game, registry);
    }
}
