using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiTianFengSijianIssuedDebtChecks
{
    private const string Hero = "mobile:shi-tian-feng", Sijian = "mobile:shi-sijian";
    private const string Driver = "fixture:shi-sijian-debt-driver";
    private const string Mode = "identity:shi-sijian-debt", Deck = "fixture:shi-sijian-debt-deck";
    private const string InitialDiscard = "skill-program.fixture:shi-sijian-debt-driver.DiscardSelected";
    private const string DebtDiscard = "skill.mobile-shi-tian-feng.discard";
    private const int Owner = 0, Target = 1, TrickUser = 2;
    private static readonly string[] Generals = [Hero, "fixture:shi-sijian-target", "fixture:shi-sijian-peer-two", "fixture:shi-sijian-peer-three"];

    internal static void IssuedSijianDebtSettlesOnTheOriginalNextUseWhileSourceIsSuppressedCold()
    {
        var (game, content, debt) = StartDebt(counterspell: false);
        var control = Cold(game, content);
        var suppression = SuppressSource(game, debt);
        Require(game.CreateSnapshot(Owner).Players[Owner].ActiveEffects?.Any(effect => effect.SkillId == Driver && effect.SourceSeat == Target) == true,
            "The temporary suppression appears during the debtor's own Play.");
        VerifyNextUse(Cold(game, content), content, debt, suppression.SourceId);
        VerifyNextUse(control, content, debt, suppression: null);
    }

    internal static void IssuedSijianDebtReturnsThroughOriginalPhysicalNullificationCold()
    {
        var (game, content, debt) = StartDebt(counterspell: true);
        var discard = Hand(game, Target)[0];
        var counterspell = StockPhysicalCard(game, Target, "stock-reply", CardKind.Nullification);
        var suppression = SuppressSource(game, debt);
        Accept(game, new EndPlayPhaseCommand(Target, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: TrickUser, Kind: DecisionKind.PlayCard } &&
            Facts<SkillStateExpiredEvent>(game).All(fact => fact.SourceId != suppression.SourceId),
            "Tian Feng remains suppressed in the next actor's actual Play, after the debtor has played no card in his own turn.");

        var trick = StockPhysicalCard(game, TrickUser, "stock-trick", CardKind.DrawTwo);
        UseDrawTwo(game, trick, TrickUser);
        var response = PassNativeReplies(game, stopAtTarget: true);
        var native = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
        Require(response is { Kind: DecisionKind.Nullification, PlayerSeat: Target } && native.EffectCardId == trick &&
            response.Choices.Any(choice => choice.Cards.SequenceEqual([counterspell])) && Hand(game, Target).Contains(discard),
            "The original debtor can pay a printed Nullification on another actor's real trick and has a separate physical hand card.");
        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "nullification" && choice.Cards.SequenceEqual([counterspell]));
        var next = Next(game);
        var action = Facts<CardActionAcceptedEvent>(game).Select(fact => fact.Action).Single(item => item.ActorSeat == Target);
        var retired = game.CardMovements.Single(move => move.CardId == counterspell && move.Reason == CardMoveReasons.NullificationFinished);
        Require(action is { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, ResponderSeat: Target,
                ProviderSeat: Target, RequesterSeat: null, ConversionChain.Count: 0 } &&
            action.PhysicalCards is [{ CardId: var identity, CardKind: CardKind.Nullification }] && identity == counterspell &&
            retired.From == CardLocation.Processing && retired.To == CardLocation.DiscardPile &&
            Facts<SkillStateExpiredEvent>(game).All(fact => fact.SourceId != suppression.SourceId),
            "The original debtor's physical Nullification is the first actual use while Tian Feng remains suppressed.");
        Require(next is { PlayerSeat: Target, SkillPrompt.SkillId: Sijian } &&
            next.Choices.Any(choice => IsBranch(choice, "discard") && choice.Cards.SequenceEqual([discard])),
            $"The completed own Nullification must collect the issued Sijian debt. Next {next.Kind}/{next.SkillPrompt?.SkillId}.");
        var claim = Facts<MobileShiTianFengDebtClaimedEvent>(game).Single();
        var paid = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == claim.FrameId);
        var completion = game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Single(frame => frame.Id == paid.WindowContext!.ParentFrameId);
        Require(claim.IssuingFrameId == debt.FrameId && claim.TargetSeat == Target && claim.ActionId == action.ActionId &&
            completion.CompletedResponseReturn is { Kind: ProgramCompletedResponseKind.Nullification, IsCommitted: false } &&
            completion.ParentFrameId == native.Id && completion.Action.ActionId == action.ActionId,
            "The one issued debt ties the debtor's discard choice to the original completed native counterspell.");

        game = Cold(game, content);
        Require(Next(game).PromptId == next.PromptId, "Cold replay keeps the original counterspell's pending debt choice.");
        Answer(game, choice => IsBranch(choice, "discard") && choice.Cards.SequenceEqual([discard]));
        var returned = PassNativeReplies(game);
        var movement = game.CardMovements.Single(move => move.Reason.Value == DebtDiscard);
        Require(returned is { PlayerSeat: TrickUser, Kind: DecisionKind.PlayCard } &&
            Facts<NullificationRespondedEvent>(game).Count(fact => fact.WindowFrameId == native.Id && fact.EffectNullified &&
                fact.ResponderSeat == Target && fact.NullificationCardId == counterspell) == 1 &&
            Facts<MobileShiTianFengDebtClaimedEvent>(game).SequenceEqual([claim]) && movement.CardId == discard &&
            movement.From == CardLocation.Hand(Target) && movement.To == CardLocation.DiscardPile && movement.Sequence > retired.Sequence,
            "The exact physical debt is paid once before the original counterspell chain returns to the actual trick actor.");
    }

    private static (GameEngine Game, ContentRegistry Content, MobileShiTianFengDebtIssuedEvent Debt) StartDebt(bool counterspell)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(counterspell));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);
        var issuingTurn = game.State.TurnNumber;
        var issuingHand = Hand(game, Owner);
        Require(issuingHand.Length == 2 && Hand(game, Target).Length == 2, "The real source and next actor have two fixed physical hand cards each.");
        Accept(game, new UseProgramSkillCommand(Owner, Driver, "discard-hand", issuingHand, [], game.Revision, P(game)!.PromptId));

        var issuedOffer = Next(game);
        var loss = game.CardMovements.Where(move => move.Reason.Value == InitialDiscard).ToArray();
        var movement = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == loss[^1].BatchId);
        Require(issuedOffer is { PlayerSeat: Owner, SkillPrompt.SkillId: Sijian } &&
            loss.Length == 2 && loss.Select(move => move.CardId).Order().SequenceEqual(issuingHand.Order()) &&
            loss.All(move => move.BatchId == movement.Batch.Id && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile) &&
            movement.Batch.SourceCounts.Any(count => count.Location == CardLocation.Hand(Owner) && count.CountBefore == 2 && count.CountAfter == 0),
            "The registered Sijian is offered for the actual single batch that exhausts Tian Feng's hand.");
        Activate(game);
        var issuingFrame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Sijian);
        Answer(game, choice => IsBranch(choice, "debt") && choice.Targets.SequenceEqual([Target]));
        Settle(game);
        var debt = Facts<MobileShiTianFengDebtIssuedEvent>(game).Single();
        Require(debt.FrameId == issuingFrame.Id && debt.TargetSeat == Target && debt.AfterActionId == 0 &&
            debt.Source is { OwnerSeat: Owner, SkillId: Sijian, BindingId: "last-hand" } && issuingFrame.WindowContext?.ParentFrameId == movement.Id,
            "The original native last-hand invocation issues one exact future discard obligation for the selected other participant.");
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        var next = Next(game);
        Require(next is { PlayerSeat: Target, Kind: DecisionKind.PlayCard } && game.State.TurnNumber > issuingTurn,
            "The target has reached a different actual turn with its originally issued obligation.");
        return (game, content, debt);
    }

    private static SkillStateChangedEvent SuppressSource(GameEngine game, MobileShiTianFengDebtIssuedEvent debt)
    {
        Accept(game, new UseProgramSkillCommand(Target, Driver, "suppress-source", [], [Owner], game.Revision, P(game)!.PromptId));
        Reach(game, IsTargetPlay);
        var suppression = Facts<SkillStateChangedEvent>(game).Single(fact => fact.SkillId == Sijian);
        Require(suppression is { Seat: Owner, SourceSeat: Target, Action: SkillStateAction.Suppress, Origin.Source.SkillId: Driver } &&
            suppression.IssuedTurn == game.State.TurnNumber && game.CreateSnapshot(Owner).Players[Owner].IsAlive &&
            Facts<MobileShiTianFengDebtIssuedEvent>(game).SequenceEqual([debt]) && !Facts<MobileShiTianFengDebtClaimedEvent>(game).Any(),
            "The living source is actually suppressed during the debtor's turn after the original obligation has been issued.");
        return suppression;
    }

    private static void VerifyNextUse(GameEngine game, ContentRegistry content, MobileShiTianFengDebtIssuedEvent debt, string? suppression)
    {
        var cards = Hand(game, Target);
        var turn = game.State.TurnNumber;
        var before = game.CardMovements.Count;
        UseDrawTwo(game, cards[0]);
        var next = Next(game);
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == cards[0]);
        var physical = game.CardMovements.Skip(before).Where(move => move.CardId == cards[0]).ToArray();
        var finished = Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId && fact.CardId == cards[0]);
        var returned = game.ResolutionStack.All(frame => frame.Id != use.ResolutionId);
        Require(use is { SourceSeat: Target, CardKind: CardKind.DrawTwo } && physical is [var payment, var cleanup] &&
            payment.From == CardLocation.Hand(Target) && payment.To == CardLocation.Processing && payment.Reason == CardMoveReasons.Use &&
            cleanup.From == CardLocation.Processing && cleanup.To == CardLocation.DiscardPile && cleanup.Reason == CardMoveReasons.UseFinished &&
            (finished == 1 || finished == 0 && returned) &&
            game.CardMovements.Skip(before).Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Target)) == 2 &&
            Hand(game, Target).Contains(cards[1]) && game.State.TurnNumber == turn &&
            Facts<SkillStateExpiredEvent>(game).All(fact => fact.SourceId != suppression),
            $"The original target completes its first physical DrawTwo and retains a legal original hand card. Finish facts {finished}, native use returned {returned}.");
        var claims = Facts<MobileShiTianFengDebtClaimedEvent>(game).ToArray();
        var accepted = Facts<CardActionAcceptedEvent>(game).Where(fact => fact.Action.ActorSeat == Target).Select(fact => fact.Action.ActionId);
        var debtBindings = Facts<ProgramBindingStartedEvent>(game).Where(fact => fact.SkillId == Sijian && fact.BindingId == "next-use-debt");
        Require(next is { PlayerSeat: Target, SkillPrompt.SkillId: Sijian } && next.Choices.Any(choice => IsBranch(choice, "discard") && choice.Cards.SequenceEqual([cards[1]])) &&
            claims.Length == 1,
            $"The issued Sijian debt must ask its original target to discard after this actual use. Source suppressed {suppression is not null}, next {next.Kind}/{next.SkillPrompt?.SkillId}, claims {claims.Length}, accepted actions [{string.Join(", ", accepted)}], started bindings [{string.Join(", ", debtBindings.Select(fact => fact.FrameId))}].");

        var claim = claims.Single();
        var action = Facts<CardActionAcceptedEvent>(game).Select(fact => fact.Action).SingleOrDefault(item => item.ActionId == claim.ActionId);
        var child = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == claim.FrameId);
        var window = game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Single(frame => frame.Id == child.WindowContext!.ParentFrameId);
        Require(action is { Type: CardActionType.Use, ActorSeat: Target, EffectiveKind: CardKind.DrawTwo } && action.ActionId > debt.AfterActionId &&
            action.PhysicalCards is [{ CardId: var usedId }] && usedId == cards[0] &&
            claim.IssuingFrameId == debt.FrameId && claim.TargetSeat == Target &&
            child.MobileShiTianFeng is { Operation: "debt", Stage: 3 } receipt && receipt.ClaimId == debt.FrameId &&
            receipt.TargetSeat == Target && receipt.ActionId == action.ActionId && window.ParentFrameId == use.ResolutionId && window.Action.ActionId == action.ActionId &&
            game.CardMovements.All(move => move.Reason.Value != DebtDiscard),
            "The pending debtor choice owns the exact original issued obligation and completed native card usage.");
        game = Cold(game, content);
        Require(Next(game).PromptId == next.PromptId && Facts<MobileShiTianFengDebtClaimedEvent>(game).SequenceEqual([claim]),
            "Cold replay preserves the exact outstanding physical discard on the original native completion.");
        Answer(game, choice => IsBranch(choice, "discard") && choice.Cards.SequenceEqual([cards[1]]));
        Reach(game, IsTargetPlay);

        var paid = game.CardMovements.Single(move => move.Reason.Value == DebtDiscard);
        Require(paid.CardId == cards[1] && paid.From == CardLocation.Hand(Target) && paid.To == CardLocation.DiscardPile && paid.Sequence > physical[^1].Sequence &&
            game.ResolutionStack.All(frame => frame.Id != child.Id && frame.Id != window.Id && frame.Id != use.ResolutionId),
            "The debtor discards the selected original entity once after the native card finishes and returns to the same Play.");
        var another = Hand(game, Target)[0];
        UseDrawTwo(game, another);
        Require(Next(game) is { PlayerSeat: Target, Kind: DecisionKind.PlayCard } &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.CardId == another && fact.CardKind == CardKind.DrawTwo) == 1 &&
            Facts<MobileShiTianFengDebtClaimedEvent>(game).SequenceEqual([claim]) &&
            game.CardMovements.Where(move => move.Reason.Value == DebtDiscard).SequenceEqual([paid]),
            "A second actual use in the same Play does not reopen or repay the original Sijian debt.");
    }

    private static void UseDrawTwo(GameEngine game, int card, int seat = Target)
    {
        var legal = game.GetLegalActions(seat).Single(action => action.Kind == LegalActionKind.DrawTwo && action.CardId == card);
        Accept(game, new PlayCardCommand(seat, card, legal.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static int StockPhysicalCard(GameEngine game, int seat, string activation, CardKind kind)
    {
        var before = Hand(game, seat).ToHashSet();
        Accept(game, new UseProgramSkillCommand(seat, Driver, activation, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);
        return game.CreateSnapshot(seat).Players[seat].Hand.Single(card => card.Kind == kind && !before.Contains(card.Id)).Id;
    }

    private static PendingDecision PassNativeReplies(GameEngine game, bool stopAtTarget = false)
    {
        for (var step = 0; step <= game.PlayerCount; step++)
        {
            var choice = Next(game);
            if (choice.Kind != DecisionKind.Nullification || stopAtTarget && choice.PlayerSeat == Target)
                return choice;
            Answer(game, option => option.Parameters.GetValueOrDefault("response") == "pass");
        }
        throw new InvalidOperationException("The original Nullification chain did not return after passing the remaining seats.");
    }

    private static bool IsTargetPlay(PendingDecision prompt) => prompt is { PlayerSeat: Target, Kind: DecisionKind.PlayCard };
    private static bool IsBranch(PromptChoice choice, string branch) => choice.Parameters.GetValueOrDefault("branch") == branch;
    private static int[] Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Facts<MobileShiTianFengDebtIssuedEvent>(restored).SequenceEqual(Facts<MobileShiTianFengDebtIssuedEvent>(game)) &&
            Facts<SkillStateChangedEvent>(restored).SequenceEqual(Facts<SkillStateChangedEvent>(game)),
            "Cold replay retains the exact native frames, debt issuance and temporary skill state.");
        return restored;
    }

    private sealed class Fixture(bool counterspell) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-tian-feng-sijian-debt", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var until = counterspell
                ? """{"event":"turnEnded","participant":{"kind":"target"},"timing":"after"}"""
                : """{"event":"turnCleanup","participant":{"kind":"turnOwner"},"timing":"before"}""";
            var physicalSetup = counterspell ? """
                ,{"id":"stock-reply","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                 "effects":[{"op":"obtainDeckCards","target":"owner","amount":1,"cardKinds":["nullification"]}]}
                ,{"id":"stock-trick","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                 "effects":[{"op":"obtainDeckCards","target":"owner","amount":1,"cardKinds":["drawTwo"]}]}
                """ : "";
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"discard-hand","minCards":2,"maxCards":2,"minTargets":0,"maxTargets":0,"sourceZones":["hand"],"targetKind":"anyLiving","usesPerTurn":1,
                   "effects":[{"op":"discardSelected","target":"owner","amount":2}]},
                  {"id":"suppress-source","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                   "effects":[{"op":"skillState","target":"selectedTarget","action":"suppress","match":{"skillIds":["{{Sijian}}"]},
                   "until":[{{until}}]}]}{{physicalSetup}}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                  "{{Driver}}":{"name":"死谏实局准备","description":"实际弃置手牌，并可临时压制指定角色的死谏。"} } }
                """);
            var driver = catalog.Presentations[Driver];
            builder.AddSkill(new(Driver, driver.Name, driver.Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = driver });
            CharacterFixtureContent.Register(new HeroBuilder(builder), Hero);
            builder.AddGeneral(new(Generals[Target], "原始债务目标", "supporter", Driver, "wei", 4));
            builder.AddGeneral(new(Generals[TrickUser], "同桌", "supporter", counterspell ? Driver : "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[3], "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定实体无中生有", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => counterspell && index % 2 == 1
                    ? new ContentDeckPhysicalCard("standard:nullification", Suit.Club, index % 13 + 1)
                    : new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "死谏原下次使用", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class HeroBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
