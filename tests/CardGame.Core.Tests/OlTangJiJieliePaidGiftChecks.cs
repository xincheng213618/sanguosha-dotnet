using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlTangJiJieliePaidGiftChecks
{
    private const string Hero = "ol:tang-ji", Kangge = "ol:kangge", Jielie = "ol:jielie";
    private const string Watch = "fixture:jielie-paid-hp-child", Mode = "identity:classic-jielie-paid-gift", Deck = "fixture:jielie-paid-gift-deck";
    private const string GiftReason = "skill-program.ol:jielie.jielie-gift";
    private const int Owner = 0, Attacker = 1, Marked = 2;
    private static readonly string[] Generals = [Hero, "fixture:jielie-attacker", "fixture:jielie-recipient", "fixture:jielie-peer"];

    internal static void PaidHealthLossKeepsOriginalSuitGiftAfterSuppressionCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 4), 28).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        stock[View(probe, Owner).Hand.First().Id - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[View(probe, Attacker).Hand.First().Id - 1] = new("standard:slash", Suit.Club, 9);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(registry);
        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Kangge }, "Tang Ji's actual first turn offers the original Kangge selection.");
        Answer(game, choice => choice.Targets.SequenceEqual([Marked]));
        Reach(game, prompt => IsPlay(prompt, Owner));
        var mark = Facts<ProgramKanggeChosenEvent>(game).Single();
        var heart = View(game, Owner).Hand.Single(card => card is { Kind: CardKind.DrawTwo, Suit: Suit.Heart });
        var supply = game.GetLegalActions(Owner).Single(action => action.CardId == heart.Id);
        Play(game, Owner, supply);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(mark is { OwnerSeat: Owner, ChosenSeat: Marked } &&
            game.CardMovements.Last(move => move.CardId == heart.Id) is { To: var discard, Reason: var reason } &&
            discard == CardLocation.DiscardPile && reason == CardMoveReasons.UseFinished,
            "The original Kangge recipient is chosen before a real played Heart card reaches the discard pile.");

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Attacker));
        var hpBefore = View(game, Owner).Hp;
        var slash = game.GetLegalActions(Attacker).Single(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([Owner]));
        Play(game, Attacker, slash);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.RespondDodge });
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jielie });
        var original = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Jielie);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slash.CardId);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("suit") == nameof(Suit.Heart));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch });
        var pause = P(game)!.PromptId;
        var damage = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single(frame => frame.Id == original.WindowContext!.ParentFrameId);
        var paid = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == original.Id);
        var hp = game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Single(frame => frame.ResumeFrameId == paid.Id);
        Require(damage is { SourceSeat: Attacker, TargetSeat: Owner, Amount: 1, Prevented: true } && damage.ParentFrameId == use.Id &&
            paid.JielieGift == new JielieGiftState(Suit.Heart, Marked, true, true, hpBefore, 1) &&
            hp is { Continuation: PostEventContinuation.Program, Change: { Kind: HpChangeKind.Loss, SourceSeat: null, TargetSeat: Owner, Amount: 1 } } &&
            hp.Change.ParentFrameId == paid.Id && hp.Change.HpBefore == hpBefore && hp.Change.HpAfter == hpBefore - 1 &&
            Facts<ProgramDamagePreventedEvent>(game).SequenceEqual([new(damage.Id, Jielie, paid.TriggerId!, Owner, Attacker, Owner, 1)]) &&
            Facts<ProgramSkillHpLostEvent>(game).SequenceEqual([new(paid.Id, Jielie, Owner, 1, hpBefore - 1)]) &&
            Facts<SkillStateChangedEvent>(game).Single(fact => fact.SkillId == Jielie) is
                { Seat: Owner, SourceSeat: Owner, Action: SkillStateAction.Suppress, Origin.Source.SkillId: Watch } &&
            View(game, Owner).IsAlive && View(game, Marked).IsAlive && game.CardMovements.All(move => move.Reason.Value != GiftReason),
            "The original damage is prevented and one nonlethal HP is paid before the real child suppresses Jielie and pauses its gift.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == pause && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            restored.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Any(frame => frame.Id == hp.Id && frame.ResumeFrameId == paid.Id) &&
            restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == paid.Id).JielieGift == paid.JielieGift &&
            Facts<SkillStateChangedEvent>(restored).Any(fact => fact is { SkillId: Jielie, Action: SkillStateAction.Suppress }),
            "Cold replay preserves the original paid HP child, suppression and frozen recipient and suit.");
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(restored, prompt => IsPlay(prompt, Attacker));
        Require(restored.CardMovements.Where(move => move.Reason.Value == GiftReason).ToArray() is [var gift] &&
            gift.CardId == heart.Id && gift.From == CardLocation.DiscardPile && gift.To == CardLocation.Hand(Marked) &&
            View(restored, Marked).Hand.Any(card => card.Id == heart.Id),
            "The paid Jielie must still deliver the original Heart entity to its original Kangge recipient after cold suppression.");
        Require(Facts<ProgramJieliePreventedEvent>(restored).SequenceEqual([new(paid.Id, Jielie, paid.TriggerId!, Owner, Attacker, 1, Suit.Heart, 1, 1, Marked)]) &&
            Facts<ProgramBindingResolvedEvent>(restored).Where(fact => fact.FrameId == paid.Id).SequenceEqual([new(paid.Id,
                Jielie, paid.TriggerId!, paid.SkillInstanceId, Owner, SkillProgramTriggerWindow.BeforeDamageApplied, Activated: true, Completed: true)]) &&
            Facts<ProgramSkillHpLostEvent>(restored).SequenceEqual([new(paid.Id, Jielie, Owner, 1, hpBefore - 1)]) &&
            Facts<DamageAppliedEvent>(restored).All(fact => fact.SourceCardUseResolutionId != use.Id) &&
            Facts<CardUseFinishedEvent>(restored).Count(fact => fact.ResolutionId == use.Id && fact.CardId == slash.CardId) == 1 && View(restored, Owner).Hp == hpBefore - 1,
            "The same Slash remains prevented and returns exactly once, with the original Jielie completed and no second HP loss.");
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static void Play(GameEngine game, int seat, LegalAction action) =>
        Accept(game, new PlayCardCommand(seat, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } prompt)
        {
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
            Reach(game, _ => true);
        }
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jielie-paid-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"jielie-paid-hp","window":"afterHpLost","subject":"owner","optional":false,"effects":[
                    {"op":"skillState","target":"owner","action":"suppress","match":{"skillIds":["{{Jielie}}"]},
                     "until":[{"event":"turnCleanup","participant":{"kind":"turnOwner"},"timing":"before"}]},
                    {"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}
                  ]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                  "name":"节烈失去体力观察","description":"在体力支付后令节烈暂时失效。","optionLabels":{"continue":"继续"}
                } } }
                """);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new TangJiBuilder(builder), Hero);
            foreach (var general in Generals.Skip(1))
                builder.AddGeneral(new(general, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "原节烈费用与花色", 2, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "原节烈结算", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class TangJiBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
