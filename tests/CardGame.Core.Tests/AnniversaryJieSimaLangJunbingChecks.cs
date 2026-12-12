using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieSimaLangJunbingChecks
{
    private const string Hero = "card:anniversary-jie-sima-lang", Skill = "card:anniversary-jie-junbing";
    private const string Original = "ol:sima-lang", OriginalSkill = "ol:junbing";
    private const string Mode = "identity:classic-anniversary-junbing", Deck = "fixture:anniversary-junbing-deck";
    private const string Watch = "fixture:junbing-return-observer", DeclineReturn = "decline-return";
    private const int Participant = 0, Owner = 1;

    internal static void EndingUsesParticipantsCurrentHpAndSelfDrawCold()
    {
        var (game, registry) = Start(Hero, initialHand: 2, wounded: true);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "wei", Gender: GeneralGender.Male, SkillId: Skill } &&
            Player(game, Participant) is { HandCount: 2, Hp: 2, MaxHp: 3 } && Player(game, Owner) is { HandCount: 2, Hp: 3 },
            "The ending player has two cards and two current HP while both the maximum and Sima Lang's HP are three.");
        End(game, Participant);
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } &&
            !Facts<CurrentTurnHandExchangeOfferedEvent>(game).Any(),
            "Equality with the ending player's current HP prevents an offer.");
        var before = Hand(game, Owner);
        End(game, Owner);
        var offer = RequireOffer(game, Owner, Skill, "ending-self-hand-exchange");
        game = Cold(game, registry);
        Choose(game, "accept");
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 2 } &&
            Facts<CurrentTurnHandExchangeResolvedEvent>(game).Single() is
                { Outcome: "self-draw", FrozenGivenCount: 0, ReturnedCount: 0 } result && result.FrameId == offer.FrameId &&
            Hand(game, Owner).Except(before).Count() == 1 && Player(game, Owner).HandCount == 3 &&
            !Facts<CurrentTurnHandExchangeGiftIssuedEvent>(game).Any() && !Facts<CurrentTurnHandExchangeReturnStartedEvent>(game).Any(),
            "With two cards at three HP, Sima Lang may draw once on his own Ending without gifting cards to himself.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (old, _) = Start(Original, initialHand: 2);
        End(old, Participant);
        Require(Next(old) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } &&
            !Facts<CurrentTurnHandExchangeOfferedEvent>(old).Any(), "Two cards at three HP still exceed the OL hand threshold.");
    }

    internal static void ForeignGiftOptionalOrExactReturnCold()
    {
        CheckGift(Hero, Skill, initialHand: 2);
        CheckGift(Original, OriginalSkill, initialHand: 1);
    }

    private static void CheckGift(string hero, string skill, int initialHand)
    {
        var (game, registry) = Start(hero, initialHand);
        var ownerHand = Hand(game, Owner);
        var given = Hand(game, Participant);
        var reason = $"skill-program.{skill}.OfferCurrentTurnHandExchange.";
        var count = initialHand + 1;
        Require(Player(game, Participant).Hp == 3 && given.Length == initialHand, "The ending player begins with the expected real hand.");
        End(game, Participant);
        var offer = RequireOffer(game, Participant, skill, "ending-foreign-hand-exchange");
        var skipped = Cold(game, registry);
        Choose(skipped, "decline");
        Require(Next(skipped) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } &&
            Hand(skipped, Participant).SequenceEqual(given) && !Facts<CurrentTurnHandExchangeDrawIssuedEvent>(skipped).Any(),
            "The ending player can decline before drawing or paying any cards.");

        Choose(game, "accept");
        var prompt = Next(game);
        var draw = game.CardMovements.Single(m => m.Reason.Value == reason + "draw");
        var gifts = game.CardMovements.Where(m => m.Reason.Value == reason + "gift").ToArray();
        var pooled = ownerHand.Concat(given).Append(draw.CardId).Order().ToArray();
        Require(draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(Participant) &&
            gifts.All(m => m.Sequence > draw.Sequence && m.From == CardLocation.Hand(Participant) && m.To == CardLocation.Hand(Owner)) &&
            gifts.Select(m => m.CardId).Order().SequenceEqual(given.Append(draw.CardId).Order()) &&
            Player(game, Participant).HandCount == 0 && Hand(game, Owner).Order().SequenceEqual(pooled) &&
            Facts<CurrentTurnHandExchangeReturnStartedEvent>(game).Single() == new CurrentTurnHandExchangeReturnStartedEvent(
                offer.FrameId, count, pooled.Length, count),
            "After the real draw, the full hand reaches Sima Lang and fixes the return amount on the original exchange.");
        Require(prompt is { PlayerSeat: Owner, IsPrivate: true } && prompt.SkillPrompt?.SkillId == skill &&
            prompt.ValidCardIds.Order().SequenceEqual(pooled) && game.CreateSnapshot(Participant).PendingDecision is null &&
            prompt.Choices.Any(c => Option(c) == DeclineReturn) == (hero == Hero),
            "Only the anniversary owner may decline the entire return, and only that owner sees the payment choices.");

        if (hero == Hero)
        {
            var keep = Cold(game, registry);
            Choose(keep, DeclineReturn);
            Require(Next(keep) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } &&
                Player(keep, Participant).HandCount == 0 && Hand(keep, Owner).Order().SequenceEqual(pooled) &&
                !keep.CardMovements.Any(m => m.Reason.Value == reason + "return") &&
                Facts<CurrentTurnHandExchangeResolvedEvent>(keep).Single() is { ReturnedCount: 0 } declined &&
                declined.FrameId == offer.FrameId && declined.FrozenGivenCount == count,
                "Declining leaves the completed gift intact and ends the exchange without any return movement.");
            AssertSame(keep, GameReplay.Replay(keep.CreateCheckpoint().Options, keep.AcceptedCommands, registry));
        }

        int[] payment = [ownerHand[0], .. given];
        Answer(game, c => c.Cards.SequenceEqual([payment[0]]));
        game = Cold(game, registry);
        var remaining = Next(game);
        Require(remaining.PlayerSeat == Owner && remaining.RequiredCardCount == count - 1 &&
            remaining.Choices.All(c => Option(c) != DeclineReturn && !c.Cards.Contains(payment[0])) &&
            !game.CardMovements.Any(m => m.Reason.Value == reason + "return") &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.Id == offer.FrameId).CurrentTurnHandExchange is
                { Stage: CurrentTurnHandExchangeStage.SelectingReturn } receipt && receipt.SelectedCardIds.SequenceEqual([payment[0]]),
            "The first selected original card commits to an exact return without paying early or retaining a decline option.");
        if (hero == Hero)
        {
            var stale = prompt.Choices.Single(c => Option(c) == DeclineReturn);
            var revision = game.Revision;
            Require(!game.Submit(new AnswerPromptCommand(Owner, remaining.PromptId, stale.Id, revision)).Accepted &&
                game.Revision == revision && P(game)?.PromptId == remaining.PromptId,
                "An expired decline choice cannot cancel the restored partial selection.");
        }
        foreach (var id in payment.Skip(1))
            Answer(game, c => c.Cards.SequenceEqual([id]));
        Require(Next(game).SkillPrompt?.SkillId == Watch &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.Id == offer.FrameId).CurrentTurnHandExchange is
                { Stage: CurrentTurnHandExchangeStage.ReturnChildren } && !Facts<CurrentTurnHandExchangeResolvedEvent>(game).Any(),
            "A real gain observer holds the fully paid return on the original frame.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == "continue");
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner },
            "The actual Ending finishes without a second payment or offer.");
        var returned = game.CardMovements.Where(m => m.Reason.Value == reason + "return").ToArray();
        Require(returned.Select(m => m.CardId).SequenceEqual(payment) &&
            returned.All(m => m.From == CardLocation.Hand(Owner) && m.To == CardLocation.Hand(Participant)) &&
            Hand(game, Participant).Order().SequenceEqual(payment.Order()) &&
            Hand(game, Owner).Order().SequenceEqual(pooled.Except(payment)) &&
            Facts<CurrentTurnHandExchangeResolvedEvent>(game).Single() == new CurrentTurnHandExchangeResolvedEvent(
                offer.FrameId, "returned", count, count),
            "Both editions return the chosen equal count once, including a card the owner held before the gift.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static CurrentTurnHandExchangeOfferedEvent RequireOffer(GameEngine game, int seat, string skill, string binding)
    {
        var prompt = Next(game);
        var offer = Facts<CurrentTurnHandExchangeOfferedEvent>(game).Single();
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        Require(prompt.PlayerSeat == seat && prompt.IsPrivate && prompt.SkillPrompt?.SkillId == skill &&
            prompt.Choices.Any(c => Option(c) == "accept") && offer.ParticipantSeat == seat &&
            offer.Source.OwnerSeat == Owner && offer.Source.SkillId == skill && offer.Source.BindingId == binding &&
            offer.ParentFrameId == ending.Id && ending.OwnerSeat == seat && ending.TurnNumber == offer.ActualTurnNumber,
            "The current turn owner gets a private choice from the correct Junbing source on that actual Ending.");
        return offer;
    }

    private static string? Option(PromptChoice c) => c.Parameters.GetValueOrDefault("option");
    private static void Choose(GameEngine game, string option) => Answer(game, c => Option(c) == option);
    private static void End(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Hand(GameEngine game, int seat) => Player(game, seat).Hand.Select(c => c.Id).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }
    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) &&
        JsonSerializer.Serialize(game.ResolutionStack) == JsonSerializer.Serialize(copy.ResolutionStack) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve the actual gifts, selected returns, pending frames and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string hero, int initialHand, bool wounded = false)
    {
        string[] generals = ["fixture:junbing-ending", hero, "fixture:junbing-next", "fixture:junbing-last"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, initialHand, wounded));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 17, PlayerCount = 4, HumanSeat = Participant,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, int initialHand, bool wounded) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-junbing", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Original, Hero);
            var skill = generals[Owner] == Hero ? Skill : OriginalSkill;
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"observe-return","window":"cardsGained",
                    "subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","optional":false,
                    "isSkillInvocation":false,"movementReasons":["skill-program.{{skill}}.OfferCurrentTurnHandExchange.return"],
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"received","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察返牌", description = "返牌后暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            var shown = catalog.Presentations[Watch];
            builder.AddSkill(new(Watch, shown.Name, shown.Description) { Program = catalog.Programs[Watch], ProgramPresentation = shown });
            builder.AddGeneral(new(generals[Participant], "结束阶段角色", "", Watch, "qun", 2) { InitialHp = wounded ? 1 : null });
            foreach (var peer in generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "", "standard:none", "shu", 4));
            builder.AddDeck(new(Deck, "郡兵实体牌", initialHand, 0, [new("standard:dodge", 24)]));
            builder.AddMode(new(Mode, "郡兵结束阶段", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
