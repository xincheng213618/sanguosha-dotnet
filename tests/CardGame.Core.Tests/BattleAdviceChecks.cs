using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Presentation;

internal static class BattleAdviceChecks
{
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private enum Placement { Zhijian, Jieyin }

    public static void EquipmentPlacement()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new StandardActiveSkillExpansionPackage(true),
            new StandardRescueSkillExpansionPackage(), new StandardClassicGeneralPackage(), new Fixture());
        foreach (var branch in Enum.GetValues<Placement>())
        {
            var game = Create(registry, branch);
            var skill = Skill(branch);
            var action = game.GetHumanLegalActions().Single(candidate =>
                candidate.ProgramSkillId == skill && candidate.ProgramActivationId == "place-equipment");
            var adviceView = game.CreateSnapshot(0);
            var human = adviceView.Players[0];
            var limited = adviceView.Players.Single(player => Capacity(player, EquipmentSlot.Armor) == 0).Seat;
            var normal = adviceView.Players.First(player => player.Seat != 0 && player.Seat != limited).Seat;
            var armorId = human.Hand.First(card => card.Kind == CardKind.BaguaFormation).Id;
            var weaponId = human.Hand.First(card => card.Kind == CardKind.Crossbow).Id;
            var before = game.CreateCheckpoint();
            var unchanged = Boundary(game);
            var advice = PlayAdvisor.Recommend(adviceView, [action], []);
            var adviceCard = human.Hand.Where(card => card.Kind == CardKind.BaguaFormation).MinBy(card => card.Id)!;
            var adviceSuit = adviceCard.Suit switch { Suit.Spade => "♠", Suit.Heart => "♥", Suit.Club => "♣", _ => "♦" };
            Assert(advice is not null && advice.Revision == adviceView.Revision && advice.Action == action.Description &&
                advice.Selection.Contains($"【{adviceCard.DisplayName}】{adviceSuit}{adviceCard.RankText}", StringComparison.Ordinal) &&
                advice.Selection.Contains($"{normal + 1:00} {adviceView.Players[normal].GeneralName}", StringComparison.Ordinal) &&
                !advice.Selection.Contains($"{limited + 1:00} {adviceView.Players[limited].GeneralName}", StringComparison.Ordinal) && Boundary(game) == unchanged,
                "Formal equipment-placement advice must pair the cheapest actual armor with the known legal normal recipient and leave the live native game unchanged.");
            try
            {
                PlayAdvisor.Recommend(game.CreateSnapshot(0, true), [action], []);
                throw new InvalidOperationException("Advice must reject a trusted snapshot.");
            }
            catch (ArgumentException ex) when (ex.ParamName == "view") { }
            var rotated = adviceView with
            {
                TableOrder = [normal, .. adviceView.Players.Select(p => p.Seat).Where(seat => seat != normal)],
                Players = adviceView.Players.Select(p => p.Seat == normal ? p with
                {
                    IsGeneralPublic = false, GeneralName = "private-primary",
                    IsSecondaryGeneralPublic = true, SecondaryGeneralName = "公开副将"
                } : p).ToArray()
            };
            var rotatedAdvice = PlayAdvisor.Recommend(rotated, [action], []);
            Assert(rotatedAdvice is not null && rotatedAdvice.Selection.Contains("01 公开副将", StringComparison.Ordinal) &&
                !rotatedAdvice.Selection.Contains("private-primary", StringComparison.Ordinal),
                "Advice must use the displayed number and only the publicly revealed general slot.");
            var adviceGame = GameReplay.Restore(before, registry);
            Assert(adviceGame.Submit(Command(adviceGame, branch, adviceCard.Id, normal)).Accepted,
                "The exact fee and recipient described by placement advice must form one native accepted skill activation.");
            Assert(action.MinCardCount == 1 && action.MaxCardCount == 1 && action.MinTargetCount == 1 &&
                action.MaxTargetCount == 1 && action.SelectableCardIds.Contains(armorId) && action.SelectableCardIds.Contains(weaponId) &&
                action.SelectableTargetSeats.Contains(limited) && action.SelectableTargetSeats.Contains(normal) &&
                !action.SelectableTargetSeats.Contains(0),
                "Both real equipment entities and both recipients must independently belong to the native placement union, with no self target.");
            Assert(action.SelectableCardTargets is { } associations &&
                associations.Contains(new(weaponId, limited)) && associations.Contains(new(armorId, normal)) &&
                !associations.Contains(new(armorId, limited)) &&
                associations.All(pair => action.SelectableCardIds.Contains(pair.CardId) &&
                    action.SelectableTargetSeats.Contains(pair.TargetSeat)) &&
                associations is ICollection<ActiveSkillCardTarget> { IsReadOnly: true },
                "The published placement must freeze its exact weapon/limited and armor/normal associations while excluding the native rejected pair.");
            var rejected = GameReplay.Restore(before, registry);
            var invalid = rejected.Submit(Command(rejected, branch, armorId, limited));
            Assert(!invalid.Accepted && invalid.Error is { Code: CommandErrorCode.InvalidCard } error &&
                error.Message.Contains("equipment", StringComparison.OrdinalIgnoreCase) && Boundary(rejected) == unchanged,
                "The exact native armor/zero-armor-slot pair must fail before commands, movements, events or safe views change.");
        }
    }

    private static GameEngine Create(ContentRegistry registry, Placement branch)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = 0, HumanRole = Role.Lord, ModeId = Fixture.Mode(branch),
            UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false, MaxTurns = 3
        }, registry);
        Accept(game, new StartGameCommand());
        Assert(game.PendingDecision is { Kind: DecisionKind.SelectGeneral, PlayerSeat: 0 },
            "The placement fixture must begin through native general selection.");
        Accept(game, new SelectGeneralCommand(0, Fixture.Owner(branch), game.Revision, game.PendingDecision!.PromptId));
        for (var step = 0; step < 40 && game.CreateSnapshot(0).PendingDecision?.Kind != DecisionKind.PlayCard; step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        var view = game.CreateSnapshot(0);
        var limited = view.Players.Single(player => Capacity(player, EquipmentSlot.Armor) == 0);
        Assert(view.PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } && view.Players[0].Hand.Count == 10 &&
            view.Players[0].Hand.Count(card => card.Kind == CardKind.BaguaFormation) >= 4 &&
            view.Players[0].Hand.Count(card => card.Kind == CardKind.Crossbow) >= 4 && !limited.IsEquipmentAreaAbolished &&
            Capacity(limited, EquipmentSlot.Weapon) == 1 &&
            view.Players.Where(player => player.Seat != 0 && player.Seat != limited.Seat).All(player => Capacity(player, EquipmentSlot.Armor) == 1) &&
            game.Events.Select(item => item.Payload).OfType<EquipmentSlotCapacityChangedEvent>()
                .Count(item => item.Seat == limited.Seat && item.Slot == EquipmentSlot.Armor && item.Capacity == 0) == 1 &&
            view.Players.Skip(1).All(player => registry.Generals[player.GeneralId].Gender == GeneralGender.Male) &&
            (branch != Placement.Jieyin || registry.Generals[view.Players[0].GeneralId].Gender == GeneralGender.Female &&
                registry.Generals["boundary:sun-shangxiang"].Gender == GeneralGender.Female),
            "The native ten-of-twelve deal and real startup slot instruction must prepare two payable equipment types, exactly one partial recipient and an unchanged female Jieyin owner.");
        foreach (var seat in Enumerable.Range(0, 4))
            Assert(Capacity(game.CreateSnapshot(seat).Players[limited.Seat], EquipmentSlot.Armor) == 0,
                "Every player-safe view must expose the actual partial equipment-slot state.");
        return game;
    }

    private static string Skill(Placement branch) => branch == Placement.Zhijian ? "boundary:zhijian" : "boundary:jieyin-current";
    private static int Capacity(PlayerSnapshot player, EquipmentSlot slot) => player.IsEquipmentAreaAbolished ? 0 :
        player.EquipmentSlotCapacities?.GetValueOrDefault(slot, 1) ?? 1;
    private static UseProgramSkillCommand Command(GameEngine game, Placement branch, int card, int target) =>
        new(0, Skill(branch), "place-equipment", [card], [target], game.Revision, game.CreateSnapshot(0).PendingDecision!.PromptId);
    private static string Boundary(GameEngine game) => JsonSerializer.Serialize(new
    {
        game.Revision, Commands = CommandJson.Serialize(game.AcceptedCommands), Movements = game.CardMovements,
        Events = game.Events.Select(item => JsonSerializer.Serialize(item.Payload, item.Payload.GetType())).ToArray(),
        Views = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray()
    });

    private static void Accept(GameEngine game, GameCommand command)
    {
        var result = game.Submit(command);
        Assert(result.Accepted, result.Error?.Message ?? "A native card-target fixture command was rejected.");
    }

    private sealed class Fixture : IGameContentPackage
    {
        private const string Initial = "fixture:card-target-initial", Partial = "fixture:card-target-partial";
        internal static string Owner(Placement branch) => $"fixture:card-target-owner-{branch.ToString().ToLowerInvariant()}";
        internal static string Mode(Placement branch) => $"identity:classic-ui-card-target-{branch.ToString().ToLowerInvariant()}";
        public PackageManifest Manifest { get; } = new("fixture-ui-card-target", new(1, 0, 0), []);
        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.Load(JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.RulesSchemaVersion,
                skills = new object[]
                {
                    new { id = Initial, revision = 1, modifiers = new[] { new { id = "ten-real-owner-cards", query = "initialHandSize",
                        operation = "add", value = 10, priority = 0, condition = new { kind = "always" } } } },
                    new { id = Partial, revision = 1, triggers = new[] { new { id = "actual-armor-slot-zero", window = "gameStarting",
                        subject = "owner", optional = false, effects = new[] { new { op = "alterEquipmentSlots", target = "owner",
                            equipmentSlots = new[] { "armor" }, amount = 0 } } } } }
                }
            }), JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object>
                {
                    [Initial] = new { name = "固定实际起手", description = "仅持有者实际发十张实体牌" },
                    [Partial] = new { name = "实际部分装备槽", description = "原生开局仅令护甲槽容量为零" }
                } }));
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            var peers = Enumerable.Range(1, 3).Select(seat => $"fixture:card-target-{seat}").ToArray();
            foreach (var peer in peers)
                builder.AddGeneral(new(peer, "实际男性目标", "supporter", peer == peers[0] ? Partial : "standard:none", "wu", 4,
                    Gender: GeneralGender.Male));
            const string deck = "fixture:card-target-deck";
            builder.AddDeck(new(deck, "固定十二张实际装备", 0, 0, [])
            { PhysicalCards = Enumerable.Range(0, 12).Select(i => new ContentDeckPhysicalCard(
                i < 6 ? "standard:crossbow" : "standard:bagua",
                new[] { Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond }[i % 4], i + 1)).ToArray() });
            foreach (var branch in Enum.GetValues<Placement>())
            {
                builder.AddGeneral(new(Owner(branch), branch == Placement.Jieyin ? "孙尚香费用目标" : "界二张费用目标", "supporter",
                    Skill(branch), "wu", 3, [Initial],
                    branch == Placement.Jieyin ? GeneralGender.Female : GeneralGender.Male));
                builder.AddMode(new(Mode(branch), "原生装备费用目标", 4, 4, new Dictionary<string, int>
                    { [nameof(Role.Lord)] = 1, [nameof(Role.Renegade)] = 3 }, deck,
                    GeneralCandidateCount: 4, GeneralPoolIds: [Owner(branch), .. peers]));
            }
        }
    }
}
