using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlXiZhiCaiChouceJudgmentChecks
{
    private const string XiZhiCai = "ol:xi-zhi-cai", Xianfu = "ol:xianfu", Chouce = "ol:chouce";
    private const string Mode = "identity:ol-chouce-empty-judgment", Deck = "fixture:ol-chouce-empty-judgment-deck";
    private const string JudgmentReason = "skill.ol.chouce";
    private const int Attacker = 0, Owner = 1, Linked = 3;
    private static readonly string[] Generals = ["fixture:chouce-attacker", XiZhiCai, "fixture:chouce-peer", "fixture:chouce-linked"];

    internal static void ExhaustedJudgmentReturnsOriginalDamageAndSlashCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Attacker, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || prompt.SkillPrompt?.SkillId == Xianfu);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || prompt.SkillPrompt?.SkillId == Xianfu);
        }

        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Xianfu }, "The real Xi Zhi Cai selects his permanent Xianfu target at game start.");
        Answer(game, choice => choice.Targets.SequenceEqual([Linked]));
        Settle(game);
        Require(Facts<XianfuRelationArmedEvent>(game).Single().Grant.TargetSeat == Linked &&
            Enumerable.Range(0, 4).All(seat => game.CreateSnapshot(seat).Players[seat].HandCount == 1),
            "All four physical cards were dealt, and Xianfu links the untouched player.");

        var turn = game.State.TurnNumber;
        var hpBefore = game.State.Players[Owner].Hp;
        var slash = game.CreateSnapshot(Attacker).Players[Attacker].Hand.Single();
        Require(slash.Kind == CardKind.Slash, "The first Play actor has one physical Slash.");
        Accept(game, new PlayCardCommand(Attacker, slash.Id, [Owner], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge || IsChouce(prompt));
        if (P(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner })
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
            Reach(game, IsChouce);
        }

        var offer = P(game)!;
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slash.Id);
        var damage = game.ResolutionStack.OfType<DamageFrame>().Single();
        var window = game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single();
        var wound = Facts<DamageAppliedEvent>(game).Single();
        var zones = game.CreateCardZoneDiagnostics();
        Require(IsChouce(offer) && window.ParentFrameId == damage.Id &&
            window.Candidates[window.CandidateIndex].OccurrenceIndex == 0 && game.State.Players[Owner].Hp == hpBefore - 1 &&
            wound is { SourceSeat: Attacker, TargetSeat: Owner, Amount: 1 } && wound.SourceCardUseResolutionId == use.ResolutionId &&
            zones.Count == 4 && zones.Count(card => card.Location.Zone == CardZoneKind.Hand) == 3 &&
            zones.Single(card => card.CardId == slash.Id).Location == CardLocation.Processing &&
            zones.All(card => card.Location != CardLocation.DrawPile && card.Location != CardLocation.DiscardPile) &&
            Facts<CardUseFinishedEvent>(game).Length == 0,
            "The one real damage point offers Chouce while the paid Slash is still in Processing and both judgment source piles are empty.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == offer.PromptId && restored.ResolutionStack.Select(frame => frame.Id).SequenceEqual(game.ResolutionStack.Select(frame => frame.Id)) &&
            restored.CardMovements.SequenceEqual(game.CardMovements) && restored.CreateCardZoneDiagnostics().SequenceEqual(zones),
            "Cold replay preserves the original Chouce offer, damage cursor and physical card locations.");

        Activate(restored);
        Settle(restored);
        var issued = Facts<ChouceJudgmentIssuedEvent>(restored).Single();
        var request = Facts<JudgmentRequestedEvent>(restored).Single();
        var result = Facts<JudgmentResolvedEvent>(restored).Single();
        Require(issued.Receipt is { DamageTargetSeat: Owner, PointIndex: 0, Reason: JudgmentReason } &&
            issued.Receipt.DamageFrameId == damage.Id && issued.Receipt.DamageWindowId == window.Id && issued.Receipt.OriginalAttackId == use.ResolutionId &&
            request.ResolutionId == issued.Receipt.JudgmentFrameId && request.ParentResolutionId == issued.FrameId && request.TargetSeat == Owner && request.Reason == JudgmentReason &&
            result == new JudgmentResolvedEvent(request.ResolutionId, issued.FrameId, Owner, JudgmentReason,
                CardId: null, CardKind: null, Suit: null, Rank: null, Succeeded: false) &&
            Facts<ChouceJudgmentFrozenEvent>(restored).Length == 0 && Facts<ChouceOutcomeIssuedEvent>(restored).Length == 0 &&
            Facts<ChouceCompletedEvent>(restored).Single() == new ChouceCompletedEvent(issued.FrameId, result.ResolutionId, 0) &&
            Facts<ProgramBindingResolvedEvent>(restored).Single(fact => fact.FrameId == issued.FrameId) is
                { SkillId: Chouce, OwnerSeat: Owner, Window: SkillProgramTriggerWindow.AfterDamageApplied, Activated: true, Completed: true },
            "The original judgment returns a single explicit empty result, and the accepted Chouce point completes without a red or black effect.");

        var slashMoves = restored.CardMovements.Where(move => move.CardId == slash.Id &&
            (move.From == CardLocation.Hand(Attacker) || move.From == CardLocation.Processing)).ToArray();
        Require(slashMoves is [var payment, var retirement] && payment.To == CardLocation.Processing && payment.Reason == CardMoveReasons.Use &&
            retirement.From == CardLocation.Processing && retirement.To == CardLocation.DiscardPile && retirement.Reason == CardMoveReasons.UseFinished &&
            Facts<CardUseFinishedEvent>(restored).Single() == new CardUseFinishedEvent(use.ResolutionId, slash.Id, CardKind.Slash) &&
            Facts<DamageAppliedEvent>(restored).Single() == wound && Facts<AfterDamageEvent>(restored).Single().ResolutionId == damage.Id &&
            Facts<DamageTriggerWindowAdvancedEvent>(restored).Count(fact => fact.ResolutionId == window.Id && fact.Completed) == 1 &&
            Facts<XianfuEchoIssuedEvent>(restored).Length == 0 && restored.State.Players[Owner].Hp == hpBefore - 1 &&
            restored.State.TurnNumber == turn && restored.State.CurrentSeat == Attacker && restored.ResolutionStack.Count == 0,
            "The original damage and paid Slash each settle once, and the first player resumes the same actual Play.");
    }

    private static bool IsChouce(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Chouce } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-chouce-empty-judgment", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, XiZhiCai, "classic:guo-jia");
            foreach (var general in Generals.Where(general => general != XiZhiCai))
                builder.AddGeneral(new(general, "固定同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定四张杀", 1, 0, [new("standard:slash", 4)]));
            builder.AddMode(new(Mode, "筹策空判", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
