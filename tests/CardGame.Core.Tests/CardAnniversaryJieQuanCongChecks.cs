using System.Reflection;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieQuanCongChecks
{
    private const string General = "card:anniversary-jie-quan-cong", Skill = "card:anniversary-jie-yaoming";
    private const string Mobile = "boundary:quan-cong-mobile", MobileSkill = "boundary:yaoming-mobile";
    private const string Deck = "fixture:jie-quan-cong-deck", Mode = "identity:classic-fixture-jie-quan-cong";
    private const string Witness = "fixture:yaoming-order-witness", WitnessDraw = "skill-program." + Witness + ".Draw";
    private const string SkillDraw = "skill-program." + Skill + ".Draw";
    private const string Discard = "discard", Draw = "draw", Exchange = "exchange";
    private const int Owner = 0, First = 1, Middle = 2, Last = 3;
    private static readonly string[] Generals = [General, "fixture:jie-quan-cong-first", "fixture:jie-quan-cong-middle", "fixture:jie-quan-cong-last"];

    public static void YaomingOptionsSettleOncePerActualTurnCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(pool.Contains(General) && pool.Contains(Mobile) &&
                classic.Generals[General] is { CharacterId: "character:quan-cong", BaseHp: 4, FactionId: "wu" } edition &&
                edition.SkillIds.SequenceEqual([Skill]) && classic.Generals[Mobile].SkillIds.SequenceEqual([MobileSkill]),
            "The Anniversary and mobile Quan Cong editions have separate skill identities in the classic pool.");

        var stock = Enumerable.Range(0, 64).Select(i => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, i % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var ownerHand = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var crossbow = ownerHand[0];
        var slash = ownerHand[1];
        var duel = ownerHand[2];
        var secondSlash = ownerHand[3];
        var lastDuel = ownerHand[4];
        var exchangeHand = ownerHand[5];
        var incomingSlash = View(probe, First).Hand[0].Id;
        var duelResponse = View(probe, First).Hand[1].Id;
        stock[crossbow - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[duel - 1] = new("standard:duel", Suit.Club, 8);
        stock[secondSlash - 1] = new("standard:slash", Suit.Spade, 9);
        stock[lastDuel - 1] = new("standard:duel", Suit.Club, 10);
        stock[incomingSlash - 1] = new("standard:slash", Suit.Spade, 11);
        stock[duelResponse - 1] = new("standard:slash", Suit.Club, 12);

        var (game, registry) = Start(stock);
        var turn = game.State.TurnNumber;
        Play(game, Owner, crossbow, LegalActionKind.Equip);
        Require(IsPlay(NextPrompt(game), Owner) && View(game, Owner).Equipment.Any(card => card.Id == crossbow),
            "The original Crossbow permits two Slash uses in the same actual Play phase.");

        ApplyNativeDamage(game, Owner, slash, LegalActionKind.Slash, First);
        OpenOptions(game, [Discard, Draw, Exchange]);
        var skipped = Cold(game, registry);
        Answer(skipped, choice => Action(choice) == "skip");
        Require(IsPlay(NextPrompt(skipped), Owner) && !Facts<ProgramBindingStartedEvent>(skipped).Any(fact => fact.SkillId == Skill),
            "Skipping the group passes all siblings for this damage without opening or consuming a branch.");
        ApplyNativeDamage(skipped, Owner, duel, LegalActionKind.Duel, Middle);
        OpenOptions(skipped, [Discard, Draw, Exchange]);
        AssertSame(skipped, GameReplay.Replay(skipped.CreateCheckpoint().Options, skipped.AcceptedCommands, registry));
        var aiProbe = Cold(skipped, registry);
        var aiOffer = NextPrompt(aiProbe);
        var brains = (Dictionary<int, SimpleAiBrain>)FixtureRuntimeAccess.Engine.GetField(
            "_aiBrains", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(aiProbe)!;
        brains.Add(Owner, new SimpleAiBrain(Owner, aiProbe.Seed, aiProbe.CreateCheckpoint().Options.AiPolicyVersion));
        var aiChoice = aiProbe.GetRuntimeModule<CardGame.Core.EngineOwners.CoreGameEngineProgramLifecycleRuntime>()
            .SelectAiProgramActivation(aiOffer);
        Require(aiOffer.Choices.Any(choice => choice.Id == aiChoice.Id),
            "The AI can evaluate and choose from the actual fresh after-damage options.");

        ChooseTarget(game, Discard, Middle);
        var foreignHand = View(game, Middle).Hand.Select(card => card.Id).ToHashSet();
        var beforeDiscard = game.CardMovements.Count;
        var foreignCard = NextPrompt(game);
        Require(foreignCard.PlayerSeat == Owner && foreignCard.Choices.All(choice => choice.Cards.Count == 0) &&
                !(game.CreateSnapshot(Owner).PrivateRevealedCards ?? []).Any(card => foreignHand.Contains(card.Id)),
            "The owner may choose one of the other character's Hand cards without seeing faces or entity identifiers.");
        game = Cold(game, registry);
        Answer(game, choice => Action(choice) == "select-and-move-owned-card");
        Require(IsPlay(NextPrompt(game), Owner) && game.CardMovements.Skip(beforeDiscard).Count(move =>
                move.From == CardLocation.Hand(Middle) && move.To == CardLocation.DiscardPile && foreignHand.Contains(move.CardId)) == 1,
            "The first option discards precisely one physical card from the chosen character's Hand.");
        AssertDamage(game, slash, Owner, First);

        ApplyNativeDamage(game, Owner, duel, LegalActionKind.Duel, Middle);
        OpenOptions(game, [Draw, Exchange]);
        Require(View(game, Last).Hand.Count > View(game, Owner).Hand.Count,
            "The chosen draw target has more Hand cards than the skill owner.");
        var beforeDraw = game.CardMovements.Count;
        ChooseTarget(game, Draw, Last);
        Require(IsPlay(NextPrompt(game), Owner) && DrawsSince(game, beforeDraw, Last).Length == 1,
            "The second option gives the other character one real draw and keeps its quota separate from discard.");
        AssertDamage(game, duel, Owner, Middle);

        ApplyNativeDamage(game, Owner, secondSlash, LegalActionKind.Slash, Last);
        OpenOptions(game, [Exchange]);
        var other = Cold(game, registry);
        ChooseTarget(other, Exchange, Last);
        var otherPrompt = NextPrompt(other);
        Require(otherPrompt.PlayerSeat == Last && otherPrompt.IsPrivate && other.CreateSnapshot(Owner).PendingDecision is null,
            "An exchange target other than the owner chooses their own cards in a private prompt.");
        var otherCard = View(other, Last).Hand[0].Id;
        var beforeOther = other.CardMovements.Count;
        PayExchange(other, [otherCard]);
        Require(IsPlay(NextPrompt(other), Owner) && DrawsSince(other, beforeOther, Last) is
                [{ Reason.Value: SkillDraw }, { Reason.Value: WitnessDraw }] &&
                other.CardMovements.Skip(beforeOther).Count(move => move.From == CardLocation.Hand(Last) &&
                    move.To == CardLocation.DiscardPile && move.CardId == otherCard) == 1,
            "One external payment grants one exchange draw before the unrelated lower-priority damage trigger draws one.");

        ChooseTarget(game, Exchange, Owner);
        var exchangePrompt = NextPrompt(game);
        Require(exchangePrompt.PlayerSeat == Owner && exchangePrompt.IsPrivate &&
                Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The chosen character sees their own private discard choices, including when they are the skill owner.");
        var zero = Cold(game, registry);
        var beforeZero = zero.CardMovements.Count;
        Answer(zero, choice => Action(choice) == "finish-owned-cards");
        Require(IsPlay(NextPrompt(zero), Owner) && DrawsSince(zero, beforeZero, Owner).Length == 0 &&
                DrawsSince(zero, beforeZero, Last) is [{ Reason.Value: WitnessDraw }] &&
                zero.CardMovements.Skip(beforeZero).All(move => move.From.OwnerSeat != Owner || move.To != CardLocation.DiscardPile),
            "Discarding zero cards closes the chosen option without payment or reward, then resolves the unrelated candidate.");

        game = Cold(game, registry);
        var beforeExchange = game.CardMovements.Count;
        PayExchange(game, [exchangeHand, crossbow]);
        Require(IsPlay(NextPrompt(game), Owner), "The third option returns to the original Play phase after its two child actions.");
        var payments = game.CardMovements.Skip(beforeExchange).Where(move => move.To == CardLocation.DiscardPile &&
            (move.CardId == exchangeHand || move.CardId == crossbow)).ToArray();
        var replacement = DrawsSince(game, beforeExchange, Owner);
        Require(payments.Length == 2 &&
                payments.Single(move => move.CardId == exchangeHand).From == CardLocation.Hand(Owner) &&
                payments.Single(move => move.CardId == crossbow).From == CardLocation.Equipment(Owner) &&
                replacement.Length == 2 && replacement.Select(move => move.CardId).Distinct().Count() == 2 &&
                replacement[0].Sequence > payments.Max(move => move.Sequence) &&
                DrawsSince(game, beforeExchange, Last) is [{ Reason.Value: WitnessDraw } witness] &&
                witness.Sequence > replacement[^1].Sequence,
            "The selected later branch pays two entities, draws the actual paid count and resumes the following unrelated trigger.");
        AssertDamage(game, secondSlash, Owner, Last);

        Play(game, Owner, lastDuel, LegalActionKind.Duel, First);
        Require(NextPrompt(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: First },
            "The fourth attack can return real damage to the owner through the other character's Duel response.");
        Answer(game, choice => choice.Cards.SequenceEqual([duelResponse]));
        if (NextPrompt(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner })
            Answer(game, choice => choice.Cards.Count == 0);
        Require(IsPlay(NextPrompt(game), Owner) && game.State.TurnNumber == turn,
            "Taking damage in the same actual turn shares the three options already paid on dealt damage.");
        AssertDamage(game, lastDuel, First, Owner);

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, First));
        Require(game.State.TurnNumber > turn, "A different actual turn opens before the owner takes damage.");
        ApplyNativeDamage(game, First, incomingSlash, LegalActionKind.Slash, Owner);
        OpenOptions(game, [Discard, Draw, Exchange]);
        var freshDraw = game.CardMovements.Count;
        ChooseTarget(game, Draw, Last);
        Require(IsPlay(NextPrompt(game), First) && DrawsSince(game, freshDraw, Last).Length == 1,
            "Received native damage also opens Yaoming and lets the freshly reset draw option settle.");
        AssertDamage(game, incomingSlash, First, Owner);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void OpenOptions(GameEngine game, string[] expected)
    {
        var prompt = NextPrompt(game);
        var choices = prompt.Choices.Where(choice => Action(choice) == "activate")
            .Select(choice => choice.Parameters.GetValueOrDefault("binding-id")).ToHashSet(StringComparer.Ordinal);
        Require(prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Skill && choices.SetEquals(expected),
            $"Yaoming prompt {prompt.Kind}/{prompt.SkillPrompt?.SkillId} offered [{string.Join(", ", choices)}]; expected [{string.Join(", ", expected)}].");
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static void ChooseTarget(GameEngine game, string option, int seat)
    {
        Answer(game, choice => Action(choice) == "activate" && choice.Parameters.GetValueOrDefault("binding-id") == option);
        var targets = NextPrompt(game);
        Require(targets.PlayerSeat == Owner && (option == Exchange || targets.Choices.All(choice => !choice.Targets.Contains(Owner))),
            "The draw and foreign discard menus are limited to other characters.");
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([seat]));
    }

    private static void PayExchange(GameEngine game, int[] cards)
    {
        foreach (var card in cards)
        {
            NextPrompt(game);
            Answer(game, choice => Action(choice) == "select-owned-cards" && choice.Cards.SequenceEqual([card]));
        }
        if (NextPrompt(game).Choices.Any(choice => Action(choice) == "finish-owned-cards"))
            Answer(game, choice => Action(choice) == "finish-owned-cards");
    }

    private static void ApplyNativeDamage(GameEngine game, int actor, int card, LegalActionKind kind, int target)
    {
        Play(game, actor, card, kind, target);
        while (NextPrompt(game) is { Kind: DecisionKind.RespondDodge or DecisionKind.RespondSlash } response)
        {
            Require(response.PlayerSeat == target, "Only the damage target may respond in the unopposed Slash or Duel fixture.");
            Answer(game, choice => choice.Cards.Count == 0);
        }
    }

    private static void Play(GameEngine game, int actor, int card, LegalActionKind kind, int? target = null)
    {
        var action = game.GetLegalActions(actor).Single(entry => entry.Kind == kind && entry.CardId == card &&
            (target is null || entry.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void AssertDamage(GameEngine game, int card, int actor, int target)
    {
        var use = Facts<CardUseFinishedEvent>(game).Single(entry => entry.CardId == card);
        Require(Facts<DamageAppliedEvent>(game).Single(entry => entry.SourceCardUseResolutionId == use.ResolutionId)
                is { Amount: 1 } damage && damage.SourceSeat == actor && damage.TargetSeat == target,
            "The trigger is associated with the original actual card damage, with its native source and target preserved.");
    }

    private static CardMovementRecord[] DrawsSince(GameEngine game, int start, int seat) => game.CardMovements.Skip(start)
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat)).ToArray();
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static PendingDecision NextPrompt(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine restored) => Require(
        game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, 4)
            .All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Restoring or replaying the accepted commands preserves physical movements and all seat projections.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Middle, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 5 }, registry);
        Accept(game, new StartGameCommand());
        while (NextPrompt(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(IsPlay(P(game)!, Owner), "The fixture starts with the printed Anniversary general in its normal Play phase.");
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-quan-cong", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            var witness = SkillProgramCatalog.LoadCurrent(
                """
                {"skills":[{"id":"fixture:yaoming-order-witness","revision":1,"triggers":[
                  {"id":"after-group","window":"afterDamageApplied","subject":"owner","damageOccurrence":"perDamage",
                   "priority":-10,"optional":false,"effects":[{"op":"draw","target":"owner","amount":1}]}]}]}
                """,
                """
                {"schemaVersion":3,"skills":{"fixture:yaoming-order-witness":{"name":"选择组后续","description":"受到伤害后摸一张牌。"}}}
                """);
            var witnessPresentation = witness.Presentations[Witness];
            builder.AddSkill(new(Witness, witnessPresentation.Name, witnessPresentation.Description)
                { Program = witness.Programs[Witness], ProgramPresentation = witnessPresentation });
            foreach (var seat in new[] { First, Middle, Last })
            {
                var peer = Generals[seat];
                builder.AddGeneral(new(peer, peer, "", seat == Last ? Witness : "standard:none", "wu", 4));
            }
            builder.AddDeck(new(Deck, "邀名测试牌堆", 8, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "邀名测试", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
