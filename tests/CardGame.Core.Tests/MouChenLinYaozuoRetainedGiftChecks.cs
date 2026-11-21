using System.Reflection;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouChenLinYaozuoRetainedGiftChecks
{
    private const string WeiYan = "happy:shen-wei-yan", ChenLin = "mou:chen-lin";
    private const string Gujing = "happy:gujing", Ezhi = "happy:ezhi", Yaozuo = "mou:yaozuo";
    private const string Mode = "identity:mou-yaozuo-retained-gift", Deck = "fixture:mou-yaozuo-retained-gift-deck";
    private const int RetainingDonor = 0, Owner = 1, PayingDonor = 2, DecliningDonor = 3;
    private static readonly string[] Generals = [WeiYan, ChenLin, "fixture:yaozuo-paying", "fixture:yaozuo-declining"];

    internal static void RetainedFirstContributionDoesNotWinOriginalInvitationCold()
    {
        var cards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:bagua", Suit.Heart, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(cards)));
        var ordinary = Player(probe, PayingDonor).Hand[0].Id;
        cards[ordinary - 1] = new("standard:dodge", Suit.Heart, 2);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(cards));
        var game = Start(content);

        var bone = Player(game, RetainingDonor).Hand.First().Id;
        Accept(game, new UseProgramSkillCommand(RetainingDonor, Gujing, "bone-path", [], [Owner], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { "card:" + bone, "slot:Armor", "abolish:" + bone, "finish" })
        {
            Reach(game, prompt => prompt is { PlayerSeat: RetainingDonor, SkillPrompt.SkillId: Gujing });
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Reach(game, prompt => IsPlay(prompt, RetainingDonor));
        var abolition = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        var armor = Player(game, RetainingDonor).Hand.First(card => card.Kind == CardKind.BaguaFormation).Id;
        Require(armor != bone && abolition is { Holder: Owner, Slot: EquipmentSlot.Armor } &&
            Player(game, Owner).EquipmentSlotCapacities![EquipmentSlot.Armor] == 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.From == CardLocation.Equipment(Owner) &&
                move.To == CardLocation.DiscardPile && move.Sequence == abolition.After),
            "Paid Gujing abolishes Chen Lin's actual Armor slot and the issuer still holds a different printed Armor.");

        Accept(game, new EndPlayPhaseCommand(RetainingDonor, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Owner) || prompt is { PlayerSeat: RetainingDonor, SkillPrompt.SkillId: Ezhi });
        if (P(game)!.SkillPrompt?.SkillId == Ezhi)
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        Reach(game, prompt => IsPlay(prompt, Owner));
        Accept(game, new UseProgramSkillCommand(Owner, Yaozuo, "invite-authors", [], [], game.Revision, P(game)!.PromptId));

        var started = Facts<MouChenLinInvitationStartedEvent>(game).Single();
        var first = View(game, RetainingDonor);
        var second = View(game, PayingDonor);
        var third = View(game, DecliningDonor);
        Require(started.Source.OwnerSeat == Owner && started.Phase.ActorSeat == Owner && started.Phase.TurnNumber == game.State.TurnNumber &&
            first is { IsPrivate: true, PlayerSeat: RetainingDonor } && first.ParticipantFrameId == started.FrameId &&
            second is { IsPrivate: true, PlayerSeat: PayingDonor } && second.ParticipantFrameId == started.FrameId &&
            third is { IsPrivate: true, PlayerSeat: DecliningDonor } && third.ParticipantFrameId == started.FrameId &&
            first.PromptId == started.PromptId && second.PromptId == started.PromptId && third.PromptId == started.PromptId &&
            first.ValidCardIds.Contains(armor) && !second.ValidCardIds.Contains(armor) && second.ValidCardIds.Contains(ordinary) &&
            Player(game, PayingDonor).Hand.Any(card => card.Id == ordinary && card.Kind == CardKind.Dodge),
            "The original actual Play invitation privately offers its first donor's Armor and second donor's ordinary physical Basic card.");

        var beforeArmor = game.CardMovements.Where(move => move.CardId == armor).ToArray();
        var checkpoint = GameCheckpointJson.Serialize(game.CreateCheckpoint());
        var control = GameReplay.Restore(GameCheckpointJson.Deserialize(checkpoint), content);
        Respond(control, RetainingDonor, "decline");
        FinishInvitation(control, started, ordinary);

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(checkpoint), content);
        Respond(game, RetainingDonor, "give", armor);
        var invitation = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == started.FrameId);
        Require(invitation.MouChenLinInvitation is { Stage: MouChenLinInvitationStage.Racing, FirstGiver: null, Gifts.Count: 0 } receipt &&
            receipt.Answered.SequenceEqual([RetainingDonor]) && invitation.HappyWeiYanRetainedGains is [var retained] &&
            retained.ProducerFrameId == started.FrameId && retained.Plan.IssueFrameId == abolition.FrameId && retained.Plan.CardId == armor &&
            retained.Plan.From == CardLocation.Hand(RetainingDonor) && retained.Plan.RequestedTo == CardLocation.Hand(Owner) &&
            retained.Plan.ActualTo == retained.Plan.From && game.CardMovements.Where(move => move.CardId == armor).SequenceEqual(beforeArmor) &&
            Player(game, RetainingDonor).Hand.Any(card => card.Id == armor) && Exemptions(game).ActiveRelations(Yaozuo, Owner).Count == 0 &&
            View(game, PayingDonor)?.PromptId == started.PromptId && View(game, PayingDonor)?.ParticipantFrameId == started.FrameId,
            "The first accepted attempt retains the Armor at its source without movement or invitation benefits and leaves the original race open.");

        var views = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(views) &&
            game.CardMovements.Where(move => move.CardId == armor).SequenceEqual(beforeArmor),
            "Cold replay preserves the paid Gujing retention and outstanding original participant views.");
        FinishInvitation(game, started, ordinary);
    }

    private static void FinishInvitation(GameEngine game, MouChenLinInvitationStartedEvent started, int ordinary)
    {
        Respond(game, PayingDonor, "give", ordinary);
        Reach(game, prompt => View(game, DecliningDonor)?.ParticipantFrameId == started.FrameId);
        Respond(game, DecliningDonor, "decline");
        Reach(game, prompt => prompt is { PlayerSeat: PayingDonor, SkillPrompt.SkillId: Yaozuo } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "author-target"));

        var gift = Facts<MouChenLinGiftPaidEvent>(game).Single();
        var firstGift = Facts<MouChenLinFirstGiftEvent>(game).Single();
        var closed = Facts<MouChenLinInvitationClosedEvent>(game).Single();
        var movement = game.CardMovements.Single(move => move.Sequence == gift.Sequence);
        var grant = Exemptions(game).ActiveRelations(Yaozuo, Owner).Single();
        Require(gift.FrameId == started.FrameId && gift.Giver == PayingDonor && gift.CardId == ordinary &&
            gift.From == CardLocation.Hand(PayingDonor) && movement.CardId == ordinary && movement.From == gift.From &&
            movement.To == CardLocation.Hand(Owner) && Player(game, Owner).Hand.Any(card => card.Id == ordinary) &&
            firstGift == new MouChenLinFirstGiftEvent(started.FrameId, PayingDonor, ordinary, movement.Sequence) &&
            closed == new MouChenLinInvitationClosedEvent(started.FrameId, PayingDonor) &&
            grant.Issue.IssuerFrameId == started.FrameId && grant.Issue.Spec.ExactCardIds!.SequenceEqual([ordinary]) &&
            P(game)!.Choices.SelectMany(choice => choice.Targets).Order().SequenceEqual([RetainingDonor, DecliningDonor]),
            "The later genuine Hand donor alone delivers, gets the original author-target choice, and exempts only its transferred physical entity.");
        Require(Facts<MouChenLinInvitationAnswerEvent>(game).SequenceEqual([
                new(started.FrameId, RetainingDonor, false), new(started.FrameId, PayingDonor, true), new(started.FrameId, DecliningDonor, false)]) &&
            Facts<MouChenLinDamageTicketEvent>(game).Select(ticket => (ticket.FrameId, ticket.Source, ticket.Turn, ticket.Target)).SequenceEqual([
                (started.FrameId, started.Source, started.Phase.TurnNumber, RetainingDonor),
                (started.FrameId, started.Source, started.Phase.TurnNumber, DecliningDonor)]),
            "Original participant answers settle in command order and the two seats that did not hand over a card each retain their damage ticket.");
    }

    private static void Respond(GameEngine game, int seat, string branch, int? card = null)
    {
        var prompt = View(game, seat) ?? throw new InvalidOperationException($"No private Yaozuo invitation for seat {seat}.");
        var choice = prompt.Choices.Single(choice => choice.Parameters.GetValueOrDefault("branch") == branch &&
            choice.Cards.SequenceEqual(card is { } id ? [id] : []));
        Accept(game, new AnswerPromptCommand(seat, prompt.PromptId, choice.Id, game.Revision));
    }

    private static IHandLimitExemptions Exemptions(GameEngine game) => ((ProgramCapabilityRegistry)typeof(GameEngine)
        .GetProperty("ProgramCapabilities", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(game)!).Get<IHandLimitExemptions>();
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat;
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static PendingDecision? View(GameEngine game, int seat) => game.CreateSnapshot(seat).PendingDecision;

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = RetainingDonor, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, prompt => IsPlay(prompt, RetainingDonor));
        return game;
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] cards) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mou-yaozuo-retained-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, ChenLin);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "邀作实体赠牌", InitialHandSize: 4, DrawPerTurn: 0, []) { PhysicalCards = cards });
            builder.AddMode(new(Mode, "邀作原邀请", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
