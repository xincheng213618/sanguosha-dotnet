using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Lan;
using static BoundaryLiDianChecks;

internal static class HellPeachDyingChecks
{
    private const string Poison = "hell:fudu", Mode = "identity:classic-rescue-poison", Deck = "fixture:rescue-poison";
    private static readonly string[] Generals = ["fixture:responder", "fixture:poison", "fixture:first", "fixture:second"];

    internal static void CommittedRescueWaitsForAnotherDyingVictimCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:peach", Suit.Heart, 5), 28).ToArray();
        ContentRegistry Build() => ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var probe = Start(Build());
        int First(int seat) => probe.CreateSnapshot(seat).Players[seat].Hand[0].Id;
        stock[First(0) - 1] = new("standard:slash", Suit.Spade, 7);
        foreach (var seat in new[] { 2, 3 }) stock[First(seat) - 1] = new("standard:alcohol", Suit.Club, 9);
        var registry = Build();
        var game = Start(registry);
        var slash = game.GetLegalActions(0).Single(a => a.Kind == LegalActionKind.Slash && a.TargetSeats.SequenceEqual([1]));
        Accept(game, new PlayCardCommand(0, slash.CardId!.Value, [1], game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        while (Next(game) is not { Kind: DecisionKind.RescueDying, PlayerSeat: 0 })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "let-die" or "take-damage");
        var outer = game.ResolutionStack.OfType<DyingFrame>().Single();
        var prompt = P(game)!;
        var peach = prompt.Choices.First(choice => choice.Parameters.GetValueOrDefault("response") == "peach");
        var payment = peach.Cards.Single();
        var command = LanActions.CreateCommand(game, 0, new RoomInput(Guid.NewGuid(), game.Revision, prompt.PromptId.Value,
            "choice:" + peach.Id.Value));
        Accept(game, command);
        var childPrompt = Next(game);
        var dying = game.ResolutionStack.OfType<DyingFrame>().ToArray();
        var poison = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Poison);
        var rescue = game.ResolutionStack.OfType<CardUseFrame>().Single(use => use.DyingResponse?.ResolutionId == outer.Id);
        Require(dying.Length == 2 && dying[0].Id == outer.Id && dying[0].ResponderIndex == outer.ResponderIndex &&
            dying[0].NativeCursorSuspensions.Any(item => item.IssuerFrameId == poison.Id && item.Scope == NativeCursorScope.Dying) &&
            dying[1].ParentFrameId == poison.Id && dying[1].VictimSeat is 2 or 3 && dying[1].KillerSeat is null &&
            childPrompt.Kind == DecisionKind.RescueDying && childPrompt.PlayerSeat == dying[1].VictimSeat &&
            game.CreateSnapshot(0).PendingDecision is null && !LanActions.Describe(game, 0).Any() &&
            !game.Submit(command).Accepted && P(game)?.PromptId == childPrompt.PromptId &&
            !Facts<CardUseFinishedEvent>(game).Any(f => f.ResolutionId == rescue.Id),
            "Only the new victim receives the nested prompt while the original responder's paid Peach remains pending.");
        foreach (var save in new[] { true, false })
        {
            var resumed = Cold(game, registry);
            if (save) Answer(resumed, choice => choice.Parameters.GetValueOrDefault("response") == "alcohol");
            while (Next(resumed).Kind == DecisionKind.RescueDying)
                Answer(resumed, choice => choice.Parameters.GetValueOrDefault("response") == "let-die");
            var returns = Facts<DyingResolvedEvent>(resumed);
            Require(returns.Length == 2 && returns[0].ResolutionId == dying[1].Id && returns[0].Survived == save &&
                returns[1].ResolutionId == outer.Id && returns[1].Survived && resumed.CreateSnapshot(0).Players[1].Hp == 1 &&
                Facts<ProgramSkillHpLostEvent>(resumed).Count(e => e.FrameId == poison.Id) == 1 &&
                Facts<DyingResponseEvent>(resumed).Count(e => e.ResolutionId == outer.Id && e.PeachCardId == payment) == 1 &&
                Facts<CardUseFinishedEvent>(resumed).Count(e => e.ResolutionId == rescue.Id) == 1 &&
                resumed.CardMovements.Count(m => m.CardId == payment && m.From == CardLocation.Hand(0) && m.To == CardLocation.Processing) == 1 &&
                resumed.CardMovements.Count(m => m.CardId == payment && m.From == CardLocation.Processing && m.To == CardLocation.DiscardPile) == 1,
                "The nested rescue or death returns to the same poison and finishes the original Peach exactly once.");
            Cold(resumed, registry);
        }
    }

    private static T[] Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>().ToArray();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(copy.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(copy.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay must reproduce all private views, the original responder and every material movement.");
        return copy;
    }

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } p)
            Accept(game, new SelectGeneralCommand(p.PlayerSeat, Generals[p.PlayerSeat], game.Revision, p.PromptId));
        return game;
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-rescue-poison", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var bundle = CharacterFixtureContent.EmbeddedProgramBundle("hell-kings");
            var text = bundle.Presentations[Poison];
            builder.AddSkill(new(Poison, text.Name, text.Description)
                { Program = bundle.Programs[Poison], ProgramPresentation = text, Tags = SkillTag.Locked });
            for (var seat = 0; seat < 4; seat++)
                builder.AddGeneral(new(Generals[seat], "救援同桌", "supporter", seat == 1 ? Poison : "standard:none", "wei", seat == 0 ? 4 : 1));
            builder.AddDeck(new(Deck, "服毒救援", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "救援时服毒", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
