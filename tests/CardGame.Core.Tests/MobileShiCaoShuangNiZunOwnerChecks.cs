using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiCaoShuangNiZunOwnerChecks
{
    private const string NiZun = "mobile:shi-nizun", SheQuan = "mobile:shi-shequan";
    private const string Mode = "identity:shi-nizun-owner", Deck = "fixture:shi-nizun-owner-deck";
    private const int User = 0, OtherHolder = 1, FirstVictim = 3;
    private static readonly string[] Generals = ["fixture:nizun-user", "fixture:nizun-other-holder", "fixture:nizun-peer", "fixture:nizun-victim"];

    internal static void RetrievedEntityAddsDamageOnlyToItsOwnHolderCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 16).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var firstHand = probe.CreateSnapshot(User).Players[User].Hand.Select(card => card.Id).Order().ToArray();
        var secondHand = probe.CreateSnapshot(OtherHolder).Players[OtherHolder].Hand.Select(card => card.Id).Order().ToArray();
        stock[firstHand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        foreach (var id in firstHand.Skip(1).Append(secondHand[1]))
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);

        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(registry);
        var markedDodge = secondHand[0];
        var firstTurn = game.State.TurnNumber;
        Require(new[] { User, OtherHolder }.All(seat => game.CreateSnapshot(seat).Players[seat].Skills!.Any(skill => skill.Id == NiZun)) &&
            game.CreateSnapshot(OtherHolder).Players[OtherHolder].Hand.Any(card => card.Id == markedDodge && card.Kind == CardKind.Dodge),
            "Both players actually hold the same registered Ni Zun, and the second player has the intended physical Dodge.");

        Play(game, User, firstHand[0], CardKind.Crossbow);
        Settle(game);
        Play(game, User, firstHand[1], CardKind.Slash, FirstVictim);
        Reach(game, prompt => prompt.PlayerSeat == FirstVictim && prompt.Kind == DecisionKind.RespondDodge);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
        Reach(game, prompt => IsMark(prompt) || IsPlay(prompt, User));
        while (P(game) is { } mark && IsMark(mark))
        {
            if (mark.PlayerSeat == OtherHolder)
                Answer(game, choice => choice.Cards.SequenceEqual([markedDodge]));
            else
                Answer(game, _ => true);
            Reach(game, prompt => IsMark(prompt) || IsPlay(prompt, User));
        }
        Require(Facts<ShiCaoShuangSheQuanMarkedEvent>(game).Count(fact => fact.CardId == markedDodge && fact.HolderSeat == OtherHolder) == 1,
            "The real dealt damage opens She Quan, and the other holder marks the exact Dodge by public command.");

        Play(game, User, firstHand[2], CardKind.Slash, OtherHolder);
        Reach(game, prompt => prompt.PlayerSeat == OtherHolder && prompt.Kind == DecisionKind.RespondDodge);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "dodge" && choice.Cards.SequenceEqual([markedDodge]));
        Settle(game);
        EndPlay(game);
        Reach(game, prompt => IsPlay(prompt, OtherHolder));
        Require(Facts<ShiCaoShuangNiZunStashedEvent>(game).Single() is { CardId: var stashed, TurnNumber: var stashTurn } &&
            stashed == markedDodge && stashTurn == firstTurn &&
            game.CardMovements.Single(move => move.CardId == markedDodge && move.From == CardLocation.DiscardPile) is
                { To: { Zone: CardZoneKind.PrivatePersistentPile, OwnerSeat: User } },
            "The acting holder's original Ending stashes the exact marked Dodge after its physical response.");

        for (var seat = 1; seat <= 3; seat++)
        {
            Reach(game, prompt => IsPlay(prompt, seat));
            EndPlay(game);
        }
        Settle(game);
        var round = Facts<RoundStartedEvent>(game).Last().RoundNumber;
        var turn = game.State.TurnNumber;
        Require(round == 2 && turn > firstTurn, "The same user reaches an independent actual Play in the next round.");
        Accept(game, new UseProgramSkillCommand(User, NiZun, "nizun-use", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.PlayerSeat == User && prompt.SkillPrompt?.SkillId == NiZun);
        Answer(game, choice => choice.Cards.SequenceEqual([markedDodge]));
        Settle(game);
        var ownUse = Facts<ShiCaoShuangNiZunUsedEvent>(game).Single();
        Require(ownUse.CardId == markedDodge && ownUse.Count == 1 && ownUse.Round == round &&
            game.CardMovements.Count(move => move.CardId == markedDodge && move.From is { Zone: CardZoneKind.PrivatePersistentPile, OwnerSeat: User } &&
                move.To == CardLocation.Hand(User)) == 1 && Facts<ShiCaoShuangNiZunPenaltyConsumedEvent>(game).Length == 0,
            "One accepted Ni Zun activation retrieves exactly the stashed entity and creates one pending damage effect.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == P(game)!.PromptId && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            Facts<ShiCaoShuangNiZunUsedEvent>(restored).Single() == ownUse,
            "Cold replay preserves the original physical retrieval and its still-pending effect.");

        Hit(restored, User, firstHand[3], OtherHolder);
        Settle(restored);
        var otherDamage = DamageFromSlash(restored, firstHand[3]);
        Require(otherDamage is { SourceSeat: User, TargetSeat: OtherHolder, Amount: 1 } &&
            Facts<ShiCaoShuangNiZunPenaltyConsumedEvent>(restored).Length == 0,
            $"The holder who did not retrieve a card must take only one damage and leave the other holder's penalty pending. Actual damage was {otherDamage.Amount}.");

        EndPlay(restored);
        Reach(restored, prompt => IsPlay(prompt, OtherHolder));
        Hit(restored, OtherHolder, secondHand[1], User);
        Reach(restored, prompt => IsPlay(prompt, OtherHolder));
        Require(Facts<RoundStartedEvent>(restored).Last().RoundNumber == round &&
            DamageFromSlash(restored, secondHand[1]) is { SourceSeat: OtherHolder, TargetSeat: User, Amount: 2 } &&
            Facts<ShiCaoShuangNiZunPenaltyConsumedEvent>(restored).Single() is { Count: 1 } consumed && consumed.Round == round &&
            Facts<ShiCaoShuangNiZunUsedEvent>(restored).Single() == ownUse,
            "Later that round the holder who actually retrieved the card takes the extra point and consumes the original penalty once.");
    }

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, ModeId = Mode,
            HumanSeat = User, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || IsPlay(prompt, User));
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || IsPlay(prompt, User));
        }
        return game;
    }

    private static void Hit(GameEngine game, int actor, int cardId, int target)
    {
        Play(game, actor, cardId, CardKind.Slash, target);
        Reach(game, prompt => prompt.PlayerSeat == target && prompt.Kind == DecisionKind.RespondDodge);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
        Reach(game, prompt => IsMark(prompt) || IsPlay(prompt, actor));
        while (P(game) is { } mark && IsMark(mark))
        {
            Answer(game, _ => true);
            Reach(game, prompt => IsMark(prompt) || IsPlay(prompt, actor));
        }
    }

    private static void Play(GameEngine game, int actor, int cardId, CardKind kind, params int[] targets) =>
        Accept(game, new PlayCardCommand(actor, cardId, targets, game.Revision, P(game)!.PromptId, kind));

    private static void EndPlay(GameEngine game) =>
        Accept(game, new EndPlayPhaseCommand(P(game)!.PlayerSeat, game.Revision, P(game)!.PromptId));

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsMark(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == SheQuan &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "mark");

    private static DamageAppliedEvent DamageFromSlash(GameEngine game, int id)
    {
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == id);
        return Facts<DamageAppliedEvent>(game).Single(fact => fact.SourceCardUseResolutionId == use.ResolutionId);
    }

    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-nizun-owner", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "mobile:shi-cao-shuang");
            builder.AddGeneral(new(Generals[User], "溺尊使用者", "supporter", NiZun, "wei", 7, [SheQuan]));
            builder.AddGeneral(new(Generals[OtherHolder], "另一溺尊持有者", "supporter", NiZun, "wei", 7));
            foreach (var general in Generals.Skip(2))
                builder.AddGeneral(new(general, "固定同桌", "supporter", "standard:none", "wei", 7));
            builder.AddDeck(new(Deck, "固定溺尊实体", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "双持有者溺尊", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
