using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlKongShuLeiluanDrawReplacementChecks
{
    private const string Leiluan = "ol:leiluan", Zenrun = "ol:zenrun", Driver = "fixture:leiluan-damage";
    private const string Mode = "identity:classic-leiluan-draw", Deck = "fixture:leiluan-draw-deck";
    private const string DrawReason = "skill-program.kong-shu.leiluan.draw", GainReason = "skill-program.kong-shu.leiluan.gain";
    private const string TakeReason = "skill-program.sun-hong.zenrun.obtain", CompensationReason = "skill-program.sun-hong.zenrun.compensation";
    private const int Owner = 0, Target = 1, Donor = 2;
    private static readonly string[] Generals = ["fixture:leiluan-holder", "fixture:leiluan-target", "fixture:leiluan-donor", "fixture:leiluan-peer"];

    internal static void LastHandDrawAllowsZenrunBeforeCurrentTurnTrickAndDisableCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var starting = Hand(game, Owner);
        var donorCards = Hand(game, Donor);
        Require(starting.Length == 2 && donorCards.Length == 2, "The real deal provides two original owner materials and two foreign replacement materials.");
        var trick = starting[0];
        var cost = starting[1];
        var chain = game.GetLegalActions(Owner).First(action => action.CardId == trick && action.Kind == LegalActionKind.IronChain &&
            action.TargetSeats.SequenceEqual([Target]));
        Accept(game, new PlayCardCommand(Owner, trick, chain.TargetSeats, game.Revision, P(game)!.PromptId, CardKind.IronChain));
        Reach(game, OwnPlay);
        var phase = Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Single(fact => fact.Phase is
            { Kind: ActualDiscardRecoveryPhaseKind.Play, ActorSeat: Owner, ActualTurnOwnerSeat: Owner }).Phase;
        Require(Hand(game, Owner).SequenceEqual([cost]) && game.CreateSnapshot(Owner).Players.Where(player => player.IsChained)
                .Select(player => player.Seat).SequenceEqual([Target]) &&
            game.CardMovements.Any(move => move.CardId == trick && move.To == CardLocation.DiscardPile &&
                move.TurnNumber == phase.TurnNumber && move.Reason == CardMoveReasons.IronChainFinished),
            "The completed physical Iron Chain is a current-turn discarded Trick, and only one hand card remains at X=1.");

        var slash = game.GetLegalActions(Owner).Single(action => action.ProgramSkillId == Leiluan &&
            action.PlayedCardKind == CardKind.Slash && action.SelectableCardIds!.SequenceEqual([cost]) &&
            action.SelectableTargetSeats!.Contains(Target));
        Accept(game, new UseProgramSkillCommand(Owner, Leiluan, slash.ProgramActivationId!, [cost], [Target], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => ReplacementOffer(prompt) || TrickOffer(prompt) || Dodge(prompt) || OwnPlay(prompt));
        var issued = Facts<LeiluanBenefitIssuedEvent>(game).Single();
        var payment = Facts<LeiluanPaymentBoundEvent>(game).Single();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId);
        Require(payment.LastHand && payment.UseId == use.Id && payment.PaymentId == issued.PaymentId && payment.ActionId == issued.ActionId &&
            use.LeiluanPayments!.Single() is { Paid: true, LastHand: true, FrozenX: 1 } paid && paid.HandBefore.SequenceEqual([cost]) &&
            game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1,
            "One paid original Slash binds the last physical hand card to the once-issued Leiluan benefit.");
        Require(ReplacementOffer(P(game)!),
            $"Leiluan's paid Draw2 must offer the owner's eligible Zenrun during the original Play. " +
            $"Observed {CountMoves(game, DrawReason, Owner)} ordinary Leiluan pile draw(s), next prompt '{P(game)!.Prompt}'.");

        var attempt = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        Require(attempt is { Context: { RecipientSeat: Owner, RequestedCount: 2, ActualTurnOwnerSeat: Owner },
                Return.Kind: NativeDrawAttemptReturnKind.ProgramOperation } &&
            attempt.Context.ParentFrameId == issued.ProgramId && attempt.Context.ActualPhase == phase &&
            attempt.Context.Reason.Value == DrawReason && Hand(game, Owner).Length == 0,
            "The original last-hand program owns this unpaid Draw2 in the actual Play phase.");
        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => Branch(choice, "target")));
        Answer(game, choice => Branch(choice, "target") && choice.Targets.SequenceEqual([Donor]));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => Branch(choice, "pick")));
        for (var slot = 0; slot < 2; slot++)
        {
            Answer(game, choice => Branch(choice, "pick") && choice.Cards.Count == 0 &&
                choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) &&
                choice.Parameters.GetValueOrDefault("slot-index") == slot.ToString());
        }
        Answer(game, choice => Branch(choice, "take"));
        Reach(game, prompt => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Zenrun } && prompt.Choices.Any(choice => Branch(choice, "draw")));
        var replacement = Facts<ZenrunPaidEvent>(game).Single();
        var gained = Facts<ZenrunMaterialCommittedEvent>(game).Select(fact => fact.CardId).ToArray();
        Require(replacement.AttemptFrameId == attempt.Id && replacement.Phase == phase && replacement.SourceSeat == Donor && replacement.Count == 2 &&
            gained.Order().SequenceEqual(donorCards.Order()) &&
            game.CardMovements.Where(move => move.Reason.Value == TakeReason && move.From == CardLocation.Hand(Donor) &&
                move.To == CardLocation.Hand(Owner)).Select(move => move.CardId).Order().SequenceEqual(gained.Order()) &&
            !Facts<KongShuDrawIssuedEvent>(game).Any(fact => fact.FrameId == issued.ProgramId),
            "The donor's two opaque choices really replace the draw on the original attempt, before settlement or selection of the Trick.");

        game = Cold(game, content);
        Require(game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Id == attempt.Id).Replacement?.GainedIds
                .SequenceEqual(gained) == true && P(game)?.PlayerSeat == Donor,
            "Cold restore retains the exact replacement entities and donor's compensation choice.");
        Answer(game, choice => Branch(choice, "draw"));
        Reach(game, TrickOffer);

        var program = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == issued.ProgramId);
        var outcome = program.NativeOperationDrawReturns.Single(receipt => receipt.Outcome.AttemptFrameId == attempt.Id).Outcome;
        var settled = Facts<KongShuDrawIssuedEvent>(game).Single(fact => fact.FrameId == issued.ProgramId);
        Require(outcome.RequestedCount == 2 && outcome.RecipientSeat == Owner && outcome.ActualDrawIds.Count == 0 &&
            outcome.ReplacementGainedIds.SequenceEqual(gained) && settled.Requested == 2 && settled.Actual == 0 &&
            CountMoves(game, DrawReason, Owner) == 0 && CountMoves(game, CompensationReason, Donor) == 2 &&
            P(game)!.Choices.Where(choice => Branch(choice, "gain")).SelectMany(choice => choice.Cards).SequenceEqual([trick]) &&
            Facts<LeiluanDisabledEvent>(game).Length == 0,
            "After replacement and separate donor compensation, only the prior current-turn discard is offered. The pending Slash material never becomes a candidate early.");
        game = Cold(game, content);
        Answer(game, choice => Branch(choice, "gain") && choice.Cards.SequenceEqual([trick]));
        Reach(game, prompt => Dodge(prompt) || OwnPlay(prompt));
        if (Dodge(P(game)!))
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
        Reach(game, OwnPlay);

        Require(game.CardMovements.Count(move => move.CardId == trick && move.From == CardLocation.DiscardPile &&
                move.To == CardLocation.Hand(Owner) && move.Reason.Value == GainReason) == 1 &&
            Facts<LeiluanDisabledEvent>(game).Count(fact => fact.ProgramId == issued.ProgramId && fact.OwnerSeat == Owner) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id && fact.CardKind == CardKind.Slash) == 1 &&
            Hand(game, Owner).Contains(trick) && !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Leiluan),
            "The selected Trick moves once and the original Slash returns once. Another seat taking that Slash's damage leaves Leiluan disabled.");

        Accept(game, new UseProgramSkillCommand(Owner, Driver, "damage-self", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, OwnPlay);
        Require(Facts<DamageAppliedEvent>(game).Count(fact => fact.TargetSeat == Owner && fact.Amount == 1) == 1 &&
            game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Leiluan && action.PlayedCardKind == CardKind.Peach) &&
            !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Leiluan && action.PlayedCardKind is
                (CardKind.Slash or CardKind.FireSlash or CardKind.ThunderSlash)),
            "Actual damage to the owner re-enables Leiluan while the original round's used Slash name stays spent.");
    }

    private static bool OwnPlay(PendingDecision prompt) => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard };
    private static bool Dodge(PendingDecision prompt) => prompt is { PlayerSeat: Target, Kind: DecisionKind.RespondDodge };
    private static bool TrickOffer(PendingDecision prompt) => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice =>
        choice.Parameters.GetValueOrDefault("program-action") == "kong-shu" && Branch(choice, "gain"));
    private static bool ReplacementOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Zenrun } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool Branch(PromptChoice choice, string branch) => choice.Parameters.GetValueOrDefault("branch") == branch;
    private static int[] Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static int CountMoves(GameEngine game, string reason, int seat) => game.CardMovements.Count(move =>
        move.Reason.Value == reason && move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat));

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold preserves the real movements, original selections and per-seat privacy.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        Require(OwnPlay(P(game)!), "The combined skill holder reaches the first actual Play.");
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-kong-shu-leiluan-draw", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "ol:kong-shu");
            var bundle = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = bundle.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description)
                { Program = bundle.Programs[Zenrun], ProgramPresentation = zenrun });
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Driver}}","revision":1,
                "activations":[{"id":"damage-self","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                "effects":[{"op":"damage","target":"owner","amount":1}]}]}]}
                """;
            var labels = new Dictionary<string, object> { [Driver] = new { name = "实际伤害", description = "令拥有者受到一点伤害。" } };
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new
                { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = labels }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Generals[Owner], "累卵与谮润", "supporter", Leiluan, "qun", 4, [Zenrun, Driver]));
            foreach (var general in Generals.Skip(1))
                builder.AddGeneral(new(general, general, "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定累卵实体牌", 2, 0, []) { PhysicalCards = Enumerable.Repeat(
                new ContentDeckPhysicalCard("standard:iron_chain", Suit.Club, 8), 40).ToArray() });
            builder.AddMode(new(Mode, "累卵真实末手", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
