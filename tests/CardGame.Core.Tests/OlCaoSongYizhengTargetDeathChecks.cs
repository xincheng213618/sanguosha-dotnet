using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlCaoSongYizhengTargetDeathChecks
{
    private const string CaoSong = "ol:cao-song", Yizheng = "ol:yizheng-cao-song";
    private const string Watch = "fixture:yizheng-maximum-child", Mode = "identity:classic-yizheng-target-death", Deck = "fixture:yizheng-target-death-deck";
    private static readonly string[] Generals = [CaoSong, "fixture:yizheng-donor", "fixture:yizheng-actor", "fixture:yizheng-target"];

    internal static void FirstPaidSupportReturnsWithoutChargingForDeadTargetCold()
    {
        const int first = 0, second = 1, actor = 2, target = 3;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = first, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        if (P(game)?.SkillPrompt?.SkillId == "ol:lilu")
            Skip(game);
        Grant(first);
        Grant(second);

        var play = Next(game);
        var before = game.CreateSnapshot(actor).Players;
        var grants = Facts<CaoSongYizhengGrantedEvent>().ToArray();
        Require(play is { Kind: DecisionKind.PlayCard, PlayerSeat: actor } && before[target] is { IsAlive: true, Hp: 1 } &&
            before[first].MaxHp > before[actor].MaxHp && before[second].MaxHp > before[actor].MaxHp,
            "The live one-HP target and the two strictly stronger donors must be present at the beneficiary's actual Play phase. " +
            JsonSerializer.Serialize(new { play.Kind, play.PlayerSeat, Seats = before.Select(player => new { player.Seat, player.GeneralId, player.Hp, player.MaxHp, player.IsAlive }), Grants = grants }));
        Require(grants.Length == 2 && grants.Select(fact => fact.Source.OwnerSeat).SequenceEqual([first, second]) &&
            grants.All(fact => fact.RecipientSeat == actor && fact.Source.SkillId == Yizheng) && grants[0].IssuedTurn < grants[1].IssuedTurn &&
            !Facts<CaoSongYizhengExpiredEvent>().Any(),
            "Two original native TurnEnding invocations grant the same living beneficiary separate valid support.");

        var slash = game.GetLegalActions(actor).First(action => action is { Kind: LegalActionKind.Slash, ConversionSource: null } &&
            action.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(actor, slash.CardId!.Value, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind));
        if (Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: target })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        var hold = Next(game);
        Require(hold is { PlayerSeat: first, SkillPrompt.SkillId: Watch } && hold.Choices.Any(choice => choice.Targets.SequenceEqual([target])),
            "The first donor's genuine maximum-HP change opens its private child before the original Slash applies.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slash.CardId);
        var original = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single(frame => frame.ParentFrameId == use.Id);
        var hp = game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Single(frame => frame.ResumeFrameId == original.Id);
        Require(original is { SourceSeat: actor, TargetSeat: target, CaoSongDamageSupport: { WaitingForMaximumChildren: true, NextGrantIndex: 0 } } &&
            hp is { Continuation: PostEventContinuation.AmountSupport, Change: { Kind: HpChangeKind.MaximumHp, TargetSeat: first, Amount: 1 } } &&
            hp.Change.ParentFrameId == original.Id &&
            Facts<MaximumHpChangedEvent>().Single(fact => fact.SkillId == Yizheng) is { PlayerSeat: first, Delta: -1 } &&
            !Facts<CaoSongYizhengAmountIncreasedEvent>().Any(fact => fact.ParentFrameId == original.Id),
            "The first payment is real while its own amount adjustment and the second payment are still pending on this exact damage occurrence.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == hold.PromptId && game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>()
            .Any(frame => frame.Id == hp.Id && frame.ResumeFrameId == original.Id && frame.Change == hp.Change) &&
            game.CreateSnapshot(first).Players[first].MaxHp == before[first].MaxHp - 1 &&
            game.CreateSnapshot(second).Players[second].MaxHp == before[second].MaxHp,
            "Cold replay keeps only the first accepted payment and the actual same maximum-HP child.");
        Answer(game, choice => choice.Targets.SequenceEqual([target]));
        for (var step = 0; step < 100; step++)
        {
            if (P(game) is null)
                Accept(game, new AdvanceOneStepCommand(game.Revision));
            else if (P(game) is { Kind: DecisionKind.RescueDying })
                Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "let-die");
            else
                break;
        }

        Require(game.State.Winner == Winner.None && !game.CreateSnapshot(actor).Players[target].IsAlive &&
            Facts<PlayerDiedEvent>().Count(fact => fact.VictimSeat == target) == 1 &&
            Facts<ProgramSkillHpLostEvent>().Count(fact => fact.SkillId == Watch && fact.TargetSeat == target && fact.Amount == 1) == 1,
            "The child actually kills the original damage target while both donors and the ongoing match survive.");
        var reductions = Facts<MaximumHpChangedEvent>().Where(fact => fact.SkillId == Yizheng).ToArray();
        Require(reductions is [{ PlayerSeat: first, Delta: -1 }] && game.CreateSnapshot(second).Players[second].MaxHp == before[second].MaxHp,
            $"The unpaid second donor must keep its maximum HP after the original damage target dies. Actual donors [{string.Join(", ", reductions.Select(fact => fact.PlayerSeat))}].");
        Require(Facts<CaoSongYizhengAmountIncreasedEvent>().Where(fact => fact.ParentFrameId == original.Id)
                .SequenceEqual([new(original.Id, grants[0].GrantId, actor, false, 1, 2)]) &&
            P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: actor } &&
            !Facts<DamageAppliedEvent>().Any(fact => fact.SourceCardUseResolutionId == use.Id) &&
            Facts<CardUseFinishedEvent>().Count(fact => fact.ResolutionId == use.Id && fact.CardId == slash.CardId) == 1,
            "The original first paid adjustment settles once, the Slash deals no damage to the dead target, and the beneficiary returns to Play.");

        void Grant(int seat)
        {
            var prompt = Next(game);
            Require(prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat, $"Expected donor {seat}'s actual Play phase.");
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, prompt.PromptId));
            Require(Next(game) is { SkillPrompt.SkillId: Yizheng } offer && offer.PlayerSeat == seat,
                $"Donor {seat}'s actual Ending offers the registered support skill.");
            Activate(game);
            Require(Next(game) is { SkillPrompt.SkillId: Yizheng } choice && choice.PlayerSeat == seat,
                $"Donor {seat} chooses a beneficiary on the original Ending frame.");
            Answer(game, item => item.Targets.SequenceEqual([actor]));
        }

        IEnumerable<T> Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-yizheng-target-death", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"yizheng-paid-maximum","window":"afterHealthChanged","subject":"owner",
                  "condition":{"kind":"healthChangeKindIs","hpChangeKind":"maximumHp"},"optional":false,"isSkillInvocation":false,
                  "effects":[{"op":"selectTarget","target":"owner","targetKind":"otherLiving"},{"op":"loseHp","target":"selectedTarget","amount":1}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "Observe paid support", description = "Cause actual HP loss during the paid maximum-HP window." } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new CaoSongBuilder(builder), CaoSong);
            builder.AddGeneral(new(Generals[1], "Second donor", "supporter", Yizheng, "wei", 4));
            builder.AddGeneral(new(Generals[2], "Beneficiary", "supporter", "standard:none", "wei", 3));
            builder.AddGeneral(new(Generals[3], "Damage target", "supporter", "standard:none", "wei", 4) { InitialHp = 1 });
            builder.AddDeck(new(Deck, "Printed Slash", InitialHandSize: 3, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 40).Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "Yizheng paid support", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class CaoSongBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == CaoSong
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
