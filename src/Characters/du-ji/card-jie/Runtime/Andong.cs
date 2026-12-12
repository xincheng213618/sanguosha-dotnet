using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ChooseDamagePreventionOrHeartsDescriptor :
    ProgramOwnerChoiceDescriptor<ChooseDamagePreventionOrHeartsDescriptor>
{
    internal const string NextChoice = "choose-next";
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseDamagePreventionOrHearts;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.PendingDamage;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.PreventCurrentDamage,
        static (effect, context) => context.PreventCurrentDamage(effect));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.BeforeDamageApplied)];

    [ProgramCatalogValidation(925950)]
    internal static void Validate(string path, SkillProgram program)
    {
        foreach (var trigger in program.Triggers.Where(t => t.Effects.Any(e =>
                     e.Op == SkillProgramEffectOp.ChooseDamagePreventionOrHearts)))
        {
            if (trigger is not { Subject: SkillProgramTriggerSubject.DamageTarget, Optional: true,
                    Condition.Kind: SkillProgramTriggerConditionKind.OtherDamageSourceAlive,
                    Effects: [{ Op: SkillProgramEffectOp.ChooseDamagePreventionOrHearts, Target: SkillProgramEffectTarget.Owner }] } ||
                !program.BooleanStates.Any(s => s is { Id: NextChoice, InitialValue: false,
                    ResetScope: SkillProgramStateResetScope.Game, Visibility: SkillProgramStateVisibility.Public }))
                throw new InvalidOperationException($"{path}: the damage target must be able to invoke the choice against a living source and retain the next choice.");
        }
    }
}

internal sealed record DamageHeartsChoice(int Source, int Chooser, IReadOnlyList<int>? Viewed = null);

public sealed partial record ProgramSkillFrame
{
    internal DamageHeartsChoice? DamageHearts { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class DamagePreventionOrHearts(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts teams,
    CoreGameEngineProgramPersistentStateEntries states, IKernelCreateProgramSkillHostOperations host,
    IHandLimitExemptions exemptions, IProgramTurnQueries turn, ICardZoneQueries zones, IProgramCardSnapshotQueries snapshots,
    CoreNativeCardAppearanceEntries appearance, IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<ChooseDamagePreventionOrHeartsDescriptor>
{
    private const string Action = "damage-prevention-or-hearts", Next = ChooseDamagePreventionOrHeartsDescriptor.NextChoice;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ChooseDamagePreventionOrHearts;

    private int Source(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame.PendingMovementContinuation is not null ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.BeforeDamageApplied, Amount: > 0,
                SourceSeat: { } source, Facts.OtherDamageSourceAlive: true } context ||
            context.TargetSeat != frame.OwnerSeat || source == frame.OwnerSeat ||
            frames.ParentOf(frame.Id) is not BeforeDamageProgramWindowFrame { Prevented: false } damage ||
            damage.Id != context.ParentFrameId || damage.SourceSeat != source || damage.TargetSeat != frame.OwnerSeat ||
            damage.Amount != context.Amount || content.Skill(frame.SkillId).Program is not { } program ||
            frame.GameplayHash != program.GameplayHash ||
            ProgramInstructionResolver.Default.Resolve(frame, program).GetPausedInstruction(frame.InstructionIndex).Effect.Op != Op)
            throw new InvalidOperationException("Expected the owner's original damage from another character.");
        return source;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        int source = Source(frame);
        if (frame.DamageHearts is not null) throw new InvalidOperationException("The damage already has an assigned chooser.");
        if (!players.At(source).IsAlive || !players.At(frame.OwnerSeat).IsAlive) return SkillProgramStepOutcome.Continue;
        // The invocation has been accepted. Passing the optional trigger never spends this choice.
        bool ownerChooses = states.GetProgramBooleanState(frame, Next);
        if (ownerChooses) states.SetProgramBooleanState(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, Next, false);
        Offer(frame, new(source, ownerChooses ? frame.OwnerSeat : source));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, DamageHeartsChoice choice)
    {
        PromptChoice Make(string branch, string text) => new(new($"{Action}.{frame.Id}.{branch}"), text, [], [],
            new Dictionary<string, string> { ["program-action"] = Action, ["branch"] = branch });
        if (choice.Viewed is not null) return [Make("confirm", "确认观看，获得其中所有红桃牌")];
        string owner = players.At(frame.OwnerSeat).Name, source = players.At(choice.Source).Name;
        string take = zones.Count(CardLocation.Hand(choice.Source)) > 0
            ? $"由{owner}观看{source}的手牌并获得其中所有红桃牌"
            : choice.Chooser == frame.OwnerSeat ? "对方没有手牌，照常受到伤害" : $"没有手牌，下次发动由{owner}选择";
        return [Make("prevent", $"防止伤害，本回合{source}的红桃牌不计入手牌上限"), Make("inspect", take)];
    }

    private void Offer(ProgramSkillFrame frame, DamageHeartsChoice choice)
    {
        frames.ReplaceTop(frame = frame with { DamageHearts = choice });
        bool viewing = choice.Viewed is not null;
        int seat = viewing ? frame.OwnerSeat : choice.Chooser;
        string text = viewing ? $"观看{players.At(choice.Source).Name}的手牌，获得其中所有红桃牌。" : "请选择如何结算这次伤害。";
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, seat, text, [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = Options(frame, choice),
            SkillPrompt = new(skill.Id, skill.Name, skill.Name, text)
        }, players.At(seat).IsHuman);
    }

    [ProgramViewContributor(ProgramViewContribution.PrivateCards, 925950)]
    internal IEnumerable<CardSnapshot> Viewed(int viewer)
    {
        if (frames.Top is not ProgramSkillFrame { DamageHearts: { Viewed: { } ids } choice } frame ||
            frame.OwnerSeat != viewer || prompts.Current is not { IsPrivate: true } pending ||
            pending.PlayerSeat != viewer || pending.SkillPrompt?.SkillId != frame.SkillId) return [];
        var hand = zones.CardsAt(CardLocation.Hand(choice.Source));
        return ids.SequenceEqual(hand.Select(c => c.Id)) ? hand.Select(snapshots.Snapshot) : [];
    }

    private bool Heart(int seat, Card card) => appearance.EffectiveSuit(players.At(seat), card) == Suit.Heart;

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        if (prompt.Choices.Count == 1) return prompt.Choices[0];
        var source = players.At(frame.DamageHearts!.Source);
        var target = players.At(frame.OwnerSeat);
        // Only the source can consult its own private hand before inspection.
        bool prevent = prompt.PlayerSeat == frame.OwnerSeat || teams.SamePublicTeam(source, target) ||
            (target.Hp > frame.WindowContext!.Amount && zones.CardsAt(CardLocation.Hand(source.Seat)).Count(c => Heart(source.Seat, c)) >= 2);
        return prompt.Choices.Single(c => c.Parameters["branch"] == (prevent ? "prevent" : "inspect"));
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { DamageHearts: { } choice } frame || Source(frame) != choice.Source ||
            !players.At(choice.Source).IsAlive || !players.At(frame.OwnerSeat).IsAlive ||
            (choice.Chooser != frame.OwnerSeat && choice.Chooser != choice.Source) ||
            prompts.Current is not { IsPrivate: true, Kind: DecisionKind.ProgramTrigger } prompt ||
            prompt.PlayerSeat != (choice.Viewed is null ? choice.Chooser : frame.OwnerSeat) ||
            prompt.SkillPrompt?.SkillId != frame.SkillId ||
            Options(frame, choice).SingleOrDefault(c => c.Id == supplied.Id) is not { } option ||
            !option.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)) ||
            supplied.Cards.Count != 0 || supplied.Targets.Count != 0)
            throw new InvalidOperationException("Only the assigned chooser can resolve the pending damage choice.");

        var from = CardLocation.Hand(choice.Source);
        var hand = zones.CardsAt(from);
        if (choice.Viewed is { } ids && !ids.SequenceEqual(hand.Select(c => c.Id)))
            throw new InvalidOperationException("The inspected hand changed before its confirmation.");
        prompts.Clear();
        if (choice.Viewed is null && option.Parameters["branch"] == "inspect" && hand.Count > 0)
        {
            Offer(frame, choice with { Viewed = Array.AsReadOnly(hand.Select(c => c.Id).ToArray()) });
            return;
        }
        frames.ReplaceTop(frame = frame with { DamageHearts = null });
        if (option.Parameters["branch"] == "prevent")
        {
            host.CreateProgramSkillHost().PreventCurrentDamage(frame);
            exemptions.Grant(frame, "damage-hearts", choice.Source, new(new(EffectiveSuits: [Suit.Heart]),
                Expiry: HandLimitExemptionExpiry.FrozenTurnCoordinates, Turn: new(turn.TurnNumber, turn.TurnOwnerSeat)));
        }
        else if (choice.Viewed is not null)
        {
            var hearts = hand.Where(c => Heart(choice.Source, c)).ToArray();
            if (hearts.Length > 0)
            {
                moves.MoveCards(hearts, from, CardLocation.Hand(frame.OwnerSeat), new($"skill-program.{frame.SkillId}.obtain"),
                    disclosure: CardMovementDisclosure.FaceDown);
                if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
            }
        }
        else if (choice.Chooser == choice.Source)
        {
            // An empty hand grants one choice only. The owner cannot renew it by selecting the same branch.
            states.SetProgramBooleanState(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, Next, true);
        }
        frames.AdvanceProgram(frame.Id);
    }
}
