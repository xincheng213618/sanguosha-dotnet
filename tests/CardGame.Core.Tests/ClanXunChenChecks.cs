using CardGame.Content.Standard;
using CardGame.Core;
using static GuanduCardChecks;

internal static class ClanXunChenChecks
{
    private const string Owner = "clan:xun-chen";
    private const string Partner = "fixture:xun-chen-partner";
    private const string Mode = "identity:classic-xun-chen-fixture";

    public static void FirstTrickOrdersOriginalCardAndPrivateExchange()
    {
        foreach (var clanFirst in new[] { false, true })
        {
            var (game, registry) = Start();
            var hp = V(game, 0).Hp;
            var original = game.GetLegalActions(0).First(action => action.Kind == LegalActionKind.DrawTwo);
            PlayTrick(game, original);
            Reach(game, prompt => HasVerb(prompt, "clan-first"));
            Pick(game, clanFirst ? "clan-first" : "exchange-first");
            if (clanFirst)
            {
                Reach(game, prompt => HasVerb(prompt, "lose-hp"));
                Pick(game, "lose-hp");
                Reach(game, prompt => HasVerb(prompt, "clansman"));
                Pick(game, "clansman", choice => choice.Targets.SequenceEqual([0]));
            }

            Reach(game, prompt => HasVerb(prompt, "counterpart"));
            Pick(game, "counterpart", choice => choice.Targets.SequenceEqual([1]));
            var counterpart = V(game, 1);
            var hand = counterpart.Hand.Select(card => card.Id).ToArray();
            Need(hand.Length > 1 && counterpart.Hp < hand.Length,
                $"The counterpart must initially owe at least one card, with HP {counterpart.Hp} and {hand.Length} in hand.");
            Need(P(game) is { PlayerSeat: 1, IsPrivate: true } && !HasVerb(P(game)!, "pay"),
                "The private payment prompt requires selecting the positive minimum before confirming.");
            Need(game.CreateSnapshot(0).PendingDecision is null && game.CreateSnapshot(2).PendingDecision is null,
                "The other seats receive no copy of the payment prompt.");
            Need(game.CreateSnapshot(0).Players[1].Hand.All(card => !hand.Contains(card.Id)),
                "The exchange owner cannot see the counterpart's private hand identities.");

            Pick(game, "pick", choice => choice.Cards.SequenceEqual([hand[0]]));
            Cold(game, registry);
            foreach (var id in hand.Skip(1)) Pick(game, "pick", choice => choice.Cards.SequenceEqual([id]));
            Pick(game, "pay");
            Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });

            var finalHolder = clanFirst ? 0 : 1;
            Need(V(game, finalHolder).Hand.Any(card => card.Id == original.CardId) &&
                game.CardMovements.Count(move => move.CardId == original.CardId &&
                    move.To == CardLocation.Hand(finalHolder) && move.Reason.Value.EndsWith(".completed-card", StringComparison.Ordinal)) == 1 &&
                hand.All(id => V(game, 0).Hand.Any(card => card.Id == id)),
                "The original physical trick is handed out exactly once in the chosen order and the paying counterpart still gives cards.");
            Need(V(game, 0).Hp == hp &&
                E<ProgramSkillHpLostEvent>(game).Count(fact => fact.SkillId == "clan:xun-chen-daojie") == (clanFirst ? 1 : 0) &&
                E<RecoveryAppliedEvent>(game).Count(fact => fact.TargetSeat == 0) == (clanFirst ? 1 : 0),
                "First exchange preempts the clan recovery. First clan recovery pays one HP, then Beishi heals once when the bound hand becomes empty.");
            Cold(game, registry);

            var returnsBefore = game.CardMovements.Count(move => move.Reason.Value.EndsWith(".completed-card", StringComparison.Ordinal));
            PlayTrick(game, game.GetLegalActions(0).First(action => action.Kind == LegalActionKind.DrawTwo));
            Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
            Need(game.CardMovements.Count(move => move.Reason.Value.EndsWith(".completed-card", StringComparison.Ordinal)) == returnsBefore,
                "A second completed trick in this actual turn has spent both first-use opportunities.");
        }

        VerifyDelayedTrick(LegalActionKind.Indulgence, "standard:indulgence", 1, spendsClanOpportunity: true);
        VerifyDelayedTrick(LegalActionKind.Lightning, "standard:lightning", 0, spendsClanOpportunity: false);
    }

    private static void VerifyDelayedTrick(LegalActionKind kind, string cardDefinition, int target, bool spendsClanOpportunity)
    {
        var (game, registry) = Start(cardDefinition);
        var delayed = game.GetLegalActions(0).First(action => action.Kind == kind && action.TargetSeats.SequenceEqual([target]));
        PlayTrick(game, delayed);
        Reach(game, prompt => HasVerb(prompt, "counterpart"));
        Pick(game, "counterpart", choice => choice.Targets.SequenceEqual([1]));
        while (!HasVerb(P(game)!, "pay")) Pick(game, "pick");
        Pick(game, "pay");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        Need(game.CreateCardZoneDiagnostics().Single(card => card.CardId == delayed.CardId).Location == CardLocation.Judgment(target),
            "A delayed trick remains in judgment after Sangkuang payment.");
        Cold(game, registry);

        PlayTrick(game, game.GetLegalActions(0).First(action => action.Kind == LegalActionKind.DrawTwo));
        if (!spendsClanOpportunity)
        {
            Reach(game, prompt => HasVerb(prompt, "lose-hp"));
            Pick(game, "lose-skill", choice => choice.Parameters.GetValueOrDefault("lost-skill") == "clan:xun-chen-daojie");
            Reach(game, prompt => HasVerb(prompt, "clansman"));
            Pick(game, "clansman", choice => choice.Targets.SequenceEqual([0]));
            Need(E<CharacterSkillsLostEvent>(game).Any(fact => fact.Seat == 0 && fact.SkillIds.SequenceEqual(["clan:xun-chen-daojie"])),
                "Lightning leaves the non-damage opportunity intact and the accepted self-removal cost allows delivery.");
        }
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
    }

    private static (GameEngine, ContentRegistry) Start(string? delayed = null)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(delayed));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        return (game, registry);
    }

    private static bool HasVerb(PendingDecision prompt, string verb) =>
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("verb") == verb);

    private static void Pick(GameEngine game, string verb, Func<PromptChoice, bool>? filter = null) =>
        Answer(game, choice => choice.Parameters.GetValueOrDefault("verb") == verb && (filter?.Invoke(choice) ?? true));

    private static void PlayTrick(GameEngine game, LegalAction action) =>
        Accept(game, new PlayCardCommand(0, action.CardId!.Value, action.TargetSeats, game.Revision, P(game)!.PromptId));

    private static void Reach(GameEngine game, Func<PendingDecision, bool> done)
    {
        for (var step = 0; step < 150; step++)
        {
            if (P(game) is { } prompt)
            {
                if (done(prompt)) return;
                if (prompt.Kind == DecisionKind.SelectGeneral && prompt.PlayerSeat is 0 or 1)
                {
                    Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, prompt.PlayerSeat == 0 ? Owner : Partner,
                        game.Revision, prompt.PromptId));
                    continue;
                }
                if (prompt.PlayerSeat is 0 or 1)
                    throw new InvalidOperationException($"Unexpected clan fixture prompt {prompt.Kind}/{prompt.SkillPrompt?.SkillId}, choices {string.Join(", ", prompt.Choices.Select(choice => choice.Id))}.");
            }
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Clan fixture did not reach the requested native boundary.");
    }

    private sealed class Fixture(string? delayed) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xun-chen-battle", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Owner);
            builder.AddGeneral(new(Partner, "支付者", "", "standard:none", "shu", 1));
            string[] others = ["fixture:xun-chen-other-2", "fixture:xun-chen-other-3"];
            foreach (var general in others) builder.AddGeneral(new(general, "其他角色", "", "standard:none", "wei", 4));
            const string deck = "fixture:xun-chen-tricks";
            builder.AddDeck(new(deck, "固定测试牌堆", delayed is null ? 4 : 10, 2, [])
            {
                PhysicalCards = Enumerable.Range(0, 56).Select(index =>
                    new ContentDeckPhysicalCard(index % 2 == 0 && delayed is not null ? delayed : "standard:draw_two", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "荀谌验证", 4, 4,
                new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Rebel)] = 2, [nameof(Role.Renegade)] = 1 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: [Owner, Partner, .. others]));
        }
    }
}
