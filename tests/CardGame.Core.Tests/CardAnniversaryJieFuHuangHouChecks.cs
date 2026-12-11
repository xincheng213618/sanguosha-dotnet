using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieFuHuangHouChecks
{
    private const string Hero = "card:anniversary-jie-fu-huang-hou", Aid = "card:anniversary-jie-qiuyuan";
    private const string Original = "boundary:fu-huang-hou", OriginalAid = "boundary:qiuyuan-current";
    private const string XiahouYuan = "classic:xiahou-yuan", Shensu = "classic:shensu";
    private const string Mode = "identity:classic-anniversary-jie-fu-huang-hou", Deck = "fixture:anniversary-jie-qiuyuan-deck";
    private const int Actor = 0, Owner = 1, Opposite = 2, Neighbor = 3;

    internal static void PhysicalSlashGiftRefusalAndOldEditionCold()
    {
        var stock = Stock();
        var (probe, _) = Start(stock);
        var actor = View(probe, Actor).Hand;
        var donor = View(probe, Opposite).Hand;
        stock[actor[0].Id - 1] = new("standard:slash", Suit.Spade, 7);
        stock[actor[1].Id - 1] = new("standard:duel", Suit.Club, 1);
        stock[View(probe, Owner).Hand[0].Id - 1] = new("standard:slash", Suit.Club, 5);
        stock[donor[1].Id - 1] = new("standard:peach", Suit.Heart, 6);
        stock[donor[2].Id - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[donor[3].Id - 1] = new("standard:slash", Suit.Club, 8);
        stock[donor[4].Id - 1] = new("standard:fire_slash", Suit.Heart, 7);
        stock[donor[5].Id - 1] = new("standard:duel", Suit.Spade, 1);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "qun", Gender: GeneralGender.Female } hero &&
            hero.SkillIds.SequenceEqual(["boundary:zhuikong-current", Aid]),
            "The anniversary entry reuses Zhuikong and binds its own Qiuyuan.");
        var duel = Cold(game, registry);
        Play(duel, LegalActionKind.Duel);
        Require(Next(duel) is { PlayerSeat: Owner, Kind: DecisionKind.RespondSlash } &&
            !Facts<ProgramBindingStartedEvent>(duel).Any(item => item.SkillId == Aid),
            "A physical Duel goes straight to the original target's Slash response without Qiuyuan.");
        Answer(duel, choice => choice.Cards.Count == 0);
        Settle(duel);
        Require(Facts<DamageAppliedEvent>(duel).Single() is { SourceSeat: Actor, TargetSeat: Owner, Amount: 1 },
            "Declining the Duel response settles the original damage normally.");

        Require(!game.GetLegalActions(Actor).Any(action => action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.Contains(Opposite)), "The aid recipient begins beyond the physical Slash's normal range.");
        Play(game, LegalActionKind.Slash);
        RequestAid(game, Aid, Opposite);
        var choices = P(game)!.Choices;
        Require(choices.Where(choice => Option(choice) == "give").Select(choice => choice.Cards.Single()).Order()
                .SequenceEqual(donor.Take(3).Select(card => card.Id).Order()) &&
            choices.Count(choice => Option(choice) == "target") == 1,
            "Only the Dodge, Peach and Alcohol may be given. Both ordinary and elemental Slash and the Duel are excluded.");

        var gift = Cold(game, registry);
        var peach = donor[1].Id;
        Answer(gift, choice => Option(choice) == "give" && choice.Cards.SequenceEqual([peach]));
        Dodge(gift, Owner);
        Settle(gift);
        var moved = gift.CardMovements.Single(move => move.CardId == peach && move.From == CardLocation.Hand(Opposite));
        Require(Facts<SameTypeAidGiftPaidEvent>(gift).Single() is { RecipientSeat: Opposite, Delivered: true } paid &&
            moved.Sequence == paid.MovementSequence && moved.To == CardLocation.Hand(Owner) &&
            View(gift, Owner).Hand.Any(card => card.Id == peach) &&
            !Facts<SameTypeAidTargetAddedEvent>(gift).Any() && !Facts<DamageAppliedEvent>(gift).Any(),
            "Giving the selected Peach delivers it exactly once and leaves only the original target to respond.");
        AssertReplay(gift, registry);
        RefuseAndResolve(Cold(game, registry), registry, virtualSlash: false);

        var (old, oldRegistry) = Start(stock, Original);
        var oldDuel = Cold(old, oldRegistry);
        Play(oldDuel, LegalActionKind.Duel);
        Require(Next(oldDuel).SkillPrompt?.SkillId == OriginalAid, "The OL edition retains its Duel aid offer.");
        Skip(oldDuel);
        Require(Next(oldDuel) is { PlayerSeat: Owner, Kind: DecisionKind.RespondSlash },
            "Declining the old edition's optional aid releases the original Duel.");
        Answer(oldDuel, choice => choice.Cards.Count == 0);
        Settle(oldDuel);
        Play(old, LegalActionKind.Slash);
        RequestAid(old, OriginalAid, Neighbor);
        Answer(old, choice => Option(choice) == "target");
        Dodge(old, Owner);
        Dodge(old, Neighbor);
        Settle(old);
        Require(Facts<SameTypeAidTargetAddedEvent>(old).Single().RecipientSeat == Neighbor &&
            !Facts<DamageAppliedEvent>(old).Any(), "Both targets can still Dodge an OL Qiuyuan Slash.");
        AssertReplay(old, oldRegistry);
    }

    internal static void ShensuVirtualSlashBlocksOnlyAddedTargetCold()
    {
        foreach (var trackCompletion in new[] { false, true })
        {
            var (game, registry) = Start(Stock(), shensu: true, trackCompletion: trackCompletion);
            Require(P(game) is { PlayerSeat: Actor, SkillPrompt.SkillId: Shensu },
                "Xiahou Yuan opens the native pre-Judgment Shensu opportunity.");
            Activate(game);
            Next(game);
            Answer(game, choice => choice.Targets.SequenceEqual([Owner]));
            RequestAid(game, Aid, Opposite);
            RefuseAndResolve(Cold(game, registry), registry, virtualSlash: true, trackCompletion: trackCompletion);
        }
    }

    private static void RequestAid(GameEngine game, string skill, int recipient)
    {
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt: { } prompt } && prompt.SkillId == skill,
            "The original Slash target may invoke the selected edition's Qiuyuan.");
        Activate(game);
        var selection = Next(game);
        Require(selection.PlayerSeat == Owner && selection.Choices.All(choice =>
            Option(choice) == "recipient" && choice.Targets is [Opposite or Neighbor]),
            "Qiuyuan offers neither the Slash user nor its original target as the helper.");
        Answer(game, choice => choice.Targets.SequenceEqual([recipient]));
        var payment = Next(game);
        Require(payment.PlayerSeat == recipient && payment.IsPrivate &&
            payment.Choices.Any(choice => Option(choice) == "target") &&
            Enumerable.Range(0, game.PlayerCount).Where(seat => seat != recipient)
                .All(seat => game.CreateSnapshot(seat).PendingDecision?.PromptId != payment.PromptId),
            "Only the chosen helper can inspect and answer the private payment decision.");
    }

    private static void RefuseAndResolve(GameEngine game, ContentRegistry registry, bool virtualSlash, bool trackCompletion = false)
    {
        var donor = View(game, Opposite);
        Require(donor.Hand.Any(card => card.Kind == CardKind.Dodge), "The helper could otherwise respond with a real Dodge.");
        Answer(game, choice => Option(choice) == "target");
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner },
            "The original target can still play Dodge after the helper refuses.");
        var added = Facts<SameTypeAidTargetAddedEvent>(game).Single();
        var slash = game.ResolutionStack.OfType<CardUseFrame>().Single(use => use.Id == added.Use.CardUseFrameId);
        Require(added is { Source.SkillId: Aid, RecipientSeat: Opposite, Use.OriginalOwnerTarget: Owner } &&
            slash.TargetSeats.SequenceEqual([Owner, Opposite]) && slash.CardKind == CardKind.Slash &&
            (virtualSlash
                ? slash is { CardId: 0, PhysicalCardIds.Count: 0, Action: null } && added.Use.LegacyProducerProgramId is not null
                : slash.CardId > 0 && slash.Action is { } action && action.ActionId == added.Use.CardActionId),
            "Refusal appends the helper to the same physical or legacy virtual Slash before the original Dodge.");
        game = Cold(game, registry);
        Dodge(game, Owner);
        Require(Next(game) is { PlayerSeat: Actor, Kind: DecisionKind.PlayCard },
            "The added target has no response prompt even though a Dodge is still in hand.");
        if (virtualSlash)
        {
            Require(Facts<ProgramBindingResolvedEvent>(game).Count(item => item.FrameId == added.Use.LegacyProducerProgramId &&
                item is { SkillId: Shensu, Completed: true, Activated: true }) == 1 &&
                !game.ResolutionStack.Any(frame => frame.Id == added.Use.LegacyProducerProgramId),
                "The legacy Slash returns to the original Shensu producer exactly once.");
            Require(Facts<LegacyActualUseCompletionCapturedEvent>(game).Count(item => item.CardUseFrameId == slash.Id &&
                item.Action.TargetSeats.SequenceEqual([Owner, Opposite])) == (trackCompletion ? 1 : 0),
                "Only an observer requiring completion creates a legacy action with the final targets.");
        }
        Require(!game.ResolutionStack.Any(frame => frame.Id == slash.Id) &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == slash.Id) == (virtualSlash && !trackCompletion ? 0 : 1),
            "Each recorded action finishes once and the original use leaves the stack.");
        Require(View(game, Owner).Hp == 3 && View(game, Opposite).Hp == donor.Hp - 1 &&
            View(game, Opposite).Hand.Select(card => card.Id).SequenceEqual(donor.Hand.Select(card => card.Id)) &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Actor, TargetSeat: Opposite, Amount: 1 } hit &&
            hit.SourceCardUseResolutionId == slash.Id &&
            !Facts<SameTypeAidGiftPaidEvent>(game).Any(),
            "The original Slash completes once and damages only the added helper without consuming its Dodge.");
        AssertReplay(game, registry);
    }

    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("aid-option");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 40)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, index % 13 + 1)).ToArray();

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static void Play(GameEngine game, LegalActionKind kind)
    {
        var action = game.GetLegalActions(Actor).Single(item => item.Kind == kind && item.TargetSeats.SequenceEqual([Owner]));
        Accept(game, new PlayCardCommand(Actor, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void Dodge(GameEngine game, int seat)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"Expected seat {seat} to be offered its own Dodge.");
        var card = View(game, seat).Hand.First(item => item.Kind == CardKind.Dodge);
        Answer(game, choice => choice.Cards.SequenceEqual([card.Id]));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertReplay(GameEngine game, ContentRegistry registry) =>
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine copy) =>
        Require(game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
            "Cold recovery and accepted-command replay preserve the original movements and each seat's own view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, string edition = Hero,
        bool shensu = false, bool trackCompletion = false)
    {
        string[] generals = [shensu ? XiahouYuan : "fixture:qiuyuan-actor", edition, "fixture:qiuyuan-opposite", "fixture:qiuyuan-neighbor"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock, trackCompletion));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Actor,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(shensu || P(game) is { PlayerSeat: Actor, Kind: DecisionKind.PlayCard }, "The actor begins at normal Play.");
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock, bool trackCompletion) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-qiuyuan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, trackCompletion
                ? [Original, Hero, XiahouYuan, "ol:xu-jing"] : [Original, Hero, XiahouYuan]);
            foreach (var peer in generals.Where(id => id.StartsWith("fixture:", StringComparison.Ordinal)))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "求援回归牌堆", 6, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "求援回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
