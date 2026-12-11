#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;

internal sealed partial class CoreGameEngineForeignPublicPileSlashesRuntime
{
    internal const string RequestedSlash = "public-pile-requested-slash";
    internal const string ForcedSlash = "public-pile-forced-slash";

    // In a request the original actor and target are fixed. Only their two piles
    // can fund this Slash, even when other seats have the same skill.
    private IEnumerable<(CardConversionSource Source, IReadOnlyList<Card> Pile, int Count)> PaymentOffers(
        CharacterState actor, CharacterState target, bool ignoreDistance, bool countsTowardLimit)
    {
        foreach (var owner in new[] { actor, target })
        {
            if (EligiblePile(actor, owner) is not { } pile)
                continue;
            foreach (var binding in Bindings(actor.Seat, owner.Seat))
            {
                var source = new CardConversionSource(binding.Source.SkillId, binding.Policy.Id, owner.Seat, binding.Source.SkillInstanceId);
                if (_coreNativeTargetLegalityOperations.CanUseVirtualSlashTarget(actor, target, CardKind.Slash,
                    physicalSuit: Suit.None, physicalCardIds: [], ignoreDistance: ignoreDistance,
                    conversionSource: source, countsTowardLimit: countsTowardLimit))
                    yield return (source, pile, Cost(actor.Seat, owner.Seat));
            }
        }
    }

    private static IEnumerable<int[]> Selections(IReadOnlyList<Card> pile, int count)
    {
        for (var i = 0; i < pile.Count; i++)
        {
            if (count == 1)
                yield return [pile[i].Id];
            else
                for (var j = i + 1; j < pile.Count; j++)
                    yield return [pile[i].Id, pile[j].Id];
        }
    }

    private IEnumerable<PromptChoice> RequestPayments(CharacterState actor, CharacterState target, long frameId,
        bool? qinglong, ProgramSlashRequestIdentity? request = null)
    {
        var marker = request is not null ? "program-action" : qinglong == true ? "action" : "response";
        foreach (var (source, pile, count) in PaymentOffers(actor, target, request?.Spec.IgnoreDistance ?? true,
                     request?.Spec.CountsTowardSlashLimit ?? false))
        foreach (var cards in Selections(pile, count))
        {
            var parameters = new Dictionary<string, string>
            {
                [marker] = request is null ? ForcedSlash : RequestedSlash,
                ["frame-id"] = frameId.ToString(CultureInfo.InvariantCulture),
                ["output-kind"] = nameof(CardKind.Slash)
            };
            if (request is not null)
            {
                parameters["instruction-index"] = request.InstructionIndex.ToString(CultureInfo.InvariantCulture);
                parameters["issuance-slot"] = request.IssuanceSlot.ToString(CultureInfo.InvariantCulture);
            }
            CoreGameEngineCardConversionsRuntime.AddConversionParameters(parameters, source);
            var cardNames = cards.Select(id => pile.Single(card => card.Id == id).DisplayName);
            var skill = _contentRegistryOperations._contentRegistry.GetSkill(source.SkillId);
            yield return new(new ChoiceId($"pile-slash.{marker}.{frameId}.{source.SkillInstanceId}.{source.BindingId}.{target.Seat}.{string.Join(".", cards)}"),
                $"发动【{skill.Name}】，移去{string.Join("、", cardNames)}，视为对{target.Name}使用【杀】。",
                cards, [target.Seat], parameters);
        }
    }

    internal IEnumerable<PromptChoice> RequestedPileSlashes(ProgramSkillFrame frame, int actorSeat, IReadOnlyList<int> targets)
    {
        if (_slashRequests.GetOffer(frame, actorSeat) is not { } request)
            yield break;
        var players = _coreMatchParticipantsPlayersAccess._players;
        foreach (var target in targets.Intersect(_slashRequests.GetTargets(frame, actorSeat)))
            foreach (var choice in RequestPayments(players[actorSeat], players[target], frame.Id, null, request))
                yield return choice;
    }

    private static void RequireCurrentPayment(PromptChoice selected, PendingDecision prompt, IEnumerable<PromptChoice> candidates)
    {
        if (!prompt.Choices.Any(item => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([item], [selected])) ||
            !candidates.Any(item => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([item], [selected])))
            throw new InvalidOperationException("A requested pile Slash lost its current source, payment or original target.");
    }

    [ProgramAnswer(RequestedSlash)]
    internal void ResolveRequestedPileSlash(PromptChoice selected)
    {
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not { Kind: DecisionKind.ProgramTrigger } prompt ||
            _resolutionStackOperations._resolutionStack.LastOrDefault() is not ProgramSkillFrame frame ||
            selected.Targets is not [var target])
            throw new InvalidOperationException("The public pile Slash has no active request.");
        RequireCurrentPayment(selected, prompt, RequestedPileSlashes(frame, prompt.PlayerSeat, [target]));
        var source = CoreGameEngineCardConversionsRuntime.RequireConversionSource(selected);
        var acceptance = _slashRequests.Accept(frame, prompt.PlayerSeat, target);
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        IssuePileSlash(_coreMatchParticipantsPlayersAccess._players[prompt.PlayerSeat], source, selected.Cards,
            selected.Targets, acceptance.Identity.Spec.CountsTowardSlashLimit, acceptance);
    }

    internal bool HasQinglongPileSlash(CharacterState actor, CharacterState target) =>
        _coreNativeQinglongOperations.CanUseQinglongCrescentBladeTarget(actor, target, CardKind.Slash, null, false, Suit.None, 0, []) &&
        PaymentOffers(actor, target, ignoreDistance: true, countsTowardLimit: false).Any();

    internal IEnumerable<PromptChoice> ForcedPileSlashes(CharacterState actor, CharacterState target, long frameId, bool qinglong)
    {
        if (qinglong)
        {
            if (_coreNativeCardContinuationCursorsOperations.ActiveQinglongCrescentBlade is not { } blade ||
                blade.Attack.ResolutionId != frameId || blade.Attack.SourceSeat != actor.Seat || blade.Attack.TargetSeat != target.Seat ||
                !CoreNativeDamageHandlesRuntime.SameAttackOwner(_coreActiveNativeAttackQueriesOperations.ActiveCardAttack, blade.Attack) ||
                !HasQinglongPileSlash(actor, target))
                return [];
        }
        else if (_coreNativeCardContinuationCursorsOperations.ActiveBorrowedSword is not { ActiveAttack: null } borrowed ||
                 borrowed.ResolutionId != frameId || borrowed.WeaponOwnerSeat != actor.Seat || borrowed.SlashTargetSeat != target.Seat ||
                 _coreNativeBorrowedSwordOperations.GetWeapon(actor) is null ||
                 !_coreNativeBorrowedSwordOperations.IsLegalBorrowedSwordSlashTarget(actor, target, CardKind.Slash, Suit.None, false, null, 0, []))
            return [];
        return RequestPayments(actor, target, frameId, qinglong);
    }

    internal void ResolveForcedPileSlash(PromptChoice selected, bool advance)
    {
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not { } prompt ||
            prompt.Kind is not (DecisionKind.QinglongCrescentBlade or DecisionKind.RespondSlash) ||
            selected.Targets is not [var seat] || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seat) ||
            !long.TryParse(selected.Parameters.GetValueOrDefault("frame-id"), CultureInfo.InvariantCulture, out var frameId))
            throw new InvalidOperationException("A forced pile Slash lost its original prompt.");
        var qinglong = prompt.Kind == DecisionKind.QinglongCrescentBlade;
        var actor = _coreMatchParticipantsPlayersAccess._players[prompt.PlayerSeat];
        var target = _coreMatchParticipantsPlayersAccess._players[seat];
        RequireCurrentPayment(selected, prompt, ForcedPileSlashes(actor, target, frameId, qinglong));
        var source = CoreGameEngineCardConversionsRuntime.RequireConversionSource(selected);
        var borrowed = qinglong ? null : _coreNativeCardContinuationCursorsOperations.ActiveBorrowedSword;
        if (qinglong)
            _coreNativeCardContinuationCursorsOperations.ActiveQinglongCrescentBlade = null;
        else
            _coreNativeResponseWindowsOperations.PopResponseWindow(frameId);
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreNativeCardUseFramesOperations.SetCardUseStep(frameId, ResolutionFrameStep.ResolvingEffect);
        if (borrowed is not null)
        {
            borrowed.AwaitingSlashChoice = false;
            borrowed.SlashCardId = 0;
            borrowed.EffectiveSlashKind = CardKind.Slash;
        }
        else
        {
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                new QinglongCrescentBladeResolvedEvent(frameId, actor.Seat, target.Seat, Used: true, SlashCardIds: [], EffectiveSlashKind: CardKind.Slash));
            _coreQinglongInsertionOperations.SuspendContinuationForQinglongFollowup(frameId);
        }
        IssuePileSlash(actor, source, selected.Cards, selected.Targets, countsTowardLimit: !qinglong, borrowed: borrowed);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
        if (advance)
            _kernelCoreGameEngineRuntimeOperations.AdvanceToHumanBoundary();
    }
}
