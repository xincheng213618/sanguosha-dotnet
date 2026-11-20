using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryShouliDuelMaterialChecks
{
    private const string Hero = "anniversary:shen-ma-chao", Shouli = "anniversary:shouli", Hengwu = "anniversary:hengwu";
    private const string Binding = "field-offensive-mount-slash";
    private const string Mode = "identity:classic-shouli-duel-material", Deck = "fixture:shouli-duel-deck";

    internal static void ForeignFieldMountPaysOriginalNativeDuelResponseCold()
    {
        const int responder = 0, opponent = 1, mountOwner = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = responder, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        ReachPlay(responder);

        var mount = game.CreateSnapshot(mountOwner).Players[mountOwner].Equipment.Single(card => card.Kind == CardKind.OffensiveHorse);
        var opening = Facts<ShouliStartingMountFinishedEvent>().Single(e => e.RecipientSeat == mountOwner);
        Require(opening.CardId == mount.Id && game.CreateSnapshot(responder).Players[responder].GeneralId == Hero,
            "The real Shouli starting sequence installed this original horse in the foreign third seat's equipment.");
        Accept(game, new EndPlayPhaseCommand(responder, game.Revision, P(game)!.PromptId));
        ReachPlay(opponent);
        var duelCard = game.CreateSnapshot(opponent).Players[opponent].Hand.First(card => card.Kind == CardKind.Duel);
        Accept(game, new PlayCardCommand(opponent, duelCard.Id, [responder], game.Revision, P(game)!.PromptId));
        Reach(game, p => p is { Kind: DecisionKind.RespondSlash, PlayerSeat: responder, IncomingCard: CardKind.Duel });

        var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardId == duelCard.Id);
        var parentActionId = duel.Action!.ActionId;
        var prompt = P(game)!;
        var choice = prompt.Choices.Single(c => c.Cards.SequenceEqual([mount.Id]) &&
            c.Parameters.GetValueOrDefault("conversion-skill-id") == Shouli);
        Require(duel.SourceSeat == opponent && duel.TargetSeats.SequenceEqual([responder]) &&
            prompt.ValidCardIds.Contains(mount.Id) && game.CreateSnapshot(opponent).PendingDecision is null &&
            choice.Parameters.GetValueOrDefault("conversion-binding-id") == Binding &&
            choice.Parameters.GetValueOrDefault("conversion-owner-seat") == "0" &&
            choice.Parameters.GetValueOrDefault("response-card-kind") == nameof(CardKind.Slash),
            "The physical Duel offers the foreign field material as a private response from the exact Shouli binding.");
        Cold();

        Accept(game, new AnswerPromptCommand(responder, prompt.PromptId, choice.Id, game.Revision));
        Reach(game, p => p is { PlayerSeat: responder, SkillPrompt.SkillId: Hengwu });
        var window = game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Single(w => w.ParentFrameId == duel.Id);
        var action = window.Action;
        var source = action.ConversionChain.Single();
        var from = CardLocation.Equipment(mountOwner);
        var payment = game.CardMovements.Single(m => m.CardId == mount.Id && m.Reason == CardMoveReasons.Respond);
        Require(action is { Type: CardActionType.Response, ActorSeat: responder, ProviderSeat: responder,
                ResponderSeat: responder, OpponentSeat: opponent, RequesterSeat: null, EffectiveKind: CardKind.Slash } &&
            action.ParentActionId == parentActionId && window.Continuation == ProgramCardContinuation.DuelSlash &&
            source is { SkillId: Shouli, BindingId: Binding, OwnerSeat: responder } &&
            source.SkillInstanceId == choice.Parameters.GetValueOrDefault("conversion-instance-id") &&
            action.PhysicalCards is [{ CardId: var material, CardKind: CardKind.OffensiveHorse, From: var origin }] &&
            material == mount.Id && origin == from && payment.From == from && payment.To == CardLocation.Processing &&
            Facts<ShouliBorrowedMountEvent>().Count(e => e.ActionId == action.ActionId && e.CardId == mount.Id && e.From == from && e.Source == source) == 1 &&
            !Facts<CardUseFinishedEvent>().Any(e => e.ResolutionId == duel.Id),
            "The accepted Slash paid the actual foreign entity once and paused with its exact native Duel return still owed.");
        Cold();
        Answer(c => c.Parameters.GetValueOrDefault("program-action") == "skip");
        ReachPlay(opponent);

        Require(Facts<DuelResponseEvent>().Count(e => e.ResolutionId == duel.Id && e.ResponderSeat == responder &&
                e.UsedSlash && e.SlashCardId == mount.Id) == 1 &&
            Facts<CardActionAcceptedEvent>().Count(e => e.Action.ActionId == action.ActionId) == 1 &&
            Facts<CardUseFinishedEvent>().Count(e => e.ResolutionId == duel.Id) == 1 &&
            game.CardMovements.Where(m => m.CardId == mount.Id && m.Sequence >= payment.Sequence).ToArray() is [var entered, var left] &&
            entered == payment && left.From == CardLocation.Processing && left.To == CardLocation.DiscardPile &&
            left.Reason == CardMoveReasons.ResponseFinished,
            "The response and its cleanup return to the same native Duel exactly once after cold restore.");

        IEnumerable<T> Facts<T>() => game.Events.Select(e => e.Payload).OfType<T>();

        void Answer(Func<PromptChoice, bool> predicate)
        {
            var decision = P(game)!;
            Accept(game, new AnswerPromptCommand(decision.PlayerSeat, decision.PromptId,
                decision.Choices.Single(predicate).Id, game.Revision));
        }

        void ReachPlay(int seat)
        {
            for (var step = 0; step < 150; step++)
            {
                var decision = P(game);
                if (decision is { Kind: DecisionKind.PlayCard } && decision.PlayerSeat == seat) return;
                if (decision is { Kind: DecisionKind.SelectGeneral })
                    Accept(game, new SelectGeneralCommand(decision.PlayerSeat, General(decision.PlayerSeat), game.Revision, decision.PromptId));
                else if (decision?.Choices.Any(c => c.Parameters.GetValueOrDefault("action") == "select-god-faction") == true)
                    Answer(c => c.Parameters.GetValueOrDefault("faction-id") == "wei");
                else if (decision?.SkillPrompt?.SkillId == Hengwu)
                    Answer(c => c.Parameters.GetValueOrDefault("program-action") == "skip");
                else if (decision is null) Accept(game, new AdvanceOneStepCommand(game.Revision));
                else throw new InvalidOperationException($"Unexpected prompt {decision.Kind} for seat {decision.PlayerSeat} while reaching Play for seat {seat}.");
            }
            throw new InvalidOperationException("The fixed Shouli match missed the requested Play boundary.");
        }

        void Cold()
        {
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            Require(game.CardMovements.SequenceEqual(restored.CardMovements) &&
                game.ResolutionStack.Select(f => System.Text.Json.JsonSerializer.Serialize(f, f.GetType())).SequenceEqual(
                    restored.ResolutionStack.Select(f => System.Text.Json.JsonSerializer.Serialize(f, f.GetType()))) &&
                Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
                    SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
                "Cold replay preserves every seat's view, the original native response frames and the physical payment.");
            game = restored;
        }
    }

    private static string General(int seat) => seat == 0 ? Hero : $"fixture:shouli-duel-peer-{seat}";

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-shouli-duel", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var generals = Enumerable.Range(0, 4).Select(General).ToArray();
            foreach (var peer in generals.Skip(1))
                builder.AddGeneral(new(peer, "固定决斗同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定异席坐骑与实体决斗", 0, 2, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:offensive_horse", Suit.Spade, 5), 4)
                    .Concat(Enumerable.Repeat(new ContentDeckPhysicalCard("standard:duel", Suit.Club, 1), 28)).ToArray()
            });
            builder.AddMode(new(Mode, "正式狩骊的异席决斗响应", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
