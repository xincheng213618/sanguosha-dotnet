using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class ClassicCaoZhiJiushiShoufuChecks
{
    private const string Shoufu = "ol:shoufu", Jiushi = "classic:jiushi";
    private const string Driver = "fixture:jiushi-dying-driver", Mode = "identity:classic-jiushi-shoufu";
    private const string Deck = "fixture:jiushi-shoufu-deck";
    private const int Caster = 0, Reserve = 1, HpSource = 2, CaoZhi = 3;
    private static readonly string[] Generals = ["ol:zhang-ling", "fixture:jiushi-reserve", "fixture:jiushi-hp-source", "classic:cao-zhi"];

    internal static void BasicTalismanBlocksPhysicalAndJiushiDyingWineCold()
    {
        var stock = Enumerable.Range(0, 36).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var wine = probe.CreateSnapshot(CaoZhi).Players[CaoZhi].Hand[0].Id;
        var peach = probe.CreateSnapshot(Reserve).Players[Reserve].Hand[0].Id;
        stock[wine - 1] = new("standard:alcohol", Suit.Heart, 9);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        Require(HasCard(game, CaoZhi, wine, CardKind.Alcohol) && HasCard(game, Reserve, peach, CardKind.Peach),
            "The real Cao Zhi has a physical Wine and the later responder has the only physical Peach.");

        Accept(game, new UseProgramSkillCommand(Caster, Shoufu, "draw-and-place-talisman", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Shoufu && prompt.Choices.Any(choice => choice.Cards.Count == 1));
        var talisman = P(game)!.Choices.First(choice => choice.Cards.Count == 1).Cards.Single();
        Answer(game, choice => choice.Cards.SequenceEqual([talisman]));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Shoufu &&
            prompt.ValidTargetSeats.Contains(HpSource) && prompt.ValidTargetSeats.Contains(CaoZhi));

        var unrestricted = Cold(game, content);
        var controlDying = PlaceAndLoseHp(unrestricted, talisman, HpSource);
        var jiushi = unrestricted.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Jiushi);
        Require(P(unrestricted) is { PlayerSeat: CaoZhi } choice && choice.SkillPrompt?.SkillId == Jiushi &&
            choice.Choices.Any(item => item.Parameters.GetValueOrDefault("option-id") == "flip") &&
            jiushi.WindowContext is { Window: SkillProgramTriggerWindow.SelfDyingResponse } context && context.ParentFrameId == controlDying &&
            unrestricted.CreateSnapshot(Reserve).PendingDecision is null,
            "With the Basic talisman on a different seat, the real Jiushi choice is private to Cao Zhi and rides on his original Dying.");

        var physical = Cold(unrestricted, content);
        Answer(physical, item => item.Parameters.GetValueOrDefault("option-id") == "pass");
        Reach(physical, prompt => IsRescue(prompt, CaoZhi));
        var wineChoice = P(physical)!.Choices.Single(item => item.Parameters.GetValueOrDefault("response") == "alcohol" && item.Cards.SequenceEqual([wine]));
        Answer(physical, item => item.Id == wineChoice.Id);
        Reach(physical, prompt => IsPlay(prompt, HpSource));
        Require(Facts<DyingResponseEvent>(physical).Single(fact => fact.UsedAlcohol) is { } self &&
            self.ResolutionId == controlDying && self.ResponderSeat == CaoZhi && self.AlcoholCardId == wine &&
            physical.CardMovements.Count(move => move.CardId == wine && move.From == CardLocation.Hand(CaoZhi) && move.To == CardLocation.Processing) == 1 &&
            Facts<DyingResolvedEvent>(physical).Single(fact => fact.ResolutionId == controlDying).Survived && Flips(physical) == 0,
            "Passing Jiushi leaves the same physical Wine legal for the original Dying and does not turn Cao Zhi over.");

        Answer(unrestricted, item => item.Parameters.GetValueOrDefault("option-id") == "flip");
        Reach(unrestricted, prompt => IsPlay(prompt, HpSource));
        var virtualUse = Facts<CardUseDeclaredEvent>(unrestricted).Single(fact => fact.CardKind == CardKind.Alcohol);
        Require(virtualUse.CardId == 0 && virtualUse.SourceSeat == CaoZhi && HasCard(unrestricted, CaoZhi, wine, CardKind.Alcohol) &&
            Facts<ProgramDyingRescueEvent>(unrestricted).Single() == new ProgramDyingRescueEvent(controlDying, Jiushi, CaoZhi, CaoZhi, 0, 1, 1) &&
            Facts<DyingResolvedEvent>(unrestricted).Single(fact => fact.ResolutionId == controlDying).Survived &&
            unrestricted.State.Players[CaoZhi] is { Hp: 1, IsFaceDown: true } && Flips(unrestricted) == 1,
            "Unrestricted Jiushi uses exactly one zero-entity Wine, recovers once on the original Dying, and turns Cao Zhi over once.");

        var restrictedDying = PlaceAndLoseHp(game, talisman, CaoZhi);
        game = Cold(game, content);
        var blocked = P(game)!;
        Require(blocked.Kind == DecisionKind.RescueDying && blocked.Choices.All(item => item.Parameters.GetValueOrDefault("response") != "alcohol") &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().All(frame => frame.SkillId != Jiushi) && HasCard(game, CaoZhi, wine, CardKind.Alcohol),
            $"The active Basic talisman must suppress both dying Wine offers while preserving the original entity. Published {blocked.Kind}/{blocked.SkillPrompt?.SkillId}.");
        var forged = game.Submit(new AnswerPromptCommand(CaoZhi, blocked.PromptId, wineChoice.Id, game.Revision));
        Require(!forged.Accepted && P(game)!.PromptId == blocked.PromptId && HasCard(game, CaoZhi, wine, CardKind.Alcohol),
            "Submitting the original physical Wine choice under the active Basic talisman leaves the same Dying prompt and entity intact.");

        foreach (var seat in new[] { CaoZhi, Caster })
        {
            if (IsRescue(P(game)!, seat))
            {
                Answer(game, item => item.Parameters.GetValueOrDefault("response") == "let-die");
                Reach(game, prompt => prompt.Kind == DecisionKind.RescueDying);
            }
        }
        Reach(game, prompt => IsRescue(prompt, Reserve));
        game = Cold(game, content);
        Require(game.ResolutionStack.OfType<DyingFrame>().Single().Id == restrictedDying, "The later Peach offer still belongs to Cao Zhi's original Dying.");
        Answer(game, item => item.Parameters.GetValueOrDefault("response") == "peach" && item.Cards.SequenceEqual([peach]));
        Reach(game, prompt => IsPlay(prompt, HpSource));
        Require(Facts<DyingResponseEvent>(game).Single(fact => fact.UsedPeach) is { } help &&
            help.ResolutionId == restrictedDying && help.ResponderSeat == Reserve && help.PeachCardId == peach &&
            Facts<RecoveryAppliedEvent>(game).Single() == new RecoveryAppliedEvent(Reserve, CaoZhi, 1, 1) &&
            Facts<DyingResolvedEvent>(game).Single(fact => fact.ResolutionId == restrictedDying).Survived &&
            game.CardMovements.Count(move => move.CardId == peach && move.From == CardLocation.Hand(Reserve) && move.To == CardLocation.Processing) == 1 &&
            game.CardMovements.Count(move => move.CardId == peach && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile) == 1 &&
            Facts<CardUseDeclaredEvent>(game).All(fact => fact.CardKind != CardKind.Alcohol) && Flips(game) == 0 &&
            game.State.Players[CaoZhi] is { Hp: 1, IsFaceDown: false } && HasCard(game, CaoZhi, wine, CardKind.Alcohol),
            "The unrestricted later seat spends exactly its own Peach to rescue Cao Zhi once, with no Wine use or flip by Cao Zhi.");
    }

    private static long PlaceAndLoseHp(GameEngine game, int talisman, int holder)
    {
        Answer(game, choice => choice.Targets.SequenceEqual([holder]));
        Reach(game, prompt => IsPlay(prompt, Caster));
        var placed = Facts<CategoryTalismanPlacedEvent>(game).Single();
        Require(placed.Source.SkillId == Shoufu && placed.HolderSeat == holder && placed.Category == SkillProgramCardCategory.Basic &&
            placed.CardId == talisman && game.CardMovements.Count(move => move.CardId == talisman && move.From == CardLocation.Hand(Caster) &&
                move.To == placed.Pile.Location && move.Sequence > placed.Before && move.Sequence <= placed.After) == 1,
            "The real Shoufu places one physical Basic in the selected recipient's talisman pile.");
        Accept(game, new EndPlayPhaseCommand(Caster, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Reserve));
        Accept(game, new EndPlayPhaseCommand(Reserve, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, HpSource));
        var victim = game.State.Players[CaoZhi];
        Require(victim is { Hp: 3, IsFaceDown: false },
            $"Real classic Cao Zhi starts full and face up before the HP loss. Observed HP {victim.Hp} and face-down state {victim.IsFaceDown}.");
        Accept(game, new UseProgramSkillCommand(HpSource, Driver, "lose-hp", [], [CaoZhi], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Jiushi || prompt.Kind == DecisionKind.RescueDying);
        var dying = game.ResolutionStack.OfType<DyingFrame>().Single();
        var cause = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Driver);
        Require(dying.VictimSeat == CaoZhi && dying.ParentFrameId == cause.Id && dying.ResponderSeats[0] == CaoZhi &&
            game.State.Players[CaoZhi] is { Hp: 0, IsFaceDown: false } &&
            Facts<PlayerDyingEvent>(game).Single().ResolutionId == dying.Id &&
            Facts<CategoryTalismanReleasedEvent>(game).Length == 0 && game.CardMovements.Last(move => move.CardId == talisman).To == placed.Pile.Location,
            "Actual HP loss enters the original Dying with the chosen Basic talisman still physically attached.");
        return dying.Id;
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsRescue(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.RescueDying && prompt.PlayerSeat == seat;
    private static bool HasCard(GameEngine game, int seat, int id, CardKind kind) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Any(card => card.Id == id && card.Kind == kind);
    private static int Flips(GameEngine game) => game.Log.Count(entry => entry is { Type: "SkillEffect", ActorSeat: CaoZhi, TargetSeat: CaoZhi } &&
        entry.Message.Contains("武将牌翻面", StringComparison.Ordinal));
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.Revision == game.Revision && restored.ResolutionStack.Select(frame => frame.Id).SequenceEqual(game.ResolutionStack.Select(frame => frame.Id)) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the same original stack and private Wine and Peach offers.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode, HumanSeat = Caster,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-jiushi-shoufu", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[Caster], Generals[CaoZhi]);
            var rules = $$$"""
                {"skills":[{"id":"{{{Driver}}}","revision":1,"activations":[{"id":"lose-hp","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,
                    "targetKind":"otherLiving","usesPerTurn":1,"effects":[{"op":"loseHp","target":"selectedTarget","amount":3}]}]}]}
                """;
            var catalog = SkillProgramCatalog.LoadCurrent(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [Driver] = new { name = "实际濒死", description = "令一名其他角色失去三点体力。" } } }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Generals[Reserve], "后位持桃者", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[HpSource], "实际体力流失来源", "supporter", Driver, "wei", 4));
            builder.AddDeck(new(Deck, "酒诗与授符实体牌", 2, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "授符限制濒死酒诗", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
