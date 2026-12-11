using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class LeMiHengSiruiBorrowedBoneChecks
{
    private const int WeiYan = 0, MiHeng = 1, Borrower = 2;
    private const string Gujing = "happy:gujing", Sirui = "le:sirui", Jianji = "ol:jianji";
    private const string BorrowedSwordCard = "classic:borrowed-sword";
    private const string Mode = "identity:classic-sirui-borrowed-bone", Deck = "fixture:sirui-borrowed-bone-deck";
    private static readonly string[] Generals = ["fixture:sirui-borrowed-gujing", "fixture:sirui-borrowed-owner",
        "fixture:sirui-borrower", "fixture:sirui-borrowed-peer"];

    internal static void KeepsOriginalMaskedBoneThroughBorrowedSlashCold()
    {
        var stock = Enumerable.Range(0, 32).Select(index =>
            new ContentDeckPhysicalCard(BorrowedSwordCard, Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var opening = probe.CreateSnapshot(WeiYan).Players[WeiYan].Hand;
        var bone = opening[0].Id;
        var dodge = opening[1].Id;
        var weapon = probe.CreateSnapshot(MiHeng).Players[MiHeng].Hand[0].Id;
        stock[bone - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[dodge - 1] = new("standard:dodge", Suit.Club, 3);
        stock[weapon - 1] = new("standard:crossbow", Suit.Spade, 1);
        var (game, content) = Start(stock);

        Accept(game, new UseProgramSkillCommand(WeiYan, Gujing, "bone-path", [], [MiHeng], game.Revision, Next(game).PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Require(Next(game) is { PlayerSeat: WeiYan, SkillPrompt.SkillId: Gujing }, "The actual Gujing source must choose its original bone and Armor slot.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        EndPlay(game, WeiYan);
        var play = Next(game);
        Require(play is { PlayerSeat: MiHeng, Kind: DecisionKind.PlayCard } &&
            Facts<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: MiHeng, Slot: EquipmentSlot.Armor } &&
            Facts<HappyWeiYanGujingAbolishedEvent>(game).Length == 0 &&
            game.CreateSnapshot(MiHeng).Players[MiHeng].Equipment is [{ Id: var represented, IsBone: true,
                Kind: CardSnapshot.UndisclosedKind, OccupiedEquipmentSlot: EquipmentSlot.Armor }] && represented == bone,
            "The actual Mi Heng Play starts with the original physical Dodge in its masked Armor slot.");
        var equip = game.GetLegalActions(MiHeng).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == weapon);
        Accept(game, new PlayCardCommand(MiHeng, weapon, equip.TargetSeats, game.Revision, play.PromptId));
        play = Next(game);
        var turn = game.State.TurnNumber;
        Require(play is { PlayerSeat: MiHeng, Kind: DecisionKind.PlayCard } &&
            game.CreateSnapshot(MiHeng).Players[MiHeng].Equipment.Any(card => card.Id == weapon && !card.IsBone && card.Kind == CardKind.Crossbow),
            "Mi Heng publicly equips a genuine Crossbow, independently of its masked Armor occupant.");
        var phases = Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Select(fact => fact.Phase).ToArray();
        Require(phases.Any(phase => phase is { Kind: ActualDiscardRecoveryPhaseKind.Play, ActualTurnOwnerSeat: MiHeng, ActorSeat: MiHeng } &&
                phase.TurnNumber == turn), $"Mi Heng must have an actual Play token for turn {turn}. Recorded phases [{string.Join<ActualDiscardRecoveryPhaseKey>(", ", phases)}].");
        var siruiActions = game.GetLegalActions(MiHeng).Where(action => action.CardId == bone || action.ConversionSource?.SkillId == Sirui).ToArray();
        Require(siruiActions.Any(action => action.CardId == bone && action.TargetSeats.SequenceEqual([WeiYan]) &&
                action.Kind == LegalActionKind.Slash && action.ConversionSource?.SkillId == Sirui),
            $"Mi Heng must be able to use bone {bone} as a regular Sirui Slash. Observed [{string.Join(", ", siruiActions.Select(action =>
                $"{action.Kind}/{action.CardId}/{action.ConversionSource?.BindingId}/[{string.Join(",", action.TargetSeats)}]"))}].");

        Accept(game, new UseProgramSkillCommand(MiHeng, Jianji, "draw-and-offer-exact-card", [], [Borrower], game.Revision, play.PromptId));
        var offer = Next(game);
        var borrowedCard = game.CardMovements.Single(move => move.Reason.Value == "program.jianji.draw");
        Require(offer is { PlayerSeat: Borrower, SkillPrompt.SkillId: Jianji } &&
            borrowedCard.CardKind == CardKind.BorrowedSword && borrowedCard.To == CardLocation.Hand(Borrower),
            "Jianji offers the foreign actor its exact newly drawn physical Borrowed Sword.");
        Answer(game, choice => choice.Cards.SequenceEqual([borrowedCard.CardId]) && choice.Targets.SequenceEqual([MiHeng, WeiYan]));
        var forced = Next(game);
        while (forced.Kind == DecisionKind.Nullification)
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
            forced = Next(game);
        }
        var borrowedUse = game.ResolutionStack.OfType<CardUseFrame>().SingleOrDefault(frame => frame.CardKind == CardKind.BorrowedSword);
        Require(borrowedUse is { SourceSeat: Borrower } &&
            forced is { PlayerSeat: MiHeng, Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.BorrowedSword } &&
            forced.SourceSeat == Borrower && forced.TargetSeat == WeiYan &&
            game.State is { CurrentSeat: MiHeng, Phase: TurnPhase.Play } && game.State.TurnNumber == turn,
            $"The foreign actor's nested Borrowed Sword must request Mi Heng's Slash during his Play. " +
            $"Found {forced.Kind} for seat {forced.PlayerSeat}, skill {forced.SkillPrompt?.SkillId}, incoming {forced.IncomingCard}, " +
            $"source {forced.SourceSeat}, target {forced.TargetSeat}, native frames [{string.Join(", ", game.ResolutionStack.Select(frame => $"{frame.Kind}/{frame.Step}"))}], " +
            $"Jianji use [{string.Join(", ", Facts<JianjiUseIssuedEvent>(game).Select(fact => $"{fact.Receipt.Action.Kind}/{fact.Receipt.UseId}"))}], " +
            $"Borrowed Sword outcomes [{string.Join<BorrowedSwordResolvedEvent>(", ", Facts<BorrowedSwordResolvedEvent>(game))}].");
        var slash = forced.Choices.Single(option => option.Cards.SequenceEqual([bone]) && option.Targets.SequenceEqual([WeiYan]) &&
            option.Parameters.GetValueOrDefault("response-card-kind") == nameof(CardKind.Slash) &&
            option.Parameters.GetValueOrDefault("conversion-skill-id") == Sirui);
        Require(slash.Description.Contains("【骨】", StringComparison.Ordinal) && !slash.Description.Contains("【闪】", StringComparison.Ordinal),
            "The exact live Sirui response labels the original Armor entity as a bone and keeps its printed Dodge concealed.");

        game = Cold(game, content);
        Require(Next(game).PromptId == forced.PromptId, "Cold replay retains the borrowed response on its original exact prompt.");
        Answer(game, choice => choice.Id == slash.Id);
        var response = Next(game);
        var nested = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Sirui is not null);
        var issued = Facts<SiruiPhaseUseIssuedEvent>(game).Single();
        var paid = Facts<SiruiMaterialPaidEvent>(game).Single();
        Require(response is { PlayerSeat: WeiYan, Kind: DecisionKind.RespondDodge } &&
            nested is { SourceSeat: MiHeng, CardKind: CardKind.Slash, Action.Type: CardActionType.Use } &&
            nested.TargetSeats.SequenceEqual([WeiYan]) && nested.Action!.PhysicalCards is [{ CardId: var paymentId, CardKind: CardKind.Dodge }] &&
            paymentId == bone && issued.OwnerFrameId == nested.Id && issued.Source.SkillId == Sirui && issued.CardId == bone &&
            issued.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Play, ActualTurnOwnerSeat: MiHeng, ActorSeat: MiHeng } &&
            issued.Phase.TurnNumber == turn && paid.OwnerFrameId == nested.Id && paid.CardId == bone &&
            paid.From == CardLocation.Equipment(MiHeng) && paid.To == CardLocation.Processing && paid.Reason == CardMoveReasons.Use,
            "The original physical Dodge bone is paid once as a native borrowed Slash on the same actual Play token.");
        game = Cold(game, content);
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
        Require(Next(game) is { PlayerSeat: MiHeng, Kind: DecisionKind.PlayCard } &&
            Facts<BorrowedSwordResolvedEvent>(game).Count(fact => fact.ResolutionId == borrowedUse!.Id && fact.UsedSlash && fact.SlashCardId == bone) == 1 &&
            Facts<SiruiMaterialPaidEvent>(game).SequenceEqual([paid]) &&
            game.CardMovements.Count(move => move.CardId == bone && move.From == CardLocation.Equipment(MiHeng)) == 1 &&
            game.CreateCardZoneDiagnostics().Single(card => card.CardId == bone).Location == CardLocation.DiscardPile &&
            game.CreateSnapshot(MiHeng).Players[MiHeng].Equipment.Single().Id == weapon,
            "The genuine Dodge completes both native uses once, the taken bone goes to Discard, and the Crossbow stays equipped.");
    }

    private static (GameEngine Game, ContentRegistry Content) Start(ContentDeckPhysicalCard[] stock)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = WeiYan,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        }
        return (game, content);
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>().ToArray();

    private static void EndPlay(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat, "The original turn owner must be in Play.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, prompt.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves all four seat views and the actual Borrowed Sword and Sirui materials.");
        return restored;
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-sirui-borrowed-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", "le:mi-heng", "ol:huang-quan");
            builder.AddGeneral(new(Generals[WeiYan], "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Generals[MiHeng], "思锐谏计角色", "supporter", "le:jigu", "qun", 4, [Sirui, Jianji]));
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 4));
            var borrowed = CardCatalog.Get(CardKind.BorrowedSword);
            builder.AddCard(new(BorrowedSwordCard, borrowed.DisplayName, borrowed.CategoryName, borrowed.Description, CardKind.BorrowedSword));
            builder.AddDeck(new(Deck, "借刀与骨", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "思锐借刀", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
