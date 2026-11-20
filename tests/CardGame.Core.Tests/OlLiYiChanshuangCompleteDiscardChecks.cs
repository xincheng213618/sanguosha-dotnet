using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLiYiChanshuangCompleteDiscardChecks
{
    private const string LiYi = "ol:li-yi", Chanshuang = "ol:chanshuang", Wusheng = "classic:wusheng";
    private const string Mode = "identity:chanshuang-complete-discard", Deck = "fixture:chanshuang-complete-discard-deck";
    private const string DiscardReason = "skill-program.li-yi.chanshuang.discard";
    private static readonly string[] Generals = [LiYi, "fixture:chanshuang-peer", "fixture:chanshuang-other-one", "fixture:chanshuang-other-two"];

    internal static void PostSlashDodgeCannotFundTheSecondDiscardCold()
    {
        const int owner = 0, peer = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);

        var opener = Player(owner).Hand.First(card => card.Kind == CardKind.Dodge);
        var initialPeer = Player(peer);
        var peerCards = initialPeer.Hand.Select(card => card.Id).ToArray();
        Require(Player(owner).HandCount == 2 && peerCards.Length == 2 && initialPeer.Equipment.Count == 0 &&
            initialPeer.Hand.All(card => card.Kind == CardKind.Dodge),
            "The second executor can pay two cards when both votes are offered.");
        var play = P(game)!;
        Accept(game, new UseProgramSkillCommand(owner, Chanshuang, "simultaneous-options", [], [peer], game.Revision, play.PromptId));
        Choose(owner, "slash");
        Require(Facts<ChanshuangVoteRevealedEvent>().Length == 0, "Li Yi's vote remains private until the second vote.");
        Choose(peer, "discard");
        var started = Facts<ChanshuangStartedEvent>().Single();
        Require(Facts<ChanshuangVoteRevealedEvent>().SequenceEqual([
            new(started.FrameId, 0, owner, ChanshuangOption.Slash), new(started.FrameId, 1, peer, ChanshuangOption.Discard)]),
            "Both public votes retain the original owner-first order and the peer's selected two-card discard.");
        Choose(owner, "target", choice => choice.Targets.SequenceEqual([peer]));
        Choose(owner, "use", choice => choice.Cards.SequenceEqual([opener.Id]));

        var dodge = Next(game);
        var slash = Facts<ChanshuangSlashIssuedEvent>().Single();
        var native = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == slash.UseId);
        Require(dodge is { PlayerSeat: peer, Kind: DecisionKind.RespondDodge } && slash.FrameId == started.FrameId && slash.Cursor == 0 &&
            native.Action is { EffectiveKind: CardKind.Slash, ActorSeat: owner } action && action.ActionId == slash.ActionId &&
            action.ConversionChain is [{ SkillId: Wusheng }] && action.PhysicalCards.Select(card => card.CardId).SequenceEqual([opener.Id]) &&
            dodge.Choices.Any(choice => choice.Cards.SequenceEqual([peerCards[0]])),
            "Chanshuang's first item issues a real one-material Slash and the peer can use a physical Dodge.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == dodge.PromptId && game.ResolutionStack.OfType<CardUseFrame>()
            .Any(frame => frame.Id == slash.UseId && frame.Action?.ActionId == slash.ActionId) && Player(peer).HandCount == 2,
            "Cold restore preserves the same native Dodge before the peer loses a card.");
        Answer(game, choice => choice.Cards.SequenceEqual([peerCards[0]]));

        var afterResponse = Next(game);
        var response = game.CardMovements.Single(move => move.CardId == peerCards[0] && move.Reason == CardMoveReasons.Respond);
        var retained = peerCards[1];
        Require(response.From == CardLocation.Hand(peer) && response.To == CardLocation.Processing &&
            Player(peer).Hand.Select(card => card.Id).SequenceEqual([retained]) && Player(peer).Hp == initialPeer.Hp &&
            Facts<ChanshuangSlashReturnedEvent>().Single() == new ChanshuangSlashReturnedEvent(started.FrameId, 0, slash.UseId, slash.ActionId) &&
            Facts<CardUseFinishedEvent>().Count(fact => fact.ResolutionId == slash.UseId) == 1,
            "The paid Dodge returns the first native Slash once and leaves precisely one eligible card for the peer's next item.");

        var offeredUnderpayment = afterResponse is { PlayerSeat: peer, SkillPrompt.SkillId: Chanshuang } &&
            afterResponse.Choices.Any(choice => choice.Cards.SequenceEqual([retained]));
        if (offeredUnderpayment)
        {
            // Drive the obsolete choice through the public command to expose the partial physical payment.
            Answer(game, choice => choice.Cards.SequenceEqual([retained]));
            afterResponse = Next(game);
        }

        var paid = game.CardMovements.Where(move => move.Reason.Value == DiscardReason).ToArray();
        Require(!offeredUnderpayment && paid.Length == 0 && Player(peer).Hand.Select(card => card.Id).SequenceEqual([retained]) &&
            !Facts<ChanshuangCostIssuedEvent>().Any(fact => fact.FrameId == started.FrameId && fact.Cursor == 1),
            $"The second frozen item requires two eligible cards and must settle unpaid; observed {paid.Length} actual discard movement(s).");
        Require(Facts<ChanshuangItemCompletedEvent>().SequenceEqual([
                new(started.FrameId, 0, owner, ChanshuangOption.Slash, true, slash.UseId),
                new(started.FrameId, 1, peer, ChanshuangOption.Discard, false, null)]),
            "The original Chanshuang records the executed Slash and unfulfilled discard in order.");
        Require(Facts<ChanshuangCompletedEvent>().Single() == new ChanshuangCompletedEvent(started.FrameId, 2) &&
            Facts<ProgramSkillResolvedEvent>().Count(fact => fact.FrameId == started.FrameId && fact.Completed) == 1 &&
            afterResponse is { Kind: DecisionKind.PlayCard, PlayerSeat: owner },
            "The original activation completes once and returns to Li Yi's actual Play.");

        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        void Choose(int seat, string option, Func<PromptChoice, bool>? filter = null)
        {
            var prompt = Next(game);
            Require(prompt.PlayerSeat == seat && prompt.SkillPrompt?.SkillId == Chanshuang,
                $"Expected the original Chanshuang {option} choice for seat {seat}.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option && (filter is null || filter(choice)));
        }
    }

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-chanshuang-complete-discard", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new LiYiBuilder(builder), LiYi, "classic:guan-yu");
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定红桃闪", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "缠双双项", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class LiYiBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == LiYi
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Wusheng] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
