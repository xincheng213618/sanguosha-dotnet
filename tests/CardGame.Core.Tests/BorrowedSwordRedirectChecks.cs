using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class BorrowedSwordRedirectChecks
{
    private const string Gujing = "happy:gujing";
    private const string Mode = "identity:classic-borrowed-sword-redirect", Deck = "fixture:borrowed-sword-redirect-deck";
    private const int WeiYan = 0, SlashTarget = 1, WeaponOwner = 2, Borrower = 3;
    private static readonly string[] Generals = Enumerable.Range(0, 4)
        .Select(seat => $"fixture:borrowed-sword-redirect-{seat}").ToArray();

    public static void GujingRedirectDoesNotPublishWeaponDeliveryCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(),
            new StandardActiveSkillExpansionPackage(includeJijiu: true), new StandardRescueSkillExpansionPackage(),
            new StandardClassicGeneralPackage(), new Fixture());
        for (var seed = 7; seed < 31; seed++)
        {
            var game = Start(registry, seed);
            var bone = game.CreateSnapshot(WeiYan).Players[WeiYan].Hand.First().Id;
            Accept(game, new UseProgramSkillCommand(WeiYan, Gujing, "bone-path", [], [Borrower],
                game.Revision, P(game)!.PromptId));
            foreach (var option in new[] { $"card:{bone}", "slot:Weapon", $"abolish:{bone}", "finish" })
            {
                Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                    prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
            }

            ReachPlay(game, WeiYan);
            var issue = Events<HappyWeiYanGujingIssuedEvent>(game).Single();
            Require(Events<HappyWeiYanGujingAbolishedEvent>(game).Single() is
                    { Holder: Borrower, Slot: EquipmentSlot.Weapon } abolished && abolished.FrameId == issue.FrameId &&
                game.CreateSnapshot(Borrower).Players[Borrower].EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon, 1) == 0,
                "Stock Gujing must pay the real bone and abolish the Borrowed Sword user's Weapon slot.");

            EndPlay(game, WeiYan);
            EndPlay(game, SlashTarget);
            ReachPlay(game, WeaponOwner);
            var ownerHand = game.CreateSnapshot(WeaponOwner).Players[WeaponOwner].Hand;
            var weapon = ownerHand.FirstOrDefault(card => card.Kind == CardKind.QinggangSword);
            if (weapon is null || !ownerHand.Any(card => card.Kind == CardKind.Slash))
                continue;
            Accept(game, new PlayCardCommand(WeaponOwner, weapon.Id, [], game.Revision, P(game)!.PromptId));
            EndPlay(game, WeaponOwner);

            ReachPlay(game, Borrower);
            var action = game.GetLegalActions(Borrower).FirstOrDefault(candidate =>
                candidate.Kind == LegalActionKind.BorrowedSword && candidate.TargetSeats.SequenceEqual([WeaponOwner, SlashTarget]));
            if (action is null)
                continue;

            Accept(game, new PlayCardCommand(Borrower, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId));
            Reach(game, prompt => prompt is { PlayerSeat: WeaponOwner, Kind: DecisionKind.RespondSlash });
            var promptId = P(game)!.PromptId;
            var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.BorrowedSword);
            game = Cold(game, registry);
            Require(P(game)?.PromptId == promptId && game.ResolutionStack.OfType<CardUseFrame>().Any(frame => frame.Id == use.Id),
                "Cold replay must retain the native Borrowed Sword response on its original use.");
            var beforeLogs = game.Log.Count;
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "borrowed-sword-give-weapon");
            ReachPlay(game, Borrower);

            var movements = game.CardMovements.Where(move => move.CardId == weapon.Id && move.Reason == CardMoveReasons.BorrowedSwordGive).ToArray();
            Require(movements is [var removal, var gain] && removal.From == CardLocation.Equipment(WeaponOwner) &&
                removal.To == CardLocation.Processing && gain.From == CardLocation.Processing && gain.To == CardLocation.Hand(WeiYan) &&
                gain.HappyWeiYanGainDestination is { RequestedTo: var requested, IssueFrameId: var issuer } &&
                requested == CardLocation.Hand(Borrower) && issuer == issue.FrameId,
                "The actual weapon departure and Gujing replacement arrival must settle the exact physical entity.");
            var borrower = game.CreateSnapshot(Borrower).Players[Borrower];
            Require(game.CreateSnapshot(WeiYan).Players[WeiYan].Hand.Any(card => card.Id == weapon.Id) &&
                borrower.Hand.All(card => card.Id != weapon.Id),
                "The redirected weapon belongs to Wei Yan.");
            Require(Events<BorrowedSwordResolvedEvent>(game).Single(fact => fact.ResolutionId == use.Id) is
                    { UsedSlash: false, TransferredWeaponCardId: null, TransferredWeaponKind: null } &&
                !Events<NativeCardsGivenEvent>(game).Any(fact => fact.ProducerId == use.Id && fact.Recipient == Borrower),
                "Borrowed Sword must report delivery only when its user actually received the weapon.");
            Require(game.Log.Skip(beforeLogs).Where(entry => entry.Type == "CardEffect" && entry.ActorSeat == WeaponOwner)
                    .All(entry => !entry.Message.Contains("销毁", StringComparison.Ordinal) &&
                        !entry.Message.Contains($"交给 {borrower.Name}", StringComparison.Ordinal)),
                "The redirected weapon should not be logged as destroyed or given to the Borrowed Sword user.");
            _ = Cold(game, registry);
            return;
        }

        throw new InvalidOperationException("No bounded Borrowed Sword redirect fixture had both a wielded weapon and a Borrowed Sword.");
    }

    private static GameEngine Start(ContentRegistry registry, int seed)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = seed, PlayerCount = 4, HumanSeat = WeiYan,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision,
                selection.PromptId));
            Reach(game, _ => true);
        }

        ReachPlay(game, WeiYan);
        return game;
    }

    private static void ReachPlay(GameEngine game, int seat) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);

    private static void EndPlay(GameEngine game, int seat)
    {
        ReachPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "The accepted command journal must replay the same movement and seat views.");
        return restored;
    }

    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-borrowed-sword-redirect", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            for (var seat = 0; seat < Generals.Length; seat++)
                builder.AddGeneral(new(Generals[seat], $"交刀场景座位{seat}", "", seat == WeiYan ? Gujing : "standard:none", "shu", 6));
            var stock = new[] { "standard:slash", "standard:qinggang_sword", "classic:borrowed-sword" };
            builder.AddDeck(new(Deck, "交刀测试牌堆", 4, 2, [])
            {
                PhysicalCards = Enumerable.Range(0, 48).Select(index => new ContentDeckPhysicalCard(stock[index % stock.Length],
                    Suit.Spade, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "交刀测试场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
