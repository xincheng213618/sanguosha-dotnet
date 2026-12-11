using System.Globalization;
using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed partial class ClanXunChenRuntime
{
    private IEnumerable<CharacterState> Others(int owner) =>
        participants.Players.Where(player => player.IsAlive && player.Seat != owner);

    private IEnumerable<CharacterState> Clansmen(int owner) => participants.Players.Where(player => player.IsAlive &&
        (player.Seat == owner || registry._contentRegistry.Generals.GetValueOrDefault(player.General.Id)?.CharacterId is
            "character:xun-chen" or "character:xun-yu" or "character:xun-you" or "character:xun-shuang" or
            "character:xun-cai" or "character:xun-shu" or "character:xun-can" or "character:xun-guan"));

    private IReadOnlyList<ClanXunChenMaterial> PaymentOptions(int target)
    {
        var locations = new[] { CardLocation.Hand(target), CardLocation.Equipment(target) };
        return locations.SelectMany(location => zones.CardsAt(location)
            .Where(card => !card.IsGeneralWeapon && !boundCards.ForeignDiscardPrevented(target, card, location, OwnedCardMoveIntent.Transfer))
            .Select(card => new ClanXunChenMaterial(card.Id, location, zoneEntries.CurrentEntry(location, card.Id) ??
                throw new InvalidOperationException("The offered card lacks a zone entry.")))).ToArray();
    }

    private int MinimumPayment(CharacterState target, int available) => Math.Min(available,
        (zones.Count(CardLocation.Equipment(target.Seat)) + zones.Count(CardLocation.Judgment(target.Seat)) > 0 ? 1 : 0) +
        (wounded.IsRuleWounded(target) ? 1 : 0) +
        (target.HasHpValue && target.Hp < zones.Count(CardLocation.Hand(target.Seat)) ? 1 : 0));

    private IEnumerable<IGrouping<string, SkillGrant>> LockedSkills(int owner)
    {
        var actor = participants.At(owner);
        return skills.EnabledRuntimeSkillGrants(actor).Where(grant => SkillStateMatcher.IsCharacter(grant) &&
            content.SkillTags(grant.SkillId).HasFlag(SkillTag.Locked) && skills.HasRuntimeSkillInstance(actor, grant.SkillId, grant.SkillInstanceId))
            .GroupBy(grant => grant.SkillId, StringComparer.Ordinal);
    }

    private bool StartNext(ProgramSkillFrame frame)
    {
        var state = frame.ClanXunChen!;
        if (state.ExchangePending && HasLiveSource(state.Source) && Others(frame.OwnerSeat).Any())
        {
            BeginExchange(frame);
            return true;
        }
        if (state.ClanPending && state.ClanSource is { } source && HasLiveSource(source) && StillThere(state.Material))
        {
            BeginClanCost(frame);
            return true;
        }
        Store(frame, null);
        return false;
    }

    private void BeginExchange(ProgramSkillFrame frame) => Offer(Store(frame, frame.ClanXunChen! with
    { ExchangePending = false, Stage = ClanXunChenStage.ExchangeTarget }));

    private void BeginClanCost(ProgramSkillFrame frame) => Offer(Store(frame, frame.ClanXunChen! with
    { ClanPending = false, Stage = ClanXunChenStage.ClanCost }));

    private static string FrameKey(ProgramSkillFrame frame) => frame.Id.ToString(CultureInfo.InvariantCulture);

    private static PromptChoice Choice(ProgramSkillFrame frame, string verb, string description,
        IReadOnlyList<int>? cards = null, IReadOnlyList<int>? targets = null, string? skillId = null)
    {
        var parameters = new Dictionary<string, string>
        {
            ["program-action"] = ProgramAction, ["frame-id"] = FrameKey(frame), ["verb"] = verb
        };
        if (skillId is not null) parameters["lost-skill"] = skillId;
        return new(new($"{ProgramAction}.{FrameKey(frame)}.{verb}.{cards?.FirstOrDefault()}.{targets?.FirstOrDefault()}.{skillId}"),
            description, cards ?? [], targets ?? [], parameters);
    }

    private IReadOnlyList<PromptChoice> Choices(ProgramSkillFrame frame)
    {
        var state = frame.ClanXunChen!;
        switch (state.Stage)
        {
            case ClanXunChenStage.Order:
                return [Choice(frame, "exchange-first", "先三恇"), Choice(frame, "clan-first", "先蹈节")];
            case ClanXunChenStage.ExchangeTarget:
                return Others(frame.OwnerSeat).Select(target => Choice(frame, "counterpart", target.Name, targets: [target.Seat])).ToArray();
            case ClanXunChenStage.ExchangePayment:
                var selected = state.Payment.Select(card => card.CardId).ToHashSet();
                var options = PaymentOptions(state.Counterpart).Select(material => selected.Contains(material.CardId)
                    ? Choice(frame, "remove", $"取消【{MaterialCard(material).DisplayName}】", [material.CardId])
                    : Choice(frame, "pick", $"选择【{MaterialCard(material).DisplayName}】", [material.CardId])).ToList();
                if (state.Payment.Count >= state.MinimumPayment) options.Add(Choice(frame, "pay", "确认交牌"));
                return options;
            case ClanXunChenStage.ClanCost:
                var costs = LockedSkills(frame.OwnerSeat).Select(group => Choice(frame, "lose-skill",
                    $"失去【{content.SkillName(group.Key)}】", skillId: group.Key)).ToList();
                if (participants.At(frame.OwnerSeat).HasHpValue) costs.Insert(0, Choice(frame, "lose-hp", "失去一点体力"));
                return costs;
            case ClanXunChenStage.ClanRecipient:
                return Clansmen(frame.OwnerSeat).Select(target => Choice(frame, "clansman", target.Name, targets: [target.Seat])).ToArray();
            default:
                throw new InvalidOperationException("The clan completion is not waiting for a choice.");
        }
    }

    private Card MaterialCard(ClanXunChenMaterial material) =>
        zones.CardsAt(material.Location).Single(card => card.Id == material.CardId);

    private void Offer(ProgramSkillFrame frame)
    {
        var state = frame.ClanXunChen!;
        var payer = state.Stage == ClanXunChenStage.ExchangePayment ? state.Counterpart : frame.OwnerSeat;
        var (skill, description) = state.Stage switch
        {
            ClanXunChenStage.Order => (Sankuang, "选择先结算的技能。"),
            ClanXunChenStage.ExchangeTarget => (Sankuang, "选择一名其他角色。"),
            ClanXunChenStage.ExchangePayment => (Sankuang, $"至少交出 {state.MinimumPayment} 张手牌或装备。已选 {state.Payment.Count} 张。"),
            ClanXunChenStage.ClanCost => (Daojie, "选择一项费用。"),
            ClanXunChenStage.ClanRecipient => (Daojie, "选一名同族角色获得原牌。"),
            _ => throw new InvalidOperationException("The clan completion is not ready to publish a choice.")
        };
        var choices = Choices(frame);
        if (choices.Count == 0) throw new InvalidOperationException("The clan completion lacks a legal choice.");
        var name = content.SkillName(skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, payer, description,
            choices.SelectMany(choice => choice.Cards).Distinct().ToArray(),
            choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), Choices = choices, IsPrivate = true,
            SkillPrompt = new(skill, name, name, description)
        }, participants.At(payer).IsHuman);
        publish.AdvanceRulesAndPublishState();
    }

    [ProgramAnswer(ProgramAction)]
    private void Answer(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame { ClanXunChen: { } state } frame || !IsOriginal(frame) ||
            prompts.Current?.PlayerSeat != (state.Stage == ClanXunChenStage.ExchangePayment ? state.Counterpart : frame.OwnerSeat) ||
            !Choices(frame).Any(choice => choice.Id == selected.Id && choice.Cards.SequenceEqual(selected.Cards) &&
                choice.Targets.SequenceEqual(selected.Targets) && choice.Parameters.OrderBy(pair => pair.Key).SequenceEqual(selected.Parameters.OrderBy(pair => pair.Key))))
            throw new InvalidOperationException("The clan completion accepts only its active participant's exact choice.");

        prompts.Clear();
        switch (selected.Parameters["verb"])
        {
            case "exchange-first": BeginExchange(frame); return;
            case "clan-first": BeginClanCost(frame); return;
            case "counterpart": ChooseCounterpart(frame, selected.Targets.Single()); return;
            case "pick":
                var material = PaymentOptions(state.Counterpart).Single(card => card.CardId == selected.Cards.Single());
                Offer(Store(frame, state with { Payment = state.Payment.Append(material).ToArray() }));
                return;
            case "remove":
                Offer(Store(frame, state with { Payment = state.Payment.Where(card => card.CardId != selected.Cards.Single()).ToArray() }));
                return;
            case "pay": PayExchange(frame); return;
            case "lose-hp": PayClanCost(frame, null); return;
            case "lose-skill": PayClanCost(frame, selected.Parameters["lost-skill"]); return;
            case "clansman": Deliver(frame, selected.Targets.Single(), Daojie); return;
            default: throw new InvalidOperationException("Unknown clan completion choice.");
        }
    }

    private void ChooseCounterpart(ProgramSkillFrame frame, int target)
    {
        _firstCounterparts.TryAdd(frame.OwnerSeat, target);
        var available = PaymentOptions(target).Count;
        if (available == 0)
        {
            FinishOrContinue(frame);
            return;
        }
        Offer(Store(frame, frame.ClanXunChen! with
        {
            Counterpart = target, MinimumPayment = MinimumPayment(participants.At(target), available),
            Stage = ClanXunChenStage.ExchangePayment
        }));
    }

    private void PayExchange(ProgramSkillFrame frame)
    {
        var state = frame.ClanXunChen!;
        var allowed = PaymentOptions(state.Counterpart).ToHashSet();
        if (state.Payment.Count < state.MinimumPayment || state.Payment.Select(card => card.CardId).Distinct().Count() != state.Payment.Count ||
            state.Payment.Any(card => !allowed.Contains(card)))
            throw new InvalidOperationException("The clan exchange lost its original legal physical payment.");
        if (state.Payment.Count == 0)
        {
            FinishOrContinue(frame);
            return;
        }

        Store(frame, state with { Stage = ClanXunChenStage.ExchangePaid });
        var ids = state.Payment.Select(card => card.CardId).ToArray();
        var recipient = CardLocation.Hand(frame.OwnerSeat);
        var completion = givenCards.CompletionRecords(frame.Id, state.Counterpart, frame.OwnerSeat, ids, movements.Sequence,
            (_, records) =>
            {
                var active = frames.ActiveProgram(frame.Id);
                Store(active, active.ClanXunChen! with
                { Paid = records.Count(move => move.To == recipient && ids.Contains(move.CardId)) >= Math.Max(1, state.MinimumPayment) });
            });
        movements.MoveMultipleSources(ids, recipient, new("skill-program.clan-xun-chen.exchange-payment"),
            CardMovementDisclosure.Unspecified, completion);
        if (!movementWindows.Begin(frame.Id, frame.OwnerSeat)) CompleteChild(frame.Id);
    }

    private void PayClanCost(ProgramSkillFrame frame, string? skillId)
    {
        var state = frame.ClanXunChen!;
        var source = state.ClanSource ?? throw new InvalidOperationException("The clan cost lost its original skill source.");
        if (!HasLiveSource(source) || !StillThere(state.Material))
        {
            FinishOrContinue(frame);
            return;
        }

        Store(frame, state with { Stage = ClanXunChenStage.ClanPaid });
        if (skillId is not null)
        {
            var skill = LockedSkills(frame.OwnerSeat).Single(group => group.Key == skillId);
            var payment = new SkillStateSpec(SkillStateAction.Lose, new SkillStateMatch(grantIds: skill.Select(grant => grant.GrantId).ToArray()));
            var effectSource = new CardUseEffectSource(source.SkillId, source.BindingId, source.OwnerSeat, source.SkillInstanceId);
            if (skillChanges.IssueSkillState(new(frame.Id, 0, effectSource, CardActionId: state.ActionId), frame.OwnerSeat, payment) != 1)
                throw new InvalidOperationException("The clan cost did not remove the selected locked skill.");
        }
        else if (hpCosts.ApplyProgramHpLoss(frame.Id, Daojie, frame.OwnerSeat, 1) == SkillProgramStepOutcome.AwaitChild)
        {
            return;
        }
        CompleteChild(frame.Id);
    }

    private void Deliver(ProgramSkillFrame frame, int recipient, string skillId)
    {
        var state = frame.ClanXunChen!;
        if (state.Material is not { } material || !StillThere(material) || !participants.At(recipient).IsAlive)
        {
            FinishOrContinue(frame);
            return;
        }

        Store(frame, state with { Stage = ClanXunChenStage.Delivery });
        var parent = (ProgramCardTriggerWindowFrame)frames.ParentOf(frame.Id)!;
        Action<long, IReadOnlyList<CardMovementRecord>>? capture = material.Location == CardLocation.Processing &&
            frames.Find(parent.ParentFrameId) is CardUseFrame { Action: { } action } use && action.ActionId == state.ActionId
            ? (_, records) => nativeClaims.CaptureDelivery(use.Id, records) : null;
        movements.MoveMultipleSources([material.CardId], CardLocation.Hand(recipient), new($"skill-program.{skillId}.completed-card"),
            CardMovementDisclosure.FaceUp, capture);
        if (!movementWindows.Begin(frame.Id, frame.OwnerSeat)) CompleteChild(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 78230)]
    private bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { ClanXunChen: { } state } frame || frame.Id != id ||
            state.Stage is not (ClanXunChenStage.ExchangePaid or ClanXunChenStage.ClanPaid or ClanXunChenStage.Delivery))
            return false;
        CompleteChild(id);
        return true;
    }

    private void CompleteChild(long id)
    {
        var frame = frames.ActiveProgram(id);
        if (!IsOriginal(frame)) throw new InvalidOperationException("The clan skill lost the original accepted use on return.");
        var state = frame.ClanXunChen!;
        if (state.Stage == ClanXunChenStage.ClanPaid)
        {
            if (hpWindows.TryBeginHpChangedProgramWindow(id, PostEventContinuation.Program) ||
                skillWindows.TryBeginAdvancedSkillsChanged(id) || movementWindows.Begin(id, frame.OwnerSeat))
                return;
            if (participants.At(frame.OwnerSeat).IsAlive && StillThere(state.Material))
            {
                Offer(Store(frame, state with { Stage = ClanXunChenStage.ClanRecipient }));
                return;
            }
        }
        if (state.Stage == ClanXunChenStage.ExchangePaid && state.Paid)
        {
            Deliver(frame, state.Counterpart, Sankuang);
            return;
        }
        FinishOrContinue(frame);
    }

    private void FinishOrContinue(ProgramSkillFrame frame)
    {
        if (!StartNext(frame)) frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 78230)]
    private bool FinishPaidSkill(ProgramSkillFrame frame) => frame.ClanXunChen is { Stage: ClanXunChenStage.ClanPaid or ClanXunChenStage.ClanRecipient or ClanXunChenStage.Delivery } &&
        IsOriginal(frame);

    [ProgramAiChoice(SkillProgramEffectOp.ResolveClanXunChenCompletion)]
    private PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        var choices = decision.Choices;
        var state = frame.ClanXunChen!;
        var actor = participants.At(frame.OwnerSeat);
        return state.Stage switch
        {
            ClanXunChenStage.Order => choices.Single(choice => choice.Parameters["verb"] == "clan-first"),
            ClanXunChenStage.ExchangeTarget => choices.OrderByDescending(choice =>
                MinimumPayment(participants.At(choice.Targets.Single()), PaymentOptions(choice.Targets.Single()).Count)).First(),
            ClanXunChenStage.ExchangePayment => choices.FirstOrDefault(choice => choice.Parameters["verb"] == "pay") ?? choices.First(choice => choice.Parameters["verb"] == "pick"),
            ClanXunChenStage.ClanCost when actor.Hp > 1 => choices.First(),
            ClanXunChenStage.ClanCost => choices.FirstOrDefault(choice => choice.Parameters.GetValueOrDefault("lost-skill") == Beishi)
                ?? choices.FirstOrDefault(choice => choice.Parameters["verb"] == "lose-skill") ?? choices.First(),
            ClanXunChenStage.ClanRecipient => choices.FirstOrDefault(choice => choice.Targets.Contains(frame.OwnerSeat)) ?? choices.First(),
            _ => choices.First()
        };
    }
}
