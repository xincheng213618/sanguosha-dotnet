using CardGame.Core.RuntimeEntries;
using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_CurrentTurnUseKinds;

namespace CardGame.Core;

public sealed partial class CharacterState
{
    internal PeiXiuJourney? PeiXiuJourney { get; set; }
}

internal sealed record PeiXiuJourney(int Turn, PeiXiuMap Map, int Position, int Visited, bool Exchanged,
    IReadOnlyList<PeiXiuMap> Completed)
{
    internal int Number => Completed.Count + 1;
}

internal sealed class OpenPeiXiuMapDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.OpenPeiXiuMap;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.OwnActualTurnStarted)];

    [ProgramCatalogValidation(925400)]
    internal static void Validate(string path, SkillProgram program)
    {
        static bool MapEffect(SkillProgramEffect effect) => effect.Op is
            SkillProgramEffectOp.OpenPeiXiuMap or SkillProgramEffectOp.ChooseMapSkill;
        if (program.Id != Maozhu.Skill && !program.Triggers.Any(t => t.Effects.Any(MapEffect)) &&
            !program.Activations.Any(a => a.Effects.Any(MapEffect))) return;
        if (program.Id != Maozhu.Skill || program.Activations.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Triggers is not
            [{ Id: "start", Window: SkillProgramTriggerWindow.OwnActualTurnStarted,
               Effects: [{ Op: SkillProgramEffectOp.OpenPeiXiuMap, Target: SkillProgramEffectTarget.Owner }] },
             { Id: "reward", Window: SkillProgramTriggerWindow.AfterTurnEnded, TurnOwnerScope: SkillProgramTurnOwnerScope.Own,
               Effects: [{ Op: SkillProgramEffectOp.ChooseMapSkill, Target: SkillProgramEffectTarget.Owner }] }] ||
            program.Triggers.Any(t => t is not { Subject: SkillProgramTriggerSubject.Owner, Optional: false,
                IsSkillInvocation: true, MarkerCost: null, UsageLimit: null, UsageScope: null,
                DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always }))
            throw new InvalidOperationException($"{path}: Maozhu opens a map at turn start and grants one skill at actual turn end.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => frame.SkillId == Maozhu.Skill && targetSeat == frame.OwnerSeat
            ? host.GetCapability<IPeiXiuMapOpening>().Open(frame)
            : throw new InvalidOperationException("Maozhu requires its own turn-start frame.");
}

internal interface IPeiXiuMapOpening : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Open(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Maozhu(IProgramRuntimeFrames frames, IProgramContentQueries content, IProgramTurnQueries turn,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, ICardZoneQueries zones,
    IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements,
    IMatchRandomSource random, CoreMatchLogEntries log) : IPeiXiuMapOpening
{
    internal const string Skill = "ol:maozhu";

    [ProgramViewContributor(ProgramViewContribution.VisibleSkillEffect, 925681)]
    internal ActivePlayerEffectSnapshot? MapStatus(VisiblePlayerSkills skills)
    {
        if (skills.Seat != turn.CurrentSeat || players.At(skills.Seat).PeiXiuJourney is not { } journey ||
            journey.Turn != turn.TurnNumber || turn.TurnOwnerSeat != skills.Seat ||
            turn.TurnOwnerTurn != journey.Turn || !skills.Contains(Skill)) return null;
        var map = journey.Map;
        int cell = journey.Position;
        List<string> lines =
        [
            $"{map.Name} · 第 {journey.Number} 幅 · 第 {cell} 格（第 {(cell - 1) / 5 + 1} 行，第 {(cell - 1) % 5 + 1} 列）"
        ];
        if (skills.Contains(CaifengRuntime.Skill))
            lines.Add($"本图采风已用 {(journey.Exchanged ? 1 : 0)}/1 次");
        for (int i = 0; i < map.Cities.Count; i++)
        {
            var city = map.Cities[i];
            var drawn = (journey.Visited & (1 << i)) != 0;
            lines.Add($"第 {city.Cell} 格 · {(drawn ? "已绘" : "未绘")} · {Jinlan.Describe(city)}");
        }
        if (journey.Visited == PeiXiuMap.AllCities)
            lines.Add("四城已绘完，结算后展开新图。");
        else if (skills.Contains(Jinlan.Skill))
        {
            foreach (var (suit, glyph) in new[] { (Suit.Spade, '♠'), (Suit.Heart, '♥'), (Suit.Club, '♣'), (Suit.Diamond, '♦') })
            {
                var direction = $"{glyph} {Jinlan.Direction(suit)}";
                var route = map.Trace(cell, journey.Visited, suit);
                if (route is null) { lines.Add($"{direction} · 无路"); continue; }
                var cities = route.NewCities.Count == 0 ? "" : $"，新绘{string.Join("、", route.NewCities.Select(c => c.Name))}";
                lines.Add($"{direction} · 到第 {route.End} 格{cities}{(route.Complete ? "，换图" : "")}");
            }
        }
        return new(Skill, content.SkillName(Skill), string.Join("\n", lines), skills.Seat, ActivePlayerEffectExpiry.CurrentTurnEnd);
    }

    public SkillProgramStepOutcome Open(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        var owner = players.At(frame.OwnerSeat);
        var previous = owner.PeiXiuJourney;
        var fresh = previous is null || previous.Turn != turn.TurnNumber;
        if (frames.Top?.Id != frame.Id || !owner.IsAlive || turn.TurnOwnerSeat != owner.Seat ||
            frame is not { InstructionIndex: 1, PendingMovementContinuation: null, WindowContext: { } context } ||
            context.OwnerSeat != owner.Seat || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            frame.GameplayHash != content.Skill(frame.SkillId).Program!.GameplayHash ||
            (fresh
                ? frame is not { SkillId: Skill, TriggerId: "start", WindowContext.Window: SkillProgramTriggerWindow.OwnActualTurnStarted }
                : previous!.Visited != PeiXiuMap.AllCities || frame is not { SkillId: Jinlan.Skill, TriggerId: "trace",
                    Jinlan: null, WindowContext.Window: SkillProgramTriggerWindow.CardUseCompleted }))
            throw new InvalidOperationException("Opening a map requires a new turn or a completed route on the issuing frame.");

        var missing = MissingSuits(owner.Seat);
        if (missing.Count != 0)
            moves.MoveCards(missing, CardLocation.DrawPile, CardLocation.Hand(owner.Seat),
                new("skill-program.ol:maozhu.obtain"), disclosure: CardMovementDisclosure.FaceDown);

        // Make the next map and its unused exchange visible to any nested movement responses.
        var map = PeiXiuAtlas.Maps[random.Next(PeiXiuAtlas.Maps.Count)];
        IReadOnlyList<PeiXiuMap> completed = fresh ? [] :
            Array.AsReadOnly<PeiXiuMap>([.. previous!.Completed, previous.Map]);
        owner.PeiXiuJourney = new(turn.TurnNumber, map, map.Start, 0, false, completed);
        log.AddLog("SkillTriggered", $"{owner.Name} 发动【茂著】，展开{map.Name}，从第 {map.Start} 格出发。", owner.Seat);
        return missing.Count == 0 ? SkillProgramStepOutcome.Continue :
            movements.AwaitBoundCardMovements(frame.Id, owner.Seat);
    }

    private List<Card> MissingSuits(int seat)
    {
        var suits = 0;
        foreach (var card in cards.Hand(seat))
            suits |= ActualTurnSuitBit(cards.EffectiveSuit(seat, card));

        List<Card> found = [];
        var pile = zones.CardsAt(CardLocation.DrawPile);
        for (int i = pile.Count - 1; i >= 0 && suits != 0b1111; i--)
        {
            var bit = ActualTurnSuitBit(pile[i].Suit);
            if (bit == 0 || (suits & bit) != 0) continue;
            suits |= bit;
            found.Add(pile[i]);
        }
        return found;
    }
}
