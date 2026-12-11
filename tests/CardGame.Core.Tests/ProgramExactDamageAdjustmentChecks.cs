using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class ProgramExactDamageAdjustmentChecks
{
    public static void PendingAmountAndReplacementValidateTogether()
    {
        const string increase = """{"op":"adjustCurrentDamage","target":"owner","amountExpr":["windowAmount"]}""";
        const string replace = """{"op":"loseOwnerSkillsAndGrant","target":"owner","skillIds":["fixture:source"],"sourceBind":"fixture:locked"}""";
        static SkillProgramCatalog Load(string effects) => SkillProgramCatalog.LoadCurrent(
            $$$"""
            {"skills":[{"id":"fixture:source","revision":1,"triggers":[{
              "id":"change","window":"beforeDamageApplied","subject":"any","optional":true,
              "condition":{"kind":"damageSourceIsOwner"},"effects":[{{{effects}}}]}]}]}
            """,
            $$$"""
            {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
              "fixture:source":{"name":"Source","description":"Adjust the current damage."}
            }}
            """);
        static void Reject(string effects, string reason)
        {
            try { Load(effects); }
            catch (InvalidOperationException error) when (error.Message.Contains(reason, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException($"Expected {reason} for {effects}.");
        }
        var scaled = Load($"{increase},{replace}").Programs["fixture:source"];
        var fixedDelta = Load("""{"op":"adjustCurrentDamage","target":"owner","amount":1},""" + replace);
        Require(scaled.GameplayHash != fixedDelta.Programs["fixture:source"].GameplayHash,
            "The pending amount must fingerprint differently from a constant increment.");
        Reject("""{"op":"adjustCurrentDamage","target":"owner","amountExpr":["lostHp","owner"]}""", "only the pending windowAmount");
        Reject("""{"op":"adjustCurrentDamage","target":"owner","amount":1,"amountExpr":["windowAmount"]}""", "mutually exclusive");
        Reject(replace, "after an unconditional adjustment");
        Reject($"{increase},{replace}," + """{"op":"draw","target":"owner","amount":1}""", "must terminate");
        Reject($"{increase},{replace.Replace("fixture:locked", "fixture:source")}", "distinct skill");
    }

    private const string Adjust = "fixture:exact-damage-adjust", Watch = "fixture:exact-damage-draw-watch";
    private const string Binding = "adjust-attempt", Award = "skill-program.fixture:exact-damage-adjust.Draw";
    private const string Driver = "fixture:exact-damage-source-less", ReceiveDamage = "receive-damage";
    private const string Mode = "identity:classic-exact-damage-adjust", Deck = "fixture:exact-damage-deck";
    private const int Owner = 0, Source = 1, Target = 2, OtherTarget = 3;
    private static readonly string[] Generals = ["fixture:damage-editor", "fixture:damage-source", "fixture:damage-target", "fixture:damage-peer"];

    public static void SignedAdjustmentKeepsExactDuelAndAwardAcrossColdReplay()
    {
        var stock = StartingStock();
        var opening = Start(stock).Game.CreateSnapshot(Source).Players[Source].Hand;
        var duels = opening.Select(card => card.Id).ToArray();
        foreach (var card in duels)
            stock[card - 1] = new("standard:duel", Suit.Club, 1);
        var (game, registry) = Start(stock);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, IsSourcePlay);

        Verify(duels[0], Target, "reduce", expectedDamage: 0, recipient: Source, count: 2, expectedOptions: ["add", "reduce"]);
        Decline(duels[1], Target);
        Verify(duels[2], OtherTarget, "add", expectedDamage: 2, recipient: OtherTarget, count: 1, expectedOptions: ["add", "reduce"]);
        Verify(duels[3], Target, "add", expectedDamage: 2, recipient: Target, count: 1, expectedOptions: ["add"]);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (CardUseFrame Use, BeforeDamageProgramWindowFrame Damage) OpenDuel(int card, int target)
        {
            var hp = game.CreateSnapshot(target).Players[target].Hp;
            var legal = game.GetLegalActions(Source).Single(action => action is { Kind: LegalActionKind.Duel, ConversionSource: null } &&
                action.CardId == card && action.TargetSeats.SequenceEqual([target]));
            Accept(game, new PlayCardCommand(Source, card, legal.TargetSeats, game.Revision, P(game)!.PromptId, legal.PlayedCardKind));
            Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Adjust });
            var use = game.ResolutionStack.OfType<CardUseFrame>().Single(item => item.CardId == card);
            var damage = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single();
            Require(damage is { Amount: 1, SourceSeat: Source, Prevented: false } && damage.TargetSeat == target &&
                damage.ParentFrameId == use.Id && game.CreateSnapshot(target).Players[target].Hp == hp,
                "A third player receives the optional adjustment on the exact physical Duel before its original one damage commits.");
            return (use, damage);
        }

        void Decline(int card, int target)
        {
            var hp = game.CreateSnapshot(target).Players[target].Hp;
            var awards = game.CardMovements.Count(move => move.Reason.Value == Award);
            var (use, _) = OpenDuel(card, target);
            game = Cold(game, registry);
            Skip(game);
            Reach(game, IsSourcePlay);
            Require(Facts<DamageAppliedEvent>(game).Single(item => item.SourceCardUseResolutionId == use.Id) is { Amount: 1, SourceSeat: Source } damage &&
                damage.TargetSeat == target && game.CreateSnapshot(target).Players[target].Hp == hp - 1 &&
                game.CardMovements.Count(move => move.Reason.Value == Award) == awards &&
                Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == use.Id && item.CardId == card) == 1,
                "Declining the repeated target's optional offer applies the original damage without paying an award or committing a signed option.");
        }

        void Verify(int card, int target, string direction, int expectedDamage, int recipient, int count, IReadOnlyList<string> expectedOptions)
        {
            var hp = game.CreateSnapshot(target).Players[target].Hp;
            var movementCount = game.CardMovements.Count;
            var beforeDrawFacts = Facts<CardsDrawnEvent>(game).Count();
            var expectedAward = game.CreateCardZoneDiagnostics().Where(entity => entity.Location == CardLocation.DrawPile)
                .OrderByDescending(entity => entity.ZoneIndex).Take(count).Select(entity => entity.CardId).ToArray();
            var (use, pendingDamage) = OpenDuel(card, target);
            Activate(game);
            Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Adjust } &&
                prompt.Choices.Any(choice => choice.Parameters.ContainsKey("option-id")));
            var choices = game.CreateSnapshot(Owner).PendingDecision!;
            var binding = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Adjust);
            Require(choices.IsPrivate && choices.Choices.Select(Option).Order().SequenceEqual(expectedOptions) &&
                binding is { TriggerId: Binding, WindowContext: { Window: SkillProgramTriggerWindow.BeforeDamageApplied, SourceSeat: Source } context } &&
                context.TargetSeat == target && context.ParentFrameId == pendingDamage.Id,
                "Each target starts with both signed options and can only take the other option after its previous committed choice, even across a decline or another target's choice.");
            game = Cold(game, registry);
            if (expectedOptions.Count == 1)
            {
                var revision = game.Revision;
                var repeatedOption = new ChoiceId($"program-option.frame-{binding.Id}.direction.reduce");
                var rejected = game.Submit(new AnswerPromptCommand(Owner, choices.PromptId, repeatedOption, revision));
                Require(!rejected.Accepted && game.Revision == revision && P(game)?.PromptId == choices.PromptId,
                    "A submitted copy of the previous branch is rejected without consuming the current prompt.");
            }
            var option = choices.Choices.Single(choice => Option(choice) == direction);
            Accept(game, new AnswerPromptCommand(Owner, choices.PromptId, option.Id, game.Revision));
            Reach(game, prompt => prompt.PlayerSeat == recipient && prompt.SkillPrompt?.SkillId == Watch);

            var paid = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single(item => item.Id == pendingDamage.Id);
            var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(item =>
                item.Batch.Movements.Any(move => move.Reason.Value == Award));
            var award = game.CardMovements.Skip(movementCount).Where(move => move.Reason.Value == Award).ToArray();
            Require(paid.Amount == expectedDamage && paid.Prevented == (expectedDamage == 0) && paid.ParentFrameId == use.Id &&
                child.Batch.ParentFrameId == binding.Id && award.Select(move => move.CardId).SequenceEqual(expectedAward) &&
                award.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(recipient)) &&
                Facts<CardsDrawnEvent>(game).Skip(beforeDrawFacts).SequenceEqual([new(recipient, count)]),
                "The signed amount is already frozen while the exact awarded physical draw owns a live movement observer.");
            Require(!Facts<DamageAppliedEvent>(game).Any(item => item.SourceCardUseResolutionId == use.Id) &&
                game.CreateSnapshot(target).Players[target].Hp == hp,
                "The awarded draw's child settles before the adjusted damage can change HP.");

            game = Cold(game, registry);
            Require(game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single(item => item.Id == paid.Id).Amount == expectedDamage &&
                game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(item => item.Id == child.Id && item.Batch.ParentFrameId == binding.Id),
                "Cold restore preserves the adjusted damage and its already-paid child without starting either again.");
            Answer(game, choice => Option(choice) == "continue");
            Reach(game, IsSourcePlay);
            var applied = Facts<DamageAppliedEvent>(game).Where(item => item.SourceCardUseResolutionId == use.Id).ToArray();
            Require(expectedDamage == 0 ? applied.Length == 0 : applied is [{ Amount: 2, SourceSeat: Source } damage] && damage.TargetSeat == target,
                "Reducing one to zero prevents the Duel damage, while adding one applies exactly two on the same Duel.");
            Require(game.CreateSnapshot(target).Players[target].Hp == hp - expectedDamage &&
                game.CardMovements.Skip(movementCount).Where(move => move.Reason.Value == Award).SequenceEqual(award) &&
                Facts<ProgramBindingResolvedEvent>(game).Count(item => item.FrameId == binding.Id && item.SkillId == Adjust && item.Completed) == 1 &&
                Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == use.Id && item.CardId == card) == 1,
                "The resumed observer returns to the original binding and Duel exactly once, including when damage is fully prevented.");
        }
    }

    public static void SourceLessAdjustmentSkipsOnlyMissingSourceAwardCold()
    {
        var (game, registry) = Start(StartingStock());
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, IsSourcePlay);
        Accept(game, new EndPlayPhaseCommand(Source, game.Revision, P(game)!.PromptId));
        Reach(game, IsTargetPlay);
        var before = game.CardMovements.Count;
        var hp = game.CreateSnapshot(Target).Players[Target].Hp;
        Accept(game, new UseProgramSkillCommand(Target, Driver, ReceiveDamage, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Adjust });
        var driver = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Driver);
        var damageWindow = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single();
        Require(driver.AttackAttempt is { SourceLess: true, TargetSeat: Target, DamageAmount: 1 } &&
            damageWindow is { Amount: 1, TargetSeat: Target, Prevented: false } && damageWindow.ParentFrameId == driver.Id,
            "The target's public command creates a real, source-less damage attempt before the third seat chooses an adjustment.");

        var declined = Cold(game, registry);
        Skip(declined);
        Reach(declined, IsTargetPlay);
        Require(Facts<DamageAppliedEvent>(declined).Single() is { SourceLess: true, TargetSeat: Target, Amount: 1 } &&
            declined.CreateSnapshot(Target).Players[Target].Hp == hp - 1 &&
            declined.CardMovements.Count == before && IsDriverComplete(declined),
            "Declining from cold applies the genuine source-less damage once and returns the original activation without a draw.");

        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Adjust } &&
            prompt.Choices.Any(choice => Option(choice) == "reduce"));
        var binding = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Adjust);
        Require(binding.WindowContext is { Window: SkillProgramTriggerWindow.BeforeDamageApplied, SourceSeat: null, TargetSeat: Target } context &&
            context.ParentFrameId == damageWindow.Id,
            "The accepted adjustment has a null source participant even though the live damage has an internal seat placeholder.");
        game = Cold(game, registry);
        Answer(game, choice => Option(choice) == "reduce");
        Reach(game, IsTargetPlay);
        Require(Facts<ProgramDamageReducedEvent>(game).Single() is { SkillId: Adjust, TargetSeat: Target, AmountBefore: 1, AmountAfter: 0 } reduction &&
            reduction.FrameId == binding.Id && !Facts<DamageAppliedEvent>(game).Any() &&
            game.CreateSnapshot(Target).Players[Target].Hp == hp,
            "The cold answered adjustment reduces the exact source-less attempt to zero without applying HP damage.");
        Require(game.CardMovements.Count == before && !Facts<CardsDrawnEvent>(game).Any() &&
            Facts<ProgramBindingResolvedEvent>(game).Count(item => item.FrameId == binding.Id && item.SkillId == Adjust && item.Activated && item.Completed) == 1 &&
            IsDriverComplete(game),
            "Only the source-directed draw is skipped, while the adjusted binding and its native caller finish exactly once.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        bool IsDriverComplete(GameEngine state) => Facts<ProgramSkillResolvedEvent>(state).Count(item =>
            item.FrameId == driver.Id && item.SkillId == Driver && item.ActivationId == ReceiveDamage && item.Completed) == 1;
    }

    public static void AiReducesOwnDamageThenDeclinesRememberedIncrease()
    {
        const int human = 0;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(StartingStock()));
        var setup = new ShanheBattleSetup(7, 1, "exact-damage-ai", Generals[Source], 4, 0, 0, 0, 0, [],
            [new(CardKind.Duel, Suit.Spade, 1), new(CardKind.Duel, Suit.Club, 1)], [],
            [new(Generals[Owner], Hp: 2) { StartingHand = [] }, new(Generals[Target], Hp: 4) { StartingHand = [] }],
            [new(Generals[OtherTarget], Hp: 4) { StartingHand = [] }], new string('d', 64));
        var defender = setup.AllyRoster.Count + 1;
        var game = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4,
            HumanSeat = human, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, AiPolicyVersion = AiDecisionPolicy.CurrentVersion }, registry);
        Accept(game, new StartGameCommand());
        Settle(game);
        var duels = game.CreateSnapshot(human).Players[human].Hand.Where(card => card.Kind == CardKind.Duel).Select(card => card.Id).ToArray();
        Require(duels.Length == 2 && game.CreateSnapshot(human).Players[defender].Hp == 2,
            $"The fixed matchup needs two Duels and a two-HP AI defender. Actual Duels: {duels.Length}, HP: {game.CreateSnapshot(human).Players[defender].Hp}.");
        var firstAward = game.CreateCardZoneDiagnostics().Where(card => card.Location == CardLocation.DrawPile)
            .OrderByDescending(card => card.ZoneIndex).Take(2).Select(card => card.CardId).ToArray();
        PlayDuel(duels[0]);
        Reach(game, prompt => prompt.PlayerSeat == human && (prompt.Kind == DecisionKind.PlayCard || prompt.SkillPrompt?.SkillId == Watch));
        Require(P(game)?.SkillPrompt?.SkillId == Watch, "The first AI choice must pay the source's real draw before the Duel finishes.");
        var chosen = Facts<ProgramOptionChosenEvent>(game).Single(item => item.SkillId == Adjust && item.ResultBind == "direction");
        Require(chosen.OptionId == "reduce" && chosen.OwnerSeat == defender && chosen.ChooserSeat == defender &&
            Facts<ProgramDamageReducedEvent>(game).Single() is { AmountBefore: 1, AmountAfter: 0 } reduction &&
            reduction.TargetSeat == defender && reduction.FrameId == chosen.FrameId &&
            Facts<CardsDrawnEvent>(game).SequenceEqual([new(human, 2)]) &&
            game.CardMovements.Where(move => move.Reason.Value == Award && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(human)).Select(move => move.CardId).SequenceEqual(firstAward),
            "The defending AI chose the beneficial reduction and paid the original two physical cards to the other seat.");
        Answer(game, choice => Option(choice) == "continue");
        Settle(game);
        Require(!Facts<DamageAppliedEvent>(game).Any() && game.CreateSnapshot(human).Players[defender].Hp == 2,
            "The reduced Duel finishes at zero without reducing the AI's HP.");

        PlayDuel(duels[1]);
        Settle(game);
        var secondUse = Facts<CardUseFinishedEvent>(game).Single(item => item.CardId == duels[1]);
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: human, Amount: 1, RemainingHp: 1 } damage &&
            damage.TargetSeat == defender && damage.SourceCardUseResolutionId == secondUse.ResolutionId &&
            Facts<ProgramOptionChosenEvent>(game).Count(item => item.SkillId == Adjust && item.ResultBind == "direction") == 1 &&
            game.CardMovements.Count(move => move.Reason.Value == Award) == 2,
            "With the previous reduction remembered, the second Duel applies only its original damage and pays no second award.");
        Require(Facts<ProgramBindingResolvedEvent>(game).Count(item => item.SkillId == Adjust && item.BindingId == Binding &&
                item.OwnerSeat == defender && !item.Activated) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.CardId == duels[0]) == 1,
            "The AI declined the second optional offer and each original paid Duel finished once.");
        var skillName = registry.GetSkill(Adjust).Name;
        var activate = $"发动【{skillName}】";
        var decline = $"跳过【{skillName}】";
        Require(game.AiThoughts.Where(thought => thought.ActorSeat == defender &&
                thought.Candidates.Any(candidate => candidate.Action.Description == activate))
                .Select(thought => thought.Decision).SequenceEqual([activate, decline]),
            "The two real AI decisions were to activate while reduction was available and to decline the forced increase.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void PlayDuel(int card)
        {
            var action = game.GetLegalActions(human).Single(item => item.Kind == LegalActionKind.Duel &&
                item.CardId == card && item.TargetSeats.SequenceEqual([defender]));
            Accept(game, new PlayCardCommand(human, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        }
    }

    private static bool IsSourcePlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Source };
    private static bool IsTargetPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target };
    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static ContentDeckPhysicalCard[] StartingStock() => Enumerable.Range(0, 24)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replayed)
    {
        Require(replayed.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
            "Replay preserves the movement journal and every seat's observable state.");
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-exact-damage-adjust", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var rules = $$$"""
            {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[
              {"id":"{{{Adjust}}}","revision":1,"triggers":[{
                "id":"{{{Binding}}}","window":"beforeDamageApplied","subject":"any","optional":true,"effects":[
                  {"op":"chooseOption","target":"owner","resultBind":"direction","rememberFor":{"kind":"eventTarget"},"options":[{"id":"reduce"},{"id":"add"}]},
                  {"op":"adjustCurrentDamage","target":"owner","amount":-1,"condition":{"kind":"choiceIs","sourceBind":"direction","optionId":"reduce"}},
                  {"op":"adjustCurrentDamage","target":"owner","amount":1,"condition":{"kind":"choiceIs","sourceBind":"direction","optionId":"add"}},
                  {"op":"draw","target":"owner","targetRef":{"kind":"eventSource"},"amount":2,"awaitMovementTriggers":true,
                    "condition":{"kind":"all","children":[{"kind":"choiceIs","sourceBind":"direction","optionId":"reduce"},{"kind":"eventSourceExists"}]}},
                  {"op":"draw","target":"owner","targetRef":{"kind":"eventTarget"},"amount":1,"awaitMovementTriggers":true,
                    "condition":{"kind":"choiceIs","sourceBind":"direction","optionId":"add"}}
                ]}]},
              {"id":"{{{Driver}}}","revision":1,"activations":[{
                "id":"{{{ReceiveDamage}}}","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                "targetKind":"anyLiving","usesPerTurn":1,"effects":[{"op":"receiveOwnerDamage","target":"owner","amount":1}]
              }]},
              {"id":"{{{Watch}}}","revision":1,"triggers":[{
                "id":"paid-award","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch",
                "movementReasons":["{{{Award}}}"],"usageScope":"game","usageLimit":1,"optional":false,
                "effects":[{"op":"chooseOption","target":"owner","resultBind":"acknowledge","options":[{"id":"continue"}]}]
              }]}
            ]}
            """;
            var presentation = $$$"""
            {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
              "{{{Adjust}}}":{"name":"伤害调整","description":"测试伤害尝试的正负调整。","optionLabels":{"reduce":"减少","add":"增加"}},
              "{{{Driver}}}":{"name":"无来源伤害","description":"测试通过主动技能承受真实的无来源伤害。"},
              "{{{Watch}}}":{"name":"摸牌观察","description":"测试已支付的摸牌子窗口。","optionLabels":{"continue":"继续"}}
            }}
            """;
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, id, id) { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(Generals[Owner], "调整者", "", Adjust, "qun", 4));
            builder.AddGeneral(new(Generals[Source], "伤害来源", "", Watch, "shu", 4));
            builder.AddGeneral(new(Generals[Target], "伤害目标", "", Watch, "wei", 4, [Driver]));
            builder.AddGeneral(new(Generals[OtherTarget], "另一名目标", "", Watch, "qun", 4));
            builder.AddDeck(new(Deck, "伤害调整牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "伤害调整回归", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "伤害调整 AI 回归", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: Generals, ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
