using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlLiuYeChecks
{
    private const int Owner = 0;
    private const string Hero = "ol:liu-ye", PingyuanSkill = "ol:pingyuan", LiaoyiSkill = "ol:liaoyi",
        ChariotSkill = "equipment:ol-thunder-chariot", Mode = "identity:classic-ol-liu-ye";
    private const string MaChao = "ol:sp-ma-chao";
    private static string[] Generals(bool withMaChao = false) =>
        [Hero, withMaChao ? MaChao : "fixture:pingyuan-next", "fixture:pingyuan-peer", "fixture:pingyuan-last"];

    internal static void Pingyuan()
    {
        var (game, registry) = Opening(Stock(), hand: 3, skipPingyuan: false);
        Require(registry.Generals[Hero] is { FactionId: "wei", Gender: GeneralGender.Male, BaseHp: 3 } hero &&
            hero.SkillIds.SequenceEqual([PingyuanSkill, LiaoyiSkill]), "OL Liu Ye has the two printed skills.");
        PingyuanOffer(game);
        var later = Cold(game, registry);
        Skip(later);
        PingyuanOffer(later);
        Require(View(later, Owner).Equipment.Count == 0 && Hand(later, Owner).Length == 3,
            "Skipping at game start leaves the normal turn-start opportunity intact.");
        Activate(later);
        AtPlay(later, Owner);
        CheckVehicle(later, Owner);
        Require(Hand(later, Owner).Length == 4, "The turn-start installation draws exactly one card.");
        ReplayAll(later, registry);

        Activate(game);
        PingyuanOffer(game);
        var vehicle = CheckVehicle(game, Owner);
        Require(Hand(game, Owner).Length == 4 && game.CardMovements.Count(m => m.CardId == vehicle &&
            m.From == CardLocation.OutsideGame && m.To == CardLocation.Equipment(Owner)) == 1,
            "Game start installs one generated weapon and adds one card before the turn-start menu.");
        Activate(game);
        var menu = Next(game);
        Require(PingyuanTargets(menu, "pingyuan-move").SequenceEqual([1, 2, 3]) &&
            PingyuanTargets(menu, "pingyuan-slash").SequenceEqual([1, 2, 3]),
            "With the weapon, Liu Ye can move it or attack any other player, including the opposite seat.");
        game = Cold(game, registry);
        Answer(game, c => PingyuanAction(c) == "pingyuan-slash" && c.Targets.SequenceEqual([2]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 2 } && Hand(game, Owner).Length == 4,
            "The selected opponent answers a real Slash with no hand payment.");
        var dodged = Cold(game, registry);
        Answer(dodged, c => c.Cards.Count == 1);
        AtPlay(dodged, Owner);
        Require(View(dodged, 2).Hp == 8 && Hand(dodged, 2).Length == 2 && CheckVehicle(dodged, Owner) == vehicle,
            "Dodging the virtual Slash spends only the Dodge. No post-damage choice opens.");
        ReplayAll(dodged, registry);
        Answer(game, c => c.Cards.Count == 0);
        ChariotOffer(game, Owner);
        var skip = Cold(game, registry);
        Skip(skip);
        AtPlay(skip, Owner);
        Require(View(skip, 2).Hp == 7 && Hand(skip, 2).Length == 3, "The weapon's discard remains optional after damage.");
        ReplayAll(skip, registry);
        Activate(game);
        var hidden = Next(game);
        Require(hidden.PlayerSeat == Owner && hidden.Choices.Count == 3 && hidden.Choices.All(HiddenHandSlot) &&
            !hidden.ValidCardIds.Intersect(Hand(game, 2)).Any(), "Liu Ye sees three anonymous hand slots without card identities.");
        game = Cold(game, registry);
        Answer(game, c => HiddenHandSlot(c) && c.Parameters["slot-index"] == "0");
        AtPlay(game, Owner);
        Require(Hand(game, 2).Length == 2 && View(game, 2).Hp == 7 && Hand(game, Owner).Length == 4 &&
            CheckVehicle(game, Owner) == vehicle && game.CardMovements.Count(m => m.From == CardLocation.Hand(2) &&
                m.To == CardLocation.DiscardPile) == 1 && game.Events.Count(e => e.Payload is CardUseFinishedEvent
                    { CardKind: CardKind.Slash, CardId: 0 }) == 1,
            "The restored virtual Slash deals damage, discards one hand card and finishes once. The weapon stays installed.");
        ReplayAll(game, registry);
    }

    internal static void Chariot()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var own = Hand(probe, Owner);
        var holder = Hand(probe, 1);
        var occupied = Hand(probe, 2)[0];
        stock[own[0] - 1] = stock[holder[2] - 1] = stock[occupied - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[own[1] - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[own[2] - 1] = stock[holder[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[holder[0] - 1] = new("standard:slash", Suit.Heart, 10);
        var (game, registry) = Opening(stock, skipPingyuan: false);
        PingyuanOffer(game);
        Activate(game);
        PingyuanOffer(game);
        var first = CheckVehicle(game, Owner);
        Activate(game);
        Next(game);
        Answer(game, c => PingyuanAction(c) == "pingyuan-move" && c.Targets.SequenceEqual([1]));
        AtPlay(game, Owner);
        Require(CheckVehicle(game, 1) == first && game.GetAttackRange(Owner) == 1 && Hand(game, Owner).Length == 5 &&
            game.CardMovements.Count(m => m.CardId == first && m.From == CardLocation.Equipment(Owner) &&
                m.To == CardLocation.Equipment(1)) == 1, "The original weapon transfers intact without a second draw.");
        Play(game, Owner, own[0]);
        if (Next(game).SkillPrompt?.SkillId == LiaoyiSkill) Skip(game);
        AtPlay(game, Owner);
        Play(game, Owner, own[1], 3);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Play(game, 1, holder[0], 3);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 },
            "The new holder can use the weapon's range to reach the opposite seat.");
        Answer(game, c => c.Cards.Count == 0);
        ChariotOffer(game, 1);
        Activate(game);
        var delayed = Next(game);
        Require(delayed.PlayerSeat == 1 && delayed.Choices.Count(HiddenHandSlot) == 4 &&
            delayed.Choices.Any(c => c.Parameters.GetValueOrDefault("source-zone") == "Judgment" &&
                c.Cards.SequenceEqual([own[1]])), "The new holder can see the delayed card alongside hidden hand slots.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        AtPlay(game, 1);
        Require(View(game, 3).Judgment.Count == 0 && game.CardMovements.Any(m => m.CardId == own[1] &&
            m.From == CardLocation.Judgment(3) && m.To == CardLocation.DiscardPile),
            "The new holder discards the real delayed trick before it can judge.");
        Play(game, 1, holder[1], 3);
        ChariotOffer(game, 1);
        Skip(game);
        AtPlay(game, 1);
        Require(View(game, 3).Hp == 6 && Hand(game, 3).Length == 4, "A second, non-Slash wound also offers the weapon.");
        End(game, 1);
        AtPlay(game, 2);
        Play(game, 2, occupied);
        AtPlay(game, 2);
        End(game, 2);
        AtPlay(game, 3);
        End(game, 3);
        PingyuanOffer(game);
        var before = Hand(game, Owner).Length;
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, Owner);
        var second = CheckVehicle(game, Owner);
        Require(second != first && CheckVehicle(game, 1) == first && Hand(game, Owner).Length == before + 1 &&
            game.CardMovements.Any(m => m.CardId == own[0] && m.From == CardLocation.Equipment(Owner) &&
                m.To == CardLocation.DiscardPile), "A fresh vehicle replaces Liu Ye's mundane weapon while the first remains in play.");
        var replace = Cold(game, registry);
        Play(game, Owner, own[2], 1);
        ChariotOffer(game, Owner);
        Activate(game);
        Require(Next(game).Choices.Any(c => c.Parameters.GetValueOrDefault("source-zone") == "Equipment" &&
            c.Cards.SequenceEqual([first])), "The opponent's OL chariot can be selected as the post-damage discard.");
        Answer(game, c => c.Cards.SequenceEqual([first]));
        AtPlay(game, Owner);
        DestroyedVehicle(game, first, second);
        ReplayAll(game, registry);

        End(replace, Owner);
        AtPlay(replace, 1);
        Play(replace, 1, holder[2]);
        AtPlay(replace, 1);
        DestroyedVehicle(replace, first, second);
        for (var seat = 1; seat <= 3; ++seat)
        {
            AtPlay(replace, seat);
            End(replace, seat);
        }
        PingyuanOffer(replace);
        Activate(replace);
        var menu = Next(replace);
        Require(PingyuanTargets(menu, "pingyuan-move").SequenceEqual([3]) &&
            PingyuanTargets(menu, "pingyuan-slash").SequenceEqual([1, 2, 3]),
            "Occupied weapon slots exclude transfers without excluding those characters as Slash targets.");
        replace = Cold(replace, registry);
        Answer(replace, c => PingyuanAction(c) == "pingyuan-move" && c.Targets.SequenceEqual([3]));
        AtPlay(replace, Owner);
        Require(CheckVehicle(replace, 3) == second && View(replace, 1).Equipment.Single().Id == holder[2] &&
            View(replace, 2).Equipment.Single().Id == occupied, "Only the free weapon slot takes the new chariot.");
        ReplayAll(replace, registry);
    }

    internal static void Recast()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, owner: 1, withMaChao: true);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, owner: 1, skipPingyuan: false, withMaChao: true);
        Activate(game);
        AtPlay(game, 0);
        var vehicle = CheckVehicle(game, 1);
        Play(game, 0, slash, 1);
        if (Next(game).SkillPrompt?.SkillId == LiaoyiSkill) Skip(game);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "ol:zhuiji" },
            "The adjacent Ma Chao offers the original chariot as payment.");
        foreach (var recast in new[] { false, true })
        {
            var branch = Cold(game, registry);
            var cards = Hand(branch, 1).Length;
            Answer(branch, choice => recast
                ? choice.Parameters.GetValueOrDefault("penalty-option") == "recast"
                : choice.Parameters.GetValueOrDefault("penalty-option") == "discard" && choice.Cards.SequenceEqual([vehicle]));
            if (Next(branch).SkillPrompt?.SkillId == LiaoyiSkill) Skip(branch);
            Require(Next(branch).Kind == DecisionKind.RespondDodge && Hand(branch, 1).Length == cards + (recast ? 1 : 0) &&
                branch.Events.Any(e => e.Payload is SlashTargetPenaltyFinishedEvent { Completed: true, TargetSeat: 1 } paid &&
                    paid.Recast == recast && paid.ActualDrawCount == (recast ? 1 : 0)),
                "Both payment paths settle once before the same Slash resumes. Only a recast draws.");
            var loss = branch.CardMovements.Single(m => m.CardId == vehicle && m.From == CardLocation.Equipment(1));
            Require(loss.To == CardLocation.OutsideGame && (loss.Reason == CardMoveReasons.RecastDiscard) == recast,
                "The original payment destroys the OL chariot directly and retains its reason.");
            DodgeLiaoyiAttack(branch, 1);
            AtPlay(branch, 0);
            ReplayAll(branch, registry);
        }
    }

    internal static void Ai()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 80).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 2, 4));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        var owner = game.State.Players.Single(p => p.GeneralId == Hero).Seat;
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.CardMovements.Any(m => m.CardKind == CardKind.OlThunderChariot && m.From == CardLocation.OutsideGame &&
                m.To == CardLocation.Equipment(owner)) && game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent
                { SkillId: ChariotSkill, Activated: true, Completed: true }),
            "Four AIs complete a match with an installed OL chariot and an actual post-damage discard.");
        game = Cold(game, registry);
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The full AI replay preserves the winner.");
        Same(game, replay);
    }

    private static int CheckVehicle(GameEngine game, int seat)
    {
        var card = View(game, seat).Equipment.Single(c => c.Kind == CardKind.OlThunderChariot);
        Require(card is { Suit: Suit.Diamond, Rank: 9 } && game.GetAttackRange(seat) == 9,
            "The OL weapon is the diamond nine with attack range nine.");
        return card.Id;
    }

    private static void DestroyedVehicle(GameEngine game, int first, int second) =>
        Require(CheckVehicle(game, Owner) == second && game.CreateCardZoneDiagnostics().Single(c => c.CardId == first)
                .Location == CardLocation.OutsideGame &&
            game.CardMovements.Count(m => m.CardId == first && m.From == CardLocation.Equipment(1) &&
                m.To == CardLocation.OutsideGame) == 1 &&
            !game.CardMovements.Any(m => m.CardId == first && m.To == CardLocation.DiscardPile),
            "The departing OL vehicle is destroyed exactly once and the other one survives.");

    private static bool HiddenHandSlot(PromptChoice choice) => choice.Parameters.GetValueOrDefault("source-zone") == "Hand" &&
        choice.Cards.Count == 0 && int.TryParse(choice.Parameters.GetValueOrDefault("slot-index"), out _);
    private static string? PingyuanAction(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static IEnumerable<int> PingyuanTargets(PendingDecision prompt, string action) =>
        prompt.Choices.Where(c => PingyuanAction(c) == action).Select(c => c.Targets.Single()).Order();
    private static void PingyuanOffer(GameEngine game) =>
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: PingyuanSkill },
            "Liu Ye receives his optional Pingyuan offer.");
    private static void ChariotOffer(GameEngine game, int seat) =>
        Require(Next(game) is { SkillPrompt.SkillId: ChariotSkill } prompt && prompt.PlayerSeat == seat,
            $"Only the current chariot holder at seat {seat} can choose to discard after damage.");

    private static void SkipPingyuan(GameEngine game)
    {
        for (var i = 0; i < 2 && Next(game).SkillPrompt?.SkillId == PingyuanSkill; ++i)
            Skip(game);
        Next(game);
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, int owner = Owner, bool skipPingyuan = true, bool withMaChao = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, draw, withMaChao: withMaChao));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        var seats = Generals(withMaChao);
        (seats[0], seats[owner]) = (seats[owner], seats[0]);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        if (skipPingyuan)
        {
            SkipPingyuan(game);
            AtPlay(game, 0);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int draw, int peerHp = 8, bool withMaChao = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-liu-ye", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var generals = Generals(withMaChao);
            var count = withMaChao ? 2 : 1;
            CharacterFixtureContent.Register(builder, generals[..count]);
            foreach (var peer in generals.Skip(count))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", peerHp));
            const string deck = "fixture:ol-liu-ye-deck";
            builder.AddDeck(new(deck, "刘晔实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "刘晔", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
