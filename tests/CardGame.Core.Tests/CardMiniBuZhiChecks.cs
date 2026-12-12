using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardMiniBuZhiChecks
{
    private const string Hero = "card:mini-bu-zhi", Mode = "identity:classic-mini-bu-zhi";
    private const string Hongde = "card:mini-hongde", Dingpan = "card:mini-dingpan", Binding = "equipment-choice";

    internal static void Rules()
    {
        var (original, _) = Opening("ol:bu-zhi", 4);
        Require(Next(original).SkillPrompt?.SkillId == "ol:hongde" &&
            Next(original).Choices.SelectMany(c => c.Targets).SequenceEqual([1, 2, 3]),
            "Ordinary Hongde excludes its owner. " + Describe(Next(original)));
        PlayToLimit(4);
        PlayToLimit(6);
    }

    private static string Describe(PendingDecision offer) =>
        $"Seat {offer.PlayerSeat}, {offer.Kind}, {offer.SkillPrompt?.SkillId}, " +
        $"choices [{string.Join(',', offer.Choices.Select(c => c.Id.Value))}].";

    private static string? Branch(PromptChoice c) => c.Parameters.GetValueOrDefault("branch");

    private static void PlayToLimit(int count)
    {
        var (game, registry) = Opening(Hero, count);
        var offer = Next(game);
        Require(offer is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Hongde } &&
            offer.Choices.SelectMany(c => c.Targets).SequenceEqual(Enumerable.Range(0, count)) &&
            game.CreateSnapshot(1).PendingDecision is null,
            "The native two-card draw offers one private benefit with every living seat, including the owner. " + Describe(offer));
        var before = Hand(game, 0).Length;
        var skip = Cold(game, registry);
        Answer(skip, c => Branch(c) == "decline");
        AtPlay(skip, 0);
        Require(Hand(skip, 0).Length == before, "Passing Hongde leaves the original hand unchanged.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([0]));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == before + 1,
            "One self draw does not recursively trigger the two-card benefit.");

        var cap = Math.Min(count, 5);
        PlayerSnapshot Owner() => game.CreateSnapshot(0).Players[0];
        ProgramPublicRuleStateSnapshot Quota() => Owner().SkillRuntimeStates!.Single(s => s.SkillId == Dingpan)
            .PublicRuleStates!.Single(s => s is { StateId: Binding, Scope: SkillUsageScope.Phase });
        LegalAction? Opportunity() => game.GetLegalActions(0).SingleOrDefault(action =>
            action.ProgramSkillId == Dingpan && action.ProgramActivationId == Binding);
        UseProgramSkillCommand Use() => new(0, Dingpan, Binding, [], [0], game.Revision, Next(game).PromptId);
        Require(Quota().Value == cap && Quota().Used == 0 && Opportunity() is null,
            "The live phase allowance counts every living role up to five and still requires equipment.");
        for (var used = 0; used <= cap; used++)
        {
            var equipment = game.GetLegalActions(0).First(a => a.Kind == LegalActionKind.Equip).CardId!.Value;
            Play(game, 0, equipment);
            AtPlay(game, 0);
            Require(Quota().Used == used && Quota().Value == cap && Owner().Equipment.Single().Id == equipment,
                "Playing equipment cannot itself change the quota.");
            if (used == cap)
            {
                var revision = game.Revision;
                Require(Opportunity() is null && !game.Submit(Use()).Accepted && game.Revision == revision &&
                    Owner().Equipment.Single().Id == equipment, "An over-limit command fails before drawing or paying.");
                break;
            }

            Require(Opportunity()?.SelectableTargetSeats.SequenceEqual([0]) == true,
                "Dingpan admits the one equipped participant.");
            var hand = Hand(game, 0).Length;
            var hp = Owner().Hp;
            Accept(game, Use());
            Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Dingpan } &&
                Hand(game, 0).Length == hand + 1, "The target draws before choosing.");
            if (used == 0)
            {
                game = Cold(game, registry);
                Require(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.SkillId == Dingpan)
                    .BuZhi is { Stage: "branch", Draw: { Recipient: 0, Actual: 1 } },
                    "Cold recovery keeps the issued draw on the original equipment choice.");
                Answer(game, c => Branch(c) == "obtain");
                AtPlay(game, 0);
                Require(Owner().Hp == hp - 1 && Hand(game, 0).Contains(equipment),
                    "The other option returns the equipment and applies one damage.");
            }
            else
            {
                Answer(game, c => Branch(c) == "discard");
                Next(game);
                Answer(game, c => Branch(c) == "pay-discard");
                AtPlay(game, 0);
                Require(Owner().Hp == hp && game.CardMovements.Any(m => m.CardId == equipment &&
                    m.From == CardLocation.Equipment(0) && m.To == CardLocation.DiscardPile),
                    "The owner discards the original equipped card without damage.");
            }
        }
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(Enumerable.Range(0, count).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(replay.CreateSnapshot(seat))), "Every seat replays the same public counter and rewards.");
    }

    private static (GameEngine, ContentRegistry) Opening(string hero, int count)
    {
        var seats = new[] { hero }.Concat(Enumerable.Range(1, count - 1).Select(i => $"fixture:mini-bu-zhi-{i}")).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(seats));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = count, HumanSeat = 0, HumanSeats = Enumerable.Range(0, count).ToArray(),
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true, ConfirmOpeningHand = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        // The four-seat helpers cannot see a private draft prompt at seat 4 or 5.
        for (int step = 0; step < 100; step++)
        {
            var pending = game.PendingDecision ?? Enumerable.Range(0, count)
                .Select(i => game.CreateSnapshot(i).PendingDecision).FirstOrDefault(p => p is not null);
            if (pending is { Kind: DecisionKind.SelectGeneral } select)
                Accept(game, new SelectGeneralCommand(select.PlayerSeat, seats[select.PlayerSeat], game.Revision, select.PromptId));
            else if (pending is not null) break;
            else Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        return (game, registry);
    }

    private sealed class Fixture(string[] seats) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mini-bu-zhi", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, seats[0]);
            foreach (var id in seats.Skip(1))
                builder.AddGeneral(new(id, "同桌", "supporter", "standard:none", "wei", 8));
            const string deck = "fixture:mini-bu-zhi-deck";
            builder.AddDeck(new(deck, "定叛牌堆", 4, 2, [new("standard:crossbow", 72)]));
            builder.AddMode(new(Mode, "步骘小程序", seats.Length, seats.Length,
                new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Rebel)] = seats.Length - 2,
                    [nameof(Role.Renegade)] = 1 },
                deck, GeneralCandidateCount: seats.Length, GeneralPoolIds: seats));
        }
    }
}
