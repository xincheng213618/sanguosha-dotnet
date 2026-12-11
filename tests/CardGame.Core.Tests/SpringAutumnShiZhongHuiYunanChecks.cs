using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class SpringAutumnShiZhongHuiYunanChecks
{
    private const string Hero = "card:spring-autumn-shi-zhong-hui";
    private const string Yunan = "card:spring-autumn-shi-yunan";
    private const string Kechang = "card:spring-autumn-shi-kechang";
    private const string UpgradedKechang = "card:spring-autumn-shi-kechang-upgraded";
    private const string Driver = "fixture:spring-autumn-yunan-driver";
    private const string Mode = "identity:classic-fixture-spring-autumn-yunan";
    private const string Deck = "fixture:spring-autumn-yunan-deck";
    private const int Owner = 0;
    private static readonly string[] Generals = [Hero, "fixture:yunan-first", "fixture:yunan-second",
        "fixture:yunan-third", "fixture:yunan-fourth", "fixture:yunan-fifth"];

    internal static void ActualDamageAwakensAndUsesTheCorrectKechangCold()
    {
        CheckKechang(Role.Lord, UpgradedKechang, level: 2);
        CheckKechang(Role.Rebel, Kechang, level: 1);
    }

    private static void CheckKechang(Role role, string acquired, int level)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 7), 48).ToArray();
        var (probe, _) = Start(role, stock);
        var slash = View(probe, Owner).Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 3);
        var (game, registry) = Start(role, stock);
        var before = View(game, Owner);
        Require(before.GeneralId == Hero && before.Role == role && registry.Generals[Hero].FactionId == "wei",
            "The identity setup selected the exact Wei edition and intended role.");
        Require(before.Hand.Any(card => card.Id == slash && card.Kind == CardKind.Slash),
            "The selected seed placed the physical Slash in Zhong Hui's opening hand.");
        Require(HasSkill(before, Kechang) == (role == Role.Lord) && !HasSkill(before, UpgradedKechang),
            "Only the actual Lord has printed Kechang enabled before awakening.");

        var candidates = Enumerable.Range(1, game.PlayerCount - 1)
            .Where(seat => role == Role.Lord ? View(game, seat).Role == Role.Rebel : View(game, seat).Role != Role.Lord)
            .ToArray();
        var first = candidates[0];
        var second = candidates[1];
        UseHealth(game, "damage", first);
        var priorDeath = Facts<ShiZhHuiDeathRecordedEvent>(game).Single();
        Require(priorDeath.VictimSeat == first && Facts<PlayerDiedEvent>(game).Single() is
            { VictimSeat: var victim, KillerSeat: Owner } && victim == first &&
            !Facts<ShiZhHuiYunanAwakenedEvent>(game).Any(),
            "A first real death provides the round fact and the earlier dying by itself does not awaken.");

        if (role != Role.Lord)
        {
            var lossVictim = candidates[2];
            UseHealth(game, "loss", lossVictim);
            Require(Facts<ProgramSkillHpLostEvent>(game).Any(item => item.TargetSeat == lossVictim && item.RemainingHp == 0) &&
                !Facts<ShiZhHuiYunanAwakenedEvent>(game).Any(),
                "Pure health loss does not awaken Yunan even if another death is already recorded this round.");
        }

        UseHealth(game, "damage", second);
        var awakening = Facts<ShiZhHuiYunanAwakenedEvent>(game).Single();
        var after = View(game, Owner);
        Require(awakening is { Source: { SkillId: Yunan, OwnerSeat: Owner }, VictimSeat: var target, FactionId: "qun" } &&
            target == second && awakening.Level == level &&
            Facts<ShiZhHuiDeathRecordedEvent>(game).All(death => death.RoundNumber == priorDeath.RoundNumber) &&
            Facts<NativeEffectiveFactionChangedEvent>(game).Any(change => change is
                { TargetSeat: Owner, PreviousFactionId: "wei", CurrentFactionId: "qun", Source.SkillId: Yunan }) &&
            after.FactionId == "qun" && HasSkill(after, acquired) &&
            !HasSkill(after, role == Role.Lord ? Kechang : UpgradedKechang),
            "Damage-caused dying after a same-round death awakens, changes faction and grants the correct exact Kechang skill.");

        var cold = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, cold);
        game = cold;
        var slashTargets = game.GetLegalActions(Owner).Where(action => action.CardId == slash &&
                action.Kind == LegalActionKind.Slash && action.TargetSeats.Count == 1)
            .Select(action => action.TargetSeats.Single()).ToHashSet();
        var livingPeers = Enumerable.Range(1, game.PlayerCount - 1).Where(seat => View(game, seat).IsAlive);
        Require(slashTargets.SetEquals(livingPeers),
            "Kechang removes Slash distance once its owner actually becomes a Qun character.");
        var recipient = slashTargets.OrderByDescending(seat => game.GetCombatDistance(Owner, seat)).ThenBy(seat => seat).First();
        if (role == Role.Lord)
            Require(game.GetCombatDistance(Owner, recipient) > 1, "The upgraded Slash exercises the real distance waiver.");
        var dodge = View(game, recipient).Hand.First(card => card.Kind == CardKind.Dodge).Id;
        var eventStart = game.Events.Count;
        Accept(game, new PlayCardCommand(Owner, slash, [recipient], game.Revision, Prompt(game)!.PromptId, CardKind.Slash));
        AdvanceTo(game, () => game.State.Status == EngineStatus.Completed ||
            Prompt(game) is { Kind: DecisionKind.RespondDodge or DecisionKind.PlayCard });
        if (role == Role.Lord)
        {
            Require(Prompt(game) is not { Kind: DecisionKind.RespondDodge } &&
                game.Events.Skip(eventStart).Select(item => item.Payload).OfType<DamageAppliedEvent>()
                    .Any(damage => damage.SourceSeat == Owner && damage.TargetSeat == recipient),
                "The upgraded Kechang's ordinary Slash reaches damage although the target has a physical Dodge.");
        }
        else
        {
            Require(Prompt(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: var responder } && responder == recipient,
                "Ordinary Kechang leaves the same native Slash open to an actual Dodge response.");
            var response = Prompt(game)!;
            var choice = response.Choices.Single(choice => choice.Cards.SequenceEqual([dodge]));
            Accept(game, new AnswerPromptCommand(recipient, response.PromptId, choice.Id, game.Revision));
            AdvanceTo(game, () => Prompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
            Require(game.Events.Skip(eventStart).Select(item => item.Payload).OfType<CardRespondedEvent>().Any(answer =>
                answer.CardId == dodge && answer.ResponderSeat == recipient && answer.EffectiveCardKind == CardKind.Dodge),
                "The target pays its real Dodge under ordinary Kechang.");
        }
        Require(Facts<ShiZhHuiYunanAwakenedEvent>(game).SequenceEqual([awakening]),
            "Subsequent physical Slash effects do not repeat the already completed awakening.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void UseHealth(GameEngine game, string action, int target)
    {
        Accept(game, new UseProgramSkillCommand(Owner, Driver, action, [], [target], game.Revision, Prompt(game)!.PromptId));
        AdvanceTo(game, () => Prompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(Role role, ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 317, PlayerCount = Generals.Length, HumanSeat = Owner,
            HumanSeats = Enumerable.Range(0, Generals.Length).ToArray(),
            HumanRole = role, ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        AdvanceTo(game, () => Prompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner }, finishSetup: true);
        return (game, registry);
    }

    private static void AdvanceTo(GameEngine game, Func<bool> finished, bool finishSetup = false)
    {
        for (var step = 0; step < 120; step++)
        {
            if (finished()) return;
            var prompt = Prompt(game);
            if (finishSetup && prompt is { Kind: DecisionKind.SelectGeneral })
                Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
            else if (finishSetup && prompt is { Kind: DecisionKind.PlayCard })
                Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
            else
                Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The Yunan fixture did not reach the required public decision.");
    }

    private static PendingDecision? Prompt(GameEngine game) => game.PendingDecision ??
        Enumerable.Range(0, game.PlayerCount).Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(item => item is not null);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static bool HasSkill(PlayerSnapshot player, string skill) => player.Skills!.Any(item => item.ContentId == skill);
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Facts<ShiZhHuiYunanAwakenedEvent>(game).SequenceEqual(Facts<ShiZhHuiYunanAwakenedEvent>(copy)) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold restore and replay preserve the acquired skill, physical operations and each seat's visible state.");

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-spring-autumn-yunan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var program = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"damage","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":1}]},
                  {"id":"loss","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                   "effects":[{"op":"loseHp","target":"selectedTarget","amount":1}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Driver] = new { name = "实际扣减", description = "造成1点伤害，或令目标失去1点体力。" } } }));
            builder.AddSkill(new(Driver, "实际扣减", "造成1点伤害，或令目标失去1点体力。")
                { Program = program.Programs[Driver], ProgramPresentation = program.Presentations[Driver] });
            CharacterFixtureContent.Register(new AddDriverBuilder(builder), Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "supporter", "standard:none", "wei", 4) { InitialHp = 1 });
            builder.AddDeck(new(Deck, "迂难定向牌堆", 2, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "迂难实战回归", Generals.Length, Generals.Length, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 2, [nameof(Role.Rebel)] = 3
            }, Deck, GeneralCandidateCount: Generals.Length, GeneralPoolIds: Generals));
        }
    }

    private sealed class AddDriverBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) =>
            builder.AddGeneral(general with { AdditionalSkillIds = [..general.AdditionalSkillIds!, Driver] });
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
