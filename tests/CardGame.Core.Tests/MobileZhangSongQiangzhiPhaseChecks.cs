using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileZhangSongQiangzhiPhaseChecks
{
    private const string Hero = "mobile:zhang-song", Qiangzhi = "mobile:qiangzhi", InsertPlay = "fixture:qiangzhi-insert-play";
    private const string Mode = "identity:qiangzhi-insert-play", Deck = "fixture:qiangzhi-insert-play-deck";
    private const string Draw = "skill-program.mobile:qiangzhi.Draw";
    private static readonly string[] Generals = [Hero, "fixture:qiangzhi-peer-1", "fixture:qiangzhi-peer-2", "fixture:qiangzhi-peer-3"];

    internal static void DeclinedInsertedPlayRevealDoesNotReuseEarlierCategoryCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(new[] { SkillProgramEffectOp.GrantPlayPhaseSkills, SkillProgramEffectOp.OfferRandomPlayPhaseSkill }.All(op =>
                !content.ProgramDependencies.HasTriggerOperation(op) && !content.ProgramDependencies.HasActivationOperation(op)),
            "The focused real roster has no unrelated temporary Play skill grant capability.");
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));

        Require(P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Qiangzhi }, "The first actual Play offers real mobile Qiangzhi.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Qiangzhi }, "Qiangzhi offers the actual hand reveal target.");
        Answer(game, choice => choice.Targets.SequenceEqual([1]));
        Settle(game);
        Require(Facts<ProgramCardsRevealedEvent>(game).Single(fact => fact.SkillId == Qiangzhi) is
                { OwnerSeat: 0, Bind: "qiangzhi-shown", Cards: [{ Kind: CardKind.Slash }] },
            "The first Play records a public reveal of one genuine Basic card.");

        var first = PlaySlash(game);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Qiangzhi },
            "An actual matching physical Slash in the issuing Play offers Qiangzhi.");
        Activate(game);
        Settle(game);
        var originalDebit = SlashDebits(game).Single();
        var draw = Draws(game).Single();
        Require(draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(0) &&
            Facts<CardUseFinishedEvent>(game).Any(fact => fact.CardId == first),
            "The original same-phase Slash settles and the chosen Qiangzhi benefit physically draws once.");

        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: InsertPlay }, "The actual PlayEnding schedules a second Play for the same actor.");
        Answer(game, choice => choice.Targets.SequenceEqual([0]));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Qiangzhi } &&
            Facts<ProgramPhaseScheduledEvent>(game).Single(fact => fact.SkillId == InsertPlay) is
                { Phase: TurnPhase.Play, OwnerSeat: 0, Started: true } && game.State.TurnNumber == originalDebit.TurnNumber,
            "The inserted Play belongs to the same actual turn and offers its own fresh Qiangzhi reveal.");
        Skip(game);
        Settle(game);
        var insertedPlay = P(game)!;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(P(game)?.PromptId == insertedPlay.PromptId && Draws(game).SequenceEqual([draw]),
            "Cold replay preserves the actual inserted Play and exactly one already paid original draw.");

        var second = PlaySlash(game);
        var next = Next(game);
        var staleOffer = next.SkillPrompt?.SkillId == Qiangzhi;
        if (staleOffer)
            Skip(game);
        Settle(game);
        var debits = SlashDebits(game);
        Require(first != second && debits is [var firstDebit, var secondDebit] && firstDebit == originalDebit &&
            secondDebit.TurnNumber == firstDebit.TurnNumber && secondDebit.PhaseInstanceId != firstDebit.PhaseInstanceId &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.CardId == second) == 1,
            "The second ordinary physical Slash pays and finishes once in a different real Play of the same turn.");
        Require(!staleOffer && Draws(game).SequenceEqual([draw]) &&
            Facts<ProgramCardsRevealedEvent>(game).Count(fact => fact.SkillId == Qiangzhi) == 1,
            $"Without a fresh reveal, the distinct Play must not offer the earlier Qiangzhi category. Observed {next.Kind}/{next.SkillPrompt?.SkillId} after the second Slash.");
    }

    private static int PlaySlash(GameEngine game)
    {
        var play = P(game)!;
        var action = game.GetLegalActions(0).First(item => item.Kind == LegalActionKind.Slash &&
            item.CardId is not null && item.ConversionSource is null && item.TargetSeats.SequenceEqual([1]));
        var card = action.CardId!.Value;
        Accept(game, new PlayCardCommand(0, card, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));
        return card;
    }

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static CardMovementRecord[] Draws(GameEngine game) => game.CardMovements.Where(move => move.Reason.Value == Draw).ToArray();
    private static CardUseDebitIdentity[] SlashDebits(GameEngine game) => Facts<CardUseDebitRecordedEvent>(game)
        .Select(fact => fact.Debit).Where(debit => debit.ActorSeat == 0 && debit.Query == SkillRuleQuery.SlashLimit).ToArray();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-qiangzhi-insert-play", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var rules = $$$"""
                {"skills":[{"id":"{{{InsertPlay}}}","revision":1,"triggers":[{"id":"insert","window":"playEnding","subject":"owner",
                  "optional":false,"usageScope":"game","usageLimit":1,"effects":[{"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},
                  {"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [InsertPlay] = new { name = "额外出牌阶段", description = "令当前回合角色执行一个真实的额外出牌阶段。" } } });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            builder.AddSkill(new(InsertPlay, "额外出牌阶段", "令当前回合角色执行一个真实的额外出牌阶段。")
            { Program = catalog.Programs[InsertPlay], ProgramPresentation = catalog.Presentations[InsertPlay] });
            CharacterFixtureContent.Register(new OwnerBuilder(builder), Hero, "classic:zhang-song");
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定实体杀", InitialHandSize: 4, DrawPerTurn: 0, [])
            { PhysicalCards = Enumerable.Range(0, 28).Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Spade, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "强识出牌阶段", 4, 4, new Dictionary<string, int>
            { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class OwnerBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], InsertPlay] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
