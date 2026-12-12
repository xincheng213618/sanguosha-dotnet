using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class DongWanJielingChecks
{
    private const string Hero = "card:dong-wan", Skill = "card:jieling", Binding = "jieling";
    private const string Mode = "identity:classic-jieling";
    private const int Owner = 0, Near = 1, Far = 2;
    private static readonly string[] Generals = [Hero, "fixture:jieling-near", "fixture:jieling-far", "fixture:jieling-peer"];

    internal static void ValidateBindings()
    {
        const string rules = """
            {"skills":[{"id":"fixture:suits","revision":1,
            "viewAs":[{"id":"convert","inputKinds":[],"inputSuits":[],"inputCount":2,"sourceZones":["hand"],
                "outputKind":"slash","forPlay":true,"forResponse":false,"eachInputSuitOncePerPhase":true,
                "distanceUnlimited":true,"ignoreSlashLimit":true}],
            "activations":[{"id":"convert","minCards":2,"maxCards":2,"sourceZones":["hand"],
                "selectedCardsDistinctSuits":true,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                "usesPerTurn":null,"effects":[{"op":"useSelectedCardsAs","target":"selectedTarget",
                "sourceBind":"convert","outputKind":"slash"}]}],
            "triggers":[{"id":"hurt","window":"cardUseCompleted","ownerRelation":"conversionSource",
                "sourceSkillId":"fixture:suits","sourceViewAsId":"convert","optional":false,
                "condition":{"kind":"cardUseDamagedEventTarget"},
                "effects":[{"op":"loseHp","target":"owner","targetRef":{"kind":"eventTarget"},"amount":1}]},
                {"id":"collect","window":"drawPhaseEnded","subject":"owner","turnOwnerScope":"otherLiving",
                "optional":false,"effects":[{"op":"drawForIssuedMarkers","target":"owner","marker":"shengdu"}]}]}]}
            """;
        Load(rules);
        Reject("\"selectedCardsDistinctSuits\":true", "\"selectedCardsDistinctSuits\":false", "same suit policy");
        Reject("\"forResponse\":false", "\"forResponse\":true", "fixed Slash allowances");
        Reject("\"sourceViewAsId\":\"convert\"", "\"sourceViewAsId\":null", "per-target damage");
        Reject("\"turnOwnerScope\":\"otherLiving\"", "\"turnOwnerScope\":\"own\"", "drawForIssuedMarkers");

        static void Load(string input) => SkillProgramCatalog.LoadCurrent(input, $$"""
            {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                "fixture:suits":{"name":"花色","description":"按花色转化手牌。"} } }
            """);

        static void Reject(string from, string to, string expected)
        {
            try { Load(rules.Replace(from, to, StringComparison.Ordinal)); }
            catch (InvalidOperationException e) when (e.Message.Contains(expected, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException($"Loader accepted malformed conversion or mark settlement: {to}.");
        }
    }

    internal static void AiRoles()
    {
        var stock = Enumerable.Range(0, 96).Select(i => new ContentDeckPhysicalCard(
            "standard:slash", (Suit)(i % 4), i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 2, "standard:none", "standard:none"));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, ModeId = Mode, HumanSeat = -1, HumanRole = null,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Played() => game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent { SkillId: Skill, Completed: true });
        bool Rewarded() => game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent
            { SkillId: "card:shengdu", BindingId: "draw-for-issued-marks", Completed: true });
        for (var i = 0; i < 450 && game.State.Winner == Winner.None && !(Played() && Rewarded()); ++i)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Played() && Rewarded(), $"AI must convert cards ({Played()}) and collect its marks ({Rewarded()}).");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        var peach = Hand(probe, Far)[1];
        foreach (var id in new[] { hand[1], hand[3] })
            stock[id - 1] = new("standard:dodge", Suit.Diamond, 4);
        stock[hand[4] - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[hand[5] - 1] = new("standard:dodge", Suit.Club, 8);
        foreach (var id in new[] { hand[6], hand[7], Hand(probe, Near)[0], Hand(probe, Far)[0], Hand(probe, 3)[0] })
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 9);

        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { Gender: GeneralGender.Female, FactionId: "qun", BaseHp: 3 } hero &&
            hero.SkillIds.SequenceEqual(["card:shengdu", Skill]), "Dong Wan has Shengdu and Jieling.");
        Require(game.GetAttackRange(Owner) == 1 && !CanSlash(game, hand[6], Far) &&
            Draft(game) is { MinCardCount: 2, MaxCardCount: 2, SelectedCardsDistinctSuits: true } draft &&
            draft.SelectableTargetSeats.Contains(Far), "Only Jieling can reach the opposite seat.");
        Reject(game, hand[0], hand[2]);

        // Two red cards pay for the same native Slash on both response branches.
        Convert(game, hand[0], hand[1], Far);
        var dodged = Cold(game, registry);
        Answer(dodged, choice => choice.Cards.Count == 1);
        AtPlay(dodged, Owner);
        CheckTarget(dodged, 4, 1);
        CheckRemainingSuits(dodged, hand);
        Same(dodged, GameReplay.Replay(dodged.CreateCheckpoint().Options, dodged.AcceptedCommands, registry));

        Answer(game, choice => choice.Cards.Count == 0);
        AtPlay(game, Owner);
        CheckTarget(game, 2, 0);
        Require(game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
            { SourceSeat: Owner, TargetSeat: Far, Amount: 1 } && CanSlash(game, hand[6], Near),
            "The second lost HP is not a second point of damage and Jieling leaves the normal Slash available.");
        game = Cold(game, registry);
        CheckRemainingSuits(game, hand);
        Play(game, Owner, hand[6], Near);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Near }, "The nearby player can Dodge.");
        Answer(game, choice => choice.Cards.Count == 1);
        AtPlay(game, Owner);
        Require(Marks(game, Near) == 0 && !CanSlash(game, hand[7], Near) &&
            Draft(game) is { } remaining && remaining.SelectableTargetSeats.Contains(Far),
            "Dodging the ordinary Slash grants no mark. Its spent quota does not block the remaining black pair.");

        Convert(game, hand[4], hand[5], Far);
        Answer(game, choice => choice.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: Far },
            "The opposite player enters dying from the follow-up HP loss.");
        CheckTarget(game, 0, 0);
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "peach" && choice.Cards.SequenceEqual([peach]));
        AtPlay(game, Owner);
        CheckTarget(game, 1, 0);
        Require(Draft(game) is null && game.Events.Count(e => e.Payload is CardUseDebitRecordedEvent) == 1,
            "All four suits are spent. Only the ordinary Slash consumed quota, including after rescue.");
        Reject(game, hand[2], hand[3]);

        for (var seat = 0; seat < 4; ++seat)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        }
        EnterPlay(game);
        Convert(game, hand[2], hand[3], Near);
        Answer(game, choice => choice.Cards.Count == 1);
        AtPlay(game, Owner);
        Require(Marks(game, Near) == 1, "The next Play phase accepts the previously spent suits and marks the new target.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckRemainingSuits(GameEngine game, int[] hand)
    {
        Require(Draft(game) is { } draft && draft.SelectableCardIds.Order().SequenceEqual(hand.Skip(4).Order()),
            "Both paid suits disappear from the draft even on a miss, including different cards of those suits.");
        Reject(game, hand[2], hand[4]);
        Reject(game, hand[3], hand[5]);
    }

    private static LegalAction? Draft(GameEngine game) => game.GetLegalActions(Owner)
        .SingleOrDefault(a => a.ProgramSkillId == Skill && a.ProgramActivationId == Binding);
    private static bool CanSlash(GameEngine game, int card, int target) => game.GetLegalActions(Owner)
        .Any(a => a.Kind == LegalActionKind.Slash && a.CardId == card && a.TargetSeats.SequenceEqual([target]));
    internal static int Marks(GameEngine game, int seat) =>
        game.CreateSnapshot(Owner).Players[seat].Markers?.SingleOrDefault(m => m.Kind == PlayerMarkerKind.Shengdu)?.Count ?? 0;
    private static void CheckTarget(GameEngine game, int hp, int marks) =>
        Require(game.CreateSnapshot(Owner).Players[Far].Hp == hp && Marks(game, Far) == marks,
            $"Expected the opposite target to have {hp} HP and {marks} Shengdu marks.");

    private static UseProgramSkillCommand Command(GameEngine game, int first, int second, int target) =>
        new(Owner, Skill, Binding, [first, second], [target], game.Revision, P(game)!.PromptId);
    private static void Reject(GameEngine game, int first, int second)
    {
        var revision = game.Revision;
        var paid = game.CardMovements.Count;
        Require(!game.Submit(Command(game, first, second, Far)).Accepted && game.Revision == revision &&
            game.CardMovements.Count == paid, "Same-suit or previously spent materials fail before payment.");
    }

    internal static void Convert(GameEngine game, int first, int second, int target)
    {
        Accept(game, Command(game, first, second, target));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == target &&
            game.ResolutionStack.OfType<CardUseFrame>().Single().Action is { EffectiveKind: CardKind.Slash } action &&
            action.ConversionChain is [{ SkillId: Skill, BindingId: Binding }] &&
            action.PhysicalCards.All(c => c.From == CardLocation.Hand(Owner)) &&
            action.PhysicalCards.Select(c => c.CardId).Order().SequenceEqual(new[] { first, second }.Order()),
            "Jieling uses exactly the selected hand cards and preserves the conversion on the native Slash.");
    }

    private static void EnterPlay(GameEngine game)
    {
        if (Next(game) is { SkillPrompt.SkillId: "card:shengdu" }) Skip(game);
        AtPlay(game, Owner);
    }

    private static (GameEngine, ContentRegistry) Opening(ContentDeckPhysicalCard[] stock)
    {
        var (game, registry) = AtTurnStart(stock, 0);
        EnterPlay(game);
        return (game, registry);
    }

    internal static (GameEngine, ContentRegistry) AtTurnStart(ContentDeckPhysicalCard[] stock, int normalDraw,
        string nearSkill = "standard:none", string lastSkill = "standard:none", bool startFaceDown = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, normalDraw, nearSkill, lastSkill, startFaceDown));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int normalDraw, string nearSkill, string lastSkill,
        bool startFaceDown = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jieling", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(startFaceDown ? new DongWanShengduChecks.FaceDownOpening(builder, Hero) : builder,
                Hero, "boundary:fu-huang-hou");
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", peer == Generals[Near] ? nearSkill : peer == Generals[3] ? lastSkill : "standard:none",
                    "qun", peer == Generals[Far] ? 4 : 8));
            const string deck = "fixture:jieling-deck";
            builder.AddDeck(new(deck, "董绾实牌", 8, normalDraw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "介绫", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
