using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlYangWanZhuihuanOrderChecks
{
    private const string Hero = "ol:yang-wan", Zhuihuan = "ol:zhuihuan", Watch = "fixture:zhuihuan-first-discard";
    private const string Mode = "identity:classic-zhuihuan-order", Deck = "fixture:zhuihuan-order-deck";
    private const string DiscardReason = "skill-program.ol:zhuihuan.zhuihuan-discard";
    private const int Owner = 0, First = 1, Second = 2, Marked = 3;
    private static readonly string[] Generals = [Hero, "fixture:zhuihuan-first", "fixture:zhuihuan-second", "fixture:zhuihuan-marked"];

    internal static void FirstDiscardChildrenReturnBeforeSecondSourceDamageCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 4), 32).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var firstSlots = View(probe, First).Hand.Select(card => card.Id).ToArray();
        stock[firstSlots[0] - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        stock[firstSlots[1] - 1] = new("standard:slash", Suit.Club, 7);
        stock[View(probe, Second).Hand.First().Id - 1] = new("standard:slash", Suit.Spade, 8);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(registry);
        EndPlay(game, Owner);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhuihuan }, "Yang Wan's actual Ending offers the original Zhuihuan.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, IsPrivate: true, SkillPrompt.SkillId: Zhuihuan }, "The original Zhuihuan selection is private.");
        Answer(game, choice => choice.Targets.SequenceEqual([Marked]));
        var arm = Facts<ProgramZhuihuanArmedEvent>(game).Single();

        Reach(game, prompt => IsPlay(prompt, First));
        var weapon = View(game, First).Hand.Single(card => card.Kind == CardKind.QinggangSword);
        Play(game, First, game.GetLegalActions(First).Single(action => action.CardId == weapon.Id));
        Reach(game, prompt => IsPlay(prompt, First));
        Require(game.GetCombatDistance(First, Marked) == 2 && game.GetAttackRange(First) == 2 &&
            game.CardMovements.Any(move => move.CardId == weapon.Id && move.To == CardLocation.Equipment(First)),
            "The first source equips the physical weapon needed to Slash the secretly chosen distant seat.");
        Shoot(First);
        var discardIds = View(game, First).Hand.Select(card => card.Id).Order().ToArray();
        Require(discardIds.Length == 2, "The first source retains two actual hand cards for Zhuihuan.");
        EndPlay(game, First);
        Reach(game, prompt => IsPlay(prompt, Second));
        Shoot(Second);
        Require(Facts<DamageAppliedEvent>(game).Select(fact => (fact.SourceSeat, fact.TargetSeat, fact.Amount))
                .SequenceEqual([(First, Marked, 1), (Second, Marked, 1)]) &&
            View(game, First).Hp == 2 && View(game, Marked).Hp == 2 && View(game, Second).Hp == 4,
            "Two real Slashes establish the original source order and put those sources on opposite sides of the chosen player's HP.");
        EndPlay(game, Second);

        Require(Next(game) is { PlayerSeat: First, SkillPrompt.SkillId: Watch }, "The first source's actual random discard opens its native observer in the chosen player's preparation.");
        var pause = P(game)!.PromptId;
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Zhuihuan);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Movements.All(move => move.Reason.Value == DiscardReason));
        var discards = child.Batch.Movements.ToArray();
        Require(parent is { OwnerSeat: Owner, WindowContext: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, SourceSeat: Marked } } &&
            child.Batch.ParentFrameId == parent.Id && discards.Length == 2 &&
            discards.Select(move => move.CardId).Order().SequenceEqual(discardIds) &&
            discards.All(move => move.From == CardLocation.Hand(First) && move.To == CardLocation.DiscardPile),
            "The original retaliation frame owns the first source's exact two paid hand discards and their live movement child.");
        Require(!Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceSeat == Marked && fact.TargetSeat == Second) && View(game, Second).Hp == 4,
            "Zhuihuan must finish the first source's live paid discard child before damaging the second source.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == pause && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            restored.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Id == child.Id && frame.Batch.ParentFrameId == parent.Id) &&
            restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == parent.Id).ZhuihuanRetaliate is
                { ChosenSeat: Marked, PendingDamagers: [Second], DiscardedSeats: [First], DiscardedCardCount: 2 } && View(restored, Second).Hp == 4,
            "Cold replay retains the paid native discard, its original parent and the remaining source in order.");
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(restored, prompt => IsPlay(prompt, Marked));
        Require(Facts<DamageAppliedEvent>(restored).Where(fact => fact.SourceSeat == Marked && fact.TargetSeat == Second).ToArray() is
                [{ Amount: 2, SourceCardUseResolutionId: null }] && View(restored, Second).Hp == 2 &&
            restored.CardMovements.Where(move => move.Reason.Value == DiscardReason).SequenceEqual(discards) &&
            Facts<ProgramZhuihuanResolvedEvent>(restored).Single() is
                { FrameId: var resolved, OwnerSeat: Owner, ChosenSeat: Marked, DamagedSeats: [Second], DiscardedSeats: [First], DiscardedCardCount: 2 } settled &&
            resolved == parent.Id && settled.ArmFrameIds.SequenceEqual([arm.FrameId]),
            "Returning from the first source's child applies the chosen player's real damage to the second source and settles the original selection once.");

        void Shoot(int seat)
        {
            var slash = game.GetLegalActions(seat).Single(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([Marked]));
            Play(game, seat, slash);
            Require(Next(game) is { PlayerSeat: Marked, Kind: DecisionKind.RespondDodge }, "The chosen player receives the original physical Slash response.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
            Reach(game, prompt => IsPlay(prompt, seat));
        }
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void Play(GameEngine game, int seat, LegalAction action) =>
        Accept(game, new PlayCardCommand(seat, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } prompt)
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
        Require(P(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "Yang Wan takes the first actual Play phase.");
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-zhuihuan-order", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$$"""
                {"skills":[{"id":"{{{Watch}}}","revision":1,"triggers":[{"id":"first-paid-discard","window":"cardsMoved",
                  "subject":"owner","sourceZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["{{{DiscardReason}}}"],
                  "optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"paid",
                  "options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                  "name":"追还弃牌观察","description":"在原追还弃牌后暂停。","optionLabels":{"continue":"继续"}
                } } }
                """);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Generals[First], "先出杀者", "supporter", Watch, "wei", 4) { InitialHp = 2 });
            foreach (var general in Generals.Skip(2))
                builder.AddGeneral(new(general, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "追还实体", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "追还按原来源依次结算", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
