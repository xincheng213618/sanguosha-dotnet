using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class PublicPileRequestedSlashChecks
{
    private const string Mode = "identity:classic-public-pile-request", Luanwu = "classic:luanwu";
    private static readonly string[] Generals =
        ["classic:liu-feng", "classic:jia-xu", "fixture:public-pile-far", "fixture:public-pile-near"];

    internal static void LuanwuUsesForeignPileWithoutHandSlashCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(P(game)!.SkillPrompt?.SkillId == "classic:xiansi", "Liu Feng opens the real preparation trigger.");
        Activate(game);
        Require(Next(game).Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "public-pile-collection"),
            "The two costs come from Liu Feng's normal collection prompt.");
        Answer(game, c => c.Targets.SequenceEqual([2, 3]));
        Settle(game);
        var pile = Inverses(game);
        var hand = View(game, 3).Hand.Select(card => card.Id).ToArray();
        var hp = Enumerable.Range(0, 4).Select(seat => View(game, seat).Hp).ToArray();
        Require(pile.Length == 2 && View(game, 3).Hand.All(card => card.Kind == CardKind.Dodge),
            "The neighbor has no physical Slash and Liu Feng has exactly two Inverses.");
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 }, "Jia Xu reaches his Play phase.");
        Accept(game, new UseProgramSkillCommand(1, Luanwu, "force-nearest-slash", [], [], game.Revision, P(game)!.PromptId));

        var prompt = Next(game);
        Require(prompt is { PlayerSeat: 3, IsPrivate: true, SkillPrompt.SkillId: Luanwu } &&
            View(game, 2).Hp == hp[2] - 1 && View(game, 3).Hp == hp[3] &&
            prompt.Choices.Where(IsPileSlash).ToArray() is [var choice] &&
            choice.Cards.Order().SequenceEqual(pile) && choice.Targets.SequenceEqual([0]) &&
            Inverses(game).SequenceEqual(pile),
            "The distant actor loses HP. Only the neighbor may spend both public cards, targeting their owner.");
        var original = Frame(game).SlashRequest!.Identity;
        Require(original.ActorSeat == 3 && original.Spec.TargetSource == ProgramSlashRequestTargetSource.NearestLiving &&
            original.Source.SkillId == Luanwu && Frame(game).SlashRequest!.Acceptance is null,
            "The unpaid offer belongs to the current Luanwu participant.");

        var declined = Restore(game);
        Answer(declined, c => c.Parameters.GetValueOrDefault("program-action") == "request-slash-nearest-decline");
        Require(Next(declined) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 } &&
            View(declined, 3).Hp == hp[3] - 1 && Inverses(declined).SequenceEqual(pile),
            "Declining loses HP without moving either Inverse.");

        game = Restore(game);
        Answer(game, IsPileSlash);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 } && Inverses(game).Length == 0,
            "The two Inverses are spent before the ordinary Dodge response.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single();
        Require(use is { CardId: 0, PhysicalCardIds.Count: 0, ProgramSlashRequestExecution: { } execution,
                Action: { Type: CardActionType.Use, ActorSeat: 3, EffectiveKind: CardKind.Slash } action } &&
            execution.ProgramFrameId == original.FrameId && execution.UseFrameId == use.Id && execution.CardActionId == action.ActionId &&
            execution.Acceptance.Identity == original && execution.Acceptance.TargetSeat == 0 &&
            Frame(game).SlashRequest?.Acceptance == execution.Acceptance &&
            action.TargetSeats.SequenceEqual([0]) && action.ConversionChain is
                [{ SkillId: "classic:xiansi", OwnerSeat: 0, BindingId: "public-pile-slash" }] &&
            action.PhysicalCards.All(cost => cost.From == CardLocation.Authority(0)) &&
            action.PhysicalCards.Select(cost => cost.CardId).Order().SequenceEqual(pile),
            "Luanwu owns the accepted request while Xiansi supplies the virtual Slash and its two public costs.");
        game = Restore(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "dodge" && c.Cards.Count == 1);
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 } &&
            View(game, 3).Hand.Select(card => card.Id).SequenceEqual(hand) && View(game, 3).Hp == hp[3] &&
            View(game, 2).Hp == hp[2] - 1 && View(game, 0).Hp == hp[0] - 1 &&
            !game.Events.Any(e => e.Payload is DamageAppliedEvent) &&
            game.Events.Count(e => e.Payload is CardUseFinishedEvent finished && finished.ResolutionId == use.Id) == 1 &&
            game.CardMovements.Where(move => move.From == CardLocation.Authority(0) && move.To == CardLocation.DiscardPile)
                .Select(move => move.CardId).Order().SequenceEqual(pile),
            "A dodged Slash still satisfies the request. Luanwu continues with Liu Feng and charges each cost once.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        GameEngine Restore(GameEngine source)
        {
            var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(source.CreateCheckpoint())), registry);
            AssertSame(source, copy);
            return copy;
        }
    }

    private static bool IsPileSlash(PromptChoice choice) =>
        choice.Parameters.GetValueOrDefault("program-action") == "public-pile-requested-slash";
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Inverses(GameEngine game) => game.CreateSnapshot(3).Players[0].AuthorityCards!.Select(card => card.Id).Order().ToArray();
    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "All four views, pending choices and physical payments survive restoration and replay.");

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-public-pile-request", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[0], Generals[1]);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            const string deck = "fixture:public-pile-request-deck";
            builder.AddDeck(new(deck, "全闪牌堆", 4, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 32).ToArray() });
            builder.AddMode(new(Mode, "乱武与陷嗣", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
