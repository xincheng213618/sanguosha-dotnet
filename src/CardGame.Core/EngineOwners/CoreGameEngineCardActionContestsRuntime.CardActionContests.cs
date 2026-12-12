#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineCardActionContestsRuntime
{

    void ICardActionContestProgramHost.ReplaceAllSlashTargets(ProgramSkillFrame f, string bind) => ReplaceAllProgramSlashTargets(f, bind);
    SkillProgramStepOutcome ICardActionContestProgramHost.StartCardActionPindian(ProgramSkillFrame f, SkillProgramEffect e) => StartProgramCardActionPindian(f, e);
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 20)]
    internal bool CanOfferCardActionContest(CharacterState owner, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        if (trigger.Effects.Any(e => e.Op == SkillProgramEffectOp.ReplaceAllSlashTargets))
        {
            var use = _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().SingleOrDefault(u => u.Id == context.CardUse?.ParentCardUseFrameId);
            if (context.Window != SkillProgramTriggerWindow.CardUseCommitted || use?.Action is not { } action || !CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind) || action.ActorSeat == owner.Seat || use.TargetSeats.Count == 0 || use.TargetSeats.Contains(owner.Seat) || !_attackRanges.IsWithinAttackRange(action.ActorSeat, owner.Seat) || _corePhysicalOwnedCardQueriesOperations.GetHand(owner).Count == 0)
                return false;
        }

        foreach (var effect in trigger.Effects.Where(e => e.Op == SkillProgramEffectOp.StartCardActionPindian))
        {
            if (ContestOpponent(context, owner.Seat, effect) is null) return false;
        }

        return true;
    }

    private int? ContestOpponent(ProgramSkillWindowContext context, int owner, SkillProgramEffect effect)
    {
        if (context.CardUse is not { } info ||
            _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>()
                .SingleOrDefault(use => use.Id == info.ParentCardUseFrameId) is not
                    { Action: { Type: CardActionType.Use } action } use ||
            use.CardKind != info.EffectiveKind || action.ActionId != info.CardActionId ||
            action.ActorSeat != info.ActorSeat) return null;

        var opponent = effect.OpponentReference!.Kind == ProgramParticipantRef.Actor
            ? info.ActorSeat : context.TargetSeat;
        if (context.Window == SkillProgramTriggerWindow.CardUseTargetsFinalized)
        {
            if (CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(info.EffectiveKind) != SkillProgramCardCategory.Basic &&
                !CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(info.EffectiveKind)) return null;
            // Borrowed Sword stores a second, commanded seat alongside its actual target.
            if (opponent is null && info.EffectiveKind == CardKind.BorrowedSword &&
                ActualCardUseTargets.PrincipalTargets(action) is [var principal]) opponent = principal;
        }
        else if (!CoreNativeCardClassificationsRuntime.IsSlashCard(info.EffectiveKind)) return null;

        return opponent is { } seat && seat != owner && _coreMatchParticipantsPlayersAccess._players[seat].IsAlive &&
            _pindianPolicyQueries.HasPindianInput(owner) && _pindianPolicyQueries.CanBePindianTarget(owner, seat)
            ? seat : null;
    }

    internal SkillProgramStepOutcome StartProgramCardActionPindian(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        if (frame.WindowContext is not { } context ||
            ContestOpponent(context, frame.OwnerSeat, effect) is not { } opponent ||
            frame.PindianResultBindings.Any(binding => binding.Name == effect.ResultBind))
            throw new InvalidOperationException("Card contest lost its exact use or participants.");
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId);
        _corePindianOperations.BeginSharedPindian(frame.Id, new(frame.SkillId, skill.Name, skill.Name + " · 拼点", skill.Description), frame.OwnerSeat, opponent, programResultBind: effect.ResultBind!, programResultVisibility: effect.Visibility);
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal void ReplaceAllProgramSlashTargets(ProgramSkillFrame frame, string bind)
    {
        var context = frame.WindowContext ?? throw new InvalidOperationException("Replacement lost its boundary.");
        var index = _resolutionStackOperations._resolutionStack.FindIndex(f => f.Id == context.CardUse!.ParentCardUseFrameId);
        var use = (CardUseFrame)_resolutionStackOperations._resolutionStack[index];
        var action = use.Action!;
        var payment = frame.CardSetBindings.Single(b => b.Name == bind);
        if (context.Window != SkillProgramTriggerWindow.CardUseCommitted || !CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind) || action.ActionId != context.CardUse!.CardActionId || action.ActorSeat == frame.OwnerSeat || use.TargetSeats.Count == 0 || use.TargetSeats.Contains(frame.OwnerSeat) || payment.CardIds.Count != 1 || payment.SourceLocations is not [var location] || location != CardLocation.DrawPile)
            throw new InvalidOperationException("Replacement lost its actual owner-hand payment or Slash.");
        var targets = Array.AsReadOnly(action.EffectiveSuit is Suit.Spade or Suit.Club ? Array.Empty<int>() : new[] { frame.OwnerSeat });
        var updated = _coreProgramFactionActionRewardOperations.CaptureFactionAction(new CardActionContext(action.ActionId, action.ParentActionId, action.Type, action.ActorSeat, action.ProviderSeat, action.RequesterSeat, action.ResponderSeat, action.OpponentSeat, action.EffectiveKind, targets, action.PhysicalCards, action.ConversionChain, targets, action.EffectiveSuit, action.EffectiveRank, action.EffectiveIsRed, action.FactionOrigin));
        var attack = _coreCardActionsOperations.ProgramCardAttack ?? throw new InvalidOperationException("Replacement lost Slash continuation.");
        _coreRuntimeOperations.ReplaceRuntimeFrame(use.Id, use with { TargetSeats = targets, TargetIndex = 0, Action = updated, SlashTargetsCancelled = use.SlashTargetsCancelled || targets.Count == 0, Continuations = use.Continuations with { FangtianHalberd = use.Continuations.FangtianHalberd is { Active: true } multi ? multi with { TargetSeats = targets } : use.Continuations.FangtianHalberd } });
        if (targets.Count > 0)
        {
            attack.SetDamageParticipants(attack.SourceSeat, frame.OwnerSeat);
            attack.SetIgnoresArmor(_coreNativeEquipmentAndFactionQueriesOperations.HasArmorBypass(_coreMatchParticipantsPlayersAccess._players[action.ActorSeat]) || _coreDirectedCardPolicyQueriesOperations.HasCardArmorBypass(_coreMatchParticipantsPlayersAccess._players[action.ActorSeat], _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat], use.CardKind));
        }

        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new SlashTargetsReplacedEvent(frame.Id, frame.SkillId, frame.OwnerSeat, use.Id, use.TargetSeats, targets));
    }
}
