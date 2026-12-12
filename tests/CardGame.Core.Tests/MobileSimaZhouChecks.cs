using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileSimaZhouChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-sima-zhou." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["effects"]![0]!["maximumTargets"] = 5);
        Reject(0, skill => skill["triggers"]![0]!["cardCategories"]![1] = "trick");
        Reject(0, skill => skill["triggers"]![0]!["ownerRelation"] = "actor");
        Reject(1, skill => skill["triggers"]![0]!["optional"] = true);
        Reject(1, skill => skill["triggers"]![1]!["effects"]![1]!["minimumTargets"] = 1);
        Reject(1, skill => skill["triggers"]![1]!["effects"]![2]!["amount"] = 1);

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid mobile Sima Zhou binding accepted for skill {index}.");
        }
    }

    private const string Hero = "mobile:sima-zhou", Bifeng = "mobile:bifeng", Suwang = "mobile:suwang";
    private const string Halberd = "fixture:sima-zhou-fangtian";
    private const string BorrowedSword = "fixture:sima-zhou-borrowed-sword";
    private const string Mode = "identity:classic-mobile-sima-zhou";

    internal static void BifengSlash()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[hand[1] - 1] = new("standard:indulgence", Suit.Heart, 6);
        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "wei" } hero &&
            hero.SkillIds.SequenceEqual([Bifeng, Suwang]), "The mobile Sima Zhou uses the Wei identity edition.");
        Play(game, 0, hand[1], 1);
        AtPlay(game, 0);
        Require(View(game, 1).Judgment.Single().Id == hand[1], "A delayed trick has no Bifeng offer.");
        Play(game, 0, hand[0], 1);
        Require(Next(game) is { SkillPrompt.SkillId: Bifeng, PlayerSeat: 1 }, "The sole Slash target may leave.");
        var declined = Cold(game, registry);
        Skip(declined);
        Require(Next(declined).Kind == DecisionKind.RespondDodge, "Declining keeps normal Slash defense.");
        Answer(declined, c => c.Cards.Count == 1);
        AtPlay(declined, 0);
        Require(View(declined, 1).Hp == 4, "Ordinary defense costs no HP.");
        ReplayAll(declined, registry);

        Activate(game);
        AtPlay(game, 0);
        CheckGroupReturn(game, hand[0], rewarded: false);
        Require(View(game, 1).Hp == 3 && Hand(game, 1).Length == 4, "Withdrawal consumes no Dodge.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void BifengMultiSlash()
    {
        foreach (var owner in new[] { 1, 2 })
        {
            var stock = Stock();
            var (probe, _) = Opening(stock, hand: 2, draw: 0, ownerSeat: owner);
            var hand = Hand(probe, 0);
            stock[hand[0] - 1] = new(Halberd, Suit.Diamond, 12);
            stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 8);
            var (game, registry) = Opening(stock, hand: 2, draw: 0, ownerSeat: owner);
            Play(game, 0, hand[0]);
            AtPlay(game, 0);
            Accept(game, new PlayCardCommand(0, hand[1], [1, 2, 3], game.Revision, P(game)!.PromptId, CardKind.Slash));
            var offer = Next(game);
            Require(offer.SkillPrompt?.SkillId == Bifeng && offer.PlayerSeat == owner,
                $"The actual Slash target can leave a group. Got {offer.Kind} {offer.PlayerSeat}.");
            Activate(game);
            foreach (var target in new[] { 1, 2, 3 }.Where(s => s != owner))
            {
                var dodge = Next(game);
                Require(dodge.Kind == DecisionKind.RespondDodge && dodge.PlayerSeat == target && Hand(game, owner).Length == 2,
                    $"Expected the remaining target {target} before settlement. Got {dodge.Kind} {dodge.PlayerSeat}.");
                Answer(game, c => c.Cards.Count == 1);
            }
            AtPlay(game, 0);
            Require(Hand(game, owner).Length == 4 && View(game, owner).Hp == 4 &&
                game.Events.Count(e => e.Payload is CardUseFinishedEvent u && u.CardId == hand[1]) == 1,
                "One Slash still finishes only once and credits its withdrawn target after both Dodges.");
            ReplayAll(Cold(game, registry), registry);
        }
    }

    internal static void BifengPaired()
    {
        foreach (var owner in new[] { 1, 2 })
        {
            var stock = Stock();
            var (probe, _) = Opening(stock, draw: 0, ownerSeat: owner);
            var sword = Hand(probe, 0)[0];
            var weapon = Hand(probe, 1)[0];
            stock[sword - 1] = new(BorrowedSword, Suit.Club, 12);
            stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
            var (game, registry) = Opening(stock, draw: 0, ownerSeat: owner);
            End(game, 0);
            Play(game, 1, weapon);
            AtPlay(game, 1);
            End(game, 1);
            End(game, 2);
            End(game, 3);

            Accept(game, new PlayCardCommand(0, sword, [1, 2], game.Revision, P(game)!.PromptId, CardKind.BorrowedSword));
            if (owner == 1)
            {
                Require(Next(game) is { SkillPrompt.SkillId: Bifeng, PlayerSeat: 1 },
                    "The weapon holder can withdraw the entire pair.");
                Activate(game);
            }
            AtPlay(game, 0);
            Require(View(game, 2).Hp == 4 && (owner == 1
                ? View(game, 1).Hp == 3 && View(game, 1).Equipment.Single().Id == weapon
                : View(game, 1).Hp == 4 && Hand(game, 0).Contains(weapon)),
                "The commanded victim has no Bifeng offer on Borrowed Sword itself.");
            ReplayAll(Cold(game, registry), registry);
        }
    }

    internal static void BifengDying()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var duels = Hand(probe, 0).Take(4).ToArray();
        var peach = Hand(probe, 1)[0];
        foreach (var id in duels) stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        var (game, registry) = Opening(stock);
        foreach (var id in duels)
        {
            Play(game, 0, id, 1);
            Require(Next(game) is { SkillPrompt.SkillId: Bifeng, PlayerSeat: 1 }, "Each Duel has an independent choice.");
            Activate(game);
            if (id != duels[^1]) AtPlay(game, 0);
        }
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 1 } && View(game, 1).Hp == 0,
            "The fourth unanswered card must suspend the original Bifeng settlement for rescue.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
        Require(Next(game) is { SkillPrompt.SkillId: Bifeng, PlayerSeat: 1 } &&
            game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Last().Action.EffectiveKind == CardKind.Peach,
            "A rescue Peach has its own target window while the fourth Duel remains suspended.");
        game = Cold(game, registry);
        Skip(game);
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 1 && !Hand(game, 1).Contains(peach) &&
            game.Events.Count(e => e.Payload is ProgramSkillHpLostEvent { SkillId: Bifeng, TargetSeat: 1 }) == 4 &&
            !game.Events.Any(e => e.Payload is DamageAppliedEvent),
            "After rescue each unanswered card has cost exactly one HP without a damage event.");
        OfferSuwangDraw(game, Pile(game)[0]);
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void BifengSelf()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, ownerSeat: 0);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[hand[1] - 1] = new("standard:alcohol", Suit.Spade, 9);
        var (game, registry) = Opening(stock, ownerSeat: 0);
        var hp = View(game, 0).Hp;
        foreach (var card in hand.Take(2))
        {
            Play(game, 0, card);
            Require(Next(game) is { SkillPrompt.SkillId: Bifeng, PlayerSeat: 0 },
                "Implicit self targets qualify even on Sima Zhou's own turn.");
            Activate(game);
            AtPlay(game, 0);
        }
        Require(View(game, 0).Hp == hp - 2 && Hand(game, 0).Length == hand.Length - 2,
            "A withdrawn Draw Two grants no cards and each unanswered card costs one HP.");
        var top = Pile(game)[0];
        End(game, 0);
        Require(game.CardMovements.Any(m => m.CardId == top && m.To is { Zone: CardZoneKind.PublicPersistentPile, OwnerSeat: 0 }),
            "Self targeting counts once, including canceled cards and HP loss.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            (i % 6) switch { 0 => "standard:arrow_barrage", 1 => "standard:dodge", _ => "standard:slash" },
            i % 2 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(1, 4), 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            "Sima Zhou's AI game should reach a normal victory.");
        Require(game.CardMovements.Any(m => m.To.Zone == CardZoneKind.PublicPersistentPile) &&
            game.CardMovements.Any(m => m.From.Zone == CardZoneKind.PublicPersistentPile && m.To.Zone == CardZoneKind.Hand),
            "The AI should accumulate and take a Suwang pile during the game.");
        ReplayAll(game, registry);
    }

    private static PendingDecision? P(GameEngine game) => game.PendingDecision ??
        Enumerable.Range(0, game.PlayerCount).Select(s => game.CreateSnapshot(s).PendingDecision).FirstOrDefault(p => p != null);

    private static PendingDecision Next(GameEngine game)
    {
        for (var i = 0; i < 100; ++i)
        {
            if (P(game) is { } decision) return decision;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Sima Zhou did not reach a decision.");
    }

    private static void Answer(GameEngine game, Func<PromptChoice, bool> select)
    {
        var prompt = Next(game);
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.First(select).Id, game.Revision));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Same(game, restored);
        return restored;
    }

    private static void Same(GameEngine game, GameEngine copy) =>
        Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
            "Sima Zhou replay preserves physical movements and each private view.");

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        AtPlay(game, (seat + 1) % game.PlayerCount);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.State.Winner == replay.State.Winner, "Replay preserves the winner.");
        Same(game, replay);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();

    private static string[] Seats(int ownerSeat, int count) => Enumerable.Range(0, count)
        .Select(seat => seat == ownerSeat ? Hero : $"fixture:sima-zhou-peer-{seat}").ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 2, int ownerSeat = 1, int count = 4)
    {
        var generals = Seats(ownerSeat, count);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = count, HumanSeat = 0, HumanSeats = Enumerable.Range(0, count).ToArray(), HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-sima-zhou", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, [Hero]);
            var halberd = CardCatalog.Get(CardKind.FangtianHalberd);
            builder.AddCard(new(Halberd, halberd.DisplayName, halberd.CategoryName, halberd.Description, CardKind.FangtianHalberd));
            builder.AddCard(new(BorrowedSword, "借刀杀人", "锦囊牌", "指定持有武器者使用杀。", LegacyKind: CardKind.BorrowedSword));
            foreach (var id in generals.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            const string deck = "fixture:mobile-sima-zhou-deck";
            builder.AddDeck(new(deck, "司马伷实牌", hand, draw, []) { PhysicalCards = stock });
            var count = generals.Length;
            builder.AddMode(new(Mode, "司马伷", count, count, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = count - 2 },
                deck, GeneralCandidateCount: count, GeneralPoolIds: generals));
        }
    }
}
