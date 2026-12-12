using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CaoAnMinXianweiChecks
{
    private const string Hero = "card:cao-an-min", Skill = "card:xianwei", Mode = "identity:classic-xianwei";
    private const int Owner = 0, Recipient = 1, Opposite = 2;
    private static readonly string[] Generals = [Hero, "fixture:xianwei-recipient", "fixture:xianwei-opposite", "fixture:xianwei-last"];
    private static readonly EquipmentSlot[] Slots = [EquipmentSlot.Armor, EquipmentSlot.Weapon,
        EquipmentSlot.OffensiveHorse, EquipmentSlot.DefensiveHorse, EquipmentSlot.Treasure];

    internal static void AiSelection()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 72).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, ModeId = Mode, PlayerCount = 4, HumanSeat = -1, HumanRole = null,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Resolved() => game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Skill, Activated: true, Completed: true });
        for (var step = 0; step < 400 && game.State.Winner == Winner.None && !Resolved(); ++step)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Resolved(), "AI must pay a slot and choose a recipient for the missing equipment draw.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void ValidateBindings()
    {
        const string effects = """
            {"op":"abolishEquipmentSlot","target":"owner","resultBind":"slot"},
            {"op":"selectTarget","target":"owner","targetKind":"otherLiving"},
            {"op":"useRandomDeckEquipment","target":"owner","sourceBind":"slot","resultBind":"card","outcomeBind":"result"},
            {"op":"draw","target":"selectedTarget","amount":1,"awaitMovementTriggers":true,
             "condition":{"kind":"choiceIs","sourceBind":"result","optionId":"missing"}}
            """;
        Load(effects);
        Reject(effects.Replace("sourceBind\":\"slot", "sourceBind\":\"unpaid"), "earlier equipment slot payment");
        Reject(effects.Replace("otherLiving", "anyLiving"), "declared participant kind");
        Reject(effects.Replace("missing", "empty"), "unknown choice result");
        Reject(effects.Replace(",\"outcomeBind\":\"result\"", ""), "Slot-matched equipment");

        static void Load(string steps) => SkillProgramCatalog.LoadCurrent($$"""
            {"skills":[{"id":"fixture:slot","revision":1,"triggers":[{
              "id":"test","window":"turnStartBeforeNormalFlow","subject":"owner","optional":false,"effects":[{{steps}}]}]}]}
            """, $$"""
            {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
              "fixture:slot":{"name":"废栏","description":"废除一个装备栏。"} } }
            """);
        static void Reject(string steps, string expected)
        {
            try { Load(steps); }
            catch (InvalidOperationException e) when (e.Message.Contains(expected, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException("The loader accepted a malformed slot-matched equipment binding.");
        }
    }

    internal static void Mounts()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 32).ToArray();
        var (probe, _) = Start(stock);
        var top = Pile(probe);
        stock[top[4] - 1] = new("standard:defensive_horse", Suit.Heart, 5);
        stock[top[6] - 1] = new("standard:offensive_horse", Suit.Spade, 5);
        stock[top[8] - 1] = new("standard:offensive_horse", Suit.Club, 5);
        foreach (var slot in new[] { EquipmentSlot.OffensiveHorse, EquipmentSlot.DefensiveHorse })
        {
            var (game, registry) = Start(stock);
            Answer(game, c => c.Parameters.GetValueOrDefault("slot") == slot.ToString());
            game = Cold(game, registry);
            Answer(game, c => c.Targets.SequenceEqual([Recipient]));
            AtPlay(game, Owner);
            var id = View(game, Recipient).Equipment.Single().Id;
            Require((slot == EquipmentSlot.DefensiveHorse ? id == top[4] : id == top[6] || id == top[8]) &&
                game.Events.Select(e => e.Payload).OfType<EquipmentChangedEvent>()
                    .Single(e => e.CardId == id).Slot == slot,
                "Only the corresponding mount subtype may be used, including when several cards match.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 48).ToArray();
        var (probe, _) = Start(stock);
        var top = Pile(probe);
        var ownWeapon = View(probe, Owner).Hand[0].Id;
        var oldWeapon = View(probe, Recipient).Hand[0].Id;
        stock[ownWeapon - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[oldWeapon - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        // The sole armor and the first weapon leave the deck with Cao Anmin's own draws.
        stock[top[0] - 1] = new("standard:bagua", Suit.Heart, 2);
        stock[top[5] - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        stock[top[9] - 1] = new("standard:crossbow", Suit.Heart, 1);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 4, Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Skill]), "Cao Anmin owns Xianwei.");
        var initial = View(game, Owner);
        for (var turn = 0; turn < Slots.Length; turn++)
        {
            var slot = Slots[turn];
            var offer = Next(game);
            Require(offer is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } &&
                offer.Choices.Select(c => c.Parameters.GetValueOrDefault("slot")).Order()
                    .SequenceEqual(Slots.Skip(turn).Select(s => s.ToString()).Order()),
                "The locked preparation choice offers every remaining slot exactly once, without a skip.");
            if (turn == 1) game = Cold(game, registry);
            var start = game.CardMovements.Count;
            var hand = View(game, Owner).HandCount;
            var other = View(game, Recipient).HandCount;
            Answer(game, c => c.Parameters.GetValueOrDefault("slot") == slot.ToString());
            var target = Next(game);
            var draws = Draws(game, start, Owner);
            Require(target.PlayerSeat == Owner && target.Choices.All(c => c.Targets.Count == 1) &&
                target.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]) &&
                draws.Length == 4 - turn && View(game, Owner).HandCount == hand + draws.Length &&
                View(game, Recipient).HandCount == other && Slots.Select(s => Capacity(game, s))
                    .SequenceEqual(Slots.Select((_, i) => i <= turn ? 0 : 1)),
                $"Abolishing {slot} precedes the {4 - turn} draws and compulsory other-player choice.");
            if (turn is 1 or 4) game = Cold(game, registry);
            if (turn == 1) CheckClosedRecipient(Cold(game, registry), registry, top[9]);
            Answer(game, c => c.Targets.SequenceEqual([Recipient]));
            if (turn == 1)
            {
                Require(Next(game) is { PlayerSeat: Recipient, SkillPrompt.SkillId: "fixture:watch-replacement" } &&
                    View(game, Recipient).Equipment.Single().Id == top[9],
                    "The recipient's original equipment loss opens a window after the new weapon enters.");
                game = Cold(game, registry);
                Skip(game);
            }
            AtPlay(game, Owner);
            if (turn == 1)
            {
                Require(draws.SequenceEqual(top[5..8]) && View(game, Recipient).HandCount == other,
                    "The first remaining weapon is in the owner's draw, and a later matching card replaces the fallback draw.");
                CheckReplacement(game, start, ownWeapon, oldWeapon, top[9]);
            }
            else
            {
                var fallback = Draws(game, start, Recipient);
                Require(fallback.Length == 1 && View(game, Recipient).HandCount == other + 1 &&
                    View(game, Recipient).Hand.Any(c => c.Id == fallback[0]),
                    $"An absent {slot} gives exactly one real card to the chosen recipient.");
                if (turn == 0)
                    Require(draws.SequenceEqual(top[..4]) && fallback[0] == top[4] &&
                        View(game, Recipient).Equipment.Count == 0 &&
                        !game.GetLegalActions(Owner).Any(a => a.CardId == top[0] && a.Kind == LegalActionKind.Equip),
                        "The sole armor has already been drawn, so the recipient draws the fifth card. The closed slot cannot equip it.");
            }

            var complete = turn == Slots.Length - 1;
            var owner = View(game, Owner);
            Require(owner.Hp == initial.Hp && owner.MaxHp == initial.MaxHp + (complete ? 2 : 0),
                "Only closing the final slot adds two maximum HP, without healing.");
            CheckRange(game, Owner, Opposite, complete);
            if (turn == 0) Equip(game, Owner, ownWeapon);
            End(game, Owner);
            AtPlay(game, Recipient);
            if (turn == 0) Equip(game, Recipient, oldWeapon);
            if (complete) CheckRange(game, Recipient, 3, false);
            End(game, Recipient);
            AtPlay(game, Opposite);
            CheckRange(game, Opposite, Owner, complete);
            End(game, Opposite);
            AtPlay(game, 3);
            End(game, 3);
        }

        var beforeSixth = game.CardMovements.Count;
        AtPlay(game, Owner);
        game = Cold(game, registry);
        Require(View(game, Owner).MaxHp == initial.MaxHp + 2 && View(game, Owner).Hp == initial.Hp &&
            Slots.All(s => Capacity(game, s) == 0) && Draws(game, beforeSixth, Owner).Length == 0 &&
            Draws(game, beforeSixth, Recipient).Length == 0 &&
            game.Events.Select(e => e.Payload).OfType<MaximumHpChangedEvent>().Count(e => e.PlayerSeat == Owner && e.Delta == 2) == 1,
            "The sixth preparation has no slot prompt, repeat reward or fallback draw.");
        CheckRange(game, Owner, Opposite, true);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckClosedRecipient(GameEngine game, ContentRegistry registry, int weapon)
    {
        var before = View(game, 3);
        var remaining = game.CreateSnapshot(Owner).DrawPileCount;
        var start = game.CardMovements.Count;
        Require(before.EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon, 1) == 0 && Pile(game).Contains(weapon),
            "The alternate recipient has a closed weapon slot while a matching weapon is still in the deck.");
        Answer(game, c => c.Targets.SequenceEqual([3]));
        AtPlay(game, Owner);
        Require(View(game, 3).HandCount == before.HandCount && View(game, 3).Equipment.Count == 0 &&
            game.CreateSnapshot(Owner).DrawPileCount == remaining && Pile(game).Contains(weapon) &&
            !game.CardMovements.Skip(start).Any(m => m.CardId == weapon || m.To == CardLocation.Hand(3)),
            "An unusable matching weapon stays in the deck and does not entitle its recipient to a fallback draw.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckReplacement(GameEngine game, int start, int ownWeapon, int oldWeapon, int replacement)
    {
        var moves = game.CardMovements.Skip(start).ToArray();
        var removed = moves.Single(m => m.CardId == ownWeapon && m.From == CardLocation.Equipment(Owner) && m.To == CardLocation.DiscardPile);
        var drawn = moves.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(Owner)).ToArray();
        var used = moves.Single(m => m.CardId == replacement && m.From == CardLocation.DrawPile && m.To == CardLocation.Processing);
        var lost = moves.Single(m => m.CardId == oldWeapon && m.From == CardLocation.Equipment(Recipient) && m.To == CardLocation.DiscardPile);
        var equipped = moves.Single(m => m.CardId == replacement && m.From == CardLocation.Processing && m.To == CardLocation.Equipment(Recipient));
        var entry = game.Events.Select(e => e.Payload).OfType<EquipmentChangedEvent>().Single(e => e.CardId == replacement);
        Require(removed.Sequence < drawn[0].Sequence && drawn[^1].Sequence < used.Sequence &&
            used.Sequence < lost.Sequence && lost.Sequence < equipped.Sequence &&
            View(game, Owner).Equipment.Count == 0 && View(game, Recipient).Equipment.Single().Id == replacement &&
            entry is { PlayerSeat: Recipient, Slot: EquipmentSlot.Weapon } && entry.ReplacedCardId == oldWeapon &&
            game.Events.Select(e => e.Payload).OfType<CardUseFinishedEvent>().Count(e =>
                e.ResolutionId == entry.ResolutionId && e.CardId == replacement) == 1,
            "The occupied slot is paid before drawing. The recipient then uses the physical deck weapon and replaces the old one exactly once.");
    }

    private static void CheckRange(GameEngine game, int seat, int target, bool expected)
    {
        var slashes = game.GetLegalActions(seat).Where(a => a.Kind == LegalActionKind.Slash).ToArray();
        Require(game.GetCombatDistance(seat, target) == 2 && game.GetAttackRange(seat) == 1 && slashes.Length > 0 &&
            slashes.Any(a => a.TargetSeats.SequenceEqual([target])) == expected,
            $"Seat {seat} to {target} must have Slash permission={expected} without changing distance or printed range.");
    }

    private static void Equip(GameEngine game, int seat, int id)
    {
        Accept(game, new PlayCardCommand(seat, id, [], game.Revision, P(game)!.PromptId));
        AtPlay(game, seat);
        Require(View(game, seat).Equipment.Single().Id == id, "The original weapon occupies its real slot.");
    }

    private static int[] Draws(GameEngine game, int start, int seat) => game.CardMovements.Skip(start)
        .Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(seat)).Select(m => m.CardId).ToArray();
    private static int Capacity(GameEngine game, EquipmentSlot slot) =>
        View(game, Owner).EquipmentSlotCapacities?.GetValueOrDefault(slot, 1) ?? 1;
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void End(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void AtPlay(GameEngine game, int seat) => Require(Next(game) is { Kind: DecisionKind.PlayCard } play &&
        play.PlayerSeat == seat, $"Expected seat {seat}'s Play decision.");
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Same(game, copy);
        return copy;
    }

    private static void Same(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve slots, hands, native equipment movement and all four views.");

    private static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xianwei", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            const string closed = "fixture:xianwei-no-weapon", watch = "fixture:watch-replacement";
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{closed}}","revision":1,"triggers":[
                  {"id":"close-weapon","window":"gameStarting","subject":"owner","optional":false,
                   "effects":[{"op":"alterEquipmentSlots","target":"owner","equipmentSlots":["weapon"],"amount":0}]}]},
                  {"id":"{{watch}}","revision":1,"triggers":[
                   {"id":"replace","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],
                    "movementOccurrence":"perCard","optional":true,"effects":[{"op":"draw","target":"owner","amount":1}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                  "{{watch}}":{"name":"失去装备","description":"失去装备时可摸一张牌。"},
                  "{{closed}}":{"name":"废武器栏","description":"游戏开始时废除武器栏。"} } }
                """);
            builder.AddSkill(new(closed, "废武器栏", "游戏开始时废除武器栏。") { Program = catalog.Programs[closed] });
            builder.AddSkill(new(watch, "失去装备", "失去装备时可摸一张牌。") { Program = catalog.Programs[watch] });
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", peer == Generals[3] ? closed : peer == Generals[Recipient] ? watch : "standard:none", "qun", 8));
            const string deck = "fixture:xianwei-deck";
            builder.AddDeck(new(deck, "险卫实牌", 2, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "险卫", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
