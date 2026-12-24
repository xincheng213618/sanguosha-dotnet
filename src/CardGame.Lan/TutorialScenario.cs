using System.Text.Json.Serialization;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

public enum TutorialAction { Attack, Dodge, Recover, Discard }
public sealed record TutorialLesson(TutorialAction Action, string Title, string Instruction,
    [property: JsonIgnore] string Success, [property: JsonIgnore] int Seed);
public sealed record TutorialStep(RoomView View, bool Completed, string Text);

/// <summary>
/// Each lesson is one real move from a reproducible position. Reconstructing that position
/// for an answer keeps retries deterministic without allocating a room or storing a match.
/// </summary>
public static class TutorialScenario
{
    private static readonly Lazy<ContentRegistry> Registry = new(() => StandardContentRegistry.Create());
    public static IReadOnlyList<TutorialLesson> Lessons { get; } =
    [
        new(TutorialAction.Attack, "使用杀", "选一张「杀」，点选亮起的目标，再点「出牌」。",
            "你打出了杀。对手可以用闪抵消这次攻击。", 3),
        new(TutorialAction.Dodge, "打出闪", "对手正在攻击你。选中「闪」，再点「确认」。",
            "你用一张闪抵消了这次攻击，保住了体力。", 39),
        new(TutorialAction.Recover, "用桃回血", "你已受伤。选中「桃」，点「出牌」，留意体力变化。",
            "你回复了 1 点体力。满体力时可以留桃救援濒死角色。", 23),
        new(TutorialAction.Discard, "弃置手牌", "手牌超过上限。选够提示要求的张数，再点「弃置」。",
            "弃牌完成。弃牌前可以再点一次已选的牌，换一张留下。", 13)
    ];

    public static TutorialStep Play(string lessonId, RoomInput? input = null, IGameExceptionReportStore? reports = null)
    {
        var lesson = Lessons.SingleOrDefault(l => string.Equals(l.Action.ToString(), lessonId, StringComparison.OrdinalIgnoreCase))
            ?? throw new RoomException("没有这节演练。", 404);
        var game = Create(lesson, reports);
        var start = game.CreateSnapshot(0);
        var allowed = LanActions.Describe(game, 0).Where(action => Allowed(lesson.Action, action, start.Players[0])).ToArray();
        if (allowed.Length == 0) throw new InvalidOperationException("The practice position has no suitable action.");
        var feed = new PublicBattleFeed();
        feed.Append(game.Events, start);
        if (input is not null)
        {
            if (input.RequestId == Guid.Empty || !allowed.Any(a => a.Id == input.ActionId))
                throw new RoomException($"本节练习「{lesson.Title}」，请选择提示中的操作。");
            var command = LanActions.CreateCommand(game, 0, input);
            var first = game.Events.Count;
            var result = GameDiagnostics.Submit(game, command, reports);
            if (!result.Accepted) throw new RoomException(result.Error?.Message ?? "请重选这次操作。");
            // Some effects complete on a native continuation. Do not claim success merely
            // because the engine accepted the command, or advance past a new decision.
            for (var step = 0; !game.Events.Skip(first).Any(e => Satisfied(lesson.Action, e.Payload)); step++)
            {
                if (step >= 32 || game.PendingDecision is not null || game.State.Status == EngineStatus.Completed)
                    throw new InvalidOperationException($"The {lesson.Action} lesson did not produce the required event.");
                Submit(game, new AdvanceOneStepCommand(game.Revision), reports);
            }
            feed.Append(game.Events.Skip(first), game.CreateSnapshot(0));
        }
        var snapshot = input is null ? start with
        {
            PendingDecision = start.PendingDecision! with
            {
                Prompt = lesson.Action switch
                {
                    TutorialAction.Attack => "选择手牌中亮起的普通「杀」。",
                    TutorialAction.Dodge => "选择一张「闪」抵消这次攻击。",
                    TutorialAction.Recover => "选择一张「桃」为自己回复体力。",
                    _ => $"请选择 {start.PendingDecision.RequiredCardCount} 张手牌弃置。"
                }
            }
        } : game.CreateSnapshot(0) with { PendingDecision = null };
        var seats = snapshot.Players.Select(p => new RoomSeat(p.Seat, p.IsHuman ? RoomSeatKind.Human : RoomSeatKind.Ai,
            p.Name, true, p.IsHuman)).ToArray();
        var room = new RoomSummary($"lesson-{lesson.Action}", "新手演练", "tutorial", "新手演练", seats.Length,
            1, seats.Length - 1, RoomPhase.Playing) { DeckId = "standard:basic-demo" };
        var view = new RoomView(room, game.Revision, 0, true, seats, snapshot, input is null ? allowed : [], [])
        {
            Cues = feed.Snapshot,
            PrintedFactions = RoomView.Nameplates(snapshot, game.ContentRegistry),
            SkillProgress = SkillProgressProjector.ForViewer(snapshot, 0, game.ContentRegistry)
        };
        return new(view, input is not null, input is null ? lesson.Instruction : lesson.Success);
    }

    private static bool Allowed(TutorialAction lesson, LanAction action, PlayerSnapshot viewer)
    {
        bool Uses(CardKind kind) => action.FixedCardIds is [var id] && viewer.Hand.Any(c => c.Id == id && c.Kind == kind) &&
            (action.PlayedCardKind is null || action.PlayedCardKind == kind);
        return lesson switch
        {
            TutorialAction.Attack => action.Kind == nameof(LegalActionKind.Slash) && Uses(CardKind.Slash),
            TutorialAction.Recover => action.Kind == nameof(LegalActionKind.Peach) && Uses(CardKind.Peach),
            TutorialAction.Dodge => action.Kind == "Choice" && Uses(CardKind.Dodge),
            TutorialAction.Discard => action.Kind == nameof(DecisionKind.DiscardCards),
            _ => false
        };
    }

    private static bool Satisfied(TutorialAction action, IGameEvent fact) => action switch
    {
        TutorialAction.Attack => fact is CardUseDeclaredEvent { SourceSeat: 0, CardKind: CardKind.Slash },
        TutorialAction.Dodge => fact is CardRespondedEvent { ResponderSeat: 0, EffectiveCardKind: CardKind.Dodge },
        TutorialAction.Recover => fact is RecoveryAppliedEvent { SourceSeat: 0, TargetSeat: 0, Amount: 1 },
        TutorialAction.Discard => fact is HandLimitDiscardedEvent { ActorSeat: 0 },
        _ => false
    };

    private static GameEngine Create(TutorialLesson lesson, IGameExceptionReportStore? reports)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = lesson.Seed,
            PlayerCount = 5,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            UseInteractiveSetup = true,
            UseInteractiveDiscard = true,
            AdvanceAfterHumanCommands = false,
            AiPolicyVersion = 2
        }, Registry.Value);
        Submit(game, new StartGameCommand(), reports);
        // Prepare a real point in a reproducible match. Bound the preparation in case rules drift.
        for (var step = 0; step < 600 && game.State.Status != EngineStatus.Completed; step++)
        {
            if (IsReady(game, lesson.Action)) return game;
            var prompt = game.PendingDecision;
            GameCommand command = prompt?.Kind switch
            {
                DecisionKind.SelectGeneral => new SelectGeneralCommand(0, prompt.Choices[0].ContentIds[0], game.Revision, prompt.PromptId),
                DecisionKind.PlayCard => new EndPlayPhaseCommand(0, game.Revision, prompt.PromptId),
                DecisionKind.DiscardCards => new DiscardCardsCommand(0, prompt.ValidCardIds.Take(prompt.RequiredCardCount).ToArray(), prompt.PromptId, game.Revision),
                null => new AdvanceOneStepCommand(game.Revision),
                _ => new AnswerPromptCommand(0, prompt.PromptId, ChoosePreparationResponse(prompt).Id, game.Revision)
            };
            Submit(game, command, reports);
        }
        throw new InvalidOperationException($"The {lesson.Action} practice position is no longer reachable with its recorded setup.");
    }

    private static PromptChoice ChoosePreparationResponse(PendingDecision prompt) =>
        prompt.Kind == DecisionKind.RescueDying ? prompt.Choices[0] :
            prompt.Choices.FirstOrDefault(choice => choice.Cards.Count == 0) ?? prompt.Choices[0];

    private static bool IsReady(GameEngine game, TutorialAction action)
    {
        var prompt = game.PendingDecision;
        if (prompt is null) return false;
        var human = game.State.Players.Single(player => player.IsHuman);
        bool HasPlayable(CardKind kind) => game.GetHumanLegalActions().Any(legal =>
            legal.CardId is { } id && human.Hand.Any(card => card.Id == id && card.Kind == kind) &&
            (legal.PlayedCardKind is null || legal.PlayedCardKind == kind));
        return action switch
        {
            TutorialAction.Attack => prompt.Kind == DecisionKind.PlayCard && HasPlayable(CardKind.Slash),
            TutorialAction.Dodge => prompt.Kind == DecisionKind.RespondDodge && prompt.Choices.Any(choice =>
                choice.Cards.Count == 1 && human.Hand.Any(card => card.Id == choice.Cards[0] && card.Kind == CardKind.Dodge)),
            TutorialAction.Recover => prompt.Kind == DecisionKind.PlayCard && human.Hp < human.MaxHp && HasPlayable(CardKind.Peach),
            TutorialAction.Discard => prompt.Kind == DecisionKind.DiscardCards && prompt.RequiredCardCount >= 2,
            _ => false
        };
    }

    private static void Submit(GameEngine game, GameCommand command, IGameExceptionReportStore? reports)
    {
        var result = GameDiagnostics.Submit(game, command, reports);
        if (!result.Accepted) throw new InvalidOperationException($"Practice preparation failed: {result.Error?.Message}");
    }
}
