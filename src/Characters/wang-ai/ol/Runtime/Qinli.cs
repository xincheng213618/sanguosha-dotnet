using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record QinliPayment(int TargetSeat, int Count, bool EmptiedHand);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QinliPayment? Qinli { get; init; }
}

internal sealed class ResolveQinliDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveQinli;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (effect, context) => context.Damage(new(SkillProgramEffectOp.Damage,
            SkillProgramEffectTarget.SelectedTarget, 1, effect.Condition)), UsesWindowTarget: true);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IQinli>().Pay(frame);

    [ProgramCatalogValidation(924292)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id != QinliRuntime.Skill &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveQinli)))
            return;
        bool Draw(string id, SkillProgramTriggerWindow window) => program.Triggers.Any(t =>
            t.Id == id && t.Window == window && t.Subject == SkillProgramTriggerSubject.Owner && !t.Optional &&
            (id != "injury" || t.DamageOccurrence == SkillProgramDamageOccurrence.PerDamagePoint) &&
            t.Effects is [{ Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner,
                Amount: 1, ResultBind: "qinli", AwaitMovementTriggers: true }]);
        if (program.Id != QinliRuntime.Skill || program.Triggers.Count != 3 ||
            !Draw("prepare", SkillProgramTriggerWindow.TurnStartBeforeNormalFlow) ||
            !Draw("injury", SkillProgramTriggerWindow.AfterDamageApplied) ||
            !program.Triggers.Any(t => t.Id == "turn-end" && t.Window == SkillProgramTriggerWindow.AfterTurnEnded &&
                t.Subject == SkillProgramTriggerSubject.Owner && t.TurnOwnerScope == SkillProgramTurnOwnerScope.AnyLiving &&
                t.Invocation is { Source: SkillProgramInvocationSource.AfterTurnEnded, OwnerDeath: SkillProgramInvocationOwnerDeath.Stop } &&
                t.Optional && t.Effects is [{ Op: SkillProgramEffectOp.ResolveQinli }]))
            throw new InvalidOperationException($"{path}: Qinli requires its two bound draws and optional actual-turn payment.");
    }
}

internal interface IQinli : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Pay(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class QinliRuntime(IProgramRuntimeFrames frames, ICardZoneQueries zones,
    IHandDrawMarkQueries marks, IHandDrawMarkOperations marking, IMatchParticipantStateAccess participants,
    IProgramBoundCardMovementOperations movement, IProgramMovementWindows windows,
    CoreGameEngineSkillProgramsEntries damage) : IQinli
{
    internal const string Skill = "ol:qinli";

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 924292)]
    internal void MarkDraw(ProgramDrawCompletedEvent draw)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, TriggerId: "prepare" or "injury" } frame ||
            frame.Id != draw.FrameId || frame.InstructionIndex != draw.InstructionIndex)
            return;
        var gained = frame.CardSetBindings.Single(b => b.Name == "qinli").CardIds;
        if (frame.OwnerSeat != draw.RecipientSeat || gained.Count != draw.ActualDrawCount)
            throw new InvalidOperationException("Qinli must mark only its own delivered draw.");
        marking.MarkDraw(frame.OwnerSeat, Skill, gained);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924292, SkillProgramEffectOp.ResolveQinli)]
    internal bool CanPay(ProgramTriggerLegalityContext gate) =>
        gate.Context.TargetSeat is { } target && participants.At(target).IsAlive &&
        zones.CardsAt(CardLocation.Hand(gate.OwnerSeat)).Any(card => marks.DrawMark(card.Id) == Skill);

    public SkillProgramStepOutcome Pay(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "turn-end", Qinli: null, PendingMovementContinuation: null,
                WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, TargetSeat: { } target } context } ||
            frames.ParentOf(frame.Id) is not DeferredTurnEndFrame end ||
            end.Id != context.ParentFrameId || end.OwnerSeat != target || !participants.At(target).IsAlive)
            throw new InvalidOperationException("Qinli requires the original completed turn and its living actor.");

        var source = CardLocation.Hand(frame.OwnerSeat);
        var hand = zones.CardsAt(source);
        var cards = hand.Where(card => marks.DrawMark(card.Id) == Skill).ToArray();
        if (cards.Length == 0)
            throw new InvalidOperationException("Qinli requires at least one marked card in hand.");

        // Placing cards in the discard pile is not a logical discard. Retain the loss at this
        // batch, even if a reaction refills the hand before the damage is applied.
        var before = hand.Count;
        movement.MoveCards(cards, source, CardLocation.DiscardPile, new("skill-program.ol:qinli.place"),
            disclosure: CardMovementDisclosure.FaceUp);
        var paid = new QinliPayment(target, cards.Length, before == cards.Length && zones.Count(source) == 0);
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with
        {
            Qinli = paid,
            PendingMovementContinuation = new(frame.OwnerSeat, before, null)
        });
        if (windows.Begin(frame.Id, frame.OwnerSeat)) return SkillProgramStepOutcome.AwaitChild;
        return Finish(frames.ActiveProgram(frame.Id), paid);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 924292)]
    internal bool ReturnPayment(ProgramSkillFrame frame)
    {
        if (frame.Qinli is not { } paid) return false;
        if (Finish(frame, paid) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
        return true;
    }

    private SkillProgramStepOutcome Finish(ProgramSkillFrame frame, QinliPayment paid)
    {
        if (frame.WindowContext?.TargetSeat != paid.TargetSeat || paid.Count <= 0 ||
            frame.PendingMovementContinuation is not { } pending || pending.SubjectSeat != frame.OwnerSeat ||
            paid.Count > pending.BeforeCount || paid.EmptiedHand != (paid.Count == pending.BeforeCount))
            throw new InvalidOperationException("Qinli lost its paid hand or original target.");
        frames.ReplaceTop(frame = frame with { PendingMovementContinuation = null, Qinli = null });
        return participants.At(paid.TargetSeat).IsAlive
            ? damage.BeginProgramSkillDamage(frame, paid.TargetSeat, paid.EmptiedHand ? paid.Count : 1)
            : SkillProgramStepOutcome.Continue;
    }
}
