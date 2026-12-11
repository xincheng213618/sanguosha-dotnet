using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieLiuFengChecks
{
    private const string Hero = "card:anniversary-jie-liu-feng", Skill = "card:anniversary-jie-xiansi";
    private const string Classic = "classic:liu-feng", ClassicSkill = "classic:xiansi";
    private const string Own = "own-pile-slash", Foreign = "public-pile-slash";
    private const string Borrowed = "fixture:xiansi-borrowed", Qinglong = "fixture:xiansi-qinglong";
    private const string Mode = "identity:classic-anniversary-jie-liu-feng", Deck = "fixture:anniversary-jie-liu-feng-deck";
    private static readonly string[] Peers = ["fixture:xiansi-neighbor", "fixture:xiansi-across", "fixture:xiansi-last"];

    internal static void OwnPileSlashPaysOneAndStopsAtCurrentHpCold()
    {
        var (game, registry) = AboveHp(Hero, Skill);
        Require(registry.Generals[Hero] is { BaseHp: 4, FactionId: "shu", Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Skill]), "The anniversary edition has its own single Xiansi.");
        CheckDuel(Cold(game, registry));

        game = Cold(game, registry);
        var pile = Inverse(game);
        var hand = View(game, 0).Hand.Select(card => card.Id).ToArray();
        var id = pile[^1];
        var action = game.GetLegalActions(0).Single(IsOwn);
        Require(action is { ProgramSkillOwnerSeat: 0, MinCardCount: 1, MaxCardCount: 1, TargetSeats.Count: 0 } &&
            action.SelectableCardIds.Order().SequenceEqual(pile.Order()) &&
            action.SelectableTargetSeats.Order().SequenceEqual([1, 3]),
            "At one above HP, every single Inverse is selectable and only the two neighbors are in range.");
        var brain = new SimpleAiBrain(0, 113, AiDecisionPolicy.CurrentVersion);
        var view = game.CreateSnapshot(0);
        var cost = brain.ChooseActiveSkillCards(view, action);
        Require(cost is [var inverse] && pile.Contains(inverse) &&
            brain.ChooseActiveSkillTargets(view, action, cost) is [1 or 3] && Inverse(game).SequenceEqual(pile),
            "The AI can prepare one public cost and a legal target from its own view without paying early.");
        var command = new UseProgramSkillCommand(0, Skill, Own, [id], [1], game.Revision, P(game)!.PromptId)
            { SkillOwnerSeat = action.ProgramSkillOwnerSeat };
        Reject(game, command with { CardIds = [hand[0]] });
        Reject(game, command with { TargetSeats = [2] });
        Reject(game, command with { TargetSeats = [1, 3] });
        Reject(game, command with { ActivationId = Foreign });
        Reject(game, command with { SkillOwnerSeat = 1 });
        Accept(game, command);
        var use = AwaitDodge(game, 0, 1, Own, [id]);
        Require(Inverse(game).SequenceEqual(pile.Except([id])) && View(game, 0).Hp == Inverse(game).Length,
            "Only the selected Inverse leaves the public pile before the defender responds.");
        game = Cold(game, registry);
        FinishSlash(game, use, 0, 1, [id], hand);
        Require(!game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash || IsOwn(a)),
            "The virtual Slash consumes the ordinary Slash allowance even with a physical Slash still in hand.");

        NextRound(game);
        Skip(game);
        Settle(game);
        Require(Inverse(game).Length == View(game, 0).Hp && game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash) &&
            !game.GetLegalActions(0).Any(IsOwn), "With a fresh Slash allowance, equality with current HP still blocks Xiansi.");
        Reject(game, command with { CardIds = [pile[0]], ExpectedRevision = game.Revision, PromptId = P(game)!.PromptId });
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (classic, _) = AboveHp(Classic, ClassicSkill);
        Require(!classic.GetLegalActions(0).Any(a => a.ProgramSkillId == ClassicSkill || a.ConversionSource?.SkillId == ClassicSkill),
            "The classic owner has no own-pile attack even above HP.");
    }

    internal static void ForeignPileSlashStillCostsTwoCold()
    {
        var (game, registry) = Start(Hero);
        Collect(game, Skill, [2, 3]);
        End(game, 0);
        var pile = Inverse(game);
        var hand = View(game, 1).Hand.Select(card => card.Id).ToArray();
        var action = game.GetLegalActions(1).Single(a => a.ProgramSkillId == Skill);
        Require(action is { ProgramSkillOwnerSeat: 0, ProgramActivationId: Foreign, MinCardCount: 2, MaxCardCount: 2 } &&
            action.TargetSeats.SequenceEqual([0]) && action.SelectableCardIds.Order().SequenceEqual(pile.Order()),
            "The adjacent player can still spend the two public Inverses to attack their owner.");
        var command = new UseProgramSkillCommand(1, Skill, Foreign, pile, [0], game.Revision, P(game)!.PromptId)
            { SkillOwnerSeat = 0 };
        Reject(game, command with { CardIds = [pile[0]] });
        Accept(game, command);
        var use = AwaitDodge(game, 1, 0, Foreign, pile);
        game = Cold(game, registry);
        FinishSlash(game, use, 1, 0, pile, hand);
        Require(Inverse(game).Length == 0, "The borrowed attack consumes both Inverses.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void BorrowedSwordUsesOneInverseAndKeepsWeaponCold()
    {
        var (game, registry) = AboveHp(Hero, Skill, CardKind.BorrowedSword);
        var weapon = EquipBlade(game);
        End(game, 0);
        var borrowed = game.GetLegalActions(1).Single(a => a.Kind == LegalActionKind.BorrowedSword && a.TargetSeats.SequenceEqual([0, 3]));
        Accept(game, new PlayCardCommand(1, borrowed.CardId!.Value, borrowed.TargetSeats, game.Revision, P(game)!.PromptId, borrowed.PlayedCardKind));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0, TargetSeat: 3 } prompt &&
            prompt.Choices.Any(c => c.Parameters.GetValueOrDefault("response") == "borrowed-sword-give-weapon"),
            "Borrowed Sword lets the equipped owner choose between a Slash against seat 3 and giving up the weapon.");
        game = PayRequestedSlash(game, registry, "response", target: 3, returnSeat: 1);
        Require(game.Events.Select(e => e.Payload).OfType<BorrowedSwordResolvedEvent>().Single() is
            { SourceSeat: 1, WeaponOwnerSeat: 0, SlashTargetSeat: 3, UsedSlash: true, SlashCardId: 0,
                EffectiveSlashKind: CardKind.Slash, TransferredWeaponCardId: null } &&
            View(game, 0).Equipment.Single().Id == weapon && game.CardMovements.All(move => move.Reason != CardMoveReasons.BorrowedSwordGive),
            "After the forced Slash finishes, Liu Feng keeps the equipped blade and the trick user receives no transfer.");
    }

    internal static void QinglongUsesOneInverseAfterDodgeCold()
    {
        var (game, registry) = AboveHp(Hero, Skill, CardKind.QinglongCrescentBlade);
        EquipBlade(game);
        var slash = game.GetLegalActions(0).Single(a => a.Kind == LegalActionKind.Slash && a.TargetSeats.SequenceEqual([1]));
        Accept(game, new PlayCardCommand(0, slash.CardId!.Value, [1], game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The neighbor can Dodge the first physical Slash.");
        Answer(game, c => c.Cards.Count == 1);
        Require(Next(game) is { Kind: DecisionKind.QinglongCrescentBlade, PlayerSeat: 0, TargetSeat: 1 },
            "A real Dodge opens Qinglong even though Liu Feng holds no other Slash.");
        game = PayRequestedSlash(game, registry, "action", target: 1, returnSeat: 0);
        Require(game.Events.Select(e => e.Payload).OfType<QinglongCrescentBladeResolvedEvent>().Single() is
            { SourceSeat: 0, TargetSeat: 1, Used: true, SlashCardIds.Count: 0, EffectiveSlashKind: CardKind.Slash },
            "Qinglong inserts a virtual follow-up on the original target after the ordinary Slash allowance is spent.");
    }

    private static int EquipBlade(GameEngine game)
    {
        var blade = game.GetLegalActions(0).Single(a => a.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(0, blade.CardId!.Value, blade.TargetSeats, game.Revision, P(game)!.PromptId, blade.PlayedCardKind));
        Settle(game);
        return View(game, 0).Equipment.Single(c => c.Kind == CardKind.QinglongCrescentBlade).Id;
    }

    private static GameEngine PayRequestedSlash(GameEngine game, ContentRegistry registry, string key, int target, int returnSeat)
    {
        static bool IsInverse(PromptChoice choice, string parameter) =>
            choice.Parameters.GetValueOrDefault(parameter) == "public-pile-forced-slash";
        var pile = Inverse(game);
        var hand = View(game, 0).Hand;
        var choices = P(game)!.Choices.Where(c => IsInverse(c, key)).ToArray();
        Require(hand.All(c => c.Kind == CardKind.Dodge) && choices.All(c => c.Cards.Count == 1 && c.Targets.SequenceEqual([target])) &&
            choices.SelectMany(c => c.Cards).Order().SequenceEqual(pile.Order()),
            "With only Dodges in hand, the request offers each Inverse once for the designated target alone.");
        var outer = game.ResolutionStack.OfType<CardUseFrame>().Single();
        var payment = pile[1];
        game = Cold(game, registry);
        Answer(game, c => IsInverse(c, key) && c.Cards.SequenceEqual([payment]));
        var child = AwaitDodge(game, 0, target, Own, [payment]);
        Require(game.ResolutionStack.OfType<CardUseFrame>().Single(use => use.Id == child).Action!.ParentActionId == outer.Action!.ActionId &&
            game.ResolutionStack.OfType<CardUseFrame>().Any(use => use.Id == outer.Id) && Inverse(game).SequenceEqual(pile.Except([payment])),
            "The paid Slash waits for its own Dodge while the original card use is suspended.");
        game = Cold(game, registry);
        FinishSlash(game, child, 0, target, [payment], hand.Select(c => c.Id).ToArray(), returnSeat);
        Require(game.Events.Single(e => e.Payload is CardUseFinishedEvent done && done.ResolutionId == child).Sequence <
            game.Events.Single(e => e.Payload is CardUseFinishedEvent done && done.ResolutionId == outer.Id).Sequence,
            "The nested Slash finishes exactly once before the original use returns.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        return game;
    }

    private static bool IsOwn(LegalAction action) => action.ProgramSkillId == Skill && action.ProgramActivationId == Own;

    private static void CheckDuel(GameEngine game)
    {
        End(game, 0);
        var duel = game.GetLegalActions(1).Single(a => a.Kind == LegalActionKind.Duel && a.TargetSeats.SequenceEqual([0]));
        Accept(game, new PlayCardCommand(1, duel.CardId!.Value, [0], game.Revision, P(game)!.PromptId, duel.PlayedCardKind));
        var slash = View(game, 0).Hand.Single(card => card.Kind == CardKind.Slash).Id;
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0 } response &&
            response.Choices.SelectMany(c => c.Cards).SequenceEqual([slash]) &&
            response.Choices.All(c => !c.Parameters.Values.Contains(Skill)) && Inverse(game).Length > View(game, 0).Hp,
            "A Duel permits only the physical Slash response, even while the pile is large enough for a Slash use.");
    }

    private static long AwaitDodge(GameEngine game, int actor, int target, string binding, int[] cost)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } dodge && dodge.PlayerSeat == target,
            "The virtual Slash opens the ordinary Dodge response.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardId == 0);
        Require(use is { CardId: 0, PhysicalCardIds.Count: 0, Action: { Type: CardActionType.Use, EffectiveKind: CardKind.Slash } action } &&
            action.ActorSeat == actor && action.TargetSeats.SequenceEqual([target]) &&
            action.PhysicalCards.All(card => card.From == CardLocation.Authority(0)) &&
            action.PhysicalCards.Select(card => card.CardId).Order().SequenceEqual(cost.Order()) &&
            action.ConversionChain is [{ SkillId: Skill, OwnerSeat: 0 } source] && source.BindingId == binding,
            "The native Slash retains the correct actor, target and Xiansi source without a physical Slash.");
        return use.Id;
    }

    private static void FinishSlash(GameEngine game, long use, int actor, int target, int[] cost, int[] hand, int? returnSeat = null)
    {
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == (returnSeat ?? actor) &&
            View(game, actor).Hand.Select(card => card.Id).SequenceEqual(hand) &&
            game.CardMovements.Where(move => move.From == CardLocation.Authority(0) && move.To == CardLocation.DiscardPile)
                .Select(move => move.CardId).Order().SequenceEqual(cost.Order()) &&
            game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single(e => e.SourceSeat == actor && e.TargetSeat == target).Amount == 1 &&
            game.Events.Count(e => e.Payload is CardUseFinishedEvent done && done.ResolutionId == use) == 1,
            "The restored Slash deals damage once, pays only the chosen Inverses and leaves the actor's hand unchanged.");
    }

    private static (GameEngine Game, ContentRegistry Registry) AboveHp(string general, string skill, CardKind? request = null)
    {
        var (game, registry) = Start(general, request);
        Collect(game, skill, [2, 3]);
        End(game, 0);
        var slash = game.GetLegalActions(1).Single(a => a.Kind == LegalActionKind.Slash && a.TargetSeats.SequenceEqual([0]));
        Accept(game, new PlayCardCommand(1, slash.CardId!.Value, [0], game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "The owner may decline the neighbor's physical Slash.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 } && View(game, 0) is { Hp: 4, MaxHp: 5 },
            "Liu Feng has lost a point of the lord's five HP.");
        for (var seat = 1; seat < 4; seat++)
            End(game, seat);
        Collect(game, skill, [2, 3]);
        NextRound(game);
        Collect(game, skill, [2]);
        Require(Inverse(game).Length == View(game, 0).Hp + 1, "Five Inverses exceed current HP but equal maximum HP.");
        return (game, registry);
    }

    private static void Collect(GameEngine game, string skill, int[] seats)
    {
        Require(Next(game).SkillPrompt?.SkillId == skill, "The preparation trigger belongs to this edition's Xiansi.");
        Activate(game);
        var choices = Next(game).Choices;
        Require(choices.All(c => c.Parameters.GetValueOrDefault("program-action") == "public-pile-collection" &&
            c.Targets.Count is 1 or 2 && c.Targets.Distinct().Count() == c.Targets.Count),
            "Each collection takes at most one card from each of one or two distinct players.");
        var before = Inverse(game);
        Answer(game, c => c.Targets.SequenceEqual(seats));
        Settle(game);
        var added = Inverse(game).Except(before).ToArray();
        Require(added.Length == seats.Length && seats.All(seat => game.CardMovements.Count(move =>
            added.Contains(move.CardId) && move.From == CardLocation.Hand(seat) && move.To == CardLocation.Authority(0)) == 1) &&
            game.CreateSnapshot(1).Players[0].AuthorityCards!.Select(c => c.Id).SequenceEqual(Inverse(game)),
            "The chosen physical cards move once from distinct hands into the public pile.");
    }

    private static void NextRound(GameEngine game)
    {
        for (var seat = 0; seat < 4; seat++)
            End(game, seat);
    }

    private static void End(GameEngine game, int actor)
    {
        Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
        var next = Next(game);
        Require(next.PlayerSeat == (actor + 1) % 4 && (actor == 3 || next.Kind == DecisionKind.PlayCard),
            "Each seat reaches its ordinary turn in order.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Inverse(GameEngine game) => View(game, 0).AuthorityCards!.Select(c => c.Id).ToArray();

    private static void Reject(GameEngine game, UseProgramSkillCommand command)
    {
        var before = SnapshotJson.Serialize(game.CreateSnapshot(command.ActorSeat));
        Require(!game.Submit(command).Accepted && before == SnapshotJson.Serialize(game.CreateSnapshot(command.ActorSeat)),
            "An illegal payment, target or threshold cannot mutate the current play prompt.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Replay and cold recovery preserve all four views, public Inverses, payments and response prompts.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, CardKind? request = null)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 32).ToArray();
        var (probe, _) = Start(general, stock);
        if (request != CardKind.BorrowedSword)
            stock[View(probe, 0).Hand[0].Id - 1] = new("standard:slash", Suit.Spade, 7);
        if (request is not null)
            stock[View(probe, 0).Hand[1].Id - 1] = new(Qinglong, Suit.Spade, 5);
        stock[View(probe, 1).Hand[0].Id - 1] = new(request == CardKind.BorrowedSword ? Borrowed : "standard:duel", Suit.Club, 1);
        stock[View(probe, 1).Hand[1].Id - 1] = new("standard:slash", Suit.Club, 8);
        return Start(general, stock);
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [general, .. Peers];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = 0,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-liu-feng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Classic, Hero);
            builder.AddCard(new(Borrowed, "借刀杀人", "锦囊牌", "指定持有武器者使用杀。", LegacyKind: CardKind.BorrowedSword));
            builder.AddCard(new(Qinglong, "青龙偃月刀", "装备牌", "杀被闪抵消后可追杀。", LegacyKind: CardKind.QinglongCrescentBlade));
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "陷嗣实体牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界刘封陷嗣", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
