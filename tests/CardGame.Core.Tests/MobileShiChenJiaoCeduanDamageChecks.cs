using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiChenJiaoCeduanDamageChecks
{
    private const string Hero = "mobile:shi-chen-jiao", Ceduan = "mobile:shi-ceduan";
    private const string DamageChild = "fixture:ceduan-independent-damage";
    private const string Mode = "identity:ceduan-native-damage", Deck = "fixture:ceduan-native-damage";
    private const string Reward = "skill-program.mobile:shi-ceduan.take";
    private const int Owner = 0, Defender = 1;
    private static readonly string[] Generals = [Hero, "fixture:ceduan-defender", "fixture:ceduan-peer-2", "fixture:ceduan-peer-3"];

    internal static void CeduanRewardsOnlyDamageFromItsOriginalSlashCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        var play = Next(game);
        Require(play is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "Chen Jiao starts his actual Play phase.");
        Accept(game, new UseProgramSkillCommand(Owner, Ceduan, "ceduan-use", [], [Defender], game.Revision, play.PromptId));
        var prompt = Next(game);
        var start = Facts<ChenJiaoCeDuanStartedEvent>(game).Single();
        for (var index = 0; index < start.HolderCount; index++)
        {
            Require(prompt.SkillPrompt?.SkillId == Ceduan && prompt.Choices.All(choice => Branch(choice) == "show"),
                "Each participating holder chooses one physical hand card for real Ceduan.");
            Answer(game, choice => Branch(choice) == "show");
            prompt = Next(game);
        }

        var defense = prompt;
        var issued = Facts<ChenJiaoCeDuanUseIssuedEvent>(game).Single();
        var shown = Facts<ChenJiaoCeDuanShownEvent>(game).Where(fact => fact.FrameId == start.FrameId).ToArray();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId);
        var damage = Facts<DamageAppliedEvent>(game).Single();
        var child = Facts<ProgramBindingStartedEvent>(game).Single(fact => fact.SkillId == DamageChild);
        Require(defense is { PlayerSeat: Defender, Kind: DecisionKind.RespondDodge } &&
            issued is { OwnerSeat: Owner, TargetSeat: Defender } && issued.FrameId == start.FrameId &&
            shown.Length == start.HolderCount && shown.Select(fact => fact.CardId).Distinct().Count() == shown.Length &&
            issued.MaterialCount == shown.Length && use.TargetSeats.SequenceEqual([Defender]) &&
            use.Action is { ActorSeat: Owner, EffectiveKind: CardKind.Slash } &&
            child.Window == SkillProgramTriggerWindow.SlashBeforeResponse && child.FrameId != issued.FrameId &&
            damage is { SourceSeat: Owner, TargetSeat: Defender, Amount: 1, SourceCardUseResolutionId: null } &&
            !Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == use.Id) && RewardDraws(game).Length == 0,
            "The actual Ceduan Slash is still at Dodge after a separate native child applies damage from Chen Jiao to the same defender.");
        var dodge = game.CreateSnapshot(Defender).Players[Defender].Hand.First(card => card.Kind == CardKind.Dodge).Id;
        Require(defense.Choices.Any(choice => choice.Cards.SequenceEqual([dodge])), "The original defender can pay a physical Dodge from hand.");

        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var dodged = GameReplay.Restore(checkpoint, registry);
        Require(P(dodged)?.PromptId == defense.PromptId && Facts<DamageAppliedEvent>(dodged).SequenceEqual([damage]) &&
            dodged.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId).Action?.ActionId == use.Action?.ActionId,
            "Cold replay retains the exact pre-Dodge action and its separately completed damage child.");
        Answer(dodged, choice => choice.Cards.SequenceEqual([dodge]));
        Require(Next(dodged) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } &&
            dodged.CardMovements.Count(move => move.CardId == dodge && move.From == CardLocation.Hand(Defender) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond) == 1 &&
            Facts<DamageAppliedEvent>(dodged).SequenceEqual([damage]) && Finished(dodged, issued.UseId),
            "The paid physical Dodge finishes the original Slash exactly once with no damage belonging to it.");
        var missed = Facts<ChenJiaoCeDuanCompletedEvent>(dodged).Single(fact => fact.FrameId == issued.FrameId);
        Require(missed == new ChenJiaoCeDuanCompletedEvent(issued.FrameId, issued.UseId, false, false) && RewardDraws(dodged).Length == 0,
            $"Ceduan must not reward the dodged original Slash for standalone damage. Damaged {missed.Damaged}, drew {missed.Drew}, physical reward draws {RewardDraws(dodged).Length}.");

        var hit = GameReplay.Restore(checkpoint, registry);
        Answer(hit, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        Require(Next(hit) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } && Finished(hit, issued.UseId) &&
            Facts<DamageAppliedEvent>(hit).Where(fact => fact.SourceCardUseResolutionId == issued.UseId).ToArray() is
                [{ SourceSeat: Owner, TargetSeat: Defender, Amount: 1 }] &&
            Facts<ChenJiaoCeDuanCompletedEvent>(hit).Where(fact => fact.FrameId == issued.FrameId).ToArray() is
                [{ Damaged: true, Drew: true } paid] && paid.UseId == issued.UseId &&
            RewardDraws(hit) is [var drawn] && hit.CreateSnapshot(Owner).Players[Owner].Hand.Any(card => card.Id == drawn.CardId),
            "Letting the same original Slash hit gives Chen Jiao exactly one physical reward draw and returns to that Play.");
    }

    private static bool Finished(GameEngine game, long useId) =>
        Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == useId && fact.CardKind == CardKind.Slash) == 1;

    private static CardMovementRecord[] RewardDraws(GameEngine game) => game.CardMovements
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner) && move.Reason.Value == Reward).ToArray();

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-chen-jiao-ceduan-damage", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{DamageChild}}","revision":1,"triggers":[
                  {"id":"damage-before-dodge","window":"slashBeforeResponse","ownerRelation":"actor","cardKinds":["slash"],
                   "optional":false,"isSkillInvocation":false,"effects":[
                    {"op":"damage","target":"owner","targetRef":{"kind":"eventTarget"},"amount":1}]}]}]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [DamageChild] = new { name = "独立伤害", description = "原杀等待闪之前，对目标造成一点独立伤害。" }
                    }
                }));
            var presentation = catalog.Presentations[DamageChild];
            builder.AddSkill(new(DamageChild, presentation.Name, presentation.Description)
                { Program = catalog.Programs[DamageChild], ProgramPresentation = presentation });
            CharacterFixtureContent.Register(new WithDamageChild(builder), Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "固定梅花闪", InitialHandSize: 3, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "势陈矫策断实际伤害", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WithDamageChild(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], DamageChild] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
