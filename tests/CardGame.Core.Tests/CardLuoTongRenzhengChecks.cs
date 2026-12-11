using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardLuoTongRenzhengChecks
{
    private const string LuoTong = "card:luo-tong", Renzheng = "card:renzheng", Jinjian = "card:jinjian";
    private const string XuShu = "classic:xu-shu", Wuyan = "classic:wuyan";
    private const string Watch = "fixture:renzheng-after-damage", Lion = "fixture:renzheng-silver-lion";
    private const string Mode = "identity:classic-luo-tong-renzheng", Deck = "fixture:renzheng-deck";
    private const int LionHolder = 0, Attacker = 1, Owner = 2, Preventer = 3;
    private static readonly string[] Generals = ["fixture:renzheng-lion-holder", "fixture:renzheng-attacker", LuoTong, XuShu];

    internal static void RenzhengObservesNativeReductionsAndPreventionsCold()
    {
        var stock = Enumerable.Range(0, 48)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var lion = Player(probe, LionHolder).Hand[0].Id;
        var attacks = Player(probe, Attacker).Hand.Take(5).Select(card => card.Id).ToArray();
        var (ordinaryDuel, alcohol, slash, preventedDuel, jinjianDuel) =
            (attacks[0], attacks[1], attacks[2], attacks[3], attacks[4]);
        stock[lion - 1] = new(Lion, Suit.Club, 1);
        Put(ordinaryDuel, "standard:duel");
        Put(alcohol, "standard:alcohol");
        Put(slash, "standard:slash");
        Put(preventedDuel, "standard:duel");
        Put(jinjianDuel, "standard:duel");

        var (game, registry) = Start(stock);
        Require(registry.Generals[LuoTong] is { BaseHp: 3, FactionId: "wu" } hero &&
            hero.SkillIds.ToHashSet().SetEquals([Renzheng, Jinjian]),
            "The Luo Tong edition has both real skills and three printed HP.");
        var initialHand = Player(game, Owner).HandCount;

        Use(game, LionHolder, lion, []);
        Reach(game, prompt => IsPlay(prompt, LionHolder));
        Require(Player(game, LionHolder).Equipment.Any(card => card.Id == lion),
            "The first player equips the original Silver Lion through a public command.");
        Accept(game, new EndPlayPhaseCommand(LionHolder, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Attacker));

        Use(game, Attacker, ordinaryDuel, [LionHolder]);
        var ordinary = UseId(game, ordinaryDuel);
        ReachDamageWitness(game, ordinary);
        Require(!Facts<SilverLionDamageCappedEvent>(game).Any() && Rewards(game).Length == 0,
            "Silver Lion did not reduce the ordinary one-point Duel and Renzheng has not started.");
        ContinueWitness(game);
        Require(Rewards(game).Length == 0 && Player(game, Owner).HandCount == initialHand,
            "An unchanged damage attempt grants no Renzheng draw.");

        Use(game, Attacker, alcohol, []);
        Reach(game, prompt => IsPlay(prompt, Attacker));
        Use(game, Attacker, slash, [LionHolder]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: LionHolder });
        var reduced = UseId(game, slash);
        var dodged = Cold(game, registry);
        Answer(dodged, choice => choice.Cards.Count == 1);
        Reach(dodged, prompt => IsPlay(prompt, Attacker));
        Require(!Facts<DamageAppliedEvent>(dodged).Any(item => item.SourceCardUseResolutionId == reduced) &&
            !Facts<SilverLionDamageCappedEvent>(dodged).Any() && Rewards(dodged).Length == 0 &&
            Player(dodged, Owner).HandCount == initialHand,
            "A successful Dodge cancels the attack before damage starts and grants no reward.");
        _ = Cold(dodged, registry);

        Answer(game, choice => choice.Cards.Count == 0);
        ReachDamageWitness(game, reduced);
        Require(Facts<SilverLionDamageCappedEvent>(game).Single() is
            { ResolutionId: var originalUse, SourceSeat: Attacker, TargetSeat: LionHolder, BaseAmount: 2, ModifiedAmount: 1 } &&
            originalUse == reduced && Rewards(game).Length == 0 && Player(game, Owner).HandCount == initialHand,
            "The drunk Slash was actually reduced, but its after-damage child still owns the open prompt.");
        game = Cold(game, registry);
        ContinueWitness(game);
        AssertRewards(game, initialHand, 1);

        var preventerHp = Player(game, Preventer).Hp;
        Use(game, Attacker, preventedDuel, [Preventer]);
        var prevented = UseId(game, preventedDuel);
        Reach(game, prompt => IsPlay(prompt, Attacker));
        Require(Facts<WuyanDamagePreventedEvent>(game).Single() is
            { ResolutionId: var preventedUse, SourceSeat: Attacker, TargetSeat: Preventer, PreventedAmount: 1, SkillId: Wuyan } &&
            preventedUse == prevented && !Facts<DamageAppliedEvent>(game).Any(item => item.SourceCardUseResolutionId == prevented) &&
            Player(game, Preventer).Hp == preventerHp,
            "Wuyan prevents the third-party Duel at its native damage boundary before applying HP damage.");
        AssertRewards(game, initialHand, 2);
        game = Cold(game, registry);

        var ownerHp = Player(game, Owner).Hp;
        Use(game, Attacker, jinjianDuel, [Owner]);
        var jinjian = UseId(game, jinjianDuel);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jinjian });
        Require(game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Last() is
            { Amount: 1, SourceSeat: Attacker, TargetSeat: Owner } && Rewards(game).Length == 2,
            "The original incoming damage and its optional Jinjian reduction are still pending.");
        game = Cold(game, registry);
        Activate(game);
        Reach(game, prompt => IsPlay(prompt, Attacker));
        Require(Player(game, Owner).Hp == ownerHp &&
            !Facts<DamageAppliedEvent>(game).Any(item => item.SourceCardUseResolutionId == jinjian) &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == jinjian) == 1,
            "The one-point Duel reduced to zero finishes normally with no applied damage.");
        AssertRewards(game, initialHand, 3);
        _ = Cold(game, registry);

        void Put(int id, string card) => stock[id - 1] = new(card, Suit.Spade, 7);
    }

    private static void ReachDamageWitness(GameEngine game, long useId)
    {
        Reach(game, prompt => prompt is { PlayerSeat: LionHolder, SkillPrompt.SkillId: Watch });
        Require(Facts<DamageAppliedEvent>(game).Single(item => item.SourceCardUseResolutionId == useId) is
            { SourceSeat: Attacker, TargetSeat: LionHolder, Amount: 1 },
            "The original attack actually applied one damage before its pending child.");
    }

    private static void ContinueWitness(GameEngine game)
    {
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => IsPlay(prompt, Attacker));
    }

    private static void AssertRewards(GameEngine game, int initialHand, int expected)
    {
        var resolved = Rewards(game);
        Require(resolved.Length == expected && resolved.Select(item => item.FrameId).Distinct().Count() == expected &&
            Player(game, Owner).HandCount == initialHand + 2 * expected &&
            game.CardMovements.Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner) &&
                move.Reason.Value == "skill-program.card:renzheng.Draw") == 2 * expected,
            $"Renzheng settles {expected} distinct damage results exactly once and draws two physical cards for each.");
    }

    private static ProgramBindingResolvedEvent[] Rewards(GameEngine game) => Facts<ProgramBindingResolvedEvent>(game)
        .Where(item => item is { SkillId: Renzheng, OwnerSeat: Owner, Activated: true, Completed: true }).ToArray();

    private static long UseId(GameEngine game, int cardId) =>
        Facts<CardUseDeclaredEvent>(game).Single(item => item.CardId == cardId).ResolutionId;

    private static void Use(GameEngine game, int player, int cardId, int[] targets)
    {
        Require(P(game) is { } prompt && IsPlay(prompt, player), "The fixture has reached the real Play of the card user.");
        var action = game.GetLegalActions(player).Single(move => move.CardId == cardId &&
            move.ConversionSource is null && move.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(player, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat;
    private static PlayerSnapshot Player(GameEngine game, int player) => game.CreateSnapshot(player).Players[player];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine original, ContentRegistry registry)
    {
        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(original.CreateCheckpoint()));
        var restored = GameReplay.Restore(checkpoint, registry);
        Require(restored.CardMovements.SequenceEqual(original.CardMovements) &&
            Rewards(restored).SequenceEqual(Rewards(original)) && Enumerable.Range(0, original.PlayerCount).All(seat =>
                SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(original.CreateSnapshot(seat))),
            "Cold accepted-command replay preserves Renzheng rewards, movements and each seat's view.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, ModeId = Mode, PlayerCount = 4, HumanSeat = LionHolder, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Require(P(game) is { } prompt && IsPlay(prompt, LionHolder), "The fixed setup reaches the original lord's Play.");
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-luo-tong-renzheng", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, LuoTong, XuShu);
            var armor = CardCatalog.Get(CardKind.SilverLion);
            builder.AddCard(new(Lion, armor.DisplayName, armor.CategoryName, armor.Description, CardKind.SilverLion));
            var watch = SkillProgramCatalog.Load($$"""
                { "schemaVersion": {{SkillProgramCatalog.RulesSchemaVersion}}, "skills": [
                    { "id": "{{Watch}}", "revision": 1, "triggers": [
                        { "id": "wait-after-damage", "window": "afterDamageApplied", "subject": "owner",
                          "damageOccurrence": "perDamage", "optional": false, "effects": [
                            { "op": "chooseOption", "target": "owner", "resultBind": "continue",
                              "options": [{ "id": "continue" }] } ] } ] } ] }
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Watch] = new { name = Watch, description = "Wait on the actual after-damage child.",
                            optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    }
                }));
            builder.AddSkill(new(Watch, Watch, "Wait on the actual after-damage child.")
            {
                Program = watch.Programs[Watch],
                ProgramPresentation = watch.Presentations[Watch]
            });
            builder.AddGeneral(new(Generals[LionHolder], "白银狮子持有者", "supporter", Watch, "wei", 4));
            builder.AddGeneral(new(Generals[Attacker], "伤害来源", "supporter", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "仁政固定测试牌堆", InitialHandSize: 5, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "仁政测试场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
