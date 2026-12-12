using System.Globalization;

namespace CardGame.Core;

internal sealed partial class ZhengbiRuntime
{
    private const string Target = "zhengbi-target", Finish = "zhengbi-finish", Count = "zhengbi-count",
        Take = "zhengbi-take", Give = "zhengbi-give";

    private static int Chooser(ProgramSkillFrame frame, ZhengbiResolution state) =>
        state.Stage == ZhengbiStage.Count ? state.Targets[state.Cursor] : frame.OwnerSeat;

    private PromptChoice[] Choices(ProgramSkillFrame frame, ZhengbiResolution state)
    {
        if (state.Stage == ZhengbiStage.Targets)
        {
            var choices = participants.Players.Where(player => !state.Targets.Contains(player.Seat) &&
                    Eligible(frame.OwnerSeat, player))
                .Select(player => new PromptChoice(new(FormattableString.Invariant($"{Target}.{frame.Id}.{player.Seat}")),
                    player.Name, [], [player.Seat], new Dictionary<string, string> { ["program-action"] = Target })).ToList();
            if (state.Targets.Count > 0)
                choices.Add(new(new(FormattableString.Invariant($"{Finish}.{frame.Id}")), "完成选择", [], [],
                    new Dictionary<string, string> { ["program-action"] = Finish }));
            return choices.ToArray();
        }
        if (state.Stage == ZhengbiStage.Count)
        {
            var maximum = Math.Min(3, Materials(frame, state).Count);
            return Enumerable.Range(1, maximum).Select(amount => new PromptChoice(
                new(FormattableString.Invariant($"{Count}.{frame.Id}.{state.Cursor}.{amount}")),
                $"令{participants.At(frame.OwnerSeat).Name}获得{amount}张牌", [], [],
                new Dictionary<string, string> { ["program-action"] = Count,
                    ["amount"] = amount.ToString(CultureInfo.InvariantCulture) })).ToArray();
        }

        var action = state.Stage == ZhengbiStage.Take ? Take : Give;
        // The shared selector exposes a hand slot only to a foreign chooser. Reuse its
        // zone, slot and public description without adding a card identifier to that slot.
        return Materials(frame, state).Select(choice => choice with
        {
            Id = new(FormattableString.Invariant($"{action}.{state.Cursor}.{state.Selected.Count}.{choice.Id.Value}")),
            Parameters = new Dictionary<string, string>(choice.Parameters) { ["program-action"] = action }
        }).ToArray();
    }

    private IReadOnlyList<PromptChoice> Materials(ProgramSkillFrame frame, ZhengbiResolution state)
    {
        var giving = state.Stage == ZhengbiStage.Give;
        var target = state.Targets[state.Cursor];
        return payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, giving ? frame.OwnerSeat : target,
            giving ? GiveZones : TakeZones, OwnedCardMoveIntent.Transfer,
            canSelect: (_, card) => !card.IsGeneralWeapon && state.Selected.All(item => item.CardId != card.Id),
            destination: giving ? SkillProgramCardDestination.SelectedTargetHand : SkillProgramCardDestination.OwnerHand,
            destinationSeat: giving ? target : frame.OwnerSeat);
    }

    private void Publish(ProgramSkillFrame frame, ZhengbiResolution state, PromptChoice[] choices)
    {
        var actor = Chooser(frame, state);
        var skill = content.Skill(Skill);
        var remaining = state.Amount - state.Selected.Count;
        var message = state.Stage switch
        {
            ZhengbiStage.Targets => $"征辟：选择至多{state.Limit}名其他角色，已选{state.Targets.Count}名。",
            ZhengbiStage.Count => "征辟：选择令对方获得的牌数。",
            ZhengbiStage.Take => $"征辟：还须从{participants.At(state.Targets[state.Cursor]).Name}的区域内获得{remaining}张牌。",
            ZhengbiStage.Give => $"征辟：还须交给{participants.At(state.Targets[state.Cursor]).Name}{remaining}张牌。",
            _ => throw new InvalidOperationException("Zhengbi cannot publish a choice during movement.")
        };
        prompts.Set(new(DecisionKind.ProgramTrigger, actor, message, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            TargetSeat = state.Stage == ZhengbiStage.Targets ? null : state.Targets[state.Cursor],
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, participants.At(actor).IsHuman);
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        var choices = decision.Choices;
        return frame.Zhengbi?.Stage switch
        {
            ZhengbiStage.Targets => choices.OrderByDescending(choice => choice.Targets is [var seat]
                ? zones.Count(CardLocation.Equipment(seat)) * 2 + zones.Count(CardLocation.Hand(seat)) : -1).First(),
            ZhengbiStage.Take => choices.OrderBy(choice => choice.Parameters["source-zone"] switch
                { nameof(CardZoneKind.Equipment) => 0, nameof(CardZoneKind.Hand) => 1, _ => 2 }).First(),
            ZhengbiStage.Give => choices.OrderBy(choice => ReturnCost(choice.Cards.Single())).First(),
            _ => choices[0]
        };
    }

    private int ReturnCost(int id)
    {
        var source = zones.GetLocation(id);
        if (source.Zone == CardZoneKind.Equipment) return 3;
        return zones.CardsAt(source).Single(card => card.Id == id).Kind switch
        {
            CardKind.Peach => 4, CardKind.Dodge or CardKind.Nullification => 2, _ => 1
        };
    }

    [ProgramAnswer(Target, Finish, Count, Take, Give)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Zhengbi: { } state, PendingMovementContinuation: null } frame)
            throw new InvalidOperationException("Zhengbi requires its original open selection.");
        Check(frame, state);
        if (state.Stage is ZhengbiStage.TakeChildren or ZhengbiStage.GiveChildren ||
            prompts.Current?.PlayerSeat != Chooser(frame, state) || !participants.At(frame.OwnerSeat).IsAlive ||
            state.Stage != ZhengbiStage.Targets && !participants.At(state.Targets[state.Cursor]).IsAlive ||
            Choices(frame, state).SingleOrDefault(choice => choice.Id == supplied.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(supplied.Cards) || !accepted.Targets.SequenceEqual(supplied.Targets))
            throw new InvalidOperationException("Zhengbi requires the current legal seat, quantity or card slot.");

        prompts.Clear();
        if (state.Stage == ZhengbiStage.Targets)
        {
            var targets = state.Targets.Concat(accepted.Targets).ToArray();
            var ready = targets.Length == state.Limit || accepted.Targets.Count == 0 ||
                !participants.Players.Any(player => !targets.Contains(player.Seat) && Eligible(frame.OwnerSeat, player));
            if (ready)
                targets = targets.OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray();
            frames.ReplaceTop(frame with { Zhengbi = state with { Targets = Array.AsReadOnly(targets),
                Stage = ready ? ZhengbiStage.Count : ZhengbiStage.Targets } });
        }
        else if (state.Stage == ZhengbiStage.Count)
        {
            var amount = int.Parse(accepted.Parameters["amount"], CultureInfo.InvariantCulture);
            var owner = participants.At(frame.OwnerSeat);
            var target = state.Targets[state.Cursor];
            if (amount == 3 && !owner.ZhengbiExpandedSeats.Contains(target))
                owner.ZhengbiExpandedSeats = Array.AsReadOnly<int>([.. owner.ZhengbiExpandedSeats, target]);
            frames.ReplaceTop(frame with { Zhengbi = state with { Stage = ZhengbiStage.Take, Amount = amount } });
        }
        else
            SelectMaterial(frame, state, accepted);
        Resume(frame.Id);
    }
}
