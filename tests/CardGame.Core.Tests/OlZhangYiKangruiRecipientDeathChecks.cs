using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlZhangYiKangruiRecipientDeathChecks
{
    private const string ZhangYi = "ol:zhang-yi", Kangrui = "ol:kangrui", Watch = "fixture:kangrui-paid-gain-watch";
    private const string Mode = "identity:classic-kangrui-recipient-death", Deck = "fixture:kangrui-recipient-death-deck";
    private const string DrawReason = "skill-program.zhang-yi.kangrui.draw";
    private static readonly string[] Generals = ["fixture:kangrui-lord", "fixture:kangrui-fire-actor", ZhangYi, "fixture:kangrui-survivor"];

    internal static void PaidDrawDoesNotOfferRecoveryToTheDeadRecipientCold()
    {
        const int lord = 0, recipient = 1, owner = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, ModeId = Mode, HumanSeat = lord, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        var first = P(game)!;
        Require(first is { Kind: DecisionKind.PlayCard, PlayerSeat: lord }, "The living Lord has the first actual Play.");
        Accept(game, new EndPlayPhaseCommand(lord, game.Revision, first.PromptId));
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: recipient }, "The Fire Attack actor has the next actual Play.");

        var turn = game.State.TurnNumber;
        var hand = Player(recipient).Hand.ToArray();
        Require(Player(recipient) is { Hp: 2, IsAlive: true } && hand.Length == 3 &&
            hand.All(card => card is { Kind: CardKind.FireAttack, Suit: Suit.Heart }),
            $"The original actor must start at two HP with three real matching Fire Attacks; observed {Player(recipient).Hp} HP and {hand.Length} cards.");
        var ownerHandBefore = Player(owner).HandCount;
        var action = game.GetLegalActions(recipient).Single(item => item.Kind == LegalActionKind.FireAttack &&
            item.CardId == hand[0].Id && item.TargetSeat == recipient && item.ConversionSource is null);
        var play = P(game)!;
        Accept(game, new PlayCardCommand(recipient, hand[0].Id, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));
        Require(Next(game) is { Kind: DecisionKind.FireAttackReveal, PlayerSeat: recipient }, "The real self Fire Attack needs a revealed hand card.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == hand[0].Id);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "fire-attack-reveal" && choice.Cards.SequenceEqual([hand[1].Id]));
        Require(Next(game) is { Kind: DecisionKind.FireAttackDiscard, PlayerSeat: recipient }, "The original Fire Attack offers its matching discard.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "fire-attack-discard" && choice.Cards.SequenceEqual([hand[2].Id]));

        var offer = Next(game);
        var cost = game.CardMovements.Single(move => move.CardId == hand[2].Id && move.Reason == CardMoveReasons.FireAttackDiscardFinished);
        Require(offer is { PlayerSeat: owner, SkillPrompt.SkillId: Kangrui } && Player(recipient).Hp == 1 &&
            cost.From == CardLocation.Processing && cost.To == CardLocation.DiscardPile &&
            Facts<FireAttackResolvedEvent>().Single() == new FireAttackResolvedEvent(use.Id, recipient, recipient, hand[1].Id, Suit.Heart, hand[2].Id, true) &&
            Facts<DamageAppliedEvent>().Single() is { SourceSeat: recipient, TargetSeat: recipient, Amount: 1, Nature: DamageNature.Fire } damage &&
            damage.SourceCardUseResolutionId == use.Id,
            "The real same-suit payment inflicts the actor's first damage in their own turn and offers Zhang Yi's Kangrui.");
        Activate(game);

        var hold = Next(game);
        var started = Facts<ZhangYiResolutionStartedEvent>().Single(fact => fact.Source.SkillId == Kangrui);
        var original = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == started.FrameId);
        var gain = game.CardMovements.Single(move => move.Reason.Value == DrawReason);
        var movement = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == gain.BatchId);
        var damageWindow = game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single(frame => frame.Id == started.ParentWindowId);
        Require(hold is { PlayerSeat: owner, SkillPrompt.SkillId: Watch } && hold.Choices.Any(choice => choice.Targets.SequenceEqual([recipient])) &&
            original.ZhangYi is { Stage: ZhangYiStage.KangruiDraw, RecipientSeat: recipient, Choice: null } receipt &&
            receipt.ActualTurnNumber == turn && receipt.DamageFrameId == damageWindow.ParentFrameId &&
            original.WindowContext?.ParentFrameId == damageWindow.Id && movement.Batch.ParentFrameId == original.Id &&
            movement.ResumeProgramFrameId == original.Id && movement.Batch.Movements.Contains(gain) &&
            gain.From == CardLocation.DrawPile && gain.To == CardLocation.Hand(owner) && gain.Sequence > cost.Sequence &&
            Player(owner).HandCount == ownerHandBefore + 1 && Player(recipient) is { Hp: 1, IsAlive: true } &&
            !Facts<CardUseFinishedEvent>().Any(fact => fact.ResolutionId == use.Id),
            "Kangrui's real gained entity has entered Zhang Yi's hand, and its paid observer is on the original damage cursor before the choice.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == hold.PromptId && game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>()
            .Any(frame => frame.Id == movement.Id && frame.ResumeProgramFrameId == original.Id && frame.Batch.Movements.Contains(gain)) &&
            game.ResolutionStack.OfType<CardUseFrame>().Any(frame => frame.Id == use.Id) && Player(recipient).Hp == 1,
            "Cold restore retains the same paid gain child, original Fire Attack and living one-HP recipient.");
        Answer(game, choice => choice.Targets.SequenceEqual([recipient]));
        for (var step = 0; step < 100; step++)
        {
            var next = P(game);
            if (next is null)
                Accept(game, new AdvanceOneStepCommand(game.Revision));
            else if (next.Kind == DecisionKind.RescueDying)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "let-die");
            else
                break;
        }

        var resumed = P(game);
        Require(!Player(recipient).IsAlive && Player(owner).IsAlive && game.State.Winner == Winner.None &&
            Facts<PlayerDiedEvent>().Count(fact => fact.VictimSeat == recipient) == 1 &&
            Facts<ProgramSkillHpLostEvent>().Count(fact => fact.SkillId == Watch && fact.TargetSeat == recipient && fact.Amount == 1) == 1,
            "The gain observer's actual HP loss kills the original recipient while the match continues.");
        Require(resumed?.SkillPrompt?.SkillId != Kangrui,
            $"Kangrui must finish its paid draw without offering recovery or damage for a dead recipient; observed {resumed?.Kind}/{resumed?.SkillPrompt?.SkillId} for seat {resumed?.PlayerSeat}.");
        Require(Facts<ZhangYiKangruiDrawIssuedEvent>().Count(fact => fact.FrameId == original.Id && fact.RecipientSeat == recipient) == 1 &&
            game.CardMovements.Where(move => move.Reason.Value == DrawReason).SequenceEqual([gain]) &&
            Player(owner).Hand.Any(card => card.Id == gain.CardId) &&
            Facts<ZhangYiKangruiChoiceEvent>().All(fact => fact.FrameId != original.Id) &&
            Facts<ZhangYiKangruiArmedEvent>().All(fact => fact.FrameId != original.Id) &&
            Facts<RecoveryAppliedEvent>().All(fact => fact.TargetSeat != recipient) &&
            Facts<ProgramBindingResolvedEvent>().Count(fact => fact.FrameId == original.Id && fact.Completed) == 1,
            "The original paid draw and binding finish once with no recovery or damage right for the dead recipient.");
        Require(resumed is { Kind: DecisionKind.PlayCard, PlayerSeat: owner } &&
            Facts<CardUseFinishedEvent>().Count(fact => fact.ResolutionId == use.Id && fact.CardId == hand[0].Id) == 1 &&
            game.CardMovements.Count(move => move.CardId == hand[0].Id && move.Reason == CardMoveReasons.UseFinished) == 1 &&
            game.ResolutionStack.All(frame => frame.Id != use.Id && frame.Id != damageWindow.Id && frame.Id != original.Id) &&
            Facts<TurnEndedEvent>().Count(fact => fact.TurnNumber == turn && fact.ActorSeat == recipient) == 1 &&
            Facts<TurnStartedEvent>().Any(fact => fact.TurnNumber == turn + 1 && fact.ActorSeat == owner),
            "The exact physical Fire Attack returns once, the deceased actor's turn ends, and the next actual Play begins.");

        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
    }

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-kangrui-recipient-death", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"kangrui-actual-gain","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{DrawReason}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"selectTarget","target":"owner","targetKind":"otherLiving"},
                        {"op":"loseHp","target":"selectedTarget","amount":1}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察亢锐实摸", description = "于亢锐得牌窗口选择一名其他角色失去一点体力。" } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new ZhangYiBuilder(builder), ZhangYi);
            for (var i = 0; i < Generals.Length; i++)
                if (Generals[i] != ZhangYi)
                    builder.AddGeneral(new(Generals[i], "同桌", "supporter", "standard:none", "wei", 5) { InitialHp = i == 1 ? 2 : 5 });
            builder.AddDeck(new(Deck, "固定红桃火攻", InitialHandSize: 3, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:fire_attack", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "亢锐原受领者", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class ZhangYiBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == ZhangYi
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
