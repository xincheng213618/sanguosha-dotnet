using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;
using static DongWanJielingChecks;

internal static class DongWanShengduChecks
{
    private const string Skill = "card:shengdu";
    private const string TimingProbe = "fixture:shengdu-timing";
    private const int Owner = 0, Target = 1, OtherIssuer = 3;

    internal static void Timing()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Heart, 7), 48).ToArray();
        var (game, registry) = AtTurnStart(stock, 0, startFaceDown: true);
        AtPlay(game, Target);
        Require(!game.CreateSnapshot(Owner).Players[Owner].IsFaceDown &&
            game.Events.Any(e => e.Payload is TurnEndedEvent { ActorSeat: Owner }) &&
            !game.Events.Any(e => e.Payload is ActualDiscardRecoveryPhaseStartedEvent { Phase.ActorSeat: Owner }
                or ProgramBindingResolvedEvent { SkillId: Skill } or PlayerMarkerChangedEvent { Marker: PlayerMarkerKind.Shengdu }),
            "A face-down Dong Wan turns face up and skips her first turn without an offer, a mark or Preparation.");
        for (var seat = Target; seat <= OtherIssuer; ++seat)
        {
            AtPlay(game, seat);
            End(game, seat);
        }

        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill }, "Shengdu opens on the first playable turn.");
        Activate(game);
        var selection = Next(game);
        var parent = game.ResolutionStack.OfType<ForeignActualTurnStartWindowFrame>().Single();
        Require(selection.PlayerSeat == Owner && parent.OwnerSeat == Owner && parent.ActualTurnNumber == game.State.TurnNumber &&
            Frame(game).WindowContext is { Window: SkillProgramTriggerWindow.OwnActualTurnStarted } context &&
            context.ParentFrameId == parent.Id && parent.Contexts[parent.CandidateIndex].Window == context.Window &&
            parent.Candidates[parent.CandidateIndex] is { SkillId: Skill, OwnerSeat: Owner } &&
            Marks(game, Target) == 0 && !game.Events.Any(e => e.Payload is ActualDiscardRecoveryPhaseStartedEvent
                { Phase.ActorSeat: Owner, Phase.Kind: ActualDiscardRecoveryPhaseKind.Preparation }),
            "The pending target choice belongs to the frozen actual-turn window, before any Preparation has started.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Targets.SequenceEqual([Target]));
        var preparation = Next(game);
        var milestones = game.Events.Select(e => e.Payload).Where(e => e is
            PlayerMarkerChangedEvent { Marker: PlayerMarkerKind.Shengdu } or ActualDiscardRecoveryPhaseStartedEvent
                { Phase.ActorSeat: Owner, Phase.Kind: ActualDiscardRecoveryPhaseKind.Preparation }).ToArray();
        Require(preparation is { PlayerSeat: Owner, SkillPrompt.SkillId: TimingProbe } && Marks(game, Target) == 1 &&
            milestones is [PlayerMarkerChangedEvent { PlayerSeat: Target, Delta: 1 }, ActualDiscardRecoveryPhaseStartedEvent] &&
            !game.ResolutionStack.OfType<ForeignActualTurnStartWindowFrame>().Any(),
            "The mark is visible at Preparation and the actual-turn window has returned exactly once.");
        Skip(game);
        AtPlay(game, Owner);
        Replay(game, registry);
    }

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = AtTurnStart(stock, 2);
        var hand = Hand(probe, Owner);
        stock[hand[1] - 1] = new("standard:dodge", Suit.Diamond, 4);
        stock[hand[2] - 1] = new("standard:supply_shortage", Suit.Spade, 10);
        foreach (var seat in new[] { 1, 2, 3 })
            stock[Hand(probe, seat)[0] - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = AtTurnStart(stock, 2);
        var skipped = Cold(game, registry);
        Skip(skipped);
        AtPlay(skipped, Owner);
        Require(Enumerable.Range(0, 4).All(seat => Marks(skipped, seat) == 0), "Skipping Shengdu leaves all seats unmarked.");

        GiveMark(game, Owner);
        Require(Marks(game, Target) == 1, "The chosen other character receives one Shengdu.");
        DongWanJielingChecks.Convert(game, hand[0], hand[1], Target);
        Answer(game, choice => choice.Cards.Count == 1);
        AtPlay(game, Owner);
        Require(Marks(game, Target) == 2, "Dodging Jieling adds a second mark from the same issuer.");
        game = Cold(game, registry);
        ResolveDraw(game, drawn: 2, ownerReward: 4, remaining: 0);
        NextRound(game, secondIssuer: false);
        ResolveDraw(game, drawn: 2, ownerReward: 0, remaining: 0);
        Replay(game, registry);

        var (zero, zeroRegistry) = AtTurnStart(stock, 0);
        GiveMark(zero, Owner);
        ResolveDraw(zero, drawn: 0, ownerReward: 0, remaining: 1);
        Replay(zero, zeroRegistry);

        var (delayed, delayedRegistry) = AtTurnStart(stock, 2, "standard:yingzi", Skill);
        GiveMark(delayed, Owner);
        Play(delayed, Owner, hand[2], Target);
        AtPlay(delayed, Owner);
        ResolveDraw(delayed, drawn: 0, ownerReward: 0, remaining: 1);
        Require(delayed.Events.Any(e => e.Payload is DelayedCardResolvedEvent
            { TargetSeat: Target, CardKind: CardKind.SupplyShortage, SkippedDrawPhase: true }),
            "Supply Shortage actually skips Draw and preserves the mark.");
        NextRound(delayed, secondIssuer: true);
        Require(Marks(delayed, Target) == 2, "The retained mark and another issuer's mark coexist.");
        delayed = Cold(delayed, delayedRegistry);
        ResolveDraw(delayed, drawn: 3, ownerReward: 3, remaining: 0, otherReward: 3);
        Replay(delayed, delayedRegistry);
    }

    private static void GiveMark(GameEngine game, int issuer)
    {
        Require(Next(game) is { SkillPrompt.SkillId: Skill } offer && offer.PlayerSeat == issuer,
            "Shengdu is optional at the issuer's turn start.");
        Activate(game);
        var choose = Next(game);
        Require(choose.PlayerSeat == issuer && choose.Choices.Select(c => c.Targets.Single()).Order()
            .SequenceEqual(Enumerable.Range(0, 4).Where(seat => seat != issuer)),
            "Each other living character is selectable exactly once, excluding the issuer.");
        Answer(game, choice => choice.Targets.SequenceEqual([Target]));
        AtPlay(game, issuer);
    }

    private static void ResolveDraw(GameEngine game, int drawn, int ownerReward, int remaining, int otherReward = 0)
    {
        var start = game.CardMovements.Count;
        End(game, Owner);
        AtPlay(game, Target);
        int Draws(int seat) => game.CardMovements.Skip(start)
            .Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(seat));
        Require(Draws(Target) == drawn && Draws(Owner) == ownerReward && Draws(OtherIssuer) == otherReward &&
            Marks(game, Target) == remaining,
            $"For {drawn} actual draws, each issuer receives only their own reward ({ownerReward}, {otherReward}) and {remaining} marks remain.");
    }

    private static void NextRound(GameEngine game, bool secondIssuer)
    {
        End(game, Target);
        AtPlay(game, 2);
        End(game, 2);
        if (secondIssuer) GiveMark(game, OtherIssuer);
        else AtPlay(game, OtherIssuer);
        End(game, OtherIssuer);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill }, "Dong Wan receives a fresh optional turn-start offer.");
        Skip(game);
        AtPlay(game, Owner);
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    internal sealed class FaceDownOpening(IContentRegistryBuilder inner, string hero) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition definition)
        {
            if (definition.Id != hero) { inner.AddGeneral(definition); return; }
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{TimingProbe}}","revision":1,"triggers":[
                  {"id":"flip","window":"gameStarting","subject":"owner","optional":false,
                    "effects":[{"op":"turnOver","target":"owner"}]},
                  {"id":"prepare","window":"turnStartBeforeNormalFlow","subject":"owner","optional":true,
                    "condition":{"kind":"expression","expr":[">",["phaseCount","now","owner","preparation","entered"],0]},
                    "effects":[{"op":"draw","target":"owner","amount":1}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                    "{{TimingProbe}}":{"name":"翻面开局","description":"开局翻面，准备阶段可摸一张牌。"} } }
                """);
            inner.AddSkill(new(TimingProbe, "翻面开局", "开局翻面，准备阶段可摸一张牌。") { Program = catalog.Programs[TimingProbe] });
            inner.AddGeneral(definition with { AdditionalSkillIds = [..definition.AdditionalSkillIds ?? [], TimingProbe] });
        }

        public void AddSkill(ContentSkillDefinition definition) => inner.AddSkill(definition);
        public void AddCard(ContentCardDefinition definition) => inner.AddCard(definition);
        public void AddDeck(ContentDeckRecipe definition) => inner.AddDeck(definition);
        public void AddMode(ContentModeDefinition definition) => inner.AddMode(definition);
    }
}
