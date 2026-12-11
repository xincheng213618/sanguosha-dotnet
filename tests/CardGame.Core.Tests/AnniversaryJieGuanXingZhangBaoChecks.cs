using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieGuanXingZhangBaoChecks
{
    private const string Hero = "card:anniversary-jie-guan-xing-zhang-bao";
    private const string Fuhun = "card:anniversary-jie-fuhun", Tongxin = "card:anniversary-jie-tongxin";
    private const string Convert = "two-hand-cards-as-slash";
    private const string Grant = "parent-skills-after-converted-slash-damage";
    private const string Wusheng = "boundary:wusheng", Paoxiao = "card:anniversary-jie-paoxiao";
    private const string Mode = "identity:classic-anniversary-jie-guan-xing-zhang-bao", Deck = "fixture:anniversary-jie-fuhun-deck";
    private static readonly string[] Generals = [Hero, .. Enumerable.Range(1, 5).Select(seat => $"fixture:anniversary-jie-fuhun-seat-{seat}")];
    private const int Owner = 0, Opposite = 3;

    internal static void TongxinReachesTheOppositeSeatAndFuhunGrantsParentsOnlyOnTheConvertedHitCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var slots = Player(probe, Owner).Hand.Select(card => card.Id).ToArray();
        stock[slots[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[slots[1] - 1] = new("standard:dodge", Suit.Club, 2);
        stock[slots[2] - 1] = new("standard:peach", Suit.Diamond, 12);
        stock[slots[3] - 1] = new("standard:bagua", Suit.Heart, 2);
        stock[slots[4] - 1] = new("standard:alcohol", Suit.Diamond, 9);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var opening = Start(content);
        var owner = Player(opening, Owner);
        var turn = opening.State.TurnNumber;
        var slash = owner.Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var redDodge = owner.Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart }).Id;
        var blackDodge = owner.Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Club }).Id;
        var peach = owner.Hand.Single(card => card.Kind == CardKind.Peach).Id;
        var bagua = owner.Hand.Single(card => card.Kind == CardKind.BaguaFormation).Id;
        var alcohol = owner.Hand.Single(card => card.Kind == CardKind.Alcohol).Id;
        Require(owner.Equipment.Count == 0 && opening.GetAttackRange(Owner) == 3 && opening.GetAttackRange(Opposite) == 1 &&
            owner.Skills!.Select(skill => skill.ContentId).SequenceEqual([Fuhun, Tongxin]) &&
            opening.GetLegalActions(Owner).Any(action => IsSlashToOpposite(action, slash)),
            "Tongxin puts the opposite distance-three seat in range of a real ordinary Slash with no equipped weapon.");

        var ordinary = Cold(opening, content);
        Play(ordinary, ordinary.GetLegalActions(Owner).Single(action => IsSlashToOpposite(action, slash)));
        Reach(ordinary, IsOppositeDodgePrompt);
        Answer(ordinary, choice => choice.Cards.Count == 0);
        Reach(ordinary, IsOwnerPlay);
        Require(Facts<DamageAppliedEvent>(ordinary).Single() is { SourceSeat: Owner, TargetSeat: Opposite, Amount: 1 } &&
            !Facts<ProgramTurnSkillsGrantedEvent>(ordinary).Any(fact => fact.SkillId == Fuhun),
            "The ordinary Slash actually hits at Tongxin range without granting either parent's skill.");

        var equipped = Cold(opening, content);
        Play(equipped, equipped.GetLegalActions(Owner).Single(action => action.CardId == bagua && action.Kind == LegalActionKind.Equip));
        Reach(equipped, IsOwnerPlay);
        Require(Player(equipped, Owner).Equipment.Any(card => card.Id == bagua), "Bagua is now a physical equipment-zone card.");
        RejectMaterials(equipped, [redDodge, bagua]);
        RejectMaterials(equipped, [redDodge]);

        var game = Cold(opening, content);
        int[] materials = [redDodge, blackDodge];
        Accept(game, ConvertSlash(game, materials));
        Reach(game, IsOppositeDodgePrompt);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Slash);
        var action = use.Action;
        Require(action is { Type: CardActionType.Use, ActorSeat: Owner, EffectiveKind: CardKind.Slash, EffectiveIsRed: null } &&
            action.TargetSeats.SequenceEqual([Opposite]) && action.PhysicalCards.Select(card => card.CardId).Order().SequenceEqual(materials.Order()) &&
            action.PhysicalCards.All(card => card.CardKind == CardKind.Dodge && card.From == CardLocation.Hand(Owner)) &&
            action.ConversionChain.Single() is { SkillId: Fuhun, BindingId: Convert } &&
            game.CardMovements.Where(move => move.Reason == CardMoveReasons.Use && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.Processing).Select(move => move.CardId).Order().SequenceEqual(materials.Order()),
            "Fuhun pays both exact hand entities and preserves their mixed color in the native Slash.");

        var dodged = Cold(game, content);
        Answer(dodged, choice => choice.Cards.Count == 1);
        Reach(dodged, IsOwnerPlay);
        Require(!Facts<DamageAppliedEvent>(dodged).Any() && !Facts<ProgramTurnSkillsGrantedEvent>(dodged).Any(fact => fact.SkillId == Fuhun),
            "The defender can answer the mixed-color Fuhun Slash with an ordinary Dodge, and it grants no skills.");

        game = Cold(game, content);
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, IsOwnerPlay);
        var grant = Facts<ProgramTurnSkillsGrantedEvent>(game).Single(fact => fact.SkillId == Fuhun);
        Require(Facts<DamageAppliedEvent>(game).Single().SourceCardUseResolutionId == use.Id && grant.RecipientSeat == Owner && grant.BindingId == Grant &&
            grant.GrantedSkillIds.Order().SequenceEqual(new[] { Wusheng, Paoxiao }.Order()) &&
            grant.TurnExpiry == new SkillGrantTurnExpiry(turn, Owner) && HasParents(game),
            "Damage from the exact converted Slash grants boundary Wusheng and anniversary Paoxiao for the current actual turn.");

        var firstMiss = PlaySlash(game, peach, Wusheng);
        Require(firstMiss.Action is { Type: CardActionType.Use, ActorSeat: Owner, EffectiveKind: CardKind.Slash } secondAction &&
            secondAction.PhysicalCards is [{ CardKind: CardKind.Peach, CardId: var paidPeach }] && paidPeach == peach &&
            secondAction.ConversionChain is [{ SkillId: Wusheng }],
            $"Granted Wusheng must convert and pay Peach {peach} in the second native Slash. Action {JsonSerializer.Serialize(firstMiss.Action)}.");
        Answer(game, choice => choice.Cards.Count == 1);
        Reach(game, IsOwnerPlay);
        var secondMiss = PlaySlash(game, slash);
        Answer(game, choice => choice.Cards.Count == 1);
        Reach(game, IsOwnerPlay);
        Require(Facts<DamageAppliedEvent>(game).Count() == 1 && Facts<ProgramTurnSkillsGrantedEvent>(game).Count(fact => fact.SkillId == Fuhun) == 1 &&
            game.State.TurnNumber == turn && HasParents(game), "Both further Slashes are dodged while the original grant remains effective.");
        var reserved = Facts<NextSlashDamageReservedEvent>(game).ToArray();
        var consumed = Facts<NextSlashDamageConsumedEvent>(game).ToArray();
        Require(reserved.SequenceEqual([
                new(Owner, Paoxiao, turn, Owner, firstMiss.Id, Opposite, 1), new(Owner, Paoxiao, turn, Owner, secondMiss.Id, Opposite, 1)]) && consumed.Length == 0,
            $"Paoxiao must retain both dodges from uses {firstMiss.Id} and {secondMiss.Id}. Reserved [{string.Join(", ", reserved.AsEnumerable())}], consumed [{string.Join(", ", consumed.AsEnumerable())}].");

        game = Cold(game, content);
        var enhanced = PlaySlash(game, bagua, Wusheng);
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, IsOwnerPlay);
        var ordinaryAgain = PlaySlash(game, alcohol, Wusheng);
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, IsOwnerPlay);
        var damage = Facts<DamageAppliedEvent>(game).ToArray();
        Require(damage.Select(fact => (fact.SourceCardUseResolutionId, fact.Amount)).SequenceEqual(
                [(use.Id, 1), (enhanced.Id, 3), (ordinaryAgain.Id, 1)]) &&
            Facts<NextSlashDamageConsumedEvent>(game).SequenceEqual([new(Owner, turn, Owner, enhanced.Id, 2)]) &&
            damage.All(fact => fact.SourceSeat == Owner && fact.TargetSeat == Opposite) && game.State.TurnNumber == turn && HasParents(game),
            "Both dodged Slashes accumulate into +2 damage on the first subsequent hit. The next hit returns to one damage in the same actual turn.");

        game = Cold(game, content);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, Prompt(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 });
        var expired = Facts<ProgramTurnSkillGrantExpiredEvent>(game).Where(fact => fact.RecipientSeat == Owner).ToArray();
        Require(expired.Select(fact => fact.SkillId).Order().SequenceEqual(new[] { Wusheng, Paoxiao }.Order()) &&
            expired.All(fact => fact.TurnExpiry == grant.TurnExpiry) && !HasParents(game) &&
            Player(game, Owner).Skills!.Select(skill => skill.ContentId).SequenceEqual([Fuhun, Tongxin]),
            "The two temporary parent skills expire exactly with the original turn and the printed skills stay available.");
        _ = Cold(game, content);
    }

    private static void RejectMaterials(GameEngine game, int[] materials)
    {
        var revision = game.Revision;
        var movementCount = game.CardMovements.Count;
        var rejected = game.Submit(ConvertSlash(game, materials));
        Require(!rejected.Accepted && game.Revision == revision && game.CardMovements.Count == movementCount,
            "Fuhun rejects an incorrect number of cards or any equipment-zone material before moving a card.");
    }

    private static UseProgramSkillCommand ConvertSlash(GameEngine game, int[] cards) =>
        new(Owner, Fuhun, Convert, cards, [Opposite], game.Revision, Prompt(game)!.PromptId);

    private static void Play(GameEngine game, LegalAction action) => Accept(game,
        new PlayCardCommand(Owner, action.CardId!.Value, action.TargetSeats, game.Revision, Prompt(game)!.PromptId, action.PlayedCardKind)
        { ConversionSource = action.ConversionSource });

    private static CardUseFrame PlaySlash(GameEngine game, int card, string? conversion = null)
    {
        Play(game, game.GetLegalActions(Owner).Single(action => IsSlashToOpposite(action, card) && action.ConversionSource?.SkillId == conversion));
        Reach(game, IsOppositeDodgePrompt);
        return game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Slash);
    }

    private static bool HasParents(GameEngine game) => Player(game, Owner).Skills!.Count(skill => skill.ContentId is Wusheng or Paoxiao) == 2;
    private static bool IsSlashToOpposite(LegalAction action, int card) =>
        action.Kind == LegalActionKind.Slash && action.CardId == card && action.TargetSeats.SequenceEqual([Opposite]);
    private static bool IsOwnerPlay(PendingDecision? prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static bool IsOppositeDodgePrompt(PendingDecision? prompt) => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Opposite };
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static PendingDecision? Prompt(GameEngine game) => game.PendingDecision ?? Enumerable.Range(0, game.PlayerCount)
        .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(prompt => prompt is not null);
    private static void Answer(GameEngine game, Func<PromptChoice, bool> matches)
    {
        var prompt = Prompt(game)!;
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.First(matches).Id, game.Revision));
    }
    private static void Reach(GameEngine game, Func<PendingDecision?, bool> goal)
    {
        for (var step = 0; step < 150; step++)
        {
            var prompt = Prompt(game);
            if (goal(prompt))
                return;
            Require(prompt is null, "Unexpected Fuhun prompt: " + prompt?.Prompt);
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The Fuhun scenario did not reach the next decision.");
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = Generals.Length, ModeId = Mode, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3, 4, 5],
            HumanRole = Role.Lord, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt is { Kind: DecisionKind.SelectGeneral } || IsOwnerPlay(prompt));
        while (Prompt(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt is { Kind: DecisionKind.SelectGeneral } || IsOwnerPlay(prompt));
        }
        return game;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves Fuhun materials, the original native response, and the active parent skills for every viewer.");
        return restored;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-fuhun", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "boundary:guan-yu", "boundary:zhang-fei");
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, "同桌", "supporter", "standard:none", "wei", 8));
            builder.AddDeck(new(Deck, "固定实体牌堆", 6, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界关兴张苞实战回归", 6, 6, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 3, [nameof(Role.Renegade)] = 1 },
                Deck, GeneralCandidateCount: Generals.Length, GeneralPoolIds: Generals));
        }
    }
}
