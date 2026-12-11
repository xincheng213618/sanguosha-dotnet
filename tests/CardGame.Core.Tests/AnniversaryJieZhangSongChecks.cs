using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieZhangSongChecks
{
    private const string Hero = "card:anniversary-jie-zhang-song";
    private const string Xiantu = "card:anniversary-jie-xiantu";
    private const string SourceLossHero = "fixture:xiantu-source-loss-owner";
    private const string SourceLoss = "fixture:xiantu-source-loss";
    private const string Deck = "fixture:anniversary-jie-zhang-song-deck";
    private const string Mode = "identity:classic-anniversary-jie-zhang-song";
    private const int Recipient = 0, Owner = 1, SlashTarget = 3;
    private static readonly string[] Generals = ["fixture:xiantu-recipient", Hero, "fixture:xiantu-peer", "fixture:xiantu-target"];
    private static readonly string[] SourceLossGenerals = [Generals[0], SourceLossHero, Generals[2], Generals[3]];

    internal static void XiantuGiftsTwoAndRequiresAnyActualDamageCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var ownerBefore = View(game, Owner);
        var recipientBefore = View(game, Recipient);
        var turn = game.State.TurnNumber;
        var start = game.ResolutionStack.OfType<PlayPhaseStartingBoundaryFrame>().Single();
        Require(ownerBefore.Hp == 3 && ownerBefore.Skills!.Any(skill => skill.ContentId == Xiantu) &&
            start.OwnerSeat == Recipient,
            $"Expected Zhang Song with three HP and Xiantu at seat {Owner} in seat {Recipient}'s Play. " +
            $"HP {ownerBefore.Hp}/{ownerBefore.MaxHp}, skills [{string.Join(", ", ownerBefore.Skills!.Select(skill => skill.ContentId))}], " +
            $"phase owner {start.OwnerSeat}, turn {turn}.");

        var declined = Cold(game, content);
        Skip(declined);
        Reach(declined, IsRecipientPlay);
        AdvancePastPlay(declined, turn);
        Require(View(declined, Owner).Hp == ownerBefore.Hp && !Facts<NativeCardsGivenEvent>(declined).Any() &&
            !Facts<ProgramSkillHpLostEvent>(declined).Any(fact => fact.SkillId == Xiantu),
            "Declining Xiantu creates neither a gift nor a later HP loss.");

        game = PayGift(game, content, ownerBefore, recipientBefore, turn);

        var noDamage = Cold(game, content);
        AdvancePastPlay(noDamage, turn);
        Require(View(noDamage, Owner).Hp == ownerBefore.Hp - 1 &&
            Facts<ProgramSkillHpLostEvent>(noDamage).Single(fact => fact.SkillId == Xiantu) is { TargetSeat: Owner, Amount: 1 } &&
            !Facts<DamageAppliedEvent>(noDamage).Any(),
            "Ending that same Play without dealing any damage costs Zhang Song exactly one HP.");
        _ = Cold(noDamage, content);

        game = Cold(game, content);
        var slash = game.GetLegalActions(Recipient).First(action => action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([SlashTarget]));
        Accept(game, new PlayCardCommand(Recipient, slash.CardId!.Value, slash.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsRecipientPlay(prompt) || prompt is { PlayerSeat: SlashTarget, Kind: DecisionKind.RespondDodge });
        if (P(game) is { Kind: DecisionKind.RespondDodge })
        {
            Answer(game, choice => choice.Cards.Count == 0);
            Reach(game, IsRecipientPlay);
        }

        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Recipient, TargetSeat: SlashTarget, Amount: 1 },
            "The recipient deals precisely one ordinary Slash damage in the original Play.");
        AdvancePastPlay(game, turn);
        Require(View(game, Owner).Hp == ownerBefore.Hp && !Facts<ProgramSkillHpLostEvent>(game).Any(fact => fact.SkillId == Xiantu),
            "A single nonlethal damage satisfies this edition's promise after a two-card gift.");
        _ = Cold(game, content);

        PaidXiantuSurvivesSourceLoss();
    }

    private static void PaidXiantuSurvivesSourceLoss()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(loseSource: true));
        var game = Start(content, SourceLossGenerals);
        var turn = game.State.TurnNumber;
        var owner = View(game, Owner);
        game = PayGift(game, content, owner, View(game, Recipient), turn);
        Accept(game, new EndPlayPhaseCommand(Recipient, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner } && prompt.SkillPrompt?.SkillId == SourceLoss &&
            prompt.Choices.Any(choice => Action(choice, "choose-option")));
        Require(View(game, Owner).Skills!.All(skill => skill.ContentId != Xiantu) && View(game, Owner).Hp == owner.Hp,
            "A native Play-ending child removes Xiantu after payment and pauses before the actual phase closure.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "choose-option"));
        AdvanceToNextTurn(game, turn);
        Require(View(game, Owner).Hp == owner.Hp - 1 &&
            Facts<ProgramSkillHpLostEvent>(game).Single(fact => fact.SkillId == Xiantu) is { TargetSeat: Owner, Amount: 1 },
            "The already-issued, unpaid-by-damage tail resolves once after Xiantu's actual source skill loss.");
        _ = Cold(game, content);
    }

    private static GameEngine PayGift(GameEngine game, ContentRegistry content,
        PlayerSnapshot ownerBefore, PlayerSnapshot recipientBefore, int turn)
    {
        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Xiantu &&
            prompt.Choices.Any(choice => Action(choice, "select-owned-cards")));
        var first = ownerBefore.Hand[0].Id;
        var drawn = View(game, Owner).Hand.Select(card => card.Id).Except(ownerBefore.Hand.Select(card => card.Id)).ToArray();
        Require(drawn.Length == 2 && View(game, Recipient).Hand.Count == recipientBefore.Hand.Count,
            "Xiantu draws two cards before Zhang Song selects two of his own cards.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "select-owned-cards") && choice.Cards.SequenceEqual([first]));
        Reach(game, prompt => prompt.Choices.Any(choice => Action(choice, "select-owned-cards") && choice.Cards.SequenceEqual([drawn[0]])));
        game = Cold(game, content);
        Answer(game, choice => Action(choice, "select-owned-cards") && choice.Cards.SequenceEqual([drawn[0]]));
        if (P(game)?.Choices.Any(choice => Action(choice, "finish-owned-cards")) == true)
            Answer(game, choice => Action(choice, "finish-owned-cards"));
        Reach(game, IsRecipientPlay);
        var gifts = new[] { first, drawn[0] };
        Require(Facts<NativeCardsGivenEvent>(game).Single() is { Giver: Owner, Recipient: Recipient, Count: 2, TurnOwner: Recipient } gift &&
            gift.Turn == turn && gifts.All(id => View(game, Recipient).Hand.Any(card => card.Id == id)) &&
            View(game, Owner).Hand.Count == ownerBefore.Hand.Count && View(game, Owner).Hp == ownerBefore.Hp,
            "The two selected physical entities reach the phase owner's hand through one native Give before Play opens.");
        return game;
    }

    private static bool IsRecipientPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Recipient };
    private static bool Action(PromptChoice choice, string action) => choice.Parameters.GetValueOrDefault("program-action") == action;
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void AdvancePastPlay(GameEngine game, int turn)
    {
        Accept(game, new EndPlayPhaseCommand(Recipient, game.Revision, P(game)!.PromptId));
        AdvanceToNextTurn(game, turn);
    }

    private static void AdvanceToNextTurn(GameEngine game, int turn)
    {
        for (var step = 0; step < 100 && game.State.TurnNumber == turn; step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(game.State.TurnNumber > turn, "The recipient's original Play and turn settle before Zhang Song's next turn.");
    }

    private static GameEngine Start(ContentRegistry content, string[]? generals = null)
    {
        generals ??= Generals;
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Recipient, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        for (var step = 0; step < 100; step++)
        {
            if (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            else if (P(game) is { PlayerSeat: Owner } offer && offer.SkillPrompt?.SkillId == Xiantu &&
                     offer.Choices.Any(choice => Action(choice, "activate")))
                return game;
            else
                Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The first actual Play did not offer anniversary Xiantu.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves Xiantu's physical movements and every player's private view and prompt.");
        return restored;
    }

    private sealed class Fixture(bool loseSource = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-zhang-song", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            // Huang Quan enters no seat. His native Give listener makes the shared receipt observable.
            CharacterFixtureContent.Register(builder, Hero, "mobile:zhang-song", "classic:zhang-song", "mou:huang-quan");
            foreach (var id in Generals.Where(id => id != Hero))
                builder.AddGeneral(new(id, "界张松实战同桌", "supporter", "standard:none", "wei", 4));
            if (loseSource)
            {
                var rules = SkillProgramCatalog.Load($$$"""
                {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[{"id":"{{{SourceLoss}}}","revision":1,"triggers":[
                  {"id":"wound-before-actual-end","window":"playEnding","subject":"owner","turnOwnerScope":"otherLiving",
                   "optional":false,"usageScope":"game","usageLimit":1,"effects":[
                     {"op":"loseHp","target":"owner","amount":3},
                     {"op":"chooseOption","target":"owner","resultBind":"phase-tail","options":[{"id":"continue"}]}
                   ]},
                  {"id":"recover-and-remove-source","window":"dyingEntering","subject":"owner","optional":false,
                   "usageScope":"game","usageLimit":1,"effects":[
                     {"op":"recoverTo","target":"owner","numberExpression":"integerConstant","minimumValue":3,"clampToMaxHp":true},
                     {"op":"loseOwnerSkillsAndGrant","target":"owner","skillIds":["{{{Xiantu}}}"],"sourceBind":"standard:none"}
                   ]}
                ]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                  "{{{SourceLoss}}}":{"name":"失去技能","description":"移除已付款的献图来源。","optionLabels":{"continue":"继续"}}
                }}
                """);
                builder.AddSkill(new(SourceLoss, "失去技能", "移除已付款的献图来源。")
                    { Program = rules.Programs[SourceLoss], ProgramPresentation = rules.Presentations[SourceLoss] });
                builder.AddGeneral(new(SourceLossHero, "献图来源移除", "supporter", Xiantu, "shu", 3, [SourceLoss]));
            }
            builder.AddDeck(new(Deck, "固定杀牌堆", 2, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 24).ToArray()
            });
            builder.AddMode(new(Mode, "界张松实际出牌阶段回归", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: Generals.Length, GeneralPoolIds: loseSource ? SourceLossGenerals : Generals));
        }
    }
}
