using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record ReadAbolishedEquipmentSlot(string Name) : ProgramResourceOperation;

internal sealed class AbolishEquipmentSlotDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.AbolishEquipmentSlot;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "resultBind");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            resultBind: reader.RequiredIdentifier("resultBind"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new CreateChoiceResult(effect.ResultBind!, Enum.GetNames<EquipmentSlot>())];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IEquipmentSlotPayment>().Offer(frame);
}

internal interface IEquipmentSlotPayment : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Offer(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class EquipmentSlotPayment(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IProgramContentQueries content, CoreGameEngineProgramLifecycleEntries lifecycle,
    CoreGameEngineAdvancedLifecycleEntries equipment, CoreGameEngineFieldEquipmentEntries field,
    CorePhysicalOwnedCardQueriesEntries owned, IBoundCardMovementContinuationHost movements) : IEquipmentSlotPayment
{
    private const string Action = "abolish-equipment-slot";

    private string Binding(ProgramSkillFrame frame)
    {
        var effect = ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!)
            .GetPausedInstruction(frame.InstructionIndex).Effect;
        if (effect is not { Op: SkillProgramEffectOp.AbolishEquipmentSlot,
                Target: SkillProgramEffectTarget.Owner, ResultBind: { } bind } ||
            frame.ChoiceBindings.Any(choice => choice.Name == bind))
            throw new InvalidOperationException("An equipment slot can only be paid once by its original instruction.");
        return bind;
    }

    private static ChoiceId Id(long frame, string bind, EquipmentSlot slot) => new($"{Action}:{frame}:{bind}:{slot}");

    public SkillProgramStepOutcome Offer(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        var owner = participants.At(frame.OwnerSeat);
        var bind = Binding(frame);
        var choices = Enum.GetValues<EquipmentSlot>().Where(slot => owner.EquipmentSlotCapacity(slot) > 0)
            .Select(slot => new PromptChoice(Id(frame.Id, bind, slot), $"废除{EquipmentCatalog.GetSlotName(slot)}栏", [], [],
                new Dictionary<string, string> { ["program-action"] = Action, ["slot"] = slot.ToString() })).ToArray();
        if (choices.Length == 0)
        {
            lifecycle.CancelProgramBindingAndCleanup(frame, "没有可废除的装备栏。");
            return SkillProgramStepOutcome.AwaitChild;
        }
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, owner.Seat, $"【{skill.Name}】选择要废除的装备栏。", [], [], owner.Seat)
        {
            PromptId = prompts.NextId(), Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAnswer(Action)]
    internal void Pay(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current is not { Kind: DecisionKind.ProgramTrigger } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || choice.Cards.Count != 0 || choice.Targets.Count != 0 ||
            !Enum.TryParse<EquipmentSlot>(choice.Parameters.GetValueOrDefault("slot"), out var slot) ||
            !Enum.IsDefined(slot) || slot.ToString() != choice.Parameters["slot"])
            throw new InvalidOperationException("Invalid equipment slot selection.");
        var owner = participants.At(frame.OwnerSeat);
        var bind = Binding(frame);
        if (choice.Id != Id(frame.Id, bind, slot) || !owner.IsAlive || owner.EquipmentSlotCapacity(slot) <= 0 ||
            !lifecycle.CanInvokeProgramSkill(frame))
            throw new InvalidOperationException("The equipment slot is no longer payable.");

        // Keep the accepted subtype on the issuer across equipment-loss windows and later restoration.
        prompts.Clear();
        frames.ReplaceTop(frame with
        {
            ChoiceBindings = Array.AsReadOnly(frame.ChoiceBindings.Append(
                new ProgramChoiceResultBinding(bind, slot.ToString(), owner.Seat)).ToArray())
        });
        equipment.SetEquipmentSlotCapacity(owner, slot, 0);
        if (movements.AwaitBoundCardMovements(frame.Id, owner.Seat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }

    internal static EquipmentSlot Read(ProgramSkillFrame frame, string bind)
    {
        var paid = frame.ChoiceBindings.SingleOrDefault(choice => choice.Name == bind);
        if (paid is null || paid.ChooserSeat != frame.OwnerSeat ||
            !Enum.TryParse<EquipmentSlot>(paid.OptionId, out var slot) || !Enum.IsDefined(slot) || slot.ToString() != paid.OptionId)
            throw new InvalidOperationException("Slot-matched equipment lost its accepted payment.");
        return slot;
    }

    [ProgramAiChoice(SkillProgramEffectOp.AbolishEquipmentSlot)]
    internal PromptChoice ChooseEmptySlot(PendingDecision decision)
    {
        var occupied = owned.GetEquipment(participants.At(decision.PlayerSeat)).Select(card => field.FieldEquipmentSlot(card)).ToHashSet();
        return decision.Choices.OrderBy(choice => occupied.Contains(Enum.Parse<EquipmentSlot>(choice.Parameters["slot"]))).First();
    }
}
