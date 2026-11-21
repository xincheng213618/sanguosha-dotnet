using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlXuanGongZhuZhuijiDiscardEligibilityChecks
{
    private const string Zhuiji = "ol:zhuiji-tj", Jilei = "ol:jilei", Qimei = "ol:qimei", Gaoling = "ol:gaoling";
    private const string Mode = "identity:classic-zhuiji-discard", Deck = "fixture:zhuiji-discard-deck";
    private const int YangXiu = 0, Owner = 1;
    private const string PaymentReason = "program.zhuiji.ending-discard";
    private static readonly string[] Generals = ["ol:yang-xiu", "ol:xuan-gong-zhu", "fixture:zhuiji-discard-peer-2", "fixture:zhuiji-discard-peer-3"];

    internal static void PaidPlayEndingDiscardsOnlyLegalEquipmentUnderJileiCold()
    {
        var stock = Enumerable.Range(0, 28).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var yangHand = Hand(probe, YangXiu);
        var (firstSlash, duel) = (yangHand[0].Id, yangHand[1].Id);
        var opening = Hand(probe, Owner).Select(card => card.Id).ToArray();
        var (secondSlash, armor) = (opening[0], opening[1]);
        var protectedIds = opening.Skip(2).Order().ToArray();
        stock[firstSlash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[secondSlash - 1] = new("standard:slash", Suit.Club, 8);
        stock[armor - 1] = new("standard:bagua", Suit.Spade, 2);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);

        Play(game, YangXiu, firstSlash, LegalActionKind.Slash, [Owner]);
        PassResponseIfOffered(game, Owner, DecisionKind.RespondDodge);
        if (Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Gaoling })
            Skip(game);
        Require(Next(game) is { PlayerSeat: YangXiu, Kind: DecisionKind.PlayCard } &&
            Facts<CardUseDeclaredEvent>(game).Where(fact => fact.CardId == firstSlash).ToArray() is [var openingSlash] &&
            Facts<IdentityGeneralAppearedEvent>(game) is [var appearance] &&
            appearance.Receipt is { OwnerSeat: Owner, Entry: IdentityAppearanceEntry.DamageDeduction, RequestedDeduction: 1 } &&
            appearance.Receipt.ParentFrameId == openingSlash.ResolutionId &&
            Facts<IdentityHpDeductionPreventedEvent>(game) is [{ OwnerSeat: Owner, RequestedDeduction: 1 }] &&
            Facts<DamageAppliedEvent>(game).Length == 0 &&
            game.CreateSnapshot(Owner).Players[Owner] is { Hp: 3, MaxHp: 3, IdentityConcealed: false },
            "The first Slash completes the real concealed princess's appearance and prevents its original damage. " + OpeningDiagnostic(game));

        Play(game, YangXiu, duel, LegalActionKind.Duel, [Owner]);
        PassResponseIfOffered(game, Owner, DecisionKind.RespondSlash);
        Require(Next(game) is { PlayerSeat: YangXiu, Kind: DecisionKind.PlayCard } &&
            Facts<CardUseDeclaredEvent>(game).Where(fact => fact.CardId == duel).ToArray() is [var duelUse] &&
            Facts<DamageAppliedEvent>(game) is [{ SourceSeat: YangXiu, TargetSeat: Owner, Amount: 1, SourceLess: false } wound] &&
            wound.SourceCardUseResolutionId == duelUse.ResolutionId &&
            game.CreateSnapshot(Owner).Players[Owner] is { Hp: 2, MaxHp: 3 },
            "Yang Xiu's second physical use wounds the visible princess before her first Play. " + OpeningDiagnostic(game));
        EndPlay(game, YangXiu);
        if (Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Qimei })
            Skip(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhuiji }, "The wounded princess receives her first actual Play-start Zhuiji.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhuiji }, "The princess chooses the recovery branch of the original Zhuiji.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "recover");
        var grant = Facts<ZhuijiPlayGrantIssuedEvent>(game).Single().Grant;
        Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } &&
            grant is { Source.OwnerSeat: Owner, Source.SkillId: Zhuiji, RecoverThenDiscard: true } && grant.ActualTurnNumber == game.State.TurnNumber &&
            Facts<RecoveryAppliedEvent>(game).Single() is { SourceSeat: Owner, TargetSeat: Owner, Amount: 1 } &&
            game.CreateSnapshot(Owner).Players[Owner].Hp == 3,
            "The original Play grants its ending debt and actually heals the princess by one.");

        Play(game, Owner, armor, LegalActionKind.Equip, []);
        Play(game, Owner, secondSlash, LegalActionKind.Slash, [YangXiu]);
        PassResponseIfOffered(game, YangXiu, DecisionKind.RespondDodge);
        Require(Next(game) is { PlayerSeat: YangXiu, SkillPrompt.SkillId: Jilei } &&
            Facts<DamageAppliedEvent>(game).Last() is { SourceSeat: Owner, TargetSeat: YangXiu, Amount: 1, SourceLess: false },
            "The princess's original physical Slash wounds Yang Xiu and opens his lawful Jilei choice.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: YangXiu, SkillPrompt.SkillId: Jilei }, "Yang Xiu chooses the restriction on the actual damage source.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "basic");
        Require(Facts<HandCategoryRestrictionGrantedEvent>(game).Single().Restriction is
            { Category: SkillProgramCardCategory.Basic, AffectedSeat: Owner, TurnSeat: Owner, Source.SkillId: Jilei } &&
            Hand(game, Owner).Select(card => card.Id).Order().SequenceEqual(protectedIds) &&
            game.CardMovements.Count(move => move.CardId == armor && move.From == CardLocation.Processing && move.To == CardLocation.Equipment(Owner)) == 1,
            "The real Jilei protects the remaining Basic hand cards and the only eligible entity is the princess's equipped Bagua.");

        EndPlay(game, Owner);
        var ending = Next(game);
        var debt = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.ZhuijiDebt is not null);
        Require(ending is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhuiji, IsPrivate: true } &&
            debt.ZhuijiDebt is { Stage: ZhuijiDebtStage.ChoosingDiscard } receipt && receipt.Grant == grant &&
            debt.WindowContext is { Window: SkillProgramTriggerWindow.PlayEnding, ZhuijiGrant: { } issued } && issued == grant &&
            game.State.TurnNumber == grant.ActualTurnNumber,
            "The same actual Play reaches its original private Zhuiji discard debt while Jilei is still active.");
        game = Cold(game, content);
        var restored = P(game)!;
        Require(restored.PromptId == ending.PromptId && restored.Choices.Select(choice => choice.Id).SequenceEqual(ending.Choices.Select(choice => choice.Id)),
            "Cold retains the original published decision and its accepted Play debt.");
        var offeredProtected = restored.Choices.Any(choice => choice.Cards.Any(protectedIds.Contains));
        var published = restored.Choices.FirstOrDefault(choice => choice.Cards.Contains(armor) && choice.Cards.Any(protectedIds.Contains)) ??
            restored.Choices.Single(choice => choice.Cards.SequenceEqual([armor]));
        Answer(game, choice => choice.Id == published.Id);
        Reach(game, prompt => prompt.PlayerSeat == 2 && prompt.Kind == DecisionKind.PlayCard);

        var paid = Facts<ZhuijiDiscardPaidEvent>(game).Single(fact => fact.ProgramFrameId == debt.Id);
        var moves = game.CardMovements.Where(move => move.Reason.Value == PaymentReason && move.Sequence > paid.Before && move.Sequence <= paid.After).ToArray();
        Require(!offeredProtected && restored.ValidCardIds.SequenceEqual([armor]) && paid.Grant == grant && paid.ActualCount == 1 &&
            moves is [var discarded] && discarded.CardId == armor && discarded.From == CardLocation.Equipment(Owner) && discarded.To == CardLocation.DiscardPile &&
            protectedIds.All(id => game.CreateCardZoneDiagnostics().Single(card => card.CardId == id).Location == CardLocation.Hand(Owner)) &&
            Facts<ZhuijiPlayDebtConsumedEvent>(game).Count(fact => fact.Grant == grant && fact.ProgramFrameId == debt.Id && fact.Paid) == 1,
            $"The original Zhuiji debt should discard only the one legal equipped card. Offered a protected Basic: {offeredProtected}. Recorded {paid.ActualCount}, moved [{string.Join(',', moves.Select(move => move.CardId))}].");
    }

    private static void Play(GameEngine game, int seat, int card, LegalActionKind kind, int[] targets)
    {
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat, "The expected actual Play prompt owns this physical use.");
        var action = game.GetLegalActions(seat).Single(choice => choice.Kind == kind && choice.CardId == card && choice.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void PassResponseIfOffered(GameEngine game, int seat, DecisionKind kind)
    {
        var response = Next(game);
        if (response.Kind == kind && response.PlayerSeat == seat)
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
    }

    private static string OpeningDiagnostic(GameEngine game)
    {
        var owner = game.CreateSnapshot(Owner).Players[Owner];
        var prompt = P(game);
        var uses = string.Join(',', Facts<CardUseDeclaredEvent>(game).Select(fact => $"{fact.CardKind}/{fact.CardId}/{fact.ResolutionId}"));
        var appearances = string.Join(',', Facts<IdentityGeneralAppearedEvent>(game).Select(fact => $"{fact.Receipt.OwnerSeat}/{fact.Receipt.Entry}/{fact.Receipt.ParentFrameId}"));
        var damage = string.Join(',', Facts<DamageAppliedEvent>(game).Select(fact => $"{fact.SourceSeat}>{fact.TargetSeat}/{fact.Amount}/{fact.SourceCardUseResolutionId}"));
        var stack = string.Join(',', game.ResolutionStack.Select(frame => $"{frame.Kind}/{frame.Id}"));
        return $"Turn {game.State.TurnNumber}, {game.State.Phase}, prompt {prompt?.Kind}/{prompt?.PlayerSeat}/{prompt?.SkillPrompt?.SkillId}, HP {owner.Hp}/{owner.MaxHp}, concealed {owner.IdentityConcealed}, uses [{uses}], appearances [{appearances}], damage [{damage}], stack [{stack}].";
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        var play = Next(game);
        Require(play.Kind == DecisionKind.PlayCard && play.PlayerSeat == seat, "The original physical action has returned to the proper actual Play.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = YangXiu, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return game;
    }

    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand;
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static GameEngine Cold(GameEngine game, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-xuan-gong-zhu-zhuiji-discard", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[YangXiu], Generals[Owner]);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "固定同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "追姬的真实弃牌", InitialHandSize: 4, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "追姬与鸡肋的实际出牌阶段", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
