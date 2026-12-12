using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiYueJinChecks
{
    internal static void HeyuExtra()
    {
        const string zhang = "mobile:ji-zhang-liao";
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        foreach (var role in new[] { Role.Loyalist, Role.Rebel })
        foreach (var drawFirst in new[] { true, false })
        {
            var seats = Seats();
            var partner = Enumerable.Range(1, 3).First(s => View(probe, s).Role == role);
            seats[partner] = zhang;
            var (game, registry) = Opening(stock, seats: seats);
            Require(View(game, 0).Role == Role.Lord && View(game, partner).GeneralId == zhang &&
                View(game, partner).Role == role, "The same Ji Zhang Liao is seated as a loyalist or a rebel.");
            var top = Pile(game);
            var target = Hand(game, 1);
            Play(game, 0, slash, 1);
            Require(Next(game).SkillPrompt?.SkillId == Xianjian, "The first Xianjian offer precedes damage.");
            Activate(game);
            CheckBranches(game, 0, Xianjian);
            Choose(game, drawFirst ? "xianjian-draw" : "xianjian-equip");
            if (drawFirst) Discard();
            Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 },
                "The original option resolves before the response, without an early extra option.");

            var allied = role == Role.Loyalist;
            if (allied)
            {
                var dodged = Cold(game, registry);
                Dodge(dodged, 1, target[1]);
                Finish(dodged, extra: false, avoided: true);
            }
            Answer(game, c => c.Cards.Count == 0);
            if (allied)
            {
                var offer = Next(game);
                Require(View(game, 1).Hp == 3 && View(game, 1).Equipment.Count == 0 &&
                    offer is { PlayerSeat: 0, SkillPrompt.SkillId: Xianjian } &&
                    offer.Choices.Select(c => c.Parameters["program-action"]).Order().SequenceEqual(["activate", "skip"]),
                    "After actual damage, allied Ji Zhang Liao lets Yue Jin accept or decline only the other option.");
                var skipped = Cold(game, registry);
                Skip(skipped);
                Finish(skipped, extra: false, avoided: false);
                game = Cold(game, registry);
                Activate(game);
                if (!drawFirst) Discard();
            }
            Finish(game, extra: allied, avoided: false);

            void Discard()
            {
                PrivateMenu(game, 1, Xianjian);
                Require(Hand(game, 0).Contains(top[0]) && View(game, 1).Equipment.Count == 0,
                    "Drawing and discarding precede any pending placement.");
                Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([target[0]]));
            }

            void Finish(GameEngine branch, bool extra, bool avoided)
            {
                var draw = drawFirst || extra;
                var equip = !drawFirst || extra;
                if (equip)
                {
                    CheckSlots(branch, Xianjian, Enum.GetValues<EquipmentSlot>());
                    ChooseSlot(branch, EquipmentSlot.Weapon);
                }
                AtPlay(branch, 0);
                if (equip) CheckPlacement(branch, slash, EquipmentSlot.Weapon);
                Require(View(branch, 1).Equipment.Count == (equip ? 1 : 0) && View(branch, 1).Hp == (avoided ? 4 : 3) &&
                    Pile(branch).SequenceEqual(top.Skip(draw ? 1 : 0)) && Hand(branch, 0).Contains(top[0]) == draw &&
                    Hand(branch, 1).Order().SequenceEqual(target.Where(id => !(draw && id == target[0]) &&
                        !(avoided && id == target[1])).Order()) &&
                    branch.Events.Count(e => e.Payload is CardUseFinishedEvent end && end.CardId == slash) == 1,
                    "Only the accepted options resolve, each once, on the original Slash.");
                ReplayAll(branch, registry);
            }
        }
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            i % 5 == 0 ? "standard:dodge" : "standard:slash",
            new[] { Suit.Spade, Suit.Club, Suit.Heart, Suit.Diamond }[i % 4], i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(), 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Xianjian,
                Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, Activated: true, Completed: true }),
            "The AI activates Xianjian on a real Slash and finishes a full match.");
        ReplayAll(game, registry);
    }
}
