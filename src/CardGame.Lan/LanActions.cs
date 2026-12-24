using CardGame.Core;

namespace CardGame.Lan;

/// <summary>Publish actor-scoped input handles; clients cannot submit host commands or choose an actor.</summary>
public static class LanActions
{
    public static LanGeneral DescribeGeneral(ContentRegistry content, string id)
    {
        var general = content.Generals[id];
        var skills = general.SkillIds.Select(skillId =>
        {
            var skill = content.GetSkill(skillId);
            return new LanSkill(skillId, skill.Name, skill.Description);
        }).ToArray();
        return new(id, general.Name, general.FactionId, general.BaseHp, skills);
    }

    public static IReadOnlyList<LanAction> Describe(GameEngine game, int seat)
    {
        var view = game.CreateSnapshot(seat);
        var prompt = view.PendingDecision;
        if (prompt is null) return [];
        if (prompt.Kind == DecisionKind.SelectGeneral)
            return prompt.ValidContentIds.Select(id =>
            {
                var general = DescribeGeneral(game.ContentRegistry, id);
                var label = general.Name + " · " + string.Join("；", general.Skills.Select(skill => skill.Name + "：" + skill.Description));
                return new LanAction("general:" + id, label) { Kind = nameof(DecisionKind.SelectGeneral), General = general };
            }).ToArray();
        if (prompt.Kind == DecisionKind.DiscardCards)
            return [new("discard", $"确认弃置 {prompt.RequiredCardCount} 张牌", prompt.RequiredCardCount,
                prompt.RequiredCardCount, CardIds: prompt.ValidCardIds) { Kind = nameof(DecisionKind.DiscardCards) }];
        if (prompt.Kind == DecisionKind.PlayCard)
            return game.GetLegalActions(seat).Select((action, index) => DescribePlay(view, action, index)).ToArray();
        return prompt.Choices.Select(choice => new LanAction("choice:" + choice.Id.Value, choice.Description)
        {
            FixedCardIds = choice.Cards,
            FixedTargetSeats = choice.Targets,
            PlayedCardKind = ResponseKind(choice),
            SkillId = choice.Parameters.GetValueOrDefault("conversion-skill-id") ?? choice.Parameters.GetValueOrDefault("skill-id"),
            IsDecline = IsDecline(choice)
        }).ToArray();
    }

    internal static bool IsDecline(PromptChoice choice) =>
        choice.Cards.Count == 0 && (choice.Parameters.GetValueOrDefault("decline") == "true" ||
            choice.Parameters.GetValueOrDefault("response") is "take-damage" or "bagua-skip" or "let-die" or "pass" or
                "faction-defense-decline" or "faction-slash-decline" or "borrowed-sword-give-weapon" or "fire-attack-skip" ||
            choice.Parameters.GetValueOrDefault("branch") is "decline" or "skip" or "cancel" ||
            choice.Parameters.GetValueOrDefault("action") is "skip" or "stone-axe-skip" or "cixiong-skip" or "qinglong-skip" or
                "qilin-bow-skip" or "program-judgment-replace-skip" or "discard-policy-skip");

    private static CardKind? ResponseKind(PromptChoice choice) =>
        Enum.TryParse<CardKind>(choice.Parameters.GetValueOrDefault("response-card-kind"), out var kind)
            ? kind : choice.Parameters.GetValueOrDefault("response") switch
            {
                "peach" => CardKind.Peach,
                "alcohol" => CardKind.Alcohol,
                "nullification" => CardKind.Nullification,
                "zhangba-slash" => CardKind.Slash,
                _ => null
            };

    private static LanAction DescribePlay(GameSnapshot view, LegalAction action, int index)
    {
        var id = "play:" + index;
        if (action.Kind is not (LegalActionKind.UseEquipmentEffect or LegalActionKind.UseProgramSkill))
            return new(id, action.Description)
            {
                Kind = action.Kind.ToString(), PlayedCardKind = action.PlayedCardKind,
                FixedCardIds = action.CardId is > 0 ? [action.CardId.Value] : [],
                FixedTargetSeats = action.TargetSeats, TargetCardId = action.TargetCardId,
                SkillId = action.ConversionSource?.SkillId
            };

        return new(id, action.Description, action.MinCardCount, action.MaxCardCount, action.MinTargetCount,
            action.MaxTargetCount, action.SelectableCardIds, action.SelectableTargetSeats)
        {
            Kind = action.Kind.ToString(), SkillId = action.ProgramSkillId, EquipmentKind = action.EquipmentKind,
            SelectedCardCountMatchesTargets = action.SelectedCardCountMatchesTargets,
            SelectedCardsSameSuit = action.SelectedCardsSameSuit,
            SelectedCardsDistinctSuits = action.SelectedCardsDistinctSuits,
            SelectedCardsSameNameOrAllEquipment = action.SelectedCardsSameNameOrAllEquipment,
            SelectableEquipmentCardIds = action.SelectedCardsSameNameOrAllEquipment
                ? view.Players.SelectMany(p => p.Hand.Concat(p.Equipment).Concat(p.Judgment)
                    .Concat(p.WoodenOxGrain ?? []).Concat(p.BuquWounds ?? []).Concat(p.AuthorityCards ?? [])
                    .Concat(p.ChunlaoCards ?? [])).Where(card => action.SelectableCardIds.Contains(card.Id) &&
                        EquipmentCatalog.IsEquipment(card.Kind)).Select(card => card.Id).ToArray()
                : null,
            SelectableCardSuitOverrides = action.SelectableCardSuitOverrides,
            SelectableCardTargets = action.SelectableCardTargets,
            SelectableCardGroupTargets = action.SelectableCardGroupTargets,
            SelectableTargetSequences = action.SelectableTargetSequences
        };
    }

    public static GameCommand CreateCommand(GameEngine game, int seat, RoomInput input)
    {
        var view = game.CreateSnapshot(seat);
        var prompt = view.PendingDecision ?? throw new RoomException("现在没有轮到你操作。", 409);
        if (input.ExpectedRevision != view.Revision || input.PromptId != prompt.PromptId.Value)
            throw new RoomException("牌局已经更新，请根据最新提示重新选择。", 409);
        var action = Describe(game, seat).SingleOrDefault(a => a.Id == input.ActionId)
            ?? throw new RoomException("这项操作已不可用。", 409);
        var cards = input.CardIds ?? [];
        var targets = input.TargetSeats ?? [];
        if (action.SelectedCardCountMatchesTargets && cards.Length != targets.Length)
            throw new RoomException("请选择与目标数量相同的牌。");
        if (cards.Length < action.MinCards || cards.Length > action.MaxCards || cards.Distinct().Count() != cards.Length ||
            targets.Length < action.MinTargets || targets.Length > action.MaxTargets || targets.Distinct().Count() != targets.Length ||
            cards.Any(id => action.CardIds?.Contains(id) != true) || targets.Any(id => action.TargetSeats?.Contains(id) != true))
            throw new RoomException("选择的牌或目标不符合当前操作要求。");
        if (input.ActionId.StartsWith("general:", StringComparison.Ordinal))
            return new SelectGeneralCommand(seat, input.ActionId[8..], view.Revision, prompt.PromptId);
        if (input.ActionId == "discard")
            return new DiscardCardsCommand(seat, cards, prompt.PromptId, view.Revision);
        if (input.ActionId.StartsWith("choice:", StringComparison.Ordinal))
            return new AnswerPromptCommand(seat, prompt.PromptId, new ChoiceId(input.ActionId[7..]), view.Revision);
        var legal = game.GetLegalActions(seat)[int.Parse(input.ActionId[5..], System.Globalization.CultureInfo.InvariantCulture)];
        return CreatePlayCommand(view, legal, cards, targets);
    }

    internal static GameCommand CreatePlayCommand(GameSnapshot view, LegalAction legal,
        IReadOnlyList<int> cards, IReadOnlyList<int> targets)
    {
        var seat = view.HumanSeat;
        var prompt = view.PendingDecision!;
        return legal.Kind switch
        {
            LegalActionKind.EndPlay => new EndPlayPhaseCommand(seat, view.Revision, prompt.PromptId),
            LegalActionKind.UseEquipmentEffect => new UseEquipmentEffectCommand(seat, legal.EquipmentKind!.Value,
                cards, targets, view.Revision, prompt.PromptId),
            LegalActionKind.UseProgramSkill => new UseProgramSkillCommand(seat, legal.ProgramSkillId!, legal.ProgramActivationId!,
                cards, targets, view.Revision, prompt.PromptId) { SkillOwnerSeat = legal.ProgramSkillOwnerSeat },
            LegalActionKind.Recast when legal.CardId is { } recast => new RecastCardCommand(seat, recast, view.Revision, prompt.PromptId)
                { ConversionSource = legal.ConversionSource },
            _ when legal.CardId is { } card => new PlayCardCommand(seat, card, legal.TargetSeats, view.Revision, prompt.PromptId,
                legal.PlayedCardKind, legal.TargetCardId)
                { ConversionSource = legal.ConversionSource, AdditionalConversionSources = legal.AdditionalConversionSources },
            _ => throw new RoomException("这项操作没有可用的实体牌。", 409)
        };
    }
}
