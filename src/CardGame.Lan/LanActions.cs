using CardGame.Core;

namespace CardGame.Lan;

/// <summary>Publish actor-scoped input handles; clients cannot submit host commands or choose an actor.</summary>
public static partial class LanActions
{
    public static LanGeneral DescribeGeneral(ContentRegistry content, string id)
    {
        var general = content.Generals[id];
        var skills = general.SkillIds.Select(skillId =>
        {
            var skill = content.GetSkill(skillId);
            return new LanSkill(skillId, skill.Name, skill.Description);
        }).ToArray();
        return new(id, general.Name, general.FactionId, general.BaseHp, skills)
        {
            PortraitKey = general.PortraitKey, CharacterId = general.CharacterId,
            Variant = Content.Standard.GodGeneralRulesCatalog.VariantLabel(id) is { Length: > 0 } edition ? edition : null
        };
    }

    public static IReadOnlyList<LanAction> Describe(GameEngine game, int seat, bool allowRoster = false) =>
        Describe(game, game.CreateSnapshot(seat), allowRoster);

    internal static IReadOnlyList<LanAction> Describe(GameEngine game, GameSnapshot view, bool allowRoster = false) =>
        Describe(game, view, allowRoster, out _);

    private static IReadOnlyList<LanAction> Describe(GameEngine game, GameSnapshot view, bool allowRoster,
        out IReadOnlyList<LegalAction> legalActions)
    {
        legalActions = [];
        var seat = view.HumanSeat;
        var prompt = view.PendingDecision;
        if (prompt is null) return [];
        if (view.Wushuang is { CanShop: true } shop) return DescribeShop(shop);
        if (prompt.Kind == DecisionKind.SelectGeneral)
        {
            var generals = prompt.ValidContentIds.Select(id =>
            {
                var general = DescribeGeneral(game.ContentRegistry, id);
                var label = general.Name + " · " + string.Join("；", general.Skills.Select(skill => skill.Name + "：" + skill.Description));
                return new LanAction("general:" + id, label) { Kind = nameof(DecisionKind.SelectGeneral), General = general };
            }).ToList();
            if (allowRoster && view.DragonBoatStandings is null && view.DragonBoatDraft is null && view.GuanduActivity is null)
            {
                var expand = !prompt.Choices.Any(c => c.Parameters.ContainsKey("full-roster"));
                generals.Add(new("roster", expand ? "自选武将" : "返回候选")
                    { Kind = "RequestGeneralRoster", FullRoster = expand });
            }
            return generals;
        }
        if (prompt.Kind == DecisionKind.DiscardCards)
        {
            var owner = view.Players.Single(p => p.Seat == seat);
            var recommended = owner.Hand.Where(card => prompt.ValidCardIds.Contains(card.Id))
                .OrderBy(card => CardCatalog.Get(card.Kind).HandKeepValue +
                    (card.Kind == CardKind.Peach && owner.Hp < owner.MaxHp ? 50 : 0))
                .ThenBy(card => card.Id).Take(prompt.RequiredCardCount).Select(card => card.Id).ToArray();
            return [new("discard", $"确认弃置 {prompt.RequiredCardCount} 张牌", prompt.RequiredCardCount,
                prompt.RequiredCardCount, CardIds: prompt.ValidCardIds)
            {
                Kind = nameof(DecisionKind.DiscardCards),
                RecommendedCardIds = recommended.Length == prompt.RequiredCardCount ? recommended : null
            }];
        }
        if (prompt.Kind == DecisionKind.PlayCard)
        {
            legalActions = game.GetLegalActions(seat);
            return DescribePlay(view, legalActions, game.ContentRegistry);
        }
        var choices = prompt.Choices.Select(choice => new LanAction("choice:" + choice.Id.Value, choice.Description)
        {
            FixedCardIds = choice.Cards,
            FixedTargetSeats = choice.Targets,
            PlayedCardKind = ResponseKind(choice),
            SkillId = choice.Parameters.GetValueOrDefault("conversion-skill-id") ?? choice.Parameters.GetValueOrDefault("skill-id"),
            IsDecline = IsDecline(choice)
        }).ToList();
        // National-war reveals can be issued inside a response window as well as on the player's turn.
        // They are native commands and are not included in the ordinary answer choices.
        if (view.ModeKind == ContentModeKind.NationalWarLite)
        {
            legalActions = game.GetLegalActions(seat);
            choices.AddRange(legalActions.Select((action, index) => (action, index))
                .Where(item => item.action.Kind == LegalActionKind.RevealGeneral)
                .Select(item => DescribePlay(view, item.action, item.index, game.ContentRegistry)));
        }
        return choices;
    }

    internal static bool IsDecline(PromptChoice choice) =>
        choice.Cards.Count == 0 && (choice.Parameters.GetValueOrDefault("decline") == "true" ||
            choice.Parameters.GetValueOrDefault("response") is "take-damage" or "bagua-skip" or "let-die" or "pass" or
                "faction-defense-decline" or "faction-slash-decline" or "borrowed-sword-give-weapon" or "fire-attack-skip" ||
            choice.Parameters.GetValueOrDefault("branch") is "decline" or "skip" or "cancel" ||
            choice.Parameters.GetValueOrDefault("option") == "skip" || choice.Parameters.GetValueOrDefault("take") == "false" ||
            choice.Parameters.GetValueOrDefault("request-option") == "decline" ||
            choice.Parameters.GetValueOrDefault("payment-kind") == "decline" ||
            choice.Parameters.GetValueOrDefault("recovery-action") == "keep" ||
            choice.Parameters.GetValueOrDefault("program-action") is "skip" or "keep-bound-cards" or
                "decline-owned-card-distribution" or "decline-owned-field-move" or "shanhe-tieqi-skip" ||
            choice.Parameters.GetValueOrDefault("program-action")?.EndsWith("-decline", StringComparison.Ordinal) == true ||
            choice.Parameters.GetValueOrDefault("action") is "skip" or "stop" or "stone-axe-skip" or "cixiong-skip" or
                "qinglong-skip" or "qilin-bow-skip" or "ice-sword-damage" or "zhuque-fan-normal" or
                "program-judgment-trigger-skip" or "program-judgment-replace-skip" or "discard-policy-skip");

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

    internal static IReadOnlyList<LanAction> DescribePlay(GameSnapshot view, IReadOnlyList<LegalAction> actions,
        ContentRegistry content) => actions.Select((action, index) => DescribePlay(view, action, index, content)).ToArray();

    // Only a published, single-effect activation can name its exact conversion.
    // The original legal action still owns the activation, payment and targets.
    private static CardKind? ActivationOutput(ContentRegistry content, LegalAction action)
    {
        if (action.Kind != LegalActionKind.UseProgramSkill || action.ProgramSkillOwnerSeat is not null ||
            action.ProgramSkillId is not { } skill || action.ProgramActivationId is not { } id ||
            !content.Skills.TryGetValue(skill, out var definition) || definition.Program is not { } program ||
            program.Activations.SingleOrDefault(a => a.Id == id)?.Effects is not
                [{ Op: SkillProgramEffectOp.UseSelectedCardsAs, SourceBind: { } bind, OutputKind: { } kind }])
            return null;
        return program.ViewAs.Any(rule => rule.Id == bind && rule.ForPlay && rule.OutputKind == kind) ? kind : null;
    }

    private static LanAction DescribePlay(GameSnapshot view, LegalAction action, int index, ContentRegistry content)
    {
        var id = "play:" + index;
        if (action.Kind is not (LegalActionKind.UseEquipmentEffect or LegalActionKind.UseProgramSkill))
            return new(id, action.Description)
            {
                Kind = action.Kind.ToString(), PlayedCardKind = action.PlayedCardKind,
                FixedCardIds = action.CardId is > 0 ? [action.CardId.Value] : [],
                FixedTargetSeats = action.TargetSeats, TargetCardId = action.TargetCardId, DeferTargetHand = action.DeferTargetHand,
                SkillId = action.ConversionSource?.SkillId, GeneralSlot = action.GeneralSlot
            };

        return new(id, action.Description, action.MinCardCount, action.MaxCardCount, action.MinTargetCount,
            action.MaxTargetCount, action.SelectableCardIds, action.SelectableTargetSeats)
        {
            Kind = action.Kind.ToString(), SkillId = action.ProgramSkillId, EquipmentKind = action.EquipmentKind,
            PlayedCardKind = action.PlayedCardKind ?? ActivationOutput(content, action),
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

    public static GameCommand CreateCommand(GameEngine game, int seat, RoomInput input, bool allowRoster = false)
    {
        var view = game.CreateSnapshot(seat);
        var prompt = view.PendingDecision ?? throw new RoomException("现在没有轮到你操作。", 409);
        if (input.ExpectedRevision != view.Revision || input.PromptId != prompt.PromptId.Value)
            throw new RoomException("牌局已经更新，请根据最新提示重新选择。", 409);
        var action = Describe(game, view, allowRoster, out var legalActions).SingleOrDefault(a => a.Id == input.ActionId)
            ?? throw new RoomException("这项操作已不可用。", 409);
        if (input.TargetHandSlot is { } slot && (prompt.Kind != DecisionKind.PlayCard ||
            action.Kind is not (nameof(LegalActionKind.Snatch) or nameof(LegalActionKind.Dismantlement)) ||
            action.DeferTargetHand || action.TargetCardId is not null || action.FixedTargetSeats is not [var owner] ||
            slot < 0 || slot >= view.Players.Single(p => p.Seat == owner).HandCount))
            throw new RoomException("请选择当前目标的有效暗手牌位。");
        var cards = input.CardIds ?? [];
        var targets = input.TargetSeats ?? [];
        if (action.SelectedCardCountMatchesTargets && cards.Length != targets.Length)
            throw new RoomException("请选择与目标数量相同的牌。");
        if (cards.Length < action.MinCards || cards.Length > action.MaxCards || cards.Distinct().Count() != cards.Length ||
            targets.Length < action.MinTargets || targets.Length > action.MaxTargets || targets.Distinct().Count() != targets.Length ||
            cards.Any(id => action.CardIds?.Contains(id) != true) || targets.Any(id => action.TargetSeats?.Contains(id) != true))
            throw new RoomException("选择的牌或目标不符合当前操作要求。");
        if (view.Wushuang is { CanShop: true }) return CreateShopCommand(action, seat, view.Revision);
        if (action.FullRoster is { } full)
            return new RequestGeneralRosterCommand(seat, full, view.Revision, prompt.PromptId);
        if (input.ActionId.StartsWith("general:", StringComparison.Ordinal))
            return new SelectGeneralCommand(seat, input.ActionId[8..], view.Revision, prompt.PromptId);
        if (input.ActionId == "discard")
            return new DiscardCardsCommand(seat, cards, prompt.PromptId, view.Revision);
        if (input.ActionId.StartsWith("choice:", StringComparison.Ordinal))
            return new AnswerPromptCommand(seat, prompt.PromptId, new ChoiceId(input.ActionId[7..]), view.Revision);
        // Use the exact list that authorized this action handle on the current prompt.
        var legal = legalActions[int.Parse(input.ActionId[5..], System.Globalization.CultureInfo.InvariantCulture)];
        var command = CreatePlayCommand(view, legal, cards, targets);
        return command is PlayCardCommand play && input.TargetHandSlot.HasValue
            ? play with { TargetHandSlot = input.TargetHandSlot } : command;
    }

    internal static GameCommand CreatePlayCommand(GameSnapshot view, LegalAction legal,
        IReadOnlyList<int> cards, IReadOnlyList<int> targets)
    {
        var seat = view.HumanSeat;
        var prompt = view.PendingDecision!;
        return legal.Kind switch
        {
            LegalActionKind.EndPlay => new EndPlayPhaseCommand(seat, view.Revision, prompt.PromptId),
            LegalActionKind.RevealGeneral when legal.GeneralSlot is { } slot =>
                new RevealGeneralCommand(seat, slot, view.Revision, prompt.PromptId),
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
