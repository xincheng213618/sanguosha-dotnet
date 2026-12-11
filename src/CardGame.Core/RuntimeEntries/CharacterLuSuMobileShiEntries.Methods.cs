#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CharacterLuSuMobileShiEntries
{
    internal bool AdvanceShiLsChildren() => _resolve().AdvanceShiLsChildren();
    internal void AnswerShiLs(PromptChoice choice) => _resolve().AnswerShiLs(choice);
    internal IReadOnlyList<Card> AppendShiLsPlayableCards(CharacterState actor, IReadOnlyList<Card> own) => _resolve().AppendShiLsPlayableCards(actor, own);
    internal SkillProgramStepOutcome BeginShiLs(ProgramSkillFrame input, SkillProgramEffectOp op) => _resolve().BeginShiLs(input, op);
    internal bool CanActivateShiLs(ProgramActivationLegalityContext c) => _resolve().CanActivateShiLs(c);
    internal bool CanOfferShiLs(ProgramTriggerCandidate c, SkillProgramTrigger t, ProgramSkillWindowContext w) => _resolve().CanOfferShiLs(c, t, w);
    internal void CaptureShiLsAuthorizedAction(IGameEvent fact) => _resolve().CaptureShiLsAuthorizedAction(fact);
    internal void CaptureShiLsUsePayment(CardMovementBatchContext b) => _resolve().CaptureShiLsUsePayment(b);
    internal PromptChoice ChooseShiLs(PendingDecision p, ProgramSkillFrame f) => _resolve().ChooseShiLs(p, f);
    internal IReadOnlyList<ProgramTriggerCandidate> CollectShiLsIssuedMovementCandidates(CardMovementBatchContext batch) => _resolve().CollectShiLsIssuedMovementCandidates(batch);
    internal void CollectWindow_CollectShiLsIssuedMovementCandidates(CardMovementBatchContext batch, List<ProgramTriggerCandidate> result) => _resolve().CollectWindow_CollectShiLsIssuedMovementCandidates(batch, result);
    internal bool ContinueShiLs(long id) => _resolve().ContinueShiLs(id);
    internal bool DrainShiLs(long id) => _resolve().DrainShiLs(id);
    internal Card? FindShiLsPlayableCard(CharacterState actor, int id) => _resolve().FindShiLsPlayableCard(actor, id);
    internal void FinishShiLs(ProgramSkillFrame f) => _resolve().FinishShiLs(f);
    internal bool HasShiLsHandView(int actor, int provider) => _resolve().HasShiLsHandView(actor, provider);
    internal bool HasShiLsUsePaymentTail(CardUseFrame use, RecoveryPaidCardUseContinuation continuation) => _resolve().HasShiLsUsePaymentTail(use, continuation);
    internal bool IsShiLsAuthorizedResponseMaterial(CardActionContext action, CardActionCost cost) => _resolve().IsShiLsAuthorizedResponseMaterial(action, cost);
    internal bool IsShiLsAutonomousResponse(CardActionContext a) => _resolve().IsShiLsAutonomousResponse(a);
    internal bool IsShiLsHandAccess(CharacterState actor, int id) => _resolve().IsShiLsHandAccess(actor, id);
    internal bool IsShiLsHandAccess2(int actor, int id) => _resolve().IsShiLsHandAccess(actor, id);
    internal bool IsShiLsUsePaymentBatch(CardUseFrame use, CardMovementBatchContext b) => _resolve().IsShiLsUsePaymentBatch(use, b);
    internal bool IssuedShiLsRefill(ProgramTriggerCandidate c, ProgramSkillWindowContext w) => _resolve().IssuedShiLsRefill(c, w);
    internal bool KeepShiLsPaid(ProgramSkillFrame f) => _resolve().KeepShiLsPaid(f);
    internal IEnumerable<ShiLsHandGrantEvent> LiveShiLsGrants() => _resolve().LiveShiLsGrants();
    internal IReadOnlyList<ProgramPublicRuleStateSnapshot> MobileShiLuSuPublicStates(CharacterState owner, string id) => _resolve().MobileShiLuSuPublicStates(owner, id);
    internal CardActionContext NormalizeShiLsResponseAction(CardActionContext a) => _resolve().NormalizeShiLsResponseAction(a);
    internal PendingDecision? ProjectShiLsCardSelection(PendingDecision decision, ProgramSkillFrame f) => _resolve().ProjectShiLsCardSelection(decision, f);
    internal void PublishShiLs(ProgramSkillFrame f) => _resolve().PublishShiLs(f);
    internal void ReturnShiLsDraw(ProgramSkillFrame input, NativeDrawOutcome outcome) => _resolve().ReturnShiLsDraw(input, outcome);
    internal bool ReturnShiLsMovement(ProgramSkillFrame f) => _resolve().ReturnShiLsMovement(f);
    internal IReadOnlyList<Card> ShiLsAuthorizedHandCards(CharacterState actor) => _resolve().ShiLsAuthorizedHandCards(actor);
    internal bool ShiLsChildSuffix(int i) => _resolve().ShiLsChildSuffix(i);
    internal IReadOnlyList<PromptChoice> ShiLsChoices(ProgramSkillFrame f) => _resolve().ShiLsChoices(f);
    internal IReadOnlyList<PromptChoice> ShiLsDiscardChoices(ProgramSkillFrame f) => _resolve().ShiLsDiscardChoices(f);
    internal bool ShiLsDyingChild() => _resolve().ShiLsDyingChild();
    internal bool ShiLsFirstChild(ProgramSkillFrame f, ResolutionFrame child) => _resolve().ShiLsFirstChild(f, child);
    internal bool ShiLsMovementProof(ProgramSkillFrame f, SkillProgramEffect? e, ProgramMovementContinuation p) => _resolve().ShiLsMovementProof(f, e, p);
    internal ProgramSkillFrame? ShiLsObserverRoot() => _resolve().ShiLsObserverRoot();
    internal bool ShiLsRecastBan(ProgramLegalActionQuery q) => _resolve().ShiLsRecastBan(q);
    internal ShiLsHandGrantEvent? ShiLsRefillGrant(int owner, string skillId, string instance, CardMovementBatchContext? batch) =>
        _resolve().ShiLsRefillGrant(owner, skillId, instance, batch);
    internal bool ShiLsUseMaterialsMatch(CardUseFrame use, CardMovementBatchContext b) => _resolve().ShiLsUseMaterialsMatch(use, b);
    internal bool TryShiLsHandLocation(CharacterState actor, Card card, scoped out CardLocation from) => _resolve().TryShiLsHandLocation(actor, card, out from);
    internal IEnumerable<ShiLsHandGrantEvent> UnexpiredShiLsGrants() => _resolve().UnexpiredShiLsGrants();
    internal bool ValidShiLs(ProgramSkillFrame f) => _resolve().ValidShiLs(f);
    internal void ValidateShiLsUsePayment(CardUseFrame use) => _resolve().ValidateShiLsUsePayment(use);
}
