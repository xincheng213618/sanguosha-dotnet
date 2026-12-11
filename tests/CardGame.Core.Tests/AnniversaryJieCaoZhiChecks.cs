using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieCaoZhiChecks
{
    private const string Hero = "card:anniversary-jie-cao-zhi", Jiushi = "card:anniversary-jie-jiushi";
    private const string Classic = "classic:cao-zhi", Original = "classic:jiushi";
    private const string Mode = "identity:classic-anniversary-jie-cao-zhi", Deck = "fixture:anniversary-jie-jiushi-deck";
    private const int Actor = 0, Owner = 1, Target = 2;

    internal static void PlayWineAddsOneSlashCold()
    {
        var stock = Stock();
        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "wei" } hero &&
            hero.SkillIds.SequenceEqual(["classic:luoying", Jiushi]),
            "Anniversary Cao Zhi reuses classic Luoying and binds the new Jiushi.");
        EndPlay(game, Actor);
        var wine = Wine(game);
        foreach (var flip in new[] { false, true })
        {
            var branch = Cold(game, registry);
            if (flip)
                VirtualWine(branch, Jiushi);
            else
                Play(branch, Owner, wine);
            RequirePlay(branch, Owner);
            Require(View(branch, Owner).IsFaceDown == flip &&
                View(branch, Owner).Hand.Any(card => card.Id == wine) == flip &&
                Facts<CardUseDeclaredEvent>(branch).Single(item => item.CardKind == CardKind.Alcohol).CardId == (flip ? 0 : wine),
                "The virtual Wine turns Cao Zhi over and leaves the physical Wine untouched. Physical Wine spends its own entity.");
            Slash(branch);
            branch = Cold(branch, registry);
            Slash(branch);
            RequireNoSlash(branch);
            Require(Facts<DamageAppliedEvent>(branch).Where(item => item.TargetSeat == Target)
                    .Select(item => item.Amount).SequenceEqual([2, 1]),
                "Each Wine grants one extra Slash, and only the first Slash receives its damage bonus.");
            if (!flip)
            {
                foreach (var seat in new[] { Owner, Target, 3, Actor })
                    EndPlay(branch, seat);
                Slash(branch);
                RequireNoSlash(branch);
            }
            ReplayFourViews(branch, registry);
        }

        var (classic, _) = Start(stock, Classic);
        EndPlay(classic, Actor);
        VirtualWine(classic, Original);
        RequirePlay(classic, Owner);
        Slash(classic);
        RequireNoSlash(classic);
        Require(View(classic, Owner).IsFaceDown && Facts<DamageAppliedEvent>(classic).Single().Amount == 2,
            "Classic Jiushi retains the virtual Wine and its damage bonus without granting extra Slashes.");
    }

    internal static void DyingWineCarriesToOwnTurnCold()
    {
        var (game, registry) = Start(Stock());
        var wine = Wine(game);
        for (var i = 0; i < 3; i++)
        {
            Duel(game);
            if (i < 2)
                RequirePlay(game, Actor);
        }
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Jiushi } dying &&
            dying.Choices.Any(item => item.Parameters.GetValueOrDefault("option-id") == "flip") &&
            View(game, Owner) is { Hp: 0, IsFaceDown: false } && game.CreateSnapshot(Actor).PendingDecision is null,
            "The third Duel wounds face-up Cao Zhi and offers his private Jiushi rescue.");
        var dyingId = game.ResolutionStack.OfType<DyingFrame>().Single().Id;
        foreach (var flip in new[] { false, true })
        {
            var branch = Cold(game, registry);
            Answer(branch, choice => choice.Parameters.GetValueOrDefault("option-id") == (flip ? "flip" : "pass"));
            if (!flip)
            {
                Require(Next(branch) is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner },
                    "Declining the virtual rescue still offers physical Wine on the same Dying frame.");
                Answer(branch, choice => choice.Parameters.GetValueOrDefault("response") == "alcohol" &&
                    choice.Cards.SequenceEqual([wine]));
            }
            RequirePlay(branch, Actor);
            Require(View(branch, Owner).ActiveEffects?.Count(effect => effect.SkillId == Jiushi &&
                effect.Expiry == ActivePlayerEffectExpiry.AffectedNextTurnEnd) == 1 &&
                Facts<TurnRuleModifierGrantedEvent>(branch).Count(fact => fact.Modifier.Source.SkillId == Jiushi &&
                    fact.Modifier.UntilAffectedTurnEnd && fact.Modifier.Amount == 1) == 1,
                "The pending Slash allowance is visible with the owner's actual turn end as its expiry.");
            Require(View(branch, Owner) is { Hp: 1 } owner && owner.IsFaceDown == flip &&
                owner.Hand.Any(card => card.Id == wine) == flip &&
                Facts<DyingResolvedEvent>(branch).Single(item => item.ResolutionId == dyingId).Survived &&
                (flip
                    ? Facts<ProgramDyingRescueEvent>(branch).Single() == new ProgramDyingRescueEvent(dyingId, Jiushi, Owner, Owner, 0, 1, 1)
                    : Facts<DyingResponseEvent>(branch).Single(item => item.UsedAlcohol).AlcoholCardId == wine),
                "The rescue resolves once. Turning face down during Dying cannot turn Cao Zhi back up on this same injury.");
            branch = Cold(branch, registry);
            if (flip)
            {
                Play(branch, Actor, View(branch, Actor).Hand.Single(card => card.Kind == CardKind.PeachGarden).Id);
                RequirePlay(branch, Actor);
                Duel(branch);
                Require(Next(branch) is { PlayerSeat: Owner, SkillPrompt.SkillId: Jiushi } &&
                    View(branch, Owner) is { Hp: 1, IsFaceDown: true },
                    "A later injury that begins and ends face down offers Jiushi.");
                branch = Cold(branch, registry);
                Activate(branch);
                RequirePlay(branch, Actor);
                Require(!View(branch, Owner).IsFaceDown, "Accepting the later offer turns Cao Zhi face up.");
            }
            EndPlay(branch, Actor);
            branch = Cold(branch, registry);
            Slash(branch);
            Slash(branch);
            RequireNoSlash(branch);
            Require(Facts<DamageAppliedEvent>(branch).Where(item => item.TargetSeat == Target)
                    .Select(item => item.Amount).SequenceEqual([1, 1]),
                "Off-turn rescue Wine grants exactly one extra Slash through the owner's Play without a damage bonus.");
            if (flip)
            {
                Play(branch, Owner, wine);
                RequirePlay(branch, Owner);
                branch = Cold(branch, registry);
                Slash(branch);
                RequireNoSlash(branch);
                Require(Facts<DamageAppliedEvent>(branch).Last().Amount == 2,
                    "The retained physical Wine stacks with the off-turn rescue, allowing a third empowered Slash.");
            }
            ReplayFourViews(branch, registry);
        }
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int Wine(GameEngine game) => View(game, Owner).Hand.Single(card => card.Kind == CardKind.Alcohol).Id;
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static void RequirePlay(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat,
            $"Expected Play for seat {seat}, got {prompt.Kind}/{prompt.SkillPrompt?.SkillId} for seat {prompt.PlayerSeat}.");
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        RequirePlay(game, (seat + 1) % game.PlayerCount);
    }

    private static void VirtualWine(GameEngine game, string skill) =>
        Accept(game, new UseProgramSkillCommand(Owner, skill, "virtual-alcohol", [], [], game.Revision, P(game)!.PromptId));

    private static void Play(GameEngine game, int seat, int card, int? target = null)
    {
        var action = game.GetLegalActions(seat).Single(item => item.CardId == card &&
            (target is null || item.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void Duel(GameEngine game)
    {
        Play(game, Actor, View(game, Actor).Hand.First(card => card.Kind == CardKind.Duel).Id, Owner);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner }, "Cao Zhi may answer the Duel.");
        Answer(game, choice => choice.Cards.Count == 0);
    }

    private static void Slash(GameEngine game)
    {
        var card = View(game, Owner).Hand.First(item => item.Kind == CardKind.Slash).Id;
        Require(game.GetLegalActions(Owner).Any(action => action.Kind == LegalActionKind.Slash &&
            action.CardId == card && action.TargetSeats.SequenceEqual([Target])),
            $"Expected a legal Slash against seat {Target} after {Facts<DamageAppliedEvent>(game).Count(hit => hit.SourceSeat == Owner)} previous hit(s).");
        Play(game, Owner, card, Target);
        RequirePlay(game, Owner);
    }

    private static void RequireNoSlash(GameEngine game) =>
        Require(View(game, Owner).Hand.Any(card => card.Kind == CardKind.Slash) &&
            !game.GetLegalActions(Owner).Any(action => action.Kind == LegalActionKind.Slash),
            "Another physical Slash remains in hand but the current quota is exhausted.");

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves Wine payments, turn effects and all four private views.");
        return restored;
    }

    private static ContentDeckPhysicalCard[] Stock()
    {
        var stock = Enumerable.Range(0, 36).Select(index =>
            new ContentDeckPhysicalCard("standard:slash", Suit.Spade, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var hand = View(probe, Actor).Hand;
        foreach (var card in hand.Take(4))
            stock[card.Id - 1] = new("standard:duel", Suit.Spade, 1);
        stock[hand[4].Id - 1] = new("standard:peach_garden", Suit.Heart, 7);
        stock[View(probe, Owner).Hand[0].Id - 1] = new("standard:alcohol", Suit.Heart, 9);
        return stock;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, string edition = Hero)
    {
        string[] generals = ["fixture:jiushi-actor", edition, "fixture:jiushi-target", "fixture:jiushi-peer"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode, HumanSeat = Actor,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        RequirePlay(game, Actor);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-jiushi", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Classic, Hero);
            foreach (var peer in generals.Where(id => id.StartsWith("fixture:", StringComparison.Ordinal)))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "界曹植酒诗回归牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界曹植酒诗回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
