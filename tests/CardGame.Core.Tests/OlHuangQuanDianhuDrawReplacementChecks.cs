using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class OlHuangQuanDianhuDrawReplacementChecks
{
    private const string Hero = "ol:huang-quan", Dianhu = "ol:dianhu", Zenrun = "ol:zenrun";
    private const string Peer = "fixture:dianhu-draw-peer", Deck = "fixture:dianhu-draw-deck";
    private const string Draw = "program.dianhu.draw", Take = "skill-program.sun-hong.zenrun.obtain", Compensation = "skill-program.sun-hong.zenrun.compensation";

    internal static void SilverLionRecoveryOffersOriginalOwnerZenrunReplacementCold()
    {
        const int owner = 0, marked = 1, donor = 2;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(7, 1, "dianhu-lion-draw", Hero, 3, 0, 0, 0, 0, [Zenrun],
            [new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Dismantlement, Suit.Spade, 8)], [],
            [new(Peer) { StartingHand = [new(CardKind.Dodge, Suit.Club, 1)] }, new(Peer) { StartingHand = [] }],
            [new(Peer) { StartingHand = [], StartingEquipment = [new(CardKind.SilverLion, Suit.Club, 3)] }],
            new string('d', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, content);

        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt is { PlayerSeat: owner, SkillPrompt.SkillId: Dianhu });
        Answer(game, choice => choice.Targets.SequenceEqual([marked]));
        var armed = Facts<DianhuArmedEvent>().Single().Relation;
        Require(armed.TargetSeat == marked && armed.Source.OwnerSeat == owner, "The original game-start command marks the actual other participant.");
        ContinuePastOptionalDraw();

        var markedHp = Player(marked).Hp;
        var lion = Player(marked).Equipment.Single(card => card.Kind == CardKind.SilverLion).Id;
        var original = Player(donor).Hand.Single().Id;
        var slash = Use(CardKind.Slash, LegalActionKind.Slash);
        ContinuePastOptionalDraw();
        var firstDraw = Facts<HuangQuanDrawPaidEvent>().Single(fact => fact.Kind == "dianhu");
        Require(Player(marked).Hp == markedHp - 1 && Facts<DamageAppliedEvent>().Single() is
                { SourceSeat: owner, TargetSeat: marked, Amount: 1, SourceCardUseResolutionId: not null } &&
            firstDraw is { RecipientSeat: owner, CardCount: 1, Occurrence: { Recovery: false, TargetSeat: marked, ActualAmount: 1 } } &&
            Draws(Draw) is [{ From.Zone: CardZoneKind.DrawPile } gain] && gain.To == CardLocation.Hand(owner) &&
            Facts<CardUseFinishedEvent>().Count(fact => fact.CardId == slash) == 1,
            "The original physical Slash damages the marked participant and that actual occurrence pays Huang Quan one ordinary card.");

        var dismantlement = Use(CardKind.Dismantlement, LegalActionKind.Dismantlement, lion);
        Reach(game, prompt => prompt.PlayerSeat == owner && (prompt.Kind == DecisionKind.PlayCard || prompt.SkillPrompt?.SkillId == Zenrun));
        var equipmentDeparture = game.CardMovements.Single(move => move.CardId == lion && move.From == CardLocation.Equipment(marked));
        var recovery = Facts<DianhuQualifiedEvent>().Select(fact => fact.Receipt).Single(fact => fact.Recovery);
        var applied = Facts<SilverLionRemovedRecoveryEvent>().Single();
        Require(equipmentDeparture.To == CardLocation.Processing && game.CardMovements.Any(move => move.CardId == lion &&
                move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile && move.Sequence > equipmentDeparture.Sequence) &&
            Player(marked).Hp == markedHp && applied is { PlayerSeat: marked, RecoveredAmount: 1 } &&
            applied.Reason == equipmentDeparture.Reason && recovery is { TargetSeat: marked, ActualAmount: 1 } && recovery.Relation == armed,
            $"Removing the marked unit's actual Silver Lion produces its genuine recovery and original Dianhu occurrence. " +
            $"Departure {equipmentDeparture.To}/{equipmentDeparture.Reason.Value}, recovery {applied.PlayerSeat}/{applied.RecoveredAmount}/{applied.Reason.Value}, " +
            $"marked HP {Player(marked).Hp}/{markedHp}, qualification seat {recovery.TargetSeat}/amount {recovery.ActualAmount}.");
        Require(P(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Zenrun } &&
            P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            $"The actual marked recovery must offer a native replacement for Huang Quan's Draw1. Observed {P(game)?.Kind}/{P(game)?.SkillPrompt?.SkillId} and {Draws(Draw).Length} physical 点虎 draws.");

        var request = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        var program = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == request.Context.ParentFrameId);
        var hp = game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Single(frame => frame.Id == recovery.NativeChangeId);
        Require(request.Context is { RecipientSeat: owner, RequestedCount: 1 } && request.Context.Reason.Value == Draw &&
            request.Return.Kind == NativeDrawAttemptReturnKind.ProgramOperation && program.OwnerSeat == owner &&
            program.WindowContext is { } context && context.Dianhu == recovery && context.HpChange == hp.Change && hp.Change.TargetSeat == marked &&
            Draws(Draw).Length == 1,
            "The second request belongs to the original recovery observer, with Huang Quan as the only draw recipient.");

        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == owner && prompt.Choices.Any(choice => Branch(choice) == "target"));
        Answer(game, choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([donor]));
        Reach(game, prompt => prompt.PlayerSeat == owner && prompt.Choices.Any(choice => Branch(choice) == "pick"));
        Answer(game, choice => Branch(choice) == "pick" && choice.Cards.Count == 0 &&
            choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand));
        Reach(game, prompt => prompt.PlayerSeat == owner && prompt.Choices.Any(choice => Branch(choice) == "take"));
        Answer(game, choice => Branch(choice) == "take");
        Reach(game, prompt => prompt is { PlayerSeat: donor, SkillPrompt.SkillId: Zenrun } && prompt.Choices.Any(choice => Branch(choice) == "draw"));
        var compensationPrompt = P(game)!.PromptId;
        var paid = Facts<ZenrunPaidEvent>().Single();
        Require(paid.AttemptFrameId == request.Id && paid.SourceSeat == donor && paid.Count == 1 &&
            game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Id == request.Id).Replacement?.GainedIds.SequenceEqual([original]) == true,
            "Zenrun pays with the exact original foreign card while that foreign participant owns compensation.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(P(game)?.PromptId == compensationPrompt && game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Any(frame => frame.Id == hp.Id && frame.Change == hp.Change),
            "Cold restore keeps the original healing frame and the same compensation prompt.");
        Accept(game, new AdvanceOneStepCommand(game.Revision));
        Settle(game);
        var taken = Draws(Take).Single();
        var compensation = Draws(Compensation).Single();
        Require(Facts<NativeDrawAttemptDecidedEvent>().Single(fact => fact.AttemptFrameId == request.Id) ==
                new NativeDrawAttemptDecidedEvent(request.Id, program.Id, owner, 1, true) &&
            taken.CardId == original && taken.From == CardLocation.Hand(donor) && taken.To == CardLocation.Hand(owner) &&
            compensation.From == CardLocation.DrawPile && compensation.To == CardLocation.Hand(donor) && Draws(Draw).Length == 1 &&
            Facts<HuangQuanDrawPaidEvent>().Count(fact => fact.FrameId == program.Id && fact.Occurrence == recovery && fact.RecipientSeat == owner) == 1 &&
            Facts<HuangQuanCompletedEvent>().Count(fact => fact.FrameId == program.Id) == 1 &&
            Facts<CardUseFinishedEvent>().Count(fact => fact.CardId == dismantlement) == 1 && Player(marked).Hp == markedHp,
            "The replacement, its compensation and the original equipment-removal use each settle once, with no second draw from the pile for Huang Quan.");

        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
        T[] Facts<T>() => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        CardMovementRecord[] Draws(string reason) => game.CardMovements.Where(move => move.Reason.Value == reason).ToArray();
        void ContinuePastOptionalDraw()
        {
            Reach(game, prompt => prompt.PlayerSeat == owner && (prompt.Kind == DecisionKind.PlayCard || prompt.SkillPrompt?.SkillId == Zenrun));
            if (P(game)?.SkillPrompt?.SkillId == Zenrun)
                Skip(game);
            Settle(game);
        }
        int Use(CardKind cardKind, LegalActionKind actionKind, int? targetCardId = null)
        {
            var card = Player(owner).Hand.Single(item => item.Kind == cardKind).Id;
            var action = game.GetHumanLegalActions().Single(item => item.Kind == actionKind && item.CardId == card &&
                item.ConversionSource is null && item.TargetSeats.SequenceEqual([marked]) && item.TargetCardId == targetCardId);
            Accept(game, new PlayCardCommand(owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind, targetCardId));
            return card;
        }
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-dianhu-draw-replacement", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var bundle = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = bundle.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description) { Program = bundle.Programs[Zenrun], ProgramPresentation = zenrun });
            var lion = CardCatalog.Get(CardKind.SilverLion);
            builder.AddCard(new("classic:silver-lion", lion.DisplayName, lion.CategoryName, lion.Description, CardKind.SilverLion));
            builder.AddGeneral(new(Peer, "固定同桌", "supporter", "standard:none", "wei", 8));
            builder.AddDeck(new(Deck, "点虎原生摸牌", 0, 0, [new("standard:dodge", 32)]));
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "点虎原生摸牌", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
