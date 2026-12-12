namespace CardGame.Core;

internal sealed class YouzhanCompensation : IEndingDrawRule
{
    public string SkillId => "card:youzhan";
    public string TriggerId => "compensate";

    public int Count(int ownerSeat, EndingDrawParticipant participant) =>
        participant.Seat == ownerSeat || participant.ReceivedDamage ? 0 : Math.Min(3, participant.LossCount);
}
