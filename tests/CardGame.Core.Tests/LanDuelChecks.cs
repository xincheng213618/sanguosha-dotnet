using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Lan;

internal static class LanDuelChecks
{
    public static void GuestPurchase()
    {
        const string jinzhi = "wushuang:skill-3252";
        var content = LanContent.ForMode(LanContent.GetMode(WushuangMode.ModeId));
        var game = GameEngine.CreateStandard(StandardWushuangContentRegistry.CreateOptions(31) with
            { HumanSeats = [0, 1], HumanTeamId = null }, content);
        Accept(game, new StartGameCommand());
        for (var i = 0; i < 60; i++)
        {
            var view = game.CreateSnapshot(0);
            if (view.PendingDecision is null) view = game.CreateSnapshot(1);
            if (view.PendingDecision is not { } prompt)
            {
                Accept(game, new AdvanceCommand(game.Revision));
                continue;
            }
            var seat = prompt.PlayerSeat;
            var actions = LanActions.Describe(game, seat);
            var shop = view.Wushuang!;
            var action = actions.FirstOrDefault(a => a.Kind is "EndPlay" or "FinishWushuangShop" || a.IsDecline) ?? actions.First();
            if (seat == 1 && shop is { CanShop: true, Phase: WushuangShopPhase.Shopping } &&
                shop.Offers.FirstOrDefault(o => o.SkillId == jinzhi) is { } offer)
            {
                // Keep the page until the guest can afford the skill. Its purchase must
                // survive refresh, material selection and a clean command replay.
                if (actions.FirstOrDefault(a => a.OfferId == offer.Id) is { } buy) action = buy;
                else if (!shop.IsLocked) action = actions.Single(a => a.Id == "shop:lock");
            }
            if (seat == 1 && prompt.Kind == DecisionKind.PlayCard &&
                actions.FirstOrDefault(a => a.SkillId == jinzhi && a.PlayedCardKind == CardKind.Slash) is { } slash)
            {
                if (!shop.ExtraSkillIds.Contains(jinzhi) || slash.CardIds is not [var material] ||
                    game.GetPlayActionView(1).JinzhiMaterials is not { RequiredCount: 1 } invoice ||
                    !invoice.CardIds.Contains(material) || game.GetPlayActionView(0).JinzhiMaterials is not null)
                    throw new InvalidOperationException("The guest's conversion materials were missing or disclosed to the host.");
                var opponentView = game.CreateSnapshot(0).Players.Single(p => p.Seat == 1);
                if (opponentView.WushuangExtraSkillIds is not IList<string> { IsReadOnly: true } slots ||
                    !slots.Contains(jinzhi) || slots.Any(id => opponentView.Skills?.Any(s => s.Id == id) != true) ||
                    opponentView.WushuangFreeSkillSlots != shop.ExtraSkillCapacity - shop.ExtraSkillIds.Count)
                    throw new InvalidOperationException("The public duel slots must describe only the opponent's visible skills.");
                var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
                var restored = GameReplay.Restore(checkpoint, content);
                var command = Select(slash);
                Accept(game, command);
                Accept(restored, command);
                if (game.Events.Count(e => e.Payload is WushuangJinzhiPaidEvent { Owner: 1, Ordinal: 1 }) != 1)
                    throw new InvalidOperationException("The guest did not pay for the first Jinzhi once.");
                foreach (var viewer in new[] { 0, 1 })
                    if (SnapshotJson.Serialize(game.CreateSnapshot(viewer)) != SnapshotJson.Serialize(restored.CreateSnapshot(viewer)))
                        throw new InvalidOperationException($"Guest purchase changed the view for seat {viewer} on replay.");
                return;
            }
            Accept(game, Select(action));

            GameCommand Select(LanAction choice) => LanActions.CreateCommand(game, seat, new RoomInput(Guid.NewGuid(),
                view.Revision, prompt.PromptId.Value, choice.Id, choice.CardIds?.Take(choice.MinCards).ToArray(),
                choice.TargetSeats?.Take(choice.MinTargets).ToArray()));
        }
        throw new InvalidOperationException("The guest never received the purchased Jinzhi action.");
    }

    private static void Accept(GameEngine game, GameCommand command)
    {
        var result = game.Submit(command);
        if (!result.Accepted) throw new InvalidOperationException(result.Error?.Message);
    }
}
