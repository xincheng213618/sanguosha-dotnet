using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieWangYiChecks
{
    private const string Hero = "card:anniversary-jie-wang-yi";
    private const string SharedHero = "boundary:wang-yi";
    private const string Zhenlie = "boundary:zhenlie-current";
    private const string Miji = "boundary:miji-current";
    private const string Rival = "fixture:anniversary-wang-yi-rival";
    private const string Deck = "fixture:anniversary-wang-yi-deck";
    private const string GroupMode = "identity:anniversary-wang-yi-group-target";
    private const string HanSui = "ol:han-sui";
    private const string Niluan = "ol:niluan";
    private static readonly string[] GroupGenerals = [Hero, Rival, "fixture:anniversary-wang-yi-second", "fixture:anniversary-wang-yi-third"];
    private static readonly string[] EndingGenerals = [Hero, HanSui, GroupGenerals[2], GroupGenerals[3]];
    private const int Owner = 0;
    private const int Attacker = 1;

    internal static void PaidSlashAndEarnedEndingKeepTheSameSharedRulesCold()
    {
        var (game, content) = Start();
        var owner = View(game);
        var priorCard = owner.Hand.Single().Id;
        var equippedCard = owner.Equipment.Single().Id;
        var rivalCard = game.CreateSnapshot(Attacker).Players[Attacker].Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        Require(owner.MaxHp == 4 && owner.Hp == 3 &&
            owner.Skills!.Select(skill => skill.ContentId).SequenceEqual([Zhenlie, Miji]),
            "The selected four-maximum-HP general enters injured and exposes the bound shared Zhenlie and Miji skills.");
        EndPlay(game);
        Reach(game, prompt => IsPrompt(prompt, Zhenlie, "activate") || IsPrompt(prompt, Miji, "activate"));
        Require(IsPrompt(P(game)!, Miji, "activate"), "The initially injured Wang Yi can decide whether to use natural Miji.");
        Skip(game);
        Reach(game, prompt => IsPrompt(prompt, Zhenlie, "activate"));

        var focus = game.ResolutionStack.OfType<ActualUseTargetWindowFrame>().Single();
        var origin = focus.Contexts[focus.CandidateIndex].ActualUseTarget!;
        Require(origin.ActorSeat == Attacker && origin.TargetSeat == Owner && origin.EffectiveKind == CardKind.Slash &&
            origin.ActualTurnOwnerSeat == Attacker && View(game).Hp == 3,
            "An opponent's real Slash reaches the native targeted offer before either HP loss or damage.");
        game = Cold(game, content);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Zhenlie && prompt.Choices.Any(choice => Option(choice, "ending")));
        Require(View(game).Hp == 2 && Facts<PaidOwnTargetHpEvent>(game).Single().Receipt.ActualLost == 1 &&
            Facts<PaidOwnTargetAppliedEvent>(game).Single().CardUseFrameId == origin.CardUseFrameId &&
            Facts<DamageAppliedEvent>(game).All(damage => damage.TargetSeat != Owner),
            "The accepted choice pays exactly one native HP and invalidates the original Slash for Wang Yi only.");

        var took = Cold(game, content);
        Answer(took, choice => Option(choice, "obtain"));
        Reach(took, prompt => IsPrompt(prompt, Zhenlie, "select-and-move-owned-card"));
        Answer(took, choice => Action(choice, "select-and-move-owned-card"));
        Settle(took);
        Require(View(took).Hand.Any(card => card.Id == rivalCard) &&
            !Facts<EarnedActualEndingBenefitIssuedEvent>(took).Any() &&
            !Facts<LostHpDrawGiftFrozenEvent>(took).Any(),
            "The obtain branch takes the opponent's real card and does not earn a Miji occurrence.");

        game = Cold(game, content);
        Answer(game, choice => Option(choice, "ending"));
        Reach(game, prompt => IsPrompt(prompt, Miji, "activate"));
        var grant = Facts<EarnedActualEndingBenefitIssuedEvent>(game).Single().Benefit;
        Require(IsPrompt(P(game)!, Miji, "skip") && !Facts<LostHpDrawGiftFrozenEvent>(game).Any() &&
            !Facts<EarnedActualEndingBenefitConsumedEvent>(game).Any(),
            "The enemy Ending offers the earned Miji once and waits for acceptance before drawing.");
        game = Cold(game, content);
        Activate(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "limited-owned-gift"));
        var paid = Facts<LostHpDrawGiftFrozenEvent>(game).Single();
        var gifts = P(game)!.Choices.Where(choice => Action(choice, "limited-owned-gift")).ToArray();
        Require(grant.CardUseFrameId == origin.CardUseFrameId &&
            grant.BenefitSource.SkillId == Miji && paid.Source.BindingId == "earned-ending" &&
            paid.ActualTurnOwnerSeat == Attacker && paid.ActualTurnNumber == origin.ActualTurnNumber &&
            paid.MaximumGiftCount == 2 && paid.ActualDrawCount == 2 &&
            !P(game)!.Choices.Any(choice => Action(choice, "activate")) &&
            P(game)!.Choices.Any(choice => Action(choice, "finish-limited-owned-gift")) &&
            gifts.Length == 4 && gifts.All(choice => choice.Targets.SequenceEqual([Attacker])) &&
            gifts.Any(choice => choice.Cards.SequenceEqual([priorCard])) &&
            gifts.Any(choice => choice.Cards.SequenceEqual([equippedCard]) && choice.Parameters.GetValueOrDefault("source-zone") == "Equipment"),
            "The earned Miji draws both cards in the same enemy Ending and offers original hand, equipment and drawn cards only to another player.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "limited-owned-gift") &&
            choice.Cards.SequenceEqual([priorCard]) && choice.Targets.SequenceEqual([Attacker]));
        Reach(game, prompt => IsPrompt(prompt, Miji, "finish-limited-owned-gift"));
        Require(P(game)!.Choices.Any(choice => Action(choice, "limited-owned-gift")) &&
            P(game)!.Choices.All(choice => !choice.Cards.Contains(priorCard)),
            "The distribution can continue after one gift using only remaining owned entities.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "finish-limited-owned-gift"));
        Settle(game);
        var payment = Facts<LostHpOwnedCardGivenEvent>(game).Single();
        Require(payment is { CardId: var card, RecipientSeat: Attacker, PaidCount: 1, DeliveredCount: 1, MaximumGiftCount: 2 } &&
            card == priorCard && Facts<EarnedActualEndingBenefitConsumedEvent>(game).Single().Applied &&
            Facts<LostHpOwnedGiftFinishedEvent>(game).Single() is { PaidCount: 1, MaximumGiftCount: 2 } &&
            game.CreateSnapshot(Attacker).Players[Attacker].Hand.Any(item => item.Id == priorCard),
            "One existing physical card reaches the chosen recipient and the owner can finish below the two-card limit.");

        EndPlay(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "activate"));
        Activate(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "finish-limited-owned-gift"));
        var natural = Facts<LostHpDrawGiftFrozenEvent>(game).Last();
        Require(natural.Source.BindingId == "natural-ending" && natural.ProgramFrameId != paid.ProgramFrameId &&
            natural.ActualTurnOwnerSeat == Owner && natural.ActualTurnNumber > paid.ActualTurnNumber &&
            natural.MaximumGiftCount == 2 && natural.ActualDrawCount == 2,
            "Wang Yi's own Ending still offers her independent optional Miji after the earned one.");
        Answer(game, choice => Action(choice, "finish-limited-owned-gift"));
        Require(Facts<LostHpOwnedGiftFinishedEvent>(game).Last() is { PaidCount: 0, MaximumGiftCount: 2 },
            "The independently accepted own-Ending draw can give zero cards.");
        _ = Cold(game, content);
    }

    internal static void OrdinaryTrickIsNullifiedOnlyForThePaidTargetCold()
    {
        var (game, content) = StartIdentity(endingSlash: false);
        var before = View(game).Hp;
        EndPlay(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "activate") || prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker });
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker },
            "Full-health Wang Yi proceeds through her own Ending with no zero-card Miji offer.");

        var turn = game.State.TurnNumber;
        var useIds = new List<long>();
        for (var accepted = 1; accepted <= 2; accepted++)
        {
            var action = game.GetLegalActions(Attacker).First(item => item.Kind == LegalActionKind.ArrowBarrage);
            Accept(game, new PlayCardCommand(Attacker, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId));
            Reach(game, prompt => IsPrompt(prompt, Zhenlie, "activate"));
            var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.ArrowBarrage);
            var window = game.ResolutionStack.OfType<ActualUseTargetWindowFrame>().Single();
            Require(use.TargetSeats.Order().SequenceEqual([0, 2, 3]) && window.ParentFrameId == use.Id &&
                window.Contexts[window.CandidateIndex].ActualUseTarget is
                { ActorSeat: Attacker, TargetSeat: Owner, EffectiveKind: CardKind.ArrowBarrage },
                "A real group ordinary Trick offers Zhenlie from its original other-actor target window.");
            game = Cold(game, content);
            Activate(game);
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Zhenlie && prompt.Choices.Any(choice => Option(choice, "ending")));
            var attackerView = game.CreateSnapshot(Attacker).Players[Attacker];
            Require(attackerView.Equipment.Count == 0 && attackerView.Hand.Count == 2 - accepted &&
                P(game)!.Choices.Any(choice => Option(choice, "obtain")) == (accepted == 1),
                "Zhenlie offers obtaining a card only while the original user still has an eligible card.");
            Answer(game, choice => Option(choice, "ending"));
            for (var step = 0; step < 100 && P(game) is not { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker }; step++)
            {
                if (P(game) is { Kind: DecisionKind.RespondDodge or DecisionKind.Nullification })
                    Answer(game, choice => choice.Cards.Count == 0);
                else
                    Accept(game, new AdvanceOneStepCommand(game.Revision));
            }
            Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker } && View(game).Hp == before - accepted &&
                Facts<PaidOwnTargetHpEvent>(game).Single(fact => fact.Receipt.Use.CardUseFrameId == use.Id).Receipt.ActualLost == 1 &&
                Facts<ProgramCardEffectNullifiedEvent>(game).Single(fact => fact.CardUseFrameId == use.Id) is
                    { OwnerSeat: Owner, SourceSeat: Attacker } &&
                Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceCardUseResolutionId == use.Id)
                    .Select(fact => fact.TargetSeat).Order().SequenceEqual([2, 3]) &&
                Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1,
                "Each paid nullification protects Wang Yi alone while both other targets still take that Trick's actual damage.");
            useIds.Add(use.Id);
        }

        var grants = Facts<EarnedActualEndingBenefitIssuedEvent>(game).Select(fact => fact.Benefit).ToArray();
        Require(grants.Select(grant => grant.CardUseFrameId).SequenceEqual(useIds) &&
            grants.All(grant => grant.ActualTurnNumber == turn && grant.ActualTurnOwnerSeat == Attacker) &&
            !Facts<LostHpDrawGiftFrozenEvent>(game).Any(),
            "Both distinct Trick uses earn their own Miji in the same upcoming Ending.");
        Accept(game, new EndPlayPhaseCommand(Attacker, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPrompt(prompt, Miji, "activate"));
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        var firstOffer = ending.Items[ending.ItemIndex].EarnedBenefit!;
        var secondOffer = grants.Single(grant => grant.Id != firstOffer.Id);
        game = Cold(game, content);
        Skip(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "activate"));
        Require(Facts<EarnedActualEndingBenefitConsumedEvent>(game).Single() is { Applied: false } declined &&
            declined.Id == firstOffer.Id && !Facts<LostHpDrawGiftFrozenEvent>(game).Any(),
            "Declining the first offer consumes precisely that occurrence without drawing and leaves the second offer available.");
        game = Cold(game, content);
        Activate(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "finish-limited-owned-gift"));
        var occurrence = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Miji);
        var drawn = Facts<LostHpDrawGiftFrozenEvent>(game).Single(fact => fact.ProgramFrameId == occurrence.Id);
        Require(occurrence.WindowContext?.EarnedBenefit == secondOffer && drawn.ActualTurnOwnerSeat == Attacker &&
            drawn.ActualTurnNumber == turn && drawn.MaximumGiftCount == 2 && drawn.ActualDrawCount == 2,
            "The separately accepted second offer draws for current lost HP after both payments and before the turn closes.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "finish-limited-owned-gift"));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 2 });
        Require(Facts<LostHpOwnedGiftFinishedEvent>(game).Single().ProgramFrameId == occurrence.Id &&
            Facts<EarnedActualEndingBenefitConsumedEvent>(game).Select(fact => (fact.Id, fact.Applied))
                .SequenceEqual([(firstOffer.Id, false), (secondOffer.Id, true)]),
            "Each offer is consumed exactly once before the next turn and only the accepted one resolves a draw.");
        _ = Cold(game, content);
    }

    internal static void EndingSlashEarnsMijiInTheAlreadyOpenEndingCold()
    {
        var (game, content) = StartIdentity(endingSlash: true);
        var normalSlash = game.GetLegalActions(Owner).First(action => action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([Attacker]));
        Accept(game, new PlayCardCommand(Owner, normalSlash.CardId!.Value, normalSlash.TargetSeats, game.Revision, P(game)!.PromptId));
        Settle(game);
        var before = View(game).Hp;
        var turn = game.State.TurnNumber;
        var material = game.CreateSnapshot(Attacker).Players[Attacker].Hand.First().Id;
        Require(before > game.CreateSnapshot(Attacker).Players[Attacker].Hp &&
            Facts<CardActionAcceptedEvent>(game).Any(fact => fact.Action is { ActorSeat: Owner, Type: CardActionType.Use, EffectiveKind: CardKind.Slash }),
            "The actual active Wang Yi meets Niluan's HP relation and Slash-use requirement.");
        EndPlay(game);
        Reach(game, prompt => IsPrompt(prompt, Niluan, "activate", Attacker) || IsPrompt(prompt, Miji, "activate"));
        Require(IsPrompt(P(game)!, Niluan, "activate", Attacker),
            "At full health there is no natural Miji offer ahead of the actual Niluan Ending action.");
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        Activate(game);
        Reach(game, prompt => IsPrompt(prompt, Niluan, "select-owned-cards", Attacker));
        Answer(game, choice => Action(choice, "select-owned-cards") && choice.Cards.SequenceEqual([material]));
        if (P(game)?.Choices.Any(choice => Action(choice, "finish-owned-cards")) == true)
            Answer(game, choice => Action(choice, "finish-owned-cards"));
        Reach(game, prompt => IsPrompt(prompt, Zhenlie, "activate"));
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.SourceSeat == Attacker);
        Require(ending is { OwnerSeat: Owner, TurnNumber: var endingTurn } && endingTurn == turn &&
            use is { CardKind: CardKind.Slash, Action: { } action } &&
            action.PhysicalCards.Single() is { CardId: var paidCard, From: var paidFrom } &&
            paidCard == material && paidFrom == CardLocation.Hand(Attacker) &&
            game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single().Id == ending.Id &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(frame => frame.SkillId == Niluan && frame.WindowContext?.ParentFrameId == ending.Id),
            "Han Sui spends his own black entity to use the Slash while the original Ending frame is open.");
        game = Cold(game, content);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Zhenlie && prompt.Choices.Any(choice => Option(choice, "ending")));
        Require(View(game).Hp == before - 1 && Facts<PaidOwnTargetAppliedEvent>(game).Single().CardUseFrameId == use.Id,
            "The nested Zhenlie pays one HP and cancels the exact Niluan Slash.");
        Answer(game, choice => Option(choice, "ending"));
        Reach(game, prompt => IsPrompt(prompt, Miji, "activate"));
        Require(game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single().Id == ending.Id &&
            !Facts<LostHpDrawGiftFrozenEvent>(game).Any(),
            "The nested Slash creates an optional offer in the original open Ending before any draw.");
        game = Cold(game, content);
        Activate(game);
        Reach(game, prompt => IsPrompt(prompt, Miji, "finish-limited-owned-gift"));
        var benefit = Facts<EarnedActualEndingBenefitIssuedEvent>(game).Single().Benefit;
        var freeze = Facts<LostHpDrawGiftFrozenEvent>(game).Single();
        var earned = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Miji);
        Require(benefit.CardUseFrameId == use.Id && benefit.ActualTurnOwnerSeat == Owner && benefit.ActualTurnNumber == turn &&
            game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single().Id == ending.Id &&
            earned.WindowContext is { EarnedBenefit: var attached, ParentFrameId: var parent } && attached == benefit && parent == ending.Id &&
            freeze.ProgramFrameId == earned.Id && freeze.Source.BindingId == "earned-ending" &&
            freeze.ActualTurnOwnerSeat == Owner && freeze.ActualTurnNumber == turn &&
            freeze.MaximumGiftCount == 1 && freeze.ActualDrawCount == 1,
            "The already-open original Ending executes the earned Miji once after the nested Slash returns.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "finish-limited-owned-gift"));
        Reach(game, prompt => prompt is { PlayerSeat: Attacker, Kind: DecisionKind.PlayCard });
        Require(game.State.TurnNumber > turn &&
            Facts<EarnedActualEndingBenefitConsumedEvent>(game).Single() is { Id: var consumed, Applied: true } && consumed == benefit.Id &&
            Facts<LostHpOwnedGiftFinishedEvent>(game).Single() is { ProgramFrameId: var finished, PaidCount: 0 } && finished == earned.Id &&
            Facts<LostHpDrawGiftFrozenEvent>(game).Count() == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1,
            "The native Slash, earned Miji and original Ending finish once without leaving another earned occurrence.");
        _ = Cold(game, content);
    }

    private static bool IsPrompt(PendingDecision prompt, string skill, string action, int seat = Owner) =>
        prompt.PlayerSeat == seat && prompt.SkillPrompt?.SkillId == skill &&
        prompt.Choices.Any(choice => Action(choice, action));
    private static bool Action(PromptChoice choice, string action) =>
        choice.Parameters.GetValueOrDefault("program-action") == action;
    private static bool Option(PromptChoice choice, string option) =>
        choice.Parameters.GetValueOrDefault("option-id") == option;
    private static PlayerSnapshot View(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner];
    private static PendingDecision? P(GameEngine game) =>
        game.PendingDecision ?? Enumerable.Range(0, game.PlayerCount)
            .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(prompt => prompt is not null);
    private static void Reach(GameEngine game, Func<PendingDecision, bool> goal)
    {
        for (var step = 0; step < 100; step++)
        {
            if (P(game) is { } prompt && goal(prompt))
                return;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The real Wang Yi encounter did not reach the expected prompt.");
    }
    private static void Settle(GameEngine game) =>
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
    private static void EndPlay(GameEngine game) =>
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent =>
        game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var replay = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(replay.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(replay.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the exact shared skill prompt and all viewer state.");
        return replay;
    }

    private static (GameEngine Game, ContentRegistry Content) StartIdentity(bool endingSlash)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(group: true, endingSlash: endingSlash));
        var generals = endingSlash ? EndingGenerals : GroupGenerals;
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, ModeId = GroupMode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        for (var step = 0; step < 100; step++)
        {
            if (P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner })
                return (game, content);
            if (P(game) is { Kind: DecisionKind.SelectGeneral } choice)
                Accept(game, new SelectGeneralCommand(choice.PlayerSeat, generals[choice.PlayerSeat], game.Revision, choice.PromptId));
            else if (P(game) is { SkillPrompt.SkillId: "ol:xiaoxi" })
                Skip(game);
            else
                Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The four seats did not reach Wang Yi's first actual Play.");
    }

    private static (GameEngine Game, ContentRegistry Content) Start()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(316, 1, "wang-yi-shared-target", Hero, 3, 0, 0, 0, 0, [],
            [new(CardKind.Dodge, Suit.Heart, 7)], [new(CardKind.QinggangSword, Suit.Spade, 6)],
            [new(Rival, Hp: 4) { StartingHand = [new(CardKind.Slash, Suit.Club, 9), new(CardKind.Dodge, Suit.Spade, 8)] }],
            [], new string('e', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false, AiPolicyVersion = 2, MaxTurns = 5
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return (game, content);
    }

    private sealed class Fixture(bool group = false, bool endingSlash = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-wang-yi-shared-skills", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (endingSlash)
                CharacterFixtureContent.Register(builder, Hero, SharedHero, HanSui);
            else
                CharacterFixtureContent.Register(builder, Hero, SharedHero);
            builder.AddGeneral(new(Rival, "实际使用者", "supporter", "standard:none", "shu", 4));
            if (group)
            {
                foreach (var peer in GroupGenerals.Skip(2))
                    builder.AddGeneral(new(peer, "实际锦囊目标", "supporter", "standard:none", "wu", 4));
                var card = endingSlash ? new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7) :
                    new ContentDeckPhysicalCard("standard:arrow_barrage", Suit.Heart, 1);
                builder.AddDeck(new(Deck, "固定实体牌堆", 2, 0, [])
                {
                    PhysicalCards = Enumerable.Repeat(card, 16).ToArray()
                });
                builder.AddMode(new(GroupMode, "界王异实际目标回归", 4, 4,
                    new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                    Deck, GeneralCandidateCount: 4, GeneralPoolIds: endingSlash ? EndingGenerals : GroupGenerals));
            }
            else
            {
                builder.AddDeck(new(Deck, "真实闪牌堆", 0, 0, [])
                {
                    PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 12).ToArray()
                });
                builder.AddMode(new(ShanheBattleSetup.BattleModeId, "界王异共用技能回归", 2, 2,
                    new Dictionary<string, int>(), Deck, GeneralPoolIds: [Hero, Rival], ModeKind: ContentModeKind.Team,
                    TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
            }
        }
    }
}
