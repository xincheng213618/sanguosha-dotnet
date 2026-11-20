using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class OlQianZhaoWeifuDrawChecks
{
    private const string Hero = "ol:qian-zhao", Weifu = "ol:weifu", Zenrun = "ol:zenrun";
    private const string Peer = "fixture:weifu-replacement-peer", Deck = "fixture:weifu-replacement-deck";
    private const string DiscardReason = "skill-program.qian-zhao.weifu.discard", DrawReason = "skill-program.qian-zhao.weifu.draw";
    private const string TakeReason = "skill-program.sun-hong.zenrun.obtain";
    private const int Owner = 0, Donor = 1, Far = 2;

    internal static void MatchingJudgmentDrawReturnsOriginalZenrunReplacementCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [new(CardKind.Dodge, Suit.Club, 9)] };
        var setup = new ShanheBattleSetup(7, 1, "weifu-native-replacement", Hero, 4, 0, 0, 0, 0, [Zenrun],
            [new(CardKind.Dodge, Suit.Heart, 3), new(CardKind.Slash, Suit.Club, 7)], [],
            [peer, peer], [peer], new string('d', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, content);
        Submit(game, new StartGameCommand());
        Reach(game, prompt => IsOwnerPlay(prompt) || IsReplacementOffer(prompt));
        if (IsReplacementOffer(Prompt(game)!))
        {
            Answer(game, choice => Action(choice) == "skip");
            Reach(game, IsOwnerPlay);
        }

        var turn = game.State.TurnNumber;
        var cost = View(game, Owner).Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart, Rank: 3 }).Id;
        var slash = View(game, Owner).Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var donorCard = View(game, Donor).Hand.Single().Id;
        Require(game.GetLegalActions(Owner).Any(action => IsSlashAt(action, slash, Donor)) &&
            game.GetLegalActions(Owner).All(action => !IsSlashAt(action, slash, Far)),
            "The original physical Slash can target the adjacent donor and has no ordinary action for seat two.");

        Submit(game, new UseProgramSkillCommand(Owner, Weifu, "discard-and-judge", [cost], [], game.Revision, Prompt(game)!.PromptId));
        Reach(game, prompt => IsReplacementOffer(prompt) || IsOwnerPlay(prompt));
        var paid = Facts<WeifuPaidEvent>(game).Single();
        var judged = Facts<WeifuJudgedEvent>(game).Single();
        var judgment = Facts<JudgmentResolvedEvent>(game).Single(fact => fact.ResolutionId == judged.JudgmentId);
        var grant = Facts<WeifuGrantedEvent>(game).Single();
        Require(paid is { CardId: var discarded, Category: SkillProgramCardCategory.Basic, TurnOwnerSeat: Owner } && discarded == cost &&
            paid.FrameId == judged.FrameId && grant.FrameId == judged.FrameId && grant.JudgmentId == judgment.ResolutionId &&
            grant is { Category: SkillProgramCardCategory.Basic, Source.OwnerSeat: Owner } && grant.ActualTurn == turn &&
            judged.Category == paid.Category && judged.Kind == CardKind.Dodge && judgment is { TargetSeat: Owner, Reason: "weifu", CardKind: CardKind.Dodge } &&
            judgment.ParentResolutionId == paid.FrameId && judgment.CardId == judged.CardId &&
            game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile && move.Reason.Value == DiscardReason) == 1 &&
            game.CardMovements.Count(move => move.CardId == judged.CardId && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.JudgmentFinish) == 1,
            "The physical Basic discard and finalized Basic judgment match and issue one exact category grant, with the real judgment card already cleaned up.");
        Require(IsReplacementOffer(Prompt(game)!), "The matching original Weifu judgment must offer Zenrun for its Draw1 before paying from the pile. " +
            $"Observed {game.CardMovements.Count(move => move.Reason.Value == DrawReason)} physical Weifu draw(s).");

        var attempt = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        var program = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == paid.FrameId);
        Require(attempt is { Context: { ParentFrameId: var parent, RecipientSeat: Owner, RequestedCount: 1, ActualPhase.Kind: ActualDiscardRecoveryPhaseKind.Play },
                Return.Kind: NativeDrawAttemptReturnKind.ProgramOperation } && parent == program.Id && attempt.Context.Reason.Value == DrawReason &&
            program.Weifu?.JudgmentId == judgment.ResolutionId && Facts<WeifuDrawPaidEvent>(game).Length == 0,
            "Only the original Weifu judgment producer owns this native Draw1 request and its replacement choice.");
        var ordinary = Cold(game, content);
        Answer(game, choice => Action(choice) == "activate");
        Reach(game, prompt => prompt.PlayerSeat == Owner && HasBranch(prompt, "target"));
        Answer(game, choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([Donor]));
        Reach(game, prompt => prompt.PlayerSeat == Owner && HasBranch(prompt, "pick"));
        Answer(game, choice => Branch(choice) == "pick" && choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) && choice.Cards.Count == 0);
        Answer(game, choice => Branch(choice) == "take");
        Reach(game, prompt => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Zenrun } && HasBranch(prompt, "block"));

        var zenrun = Facts<ZenrunPaidEvent>(game).Single();
        var promptId = Prompt(game)!.PromptId;
        Require(zenrun.AttemptFrameId == attempt.Id && zenrun.SourceSeat == Donor && zenrun.Count == 1 &&
            Replacement(game, attempt.Id)?.GainedIds.SequenceEqual([donorCard]) == true &&
            Facts<WeifuDrawPaidEvent>(game).Length == 0 && View(game, Owner).Hand.Any(card => card.Id == donorCard),
            "The real original replacement card has been delivered once while the donor still owns the pending compensation choice.");
        game = Cold(game, content);
        Require(Prompt(game)?.PromptId == promptId && Prompt(game)?.PlayerSeat == Donor &&
            Replacement(game, attempt.Id)?.GainedIds.SequenceEqual([donorCard]) == true,
            "Cold restore preserves the original request, exact gained entity and the donor's choice.");
        Answer(game, choice => Branch(choice) == "block");
        Reach(game, IsOwnerPlay);
        Require(Facts<NativeDrawAttemptDecidedEvent>(game).Single(fact => fact.AttemptFrameId == attempt.Id) ==
                new NativeDrawAttemptDecidedEvent(attempt.Id, paid.FrameId, Owner, 1, true) &&
            Facts<WeifuDrawPaidEvent>(game).SequenceEqual([new(paid.FrameId, 0)]) &&
            Facts<QianZhaoCompletedEvent>(game).Count(fact => fact.FrameId == paid.FrameId && fact.SkillId == Weifu) == 1 &&
            Facts<WeifuGrantedEvent>(game).SequenceEqual([grant]) && Facts<WeifuGrantConsumedEvent>(game).Length == 0 &&
            game.CardMovements.Count(move => move.CardId == donorCard && move.From == CardLocation.Hand(Donor) && move.To == CardLocation.Hand(Owner) && move.Reason.Value == TakeReason) == 1 &&
            game.CardMovements.All(move => move.Reason.Value != DrawReason),
            "The original Weifu returns the paid replacement with zero physical draws and its one matching-category grant remains unspent.");

        var attack = game.GetLegalActions(Owner).Single(action => IsSlashAt(action, slash, Donor));
        Submit(game, new PlayCardCommand(Owner, slash, attack.TargetSeats, game.Revision, Prompt(game)!.PromptId, attack.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Weifu } && HasBranch(prompt, "weifu-finish"));
        var issued = Facts<WeifuUseIssuedEvent>(game).Single();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId);
        Require(use.Action?.PhysicalCards.Single().CardId == slash && use.WeifuUse is { Category: SkillProgramCardCategory.Basic, Grants: [var originalGrant] } &&
            originalGrant == grant && issued.GrantCount == 1 && issued.ActorSeat == Owner && issued.ActualTurn == turn &&
            Facts<WeifuGrantConsumedEvent>(game).Single() == new WeifuGrantConsumedEvent(grant.FrameId, use.Id, issued.ActionId, Owner, SkillProgramCardCategory.Basic, false),
            "The next real Basic use consumes exactly the same original judgment grant.");
        Answer(game, choice => Branch(choice) == "weifu-target" && choice.Targets.SequenceEqual([Far]));
        Reach(game, prompt => prompt.PlayerSeat == Owner && HasBranch(prompt, "weifu-finish") || prompt.Kind == DecisionKind.RespondDodge || IsOwnerPlay(prompt));
        if (HasBranch(Prompt(game)!, "weifu-finish"))
            Answer(game, choice => Branch(choice) == "weifu-finish");
        Require(Facts<WeifuTargetAddedEvent>(game).Single() is { TargetSeat: Far } added && added.UseId == use.Id && added.ActionId == issued.ActionId,
            "The same physical Slash adds the previously out-of-range target under the original Basic grant.");

        Answer(ordinary, choice => Action(choice) == "skip");
        Reach(ordinary, IsOwnerPlay);
        Require(ordinary.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray() is [var physical] &&
            physical.From == CardLocation.DrawPile && physical.To == CardLocation.Hand(Owner) &&
            View(ordinary, Owner).Hand.Any(card => card.Id == physical.CardId) && Facts<ZenrunPaidEvent>(ordinary).Length == 0,
            "Declining Zenrun delivers exactly one physical card from the draw pile to Weifu's original owner.");
        Require(Facts<NativeDrawAttemptDecidedEvent>(ordinary).Where(fact => fact.AttemptFrameId == attempt.Id)
                .SequenceEqual([new(attempt.Id, paid.FrameId, Owner, 1, false)]) &&
            Facts<WeifuDrawPaidEvent>(ordinary).SequenceEqual([new(paid.FrameId, 1)]) &&
            Facts<QianZhaoCompletedEvent>(ordinary).Count(fact => fact.FrameId == paid.FrameId && fact.SkillId == Weifu) == 1 &&
            Facts<WeifuGrantedEvent>(ordinary).SequenceEqual([grant]) && Facts<WeifuGrantConsumedEvent>(ordinary).Length == 0,
            "The same original request records one physical draw, preserves its unspent category grant and completes once.");
    }

    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard };
    private static bool IsReplacementOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Zenrun } && prompt.Choices.Any(choice => Action(choice) == "activate");
    private static bool IsSlashAt(LegalAction action, int slash, int target) => action is { Kind: LegalActionKind.Slash, ConversionSource: null } &&
        action.CardId == slash && action.TargetSeats.SequenceEqual([target]);
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static bool HasBranch(PendingDecision prompt, string branch) => prompt.Choices.Any(choice => Branch(choice) == branch);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static PendingDecision? Prompt(GameEngine game) => Enumerable.Range(0, game.PlayerCount)
        .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(prompt => prompt is not null);
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static NativeDrawReplacementResult? Replacement(GameEngine game, long id) =>
        game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Id == id).Replacement;

    private static void Submit(GameEngine game, GameCommand command)
    {
        var result = game.Submit(command);
        Require(result.Accepted, result.Error?.Message ?? "The original Weifu scenario command was rejected.");
    }

    private static void Answer(GameEngine game, Func<PromptChoice, bool> match)
    {
        var prompt = Prompt(game)!;
        Submit(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.Single(match).Id, game.Revision));
    }

    private static void Reach(GameEngine game, Func<PendingDecision, bool> goal)
    {
        for (var step = 0; step < 80; step++)
        {
            if (Prompt(game) is { } prompt)
            {
                Require(goal(prompt), $"Unexpected Weifu boundary ({prompt.PlayerSeat}/{prompt.Kind}/{prompt.SkillPrompt?.SkillId}).");
                return;
            }
            Submit(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The original Weifu game did not reach the expected public choice.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves all physical movements and each original player view.");
        return restored;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-weifu-draw-replacement", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var sunHong = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = sunHong.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description) { Program = sunHong.Programs[Zenrun], ProgramPresentation = zenrun });
            builder.AddGeneral(new(Peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定威抚判定牌", 0, 0, [new("standard:dodge", 24)]));
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "威抚原判定替换摸牌", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
