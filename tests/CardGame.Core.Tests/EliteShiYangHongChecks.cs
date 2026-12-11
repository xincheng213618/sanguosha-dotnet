using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class EliteShiYangHongChecks
{
    private const string Elite = "card:elite-i-shi-yang-hong", EliteYuanmo = "card:elite-i-shi-yuanmo";
    private const string Mobile = "mobile:shi-yang-hong", MobileYuanmo = "mobile:shi-yuanmo";
    private const string Watch = "fixture:elite-yuanmo-watch", Peer = "fixture:elite-yuanmo-peer", Deck = "fixture:elite-yuanmo-deck";
    private const int FormerHolder = 0, NewHolder = 4;

    internal static void FirstTestYuanmoDrawsAllLostCoverageCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(content.Generals[Elite].SkillIds.SequenceEqual(["mobile:shi-jijian", EliteYuanmo]),
            "The historical edition uses the registered shared Jijian and its own Yuanmo declaration.");
        CheckReward(content, Elite, EliteYuanmo, 7);
        CheckReward(content, Mobile, MobileYuanmo, 5);
    }

    private static void CheckReward(ContentRegistry content, string hero, string skill, int expected)
    {
        var game = Start(content, hero);
        Reach(game, prompt => prompt is { PlayerSeat: FormerHolder } && prompt.SkillPrompt?.SkillId == skill);
        var table = game.CreateSnapshot(FormerHolder).Players;
        var bow = table[FormerHolder].Equipment.Single(card => card.Kind == CardKind.QilinBow);
        Require(table[1].Equipment.Any(card => card.Kind == CardKind.DefensiveHorse) &&
            table[7].Equipment.Any(card => card.Kind == CardKind.DefensiveHorse),
            "The two seats adjacent to the bow's former owner have defensive horses, so moving the bow removes all seven covered seats.");
        Answer(game, choice => choice.Cards.SequenceEqual([bow.Id]) && choice.Targets.SequenceEqual([NewHolder]));
        Reach(game, prompt => prompt.Choices.Any(choice => Branch(choice) == "draw"));
        var yuanmo = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == skill);
        var move = game.CardMovements.Single(record => record.Reason.Value == $"skill-program.{skill}.move");
        Require(move.From == CardLocation.Equipment(FormerHolder) && move.To == CardLocation.Equipment(NewHolder) && move.CardId == bow.Id &&
            yuanmo.YangHong is { Stage: ShiYhStage.DrawChoice, MoverSeat: FormerHolder } paid && paid.Drawn == expected &&
            Prompt(game)!.Choices.Select(Branch).SequenceEqual(["draw", "pass"]),
            "The real move determines a single binding with the edition's exact cap and the same two options.");

        game = Cold(game, content);
        Answer(game, choice => Branch(choice) == "draw");
        Reach(game, prompt => prompt is { PlayerSeat: FormerHolder, SkillPrompt.SkillId: Watch });
        var attempt = game.Events.Select(entry => entry.Payload).OfType<NativeDrawAttemptStartedEvent>().Single();
        Require(attempt.Context.ParentFrameId == yuanmo.Id && attempt.Context.RecipientSeat == FormerHolder &&
            attempt.Context.RequestedCount == expected && attempt.Return.Kind == NativeDrawAttemptReturnKind.ProgramOperation &&
            !game.CardMovements.Any(record => record.Sequence > move.Sequence && record.Reason == CardMoveReasons.Draw),
            "The optional reward opens one native Draw request for the original equipment holder before the requested cards move.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: FormerHolder });
        var draws = game.CardMovements.Where(record => record.Sequence > move.Sequence &&
            record.From == CardLocation.DrawPile && record.Reason == CardMoveReasons.Draw).ToArray();
        Require(draws.Length == expected && draws.All(record => record.To == CardLocation.Hand(FormerHolder)) &&
            draws.Select(record => record.CardId).Distinct().Count() == expected &&
            game.Events.Select(entry => entry.Payload).OfType<ShiYhYuanmoUsedEvent>().Count() == 1,
            "The accepted request settles once and gives the former holder precisely the edition's number of physical cards.");
        _ = Cold(game, content);
    }

    private static GameEngine Start(ContentRegistry content, string hero)
    {
        var enemies = Enumerable.Range(1, 7).Select(seat => new ShanheCombatantDefinition(Peer, Hp: 4)
        {
            StartingHand = [],
            StartingEquipment = seat is 1 or 7 ? [new(CardKind.DefensiveHorse, Suit.Club, 5)] : []
        }).ToArray();
        var setup = new ShanheBattleSetup(61, 1, "elite-yuanmo", hero, 3, 0, 0, 0, 0, [Watch], [],
            [new(CardKind.QilinBow, Suit.Heart, 5)], enemies, [], new string('a', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 8, HumanSeat = FormerHolder, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        return game;
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static PendingDecision? Prompt(GameEngine game) => game.CreateSnapshot(FormerHolder).PendingDecision;

    private static void Reach(GameEngine game, Func<PendingDecision, bool> expected)
    {
        for (var step = 0; step < 100; step++)
        {
            if (Prompt(game) is { } prompt)
            {
                Require(expected(prompt), $"Unexpected option in the Yuanmo range fixture: {prompt.Prompt}.");
                return;
            }
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Yuanmo did not reach its expected decision.");
    }

    private static void Answer(GameEngine game, Func<PromptChoice, bool> matches)
    {
        var prompt = Prompt(game)!;
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.Single(matches).Id, game.Revision));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var replayed = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(replayed.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(replayed.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the physical move, original Draw request and private issuer and recipient views.");
        return replayed;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-yuanmo", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Elite, Mobile);
            var bow = EquipmentCatalog.Get(CardKind.QilinBow);
            builder.AddCard(new("classic:qilin-bow", bow.DisplayName, "装备牌", bow.Description, bow.Kind));
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"yuanmo-reward-watch","window":"nativeDrawStarting","subject":"owner","optional":false,
                   "isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"seen",
                    "options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Watch] = new { name = "远谟摸牌观察", description = "在收到实际摸牌请求时暂停。",
                            optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    }
                }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Peer, "远谟同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "远谟固定实体牌堆", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 30).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "势杨弘覆盖差异", 8, 8, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Elite, Mobile, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 7 }));
        }
    }
}
