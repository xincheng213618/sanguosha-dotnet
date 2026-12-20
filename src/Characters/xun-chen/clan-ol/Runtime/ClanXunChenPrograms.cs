using System.Text.Json.Serialization;

namespace CardGame.Core;

public enum ClanXunChenStage { Order, ExchangeTarget, ExchangePayment, ExchangePaid, ClanCost, ClanPaid, ClanRecipient, Delivery }

public sealed record ClanXunChenMaterial(int CardId, CardLocation Location, long EntrySequence);

public sealed record ClanXunChenResolution(long WindowId, long ActionId, int TurnNumber,
    CardConversionSource Source, string GameplayHash, ClanXunChenMaterial? Material,
    bool ExchangePending, bool ClanPending, CardConversionSource? ClanSource)
{
    public ClanXunChenStage Stage { get; init; }
    public int Counterpart { get; init; } = -1;
    public int MinimumPayment { get; init; }
    public bool Paid { get; init; }
    private readonly IReadOnlyList<ClanXunChenMaterial> _payment = Array.AsReadOnly(Array.Empty<ClanXunChenMaterial>());
    public IReadOnlyList<ClanXunChenMaterial> Payment
    { get => _payment; init => _payment = Array.AsReadOnly(value.ToArray()); }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ClanXunChenResolution? ClanXunChen { get; init; }
}

internal sealed class ClanXunChenCompletionDescriptor : ProgramOwnerChoiceDescriptor<ClanXunChenCompletionDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveClanXunChenCompletion;
    public override ProgramFactRequirements FactRequirements =>
        new(Triggered: ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualRound);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Gift, static (_, _) => { });
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];
}
