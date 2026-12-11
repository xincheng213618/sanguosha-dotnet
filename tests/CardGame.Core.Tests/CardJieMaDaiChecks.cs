using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieMaDaiChecks
{
    private const string General = "card:jie-ma-dai";
    private const string Qianxi = "card:jie-qianxi";
    private const string Mode = "identity:classic-card-jie-ma-dai";
    private const string Deck = "fixture:jie-ma-dai-deck";
    private const string Spear = "fixture:jie-ma-dai-zhangba";
    private const int Owner = 0, Target = 1, Other = 2;

    public static void QianxiSuppressesTheMatchingArmorAndHandCards()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { FactionId: "shu", BaseHp: 4 } general &&
            general.SkillIds.SequenceEqual(["classic:mashu", Qianxi]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The independently registered Shu edition has both skills and enters the classic identity draft.");

        const int defender = 0, attacker = 1;
        foreach (var armorSuit in new[] { Suit.Spade, Suit.Heart })
        {
            var stock = Stock();
            var (probe, _) = Start(stock, madaiSeat: attacker);
            ReachPlay(probe, defender);
            var defense = View(probe, defender).Hand;
            var attack = View(probe, attacker).Hand;
            var armor = defense[0].Id;
            var blackDodge = defense[1].Id;
            var redDodge = defense[2].Id;
            var payment = attack[0].Id;
            var slash = attack[1].Id;
            stock[armor - 1] = new("standard:bagua", armorSuit, 2);
            stock[blackDodge - 1] = new("standard:dodge", Suit.Club, 4);
            stock[redDodge - 1] = new("standard:dodge", Suit.Heart, 5);
            stock[payment - 1] = new("standard:dodge", Suit.Spade, 6);
            stock[slash - 1] = new("standard:slash", Suit.Diamond, 7);

            var (game, registry) = Start(stock, madaiSeat: attacker);
            ReachPlay(game, defender);
            Play(game, defender, armor, LegalActionKind.Equip);
            ReachPlay(game, defender);
            Require(View(game, defender).Equipment.Single().Id == armor, "The defender equips a real Bagua.");
            EndPlay(game, defender);
            ReachQianxi(game, attacker);
            PayAndChoose(game, attacker, payment, defender);
            ReachPlay(game, attacker);
            game = Cold(game, registry);

            var hp = View(game, defender).Hp;
            Play(game, attacker, slash, LegalActionKind.Slash, defender);
            Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: defender });
            var prompt = P(game)!;
            Require(prompt.Choices.Any(choice => Response(choice) == "bagua") == (armorSuit == Suit.Heart),
                "The attacker ignores a Bagua of the paid color, while the opposite colored Bagua still offers judgment.");
            Require(prompt.Choices.Any(choice => Response(choice) == "dodge" && choice.Cards.Contains(redDodge)) &&
                prompt.Choices.All(choice => !choice.Cards.Contains(blackDodge)),
                "The selected defender can use the opposite-color hand Dodge and cannot use the paid-color hand Dodge.");
            Answer(game, choice => Response(choice) == "dodge" && choice.Cards.Contains(redDodge));
            ReachPlay(game, attacker);
            Require(View(game, defender).Hp == hp && View(game, defender).Equipment.Single().Id == armor &&
                Facts<CardRespondedEvent>(game).Any(fact => fact.CardId == redDodge && fact.ResponderSeat == defender),
                "The real opposite-color Dodge protects the target and ignoring armor leaves the same physical armor equipped.");
            AssertReplay(game, registry);
        }
    }

    public static void QianxiDrawsForEveryActualTargetRecoveryOnlyDuringItsTurn()
    {
        var stock = Stock();
        var (probe, _) = Start(stock, madaiSeat: Owner, woundedPeers: true);
        ReachQianxi(probe, Owner);
        var attack = View(probe, Owner).Hand;
        var payment = attack[0].Id;
        var firstGarden = attack[1].Id;
        var secondGarden = attack[2].Id;
        var thirdGarden = attack[3].Id;
        var slash = attack[4].Id;
        var peach = View(probe, Target).Hand[0].Id;
        stock[payment - 1] = new("standard:dodge", Suit.Spade, 6);
        foreach (var garden in new[] { firstGarden, secondGarden, thirdGarden })
            stock[garden - 1] = new("standard:peach_garden", Suit.Heart, 7);
        stock[slash - 1] = new("standard:slash", Suit.Diamond, 8);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 9);

        var (game, registry) = Start(stock, madaiSeat: Owner, woundedPeers: true);
        ReachQianxi(game, Owner);
        PayAndChoose(game, Owner, payment, Target);
        ReachPlay(game, Owner);
        var turn = game.State.TurnNumber;
        foreach (var garden in new[] { firstGarden, secondGarden })
        {
            var draws = Draws(game, Owner);
            Play(game, Owner, garden, LegalActionKind.PeachGarden);
            ReachPlay(game, Owner);
            Require(Draws(game, Owner) == draws + 2, "Each actual recovery of the chosen target gives exactly two physical draws.");
        }
        Require(View(game, Target).Hp == View(game, Target).MaxHp && View(game, Other).Hp < View(game, Other).MaxHp &&
            Facts<RecoveryAppliedEvent>(game).Count(fact => fact.TargetSeat == Target && fact.Amount == 1) == 2,
            "The two original uses recover the chosen target twice, while the other target is still wounded.");
        game = Cold(game, registry);
        var beforeUnmarked = Draws(game, Owner);
        var otherHp = View(game, Other).Hp;
        Play(game, Owner, thirdGarden, LegalActionKind.PeachGarden);
        ReachPlay(game, Owner);
        Require(View(game, Other).Hp == otherHp + 1 && Draws(game, Owner) == beforeUnmarked,
            "A native recovery of another participant does not pay for the marked target's missing recovery.");

        Play(game, Owner, slash, LegalActionKind.Slash, Target);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Target });
        Answer(game, choice => Response(choice) is "pass" or "take-damage");
        ReachPlay(game, Owner);
        EndPlay(game, Owner);
        ReachPlay(game, Target);
        var beforeExpired = Draws(game, Owner);
        Play(game, Target, peach, LegalActionKind.Peach);
        ReachPlay(game, Target);
        Require(game.State.TurnNumber != turn && View(game, Target).Hp == View(game, Target).MaxHp &&
            Draws(game, Owner) == beforeExpired &&
            Facts<RecoveryAppliedEvent>(game).Count(fact => fact.TargetSeat == Target && fact.Amount == 1) == 3,
            "The same target's actual Peach recovery in a later turn does not give Ma Dai another draw.");
        AssertReplay(game, registry);
    }

    public static void QianxiChecksAllTheMaterialsOfOneZhangbaResponse()
    {
        const int defender = 0, attacker = 1;
        var stock = Stock();
        var (probe, _) = Start(stock, madaiSeat: attacker);
        ReachPlay(probe, defender);
        var defense = View(probe, defender).Hand;
        var attack = View(probe, attacker).Hand;
        var weapon = defense[0].Id;
        var firstBlack = defense[1].Id;
        var secondBlack = defense[2].Id;
        var red = defense[3].Id;
        var payment = attack[0].Id;
        var duel = attack[1].Id;
        stock[weapon - 1] = new(Spear, Suit.Spade, 2);
        stock[firstBlack - 1] = new("standard:dodge", Suit.Spade, 3);
        stock[secondBlack - 1] = new("standard:dodge", Suit.Club, 4);
        stock[red - 1] = new("standard:dodge", Suit.Heart, 5);
        stock[payment - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[duel - 1] = new("standard:duel", Suit.Diamond, 7);

        var (game, registry) = Start(stock, madaiSeat: attacker);
        ReachPlay(game, defender);
        Play(game, defender, weapon, LegalActionKind.Equip);
        ReachPlay(game, defender);
        EndPlay(game, defender);
        ReachQianxi(game, attacker);
        PayAndChoose(game, attacker, payment, defender);
        ReachPlay(game, attacker);
        Play(game, attacker, duel, LegalActionKind.Duel, defender);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: defender });

        var pairs = P(game)!.Choices.Where(choice => Response(choice) == "zhangba-slash").ToArray();
        Require(pairs.All(choice => !IsPair(choice, firstBlack, secondBlack)) &&
            pairs.Any(choice => IsPair(choice, firstBlack, red)),
            "The real Duel offers a mixed-color Zhangba pair and excludes the pair made entirely of restricted hand cards.");
        game = Cold(game, registry);
        Answer(game, choice => Response(choice) == "zhangba-slash" && IsPair(choice, firstBlack, red));
        ReachPlay(game, attacker);
        Require(Facts<ZhangbaSerpentSpearConvertedEvent>(game).Single() is { UserSeat: defender, IsUse: false } conversion &&
            conversion.PhysicalCardIds.Order().SequenceEqual(new[] { firstBlack, red }.Order()) &&
            Facts<DuelResponseEvent>(game).Count(fact => fact.ResponderSeat == defender && fact.UsedSlash) == 1 &&
            game.CardMovements.Count(move => move.From == CardLocation.Hand(defender) && move.To == CardLocation.Processing &&
                (move.CardId == firstBlack || move.CardId == red)) == 2 && View(game, defender).Hand.Any(card => card.Id == secondBlack),
            "The mixed pair pays one actual native response with both original hand entities.");
        AssertReplay(game, registry);
    }

    private static void PayAndChoose(GameEngine game, int actor, int payment, int target)
    {
        var before = Draws(game, actor);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Qianxi &&
            prompt.Choices.Any(choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.Contains(payment)));
        Require(Draws(game, actor) == before + 1, "Qianxi draws one physical card before requesting its payment.");
        Answer(game, choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.Contains(payment));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Qianxi && prompt.Choices.Any(choice => Action(choice) == "select-target"));
        Require(P(game)!.Choices.Where(choice => Action(choice) == "select-target").SelectMany(choice => choice.Targets)
                .Order().SequenceEqual(Enumerable.Range(0, 4).Where(seat => seat != actor)) &&
            game.CardMovements.Any(move => move.CardId == payment && move.From == CardLocation.Hand(actor) && move.To == CardLocation.DiscardPile),
            "The real payment precedes exactly the other participants at distance one, including the opposite seat through Mashu.");
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([target]));
    }

    private static void Play(GameEngine game, int actor, int card, LegalActionKind kind, int? target = null)
    {
        var legal = game.GetLegalActions(actor).Single(action => action.Kind == kind && action.CardId == card &&
            (target is null || action.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(actor, card, legal.TargetSeats, game.Revision, P(game)!.PromptId, legal.PlayedCardKind));
    }

    private static void EndPlay(GameEngine game, int actor)
    {
        Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
        Reach(game, _ => true);
        if (P(game) is { Kind: DecisionKind.DiscardCards } discard && discard.PlayerSeat == actor)
            Accept(game, new DiscardCardsCommand(actor, discard.ValidCardIds.Take(discard.RequiredCardCount).ToArray(),
                discard.PromptId, game.Revision));
    }

    private static void ReachPlay(GameEngine game, int actor) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == actor);

    private static void ReachQianxi(GameEngine game, int actor) => Reach(game, prompt => prompt.PlayerSeat == actor &&
        prompt.SkillPrompt?.SkillId == Qianxi && prompt.Choices.Any(choice => Action(choice) == "activate"));

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string? Response(PromptChoice choice) => choice.Parameters.GetValueOrDefault("response");
    private static bool IsPair(PromptChoice choice, int first, int second) =>
        choice.Cards.Count == 2 && choice.Cards.Contains(first) && choice.Cards.Contains(second);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static int Draws(GameEngine game, int seat) => game.CardMovements.Count(move =>
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat));
    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 64)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertReplay(GameEngine game, ContentRegistry registry) => AssertSame(game,
        GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine restored) => Require(
        game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Cold restore and command replay preserve exact card movement order and each viewer's private decision.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int madaiSeat,
        bool woundedPeers = false)
    {
        var generals = Enumerable.Range(0, 4).Select(seat => seat == madaiSeat ? General : $"fixture:jie-ma-dai-seat-{seat}").ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, woundedPeers));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, bool woundedPeers) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-jie-ma-dai", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General, "classic:ma-chao");
            builder.AddCard(new(Spear, "丈八蛇矛", "装备牌", "将两张手牌当一张杀使用或打出。",
                CardKind.ZhangbaSerpentSpear, AiTags: new Dictionary<string, string>
                { ["slot"] = "weapon", ["conversion"] = "two-hand-cards-as-slash" }));
            for (var seat = 0; seat < generals.Length; seat++)
            {
                var id = generals[seat];
                if (id == General)
                    continue;
                var peer = new ContentGeneralDefinition(id, id, "", "standard:none", "qun", 4);
                if (woundedPeers && seat is Target or Other)
                    peer = peer with { InitialHp = seat == Target ? 2 : 1 };
                builder.AddGeneral(peer);
            }
            builder.AddDeck(new(Deck, "潜袭测试牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "潜袭测试场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
