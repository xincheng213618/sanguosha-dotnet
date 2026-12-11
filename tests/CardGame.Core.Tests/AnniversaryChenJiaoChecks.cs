using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryChenJiaoChecks
{
    private const string General = "card:chen-jiao";
    private const string Xieshou = "card:xieshou";
    private const string Qingyan = "card:chen-jiao-qingyan";
    private const string Qizi = "card:qizi";
    private const string Chain = "standard:iron_chain";
    private const string Duel = "standard:duel";
    private const string Mode = "identity:classic-anniversary-chen-jiao";
    private const string Deck = "fixture:anniversary-chen-jiao-deck";
    private const int Actor = 0, Owner = 1, Nearby = 3, Remote = 4;
    private static readonly string[] Generals = ["fixture:chen-jiao-actor", General, "fixture:chen-jiao-second",
        "fixture:chen-jiao-nearby", "fixture:chen-jiao-remote", "fixture:chen-jiao-last"];

    internal static void NearbyDamageGivesVictimChoice()
    {
        var (game, registry) = Start(3, [new(Chain, Suit.Heart, 1), .. Duels(3)]);
        Require(registry.Generals[General] is { BaseHp: 3, FactionId: "wei" } definition &&
            definition.SkillIds.SequenceEqual([Xieshou, Qingyan, Qizi]), "Select the three-HP Wei edition with all three registered skills.");

        Play(game, LegalActionKind.Duel, Remote);
        ReachDecision(game, prompt => IsActorPlay(prompt) || IsSkill(prompt, Xieshou));
        Require(IsActorPlay(Prompt(game)!) && View(game, Remote).Hp == 2,
            "Receiving real damage beyond Chen Jiao's distance two does not offer Xieshou.");

        Play(game, LegalActionKind.IronChain, Nearby);
        ReachDecision(game, IsActorPlay);
        Require(View(game, Nearby).IsChained, "The nearby victim starts chained through a real Iron Chain use.");
        Play(game, LegalActionKind.Duel, Nearby);
        ReachDecision(game, prompt => IsSkill(prompt, Xieshou) || IsActorPlay(prompt));
        Require(Prompt(game) is { PlayerSeat: Owner } offer && IsSkill(offer, Xieshou) && View(game, Nearby).Hp == 2,
            "Xieshou offers the owner a choice after the nearby victim actually takes damage.");
        AnswerChoice(game, choice => HasAction(choice, "activate"));
        ReachDecision(game, prompt => IsSkill(prompt, Xieshou) && prompt.Choices.Any(choice => HasOption(choice, "recover")));
        var priorHand = View(game, Nearby).HandCount;
        Require(Prompt(game)!.PlayerSeat == Nearby && Prompt(game)!.Choices.Any(choice => HasOption(choice, "reset-and-draw")),
            "The injured player owns the recovery or restoration decision.");

        var recovery = Cold(game, registry);
        AnswerChoice(recovery, choice => HasOption(choice, "recover"));
        ReachDecision(recovery, IsActorPlay);
        Require(View(recovery, Nearby) is { Hp: 3, IsChained: true, HandCount: var recoveredHand } && recoveredHand == priorHand,
            "Recovery restores one health and preserves the injured player's hand and chain.");

        game = Cold(game, registry);
        AnswerChoice(game, choice => HasOption(choice, "reset-and-draw"));
        ReachDecision(game, IsActorPlay);
        Require(View(game, Nearby) is { Hp: 2, IsChained: false, IsFaceDown: false, HandCount: var resetHand } && resetHand == priorHand + 2,
            "Restoration removes the chain, keeps the face-up state and draws two without recovering health.");
        Play(game, LegalActionKind.Duel, Nearby);
        ReachDecision(game, prompt => IsActorPlay(prompt) || IsSkill(prompt, Xieshou));
        Require(IsActorPlay(Prompt(game)!) && View(game, Nearby).Hp == 1, "The next real damage in the same turn cannot spend Xieshou again.");
        ReachOwnerTurn(game);
        Require(View(game, Owner).HandLimit == 2, "Xieshou's hand-limit reduction persists to the next seat's actual turn.");
        Cold(game, registry);
    }

    internal static void BlackTargetsUseCurrentHpAndHandLimit()
    {
        var (game, registry) = Start(3, [new(Duel, Suit.Heart, 1), new("standard:dismantlement", Suit.Club, 2),
            new(Chain, Suit.Spade, 3), new(Chain, Suit.Club, 4)]);
        Play(game, LegalActionKind.Duel, Owner);
        ReachDecision(game, prompt => IsSkill(prompt, Qingyan) || IsSkill(prompt, Xieshou));
        Require(Prompt(game) is { PlayerSeat: Owner } offer && IsSkill(offer, Xieshou) &&
            View(game, Owner) is { Hp: 2, MaxHp: 3, HandCount: 1 },
            "Red targeting opens no Qingyan offer and damages Chen Jiao while keeping his opening hand.");
        AnswerChoice(game, choice => HasAction(choice, "skip"));
        ReachDecision(game, IsActorPlay);

        Play(game, LegalActionKind.Dismantlement, Owner);
        ReachDecision(game, prompt => IsSkill(prompt, Qingyan) || IsActorPlay(prompt));
        Require(Prompt(game) is { PlayerSeat: Owner } drawOffer && IsSkill(drawOffer, Qingyan) && View(game, Owner).HandCount == 1,
            "The first black target offers Qingyan before that card resolves.");
        AnswerChoice(game, choice => HasAction(choice, "activate"));
        ReachDecision(game, prompt => prompt.Kind == DecisionKind.SelectTargetCard || IsSkill(prompt, Qingyan));
        Require(Prompt(game) is { Kind: DecisionKind.SelectTargetCard, PlayerSeat: Actor } && View(game, Owner) is { Hp: 2, HandCount: 3 },
            "The draw branch fills to maximum HP before Dismantlement and never offers discard again for that black card.");
        AnswerChoice(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
        ReachDecision(game, IsActorPlay);

        Play(game, LegalActionKind.IronChain, Owner);
        ReachDecision(game, prompt => IsSkill(prompt, Qingyan) || IsActorPlay(prompt));
        Require(Prompt(game) is { PlayerSeat: Owner } discardOffer && IsSkill(discardOffer, Qingyan) &&
            View(game, Owner) is { Hp: 2, MaxHp: 3, HandCount: 2 },
            "The second black target offers the discard branch at exact current HP despite the hand being below maximum HP.");
        AnswerChoice(game, choice => HasAction(choice, "activate"));
        ReachDecision(game, prompt => IsSkill(prompt, Qingyan) && prompt.Choices.Any(choice => HasAction(choice, "select-and-move-owned-card")));
        var payment = View(game, Owner).Hand[0].Id;
        Require(Prompt(game)!.PlayerSeat == Owner && game.CreateSnapshot(Actor).PendingDecision is null,
            "Only Chen Jiao sees the selection of the exact hand card to discard.");
        game = Cold(game, registry);
        AnswerChoice(game, choice => HasAction(choice, "select-and-move-owned-card") && choice.Cards.SequenceEqual([payment]));
        ReachDecision(game, IsActorPlay);
        Require(View(game, Owner) is { HandCount: 1, IsChained: true } && game.CardMovements.Count(move =>
            move.CardId == payment && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile) == 1,
            "The selected existing hand card is discarded exactly once after resuming the original use.");

        Play(game, LegalActionKind.IronChain, Owner);
        ReachDecision(game, prompt => IsSkill(prompt, Qingyan) || IsActorPlay(prompt));
        Require(IsActorPlay(Prompt(game)!) && View(game, Owner) is { HandCount: 1, IsChained: false },
            "Draw and discard share the same two-use budget during the other player's actual turn.");
        ReachOwnerTurn(game);
        Require(View(game, Owner) is { Hp: 2, HandLimit: 3 }, "The successful discard increases the next actual hand limit by one.");
        Cold(game, registry);
    }

    internal static void OnlyNearbyDyingPeachRemainsLegal()
    {
        var (game, registry) = Start(1, Duels(1), withPeach: true);
        var peach = View(game, Owner).Hand.Single().Id;
        var nearby = Cold(game, registry);
        Play(nearby, LegalActionKind.Duel, Nearby);
        ReachDecision(nearby, prompt => IsActorPlay(prompt) || prompt is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner });
        Require(Prompt(nearby) is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner } rescue &&
            rescue.Choices.Any(choice => choice.Cards.SequenceEqual([peach])), "The same real Peach is offered when the nearby victim is dying.");
        AnswerChoice(nearby, choice => choice.Cards.SequenceEqual([peach]));
        ReachDecision(nearby, IsActorPlay, declineXieshou: true);
        Require(Facts<DyingResolvedEvent>(nearby).Single() is { VictimSeat: Nearby, Survived: true } &&
            Facts<DyingResponseEvent>(nearby).Any(response => response is { ResponderSeat: Owner, UsedPeach: true } && response.PeachCardId == peach),
            "Chen Jiao's admitted Peach reaches the normal rescue settlement.");

        Play(game, LegalActionKind.Duel, Remote);
        ReachDecision(game, prompt => IsActorPlay(prompt) || prompt is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner });
        Require(IsActorPlay(Prompt(game)!) && Facts<DyingResolvedEvent>(game).Single() is { VictimSeat: Remote, Survived: false } &&
            !Facts<DyingResponseEvent>(game).Any(response => response.UsedPeach) && View(game, Owner).Hand.Any(card => card.Id == peach),
            "Chen Jiao cannot offer that Peach to rescue a player three steps away even though the user of Duel is two steps away.");
        Cold(game, registry);
    }

    private static void ReachOwnerTurn(GameEngine game)
    {
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, Prompt(game)!.PromptId));
        ReachDecision(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
    }

    private static bool HasAction(PromptChoice choice, string action) => choice.Parameters.GetValueOrDefault("program-action") == action;
    private static bool HasOption(PromptChoice choice, string option) => choice.Parameters.GetValueOrDefault("option-id") == option;
    private static bool IsActorPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor };
    private static bool IsSkill(PendingDecision prompt, string skill) => prompt.SkillPrompt?.SkillId == skill;
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static PendingDecision? Prompt(GameEngine game) => game.PendingDecision ?? Enumerable.Range(0, game.PlayerCount)
        .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(prompt => prompt is not null);
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void AnswerChoice(GameEngine game, Func<PromptChoice, bool> match)
    {
        var pending = Prompt(game)!;
        var choice = pending.Choices.FirstOrDefault(match) ?? throw new InvalidOperationException(
            $"Expected an answer for {pending.Prompt}, available: {string.Join(", ", pending.Choices.Select(choice => choice.Id.Value))}.");
        Accept(game, new AnswerPromptCommand(pending.PlayerSeat, pending.PromptId, choice.Id, game.Revision));
    }

    private static void ReachDecision(GameEngine game, Func<PendingDecision, bool> stop, bool declineXieshou = false)
    {
        for (var step = 0; step < 100; step++)
        {
            if (Prompt(game) is not { } pending)
            {
                Accept(game, new AdvanceOneStepCommand(game.Revision));
                continue;
            }
            if (stop(pending)) return;
            if (declineXieshou && IsSkill(pending, Xieshou))
                AnswerChoice(game, choice => HasAction(choice, "skip"));
            else if (pending.Kind is DecisionKind.RespondSlash or DecisionKind.Nullification or DecisionKind.RescueDying)
                AnswerChoice(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage" or "let-die");
            else
                throw new InvalidOperationException($"Unexpected fixture decision for seat {pending.PlayerSeat}: {pending.Prompt}.");
        }
        throw new InvalidOperationException("The Chen Jiao fixture did not reach its decision.");
    }

    private static void Play(GameEngine game, LegalActionKind kind, int target)
    {
        var action = game.GetLegalActions(Actor).First(action => action.Kind == kind && action.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(Actor, action.CardId!.Value, action.TargetSeats, game.Revision, Prompt(game)!.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "A cold checkpoint restores identical private decisions and actual card movements.");
        return restored;
    }

    private static ContentDeckPhysicalCard[] Duels(int count) => Enumerable.Range(0, count)
        .Select(index => new ContentDeckPhysicalCard(Duel, Suit.Heart, index + 2)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(int victimHp, ContentDeckPhysicalCard[] actorCards, bool withPeach = false)
    {
        var stock = Enumerable.Range(0, 60).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = StartWithStock(stock, victimHp);
        var actorIds = View(probe, Actor).Hand.Select(card => card.Id).ToArray();
        for (var index = 0; index < actorCards.Length; index++) stock[actorIds[index] - 1] = actorCards[index];
        if (withPeach) stock[View(probe, Owner).Hand.Single().Id - 1] = new("standard:peach", Suit.Heart, 7);
        return StartWithStock(stock, victimHp);
    }

    private static (GameEngine Game, ContentRegistry Registry) StartWithStock(ContentDeckPhysicalCard[] stock, int victimHp)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, victimHp));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 51, PlayerCount = Generals.Length, ModeId = Mode, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3, 4, 5],
            HumanRole = Role.Lord, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        ReachDecision(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || IsActorPlay(prompt));
        while (Prompt(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            ReachDecision(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || IsActorPlay(prompt));
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int victimHp) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-chen-jiao", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            for (var seat = 0; seat < Generals.Length; seat++)
            {
                if (seat == Owner) continue;
                builder.AddGeneral(new(Generals[seat], $"测试座位{seat}", "", "standard:none", "qun", 3)
                    { InitialHp = seat is Nearby or Remote ? victimHp : null });
            }
            builder.AddDeck(new(Deck, "陈矫固定牌堆", 1, 3, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "陈矫实战回归", Generals.Length, Generals.Length, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 3, [nameof(Role.Renegade)] = 1
            }, Deck, GeneralCandidateCount: Generals.Length, GeneralPoolIds: Generals));
        }
    }
}
