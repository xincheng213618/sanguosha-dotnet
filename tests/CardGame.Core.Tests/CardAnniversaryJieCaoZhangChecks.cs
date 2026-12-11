using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieCaoZhangChecks
{
    private const string General = "card:anniversary-jie-cao-zhang";
    private const string Skill = "card:anniversary-jie-jiangchi";
    private const string Mobile = "boundary:cao-zhang-mobile";
    private const string InsertPlay = "fixture:jiangchi-insert-play";
    private const string Mode = "identity:classic-fixture-jie-cao-zhang";
    private const string Deck = "fixture:jie-cao-zhang-deck";
    private const string ColdSlash = "fixture:jiangchi-cold-slash";
    private const string Restraint = "draw-restraint", Normal = "draw-normal", Assault = "discard-assault";
    private const int Owner = 0, Near = 1, Far = 2;
    private static readonly string[] Generals = [General, "fixture:jiangchi-peer-1", "fixture:jiangchi-peer-2", "fixture:jiangchi-peer-3"];

    public static void JiangchiThreePlayBranchesAndExactSlashLifetimeCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        Require(classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General) &&
                classic.Generals[General] is { BaseHp: 4, FactionId: "wei", CharacterId: "character:cao-zhang" } general &&
                general.SkillIds.SequenceEqual([Skill]) && classic.Generals[Mobile].SkillIds.SequenceEqual(["boundary:jiangchi-mobile"]),
            "The Anniversary Cao Zhang has an independent Wei four-health identity and Jiangchi binding in the ordinary pool.");

        var stock = Enumerable.Range(0, 64).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var hand = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var peer = View(probe, Near).Hand.Select(card => card.Id).ToArray();
        var firstSlash = hand[0];
        var secondSlash = hand[1];
        var thirdSlash = hand[2];
        var firstDuel = hand[3];
        var secondDuel = hand[4];
        var payment = hand[5];
        var firstResponse = peer[0];
        var secondResponse = peer[1];
        stock[firstSlash - 1] = new("standard:slash", Suit.Spade, 6);
        stock[secondSlash - 1] = new("standard:fire_slash", Suit.Heart, 7);
        stock[thirdSlash - 1] = new(ColdSlash, Suit.Diamond, 8);
        stock[firstDuel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[secondDuel - 1] = new("standard:duel", Suit.Club, 1);
        stock[payment - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[firstResponse - 1] = new("standard:slash", Suit.Spade, 9);
        stock[secondResponse - 1] = new("standard:slash", Suit.Club, 10);

        var (opening, registry) = Start(stock);
        var turn = opening.State.TurnNumber;
        Require(opening.GetCombatDistance(Owner, Near) <= opening.GetAttackRange(Owner) &&
                opening.GetCombatDistance(Owner, Far) > opening.GetAttackRange(Owner),
            "The fixed table has a nearby target and an actually out-of-range target at ordinary Slash range.");
        RequireMenu(opening, Restraint, Normal, Assault);

        var (empty, _) = Start(stock, initialHandSize: 0);
        Require(View(empty, Owner).Hand.Count == 0 && View(empty, Owner).Equipment.Count == 0,
            "A separate fixture has no legal card to pay before its actual Play.");
        RequireMenu(empty, Restraint, Normal);

        var declined = Cold(opening, registry);
        var before = declined.CardMovements.Count;
        Skip(declined);
        Require(IsPlay(Next(declined)) && OwnerDraws(declined, before) == 0 && CanSlash(declined, firstSlash, Near) &&
                !CanSlash(declined, firstSlash, Far), "Declining Jiangchi keeps the normal Slash without paying or drawing.");
        var equipment = declined.GetLegalActions(Owner).Single(action => action.CardId == payment && action.Kind == LegalActionKind.Equip);
        Accept(declined, new PlayCardCommand(Owner, payment, equipment.TargetSeats, declined.Revision, Next(declined).PromptId,
            equipment.PlayedCardKind));
        Require(IsPlay(Next(declined)) && View(declined, Owner).Equipment.Any(card => card.Id == payment),
            "The declined branch can equip its real Crossbow before the inserted phase.");
        EnterNextPlay(declined, turn);
        Choose(declined, Assault);
        Next(declined);
        before = declined.CardMovements.Count;
        Answer(declined, choice => choice.Cards.SequenceEqual([payment]));
        Require(IsPlay(Next(declined)) && declined.CardMovements.Skip(before).Count(move => move.CardId == payment &&
                move.From == CardLocation.Equipment(Owner) && move.To == CardLocation.DiscardPile) == 1 && CanSlash(declined, firstSlash, Far),
            "Assault also accepts the owner's exact equipment entity and its range adjustment still applies after the weapon moves.");

        var normal = Cold(opening, registry);
        before = normal.CardMovements.Count;
        Choose(normal, Normal);
        Require(IsPlay(Next(normal)) && OwnerDraws(normal, before) == 1 && CanSlash(normal, firstSlash, Near) &&
                !CanSlash(normal, firstSlash, Far), "The plain branch makes exactly one real draw without adjusting Slash range.");
        UseSlash(normal, firstSlash, Near);
        Require(!CanSlash(normal, secondSlash, Near) && View(normal, Owner).Hand.Any(card => card.Id == secondSlash),
            "The plain branch leaves the ordinary one-Slash allowance intact.");

        var restrained = Cold(opening, registry);
        before = restrained.CardMovements.Count;
        Choose(restrained, Restraint);
        Require(IsPlay(Next(restrained)) && OwnerDraws(restrained, before) == 2 &&
                !restrained.GetLegalActions(Owner).Any(action => action.Kind == LegalActionKind.Slash),
            "The restraint branch makes two real draws and removes Slash from the current Play actions.");
        Require(JiangchiEffects(restrained) is [{ Expiry: ActivePlayerEffectExpiry.PlayPhaseEnd }],
            "Another seat sees the action prohibition with the live Play-phase expiry.");
        var hp = View(restrained, Owner).Hp;
        OpenDuel(restrained, firstDuel, firstResponse);
        var ownResponse = Next(restrained);
        if (ownResponse is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner })
        {
            Require(!ownResponse.ValidCardIds.Intersect([firstSlash, secondSlash, thirdSlash]).Any() &&
                    ownResponse.Choices.All(choice => choice.Cards.Count == 0),
                "The restraint does not offer an ordinary, Fire or Cold Slash when the owner is asked to respond to their own Duel.");
            Answer(restrained, choice => choice.Cards.Count == 0);
        }
        Require(IsPlay(Next(restrained)) && View(restrained, Owner).Hp == hp - 1 &&
                View(restrained, Owner).Hand.Any(card => card.Id == firstSlash),
            "The restrained player actually loses the Duel with a Slash still physically in hand.");
        EnterNextPlayAndDecline(restrained, turn);
        Require(CanSlash(restrained, firstSlash, Near) && JiangchiEffects(restrained).Length == 0,
            "A different actual Play in the same turn releases both the old use restriction and its public effect.");
        OpenDuel(restrained, secondDuel, secondResponse);
        var releasedResponse = Next(restrained);
        Require(releasedResponse is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner } &&
                releasedResponse.ValidCardIds.Contains(firstSlash),
            "The same physical Slash can now be put out in a Duel response during the same overall turn.");
        Answer(restrained, choice => choice.Cards.SequenceEqual([firstSlash]));
        if (Next(restrained) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Near })
            Answer(restrained, choice => choice.Cards.Count == 0);
        Require(IsPlay(Next(restrained)) && Facts<DuelResponseEvent>(restrained).Count(fact =>
                fact.ResponderSeat == Owner && fact.UsedSlash && fact.SlashCardId == firstSlash) == 1,
            "The released physical response returns to the genuine Duel exactly once.");

        var assault = Cold(opening, registry);
        before = assault.CardMovements.Count;
        Choose(assault, Assault);
        var cost = Next(assault);
        Require(cost.PlayerSeat == Owner && cost.SkillPrompt?.SkillId == Skill &&
                cost.Choices.Any(choice => choice.Cards.SequenceEqual([payment])),
            "Assault pauses on a real owned-card payment from the original branch.");
        assault = Cold(assault, registry);
        Answer(assault, choice => choice.Cards.SequenceEqual([payment]));
        Require(IsPlay(Next(assault)) && OwnerDraws(assault, before) == 0 &&
                assault.CardMovements.Skip(before).Count(move => move.CardId == payment &&
                    move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile) == 1 &&
                CanSlash(assault, firstSlash, Far),
            "The exact one-card payment settles once and offers an actual Slash beyond ordinary range.");
        Require(JiangchiEffects(assault) is [{ Expiry: ActivePlayerEffectExpiry.PlayPhaseEnd }, { Expiry: ActivePlayerEffectExpiry.PlayPhaseEnd }],
            "The additional Slash and distance grants share their public Play-phase expiry.");
        UseSlash(assault, firstSlash, Far);
        Require(CanSlash(assault, secondSlash, Far), "Paying assault grants a second distant Slash in the issuing Play.");
        UseSlash(assault, secondSlash, Far);
        Require(!CanSlash(assault, thirdSlash, Near) && View(assault, Owner).Hand.Any(card => card.Id == thirdSlash),
            "Assault grants precisely one extra use while a third physical Slash remains in hand.");
        EnterNextPlayAndDecline(assault, turn);
        Require(CanSlash(assault, thirdSlash, Near) && !CanSlash(assault, thirdSlash, Far) && JiangchiEffects(assault).Length == 0,
            "A different actual Play in the same turn starts at normal range with its fresh Slash allowance.");
        AssertSame(assault, GameReplay.Replay(assault.CreateCheckpoint().Options, assault.AcceptedCommands, registry));
    }

    private static ActivePlayerEffectSnapshot[] JiangchiEffects(GameEngine game) =>
        (game.CreateSnapshot(Near).Players[Owner].ActiveEffects ?? []).Where(effect => effect.SkillId == Skill).ToArray();

    private static void RequireMenu(GameEngine game, params string[] bindingIds)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Skill &&
                prompt.Choices.Where(choice => Action(choice) == "activate")
                    .Select(choice => choice.Parameters.GetValueOrDefault("binding-id")).ToHashSet()
                    .SetEquals(bindingIds) && prompt.Choices.Count(choice => Action(choice) == "skip") == 1,
            "An actual Play start offers only the payable edition-specific options and exactly one decline.");
    }

    private static void Choose(GameEngine game, string branch) => Answer(game, choice =>
        Action(choice) == "activate" && choice.Parameters.GetValueOrDefault("binding-id") == branch);

    private static void EnterNextPlayAndDecline(GameEngine game, int turn)
    {
        EnterNextPlay(game, turn);
        Skip(game);
        Require(IsPlay(Next(game)), "The inserted Play can independently decline Jiangchi and continue.");
    }

    private static void EnterNextPlay(GameEngine game, int turn)
    {
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, Next(game).PromptId));
        Require(Next(game).SkillPrompt?.SkillId == InsertPlay, "The real PlayEnding boundary offers its configured inserted Play.");
        Answer(game, choice => choice.Targets.SequenceEqual([Owner]));
        RequireMenu(game, Restraint, Normal, Assault);
        Require(game.State.TurnNumber == turn,
            "Jiangchi is independently optional in the inserted Play of the original actual turn.");
    }

    private static void OpenDuel(GameEngine game, int duel, int peerResponse)
    {
        Play(game, duel, LegalActionKind.Duel, Near);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Near, IncomingCard: CardKind.Duel },
            "The actual Duel asks its original target to put out a Slash.");
        Answer(game, choice => choice.Cards.SequenceEqual([peerResponse]));
    }

    private static bool CanSlash(GameEngine game, int card, int target) => game.GetLegalActions(Owner).Any(action =>
        action.Kind == LegalActionKind.Slash && action.CardId == card && action.TargetSeats.SequenceEqual([target]));

    private static void UseSlash(GameEngine game, int card, int target)
    {
        Play(game, card, LegalActionKind.Slash, target);
        if (Next(game) is { Kind: DecisionKind.RespondDodge } response && response.PlayerSeat == target)
            Answer(game, choice => choice.Cards.Count == 0);
        Require(IsPlay(Next(game)) && Facts<CardUseFinishedEvent>(game).Count(fact => fact.CardId == card) == 1,
            "The actual physical Slash settles once and returns to the same Play query.");
    }

    private static void Play(GameEngine game, int card, LegalActionKind kind, int target)
    {
        var action = game.GetLegalActions(Owner).Single(entry => entry.Kind == kind && entry.CardId == card &&
            entry.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, Next(game).PromptId, action.PlayedCardKind));
    }

    private static int OwnerDraws(GameEngine game, int from) => game.CardMovements.Skip(from).Count(move =>
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner));

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static bool IsPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine restored) => Require(
        game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Jiangchi checkpoint restore and command replay preserve exact paid cards and all seat-specific views.");

    private static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock, int initialHandSize = 6)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, initialHandSize));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false,
            MaxTurns = 5
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int initialHandSize) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-cao-zhang", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var insert = SkillProgramCatalog.LoadCurrent(
                """
                {"skills":[{"id":"fixture:jiangchi-insert-play","revision":1,"triggers":[
                  {"id":"insert","window":"playEnding","subject":"owner","optional":false,"usageScope":"game","usageLimit":1,
                   "effects":[{"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},
                              {"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """,
                """
                {"schemaVersion":3,"skills":{"fixture:jiangchi-insert-play":{"name":"额外出牌阶段","description":"令当前回合角色执行一个出牌阶段。"}}}
                """);
            var presentation = insert.Presentations[InsertPlay];
            builder.AddSkill(new(InsertPlay, presentation.Name, presentation.Description)
                { Program = insert.Programs[InsertPlay], ProgramPresentation = presentation });
            builder.AddCard(new(ColdSlash, "冰杀", "基本牌", CardCatalog.Get(CardKind.ColdSlash).Description, CardKind.ColdSlash));
            CharacterFixtureContent.Register(new OwnerBuilder(builder), General);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "将驰测试牌堆", InitialHandSize: initialHandSize, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "将驰测试", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class OwnerBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general with
            { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], InsertPlay] });
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
