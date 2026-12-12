using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardZangBaChecks
{
    private const string Hero = "card:zang-ba", Skill = "card:hengjiang", Mode = "identity:classic-zang-ba";
    private const string Driver = "fixture:zb-remove";
    private const int Actor = 0, Owner = 1;
    private static readonly string[] Seats = ["fixture:zb-actor", Hero, "fixture:zb-peer", "fixture:zb-other"];

    internal static void Rules()
    {
        CheckBranch(4, discarded: false);
        CheckBranch(6, discarded: true);
    }

    private static void CheckBranch(int opening, bool discarded)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 48).ToArray();
        var (probe, _) = Start(stock, opening);
        var hand = Hand(probe, Actor);
        stock[hand[0] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Start(stock, opening);
        Require(registry.Generals[Hero] is { Gender: GeneralGender.Male, BaseHp: 4, FactionId: "wei" } hero &&
            hero.SkillIds.SequenceEqual([Skill]), "Zang Ba has the single classic Hengjiang.");
        var limit = Limit(game);
        Play(game, Actor, hand[0]);
        AtPlay(game, Actor);
        Play(game, Actor, hand[1], Owner);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner }, "A real Slash must reach Zang Ba.");
        Answer(game, c => c.Cards.Count == 0);
        Offer(game);
        Require(game.State.Players[Owner].Hp == 2 && Limit(game) == limit &&
            game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single().Amount == 2,
            "A single two-point injury offers its first point before reducing the hand limit.");

        if (!discarded)
        {
            var pass = Cold(game, registry);
            Skip(pass);
            Offer(pass);
            var once = Cold(pass, registry);
            Skip(pass);
            AtPlay(pass, Actor);
            End(pass, Actor);
            Require(Hand(pass, Owner).Length == opening && Rewards(pass) == 0, "Two passes give no reward.");
            Activate(once);
            AtPlay(once, Actor);
            Require(Limit(once) == limit - 1, "Only the second damage point was accepted.");
            End(once, Actor);
            Require(Hand(once, Owner).Length == opening + 1 && Rewards(once) == 1,
                "The accepted count excludes a declined point of the same hit.");
        }

        Activate(game);
        Offer(game);
        Require(Limit(game) == limit - 1, "The penalty applies to the actual turn owner immediately.");
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, Actor);
        Require(Limit(game) == limit - 2 && Hand(game, Owner).Length == opening && Rewards(game) == 0 &&
            game.Events.Count(e => e.Payload is TurnRuleModifierGrantedEvent
                { Modifier: { Source.SkillId: Skill, AffectedSeat: Actor, Amount: -1, Query: SkillRuleQuery.HandLimit } }) == 2,
            "Each accepted occurrence issues one reduction. No draw happens before the actual turn ends.");
        if (!discarded)
        {
            var lost = Cold(game, registry);
            Accept(lost, new UseProgramSkillCommand(Actor, Driver, "remove", [], [Owner], lost.Revision, Next(lost).PromptId));
            AtPlay(lost, Actor);
            Require(lost.Events.Any(e => e.Payload is SkillStateChangedEvent
                { Seat: Owner, Action: SkillStateAction.Lose, SkillId: Skill }) &&
                !lost.CreateSnapshot(Owner).Players[Owner].Skills!.Any(s => s.ContentId == Skill) &&
                Limit(lost) == limit - 2, "Removing the last source cannot revoke the two already issued reductions.");
            lost = Cold(lost, registry);
            End(lost, Actor);
            Require(Hand(lost, Owner).Length == opening + 2 && Rewards(lost) == 1,
                "The issued reward reaches the living owner once, even without a remaining after-turn skill.");
            ReplayFourViews(lost, registry);
        }
        game = Cold(game, registry);
        End(game, Actor);
        Require(game.Events.Any(e => e.Payload is NativeLogicalDiscardInvocationRecordedEvent
            { ExecutorSeat: Actor, ActualCount: > 0, Phase.Kind: ActualDiscardRecoveryPhaseKind.Discard }) == discarded,
            "The two branches differ by an actual phase discard, independent of the earlier plays.");
        var grants = game.Events.Select(e => e.Payload).OfType<TurnRuleModifierGrantedEvent>()
            .Where(e => e.Modifier.Source.SkillId == Skill).Select(e => e.Modifier.GrantSequence).ToArray();
        Require(Hand(game, Actor).Length == Math.Min(opening - 2, limit - 2) &&
            game.Events.Any(e => e.Payload is TurnCardUseEffectsExpiredEvent { TurnSeat: Actor } expired &&
                grants.All(expired.GrantSequences.Contains)) &&
            Hand(game, Owner).Length == opening + (discarded ? 1 : 2) && Rewards(game) == 1,
            "Hengjiang draws once, for one card after a discard or the accepted count otherwise. Both penalties expire.");
        End(game, Owner);
        Require(Rewards(game) == 1, "The reward cannot leak into the next turn.");
        ReplayFourViews(game, registry);
    }

    private static int Limit(GameEngine game) => game.CreateSnapshot(Actor).Players[Actor].HandLimit ??
        throw new InvalidOperationException("Expected an active turn owner with a hand limit.");

    private static int Rewards(GameEngine game) => game.Events.Count(e => e.Payload is ProgramBindingStartedEvent
        { SkillId: Skill, BindingId: "reward", OwnerSeat: Owner, Window: SkillProgramTriggerWindow.AfterTurnEnded });

    private static void Offer(GameEngine game) =>
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill }, "Zang Ba decides each damage point separately.");

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        AtPlay(game, seat + 1);
    }

    private static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock, int opening)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, opening));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, Actor);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int opening) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-zang-ba", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.LoadCurrent($$$"""
                {"skills":[{"id":"{{{Driver}}}","revision":1,"activations":[{
                  "id":"remove","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,
                  "targetKind":"otherLiving","usesPerTurn":1,
                  "effects":[{"op":"skillState","target":"selectedTarget","action":"lose","match":{"skillIds":["{{{Skill}}}"]}}]
                }]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                  "{{{Driver}}}":{"name":"Remove","description":"Lose the last source of Hengjiang."}
                }}
                """);
            builder.AddSkill(new(Driver, Driver, Driver)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Seats[Actor], Seats[Actor], "", Driver, "wei", 4));
            foreach (var id in Seats[2..])
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:zang-ba-deck";
            builder.AddDeck(new(deck, "横江牌堆", opening, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "臧霸", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
