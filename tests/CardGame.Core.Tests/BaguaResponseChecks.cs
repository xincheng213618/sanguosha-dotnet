using CardGame.Content.Standard;
using CardGame.Core;
using static BaguaResponseScenario;

internal static class BaguaResponseChecks
{
    public static void FailedJudgmentReturnsToDodgeAndColdReplay()
    {
        foreach (var arrows in new[] { false, true })
        {
            var (game, registry) = BaguaResponseScenario.Create(arrows: arrows);
            var hp = game.CreateSnapshot(0).Players[0].Hp;
            var before = game.PendingDecision!.PromptId;
            BaguaResponseScenario.Answer(game, "bagua");
            BaguaResponseScenario.Reach(game, DecisionKind.RespondDodge);
            BaguaResponseScenario.Require(game.Events.Select(item => item.Payload).OfType<JudgmentResolvedEvent>()
                .Any(item => item.Reason == JudgmentReasons.BaguaDefense && !item.Succeeded) &&
                game.CreateSnapshot(0).Players[0].Hp == hp && game.PendingDecision!.PromptId != before &&
                game.PendingDecision.Choices.All(choice => choice.Parameters.GetValueOrDefault("response") is not ("bagua" or "bagua-skip")),
                "A black Bagua judgment must reopen the same Dodge without damage or a second armor attempt.");
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            BaguaResponseScenario.Require(SnapshotJson.Serialize(restored.CreateSnapshot(0)) == SnapshotJson.Serialize(game.CreateSnapshot(0)),
                "The failed-judgment hand response must cold replay with its exact prompt and attack.");
            BaguaResponseScenario.Answer(game, "take-damage");
            BaguaResponseScenario.Require(game.CreateSnapshot(0).Players[0].Hp == hp - 1 &&
                game.Events.Select(item => item.Payload).OfType<DamageAppliedEvent>().Count(item => item.TargetSeat == 0) == 1,
                "Declining the continued response after a black judgment must apply the incoming damage exactly once.");
            var dodge = restored.PendingDecision!.Choices.First(choice => choice.Parameters.GetValueOrDefault("response") == "dodge").Cards.Single();
            BaguaResponseScenario.Answer(restored, "dodge");
            BaguaResponseScenario.Require(restored.CreateSnapshot(0).Players[0].Hp == hp &&
                restored.CreateCardZoneDiagnostics().Single(card => card.CardId == dodge).Location == CardLocation.DiscardPile &&
                restored.Events.Select(item => item.Payload).OfType<JudgmentRequestedEvent>().Count(item => item.Reason == JudgmentReasons.BaguaDefense) == 1,
                "The real hand Dodge must pay once and prevent damage after the one failed judgment.");
        }

        SkipWhileProvidingDodge(hanguo: true);
        SkipWhileProvidingDodge(hanguo: false);
    }

    private static void SkipWhileProvidingDodge(bool hanguo)
    {
        var fixture = new DefenseFixture(hanguo);
        var registry = ContentRegistry.Build(new StandardContentPackage(), fixture);
        var seats = Enumerable.Range(0, fixture.Generals.Length).ToArray();
        var provider = hanguo ? 0 : 1;
        var owner = 1 - provider;
        var game = GameEngine.CreateStandard(new GameOptions
        {
            ModeId = fixture.Mode, Seed = 31, PlayerCount = seats.Length, HumanSeat = 0, HumanSeats = seats,
            HumanRole = hanguo ? null : Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        PendingDecision Next()
        {
            for (var i = 0; i < 64; i++)
            {
                foreach (var seat in seats)
                    if (game.CreateSnapshot(seat).PendingDecision is { } prompt) return prompt;
                Accept(game, new AdvanceOneStepCommand(game.Revision));
            }
            throw new InvalidOperationException("Expected the next private Bagua decision.");
        }
        void Choose(Func<PromptChoice, bool> match)
        {
            var prompt = Next();
            Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.First(match).Id, game.Revision));
        }
        void Respond(string key) => Choose(c => c.Parameters.GetValueOrDefault("response") == key);
        void Play(CardKind kind, int[] targets)
        {
            var prompt = Next();
            Require(prompt.PlayerSeat == provider && prompt.Kind == DecisionKind.PlayCard, prompt.Prompt);
            var card = game.CreateSnapshot(provider).Players[provider].Hand.First(c => c.Kind == kind);
            Accept(game, new PlayCardCommand(provider, card.Id, targets, game.Revision, prompt.PromptId));
        }

        Accept(game, new StartGameCommand());
        foreach (var _ in seats)
        {
            var draft = Next();
            Accept(game, new SelectGeneralCommand(draft.PlayerSeat, fixture.Generals[draft.PlayerSeat], game.Revision, draft.PromptId));
        }
        if (hanguo)
        {
            foreach (var _ in seats)
            {
                var seat = Next().PlayerSeat;
                var shop = game.CreateSnapshot(seat).Wushuang!;
                Accept(game, new BuyWushuangOfferCommand(seat, shop.Offers[0].Id, null, game.Revision));
            }
            Choose(c => c.Parameters.GetValueOrDefault("skill-id") == "magic:hanguo" && c.Parameters.GetValueOrDefault("program-action") == "activate");
            Choose(c => c.Targets.SequenceEqual([owner]));
        }
        else
        {
            var play = Next();
            Accept(game, new EndPlayPhaseCommand(owner, game.Revision, play.PromptId));
        }
        Play(CardKind.BaguaFormation, []);
        Play(CardKind.Slash, [owner]);
        Respond("faction-defense-request");
        var before = Next();
        Require(before.PlayerSeat == provider && before.TargetSeat == owner &&
            before.Choices.Any(c => c.Parameters.GetValueOrDefault("response") == "faction-defense-bagua"),
            "The attacker is the only eligible provider and may invoke their own armor.");
        Respond("bagua-skip");
        var after = Next();
        Require(after.PlayerSeat == provider && after.TargetSeat == owner && after.PromptId != before.PromptId &&
            after.ValidCardIds.SequenceEqual(before.ValidCardIds) && after.ValidCardIds.Count > 0 &&
            after.Choices.All(c => c.Targets.SequenceEqual([owner]) &&
                c.Parameters.GetValueOrDefault("response") is "faction-defense-dodge" or "faction-defense-decline") &&
            seats.Where(s => s != provider).All(s => game.CreateSnapshot(s).PendingDecision is null) &&
            !game.Events.Any(e => e.Payload is JudgmentRequestedEvent),
            "Skipping Bagua must reopen only the provider's private hand and decline choices without a judgment.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(owner, after.PromptId, after.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "The requester cannot spend a provider's Dodge.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(seats.All(s => SnapshotJson.Serialize(game.CreateSnapshot(s)) == SnapshotJson.Serialize(restored.CreateSnapshot(s))),
            "Every seat must recover the same private response after skipping Bagua.");
        Respond("faction-defense-decline");
        Require(Next() is { Kind: DecisionKind.RespondDodge } retry && retry.PlayerSeat == owner &&
            retry.Choices.All(c => c.Parameters.GetValueOrDefault("response") != "faction-defense-request"),
            "Declining as the last provider must return the original Dodge to its owner once.");
        game = restored;
        Respond("faction-defense-dodge");
        var result = game.Events.Select(e => e.Payload).OfType<FactionDefenseResolvedEvent>().Single();
        Require(result.Succeeded && !result.UsedBagua && result.OwnerSeat == owner && result.ProviderSeat == provider &&
            result.ResponseCardId == after.ValidCardIds[0],
            "The restored hand Dodge must answer on behalf of the original requester.");
    }

    private sealed class DefenseFixture(bool hanguo) : IGameContentPackage
    {
        internal string Mode => hanguo ? WushuangMode.ModeId : "fixture:bagua-defense";
        internal string[] Generals { get; } = hanguo ? ["magic:guan-yu", "fixture:target"] :
            ["classic:cao-cao", "fixture:provider", "fixture:peer-2", "fixture:peer-3"];
        public PackageManifest Manifest { get; } = new("fixture-bagua-defense", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            if (hanguo)
            {
                builder.AddModeFeatureFactory(new CardGame.Modes.Wushuang.WushuangModeFeatureFactory());
                CharacterFixtureContent.Register(builder, "magic:guan-yu", "mou:guan-yu-mobile");
            }
            else CharacterFixtureContent.Register(builder, "classic:cao-cao");
            for (var i = 1; i < Generals.Length; i++)
                builder.AddGeneral(new(Generals[i], "同桌", "supporter", "standard:none", i == 1 ? "wei" : "qun", 4));
            string[] kinds = ["standard:bagua", "standard:slash", "standard:dodge"];
            builder.AddDeck(new("fixture:bagua-defense-deck", "代闪牌堆", 4, 5, [])
            {
                PhysicalCards = Enumerable.Range(0, 60).Select(i => new ContentDeckPhysicalCard(kinds[i % 3], Suit.Spade, i % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "代闪", Generals.Length, Generals.Length,
                hanguo ? new Dictionary<string, int>() : new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Rebel)] = 3 },
                "fixture:bagua-defense-deck", Generals.Length, Generals,
                ModeKind: hanguo ? ContentModeKind.Team : ContentModeKind.Identity,
                TeamCounts: hanguo ? new Dictionary<string, int> { [WushuangMode.PlayerTeamId] = 1, [WushuangMode.AiTeamId] = 1 } : null));
        }
    }
}
