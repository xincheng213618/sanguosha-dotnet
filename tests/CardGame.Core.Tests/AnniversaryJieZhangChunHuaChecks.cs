using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieZhangChunHuaChecks
{
    private const string Hero = "card:anniversary-jie-zhang-chun-hua", Jueqing = "card:anniversary-jie-jueqing";
    private const string Locked = "classic:jueqing", Shangshi = "classic:shangshi";
    private const string Mode = "identity:classic-anniversary-jie-zhang-chun-hua", Deck = "fixture:anniversary-jie-jueqing-deck";
    private const int Actor = 0, Owner = 1, Target = 2;
    private static readonly string[] Generals = ["fixture:jueqing-actor", Hero, "fixture:jueqing-target", "fixture:jueqing-peer"];

    internal static void WineSlashDoublesAndRewritesCold()
    {
        var (game, registry, useId) = OfferWineSlash(wounded: false);
        var skipped = Cold(game, registry);
        Skip(skipped);
        RequirePlay(skipped, Owner);
        Require(View(skipped, Owner).Hp == 3 && Has(skipped, Jueqing) && !Has(skipped, Locked) &&
            !Facts<ProgramSkillHpLostEvent>(skipped).Any() && Facts<DamageAppliedEvent>(skipped).Single() is
                { SourceSeat: Owner, TargetSeat: Target, Amount: 2, RemainingHp: 4 },
            "Declining Jueqing leaves both the original Wine Slash and the optional skill unchanged.");
        Play(skipped, Owner, CardKind.Duel, Target);
        Require(Next(skipped).SkillPrompt?.SkillId == Jueqing, "The next Duel still offers the declined skill.");
        Skip(skipped);
        RequirePlay(skipped, Owner);

        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Shangshi } &&
            View(game, Owner) is { Hp: 1, HandCount: 1 } && View(game, Target).Hp == 6 &&
            Has(game, Jueqing) && !Has(game, Locked) && !Facts<DamageAppliedEvent>(game).Any(),
            "Paying two HP offers Shangshi before the pending hit and skill replacement.");
        var payment = Payment(game, useId);
        Require(game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Single().Change is
            { Kind: HpChangeKind.Loss, HpBefore: 3, HpAfter: 1, Amount: 2 } change && change.ParentFrameId == payment.FrameId,
            "Shangshi belongs to this Jueqing payment.");
        game = Cold(game, registry);
        Activate(game);
        RequirePlay(game, Owner);
        Require(View(game, Owner).HandCount == 2 && Facts<ProgramDrawCompletedEvent>(game).Single() is
            { RecipientSeat: Owner, RequestedCount: 1, ActualDrawCount: 1 },
            "Shangshi refills the remaining hand to two exactly once.");
        AssertDoubled(game, useId);

        game = Cold(game, registry);
        Play(game, Owner, CardKind.Duel, Target);
        RequirePlay(game, Owner, skipShangshi: true);
        Require(Facts<DamageReplacedWithHpLossEvent>(game).Single() is
            { PolicyOwnerSeat: Owner, TargetSeat: Target, Amount: 1, RemainingHp: 1 } loss &&
            Facts<CardUseDeclaredEvent>(game).Single(item => item.CardKind == CardKind.Duel).ResolutionId == loss.ParentResolutionId &&
            Facts<DamageAppliedEvent>(game).Count() == 1 && Facts<ProgramSkillHpLostEvent>(game).Single() == payment,
            "Only the later Duel becomes HP loss, without another payment or damage event.");
        ReplayFourViews(game, registry);
    }

    internal static void DyingPaymentResumesOriginalSlashCold()
    {
        var (game, registry, useId) = OfferWineSlash(wounded: true);
        var peach = View(game, Owner).Hand.Single(card => card.Kind == CardKind.Peach).Id;
        Activate(game);
        Require(NextWithoutShangshi(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner } &&
            View(game, Owner).Hp == 0 && View(game, Target).Hp == 6 && !Has(game, Locked),
            "The two-HP cost opens a rescue before either the Slash or the rewrite resolves.");
        var payment = Payment(game, useId);
        var dying = game.ResolutionStack.OfType<DyingFrame>().Single();
        Require(dying.ParentFrameId == payment.FrameId && dying.VictimSeat == Owner && dying.KillerSeat is null,
            "The source-free HP payment owns the Dying child.");
        DeclineRescueAfterPayment(Cold(game, registry), registry, useId);
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "peach" && choice.Cards.SequenceEqual([peach]));
        RequirePlay(game, Owner, skipShangshi: true);
        Require(Facts<DyingResolvedEvent>(game).Single(item => item.ResolutionId == dying.Id).Survived &&
            Facts<DyingResponseEvent>(game).Single(item => item.UsedPeach).PeachCardId == peach &&
            Facts<ProgramSkillHpLostEvent>(game).Single() == payment,
            "Self-rescue returns to the original payment without charging again.");
        AssertDoubled(game, useId);
        ReplayFourViews(game, registry);
    }

    internal static void ChainedDamageUsesRewrittenPolicyCold()
    {
        const int peer = 3;
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Diamond, 1), 32).ToArray();
        var cards = View(Start(stock).Game, Owner).Hand;
        stock[cards[0].Id - 1] = new("standard:iron_chain", Suit.Club, 10);
        stock[cards[1].Id - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = Start(stock);
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, P(game)!.PromptId));
        RequirePlay(game, Owner);
        var chain = game.GetLegalActions(Owner).First(a => a.CardId == cards[0].Id && a.TargetSeats.SequenceEqual([Target, peer]));
        Accept(game, new PlayCardCommand(Owner, chain.CardId!.Value, chain.TargetSeats, game.Revision, P(game)!.PromptId,
            chain.PlayedCardKind, chain.TargetCardId));
        RequirePlay(game, Owner);
        Play(game, Owner, CardKind.FireSlash, Target);
        Require(Next(game).SkillPrompt?.SkillId == Jueqing, "The direct fire damage offers Jueqing.");
        var later = Cold(game, registry);
        Skip(later);
        Require(Next(later).SkillPrompt?.SkillId == Jueqing &&
            later.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single().TargetSeat == peer,
            "Declining the original hit preserves a separate opportunity on the chained recipient.");
        Activate(later);
        RequirePlay(later, Owner);
        Require(Facts<DamageAppliedEvent>(later).Select(d => (d.TargetSeat, d.Amount)).SequenceEqual([(Target, 1), (peer, 2)]) &&
            !Facts<DamageReplacedWithHpLossEvent>(later).Any(), "Only the selected segment doubles.");
        ReplayFourViews(later, registry);

        Activate(game);
        RequirePlay(game, Owner);
        Require(Facts<DamageAppliedEvent>(game).Single() is { TargetSeat: Target, Amount: 2 } &&
            Facts<DamageReplacedWithHpLossEvent>(game).Single() is { TargetSeat: peer, PolicyOwnerSeat: Owner } &&
            Facts<ProgramSkillHpLostEvent>(game).Single().Amount == 1,
            "The first segment remains damage and the chained recipient observes the newly acquired policy.");
        ReplayFourViews(game, registry);
    }

    private static void DeclineRescueAfterPayment(GameEngine game, ContentRegistry registry, long useId)
    {
        for (var step = 0; step < 100 && !Facts<CardUseFinishedEvent>(game).Any(item => item.ResolutionId == useId); step++)
        {
            var prompt = P(game);
            if (prompt?.Kind == DecisionKind.RescueDying)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "let-die");
            else if (prompt?.SkillPrompt?.SkillId == Shangshi)
                Skip(game);
            else if (prompt is null)
                Accept(game, new AdvanceOneStepCommand(game.Revision));
            else
                throw new InvalidOperationException($"Unexpected {prompt.Kind} after declining rescue.");
        }
        Require(!View(game, Owner).IsAlive && !Has(game, Locked) &&
            Facts<DamageAppliedEvent>(game).Single(item => item.SourceCardUseResolutionId == useId) is
                { Amount: 4, TargetSeat: Target } &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == useId) == 1,
            "Death after the HP payment must preserve the paid damage increase without granting the dead owner a skill.");
        ReplayFourViews(game, registry);
    }

    private static ProgramSkillHpLostEvent Payment(GameEngine game, long useId)
    {
        var payment = Facts<ProgramSkillHpLostEvent>(game).Single();
        var window = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single();
        Require(payment is { SkillId: Jueqing, TargetSeat: Owner, Amount: 2 } &&
            window.ParentFrameId == useId && window.Amount == 2 &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.Id == payment.FrameId) is
                { SkillId: Jueqing, TriggerId: "double-and-rewrite", WindowContext: { } context } &&
            context.ParentFrameId == window.Id && context.Amount == 2,
            "The original two-point Slash remains pending on the exact paid Jueqing frame.");
        return payment;
    }

    private static void AssertDoubled(GameEngine game, long useId) =>
        Require(View(game, Owner).Hp == 1 && Has(game, Shangshi) && Has(game, Locked) && !Has(game, Jueqing) &&
            Facts<DamageAppliedEvent>(game).Single(item => item.SourceSeat == Owner) is
                { TargetSeat: Target, Amount: 4, RemainingHp: 2 } hit && hit.SourceCardUseResolutionId == useId &&
            !Facts<DamageReplacedWithHpLossEvent>(game).Any() &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == useId) == 1,
            "The same Wine Slash deals four damage once, and locked Jueqing replaces only the optional skill.");

    private static (GameEngine Game, ContentRegistry Registry, long UseId) OfferWineSlash(bool wounded)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Diamond, 1), 32).ToArray();
        var (probe, _) = Start(stock);
        var cards = View(probe, Owner).Hand;
        stock[cards[0].Id - 1] = new("standard:alcohol", Suit.Heart, 9);
        stock[cards[1].Id - 1] = new("standard:slash", Suit.Spade, 7);
        stock[cards[2].Id - 1] = wounded ? new("standard:peach", Suit.Heart, 3) : new("standard:duel", Suit.Spade, 1);
        if (wounded)
            stock[View(probe, Actor).Hand[0].Id - 1] = new("standard:slash", Suit.Spade, 8);
        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "wei" } general &&
            general.SkillIds.SequenceEqual([Jueqing, Shangshi]), "The anniversary edition reuses classic Shangshi.");
        if (wounded)
        {
            Play(game, Actor, CardKind.Slash, Owner);
            RequirePlay(game, Actor);
            Require(View(game, Owner).Hp == 2, "Incoming damage does not offer the outgoing Jueqing.");
        }
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, P(game)!.PromptId));
        RequirePlay(game, Owner);
        Play(game, Owner, CardKind.Alcohol);
        RequirePlay(game, Owner);
        Play(game, Owner, CardKind.Slash, Target);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Jueqing } &&
            game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single() is
                { SourceSeat: Owner, TargetSeat: Target, Amount: 2 },
            "A real Wine Slash offers the optional skill at two pending damage.");
        return (game, registry, game.ResolutionStack.OfType<CardUseFrame>().Single(use => use.CardKind == CardKind.Slash).Id);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static bool Has(GameEngine game, string skill) => View(game, Owner).Skills!.Any(item => item.ContentId == skill);
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static PendingDecision NextWithoutShangshi(GameEngine game)
    {
        var prompt = Next(game);
        for (var i = 0; i < 6 && prompt.SkillPrompt?.SkillId == Shangshi; i++)
        {
            Skip(game);
            prompt = Next(game);
        }
        return prompt;
    }

    private static void RequirePlay(GameEngine game, int seat, bool skipShangshi = false)
    {
        var prompt = skipShangshi ? NextWithoutShangshi(game) : Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat,
            $"Expected Play for seat {seat}, got {prompt.Kind}/{prompt.SkillPrompt?.SkillId} for seat {prompt.PlayerSeat}.");
    }

    private static void Play(GameEngine game, int seat, CardKind kind, int? target = null)
    {
        var card = View(game, seat).Hand.Single(item => item.Kind == kind);
        var action = game.GetLegalActions(seat).Single(item => item.CardId == card.Id &&
            (target is null || item.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(seat, card.Id, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves the paid cards and each private decision.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode, HumanSeat = Actor,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        RequirePlay(game, Actor);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-jueqing", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "classic:zhang-chun-hua", Hero);
            foreach (var peer in Generals.Where(id => id != Hero))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "界张春华回归牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界张春华回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
