using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class ClassicSunLiangKuizhuDiscardBudgetChecks
{
    private const string SunLiang = "classic:sun-liang", Kuizhu = "classic:kuizhu", LvKai = "ol:lv-kai", Bijing = "ol:bijing";
    private const string Hold = "fixture:kuizhu-hold", Watch = "fixture:kuizhu-recovery-watch";
    private const string Peer = "fixture:kuizhu-peer", Deck = "fixture:kuizhu-deck";
    private const string BijingPayment = "skill-program.ol:bijing.bijing-punish";
    private const string Zenrun = "ol:zenrun", KuizhuDraw = "skill-program.discard-budget.draw";
    private const string DrawMode = "identity:kuizhu-draw-replacement", DrawDeck = "fixture:kuizhu-draw-replacement-deck";
    private static readonly string[] DrawGenerals = ["fixture:kuizhu-drawer", "fixture:kuizhu-zenrun", "fixture:kuizhu-next", "fixture:kuizhu-victim"];

    internal static void KuizhuCountsActualBijingDiscardsInItsOwnPhaseCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        PendingDecision? Prompt() => Enumerable.Range(0, 4).Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(p => p is not null);
        T[] Facts<T>() => game.Events.Select(e => e.Payload).OfType<T>().ToArray();
        void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException($"{message} Turn {game.State.TurnNumber}. Prompt {Prompt()?.Prompt}.");
        }

        void Accept(GameCommand command)
        {
            var result = game.Submit(CommandJson.Deserialize(CommandJson.Serialize([command])).Single());
            Require(result.Accepted, result.Error?.Message ?? "The published command was rejected.");
        }

        void Answer(Func<PromptChoice, bool> predicate)
        {
            var prompt = Prompt()!;
            var choice = prompt.Choices.FirstOrDefault(predicate);
            Require(choice is not null, "The expected choice is available.");
            Accept(new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, choice!.Id, game.Revision));
        }

        void Reach(Func<PendingDecision, bool> matches)
        {
            for (var step = 0; step < 120; step++)
            {
                if (Prompt() is { } prompt)
                {
                    if (matches(prompt)) return;
                    if (prompt is { PlayerSeat: 0, SkillPrompt.SkillId: "ol:tunan" })
                    {
                        Answer(c => ActionIs(c, "skip"));
                        continue;
                    }
                    Require(prompt.PlayerSeat != 0, "An unexpected human prompt blocked the discard-phase scenario.");
                }
                Accept(new AdvanceOneStepCommand(game.Revision));
            }
            Require(false, "The expected prompt was not reached.");
        }

        Accept(new StartGameCommand());
        Reach(p => p is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        Accept(new EndPlayPhaseCommand(0, game.Revision, Prompt()!.PromptId));
        Reach(p => p.SkillPrompt?.SkillId == Bijing && p.Choices.Any(c => ActionIs(c, "activate")));
        Answer(c => ActionIs(c, "activate"));
        for (var i = 0; i < 2; i++)
            Answer(c => ActionIs(c, "select-owned-cards") && c.Cards.Count == 1);
        if (Prompt()?.Choices.Any(c => ActionIs(c, "finish-owned-cards")) == true)
            Answer(c => ActionIs(c, "finish-owned-cards"));
        var marked = Facts<ProgramBijingMarkedEvent>().Single().CardIds;

        Reach(p => p is { PlayerSeat: 0, Kind: DecisionKind.RespondDodge });
        Answer(c => c.Cards.Count == 1 && marked.Contains(c.Cards.Single()));
        Reach(p => p.Choices.Any(c => ActionIs(c, "bijing-punish-discard")));
        Require(Prompt() is { PlayerSeat: 1, RequiredCardCount: 2, MinimumCardCount: 2 }, "Sun Liang must select the actual two-card Bijing payment.");
        var armor = game.CreateSnapshot(1).Players.Single(p => p.Seat == 1).Equipment.Single(c => c.Kind == CardKind.SilverLion).Id;
        Answer(c => c.Cards.SequenceEqual([armor]));
        Answer(c => c.Cards.Count == 1);
        Reach(p => p is { PlayerSeat: 1, SkillPrompt.SkillId: Watch });

        var paid = Facts<NativeLogicalDiscardInvocationRecordedEvent>().Single(e => e.Reason.Value == BijingPayment);
        var materials = game.CardMovements.Where(m => m.Reason.Value == BijingPayment).ToArray();
        Require(paid is { InitiatorSeat: 0, ExecutorSeat: 1, SubjectSeat: 1, ActualCount: 2, HandCount: 1,
            Phase: { Kind: ActualDiscardRecoveryPhaseKind.Discard, ActualTurnOwnerSeat: 1, ActorSeat: 1 } } &&
            materials is [{ CardId: var equipmentId, From.Zone: CardZoneKind.Equipment }, { From.Zone: CardZoneKind.Hand }] && equipmentId == armor &&
            materials.All(m => m.From.OwnerSeat == 1 && m.To == CardLocation.DiscardPile && m.Sequence > paid.SequenceBefore && m.Sequence <= paid.SequenceAfter),
            "The original two physical discards are paid by Sun Liang in his own actual discard phase.");
        Require(Facts<SilverLionRemovedRecoveryEvent>() is [{ PlayerSeat: 1, RecoveredAmount: 1 }], "The real equipment loss opens an already-paid recovery child.");

        var before = State(game);
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(State(game) == before, "The paid discard window restores from accepted commands with the same state.");
        Answer(c => c.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(p => p is { PlayerSeat: 1, SkillPrompt.SkillId: Kuizhu });
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.SkillId == Kuizhu);
        Require(frame.DiscardBudgetDraft?.Budget == paid.ActualCount,
            $"Kuizhu must count both native discards. Expected {paid.ActualCount}, got {frame.DiscardBudgetDraft?.Budget}.");
        Answer(c => c.Parameters.GetValueOrDefault("mode") == "draw");
        Answer(c => c.Targets.SequenceEqual([0]));
        Answer(c => c.Targets.SequenceEqual([1]));
        Answer(c => c.Parameters.GetValueOrDefault("mode") == "finish");
        var committed = Facts<ProgramDiscardBudgetCommittedEvent>().Single(e => e.FrameId == frame.Id);
        Require(committed is { OwnerSeat: 1, Budget: 2, Mode: "draw" } && committed.Participants.Select(p => p.Seat).SequenceEqual([0, 1]),
            "Both choices legally commit against the original discard budget.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, content);
        Require(State(replay) == State(game), "The accepted draw choices replay with the same visible state and card movements.");

        KuizhuOffersNativeReplacementBeforeNextRecipientCold();
    }

    private static void KuizhuOffersNativeReplacementBeforeNextRecipientCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new DrawReplacementFixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = 4, ModeId = DrawMode, HumanSeat = 0, HumanRole = Role.Lord,
            HumanSeats = [0, 1, 2, 3], UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);

        void Submit(GameCommand command)
        {
            var result = game.Submit(command);
            Check(result.Accepted, result.Error?.Message ?? "Kuizhu draw command rejected.");
        }

        PendingDecision Next()
        {
            for (var step = 0; step < 100; step++)
            {
                for (var seat = 0; seat < game.PlayerCount; seat++)
                    if (game.CreateSnapshot(seat).PendingDecision is { } prompt)
                        return prompt;
                Submit(new AdvanceOneStepCommand(game.Revision));
            }

            throw new InvalidOperationException("Kuizhu draw did not reach the next command boundary.");
        }

        void Answer(Func<PromptChoice, bool> matches)
        {
            var prompt = Next();
            var choice = prompt.Choices.FirstOrDefault(matches) ?? throw new InvalidOperationException(
                $"No matching Kuizhu draw test choice for seat {prompt.PlayerSeat} at {prompt.Kind} ({prompt.SkillPrompt?.SkillId}).");
            Submit(new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, choice.Id, game.Revision));
        }

        T[] Facts<T>() => game.Events.Select(e => e.Payload).OfType<T>().ToArray();
        CardMovementRecord[] Draws() => game.CardMovements.Where(move => move.Reason.Value == KuizhuDraw).ToArray();
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        Submit(new StartGameCommand());
        while (Next() is { Kind: DecisionKind.SelectGeneral } selection)
            Submit(new SelectGeneralCommand(selection.PlayerSeat, DrawGenerals[selection.PlayerSeat], game.Revision, selection.PromptId));

        var play = Next();
        Check(play is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "The Kuizhu owner starts the first turn.");
        Submit(new EndPlayPhaseCommand(0, game.Revision, play.PromptId));
        Check(Next() is { PlayerSeat: 0, SkillPrompt.SkillId: Kuizhu } &&
            game.CardMovements.Count(move => move.Reason == CardMoveReasons.HandLimitDiscard && move.From == CardLocation.Hand(0)) >= 2,
            "The real automatic hand-limit payment gives Kuizhu at least two recipients.");
        var kuizhuId = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Kuizhu).Id;
        Answer(choice => choice.Parameters.GetValueOrDefault("mode") == "draw");
        Answer(choice => choice.Targets.SequenceEqual([1]));
        Answer(choice => choice.Targets.SequenceEqual([2]));
        Answer(choice => choice.Parameters.GetValueOrDefault("mode") == "finish");

        Check(Next() is { PlayerSeat: 1, SkillPrompt.SkillId: Zenrun } && Draws().Length == 0,
            "Kuizhu must offer Zenrun for its first recipient before any later recipient draws.");
        var attempt = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Context.ParentFrameId == kuizhuId);
        Check(attempt.Context is { RecipientSeat: 1, RequestedCount: 1, ActualPhase.Kind: ActualDiscardRecoveryPhaseKind.Discard } &&
            attempt.Context.Reason.Value == KuizhuDraw, "Zenrun must replace the original Kuizhu request in the actual discard phase.");

        Answer(choice => ActionIs(choice, "activate"));
        Answer(choice => choice.Parameters.GetValueOrDefault("branch") == "target" && choice.Targets.SequenceEqual([3]));
        Answer(choice => choice.Parameters.GetValueOrDefault("branch") == "pick" &&
            choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand));
        Answer(choice => choice.Parameters.GetValueOrDefault("branch") == "take");
        var victim = Next();
        var obtain = game.CardMovements.Single(move => move.Reason.Value == "skill-program.sun-hong.zenrun.obtain");
        Check(victim is { PlayerSeat: 3, SkillPrompt.SkillId: Zenrun, IsPrivate: true } &&
            obtain.From == CardLocation.Hand(3) && obtain.To == CardLocation.Hand(1) && Draws().Length == 0 &&
            !Facts<NativeDrawAttemptDecidedEvent>().Any(decided => decided.AttemptFrameId == attempt.Id),
            "The first recipient obtains the victim's card, and Kuizhu waits for the victim's reply before the next draw.");

        var waiting = State(game);
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Check(State(game) == waiting, "The waiting victim's choice and both parent frames survive a cold restore.");
        Answer(choice => choice.Parameters.GetValueOrDefault("branch") == "draw");
        Check(Next() is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 }, "Kuizhu finishes before the next turn's Play phase.");

        var drawn = Draws();
        var compensation = game.CardMovements.Single(move => move.Reason.Value == "skill-program.sun-hong.zenrun.compensation");
        var completed = Facts<ProgramDrawCompletedEvent>().Where(draw => draw.FrameId == kuizhuId).ToArray();
        Check(drawn is [{ From.Zone: CardZoneKind.DrawPile, To.OwnerSeat: 2, To.Zone: CardZoneKind.Hand }] &&
            compensation.From == CardLocation.DrawPile && compensation.To == CardLocation.Hand(3) &&
            obtain.Sequence < compensation.Sequence && compensation.Sequence < drawn[0].Sequence &&
            Facts<NativeDrawAttemptDecidedEvent>().Single(decided => decided.AttemptFrameId == attempt.Id).Replaced &&
            completed is [{ RecipientSeat: 1, RequestedCount: 1, ActualDrawCount: 0 }, { RecipientSeat: 2, RequestedCount: 1, ActualDrawCount: 1 }],
            "Zenrun's compensation settles before the second recipient draws, and the replaced request reports zero physical draws.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, content);
        Check(State(replay) == State(game), "The replacement and following recipient replay with the same state and movement order.");
    }

    private static bool ActionIs(PromptChoice choice, string action) => choice.Parameters.GetValueOrDefault("program-action") == action;

    private static string State(GameEngine game) => JsonSerializer.Serialize(new
    {
        Views = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray(),
        Frames = game.ResolutionStack.Select(frame => JsonSerializer.Serialize(frame, frame.GetType())).ToArray(),
        game.CardMovements,
        Events = game.Events.Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())).ToArray()
    });

    private static GameEngine Start(ContentRegistry content)
    {
        var setup = new ShanheBattleSetup(39, 1, "additional-native-self-discard", LvKai, 3, 0, 0, 0, 0, [Hold],
            [new(CardKind.Dodge, Suit.Heart, 2), new(CardKind.Dodge, Suit.Club, 3), new(CardKind.Dodge, Suit.Diamond, 4), new(CardKind.Dodge, Suit.Spade, 5)], [],
            [new(SunLiang, MaxHpBonus: 5, Hp: 7, ExtraSkillIds: [Hold, Watch])
            {
                StartingHand = [new(CardKind.SilverLion, Suit.Club, 1), new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Dodge, Suit.Heart, 6), new(CardKind.Dodge, Suit.Club, 7)]
            }, new(Peer, Hp: 8), new(Peer, Hp: 8)], [], new string('b', 64));
        return GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 16
        }, content);
    }

    private sealed class DrawReplacementFixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture:classic-kuizhu-draw-replacement", new(1, 0, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, SunLiang);
            var catalog = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = catalog.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description) { Program = catalog.Programs[Zenrun], ProgramPresentation = zenrun });
            builder.AddGeneral(new(DrawGenerals[0], "溃诛角色", "supporter", Kuizhu, "wu", 3));
            builder.AddGeneral(new(DrawGenerals[1], "谮润角色", "supporter", Zenrun, "wu", 4));
            foreach (var peer in DrawGenerals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(DrawDeck, "固定闪实体牌堆", 8, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 64).Select(_ => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 9)).ToArray()
            });
            builder.AddMode(new(DrawMode, "溃诛替代摸牌", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, DrawDeck,
                GeneralCandidateCount: 4, GeneralPoolIds: DrawGenerals));
        }
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture:classic-kuizhu-discard-budget", new(1, 0, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            // The fixture can read exact native phase receipts before Kuizhu itself requests them.
            CharacterFixtureContent.Register(builder, SunLiang, LvKai, "boundary:ling-tong-mobile");
            builder.AddCard(StandardContentRegistry.CreateWithClassicGenerals().GetCard("classic:silver-lion"));
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{Hold}}","revision":1,"modifiers":[{"id":"hold","query":"handLimit","operation":"add","value":30,"priority":0}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[
                    {"id":"paid-recovery","window":"afterHpRecovered","subject":"owner","optional":false,"isSkillInvocation":false,
                     "effects":[{"op":"chooseOption","target":"owner","resultBind":"healed","options":[{"id":"continue"}]}]}
                  ]}
                ]}
                """, JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object>
                {
                    [Hold] = new { name = "保留手牌", description = "提高弃牌阶段手牌上限。" },
                    [Watch] = new { name = "回复结算", description = "在回复体力后继续结算。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                }
            }));
            foreach (var (id, program) in catalog.Programs)
            {
                var presentation = catalog.Presentations[id];
                builder.AddSkill(new(id, presentation.Name, presentation.Description) { Program = program, ProgramPresentation = presentation });
            }
            builder.AddGeneral(new(Peer, "同桌", "", Hold, "wei", 8));
            builder.AddDeck(new(Deck, "固定闪实体牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 90).Select(_ => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 9)).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "经典溃诛弃牌预算", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [LvKai, SunLiang, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
