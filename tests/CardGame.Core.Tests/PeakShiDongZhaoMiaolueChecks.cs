using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class PeakShiDongZhaoMiaolueChecks
{
    private const string Peak = "card:peak-doudizhu-shi-dong-zhao", Mobile = "mobile:shi-dong-zhao";
    private const string PeakSkill = "card:peak-doudizhu-shi-miaolue", MobileSkill = "mobile:shi-miaolue";
    private const string Rival = "fixture:peak-miaolue-rival", Deck = "fixture:peak-miaolue-deck";
    private const string GainReason = "skill-program.mobile-shi-dong-zhao.gain";
    private const string DrawReason = "skill-program.mobile-shi-dong-zhao.draw";

    internal static void PeakMiaolueUsesOnlyCurrentDiscardWisdomCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(GeneralRulesCatalog.IsCanonical(Peak) && GeneralRulesCatalog.IsCanonical(Mobile) &&
            content.Skills[PeakSkill].Program!.Triggers.Single(trigger => trigger.Id == "damage-benefit").Effects.Single().MiaolueDiscardOnly &&
            !content.Skills[MobileSkill].Program!.Triggers.Single(trigger => trigger.Id == "damage-benefit").Effects.Single().MiaolueDiscardOnly,
            "Both editions are distinct roster entries and share an operation with different source scopes.");
        var game = Start(content, Peak);
        var opening = game.CreateSnapshot(0).Players[0];
        Require(opening.MaxHp == 3 && opening.Hand.Count(card => card.Kind == CardKind.MantianGuohai) == 2 &&
            content.Generals[Peak].SkillIds.SequenceEqual([PeakSkill, "mobile:shi-yingjia"]),
            "Peak Dong Zhao shares the two opening entities and the registered Yingjia.");

        var noDiscard = Cold(game, content);
        Benefit(noDiscard, PeakSkill);
        Require(Choices(noDiscard).SequenceEqual(["draw"]),
            "With only deck wisdom, the Peak benefit offers the regular two-card draw.");
        noDiscard = Cold(noDiscard, content);
        Choose(noDiscard, "draw");
        Require(noDiscard.CardMovements.Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0) && m.Reason.Value == DrawReason) == 2 &&
            !noDiscard.CardMovements.Any(m => m.Reason.Value == GainReason),
            "The normal two-card benefit still draws two physical cards.");

        var spent = opening.Hand.Single(card => card.Kind == CardKind.DrawTwo);
        var use = game.GetHumanLegalActions().Single(action => action.CardId == spent.Id && action.ConversionSource is null);
        Accept(game, new PlayCardCommand(0, spent.Id, use.TargetSeats, game.Revision, Prompt(game)!.PromptId, use.PlayedCardKind, use.TargetCardId));
        ReachOwner(game, prompt => prompt.Kind == DecisionKind.PlayCard);
        Benefit(game, PeakSkill);
        Require(Choices(game).SequenceEqual(["draw", CardKind.DrawTwo.ToString()]),
            "Peak Miaolue only offers the real discarded DrawTwo and excludes Dismantlement in the deck.");
        game = Cold(game, content);
        Choose(game, CardKind.DrawTwo.ToString());
        Require(game.CardMovements.Single(m => m.Reason.Value == GainReason) is
                { CardId: var claimed, From: { Zone: CardZoneKind.DiscardPile }, To: { Zone: CardZoneKind.Hand, OwnerSeat: 0 } } && claimed == spent.Id &&
            game.CreateSnapshot(0).Players[0].Hand.Any(card => card.Id == spent.Id),
            "Accepting the Peak choice gains the actual discarded entity through the shared handler.");
        _ = Cold(game, content);

        var mobile = Start(content, Mobile);
        Benefit(mobile, MobileSkill);
        Require(Choices(mobile).Contains(CardKind.Dismantlement.ToString()),
            "Mobile Miaolue retains its draw-pile option for the same pool.");
        Choose(mobile, CardKind.Dismantlement.ToString());
        Require(mobile.CardMovements.Single(m => m.Reason.Value == GainReason) is
            { From: { Zone: CardZoneKind.DrawPile }, To: { Zone: CardZoneKind.Hand, OwnerSeat: 0 } },
            "Mobile Miaolue still takes the chosen wisdom from the draw pile.");
    }

    private static void Benefit(GameEngine game, string skill)
    {
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Prompt(game)!.PromptId));
        ReachOwner(game, prompt => prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(IsActivation));
        AnswerOwner(game, Prompt(game)!.Choices.Single(IsActivation));
        ReachOwner(game, prompt => prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice => Branch(choice) == "draw"));
        Require(game.CreateSnapshot(0).Players[0].Hp == 2, "The real opponent's Slash inflicted one damage.");
    }

    private static bool IsActivation(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action") == "activate";
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static IEnumerable<string?> Choices(GameEngine game) => Prompt(game)!.Choices.Select(Branch);
    private static PendingDecision? Prompt(GameEngine game) => game.CreateSnapshot(0).PendingDecision;
    private static void Choose(GameEngine game, string branch) => AnswerOwner(game, Prompt(game)!.Choices.Single(choice => Branch(choice) == branch));
    private static void AnswerOwner(GameEngine game, PromptChoice choice) =>
        Accept(game, new AnswerPromptCommand(0, Prompt(game)!.PromptId, choice.Id, game.Revision));

    private static void ReachOwner(GameEngine game, Func<PendingDecision, bool> predicate)
    {
        for (var step = 0; step < 100; step++)
        {
            if (Prompt(game) is { PlayerSeat: 0 } prompt)
            {
                Require(predicate(prompt), $"Unexpected human prompt in the Miaolue encounter: {prompt.Prompt}.");
                return;
            }
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The Miaolue encounter did not reach its expected human boundary.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the original physical movement and all decision views.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content, string hero)
    {
        var setup = new ShanheBattleSetup(316, 1, "peak-miaolue", hero, 3, 0, 0, 0, 0, [],
            [new(CardKind.DrawTwo, Suit.Heart, 7)], [],
            [new(Rival, Hp: 4) { StartingHand = [new(CardKind.Slash, Suit.Club, 9)] }], [], new string('d', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false, AiPolicyVersion = 2, MaxTurns = 5
        }, content);
        Accept(game, new StartGameCommand());
        ReachOwner(game, prompt => prompt.Kind == DecisionKind.PlayCard);
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-peak-dong-zhao-miaolue", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Peak, Mobile);
            builder.AddGeneral(new(Rival, "实战用杀者", "supporter", "standard:none", "shu", 4));
            builder.AddDeck(new(Deck, "固定的牌堆智囊", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dismantlement", Suit.Spade, 3), 20).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "势董昭妙略回归", 2, 2,
                new Dictionary<string, int>(), Deck, GeneralPoolIds: [Peak, Mobile, Rival], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
