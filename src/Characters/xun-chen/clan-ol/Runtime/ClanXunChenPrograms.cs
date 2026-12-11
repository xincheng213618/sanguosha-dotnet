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

internal interface IClanXunChenCompletion
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

internal sealed class ClanXunChenCompletionDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveClanXunChenCompletion;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements =>
        new(Triggered: ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualRound);
    public override ISkillProgramEffectHandler Handler => new ClanXunChenCompletionHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Gift, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];
}

internal sealed class ClanXunChenCompletionHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveClanXunChenCompletion;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host) =>
        host.GetCapability<IClanXunChenCompletion>().Begin(frame);
}
