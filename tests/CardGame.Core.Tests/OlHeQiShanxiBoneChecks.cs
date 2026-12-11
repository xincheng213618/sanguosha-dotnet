using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlHeQiShanxiBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing", HeQi = "ol:he-qi";
    private const string Shanxi = "ol:shanxi", Activation = "joint-reveal-dodges";
    private const string Peer = "fixture:shanxi-bone-peer", Target = "fixture:shanxi-bone-target";
    private const string GainWatch = "fixture:shanxi-redirected-gain", ObtainReason = "skill-program.he-qi.ObtainChildren";
    private const string Mode = "identity:classic-shanxi-bone", Deck = "fixture:shanxi-bone-deck";
    private const int SourceSeat = 0, ActorSeat = 1, TargetSeat = 3;
    private static readonly string[] Generals = [WeiYan, HeQi, Peer, Target];

    public static void ShanxiCountsTheActualOccupiedArmorBoneCold()
    {
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        PlaceGujingBone(game, ActorSeat, bone);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: ActorSeat, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(SourceSeat).Players[ActorSeat].Equipment is [{ Id: var physical, Kind: CardKind.Dodge, IsBone: true }] && physical == bone,
            "Stock Gujing puts the original non-equipment Dodge in He Qi's occupied Armor slot.");
        AssertBoneView(game, bone);
        Accept(game, new EndPlayPhaseCommand(SourceSeat, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        Require(game.GetCombatDistance(TargetSeat, ActorSeat) == 2 && game.GetAttackRange(TargetSeat) == 1,
            "The opposite living player is outside reverse range without a weapon or distance effect.");
        var action = game.GetLegalActions(ActorSeat).Single(item => item.ProgramSkillId == Shanxi && item.ProgramActivationId == Activation);
        Require(action.SelectableTargetSeats.SequenceEqual([TargetSeat]), "The native Shanxi action offers only that opposite participant.");
        var ownHand = game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Select(card => card.Id).ToArray();
        var targetHand = game.CreateSnapshot(TargetSeat).Players[TargetSeat].Hand.Select(card => card.Id).ToArray();
        Require(ownHand.Length == 3 && targetHand.Length == 3, "The original two hands have six real eligible physical cards.");
        var turn = game.State.TurnNumber;
        Accept(game, new UseProgramSkillCommand(ActorSeat, Shanxi, Activation, [], [TargetSeat], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Shanxi } && prompt.Choices.Any(choice => Branch(choice) == "confirm"));
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Shanxi);
        var issued = Events<HeQiStartedEvent>(game).Single();
        Require(issued.FrameId == frame.Id && issued.TargetSeat == TargetSeat && issued.TurnNumber == turn && issued.Maximum == 4 &&
            frame.HeQi is { Stage: HeQiStage.SelectingReveal, Maximum: 4, Candidates.Count: 6 },
            "The Armor bone counts as one occupied slot, freezing Shanxi's original limit at four.");

        Answer(game, choice => choice.Cards.SequenceEqual([ownHand[0]]));
        Answer(game, choice => choice.Cards.SequenceEqual([ownHand[1]]));
        Answer(game, choice => Branch(choice) == $"reveal-{TargetSeat}-0" && choice.Cards.Count == 0);
        game = Cold(game, registry);
        Require(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.Id == frame.Id).HeQi is
                { Stage: HeQiStage.SelectingReveal, Maximum: 4, Revealed.Count: 3 } &&
            P(game)!.Choices.Any(choice => Branch(choice) == $"reveal-{TargetSeat}-1" && choice.Cards.Count == 0),
            "Cold replay retains the same four-card limit, three selected entities and opaque fourth target slot.");
        Answer(game, choice => Branch(choice) == $"reveal-{TargetSeat}-1" && choice.Cards.Count == 0);
        var atLimit = P(game)!;
        Require(atLimit.Choices is [var confirm] && Branch(confirm) == "confirm", "After four choices no fifth reveal is offered.");
        var before = SnapshotJson.Serialize(game.CreateSnapshot(ActorSeat));
        var commands = game.AcceptedCommands.Count;
        var moves = game.CardMovements.Count;
        var rejected = game.Submit(new AnswerPromptCommand(ActorSeat, atLimit.PromptId,
            new ChoiceId($"he-qi.{frame.Id}.reveal-{TargetSeat}-2"), game.Revision));
        Require(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice && game.AcceptedCommands.Count == commands &&
            game.CardMovements.Count == moves && SnapshotJson.Serialize(game.CreateSnapshot(ActorSeat)) == before,
            "The forged fifth reveal rejects atomically at the original cap.");

        Answer(game, choice => Branch(choice) == "confirm");
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Shanxi } &&
            prompt.Choices.Any(choice => Branch(choice) == "obtain-Hand-0"));
        int[] shown = [ownHand[0], ownHand[1], targetHand[0], targetHand[1]];
        var reveal = Events<CardsRevealedEvent>(game).Single(fact => fact.ResolutionId == frame.Id);
        var discards = game.CardMovements.Where(move => move.Reason.Value == "skill-program.he-qi.DiscardChildren").ToArray();
        Require(reveal.Cards.Select(card => card.Id).ToHashSet().SetEquals(shown) && discards.Length == 4 &&
            discards.Select(move => move.CardId).ToHashSet().SetEquals(shown) && discards.All(move => move.CardKind == CardKind.Dodge &&
                move.To == CardLocation.DiscardPile && (ownHand.Contains(move.CardId) ? move.From == CardLocation.Hand(ActorSeat) : move.From == CardLocation.Hand(TargetSeat))) &&
            P(game)!.Choices is [var obtain] && Branch(obtain) == "obtain-Hand-0" && obtain.Cards.Count == 0,
            "The four selected physical Dodges are revealed and discarded, leaving only the target's real opaque unshown hand card.");
        game = Cold(game, registry);
        Answer(game, choice => Branch(choice) == "obtain-Hand-0");
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        var obtained = game.CardMovements.Single(move => move.Reason.Value == "skill-program.he-qi.ObtainChildren");
        Require(obtained.CardId == targetHand[2] && obtained.From == CardLocation.Hand(TargetSeat) && obtained.To == CardLocation.Hand(ActorSeat) &&
            game.State.TurnNumber == turn && Events<HeQiSegmentPaidEvent>(game).Count(fact => fact.FrameId == frame.Id) == 2 &&
            Events<ProgramSkillResolvedEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.SkillId == Shanxi && fact.Completed) == 1,
            "The original Shanxi obtains only the unshown entity and finishes once back in the same actual Play.");
        AssertBoneView(Cold(game, registry), bone);
    }

    public static void ShanxiObtainsConcealedPeachBoneCold()
    {
        var stock = DodgeStock();
        var opening = Start(stock).Game;
        var bone = opening.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        stock[bone - 1] = new("standard:peach", Suit.Heart, 7);
        var (game, registry) = Start(stock);
        PlaceGujingBone(game, TargetSeat, bone);
        Require(game.CreateSnapshot(SourceSeat).Players[TargetSeat].Equipment is
                [{ Id: var placed, Kind: CardKind.Peach, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }] && placed == bone &&
            game.CreateSnapshot(ActorSeat).Players[TargetSeat].Equipment is
                [{ Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }],
            "Stock Gujing puts the genuine Peach face down as the opposite player's Armor bone.");
        EndPlay(game, SourceSeat);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        var turn = game.State.TurnNumber;
        var frame = BeginObtain(game, TargetSeat, CardZoneKind.Equipment);
        var selected = AssertMaskedObtain(game);
        game = Cold(game, registry);
        Require(AssertMaskedObtain(game) == selected, "Cold replay retains the same private choice for the original hidden bone.");
        Answer(game, choice => choice.Id == selected);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });

        var gain = game.CardMovements.Single(move => move.Reason.Value == ObtainReason);
        Require(gain.CardId == bone && gain.From == CardLocation.Equipment(TargetSeat) && gain.To == CardLocation.Hand(ActorSeat) &&
            Events<HeQiSegmentPaidEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.Stage == HeQiStage.ObtainChildren && fact.Count == 1) == 1 &&
            Events<ProgramSkillResolvedEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.SkillId == Shanxi && fact.Completed) == 1 &&
            game.State.TurnNumber == turn,
            "The same actual bone moves once from the target's Armor into He Qi's hand and the original skill returns to Play.");
        game = Cold(game, registry);
        Require(game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Any(card => card.Id == bone && card.Kind == CardKind.Peach && !card.IsBone) &&
            Enumerable.Range(0, game.PlayerCount).Where(seat => seat != ActorSeat).All(seat =>
                game.CreateSnapshot(seat).Players[ActorSeat].Hand.All(card => card.Id != bone)),
            "After the ordinary cold hand delivery only the recipient sees the Peach face in hand.");

        ChoiceId AssertMaskedObtain(GameEngine state)
        {
            var prompt = state.CreateSnapshot(ActorSeat).PendingDecision!;
            var choice = prompt.Choices.Single(item => Branch(item) == "obtain-Equipment-0");
            Require(prompt is { PlayerSeat: ActorSeat, IsPrivate: true, SkillPrompt.SkillId: Shanxi } && choice.Cards.SequenceEqual([bone]) &&
                choice.Label.Contains("骨", StringComparison.Ordinal) && !choice.Label.Contains("桃", StringComparison.Ordinal) &&
                Enumerable.Range(0, state.PlayerCount).Where(seat => seat != ActorSeat).All(seat => state.CreateSnapshot(seat).PendingDecision is null),
                "The private obtain list projects the original bone and never exposes its printed Peach name.");
            return choice.Id;
        }
    }

    public static void ShanxiResumesActualGujingRedirectedGainCold()
    {
        var stock = DodgeStock();
        var opening = Start(stock).Game;
        var bagua = opening.CreateSnapshot(TargetSeat).Players[TargetSeat].Hand[0].Id;
        stock[bagua - 1] = new("standard:bagua", Suit.Club, 2);
        var (game, registry) = Start(stock, watchGain: true);
        var issue = AbolishHeQiArmorAndReachPlay(game);
        EndPlay(game, ActorSeat);
        ReachPlay(game, 2);
        EndPlay(game, 2);
        ReachPlay(game, TargetSeat);
        var equip = game.GetLegalActions(TargetSeat).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == bagua);
        Accept(game, new PlayCardCommand(TargetSeat, bagua, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        ReachPlay(game, TargetSeat);
        Require(game.CreateSnapshot(TargetSeat).Players[TargetSeat].Equipment is [{ Id: var installed, Kind: CardKind.BaguaFormation, IsBone: false }] && installed == bagua,
            "The opposite player natively installs the actual Bagua without changing their reverse attack range.");
        EndPlay(game, TargetSeat);
        ReachPlay(game, SourceSeat);
        EndPlay(game, SourceSeat);
        ReachPlay(game, ActorSeat);

        var frame = BeginObtain(game, TargetSeat, CardZoneKind.Equipment);
        var selected = P(game)!.Choices.Single(choice => Branch(choice) == "obtain-Equipment-0" && choice.Cards.SequenceEqual([bagua])).Id;
        game = Cold(game, registry);
        Answer(game, choice => choice.Id == selected);
        Reach(game, prompt => prompt is { PlayerSeat: SourceSeat, SkillPrompt.SkillId: GainWatch });
        var gain = game.CardMovements.Single(move => move.Reason.Value == ObtainReason);
        Require(gain.CardId == bagua && gain.From == CardLocation.Equipment(TargetSeat) && gain.To == CardLocation.Hand(SourceSeat) &&
            gain.HappyWeiYanGainDestination is { } redirect && redirect.RequestedTo == CardLocation.Hand(ActorSeat) &&
            redirect.ActualTo == gain.To && redirect.IssueFrameId == issue.FrameId,
            "The exact Shanxi obtain is redirected by the issued Gujing payment from its requested hand to God Wei Yan's hand.");
        game = Cold(game, registry);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(item => item.Batch.Id == gain.BatchId);
        Require(child.Batch.ParentFrameId == frame.Id && child.Batch.AwaitingProgramFrameId == frame.Id && child.Batch.Movements.SequenceEqual([gain]) &&
            !Events<ProgramSkillResolvedEvent>(game).Any(fact => fact.FrameId == frame.Id),
            "The redirected cold gain observer still belongs to the original paid Shanxi frame.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        ReachPlay(game, ActorSeat);
        Require(game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand.Any(card => card.Id == bagua && card.Kind == CardKind.BaguaFormation) &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.All(card => card.Id != bagua) &&
            game.CardMovements.Count(move => move.Reason.Value == ObtainReason) == 1 &&
            Events<ProgramSkillResolvedEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.SkillId == Shanxi && fact.Completed) == 1,
            "The original Shanxi returns once after the true recipient's observer while no Bagua enters He Qi's hand.");
        _ = Cold(game, registry);
    }

    public static void ShanxiRetainsGujingSourceHandEquipmentCold()
    {
        var stock = DodgeStock();
        var opening = Start(stock).Game;
        var bagua = opening.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[1].Id;
        var horse = opening.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand[0].Id;
        stock[bagua - 1] = new("standard:bagua", Suit.Club, 2);
        stock[horse - 1] = new("standard:defensive_horse", Suit.Club, 5);
        var (game, registry) = Start(stock, watchGain: true);
        AbolishHeQiArmorAndReachPlay(game);
        var equip = game.GetLegalActions(ActorSeat).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == horse);
        Accept(game, new PlayCardCommand(ActorSeat, horse, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        ReachPlay(game, ActorSeat);
        Require(game.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment is [{ Id: var mount, Kind: CardKind.DefensiveHorse }] && mount == horse &&
            game.GetCombatDistance(SourceSeat, ActorSeat) == 2 && game.GetAttackRange(SourceSeat) == 1,
            "He Qi's true defensive mount makes the original Gujing source a legal reverse-range target.");

        var frame = BeginObtain(game, SourceSeat, CardZoneKind.Hand);
        var sourceHand = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand;
        var slot = sourceHand.ToList().FindIndex(card => card.Id == bagua && card.Kind == CardKind.BaguaFormation);
        Require(slot >= 0, "The exact printed Bagua still sits in God Wei Yan's unrevealed original hand.");
        var selection = P(game)!.Choices.Single(choice => Branch(choice) == $"obtain-Hand-{slot}");
        Require(P(game)!.IsPrivate && selection.Cards.Count == 0 && !selection.Label.Contains("八卦", StringComparison.Ordinal),
            "Selecting the source's Bagua uses its real opaque hand slot without exposing the face.");
        game = Cold(game, registry);
        var sourceBefore = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand.Select(card => card.Id).ToArray();
        var actorBefore = game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Select(card => card.Id).ToArray();
        var movesBefore = game.CardMovements.ToArray();
        var turn = game.State.TurnNumber;
        Answer(game, choice => choice.Id == selection.Id);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard } or
            { PlayerSeat: SourceSeat, SkillPrompt.SkillId: GainWatch });
        Require(P(game) is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard } && game.State.TurnNumber == turn &&
            game.CardMovements.SequenceEqual(movesBefore) &&
            game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand.Select(card => card.Id).SequenceEqual(sourceBefore) &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Select(card => card.Id).SequenceEqual(actorBefore) &&
            !Events<ProgramBindingStartedEvent>(game).Any(fact => fact.SkillId == GainWatch) &&
            Events<ProgramSkillResolvedEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.SkillId == Shanxi && fact.Completed) == 1,
            "Gujing retains its original Bagua in the same hand without a movement or gain window, and Shanxi returns once.");
        _ = Cold(game, registry);
    }

    private static HappyWeiYanGujingIssuedEvent AbolishHeQiArmorAndReachPlay(GameEngine game)
    {
        var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        PlaceGujingBone(game, ActorSeat, bone, abolish: true);
        var issue = Events<HappyWeiYanGujingIssuedEvent>(game).Single();
        Require(Events<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: ActorSeat, Slot: EquipmentSlot.Armor } abolition &&
            abolition.FrameId == issue.FrameId && game.CreateSnapshot(ActorSeat).Players[ActorSeat].EquipmentSlotCapacities?[EquipmentSlot.Armor] == 0,
            "Actual Gujing spends its original bone, abolishes He Qi's Armor, and freezes the source's redirect.");
        EndPlay(game, SourceSeat);
        Reach(game, prompt => prompt is { PlayerSeat: SourceSeat, SkillPrompt.SkillId: "happy:ezhi" } or
            { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        if (P(game)?.SkillPrompt?.SkillId == "happy:ezhi")
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        ReachPlay(game, ActorSeat);
        return issue;
    }

    private static ProgramSkillFrame BeginObtain(GameEngine game, int target, CardZoneKind zone)
    {
        var dodge = game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.First(card => card.Kind == CardKind.Dodge).Id;
        var action = game.GetLegalActions(ActorSeat).Single(item => item.ProgramSkillId == Shanxi && item.ProgramActivationId == Activation);
        Require(action.SelectableTargetSeats.Contains(target), "The chosen target qualifies for the actual Shanxi activation.");
        Accept(game, new UseProgramSkillCommand(ActorSeat, Shanxi, Activation, [], [target], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Shanxi } && prompt.Choices.Any(choice => Branch(choice) == "confirm"));
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Shanxi);
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
        Answer(game, choice => Branch(choice) == "confirm");
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Shanxi } &&
            prompt.Choices.Any(choice => Branch(choice)?.StartsWith($"obtain-{zone}-", StringComparison.Ordinal) == true));
        var discard = game.CardMovements.Single(move => move.Reason.Value == "skill-program.he-qi.DiscardChildren");
        Require(discard.CardId == dodge && discard.From == CardLocation.Hand(ActorSeat) && discard.To == CardLocation.DiscardPile &&
            Events<CardsRevealedEvent>(game).Single(fact => fact.ResolutionId == frame.Id).Cards.Select(card => card.Id).SequenceEqual([dodge]),
            "An actual own-hand Dodge is publicly revealed and discarded before the original obtain choice.");
        return frame;
    }

    private static void PlaceGujingBone(GameEngine game, int seat, int bone, bool abolish = false)
    {
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [seat], game.Revision, P(game)!.PromptId));
        string[] choices = abolish ? [$"card:{bone}", "slot:Armor", $"abolish:{bone}", "finish"] : [$"card:{bone}", "slot:Armor", "finish"];
        foreach (var option in choices)
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
    }

    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReachPlay(GameEngine game, int seat) => Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void AssertBoneView(GameEngine game, int bone) => Require(game.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment is
            [{ Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }] && id == bone,
        "The stock Shanxi owner sees the same entity occupying Armor without seeing the Gujing source's printed Dodge.");

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static ContentDeckPhysicalCard[] DodgeStock() => Enumerable.Range(0, 32)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[]? stock = null, bool watchGain = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock ?? DodgeStock(), watchGain));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = SourceSeat,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool watchGain) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shanxi-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (watchGain)
            {
                var catalog = SkillProgramCatalog.Load($$"""
                    {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{GainWatch}}","revision":1,"triggers":[
                      {"id":"redirected-obtain","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementReasons":["{{ObtainReason}}"],
                       "movementOccurrence":"perBatch","optional":false,"isSkillInvocation":false,
                       "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                    """, $$"""
                    {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{GainWatch}}":{
                     "name":"闪袭取得","description":"等待实际收牌人完成获得。","optionLabels":{"continue":"继续"} } } }
                    """);
                builder.AddSkill(new(GainWatch, "闪袭取得", "等待实际收牌人完成获得。")
                    { Program = catalog.Programs[GainWatch], ProgramPresentation = catalog.Presentations[GainWatch] });
            }
            CharacterFixtureContent.Register(watchGain ? new GainWatchBuilder(builder) : builder,
                WeiYan, HeQi, "ol:ding-feng", "boundary:zhou-yu", "boundary:gan-ning", "ol:wu-yan");
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Target, "闪袭目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "闪袭骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "闪袭骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class GainWatchBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == WeiYan
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], GainWatch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
