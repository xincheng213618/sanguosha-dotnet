using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardZhangKaiChecks
{
    private const string Hero = "card:zhang-kai", Skill = "card:xiangshu", Mode = "identity:classic-zhang-kai";
    private const string Driver = "fixture:zk-remove";
    private const int Actor = 0, Owner = 1;
    private static readonly string[] Seats = ["fixture:zk-actor", Hero, "fixture:zk-peer", "fixture:zk-other"];

    internal static void Rules()
    {
        var (shortHand, _) = Open(3);
        AtPlay(shortHand, Actor);
        var (inserted, otherRegistry) = Open(4, insertPlay: true);
        Require(Next(inserted).SkillPrompt?.SkillId == Skill, "An inserted Play has its own opening.");
        Activate(inserted);
        Next(inserted);
        Predict(inserted, 2);
        Finish(inserted);
        Require(Comparisons(inserted) == 1 && Next(inserted).SkillPrompt?.SkillId == Skill,
            "The inserted Play returns before the ordinary opening in this same turn.");
        Activate(inserted);
        Next(inserted);
        Predict(inserted, 4);
        Finish(inserted);
        Take(inserted, 4);
        Require(Comparisons(inserted) == 2 && inserted.State.Players[Actor].Hp == 3,
            "The ordinary phase compares its own declaration.");
        ReplayFourViews(inserted, otherRegistry);

        var (game, registry) = Open(4);
        Require(Hand(game, Actor).Length == game.State.Players[Actor].Hp &&
            Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill }, "Equality qualifies at the other player's Play start.");

        var declined = Cold(game, registry);
        Skip(declined);
        Finish(declined);
        AtPlay(declined, Owner);
        Require(Comparisons(declined) == 0, "Declining leaves no phase-end claim.");
        Activate(game);
        var options = Next(game);
        Require(options is { PlayerSeat: Owner, IsPrivate: true } && options.Choices.Count == 6 &&
            options.Choices.Select(c => c.Parameters["option"]).SequenceEqual(["0", "1", "2", "3", "4", "5"]) &&
            !game.Submit(new AnswerPromptCommand(Actor, options.PromptId, options.Choices[0].Id, game.Revision)).Accepted,
            "Only Zhang Kai can choose a number from zero through five.");

        var miss = Cold(game, registry);
        Predict(miss, 2);
        Finish(miss);
        AtPlay(miss, Owner);
        Require(Comparisons(miss) == 1 && Hand(miss, Actor).Length == 4 && miss.State.Players[Actor].Hp == 4,
            "The actor's hand count exceeds the declaration by two.");

        var close = Cold(game, registry);
        Predict(close, 5);
        Require(close.Log.Any(e => e is { Type: "XiangshuDeclared", ActorSeat: Owner, TargetSeat: Actor } &&
            e.Message.Contains('5')), "The unpaid number is announced.");
        Finish(close);
        Take(close, 4);
        Require(Hand(close, Actor).Length == 3 && Hand(close, Owner).Length == 5 && close.State.Players[Actor].Hp == 4,
            "A difference of one obtains a card without damage.");
        ReplayFourViews(close, registry);

        var zero = Cold(game, registry);
        Predict(zero, 0);
        foreach (var card in Hand(zero, Actor))
        {
            Play(zero, Actor, card, Actor);
            AtPlay(zero, Actor);
        }
        Finish(zero);
        AtPlay(zero, Owner);
        Require(zero.State.Players[Actor].Hp == 3 && Hand(zero, Owner).Length == 4,
            "A correct zero deals damage even when no card can be taken.");

        var cost = Hand(game, Owner)[0];
        Answer(game, c => c.Parameters["option"] == "3");
        game = Cold(game, registry);
        Require(Next(game) is { PlayerSeat: Owner, IsPrivate: true } && game.CreateSnapshot(Actor).PendingDecision is null,
            "The payment and prediction stay private until the owner decides.");
        Answer(game, c => c.Cards.SequenceEqual([cost]));
        AtPlay(game, Actor);
        Require(!game.Log.Any(e => e.Type == "XiangshuDeclared") &&
            game.CardMovements.Count(m => m.CardId == cost && m.From == CardLocation.Hand(Owner) && m.To == CardLocation.DiscardPile) == 1,
            "The hand payment conceals the declaration.");
        Play(game, Actor, Hand(game, Actor)[0], Actor);
        AtPlay(game, Actor);
        var lost = Cold(game, registry);
        Accept(lost, new UseProgramSkillCommand(Actor, Driver, "remove", [], [Owner], lost.Revision, Next(lost).PromptId));
        AtPlay(lost, Actor);
        Require(!lost.CreateSnapshot(Owner).Players[Owner].Skills!.Any(s => s.ContentId == Skill),
            "The only printed source was removed.");
        foreach (var branch in new[] { game, lost })
        {
            var actual = Cold(branch, registry);
            Finish(actual);
            actual = Cold(actual, registry);
            Take(actual, 3);
            var damage = actual.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().ToArray();
            Require(Hand(actual, Actor).Length == 2 && Hand(actual, Owner).Length == 4 &&
                damage is [{ SourceSeat: Owner, TargetSeat: Actor, Amount: 1 }] && Comparisons(actual) == 1,
                $"Expected one exact prediction after the gain. Lost source: {branch == lost}. " +
                $"Hands {Hand(actual, Actor).Length}/{Hand(actual, Owner).Length}, damage {damage.Length}, " +
                $"comparisons {Comparisons(actual)}, HP {actual.State.Players[Actor].Hp}.");
            ReplayFourViews(actual, registry);
        }
    }

    private static int Comparisons(GameEngine game) => game.Events.Count(e => e.Payload is ProgramBindingStartedEvent
        { OwnerSeat: Owner, SkillId: Skill, BindingId: "compare", Window: SkillProgramTriggerWindow.PlayEnding });

    private static void Predict(GameEngine game, int n)
    {
        Answer(game, c => c.Parameters["option"] == n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Next(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("option") == "public");
        AtPlay(game, Actor);
    }

    private static void Finish(GameEngine game)
    {
        AtPlay(game, Actor);
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, Next(game).PromptId));
        Next(game);
    }

    private static void Take(GameEngine game, int count)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.Choices.Count == count && prompt.Choices.All(c => c.Cards.Count == 0) &&
            game.State.Players[Actor].Hp == 4, $"Expected {count} opaque hand slots before damage. Saw {prompt.Kind} at {prompt.PlayerSeat}.");
        Answer(game, _ => true);
        AtPlay(game, Owner);
    }

    private static (GameEngine, ContentRegistry) Open(int opening, bool insertPlay = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(opening, insertPlay));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(int opening, bool insertPlay) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-zhang-kai", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var extra = insertPlay ? """
                "triggers":[{"id":"extra","window":"turnStartBeforeNormalFlow","subject":"owner","optional":false,
                  "usageScope":"game","usageLimit":1,
                  "effects":[{"op":"insertPhase","target":"owner","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}],
                """ : string.Empty;
            var catalog = SkillProgramCatalog.LoadCurrent($$$"""
                {"skills":[{"id":"{{{Driver}}}","revision":1,{{{extra}}}"activations":[{
                  "id":"remove","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,
                  "targetKind":"otherLiving","usesPerTurn":1,
                  "effects":[{"op":"skillState","target":"selectedTarget","action":"lose","match":{"skillIds":["{{{Skill}}}"]}}]
                }]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                  "{{{Driver}}}":{"name":"Remove","description":"Lose the last source of Xiangshu."}
                }}
                """);
            builder.AddSkill(new(Driver, Driver, Driver)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Seats[Actor], Seats[Actor], "", Driver, "wei", 3));
            foreach (var id in Seats[2..])
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:zk-deck";
            var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:iron_chain", Suit.Club, 6), 48).ToArray();
            builder.AddDeck(new(deck, "相鼠牌堆", opening, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "张闿", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
