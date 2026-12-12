using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJiangWanFeiYiChecks
{
    private const string Hero = "card:jiang-wan-fei-yi", Mode = "identity:classic-jiang-wan-fei-yi";
    private const string Shengxi = "card:shengxi", Shoucheng = "card:shoucheng";

    internal static void Loader()
    {
        var trigger = new
        {
            id = "help-empty-hand", window = "cardsMoved", subject = "owner", optional = true,
            sourceZones = new[] { "hand" }, movementOccurrence = "perOffTurnLastHandLoss", movementDiscardOnly = false,
            effects = new[] { new { op = "draw", target = "owner", targetRef = new { kind = "eventSource" }, amount = 2 } }
        };
        Load(trigger);
        Reject(trigger with { movementOccurrence = "perBatch" });
        Reject(trigger with { sourceZones = ["equipment"] });
        Reject(trigger with { movementDiscardOnly = true });
        Reject(trigger with { window = "cardsGained" });

        static void Reject(object value)
        {
            try { Load(value); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Unexpected hand-loss declaration accepted: {JsonSerializer.Serialize(value)}");
        }

        static void Load(object value) => SkillProgramCatalog.Load(JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.RulesSchemaVersion,
            skills = new[] { new { id = Shoucheng, revision = 1, triggers = new[] { value } } }
        }), JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
            skills = new Dictionary<string, object> { [Shoucheng] = new { name = "守成", description = "失去最后手牌" } }
        }));
    }

    internal static void Rules()
    {
        var (game, registry) = Open(0);
        LoseHand(game, 0, 1);
        OfferDraw(game, 0);
        game = Cold(game, registry);
        Skip(game);
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == 0, "Declining leaves the first holder empty and preserves the opportunity.");

        LoseHand(game, 0, 2);
        OfferDraw(game, 0);
        Activate(game);
        AtPlay(game, 0);
        Require(Hand(game, 2).Length == 2 && Hand(game, 0).Length == 1,
            "Two cards go to the actual holder, never the acting player.");
        LoseHand(game, 0, 3);
        AtPlay(game, 0);
        Require(Hand(game, 3).Length == 0, "One acceptance exhausts the quota across all holders this turn.");
        End(game, 0);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Shengxi },
            "Removing three cards without dealing damage qualifies at the owner's ending.");
        var pass = Cold(game, registry);
        Skip(pass);
        AtPlay(pass, 1);
        Require(Hand(pass, 0).Length == 0, "Shengxi is optional.");
        Activate(game);
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == 2, "Shengxi draws exactly two after discard.");
        ReplayFourViews(game, registry);

        var (self, selfRegistry) = Open(1);
        LoseHand(self, 0, 1);
        OfferDraw(self, 1);
        Activate(self);
        AtPlay(self, 0);
        Require(Hand(self, 1).Length == 2, "The skill owner may draw on losing their own last hand card off turn.");
        End(self, 0);
        AtPlay(self, 1);
        LoseHand(self, 1, 2);
        OfferDraw(self, 1);
        Activate(self);
        AtPlay(self, 1);
        Require(Hand(self, 2).Length == 2, "The next actual turn grants a new opportunity.");
        ReplayFourViews(self, selfRegistry);

        var (damage, _) = Open(0, "standard:slash", 0);
        Play(damage, 0, Hand(damage, 0).Single(), 1);
        if (Next(damage).Kind == DecisionKind.RespondDodge)
            Answer(damage, choice => choice.Cards.Count == 0);
        AtPlay(damage, 0);
        End(damage, 0);
        AtPlay(damage, 1);
        Require(Hand(damage, 0).Length == 0 && damage.State.Players[1].Hp == 3, "Actual damage prevents Shengxi.");
    }

    private static void LoseHand(GameEngine game, int actor, int holder)
    {
        Require(Hand(game, holder).Length == 1, "Dismantlement targets a single remaining card.");
        Play(game, actor, Hand(game, actor)[0], holder);
        Require(Next(game).Kind == DecisionKind.SelectTargetCard, "Dismantlement requests a real card.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
    }

    private static void OfferDraw(GameEngine game, int owner)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == owner && prompt.SkillPrompt?.SkillId == Shoucheng &&
            game.CreateSnapshot((owner + 1) % 4).PendingDecision is null,
            $"Only the owner receives the off-turn benefit decision. Saw {prompt.Kind} {prompt.SkillPrompt?.SkillId}.");
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static (GameEngine, ContentRegistry) Open(int owner, string card = "standard:dismantlement", int draw = 2)
    {
        var seats = Enumerable.Range(0, 4).Select(i => i == owner ? Hero : $"fixture:shoucheng-{i}").ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(seats, card, draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(string[] seats, string card, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shoucheng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in seats.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:shoucheng-deck";
            builder.AddDeck(new(deck, "守成牌堆", 1, draw, [new(card, 36)]));
            builder.AddMode(new(Mode, "蒋琬费祎", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: seats));
        }
    }
}
