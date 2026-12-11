using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieCaoRuiChecks
{
    private const string Hero = "card:anniversary-jie-cao-rui", Mingjian = "card:anniversary-jie-mingjian";
    private const string Classic = "classic:cao-rui", Gift = "give-all-hand-next-turn";
    private const string Huituo = "classic:huituo", Trigger = "judge-for-damage-benefit";
    private const string Mode = "identity:classic-anniversary-jie-cao-rui", Deck = "fixture:anniversary-jie-cao-rui-deck";
    private const int Giver = 0, Recipient = 1, Victim = 2, Peer = 3;
    private static readonly string[] Peers = ["fixture:mingjian-recipient", "fixture:mingjian-victim", "fixture:mingjian-peer"];

    internal static void MingjianFirstDamageBelongsToGiverCold()
    {
        Check(Hero, Suit.Club);
        Check(Hero, Suit.Heart);
        Check(Classic, Suit.Club);
    }

    private static void Check(string general, Suit suit)
    {
        var skill = general == Hero ? Mingjian : "classic:mingjian";
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", suit, 7), 32).ToArray();
        var (probe, _) = Start(general, stock);
        var hand = View(probe, Giver).Hand.Select(card => card.Id).ToArray();
        stock[hand[0] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[hand[1] - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Start(general, stock);
        Require(registry.Generals[general].SkillIds.SequenceEqual([Huituo, skill, "classic:xingshuai"]),
            "Both Cao Rui editions share Huituo and Xingshuai and select their own Mingjian.");
        Accept(game, new UseProgramSkillCommand(Giver, skill, Gift, [], [Recipient], game.Revision, P(game)!.PromptId));
        Settle(game);
        var grants = Facts<ProgramNextTurnRuleModifierQueuedEvent>(game).Select(item => item.Modifier).ToArray();
        Require(View(game, Giver).HandCount == 0 && hand.All(id => View(game, Recipient).Hand.Any(card => card.Id == id)) &&
            grants.Length == 2 && grants.All(grant => grant is { TargetSeat: Recipient, Amount: 1, Source.OwnerSeat: Giver } &&
                grant.Source.SkillId == skill && grant.Source.BindingId == Gift) &&
            grants.Select(grant => grant.Query).ToHashSet().SetEquals([SkillRuleQuery.HandLimit, SkillRuleQuery.SlashLimit]),
            "The whole hand and both next-turn allowances come from the same giver.");
        game = Cold(game, registry);
        End(game, Giver, Recipient);
        Require(View(game, Recipient) is { Hp: 4, HandLimit: 5 }, "The recipient's hand limit increases for this turn.");
        if (general == Hero && suit == Suit.Club)
            VerifyDuelSource(game, registry);
        Play(game, LegalActionKind.Alcohol);
        ExpectPlay(game);
        if (general == Hero && suit == Suit.Heart)
        {
            var self = Cold(game, registry);
            var hp = View(self, Giver).Hp;
            Slash(self, Giver);
            Require(View(self, Giver).Hp == hp - 2, "The first Slash hits Cao Rui himself for two.");
            self = Judge(self, registry, Giver, suit);
            Require(View(self, Giver).Hp == hp - 1, "The first red Huituo recovers one before the next offer.");
            self = Judge(self, registry, Giver, suit);
            ExpectPlay(self);
            Require(View(self, Giver).Hp == hp && Facts<DamageAppliedEvent>(self).Count() == 1 &&
                Facts<JudgmentResolvedEvent>(self).Select(item => item.ParentResolutionId).Distinct().Count() == 2,
                "Receiving the injury and granting Mingjian each offer a separate Huituo on the same damage.");
            AssertSame(self, GameReplay.Replay(self.CreateCheckpoint().Options, self.AcceptedCommands, registry));
        }
        Slash(game);
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Recipient, TargetSeat: Victim, Amount: 2 },
            "Alcohol and the first physical Slash inflict one two-point injury.");

        if (general == Classic)
        {
            VerifySecondSlash(game, judgments: 0);
            return;
        }

        if (suit == Suit.Club)
        {
            var declined = Cold(game, registry);
            Skip(declined);
            VerifySecondSlash(Cold(declined, registry), judgments: 0);
        }

        var target = suit == Suit.Heart ? Victim : Peer;
        var before = View(game, target);
        game = Judge(game, registry, target, suit);
        ExpectPlay(game);
        var after = View(game, target);
        if (suit == Suit.Heart)
            Require(after.Hp == before.Hp + 1 && after.HandCount == before.HandCount &&
                Facts<RecoveryAppliedEvent>(game).Single() is { SourceSeat: Giver, TargetSeat: Victim, Amount: 1 },
                "A red judgment heals one even though the original damage was two.");
        else
            Require(after.HandCount == before.HandCount + 2 && !Facts<RecoveryAppliedEvent>(game).Any() &&
                game.CardMovements.Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Peer) &&
                    move.Reason.Value == "skill-program.judgment-color.draw") == 2,
                "A black judgment draws the actual two damage for the chosen third party.");

        VerifySecondSlash(game, judgments: 1);
        End(game, Recipient, Victim);
        End(game, Victim, Peer);
        End(game, Peer, Giver);
        End(game, Giver, Recipient);
        game = Cold(game, registry);
        Require(View(game, Recipient).HandLimit == 4, "The next unassisted turn has the normal hand limit.");
        Slash(game);
        ExpectPlay(game);
        Require(Facts<DamageAppliedEvent>(game).Count() == 3 && Facts<JudgmentResolvedEvent>(game).Count() == 1,
            "The first injury on the following turn cannot use the expired Mingjian grant.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static GameEngine Judge(GameEngine game, ContentRegistry registry, int target, Suit suit)
    {
        Require(Next(game) is { PlayerSeat: Giver, SkillPrompt.SkillId: Huituo } offer &&
            offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            "Only Cao Rui decides whether to invoke the original Huituo.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: Giver } selection && selection.ValidTargetSeats.Contains(target),
            "The giver chooses the player who receives the judgment.");
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Huituo);
        Require(parent is { OwnerSeat: Giver, TriggerId: Trigger, WindowContext.Amount: 2 },
            "The giver's original Huituo binding retains the actual damage amount.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Targets.SequenceEqual([target]));
        Next(game);
        var result = Facts<JudgmentResolvedEvent>(game).Single(item => item.ParentResolutionId == parent.Id);
        Require(result.Reason == "huituo" && result.TargetSeat == target && result.Suit == suit &&
            game.CardMovements.Count(move => move.CardId == result.CardId && move.To == CardLocation.DiscardPile) == 1,
            "The judgment returns to the chosen Huituo frame and discards its own card once.");
        return game;
    }

    private static void VerifyDuelSource(GameEngine original, ContentRegistry registry)
    {
        var game = Cold(original, registry);
        Play(game, LegalActionKind.Duel);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Victim }, "The challenged player may answer.");
        Answer(game, choice => choice.Cards.Count == 1);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Recipient }, "The recipient may concede.");
        Answer(game, choice => choice.Cards.Count == 0);
        ExpectPlay(game);
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Victim, TargetSeat: Recipient },
            "Duel damage credited to a different player cannot consume the recipient's first damage.");
        game = Cold(game, registry);
        Slash(game);
        Require(Next(game) is { PlayerSeat: Giver, SkillPrompt.SkillId: Huituo },
            "The first damage actually dealt by the recipient still permits Huituo.");
        Skip(game);
        ExpectPlay(game);

        game = Cold(original, registry);
        Play(game, LegalActionKind.Duel);
        Next(game);
        Answer(game, choice => choice.Cards.Count == 0);
        Require(Next(game) is { PlayerSeat: Giver, SkillPrompt.SkillId: Huituo },
            "The recipient's own Duel damage also qualifies.");
        Skip(game);
        ExpectPlay(game);
        Slash(game);
        ExpectPlay(game);
    }

    private static void VerifySecondSlash(GameEngine game, int judgments)
    {
        ExpectPlay(game);
        Slash(game);
        ExpectPlay(game);
        Require(Facts<DamageAppliedEvent>(game).Select(item => item.Amount).SequenceEqual([2, 1]) &&
            Facts<JudgmentResolvedEvent>(game).Count() == judgments &&
            !game.GetLegalActions(Recipient).Any(action => action.Kind == LegalActionKind.Slash),
            "The second Slash spends the extra allowance without a second offer, even after a decline.");
    }

    private static void Slash(GameEngine game, int target = Victim)
    {
        Play(game, LegalActionKind.Slash, target);
        if (Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == target)
        {
            Answer(game, choice => choice.Cards.Count == 0);
            Next(game);
        }
    }

    private static void Play(GameEngine game, LegalActionKind kind, int target = Victim)
    {
        var action = game.GetLegalActions(Recipient).FirstOrDefault(item => item.Kind == kind && item.ConversionSource is null &&
            (kind == LegalActionKind.Alcohol || item.TargetSeats.SequenceEqual([target])))
            ?? throw new InvalidOperationException($"Expected a legal {kind} against seat {target}.");
        Accept(game, new PlayCardCommand(Recipient, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void End(GameEngine game, int actor, int next)
    {
        Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == next,
            $"Expected seat {next} to begin its own Play phase.");
    }

    private static void ExpectPlay(GameEngine game) => Require(Next(game) is { PlayerSeat: Recipient, Kind: DecisionKind.PlayCard },
        "The original Slash returns to the recipient's Play without another skill offer.");
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve the gift, the judgment and each seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [general, .. Peers];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Giver,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-cao-rui", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Classic, Hero);
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", peer == generals[Victim] ? 6 : 4));
            builder.AddDeck(new(Deck, "明鉴判定牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "明鉴判定场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
