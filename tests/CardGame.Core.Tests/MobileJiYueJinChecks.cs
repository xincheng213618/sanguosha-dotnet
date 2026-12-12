using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiYueJinChecks
{
    private const string Hero = "mobile:ji-yue-jin", Xianjian = "mobile:xianjian",
        ZheruiSkill = "mobile:zherui", Heyu = "mobile:ji-yue-jin-heyu";
    private const string Mode = "identity:classic-mobile-ji-yue-jin";

    internal static void XianjianDraw()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { Gender: GeneralGender.Male, BaseHp: 4, FactionId: "wei" } general &&
            general.SkillIds.Order().SequenceEqual(new[] { Xianjian, ZheruiSkill, Heyu }.Order()) &&
            !registry.Skills[ZheruiSkill].Tags.HasFlag(SkillTag.Locked) && registry.Skills[Heyu].Tags.HasFlag(SkillTag.Locked),
            "Ji Yue Jin has Xianjian, mandatory Zherui and locked Heyu.");
        var top = Pile(game);
        var original = Hand(game, 1);
        Play(game, 0, slash, 1);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Xianjian } &&
            !game.Events.Any(e => e.Payload is ResponseRequestedEvent), "Xianjian is optional before the Slash response.");
        var skipped = Cold(game, registry);
        Skip(skipped);
        Dodge(skipped, 1, original[0]);
        AtPlay(skipped, 0);
        Require(Pile(skipped).SequenceEqual(top) && Hand(skipped, 1).Length == original.Length - 1 &&
            View(skipped, 1).Equipment.Count == 0 && View(skipped, 1).Hp == 4,
            "Declining leaves the original Slash to resolve with no draw, discard or placement.");
        ReplayAll(skipped, registry);

        Activate(game);
        CheckBranches(game, 0, Xianjian);
        Choose(game, "xianjian-draw");
        var discard = PrivateMenu(game, 1, Xianjian);
        Require(Hand(game, 0).Contains(top[0]) && Pile(game).SequenceEqual(top.Skip(1)) &&
            discard.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(original.Order()) &&
            game.CreateSnapshot(0).Players[1].Hand.Count == 0,
            "Yue Jin draws one card while only the target sees which hand cards may be discarded.");
        game = Cold(game, registry);
        Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([original[2]]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 } &&
            Hand(game, 1).Order().SequenceEqual(original.Except([original[2]]).Order()) &&
            game.CardMovements.Any(m => m.CardId == original[2] && m.From == CardLocation.Hand(1) && m.To == CardLocation.DiscardPile),
            "An empty field still costs exactly one card, before the target can Dodge.");
        Dodge(game, 1, original[0]);
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 4 && View(game, 1).Equipment.Count == 0 &&
            Pile(game).SequenceEqual(top.Skip(1)), "The draw branch never places the Slash.");
        ReplayAll(game, registry);
    }

    internal static void XianjianEquip()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Heart, 10);
        var (game, registry) = Opening(stock);
        var top = Pile(game);
        BeginPlacement(game, slash);
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        CheckSlots(game, Xianjian, Enum.GetValues<EquipmentSlot>());
        Require(View(game, 1).Hp == 3 && View(game, 1).Equipment.Count == 0,
            "The original Slash has already dealt its damage before Yue Jin chooses an empty slot.");
        game = Cold(game, registry);
        ChooseSlot(game, EquipmentSlot.Treasure);
        AtPlay(game, 0);
        CheckPlacement(game, slash, EquipmentSlot.Treasure);
        Require(Pile(game).SequenceEqual(top) && Hand(game, 1).Length == 4,
            "Placement neither draws for Yue Jin nor discards the target's hand.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void Zherui()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 6);
        var slash = Hand(probe, 0)[0];
        var other = Hand(probe, 1);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[other[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[other[2] - 1] = new("standard:lightning", Suit.Spade, 1);
        stock[other[3] - 1] = new("standard:slash", Suit.Diamond, 9);
        var (game, registry) = Opening(stock, hand: 6);
        BeginPlacement(game, slash);
        Dodge(game, 1, other[0]);
        CheckSlots(game, Xianjian, Enum.GetValues<EquipmentSlot>());
        ChooseSlot(game, EquipmentSlot.Armor);
        AtPlay(game, 0);
        CheckPlacement(game, slash, EquipmentSlot.Armor);
        EndToNext(game, 0);
        AtPlay(game, 1);
        Play(game, 1, other[1]);
        AtPlay(game, 1);
        Play(game, 1, other[2], 1);
        AtPlay(game, 1);
        var dodge = Hand(game, 2)[0];
        var top = Pile(game);
        Play(game, 1, other[3], 2);
        CheckBranches(game, 1, ZheruiSkill);
        var equip = Cold(game, registry);
        Choose(equip, "xianjian-equip");
        Dodge(equip, 2, dodge);
        CheckSlots(equip, ZheruiSkill, [EquipmentSlot.OffensiveHorse, EquipmentSlot.DefensiveHorse, EquipmentSlot.Treasure]);
        equip = Cold(equip, registry);
        ChooseSlot(equip, EquipmentSlot.OffensiveHorse);
        AtPlay(equip, 1);
        CheckPlacement(equip, slash, EquipmentSlot.Armor);
        CheckPlacement(equip, other[3], EquipmentSlot.OffensiveHorse);
        Require(View(equip, 2).Equipment.Count == 0 && View(equip, 2).Hp == 4 && Pile(equip).SequenceEqual(top),
            "Zherui places the new Slash on its user, even when the actual target Dodges.");
        ReplayAll(equip, registry);

        Choose(game, "xianjian-draw");
        var discard = PrivateMenu(game, 1, ZheruiSkill);
        Require(Hand(game, 0).Contains(top[0]) && Pile(game).SequenceEqual(top.Skip(1)) &&
            discard.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(new[] { slash, other[1], other[4], other[5] }.Order()),
            "Zherui draws for Yue Jin. Lightning counts toward X but is not a discard candidate.");
        Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([other[4]]));
        PrivateMenu(game, 1, ZheruiSkill);
        Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([other[1]]));
        var last = PrivateMenu(game, 1, ZheruiSkill);
        Require(last.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(new[] { slash, other[5] }.Order()) &&
            Hand(game, 1).Contains(other[4]) && View(game, 1).Equipment.Count == 2,
            "Two selected cards remain in place and cannot be selected twice.");
        game = Cold(game, registry);
        Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([other[5]]));
        Dodge(game, 2, dodge);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 0 && View(game, 1).Equipment.Single().Id == slash &&
            View(game, 1).Judgment.Single().Id == other[2] && View(game, 2).Hp == 4,
            "The planted Slash, ordinary equipment and delayed trick require exactly three cards in one discard.");
        ReplayAll(Cold(game, registry), registry);
    }

    private static void BeginPlacement(GameEngine game, int slash)
    {
        Play(game, 0, slash, 1);
        Require(Next(game).SkillPrompt?.SkillId == Xianjian, "A single-target physical Slash offers Xianjian.");
        Activate(game);
        CheckBranches(game, 0, Xianjian);
        Choose(game, "xianjian-equip");
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 } && View(game, 1).Equipment.Count == 0,
            "Choosing placement does not bypass the Slash response.");
    }

    private static void Dodge(GameEngine game, int seat, int card)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } p && p.PlayerSeat == seat,
            "The original target gets the Dodge response.");
        Answer(game, c => c.Cards.SequenceEqual([card]));
    }

    private static PendingDecision PrivateMenu(GameEngine game, int seat, string skill)
    {
        var p = Next(game);
        Require(p.IsPrivate && p.PlayerSeat == seat && p.SkillPrompt?.SkillId == skill &&
            game.CreateSnapshot(seat).PendingDecision?.PromptId == p.PromptId &&
            Enumerable.Range(-1, 5).Where(s => s != seat).All(s => game.CreateSnapshot(s).PendingDecision is null),
            $"Only seat {seat} sees the {skill} choices.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(1 - seat, p.PromptId, p.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision && P(game)?.PromptId == p.PromptId, "A different seat cannot choose on this player's behalf.");
        return p;
    }

    private static void CheckBranches(GameEngine game, int seat, string skill) =>
        Require(PrivateMenu(game, seat, skill).Choices.Select(c => c.Parameters["program-action"]).Order()
            .SequenceEqual(["xianjian-draw", "xianjian-equip"]), "The chooser sees exactly the two available branches.");

    private static void CheckSlots(GameEngine game, string skill, EquipmentSlot[] expected) =>
        Require(PrivateMenu(game, 0, skill).Choices.Select(c => c.Parameters["slot"]).Order()
            .SequenceEqual(expected.Select(s => s.ToString()).Order()), "Yue Jin chooses only from the holder's empty slots.");

    private static void ChooseSlot(GameEngine game, EquipmentSlot slot) =>
        Choose(game, "xianjian-slot", c => c.Parameters["slot"] == slot.ToString());

    private static void CheckPlacement(GameEngine game, int card, EquipmentSlot slot) =>
        Require(Enumerable.Range(0, 4).All(seat => game.CreateSnapshot(seat).Players[1].Equipment
                .Any(c => c.Id == card && c.OccupiedEquipmentSlot == slot &&
                    c is { Kind: CardKind.Slash, SkillMarkLabel: "陷坚", IsBone: false })) &&
            game.CardMovements.Count(m => m.CardId == card && m.To == CardLocation.Equipment(1)) == 1 &&
            game.Events.Count(e => e.Payload is CardUseFinishedEvent end && end.CardId == card) == 1,
            "All players see the original Slash in the chosen slot after its one native use finishes.");

    private static void Choose(GameEngine game, string action, Func<PromptChoice, bool>? predicate = null) =>
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == action && (predicate?.Invoke(c) ?? true));

    private static PendingDecision? P(GameEngine game) => BoundaryLiDianChecks.P(game);
    private static PendingDecision Next(GameEngine game) => BianXiDunxiChecks.Next(game);
    private static void Answer(GameEngine game, Func<PromptChoice, bool> select)
    {
        var p = Next(game);
        Accept(game, new AnswerPromptCommand(p.PlayerSeat, p.PromptId, p.Choices.First(select).Id, game.Revision));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry) => BianXiDunxiChecks.Cold(game, registry);
    private static void EndToNext(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        Next(game);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The replay preserves the winner.");
        Same(game, replay);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats() => [Hero, "fixture:yue-jin-1", "fixture:yue-jin-2", "fixture:yue-jin-3"];

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, string[]? seats = null)
    {
        var generals = seats ?? Seats();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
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
        public PackageManifest Manifest { get; } = new("fixture-mobile-ji-yue-jin", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var registered = generals.Where(id => id is Hero or "mobile:ji-li-dian" or "mobile:ji-zhang-liao" or "classic:cao-cao" or "classic:guan-yu").ToArray();
            CharacterFixtureContent.Register(builder, registered);
            foreach (var id in generals.Except(registered))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:mobile-ji-yue-jin-deck";
            builder.AddDeck(new(deck, "陷坚实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "骥乐进", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
