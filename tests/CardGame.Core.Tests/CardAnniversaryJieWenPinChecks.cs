using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieWenPinChecks
{
    private const string Edition = "card:anniversary-jie-wen-pin", Skill = "card:anniversary-jie-zhenwei";
    private const string Original = "ol:wen-pin", OriginalSkill = "ol:zhenwei";
    private const string Deck = "fixture:jie-wen-pin-deck", Mode = "identity:classic-fixture-jie-wen-pin";
    private const int Actor = 0, Target = 1, Neighbor = 2, Protector = 3;
    private const string CostReason = "skill-program.sole-target-protection.cost";
    private const string DrawReason = "skill-program.sole-target-protection.draw";
    private static readonly string[] Peers = ["fixture:jie-wen-pin-actor", "fixture:jie-wen-pin-target", "fixture:jie-wen-pin-neighbor"];

    public static void EqualHpProtectionSettlesNativeBranchesCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var generalPool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(generalPool.Contains(Edition) && generalPool.Contains(Original) &&
                classic.Generals[Edition] is { CharacterId: "character:wen-pin", FactionId: "wei", BaseHp: 5 } edition &&
                edition.SkillIds.SequenceEqual([Skill]) && classic.Generals[Original].SkillIds.SequenceEqual([OriginalSkill]),
            "Anniversary and OL Wen Pin are independently selectable and have distinct Zhenwei bindings.");

        var stock = Enumerable.Range(0, 48).Select(i => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, i % 13 + 1)).ToArray();
        var (probe, _) = Start(Edition, targetHp: 5, stock);
        var slash = View(probe, Actor).Hand[0].Id;
        var drawTwo = View(probe, Actor).Hand[1].Id;
        var cost = View(probe, Protector).Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[drawTwo - 1] = new("standard:draw_two", Suit.Club, 8);

        var (game, registry) = Start(Edition, targetHp: 5, stock);
        var turn = game.State.TurnNumber;
        Require(View(game, Actor).Hp < View(game, Protector).Hp && View(game, Target).Hp == View(game, Protector).Hp,
            $"The actor must have lower HP and the separate Slash target must match the protector. Seats: {DescribeSeats(game)}.");

        var hand = View(game, Actor).Hand.Count;
        Play(game, drawTwo, LegalActionKind.DrawTwo);
        Require(NextPrompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor } &&
                View(game, Actor).Hand.Count == hand + 1 && !Facts<SoleTargetProtectionPaidEvent>(game).Any(),
            "The actor's own black Draw Two resolves normally when the source and sole target are the same other seat.");

        Play(game, slash, LegalActionKind.Slash);
        var offer = NextPrompt(game);
        Require(offer.PlayerSeat == Protector && offer.SkillPrompt?.SkillId == Skill &&
                offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            "The genuine distinct other target at equal current HP offers anniversary Zhenwei.");
        Activate(game);
        Require(NextPrompt(game).Choices.Any(choice => Branch(choice) == "cost" && choice.Cards.SequenceEqual([cost])) &&
                !Facts<SoleTargetProtectionPaidEvent>(game).Any(),
            "Activating only opens the compulsory physical discard before either effect branch.");
        Answer(game, choice => Branch(choice) == "cost" && choice.Cards.SequenceEqual([cost]));
        Require(NextPrompt(game).Choices.Select(Branch).ToHashSet().SetEquals(["substitute", "quarantine"]),
            "Both legal branches are available after the physical cost settles.");
        var paid = Facts<SoleTargetProtectionPaidEvent>(game).Single().Receipt;
        Require(paid is { ActorSeat: Actor, ProtectedSeat: Target, ProtectedHp: 5, OwnerHp: 5 } &&
                paid.Source is { SkillId: Skill, OwnerSeat: Protector } && paid.Cost?.CardId == cost &&
                game.CardMovements.Count(m => m.CardId == cost && m.From == CardLocation.Hand(Protector) &&
                    m.To == CardLocation.DiscardPile && m.Reason.Value == CostReason) == 1,
            "The frozen equal-HP receipt owns one physical discard by the protector.");

        var substitute = Cold(game, registry);
        Answer(substitute, choice => Branch(choice) == "substitute");
        Require(NextPrompt(substitute) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Protector },
            "The same Slash now asks the protector to respond.");
        var replaced = Facts<SoleTargetReplacedEvent>(substitute).Single();
        Require(replaced.CardUseFrameId == paid.CardUseFrameId && replaced.ActionId == paid.ActionId && replaced.Source == paid.Source &&
                replaced.BeforeTargets.SequenceEqual([Target]) && replaced.AfterTargets.SequenceEqual([Protector]) &&
                substitute.CardMovements.Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(Protector) &&
                    m.Reason.Value == DrawReason) == 1,
            "Drawing once precedes replacing the exact original Slash target.");
        Answer(substitute, choice => choice.Cards.Count == 0);
        Require(NextPrompt(substitute) is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor } &&
                Facts<DamageAppliedEvent>(substitute).Single() is { SourceSeat: Actor, TargetSeat: Protector, Amount: 1 } wound &&
                wound.SourceCardUseResolutionId == paid.CardUseFrameId && View(substitute, Target).Hp == 5 &&
                Facts<CardUseFinishedEvent>(substitute).Count(use => use.ResolutionId == paid.CardUseFrameId && use.CardId == slash) == 1,
            "The original user and exact use deal damage once to the replacement, and the protected target retains their HP.");
        AssertReplay(substitute, registry);

        var quarantine = Cold(game, registry);
        Answer(quarantine, choice => Branch(choice) == "quarantine");
        Require(NextPrompt(quarantine) is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor } &&
                !Facts<DamageAppliedEvent>(quarantine).Any() && !Facts<SoleTargetQuarantineSettledEvent>(quarantine).Any() &&
                !View(quarantine, Actor).Hand.Any(card => card.Id == slash),
            "Quarantine prevents the Slash and keeps the original entity unavailable during the rest of Play.");
        var isolated = Facts<SoleTargetQuarantineIssuedEvent>(quarantine).Single().Receipt;
        Require(isolated.CardUseFrameId == paid.CardUseFrameId && isolated.ActionId == paid.ActionId &&
                isolated.Materials.Select(material => material.CardId).SequenceEqual([slash]) &&
                quarantine.CardMovements.Count(m => m.CardId == slash && m.From == CardLocation.Processing &&
                    m.To == CardLocation.OutsideGame && m.Reason.Value == "skill-program.sole-target-protection.quarantine") == 1,
            "The original physical Slash, tied to its actual use, is isolated once.");
        quarantine = Cold(quarantine, registry);
        Accept(quarantine, new EndPlayPhaseCommand(Actor, quarantine.Revision, P(quarantine)!.PromptId));
        Reach(quarantine, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target });
        var returned = Facts<SoleTargetQuarantineSettledEvent>(quarantine).Single();
        Require(returned is { ActorSeat: Actor, ActualTurnOwnerSeat: Actor, GameEnded: false } &&
                returned.ActualTurnNumber == turn && returned.CardUseFrameId == paid.CardUseFrameId && returned.ActionId == paid.ActionId &&
                returned.Destination == CardLocation.Hand(Actor) && returned.CardIds.SequenceEqual([slash]) &&
                View(quarantine, Actor).Hand.Count(card => card.Id == slash) == 1 &&
                quarantine.CardMovements.Count(m => m.CardId == slash && m.From == CardLocation.OutsideGame &&
                    m.To == CardLocation.Hand(Actor) && m.Reason.Value == "skill-program.sole-target-protection.return") == 1,
            "Only the actual end of the originating turn returns the exact physical Slash to its user once.");
        AssertReplay(quarantine, registry);

        var (legacy, _) = Start(Original, targetHp: 4, stock);
        Require(View(legacy, Target).Hp == View(legacy, Protector).Hp,
            $"The OL fixture must start at equal target and protector HP. Seats: {DescribeSeats(legacy)}.");
        Play(legacy, slash, LegalActionKind.Slash);
        Require(NextPrompt(legacy) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Target } &&
                !Facts<SoleTargetProtectionPaidEvent>(legacy).Any(),
            "Existing OL Zhenwei still requires a strictly lower-HP target.");
    }

    private static void Play(GameEngine game, int card, LegalActionKind kind)
    {
        var action = game.GetLegalActions(Actor).Single(entry => entry.CardId == card && entry.Kind == kind &&
            (kind != LegalActionKind.Slash || entry.TargetSeats.SequenceEqual([Target])));
        Accept(game, new PlayCardCommand(Actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static PendingDecision NextPrompt(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static string DescribeSeats(GameEngine game) => string.Join(", ", Enumerable.Range(0, game.PlayerCount)
        .Select(seat => View(game, seat)).Select(player => $"{player.Seat}/{player.GeneralId}/{player.Role}: {player.Hp}/{player.MaxHp}"));
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var loaded = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, loaded);
        return loaded;
    }

    private static void AssertReplay(GameEngine game, ContentRegistry registry) => AssertSame(game,
        GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Cold restore and accepted-command replay preserve exact movements and all seat views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string edition, int targetHp, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [.. Peers, edition];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(edition, generals, targetHp, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Actor,
            HumanSeats = [Actor, Target, Neighbor, Protector], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4 }, registry);
        Accept(game, new StartGameCommand());
        while (NextPrompt(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor }, "The deterministic fixture begins in the actor's Play phase.");
        Require(generals.Select((id, seat) => View(game, seat).GeneralId == id).All(isMatch => isMatch),
            $"The selected fixture and real-edition generals must occupy their assigned seats. Seats: {DescribeSeats(game)}.");
        return (game, registry);
    }

    private sealed class Fixture(string edition, string[] generals, int targetHp, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-wen-pin", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, edition);
            for (var seat = 0; seat < Peers.Length; seat++)
                builder.AddGeneral(new(Peers[seat], Peers[seat], "", "standard:none", "qun", seat == Target ? targetHp : 3));
            builder.AddDeck(new(Deck, "镇卫回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "镇卫回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
