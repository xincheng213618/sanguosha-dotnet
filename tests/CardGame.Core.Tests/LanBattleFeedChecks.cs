using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Lan;
using CardGame.Lan.Shanhe;
using CardGame.Presentation;

internal static class LanBattleFeedChecks
{
    public static void OrderedEffects()
    {
        var registry = StandardShanheCampaignCatalog.PlayerRosterRegistry;
        var hidden = new CardSnapshot(987601, CardKind.Peach, Suit.Heart, 7, "桃", "7");
        PlayerSnapshot Seat(int seat) => new(seat, $"席位 {seat}", seat == 0, null, true,
            "classic:guan-yu", "隐藏武将", "guan-yu", 4, 4, true, 1, [hidden]) { IdentityConcealed = true };
        var view = new GameSnapshot(null, 0, EngineStatus.Running, Winner.None, 2, 0, default, 50, 5,
            [Seat(0), Seat(1), Seat(2)], null);
        var feed = new ShanheBattleFeed();
        long sequence = 0;
        void Append(params IGameEvent[] facts) => feed.Append(facts.Select(f =>
            new EventEnvelope(new(++sequence), null, sequence, 5, "private-correlation", f)).ToArray(), view, registry);
        const long use = 987602;
        const long judgment = 987603;
        var red = new JudgmentResolvedEvent(judgment, use, 1, JudgmentReasons.BaguaDefense,
            42, CardKind.Slash, Suit.Heart, 11, true);
        var accepted = new CardActionAcceptedEvent(new(987604, 987605, CardActionType.Response, 1, 1,
            null, 1, 0, CardKind.Dodge, [], [], []));
        Append(new JudgmentRequestedEvent(judgment, use, 1, JudgmentReasons.BaguaDefense, CardKind.Slash),
            new JudgmentReplacementRequestedEvent(12, judgment, 1, 2, JudgmentReasons.BaguaDefense,
                hidden.Id, hidden.Kind, hidden.Suit),
            new JudgmentReplacementResolvedEvent(12, judgment, 1, 2, JudgmentReasons.BaguaDefense,
                false, hidden.Id, null, null, null, null));
        if (feed.Snapshot is not [{ Kind: BattleCueKind.Judgment, JudgmentStage: JudgmentCueStage.Requested,
                JudgmentTitle: "八卦阵", PublicCard: null, SourceSeat: 1 }])
            throw new InvalidOperationException("An armor activation must not reveal a pending or declined replacement.");
        Append(new JudgmentReplacementResolvedEvent(13, judgment, 1, 2, JudgmentReasons.BaguaDefense,
            true, hidden.Id, 42, CardKind.Slash, Suit.Heart, 11), red);
        if (feed.Snapshot is not [_, { JudgmentStage: JudgmentCueStage.Replaced, SourceSeat: 2,
                TargetSeats: [1], PublicCard: null, Label: "改判" },
                { JudgmentStage: JudgmentCueStage.Resolved, JudgmentTitle: "八卦阵",
                    JudgmentOutcome: "红色 · 判定成功", PublicCard: { Id: 42, Suit: Suit.Heart, Rank: 11 } }])
            throw new InvalidOperationException("The result must follow the replacement without assuming a successful Dodge.");
        Append(accepted, accepted, red with { Succeeded = false, Suit = Suit.Club }, accepted);
        if (feed.Snapshot.Count(c => c.Kind == BattleCueKind.Response) != 1 ||
            feed.Snapshot[3] is not { Kind: BattleCueKind.Response, SourceSeat: 1, CardKind: CardKind.Dodge, PublicCard: null })
            throw new InvalidOperationException("Only the accepted virtual Dodge should play.");

        Append(red with { Reason = JudgmentReasons.Lightning, Succeeded = false },
            new LightningResolvedEvent(use, 51, 1, 42, false, 1, 0),
            new LightningResolvedEvent(use, 51, 1, null, false, 2, 0));
        if (feed.Snapshot[^2].JudgmentOutcome != "未命中" || feed.Snapshot[^1] is not
            { Kind: BattleCueKind.LightningTransfer, SourceSeat: 1, TargetSeats: [2], PublicCard: null } ||
            feed.Snapshot.Count(c => c.Kind == BattleCueKind.LightningTransfer) != 1)
            throw new InvalidOperationException("A miss does not mean a transfer unless a different recipient was assigned.");

        CharacterStateChangedEvent Flip(bool down) => new(new(34, null, 1, SkillProgramTriggerWindow.CharacterTurnedOver)
            { TurnedOver = new(!down, down) });
        Append(new IronChainStateChangedEvent(use, 0, 1, true), Flip(true),
            new IronChainStateChangedEvent(use, 0, 1, false),
            new CharacterStateChangedEvent(new(33, null, 1, SkillProgramTriggerWindow.CharacterTurnedFaceUp)));
        Append(Flip(false));
        if (feed.Snapshot.TakeLast(4).ToArray() is not [
            { Kind: BattleCueKind.ChainState, TargetSeats: [1], IsChained: true },
            { Kind: BattleCueKind.FaceState, TargetSeats: [1], IsFaceDown: true },
            { Kind: BattleCueKind.ChainState, TargetSeats: [1], IsChained: false },
            { Kind: BattleCueKind.FaceState, TargetSeats: [1], IsFaceDown: false }])
            throw new InvalidOperationException("State changes must retain event order and play the face-up transition once.");

        var counter = new NullificationRespondedEvent(use, 84, CardKind.FiveGrains, 1, hidden.Id, true, 1) { TargetSeat = 2 };
        var count = feed.Snapshot.Count;
        Append(new CardRespondedEvent(hidden.Id, 1, 0, CardKind.Nullification));
        if (feed.Snapshot.Count != count) throw new InvalidOperationException("Payment alone is not a counterspell result.");
        Append(counter, counter with { ResponderSeat = 0, ChainDepth = 2, EffectNullified = false },
            new NullificationResolvedEvent(use, 84, CardKind.FiveGrains, false, 2) { TargetSeat = 2 },
            counter with { TargetSeat = null, EffectCardKind = CardKind.BorrowedSword },
            new CardRespondedEvent(987606, 2, 1, CardKind.Slash), new DuelResponseEvent(use, 2, true, 987606, CardKind.Slash));
        if (feed.Snapshot.Skip(count).ToArray() is not [
            { CardKind: CardKind.Nullification, EffectCardKind: CardKind.FiveGrains, EffectNullified: true, ChainDepth: 1, TargetSeats: [2] },
            { CardKind: CardKind.Nullification, EffectCardKind: CardKind.FiveGrains, EffectNullified: false, ChainDepth: 2, TargetSeats: [2] },
            { CardKind: CardKind.Nullification, EffectCardKind: CardKind.BorrowedSword, TargetSeats: [] },
            { CardKind: CardKind.Slash, SourceSeat: 2, DuelOpponentSeat: 1, TargetSeats: [] }])
            throw new InvalidOperationException("Only the affected recipient is countered. Duel responses are not attacks.");
        Append(new NullificationRequestedEvent(use, 84, CardKind.FiveGrains, 0, 1, false, 0)
            { WindowFrameId = 987607, TargetSeat = 2 });
        Append(counter with { WindowFrameId = 987607, EffectNullified = false });
        if (feed.Snapshot[^1] is not { Kind: BattleCueKind.Response, CardKind: CardKind.Nullification, ChainDepth: 1,
            TargetSeats: [2], EffectNullified: null, Label: "打出无懈可击 · 未改变牌效" })
            throw new InvalidOperationException("An invalidated counterspell cannot restore an effect that never changed.");
        Append(new CardUseDeclaredEvent(987608, 2, CardKind.Slash, 1) { Counters = new(5, 4, 1, 2) });
        if (feed.Snapshot[^1] is not { Kind: BattleCueKind.Card, SourceSeat: 1, Counters: null })
            throw new InvalidOperationException("A concealed actor cannot expose a hand limit or skill-adjusted Slash allowance.");
        var wire = JsonSerializer.Serialize(feed.Snapshot, LanProtocol.Json);
        if (wire.Contains("98760") || wire.Contains("private-correlation") || wire.Contains("classic:guan-yu") ||
            feed.Snapshot.Any(c => c.ActorName.Contains("隐藏") || c.Label.Contains("隐藏")) ||
            !wire.Contains("\"isFaceDown\":false") || !wire.Contains("\"effectNullified\":false"))
            throw new InvalidOperationException("The wire must retain false transitions but exclude private cards and internal identifiers.");
        Append(red with { Reason = JudgmentReasons.Luoshen });
        if (feed.Snapshot[^1] is not { JudgmentTitle: "判定", JudgmentOutcome: "判定花色已确定" } ||
            feed.Snapshot[^1].Label.Contains("洛神"))
            throw new InvalidOperationException("A hidden general cannot be identified by the title or outcome of a skill judgment.");

        foreach (var arrows in new[] { false, true })
        foreach (var success in new[] { false, true })
            BaguaResponse(success, arrows);
    }

    private static void BaguaResponse(bool success, bool arrows)
    {
        var (game, registry) = BaguaResponseScenario.Create(red: success, arrows: arrows);
        var first = game.Events.Count;
        BaguaResponseScenario.Answer(game, "bagua");
        for (var i = 0; i < 16 && game.PendingDecision is null && game.ResolutionStack.Count > 0; i++)
            BaguaResponseScenario.Require(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted,
                "The armor judgment failed to advance.");
        var feed = new ShanheBattleFeed();
        feed.Append(game.Events.Skip(first).ToArray(), game.CreateSnapshot(0), registry);
        if (feed.Snapshot.Count != (success ? 3 : 2) ||
            feed.Snapshot[0] is not { JudgmentStage: JudgmentCueStage.Requested, JudgmentTitle: "八卦阵", PublicCard: null } ||
            feed.Snapshot[1] is not { JudgmentStage: JudgmentCueStage.Resolved, PublicCard: not null } ||
            (success && feed.Snapshot[2] is not { Kind: BattleCueKind.Response, CardKind: CardKind.Dodge, PublicCard: null }) ||
            (!success && game.PendingDecision?.Kind != DecisionKind.RespondDodge))
            throw new InvalidOperationException("A real Bagua judgment must only produce a virtual Dodge when accepted.");
    }
}
