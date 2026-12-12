using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

// Victory belongs to the builder, even when the thirteenth card is placed on an opponent.
internal interface IZhudianVictory : IProgramRuntimeOperations
{
    void Award(CharacterState builder);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ZhudianVictory(ICoreMatchOutcomeWinnerWinnerFactionIdWinnerSeatWinnerTeamIdAccess outcome,
    CoreMatchOutcomesEntries outcomes, IProgramRuntimeEvents events) : IZhudianVictory
{
    public void Award(CharacterState builder)
    {
        if (outcome._winner != Winner.None) return;
        if (builder.TeamId is { } team)
        {
            outcome._winnerTeamId = team;
            outcome._winner = outcomes.GetWinnerForTeam(team);
        }
        else if (builder.NationalFactionId is { } faction)
        {
            outcome._winnerFactionId = faction;
            outcome._winner = outcomes.GetWinnerForFaction(faction);
        }
        else
        {
            outcome._winner = builder.Role switch
            {
                Role.Lord or Role.Loyalist => Winner.LordAndLoyalists,
                Role.Rebel => Winner.Rebels,
                Role.Renegade => Winner.Renegade,
                Role.Contestant => Winner.SoleSurvivor,
                _ => throw new InvalidOperationException("A team victory needs the builder's team.")
            };
            if (outcome._winner == Winner.SoleSurvivor) outcome._winnerSeat = builder.Seat;
        }
        events.AdvanceFact(new WinnerDeterminedEvent(outcome._winner, outcome._winnerTeamId, outcome._winnerFactionId)
            { WinnerSeat = outcome._winnerSeat });
    }
}
