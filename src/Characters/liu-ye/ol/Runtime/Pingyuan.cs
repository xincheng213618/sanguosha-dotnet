using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record PingyuanOffer(int CardId, long Entry);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PingyuanOffer? Pingyuan { get; init; }
}

internal sealed class ResolvePingyuanDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolvePingyuan;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindows([SkillProgramTriggerWindow.GameStarting, SkillProgramTriggerWindow.OwnActualTurnStarted]),
            new CreateChoiceResult("pingyuan", ["install", "move", "slash"])];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IPingyuan>().Begin(frame, targetSeat);

    [ProgramCatalogValidation(924350)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "ol:pingyuan" &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolvePingyuan)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolvePingyuan))) return;
        if (program.Id != "ol:pingyuan" || program.Activations.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Triggers is not [
                { Id: "initial", Window: SkillProgramTriggerWindow.GameStarting },
                { Id: "start", Window: SkillProgramTriggerWindow.OwnActualTurnStarted }] ||
            program.Triggers.Any(t => t is not { Subject: SkillProgramTriggerSubject.Owner, Optional: true,
                IsSkillInvocation: true, UsageScope: null, UsageLimit: null, MarkerCost: null,
                Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [
                    { Op: SkillProgramEffectOp.ResolvePingyuan, Target: SkillProgramEffectTarget.Owner },
                    { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                        AwaitMovementTriggers: true, Condition: { Kind: SkillProgramConditionKind.ChoiceIs,
                            SourceBind: "pingyuan", OptionId: "install" } }] }))
            throw new InvalidOperationException($"{path}: Pingyuan requires both optional owner windows and one draw on installation.");
    }
}

internal interface IPingyuan : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int owner);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PingyuanRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    ICardZoneEntryQueries entries, IOlThunderChariot chariots, IBoundCardMovementContinuationHost movements,
    CoreGameEngineAdvancedWeaponsEntries placement, CoreGameEngineEquipmentPlacementAndHpPairEntries transfers,
    CoreGameEngineProgramVirtualSlashOffersEntries slashes, ICoreAiBrainsAiBrainsAccess brains,
    DeferredRuntime<CorePlayerViewProjectionRuntime> views) : IPingyuan
{
    private const string Skill = "ol:pingyuan", Move = "pingyuan-move", Slash = "pingyuan-slash";
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolvePingyuan;

    private Card? Vehicle(int owner) => zones.CardsAt(CardLocation.Equipment(owner))
        .FirstOrDefault(card => card.Kind == CardKind.OlThunderChariot);

    private bool CanMove(Card card, int owner, int target) => target != owner && participants.At(target).IsAlive &&
        transfers.CanTransferOwnedEquipmentToFreeSlot(card, CardLocation.Equipment(owner), target, CardMoveReasons.EquipmentEnter);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924350, Operation)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate)
    {
        var owner = gate.OwnerSeat;
        if (gate.SkillId != Skill || !participants.At(owner).IsAlive) return false;
        if (Vehicle(owner) is not { } card) return participants.At(owner).EquipmentSlotCapacity(EquipmentSlot.Weapon) > 0;
        return participants.Players.Any(player => CanMove(card, owner, player.Seat)) ||
            slashes.GetProgramVirtualSlashOfferTargets(owner).Length != 0;
    }

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, InstructionIndex: 1, PendingMovementContinuation: null, WindowContext: { } context } &&
        (frame.TriggerId, context.Window) is ("initial", SkillProgramTriggerWindow.GameStarting)
            or ("start", SkillProgramTriggerWindow.OwnActualTurnStarted) &&
        context.OwnerSeat == frame.OwnerSeat && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash && participants.At(frame.OwnerSeat).IsAlive &&
        !frame.ChoiceBindings.Any(binding => binding.Name == "pingyuan");

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int owner)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || owner != frame.OwnerSeat || !Current(frame) || frame.Pingyuan is not null)
            throw new InvalidOperationException("Pingyuan requires its original start window.");
        if (Vehicle(owner) is not { } vehicle)
        {
            if (participants.At(owner).EquipmentSlotCapacity(EquipmentSlot.Weapon) == 0)
                throw new InvalidOperationException("Pingyuan requires an available weapon slot.");
            frame = Commit(frame, "install");
            return Place(frame, chariots.Create(frame), owner);
        }

        var choices = Choices(frame, vehicle);
        if (choices.Length == 0 || entries.CurrentEntry(CardLocation.Equipment(owner), vehicle.Id) is not { } entry)
            throw new InvalidOperationException("Pingyuan lost its equipped chariot or all legal targets.");
        frames.ReplaceTop(frame with { Pingyuan = new(vehicle.Id, entry) });
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, owner, "平垣：移动【霹雳车】或视为使用一张【杀】。", [],
            choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), owner)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, participants.At(owner).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, Card vehicle)
    {
        PromptChoice Choice(string action, int seat, string label) => new(
            new(FormattableString.Invariant($"{action}.{frame.Id}.{vehicle.Id}.{seat}")), label, [], [seat],
            new Dictionary<string, string> { ["program-action"] = action });
        var owner = frame.OwnerSeat;
        return participants.Players.Where(player => CanMove(vehicle, owner, player.Seat))
            .Select(player => Choice(Move, player.Seat, $"将【霹雳车】移给{player.Name}"))
            .Concat(slashes.GetProgramVirtualSlashOfferTargets(owner)
                .Select(seat => Choice(Slash, seat, $"对{participants.At(seat).Name}使用【杀】"))).ToArray();
    }

    // Bind the branch before the native use or movement. Losing the weapon during a child
    // window cannot turn a move or an attack into a new installation reward.
    private ProgramSkillFrame Commit(ProgramSkillFrame frame, string option)
    {
        frame = frame with
        {
            Pingyuan = null,
            ChoiceBindings = Array.AsReadOnly(frame.ChoiceBindings.Append(
                new ProgramChoiceResultBinding("pingyuan", option, frame.OwnerSeat)).ToArray())
        };
        frames.ReplaceTop(frame);
        return frame;
    }

    private SkillProgramStepOutcome Place(ProgramSkillFrame frame, Card vehicle, int recipient)
    {
        placement.PlaceAdvancedEquipment(vehicle, recipient);
        if (zones.GetLocation(vehicle.Id) != CardLocation.Equipment(recipient))
            throw new InvalidOperationException("The chariot did not reach the selected equipment zone.");
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        var view = views.Value.CreateSnapshot(frame.OwnerSeat);
        var brain = brains._aiBrains[frame.OwnerSeat];
        var attack = new SkillProgramAiHint(0, 0, 0, 0, 0, 0, false, false) { TargetDamage = 1 };
        var give = new SkillProgramAiHint(0, 0, 0, 0, 0, 0, true, false);
        return decision.Choices.OrderByDescending(choice => brain.ScoreProgramTarget(view, choice.Targets.Single(),
            choice.Parameters["program-action"] == Slash ? attack : give)).First();
    }

    [ProgramAnswer(Move, Slash)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Pingyuan: { } offer } frame || !Current(frame) ||
            prompts.Current?.PlayerSeat != frame.OwnerSeat || Vehicle(frame.OwnerSeat) is not { } card ||
            offer.CardId != card.Id || entries.CurrentEntry(CardLocation.Equipment(frame.OwnerSeat), card.Id) != offer.Entry ||
            Choices(frame, card).SingleOrDefault(choice => choice.Id == supplied.Id) is not { } accepted ||
            !accepted.Targets.SequenceEqual(supplied.Targets) || supplied.Cards.Count != 0 ||
            accepted.Parameters["program-action"] != supplied.Parameters.GetValueOrDefault("program-action"))
            throw new InvalidOperationException("Pingyuan requires the original weapon, branch and legal target.");

        prompts.Clear();
        var target = accepted.Targets.Single();
        if (accepted.Parameters["program-action"] == Slash)
        {
            slashes.BeginOfferedProgramVirtualSlash(Commit(frame, "slash"), frame.OwnerSeat, target,
                standardZeroEntityAttackCompletion: true);
            return;
        }
        if (Place(Commit(frame, "move"), card, target) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
