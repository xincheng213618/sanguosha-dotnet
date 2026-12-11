using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class ShuziBoneChecks
{
    private const string Gujing = "happy:gujing", Shuzi = "ol:shuzi", HanFu = "ol:han-fu";
    private const string GujingOwner = "fixture:shuzi-bone-gujing", Holder = "fixture:shuzi-bone-holder", Recipient = "fixture:shuzi-bone-recipient";
    private const string Watch = "fixture:shuzi-bone-watch", BoardMove = "skill-program.han-fu.shuzi.board";
    private const string Mode = "identity:classic-shuzi-bone", Deck = "fixture:shuzi-bone-deck";
    private static readonly string[] Generals = [GujingOwner, HanFu, Holder, Recipient];

    public static void ShuziMovesOtherOwnersBonesWithoutRevealingTheirFacesCold()
    {
        foreach (var (contentId, printed, printedName) in new[]
        {
            ("standard:dodge", CardKind.Dodge, "闪"),
            ("standard:bagua", CardKind.BaguaFormation, "八卦阵")
        })
        {
            const int boneSource = 0, shuziOwner = 1, holder = 2, recipient = 3;
            var (game, registry) = Start(contentId);
            var bone = game.CreateSnapshot(boneSource).Players[boneSource].Hand.First(card => card.Kind == printed).Id;
            Accept(game, new UseProgramSkillCommand(boneSource, Gujing, "bone-path", [], [holder], game.Revision, P(game)!.PromptId));
            foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
            {
                Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                    prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
            }
            Settle(game);
            Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: holder, Slot: EquipmentSlot.Armor } &&
                game.CreateSnapshot(shuziOwner).Players[recipient].Equipment.Count == 0,
                "The real Gujing places its original physical entity in another seat's Armor, with a free destination later.");
            AssertBoneViews(game, holder);
            Accept(game, new EndPlayPhaseCommand(boneSource, game.Revision, P(game)!.PromptId));
            Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: shuziOwner });

            var gifts = game.CreateSnapshot(shuziOwner).Players[shuziOwner].Hand.Take(2).Select(card => card.Id).ToArray();
            Require(gifts.Length == 2, "The original Han Fu has two real hand cards for the exchange.");
            Accept(game, new UseProgramSkillCommand(shuziOwner, Shuzi, "gift-two-return-one", gifts, [recipient],
                game.Revision, P(game)!.PromptId));
            Reach(game, prompt => prompt is { PlayerSeat: recipient, SkillPrompt.SkillId: Shuzi } &&
                prompt.Choices.Any(choice => Branch(choice) == "return"));
            Answer(game, choice => Branch(choice) == "return" && choice.Cards.SequenceEqual([gifts[0]]));
            Reach(game, prompt => prompt is { PlayerSeat: shuziOwner, SkillPrompt.SkillId: Shuzi } &&
                prompt.Choices.Any(choice => Branch(choice) == "damage"));
            Require(P(game)!.Choices.Any(choice => Branch(choice) == "board"),
                $"The real same-name return enables Shuzi's move of the sole field bone with printed kind {printed}.");
            Answer(game, choice => Branch(choice) == "board");
            Reach(game, prompt => prompt is { PlayerSeat: shuziOwner, SkillPrompt.SkillId: Shuzi } &&
                prompt.Choices.Any(choice => Branch(choice) == "move"));
            var owner = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Shuzi);
            Require(owner.HanFu is { Stage: HanFuStage.BoardChoice, TargetSeat: recipient, Returned.CardId: var returned } &&
                returned == gifts[0],
                "The same Shuzi frame keeps its actual returned card and original board destination.");
            var offered = AssertChoice(game);
            game = Cold(game, registry);
            Require(AssertChoice(game).Id == offered.Id, "Cold replay preserves the same masked board choice.");
            AssertBoneViews(game, holder);

            Answer(game, choice => choice.Id == offered.Id);
            Reach(game, prompt => prompt is { PlayerSeat: holder, SkillPrompt.SkillId: Watch });
            var delivery = AssertDelivery(game, owner.Id);
            var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == delivery.BatchId);
            Require(child.Batch.ParentFrameId == owner.Id && child.Batch.Movements.SequenceEqual([delivery]),
                "The original board payment waits for its real movement observer.");
            game = Cold(game, registry);
            Require(AssertDelivery(game, owner.Id) == delivery &&
                game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == child.Id).Batch.Movements.SequenceEqual([delivery]),
                "Cold replay retains the real paid board receipt and exact movement child.");
            AssertBoneViews(game, recipient);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
            Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: shuziOwner });
            Require(game.CardMovements.Count(move => move.Reason.Value == BoardMove) == 1 &&
                Events<HanFuCompletedEvent>(game).Count(fact => fact.FrameId == owner.Id) == 1 &&
                game.GetLegalActions(shuziOwner).All(action => action.ProgramSkillId != Shuzi) &&
                !Events<EquipmentChangedEvent>(game).Any(fact => fact.ResolutionId == owner.Id && fact.CardId == bone &&
                    fact.CardKind == printed),
                "The original exchange completes once and publishes no equipment-change fact carrying the hidden printed face.");
            AssertBoneViews(Cold(game, registry), recipient);

            PromptChoice AssertChoice(GameEngine state)
            {
                var choice = P(state)!.Choices.Single(item => Branch(item) == "move");
                Require(choice.Cards.SequenceEqual([bone]) && choice.Label.Contains("骨", StringComparison.Ordinal) &&
                    !choice.Label.Contains(printedName, StringComparison.Ordinal) &&
                    state.CreateSnapshot(holder).PendingDecision is null && state.CreateSnapshot(recipient).PendingDecision is null,
                    "Shuzi's chooser receives the one physical bone choice without its private printed name.");
                return choice;
            }

            CardMovementRecord AssertDelivery(GameEngine state, long frameId)
            {
                var move = state.CardMovements.Single(item => item.Reason.Value == BoardMove);
                var receipt = state.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == frameId).HanFu!;
                Require(move.CardId == bone && move.From == CardLocation.Equipment(holder) && move.To == CardLocation.Equipment(recipient) &&
                    receipt is { Stage: HanFuStage.BoardChildren, TargetSeat: recipient, Board: { } material } &&
                    material.CardId == bone && material.From == move.From &&
                    Events<HanFuMaterialPaidEvent>(state).Single(fact => fact.FrameId == frameId && fact.Stage == HanFuStage.BoardChildren) is
                        { Material.CardId: var paid, Material.From: var from, To: var destination, MovementSequence: var sequence } &&
                    paid == bone && from == move.From && destination == move.To && sequence == move.Sequence,
                    "The actual equipment delivery signs the one original physical bone and exact destination on the original Shuzi.");
                return move;
            }

            void AssertBoneViews(GameEngine state, int ownerSeat)
            {
                var known = state.CreateSnapshot(boneSource).Players[ownerSeat].Equipment.Single();
                var hidden = state.CreateSnapshot(shuziOwner).Players[ownerSeat].Equipment.Single();
                var holderView = state.CreateSnapshot(ownerSeat).Players[ownerSeat].Equipment.Single();
                Require(known.Id == bone && known.Kind == printed && known.IsBone &&
                    hidden.Id == bone && holderView.Id == bone &&
                    hidden is { IsBone: true, Kind: CardSnapshot.UndisclosedKind, OccupiedEquipmentSlot: EquipmentSlot.Armor } &&
                    holderView is { IsBone: true, Kind: CardSnapshot.UndisclosedKind, OccupiedEquipmentSlot: EquipmentSlot.Armor },
                    "Gujing's source keeps knowledge of the face while Han Fu and the actual holder see only the represented Armor.");
            }
        }
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(string contentId)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(contentId));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = 0,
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
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string contentId) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shuzi-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", HanFu);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"board-move","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{BoardMove}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"束辎移动","description":"等待场上牌移动结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "束辎移动", "等待场上牌移动结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(GujingOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "场上牌持有人", "", Watch, "qun", 4));
            builder.AddGeneral(new(Recipient, "束辎目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "束辎骨钉测试牌堆", 2, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard(contentId, Suit.Heart, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "束辎骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
