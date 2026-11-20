using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class ClassicTieqiTianduJudgmentEntryChecks
{
    private const string MaChao = "classic:ma-chao", Tieqi = "classic:tieqi", Tiandu = "classic:tiandu";
    private const string Peer = "fixture:tieqi-judgment-peer", Deck = "fixture:tieqi-red-judgment-deck";
    private const string JudgmentReason = "skill.slash-response-judgment";
    private const string Claim = "skill-program.classic:tiandu.claimJudgmentCard";

    internal static void ClaimedRedJudgmentStillProhibitsDodgeAndStaysInHandCold()
    {
        const int owner = 0, target = 1;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [new(CardKind.Dodge, Suit.Diamond, 2)] };
        var setup = new ShanheBattleSetup(31, 1, "tieqi-tiandu-original-judgment", MaChao, 4, 0, 0, 0, 0,
            [Tiandu], [new(CardKind.Slash, Suit.Spade, 7)], [], [peer, peer], [peer], new string('e', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, content);

        Accept(game, new StartGameCommand());
        Settle(game);
        var dodge = game.CreateSnapshot(target).Players[target].Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        var slash = game.GetLegalActions(owner).Single(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([target]));
        var slashId = slash.CardId!.Value;
        Accept(game, new PlayCardCommand(owner, slashId, slash.TargetSeats, game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: owner, SkillPrompt.SkillId: Tieqi });
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slashId);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Reach(game, prompt => prompt is { PlayerSeat: owner, Kind: DecisionKind.ProgramJudgmentTrigger });

        var judgment = game.ResolutionStack.OfType<JudgmentFrame>().Single();
        var tieqi = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == judgment.ParentFrameId);
        var window = game.ResolutionStack.OfType<ProgramJudgmentTriggerWindowFrame>().Single();
        var result = Facts<JudgmentResolvedEvent>(game).Single(entry => entry.ResolutionId == judgment.Id);
        var cardId = result.CardId ?? throw new InvalidOperationException("Tieqi needs the original physical judgment card.");
        var reveal = game.CardMovements.Single(move => move.CardId == cardId && move.Reason == CardMoveReasons.JudgmentReveal);
        Require(tieqi.SkillId == Tieqi && result is { Reason: JudgmentReason, Suit: Suit.Heart, TargetSeat: owner } &&
            result.ParentResolutionId == tieqi.Id && window.Judgment.JudgmentFrameId == judgment.Id &&
            window.Candidates[window.CandidateIndex].SkillId == Tiandu &&
            reveal.From == CardLocation.DrawPile && reveal.To == CardLocation.Judgment(owner),
            "The original Tieqi reveals a real Heart and the genuine Tiandu can claim that finalized entity.");

        var promptId = P(game)!.PromptId;
        var claimed = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(P(claimed)?.PromptId == promptId && Facts<JudgmentResolvedEvent>(claimed).SequenceEqual([result]) &&
            Location(claimed, cardId) == CardLocation.Judgment(owner),
            "Cold replay keeps the original finalized judgment and Tiandu's unresolved public-command choice.");
        Answer(claimed, choice => choice.Parameters.GetValueOrDefault("action") == "program-judgment-trigger-activate");
        Settle(claimed);
        CheckOriginalSlash(claimed);

        var claim = Facts<ProgramJudgmentCardClaimedEvent>(claimed).Single();
        var moves = claimed.CardMovements.Where(move => move.CardId == cardId).ToArray();
        var gain = moves.Single(move => move.Reason.Value == Claim);
        Require(claim.JudgmentFrameId == judgment.Id && claim.SkillId == Tiandu && claim.OwnerSeat == owner && claim.CardId == cardId &&
            gain.From == reveal.To && gain.To == CardLocation.Hand(owner) && gain.Sequence > reveal.Sequence,
            "Tiandu acquired the exact paid judgment entity from the original Judgment area.");
        Require(moves.SequenceEqual([reveal, gain]) && Location(claimed, cardId) == CardLocation.Hand(owner),
            $"Tieqi can read the red result but must leave Tiandu's claimed entity in hand. " +
            $"Actual final movement: {moves[^1].From} -> {moves[^1].To} ({moves[^1].Reason.Value}).");

        Answer(game, choice => choice.Parameters.GetValueOrDefault("action") == "program-judgment-trigger-skip");
        Settle(game);
        CheckOriginalSlash(game);
        var unclaimed = game.CardMovements.Where(move => move.CardId == cardId).ToArray();
        Require(unclaimed is [var first, var returned, var cleanup] && first == reveal &&
            returned.From == reveal.To && returned.To == CardLocation.Processing &&
            cleanup.From == returned.To && cleanup.To == CardLocation.DiscardPile &&
            !Facts<ProgramJudgmentCardClaimedEvent>(game).Any(),
            "Declining the same Tiandu offer leaves the judgment entity available for ordinary Tieqi cleanup.");

        void CheckOriginalSlash(GameEngine current)
        {
            Require(Facts<CardUseFinishedEvent>(current).Count(entry => entry.ResolutionId == use.Id && entry.CardId == slashId) == 1 &&
                Facts<DamageAppliedEvent>(current).Single() is { SourceSeat: owner, TargetSeat: target, Amount: 1 } damage &&
                damage.SourceCardUseResolutionId == use.Id && Location(current, dodge) == CardLocation.Hand(target) &&
                !Facts<ResponseRequestedEvent>(current).Any(entry => entry.TargetSeat == target && entry.RequiredCardKind == CardKind.Dodge) &&
                current.Log.Any(entry => entry.ActorSeat == owner && entry.TargetSeat == target &&
                    entry.Message.Contains("【铁骑】", StringComparison.Ordinal) && entry.Message.Contains("不能使用【闪】", StringComparison.Ordinal)),
                "The frozen red result still denies the original target's actual Dodge and the same physical Slash deals one damage.");
        }
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static CardLocation Location(GameEngine game, int cardId) =>
        game.CreateCardZoneDiagnostics().Single(item => item.CardId == cardId).Location;

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-tieqi-judgment-entry", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, MaChao, "classic:guo-jia");
            builder.AddGeneral(new(Peer, "固定同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定红桃闪", 0, 2, [])
            {
                PhysicalCards = Enumerable.Range(1, 13).Select(rank => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, rank)).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "经典铁骑原判定", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [MaChao, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
