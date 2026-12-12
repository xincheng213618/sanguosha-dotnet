namespace CardGame.Core;

// The issuing use owns the permission. Losing the source does not release it.
// Nested uses can overlap, in which case every applicable whitelist must admit
// the actor's entire material set. Non-action payments are not checked here.
internal sealed record IssuedMaterialRestriction(CardConversionSource Source, string GameplayHash,
    int SubjectSeat, IReadOnlyList<int> AllowedCardIds);

public sealed partial record CardUseFrame
{
    internal IssuedMaterialRestriction? MaterialRestriction { get; init; }
}

[ProgramRuntimeModule]
internal sealed class IssuedMaterialRestrictions(IProgramRuntimeFrames frames)
{
    internal static bool ForbidsCardless(IProgramRuntimeFrames frames, int actorSeat) =>
        Forbids(frames, actorSeat, Array.Empty<int>());

    internal static bool Forbids(IProgramRuntimeFrames frames, int actorSeat, IEnumerable<int> materials) =>
        frames.AnyCardUse((actorSeat, materials), static (use, query) =>
        {
            if (use.Step == ResolutionFrameStep.Completed || use.MaterialRestriction is not { } rule ||
                rule.SubjectSeat != query.actorSeat) return false;
            var supplied = false;
            foreach (var id in query.materials)
            {
                if (!rule.AllowedCardIds.Contains(id)) return true;
                supplied = true;
            }
            return !supplied;
        });

    [ProgramCardLegality(ProgramCardLegalityStage.NativeResponseBan, 925000)]
    internal bool Response(ProgramNativeResponseQuery query) => Forbids(frames, query.Provider.Seat, query.CardIds);

    [ProgramCardLegality(ProgramCardLegalityStage.MaterialUseBan, 925000)]
    internal bool Use(ProgramCardMaterialQuery query) => Forbids(frames, query.ActorSeat, query.CardIds);

    [ProgramCardLegality(ProgramCardLegalityStage.ViewAsBan, 925000)]
    internal bool Conversion(ProgramViewAsLegalityQuery query) => Forbids(frames, query.Owner.Seat, query.CardIds);

    [ProgramTargetRule(ProgramTargetRulePoint.NativeUseMaterialQualification, 925000)]
    internal bool Qualifies(ProgramNativeUseMaterialQuery query) =>
        !Forbids(frames, query.ActorSeat, query.PhysicalCardIds);

    [ProgramCardLegality(ProgramCardLegalityStage.SubmittedUseValidation, 925000)]
    internal void CheckSubmission(ProgramSubmittedUseQuery query)
    {
        if (Forbids(frames, query.ActorSeat, query.CardIds))
            throw new InvalidOperationException("A pending card use restricts the actor to specified cards.");
    }
}
