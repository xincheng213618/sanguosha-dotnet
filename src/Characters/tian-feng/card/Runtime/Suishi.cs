using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Suishi(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    IProgramTargetFacts targets, DeferredRuntime<CoreNativeDamageHandlesRuntime> damage)
{
    private const string Skill = "card:suishi";

    [ProgramCatalogValidation(928501)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.Triggers is not [
            { Id: "allied-source", Window: SkillProgramTriggerWindow.DyingEntering, Subject: SkillProgramTriggerSubject.Any,
              Effects: [{ Op: SkillProgramEffectOp.Draw, Amount: 1, AmountExpression: null, NumberExpression: null,
                          FromBottom: false, AwaitMovementTriggers: true }] },
            { Id: "allied-victim", Window: SkillProgramTriggerWindow.CharacterDied, Subject: SkillProgramTriggerSubject.Owner,
              Effects: [{ Op: SkillProgramEffectOp.SelectOwnedCards, MinimumCards: 1, MaximumCards: int.MaxValue,
                          Zones: [CardZoneKind.Hand], ResultBind: "loss", AllowDecline: false },
                        { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: "loss", AwaitMovementTriggers: true,
                          Destination: SkillProgramCardDestination.DiscardPile }] }
            ] || program.Triggers.Any(t => t.Optional || t.UsageLimit is not null ||
                t.Condition.Kind != SkillProgramTriggerConditionKind.Always ||
                t.Effects.Any(e => e is not { Target: SkillProgramEffectTarget.Owner, TargetReference: null,
                    Condition.Kind: SkillProgramConditionKind.Always })))
            throw new InvalidOperationException($"{path}: Suishi checks the damage source on dying and the victim on death.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 928501,
        SkillProgramEffectOp.Draw, SkillProgramEffectOp.SelectOwnedCards)]
    internal bool SameFaction(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Skill) return true;
        if (gate.WindowContext is not { TargetSeat: { } victim } context || victim == gate.OwnerSeat ||
            targets.GetEffectiveFactionId(gate.Owner) is not { } faction) return false;

        if (context.Window == SkillProgramTriggerWindow.CharacterDied)
            return targets.GetEffectiveFactionId(players.At(victim)) == faction;

        // HP loss inside an attack can also enter dying. Only its direct damage parent qualifies.
        return context.Window == SkillProgramTriggerWindow.DyingEntering &&
            frames.ParentOf(context.ParentFrameId) is DyingFrame { DamageFrameId: not null } dying &&
            dying.VictimSeat == victim && damage.Value.GetDyingAttack(dying) is { IsSourceLess: false } hit &&
            targets.GetEffectiveFactionId(players.At(hit.SourceSeat)) == faction;
    }
}
