#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterLouGuiMobileShiRuntime
{
    internal const string ShiLgGuanSha = ShiLouGuiComposition.GuanShaSkill;


    SkillProgramStepOutcome IShiLouGuiHost.ResolveJiYu(ProgramSkillFrame frame) => BeginShiLgJiYu(frame);
    SkillProgramStepOutcome IShiLouGuiHost.ResolveGuanSha(ProgramSkillFrame input)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(input.Id);
        if (f.ShiLouGui is not null)
            throw new InvalidOperationException("Shi Lou Gui restarted a running operation.");
        if (f.SkillId != ShiLgGuanSha || f.TriggerId != ShiLouGuiComposition.GuanShaTrigger || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive)
            return SkillProgramStepOutcome.Continue;

        // The native optional trigger reserves the limited use only upon acceptance.
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        var owned = _corePhysicalOwnedCardQueriesOperations.GetHand(owner).Select(card => card.Id).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(owner).Select(card => card.Id)).ToArray();
        foreach (var cardId in owned)
        {
            var card = _cardZonesOperations._cardZones.CardsAt(_cardZonesOperations._cardZones.GetLocation(cardId)).Single(item => item.Id == cardId);
            _corePhysicalMovementFacadesOperations.MoveCard(card, _cardZonesOperations._cardZones.GetLocation(cardId), CardLocation.DiscardPile, new(ShiLouGuiComposition.GuanShaReplaceReason));
        }

        var gained = new List<int>();
        var names = new HashSet<CardKind>();
        while (gained.Count < owned.Length)
        {
            var candidates = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile).Where(card => CardCatalog.Get(card.Kind).CategoryName == "基本牌").ToArray();
            if (candidates.Length == 0)
                break;
            var card = candidates[_randomOperations._random.Next(candidates.Length)];
            _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.DrawPile, CardLocation.Hand(f.OwnerSeat), new(ShiLouGuiComposition.GuanShaGainReason));
            gained.Add(card.Id);
            names.Add(CoreGameEngineAlternativeViewAsCostsRuntime.ProgramBasicCardName(card.Kind));
        }

        owner.GuanShaLimit = (_coreActualTurnProgressTurnNumberAccess._turnNumber, names.Count);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiLgGuanshaAppliedEvent(f.Id, f.OwnerSeat, _coreActualTurnProgressTurnNumberAccess._turnNumber, owned.Length, gained.Count, names.Count));
        _coreMatchLogOperations.AddLog("SkillTriggered", $"{(owner.Name)} 的“灌沙”将 {(owned.Length)} 张牌替换为 {(gained.Count)} 张随机基本牌，本回合手牌上限+{(names.Count)}。", f.OwnerSeat);
        return movements.AwaitBoundCardMovements(f.Id, f.OwnerSeat);
    }

    private IEnumerable<Card> Payable(CharacterState owner) =>
        _corePhysicalOwnedCardQueriesOperations.GetHand(owner).Where(card =>
            !moves.IsSelfHandCategoryDiscardForbidden(owner.Seat, card, CardLocation.Hand(owner.Seat), OwnedCardMoveIntent.Discard));

    private static ShiLgPhaseUse? Use(CharacterState owner, string skill, ActualDiscardRecoveryPhaseKey phase) =>
        owner.JiYuUses?.SingleOrDefault(state => state.Skill == skill && state.Phase == phase.Token &&
            state.Turn == phase.TurnNumber);

    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCondition, 68300, SkillProgramEffectOp.ResolveShiLgJiYu)]
    internal bool CanStartShiLgJiYu(CharacterState owner, string skill)
    {
        int refreshes = ShiLouGuiComposition.Refreshes(skill);
        if (refreshes < 0 || !owner.IsAlive || !Payable(owner).Any() ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            phase.ActorSeat != owner.Seat) return false;
        var last = Use(owner, skill, phase);
        return last is null || last is { HasGains: true, Waiting.Count: 0 } && last.Paid <= refreshes;
    }

    internal SkillProgramStepOutcome BeginShiLgJiYu(ProgramSkillFrame input)
    {
        var f = frames.ActiveProgram(input.Id);
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        if (f.ShiLouGui is not null || f.ActivationId != ShiLouGuiComposition.JiYuActivation ||
            !CanStartShiLgJiYu(owner, f.SkillId) || phases.Current() is not { } phase)
            throw new InvalidOperationException("JiYu requires a ready activation on its original Play phase.");
        frames.ReplaceTop(f = f with
        {
            ShiLouGui = new("jiyu", phase.TurnNumber, ShiLgStage.JiYuCost) { PhaseId = phase.Token }
        });
        PublishShiLg(f);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal void ApplyShiLgJiYuCost(ProgramSkillFrame f, int cardId)
    {
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        if (f.ShiLouGui is not { Stage: ShiLgStage.JiYuCost } receipt ||
            phases.Current() is not { } phase || phase.Token != receipt.PhaseId || phase.TurnNumber != receipt.ActualTurn ||
            !CanStartShiLgJiYu(owner, f.SkillId) || Payable(owner).SingleOrDefault(c => c.Id == cardId) is not { } card)
            throw new InvalidOperationException("JiYu requires a discardable hand card in its original Play phase.");

        int paid = (Use(owner, f.SkillId, phase)?.Paid ?? 0) + 1;
        var uses = owner.JiYuUses ??= [];
        uses.RemoveAll(entry => entry.Turn != phase.TurnNumber || entry.Phase == phase.Token && entry.Skill == f.SkillId);
        uses.Add(new(f.SkillId, phase.TurnNumber, phase.Token, paid, [], false));
        frames.ReplaceTop(f = f with
        {
            ShiLouGui = receipt with { Stage = ShiLgStage.JiYuPaid, CostKind = card.Kind },
            PendingMovementContinuation = new(f.OwnerSeat, 0, null)
        });
        discards.MoveProgram(f, owner.Seat, [cardId], new($"skill-program.{f.SkillId}.cost"));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
            new ShiLgJiYuCostPaidEvent(f.Id, f.OwnerSeat, phase.TurnNumber, phase.Token, cardId));
        ResumeShiLg(f.Id);
    }

    private void GainJiYu(ProgramSkillFrame frame, ShiLgReceipt receipt)
    {
        var owner = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat];
        if (receipt.CostKind is not { } cost || phases.Current() is not { } phase ||
            phase.Token != receipt.PhaseId || phase.TurnNumber != receipt.ActualTurn ||
            Use(owner, frame.SkillId, phase) is not { HasGains: false } active)
            throw new InvalidOperationException("JiYu lost its paid category and phase.");

        var category = CardCatalog.Get(cost).CategoryName;
        var gained = new List<Card>(2);
        foreach (var other in new[] { "基本牌", "锦囊牌", "装备牌" })
        {
            if (other == category) continue;
            var candidates = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile)
                .Where(card => CardCatalog.Get(card.Kind).CategoryName == other).ToArray();
            if (candidates.Length > 0) gained.Add(candidates[_randomOperations._random.Next(candidates.Length)]);
        }
        var ids = Array.AsReadOnly(gained.Select(c => c.Id).ToArray());
        owner.JiYuUses![owner.JiYuUses.IndexOf(active)] = active with { Waiting = ids, HasGains = ids.Count != 0 };
        frames.ReplaceTop(frame with { ShiLouGui = receipt with { Stage = ShiLgStage.JiYuGranted, GainedIds = ids } });
        int ordinal = 0;
        foreach (var card in gained)
        {
            _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.DrawPile,
                CardLocation.Hand(owner.Seat), new($"skill-program.{frame.SkillId}.gain"));
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                new ShiLgJiYuGainedEvent(frame.Id, owner.Seat, receipt.ActualTurn, receipt.PhaseId, card.Id, ++ordinal));
        }
        _coreMatchLogOperations.AddLog("SkillTriggered", $"{owner.Name} 发动【急御】，弃置一张手牌并获得了{gained.Count}张牌。", owner.Seat);
    }

    internal IReadOnlyList<PromptChoice> ShiLgChoices(ProgramSkillFrame f)
    {
        var r = f.ShiLouGui!;
        if (_coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive)
            return[];
        switch (r.Operation, r.Stage)
        {
            case ("jiyu", ShiLgStage.JiYuCost):
                return Payable(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat]).Select(card => new PromptChoice(new($"shi-lou-gui.{(f.Id)}.cost.{(card.Id)}"), $"弃置这张手牌（{(DescribeShiLgCard(card))}）", [card.Id], [], new Dictionary<string, string> { ["program-action"] = ShiLouGuiComposition.ProgramAction, ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture), ["branch"] = "cost", ["card-id"] = card.Id.ToString(CultureInfo.InvariantCulture), })).ToArray();
            default:
                return[];
        }
    }

    internal static string DescribeShiLgCard(Card card) => CardCatalog.Get(card.Kind).DisplayName + $"{(card.Suit)}{(card.Rank)}";
    internal void PublishShiLg(ProgramSkillFrame f)
    {
        var choices = ShiLgChoices(f);
        if (choices.Count == 0)
        {
            FinishShiLgOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
            return;
        }

        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, "急御：选择要弃置的手牌。", choices.SelectMany(choice => choice.Cards).Distinct().ToArray(), choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = f.OwnerSeat,
            Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer(ShiLouGuiComposition.ProgramAction)]
    internal void AnswerShiLg(PromptChoice selected)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { ShiLouGui: { } r } f || _corePendingDecisionPolicyPipelineOperations._pendingDecision is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } pending || pending.PlayerSeat != f.OwnerSeat || pending.SkillPrompt?.SkillId != f.SkillId || !ShiLgChoices(f).Any(choice => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([choice], [selected])))
            throw new InvalidOperationException("Shi Lou Gui choice lost its current frame or legal branch.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { Step = ResolutionFrameStep.ResolvingEffect });
        switch (r.Operation, selected.Parameters["branch"])
        {
            case ("jiyu", "cost")when int.TryParse(selected.Parameters["card-id"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cardId):
                ApplyShiLgJiYuCost(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id), cardId);
                return;
            default:
                throw new InvalidOperationException("Shi Lou Gui answered an incompatible operation branch.");
        }
    }

    internal void FinishShiLgOperation(ProgramSkillFrame f)
    {
        _coreRuntimeOperations.ReplaceRuntimeTop(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id)with { ShiLouGui = null });
        _coreSkillProgramsOperations.FinishProgramSkill(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id), true);
    }

    internal bool DrainShiLg(ProgramSkillFrame f) => _coreProgramContinuationsOperations.TryBeginProgramChildWindows(f.Id, PostEventContinuation.AwaitedProgramMovement);
    [ProgramContinuation(ProgramContinuationKind.Resume, 68300)]
    internal bool ResumeShiLg(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { ShiLouGui: not null } f || f.Id != id)
            return false;
        if (DrainShiLg(_coreProgramLifecycleOperations.GetActiveProgramFrame(id)))
            return true;
        f = frames.ActiveProgram(id);
        if (f.ShiLouGui is { Stage: ShiLgStage.JiYuPaid or ShiLgStage.JiYuGranted } receipt)
        {
            var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
            if (receipt.Stage == ShiLgStage.JiYuPaid && owner.IsAlive && _coreMatchOutcomeStatusWinnerAccess._winner == Winner.None)
            {
                GainJiYu(f, receipt);
                if (DrainShiLg(frames.ActiveProgram(id))) return true;
            }
            frames.ReplaceTop(frames.ActiveProgram(id) with { PendingMovementContinuation = null });
            FinishShiLgOperation(frames.ActiveProgram(id));
            return true;
        }
        PublishShiLg(f);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 68300)]
    internal bool ReturnShiLgMovement(ProgramSkillFrame f) => f.ShiLouGui is not null && ResumeShiLg(f.Id);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 925802)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 925802)]
    internal bool DrainIssuedJiYu(ProgramSkillFrame frame) =>
        frame.ShiLouGui?.Stage is ShiLgStage.JiYuPaid or ShiLgStage.JiYuGranted;

    // ---- AI -------------------------------------------------------------------
    [ProgramAiChoice(SkillProgramEffectOp.ResolveShiLgJiYu)]
    internal PromptChoice ChooseShiLgJiYuAi(PendingDecision decision, ProgramSkillFrame f) => decision.Choices[0];
}
