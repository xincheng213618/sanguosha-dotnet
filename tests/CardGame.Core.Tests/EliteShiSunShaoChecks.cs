using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class EliteShiSunShaoChecks
{
    private const string Elite = "card:elite-i-shi-sun-shao", EliteZhuji = "card:elite-i-shi-zhuji";
    private const string Mobile = "mobile:shi-sun-shao", MobileZhuji = "mobile:shi-zhuji";
    private const string Enemy = "fixture:elite-sun-shao-enemy", Deck = "fixture:elite-sun-shao-deck";
    private const string Watch = "fixture:elite-sun-shao-watch";
    private const string DrawReason = "skill-program.card:elite-i-shi-zhuji.bonus-draw";

    internal static void FirstTestZhujiOffersDrawAndRecoverCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(content.Generals[Elite].SkillIds.SequenceEqual(["mobile:shi-ganjue", EliteZhuji]),
            "The historical roster entry uses the same Ganjue skill and its own Zhuji declaration.");
        var elite = Bonus(content, Elite, EliteZhuji);
        Require(Prompt(elite)!.Choices.Select(Branch).SequenceEqual(["draw", "recover"]),
            "The first test edition only offers the two original rewards.");

        var prompt = Prompt(elite)!;
        var frameId = elite.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == EliteZhuji).Id;
        var before = GameCheckpointJson.Serialize(elite.CreateCheckpoint());
        var rejected = elite.Submit(new AnswerPromptCommand(0, prompt.PromptId, new ChoiceId($"shi-sun-shao.{frameId}.armor"), elite.Revision));
        Require(!rejected.Accepted && before == GameCheckpointJson.Serialize(elite.CreateCheckpoint()),
            "An armor choice from the other edition must fail without moving any cards or advancing the prompt.");

        var recovery = Cold(elite, content);
        Answer(recovery, "recover");
        Reach(recovery, () => Facts<ShiSsZhujiBonusEvent>(recovery).Length == 1);
        Require(Facts<ShiSsZhujiBonusEvent>(recovery) is [{ Choice: "recover", Amount: 1 }] && View(recovery).Hp == 2 && View(recovery).Armor == 0,
            "Selecting recovery once uses the existing native recovery and leaves the equipment installed.");
        _ = Cold(recovery, content);

        elite = Cold(elite, content);
        Answer(elite, "draw");
        Reach(elite, () => HasWatch(elite));
        Require(Facts<NativeDrawAttemptStartedEvent>(elite).Single() is
            { Context: { ParentFrameId: var drawParent, RecipientSeat: 0, RequestedCount: 2 }, Return.Kind: NativeDrawAttemptReturnKind.ProgramOperation } draw &&
            drawParent == frameId && draw.Context.Reason.Value == DrawReason && !elite.CardMovements.Any(move => move.Reason.Value == DrawReason),
            "The accepted draw reward enters its own native Draw-attempt window before drawing either card.");
        elite = Cold(elite, content);
        ContinueWatch(elite);
        Reach(elite, () => Facts<ShiSsZhujiBonusEvent>(elite).Length == 1);
        Require(Facts<ShiSsZhujiBonusEvent>(elite) is [{ Choice: "draw", Amount: 2 }] &&
            elite.CardMovements.Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0) && move.Reason.Value == DrawReason) == 2 && View(elite).Hp == 1,
            "The other available branch still draws two physical cards.");
        _ = Cold(elite, content);

        var mobile = Bonus(content, Mobile, MobileZhuji);
        Require(Prompt(mobile)!.Choices.Select(Branch).SequenceEqual(["draw", "recover", "armor"]),
            "The mobile edition still exposes armor from the same paid equipment step.");
        Answer(mobile, "armor");
        Reach(mobile, () => Facts<ShiSsZhujiBonusEvent>(mobile).Length == 1);
        Require(Facts<ArmorGrantedEvent>(mobile) is [{ Amount: 1 }] && View(mobile).Armor == 1,
            "The existing armor reward still grants the actual defensive resource.");
    }

    private static GameEngine Bonus(ContentRegistry content, string hero, string skill)
    {
        var setup = new ShanheBattleSetup(83, 1, "elite-sun-shao", hero, 1, 0, 0, 0, 0, [Watch],
            [new(CardKind.Slash, Suit.Heart, 7), new(CardKind.Dodge, Suit.Heart, 8)], [],
            [new(Enemy) { StartingHand = [] }], [], new string('b', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, () => Prompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        var payment = View(game).Hand.Select(card => card.Id).Order().ToArray();
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Prompt(game)!.PromptId));
        Reach(game, () => HasBranch(game, skill, "arm"));
        Answer(game, "arm");
        Reach(game, () => HasBranch(game, skill, "hand"));
        Answer(game, "hand");
        Reach(game, () => HasWatch(game));
        var gained = game.CardMovements.Single(move => move.Reason.Value == $"skill-program.{skill}.gain");
        Require(gained.From == CardLocation.DrawPile && gained.To == CardLocation.Hand(0) &&
            View(game).Hand.Any(card => card.Id == gained.CardId) && !Facts<CardUseFinishedEvent>(game).Any(),
            "The active gain observer sees the original physical card in hand before its native use is issued.");
        game = Cold(game, content);
        ContinueWatch(game);
        Reach(game, () => HasWatch(game));
        var zhuji = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == skill);
        var usingEquipment = game.ResolutionStack.OfType<CardUseFrame>().Single(use => use.CardId == gained.CardId);
        Require(zhuji.SunShao is { Stage: ShiSsStage.ZhujiEquipmentUse, UseId: var issuedUse } && issuedUse == usingEquipment.Id &&
            usingEquipment.Action is { Type: CardActionType.Use, PhysicalCards: [var cost] } action && cost.CardId == gained.CardId &&
            cost.From == CardLocation.Hand(0) && action.ConversionChain.Any(source => source.SkillId == skill) &&
            Facts<CardActionAcceptedEvent>(game).Count(entry => entry.Action.ActionId == action.ActionId) == 1 &&
            !game.CardMovements.Any(move => move.CardId == gained.CardId && move.To == CardLocation.Equipment(0)),
            "A native Use observer pauses on the exact gained hand entity with the Zhuji parent still waiting for placement.");
        game = Cold(game, content);
        ContinueWatch(game);
        Reach(game, () => HasBranch(game, skill, "recover"));
        var equipment = Facts<ShiSsZhujiEquippedEvent>(game).Single();
        var native = Facts<CardUseFinishedEvent>(game).Single(use => use.CardId == gained.CardId);
        Require(Facts<EquipmentChangedEvent>(game).Single(change => change.ResolutionId == native.ResolutionId).CardId == gained.CardId &&
            game.CardMovements.Where(move => move.CardId == gained.CardId && move.Sequence > gained.Sequence).ToArray() is
            [{ From: { Zone: CardZoneKind.Hand, OwnerSeat: 0 }, To: { Zone: CardZoneKind.Processing } },
             { From: { Zone: CardZoneKind.Processing }, To: { Zone: CardZoneKind.Equipment, OwnerSeat: 0 } }],
            "The gained entity pays for and finishes one real equipment Use before either edition can choose a reward.");
        Require(payment.Length == 2 && game.CardMovements.Where(move => move.From == CardLocation.Hand(0) && move.To == CardLocation.DiscardPile)
                .Select(move => move.CardId).Order().SequenceEqual(payment) &&
            View(game).Equipment is [{ Id: var equipped, Suit: Suit.Heart }] && equipped == equipment.GainedCardId &&
            View(game).Hp == 1 && View(game).MaxHp == 4,
            "Both editions pay the same two hand entities and equip the original same-suit deck card before the reward prompt.");
        return game;
    }

    private static PendingDecision? Prompt(GameEngine game) => game.CreateSnapshot(0).PendingDecision;
    private static PlayerSnapshot View(GameEngine game) => game.CreateSnapshot(0).Players[0];
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static bool HasBranch(GameEngine game, string skill, string branch) =>
        Prompt(game) is { } prompt && prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice => Branch(choice) == branch);
    private static bool HasWatch(GameEngine game) => Prompt(game) is { SkillPrompt.SkillId: Watch } prompt &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
    private static void ContinueWatch(GameEngine game)
    {
        var prompt = Prompt(game)!;
        var choice = prompt.Choices.Single(candidate => candidate.Parameters.GetValueOrDefault("option-id") == "continue");
        Accept(game, new AnswerPromptCommand(0, prompt.PromptId, choice.Id, game.Revision));
    }

    private static void Answer(GameEngine game, string branch)
    {
        var prompt = Prompt(game)!;
        var choice = prompt.Choices.First(candidate => Branch(candidate) == branch);
        Accept(game, new AnswerPromptCommand(0, prompt.PromptId, choice.Id, game.Revision));
    }

    private static void Reach(GameEngine game, Func<bool> reached)
    {
        for (var step = 0; step < 60; step++)
        {
            if (reached()) return;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The first test Zhuji missed its expected boundary: " + Prompt(game)?.Prompt);
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Replay preserves the paid discard, worn equipment and the edition's original choice or settled result.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-sun-shao", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Elite, Mobile);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"zhuji-gain-watch","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                   "movementOccurrence":"perBatch","movementReasons":["skill-program.{{EliteZhuji}}.gain","skill-program.{{MobileZhuji}}.gain"],
                   "optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"seen",
                    "options":[{"id":"continue"}]}]},
                  {"id":"zhuji-equip-watch","window":"cardUseTargetsFinalized","ownerRelation":"actor","cardCategories":["equipment"],
                   "optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"seen",
                    "options":[{"id":"continue"}]}]},
                  {"id":"zhuji-draw-watch","window":"nativeDrawStarting","subject":"owner","condition":{"kind":"phaseIsPlay"},
                   "optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"seen",
                    "options":[{"id":"continue"}]}]}]}]}
                """, System.Text.Json.JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Watch] = new { name = "筑墼结算观察", description = "获得装备和摸牌请求时暂停。",
                            optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    }
                }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Enemy, "筑墼对手", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定红桃装备", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Heart, 1), 24).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "历史筑墼奖励回归", 2, 2, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Elite, Mobile, Enemy], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
