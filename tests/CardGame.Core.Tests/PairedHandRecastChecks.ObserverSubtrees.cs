using CardGame.Core;

internal static partial class PairedHandRecastChecks
{
    public static void PaidRecastsResumeExactlyOnce()
    {
        var (game, registry) = Create();
        var ownerCard = V(game, 0).Hand[0].Id;
        var partnerCard = V(game, 1).Hand[0].Id;
        var issued = Begin(game, ownerCard, partnerCard);
        SelectPartner(game, partnerCard);
        CostBoundary(game, issued, 0, ownerCard, partnerCard);

        game = Cold(game, registry);
        Continue(game);
        ReachGain(game, 0);
        GainBoundary(game, issued, 0, ownerCard, partnerCard);
        FinishGain(game);
        CostBoundary(game, issued, 1, ownerCard, partnerCard);
        Continue(game);
        ReachGain(game, 1);
        GainBoundary(game, issued, 1, ownerCard, partnerCard);
        FinishGain(game);
        Play(game);
        Completed(game, issued, ownerCard, partnerCard, true);
        _ = Cold(game, registry);
    }
}
