using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJieDuJiChecks
{
    private const string Hero = "card:jie-du-ji", Skill = "card:jie-yingshi", Mode = "identity:classic-jie-du-ji";
    private static readonly string[] Seats = [Hero, "fixture:du-one", "fixture:du-two", "fixture:du-three"];

    internal static void Yingshi()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 6), 72).ToArray();
        var (probe, _) = Opening(stock);
        int shown = Hand(probe, 0)[0];
        int[] deck = Pile(probe);
        int[] matches = deck[..2];
        stock[shown - 1] = new("standard:slash", Suit.Club, 7);
        stock[deck[0] - 1] = new("standard:dodge", Suit.Club, 7);
        stock[deck[1] - 1] = new("standard:crossbow", Suit.Club, 7);
        stock[deck[2] - 1] = new("standard:slash", Suit.Club, 8);
        stock[deck[3] - 1] = new("standard:slash", Suit.Spade, 7);
        foreach (int victim in new[] { 1, 2 })
            stock[Hand(probe, victim)[0] - 1] = new("standard:dodge", Suit.Heart, 2);

        var (game, registry) = Opening(stock);
        Require(Next(game).SkillPrompt?.SkillId == Skill, "Yingshi is offered at the beginning of Play.");
        Activate(game);
        var offer = Next(game);
        Require(offer is { PlayerSeat: 0, IsPrivate: true } &&
            offer.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(Hand(game, 0)) &&
            Enumerable.Range(1, 3).All(i => game.CreateSnapshot(i) is { PendingDecision: null, PublicRevealedCards.Count: 0 }),
            "Before disclosure only Du Ji may inspect his hand-card choices.");
        Answer(game, c => c.Cards.SequenceEqual([shown]));
        Require(!Next(game).Choices.Any(c => c.Targets.Contains(0)), "The first target must be someone else.");
        foreach (var (actor, target) in new[] { (3, 1), (0, 2) })
        {
            var branch = Cold(game, registry);
            Answer(branch, c => c.Targets.SequenceEqual([target]));
            var candidates = Next(branch).Choices.SelectMany(c => c.Targets).ToHashSet();
            Require(Pile(branch).SequenceEqual(deck) && !candidates.Contains(target) && candidates.Contains(0) && candidates.Contains(actor) &&
                Enumerable.Range(0, 4).All(i => branch.CreateSnapshot(i).PublicRevealedCards
                    .Select(c => c.Id).ToHashSet().SetEquals([shown, .. matches])),
                "All seats see the shown card and both exact suit/rank matches before the second target is chosen.");
            branch = Cold(branch, registry);
            Answer(branch, c => c.Targets.SequenceEqual([actor]));
            var request = Next(branch);
            int payment = actor == 0 ? shown : Hand(branch, actor)[0];
            var payer = request.Choices.Single(c => c.Parameters.GetValueOrDefault("request-option") == "use" &&
                c.Cards.SequenceEqual([payment]));
            var identity = branch.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.SkillId == Skill).SlashRequest!.Identity;
            Require(request.IsPrivate && request.PlayerSeat == actor && branch.GetCombatDistance(actor, target) == 2 &&
                Enumerable.Range(0, 4).Where(i => i != actor).All(i => branch.CreateSnapshot(i).PendingDecision is null) &&
                identity.ActorSeat == actor && identity.Spec is { IgnoreDistance: true, CountsTowardSlashLimit: false } &&
                identity.Spec.CandidateSeats.SequenceEqual([target]) && payer.Targets.SequenceEqual([target]),
                "Only the selected actor can pay a distance-free, quota-free Slash at the chosen target.");
            long revision = branch.Revision;
            Require(!branch.Submit(new AnswerPromptCommand(target, request.PromptId, payer.Id, revision)).Accepted &&
                branch.Revision == revision, "The target cannot commit another player's Slash.");

            if (actor != 0)
            {
                var declined = Cold(branch, registry);
                Answer(declined, c => c.Parameters.GetValueOrDefault("request-option") == "decline");
                AtPlay(declined, 0);
                Require(Hand(declined, 0).Contains(shown) && Hand(declined, actor).Contains(payment) &&
                    Pile(declined).SequenceEqual(deck) && !Hand(declined, actor).Intersect(matches).Any() &&
                    !declined.Events.Any(e => e.Payload is CardUseDeclaredEvent),
                    "Declining preserves both hand cards and issues no reward or Slash.");
                Replay(declined, registry);
            }

            branch = Cold(branch, registry);
            Answer(branch, c => c.Id == payer.Id);
            Require(Next(branch) is { Kind: DecisionKind.RespondDodge } dodge && dodge.PlayerSeat == target &&
                !Hand(branch, actor).Contains(payment) && !Hand(branch, actor).Intersect(matches).Any() &&
                (actor == 0 || Hand(branch, 0).Contains(shown)),
                "The physical Slash is paid before the target may Dodge and before either reward is issued.");
            foreach (bool dodged in new[] { true, false })
            {
                var result = Cold(branch, registry);
                Answer(result, c => dodged ? c.Parameters.GetValueOrDefault("response") == "dodge" && c.Cards.Count == 1
                    : c.Cards.Count == 0);
                AtPlay(result, 0);
                var damage = result.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().ToArray();
                var hand = Hand(result, actor);
                Require(result.Events.Select(e => e.Payload).OfType<CardUseDeclaredEvent>()
                        .Count(e => e.CardId == payment && e.SourceSeat == actor) == 1 &&
                    (dodged ? damage.Length == 0 : damage.Length == 1 && damage[0].SourceSeat == actor &&
                        damage[0].TargetSeat == target && damage[0].Amount == 1) &&
                    hand.Contains(shown) && hand.Contains(matches[1]) == !dodged &&
                    hand.Contains(matches[0]) == (!dodged && target == 1) &&
                    Hand(result, target).Contains(matches[0]) == (!dodged && target == 2) &&
                    Pile(result).SequenceEqual(deck.Skip(dodged ? 0 : 2)) &&
                    (actor == 0 || !Hand(result, 0).Contains(shown)),
                    "The user receives the displayed card and, only on damage, matches still in the deck after nested draws.");
                if (actor == 0)
                {
                    var ordinary = result.GetLegalActions(0).Where(a => a.CardId == shown && a.Kind == LegalActionKind.Slash).ToArray();
                    Require(ordinary.Any(a => a.TargetSeats.Contains(1)) && ordinary.All(a => !a.TargetSeats.Contains(target)),
                        "Du Ji recovers his own displayed Slash with normal range and an unused Play quota.");
                }
                Replay(result, registry);
            }
        }
    }

    private static void Replay(GameEngine game, ContentRegistry registry)
    {
        Require(Enumerable.Range(0, 4).All(i => game.CreateSnapshot(i).PublicRevealedCards.Count == 0),
            "The temporary public display closes when the request ends.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static (GameEngine, ContentRegistry) Opening(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-du-ji", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            // Seat two draws the first matching card inside the damage window, before the Slash returns.
            const string draw = "fixture:du-draw";
            var catalog = SkillProgramCatalog.Load($$$"""
                {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[
                  {"id":"fixture:du-draw","revision":1,"triggers":[{"id":"on-hit","window":"afterDamageApplied",
                    "subject":"owner","damageOccurrence":"perDamage","optional":false,
                    "effects":[{"op":"draw","target":"owner","amount":1}]}]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                  "fixture:du-draw":{"name":"受伤摸牌","description":"受伤后摸一张牌。"}
                }}
                """);
            builder.AddSkill(new(draw, draw, "受伤摸牌") { Program = catalog.Programs[draw], ProgramPresentation = catalog.Presentations[draw] });
            foreach (var peer in Seats.Skip(1))
                builder.AddGeneral(new(peer, peer, "", peer == Seats[2] ? draw : "standard:none", "qun", 4));
            const string deck = "fixture:jie-du-ji-deck";
            builder.AddDeck(new(deck, "界杜畿实牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界杜畿", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
