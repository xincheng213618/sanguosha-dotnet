#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineCardSubsetViewsRuntime
{
    [ProgramViewContributor(ProgramViewContribution.PrivateCards, 11)]
    internal CardSnapshot[] GetPrivateSubsetCards(int viewerSeat)
    {
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not { Choices.Count: > 0 } prompt || prompt.PlayerSeat != viewerSeat || _resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame frame || frame.OwnerSeat != viewerSeat || prompt.Choices[0].Parameters.GetValueOrDefault("program-action") != "select-subset" || prompt.Choices[0].Parameters.GetValueOrDefault("frame-id") != frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            return[];
        var source = frame.CardSetBindings.SingleOrDefault(binding => binding.Name == prompt.Choices[0].Parameters.GetValueOrDefault("source-bind"));
        if (source is not { Visibility: SkillProgramCardSetVisibility.Private })
            return[];
        // Reveal only the active candidates at their frozen locations. Other cards
        // in a face-down pile (including cards held on a previous use) stay hidden.
        var visible = new List<CardSnapshot>();
        var valid = prompt.ValidCardIds.ToHashSet();
        foreach (var (id, location) in source.CardIds.Zip(source.SourceLocations))
        {
            if (!valid.Contains(id) || location.Zone is not (CardZoneKind.Processing or CardZoneKind.PojunHold))
                continue;
            var card = _cardZonesOperations._cardZones.CardsAt(location).SingleOrDefault(item => item.Id == id);
            if (card is null || location.Zone == CardZoneKind.PojunHold && !EquipmentCatalog.IsEquipment(card.Kind))
                continue;
            visible.Add(_coreSnapshotValueProjectionOperations.ToSnapshot(card));
        }
        return visible.ToArray();
    }
}
