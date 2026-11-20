#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterLiuQiOlRuntime
{
    internal IReadOnlyList<Card> WenjiPayableCards(int seat) => _cardZonesOperations._cardZones.CardsAt(CardLocation.Hand(seat)).Concat(_cardZonesOperations._cardZones.CardsAt(CardLocation.Equipment(seat))).Where(c => !c.IsGeneralWeapon).ToArray();
    internal void PublishWenjiChoice(ProgramSkillFrame f)
    {
        var r = f.LiuQi!;
        var seat = r.Stage == LiuQiStage.ChooseRecipient ? f.OwnerSeat : r.RecipientSeat!.Value;
        var choices = LiuQiChoices(f);
        if (choices.Count == 0)
        {
            FinishLiuQi(f);
            return;
        }

        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, seat, "请选择问计交牌。", choices.SelectMany(c => c.Cards).ToArray(), choices.SelectMany(c => c.Targets).ToArray(), f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = r.Stage == LiuQiStage.ChooseGift,
            TargetSeat = seat,
            Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusAccess._status = _coreMatchParticipantsPlayersAccess._players[seat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    [ProgramAnswer("wenji")]
    internal void ResolveWenjiChoice(PromptChoice choice)
    {
        var f = (ProgramSkillFrame)_resolutionStackOperations._resolutionStack.Last();
        RequireLiuQi(f);
        var r = f.LiuQi!;
        var seat = r.Stage == LiuQiStage.ChooseRecipient ? f.OwnerSeat : r.RecipientSeat!.Value;
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != seat || !CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([choice], LiuQiChoices(f).Where(c => c.Id == choice.Id).ToArray()))
            throw new InvalidOperationException("Wenji lost its exact independent recipient authority.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        if (!_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f) || !_coreMatchParticipantsPlayersAccess._players[seat].IsAlive)
        {
            FinishLiuQi(f);
            return;
        }

        if (r.Stage == LiuQiStage.ChooseRecipient)
        {
            if (!_coreDragonBoatGeneralsOperations.WenjiEligibleGiftRecipients(f.OwnerSeat, f.SkillId).Any(p => p.Seat == choice.Targets.Single()))
                throw new InvalidOperationException("Wenji lost its legal gift recipient.");
            r = r with
            {
                RecipientSeat = choice.Targets.Single(),
                Stage = LiuQiStage.ChooseGift
            };
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { LiuQi = r });
            PublishWenjiChoice(f);
            return;
        }

        var id = choice.Cards.Single();
        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(id);
        r = r with
        {
            CardId = id,
            From = _cardZonesOperations._cardZones.GetLocation(id),
            Name = card.Kind,
            Stage = LiuQiStage.GiftChildren
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { LiuQi = r, PendingMovementContinuation = new(f.OwnerSeat, 0, null), Step = ResolutionFrameStep.ResolvingEffect });
        _coreHappyWeiYanGainDestinationsOperations.MoveNativeGivenCards(f.Id, r.RecipientSeat!.Value, f.OwnerSeat, [id], new(WenjiGiftReason),
            settlement => SettleWenjiGift(f.Id, settlement));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
    }

    private void SettleWenjiGift(long frameId, HappyWeiYanGainRequestSettlement settlement)
    {
        var frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frameId);
        var move = settlement.Movements.SingleOrDefault();
        var gift = frame.LiuQi! with
        {
            Before = settlement.SequenceBefore,
            After = move?.Sequence ?? settlement.SequenceBefore,
            GiftSettlement = settlement
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { LiuQi = gift });
        RequireLiuQi(frame);
        if (move is null || move.To != CardLocation.Hand(frame.OwnerSeat))
            return;

        _appliedResponseRules.Grant(frame, "ol:wenji", frame.OwnerSeat, null,
            new(new(forbid: true, actorSeat: frame.OwnerSeat, audience: ResponseRuleAudience.All, excludeActor: true),
                new(ResponseRelationMatchKind.ExactCardName, ExactNameKind: move.CardKind),
                AppliedResponseCaptureKind.NativeUse | AppliedResponseCaptureKind.ActionlessNativeUse |
                AppliedResponseCaptureKind.Counterspell,
                until:
                [
                    new(SkillStateBoundaryEvent.TurnEnded, SkillStateSubject.Owner, SkillStateBoundaryTiming.Before),
                    new(SkillStateBoundaryEvent.Death, SkillStateSubject.Owner, SkillStateBoundaryTiming.Before)
                ], actorMustBeTurnOwner: true, selfProvidedCounterspellOnly: true));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new WenjiGiftPaidEvent(frame.Id,
            gift.Source, gift.GameplayHash, gift.ActualTurn, gift.RecipientSeat!.Value, move.CardId, move.From, move.CardKind,
            settlement.SequenceBefore, move.Sequence));
    }
}
