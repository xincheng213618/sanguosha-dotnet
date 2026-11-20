using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryBaiLingYunLinghuiReservationChecks
{
    private const string Hero = "anniversary:bai-ling-yun", Linghui = "anniversary:linghui", Yuxin = "anniversary:yuxin";
    private const string Watch = "fixture:linghui-reservation-watch", Mode = "identity:classic-linghui-reservation", Deck = "fixture:linghui-reservation-deck";
    private const string PrepareUse = "skill.anniversary.linghui.use", Gain = "skill.anniversary.linghui.gain", Return = "skill.anniversary.linghui.return";
    private static readonly string[] Generals = [Hero, "fixture:linghui-one-hp", "fixture:linghui-peer-two", "fixture:linghui-peer-three"];

    internal static void UnissuedSlashReturnsToThePrivateReserveCold()
    {
        const int owner = 0, target = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);
        var play = P(game)!;
        var turn = game.State.TurnNumber;
        var targetAtPlay = Player(target);
        var handAtPlay = Player(owner).HandCount;
        Require(targetAtPlay is { Hp: 1, IsAlive: true } && handAtPlay == 0,
            $"The first actual Play requires the adjacent one-HP target and an empty-handed Bai Ling Yun; observed {targetAtPlay.Hp} HP and {handAtPlay} hand cards.");
        Accept(game, new EndPlayPhaseCommand(owner, game.Revision, play.PromptId));
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Linghui }, "Linghui is offered at Bai Ling Yun's actual Ending.");
        Activate(game);

        var selectionPrompt = Next(game);
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Linghui);
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        var reserve = new CardLocation(CardZoneKind.PrivatePersistentPile, owner, $"linghui:{root.Id}");
        var viewed = root.AnniversaryBly!.Viewed.ToArray();
        Require(selectionPrompt is { PlayerSeat: owner, SkillPrompt.SkillId: Linghui, IsPrivate: true } &&
            root.AnniversaryBly.Stage == AnniversaryBlyStage.Choice && root.TriggerId == "own-ending" &&
            root.WindowContext?.ParentFrameId == ending.Id && ending.OwnerSeat == owner && ending.TurnNumber == turn &&
            viewed.Length == 3 && viewed.Distinct().Count() == 3 &&
            viewed.All(id => Zone(id) is { CardKind: CardKind.Slash } card && card.Location == reserve) &&
            !Facts<CardsRevealedEvent>().SelectMany(fact => fact.Cards).Any(card => viewed.Contains(card.Id)),
            "The original private Ending choice holds three real unannounced Slash entities in its own reserve.");
        var selected = viewed[0];
        var targets = selectionPrompt.Choices.Where(choice => choice.Cards.SequenceEqual([selected])).SelectMany(choice => choice.Targets);
        Require(targets.Order().SequenceEqual([1, 3]) && selectionPrompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("index") == "skip"),
            "The same reserved Slash offers its two ordinary adjacent targets and Linghui can also decline use.");
        Answer(game, choice => choice.Cards.SequenceEqual([selected]) && choice.Targets.SequenceEqual([target]));

        var stopped = Next(game);
        var move = game.CardMovements.Single(entry => entry.Reason.Value == PrepareUse);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == move.BatchId);
        var paid = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id);
        var watcher = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        Require(stopped is { PlayerSeat: owner, SkillPrompt.SkillId: Watch } && stopped.Choices.Any(choice => choice.Targets.SequenceEqual([target])) &&
            paid.AnniversaryBly is { Stage: AnniversaryBlyStage.UsePayment, UseId: 0, Plan: { } plan } &&
            plan.CardId == selected && plan.Targets.SequenceEqual([target]) && move.CardId == selected &&
            move.From == reserve && move.To == CardLocation.Processing && child.Batch.ParentFrameId == root.Id &&
            (child.ResumeProgramFrameId == root.Id || child.Batch.AwaitingProgramFrameId == root.Id) && watcher.WindowContext?.ParentFrameId == child.Id &&
            Zone(selected).Location == CardLocation.Processing && viewed.Skip(1).All(id => Zone(id).Location == reserve) &&
            Facts<AnniversaryBlyNativeIssuedEvent>().Length == 0 && Player(target).IsAlive,
            "The genuine movement observer stops at the original paid reservation before this Slash is issued or its target changes.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == stopped.PromptId && game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>()
            .Any(frame => frame.Id == child.Id && frame.Batch.ParentFrameId == root.Id && frame.Batch.Movements.Contains(move)) &&
            Zone(selected).Location == CardLocation.Processing && Facts<AnniversaryBlyNativeIssuedEvent>().Length == 0,
            "Cold replay retains the same reservation entry, movement child and private chooser before the native use.");
        Answer(game, choice => choice.Targets.SequenceEqual([target]));
        for (var step = 0; step < 100 && !OriginalTurnEnded(); step++)
        {
            var next = P(game);
            if (next is { PlayerSeat: owner, SkillPrompt.SkillId: Yuxin })
                Skip(game);
            else if (next is { Kind: DecisionKind.RescueDying })
                Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "let-die");
            else
            {
                Require(next is null, $"Unexpected {next?.Kind}/{next?.SkillPrompt?.SkillId} before the original Ending returns.");
                Accept(game, new AdvanceOneStepCommand(game.Revision));
            }
        }

        Require(!Player(target).IsAlive && Player(owner).IsAlive && game.State.Winner == Winner.None &&
            Facts<PlayerDiedEvent>().Count(fact => fact.VictimSeat == target) == 1 &&
            Facts<CardUseDeclaredEvent>().All(fact => fact.CardId != selected) && Facts<AnniversaryBlyNativeIssuedEvent>().Length == 0 &&
            Facts<AnniversaryBlyNativeReturnedEvent>().Length == 0,
            "The original target actually dies without ending the match and invalidates the unissued reserved Slash.");
        var gains = game.CardMovements.Where(entry => entry.Reason.Value == Gain).ToArray();
        var restored = game.CardMovements.Where(entry => entry.Reason.Value == Return).ToArray();
        Require(gains is [var gain] && viewed.Contains(gain.CardId) && gain.To == CardLocation.Hand(owner) &&
            restored.All(entry => entry.To == CardLocation.DrawPile) &&
            restored.Select(entry => entry.CardId).SequenceEqual(viewed.Where(id => id != gain.CardId).Reverse()) &&
            viewed.All(id => Zone(id).Location == (id == gain.CardId ? CardLocation.Hand(owner) : CardLocation.DrawPile)),
            $"An unissued Linghui Slash must join the other unused reserve cards for one gain and two ordered returns; selected entity ended in {Zone(selected).Location}, with {restored.Length} returned.");
        Require(Facts<AnniversaryBlyGainCompletedEvent>().Count(fact => fact.FrameId == root.Id && fact.RequestedCount == 1) == 1 &&
            Facts<ProgramBindingResolvedEvent>().Count(fact => fact.FrameId == root.Id && fact.Completed) == 1 && OriginalTurnEnded() &&
            game.ResolutionStack.All(frame => frame.Id != root.Id && frame.Id != ending.Id),
            "The original Linghui binding and its own actual Ending finish once.");

        bool OriginalTurnEnded() => Facts<TurnEndedEvent>().Count(fact => fact.TurnNumber == turn && fact.ActorSeat == owner) == 1;
        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        CardZoneDiagnostic Zone(int cardId) => game.CreateCardZoneDiagnostics().Single(card => card.CardId == cardId);
        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
    }

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-linghui-reservation", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"unissued-slash-target","window":"cardsMoved","subject":"owner","sourceZones":["privatePersistentPile"],
                    "movementOccurrence":"perOwnerBatch","movementReasons":["{{PrepareUse}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"selectTarget","target":"owner","targetKind":"otherLiving"},
                        {"op":"loseHp","target":"selectedTarget","amount":1}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察灵慧暂置", description = "暂停于原杀进入处理区时，令选择的一名其他角色失去一点体力。" } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new HeroBuilder(builder), Hero);
            for (var i = 1; i < Generals.Length; i++)
                builder.AddGeneral(new(Generals[i], "同桌", "supporter", "standard:none", "wei", 5) { InitialHp = i == 1 ? 1 : 5 });
            builder.AddDeck(new(Deck, "固定实体杀", InitialHandSize: 0, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "灵慧未签发暂置", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class HeroBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
