using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

[JsonDerivedType(typeof(MobileDanxinOfferFrame), "card-mobile-jie-danxin-offer")]
public abstract partial record ResolutionFrame;

public sealed record MobileDanxinOfferFrame(long Id, long ParentFrameId, ProgramSkillFrame CompletedBinding,
    ResolutionFrameStep Step = ResolutionFrameStep.AwaitingResponse)
    : ResolutionFrame(Id, ResolutionFrameKind.MobileDanxinOffer, Step), IProgramChildResolutionFrame;

[ProgramRuntimeModule]
internal sealed class MobileDanxinRuntime(IMobileJiaozhaoDeclarations declarations, INativeHandDrawTwoUses handUse,
    IMatchParticipantStateAccess participants, IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramCompletionProtocols completion, ICoreMatchOutcomeWinnerAccess outcome)
{
    private const string Skill = "card:mobile-jie-danxin";
    private const string PromptAction = "card-mobile-jie-danxin-offer";

    [ProgramPipelineHook(ProgramPipelinePhase.ReturnCompletedProgramBinding, 82101)]
    internal bool Offer(ProgramSkillFrame binding, bool completed)
    {
        if (binding.SkillId != Skill || !completed || outcome._winner != Winner.None ||
            frames.Top is not { } parent || !participants.At(binding.OwnerSeat).IsAlive)
            return false;
        var frame = new MobileDanxinOfferFrame(frames.NextId(), parent.Id, binding);
        var choices = Choices(frame);
        if (choices.Count == 1)
            return false;

        frames.Push(frame);
        if (!participants.At(binding.OwnerSeat).IsHuman)
        {
            var actor = participants.At(binding.OwnerSeat);
            var chosen = choices.FirstOrDefault(choice => choice.Targets.Count == 1 &&
                (choice.Targets[0] == actor.Seat || actor.TeamId is not null && actor.TeamId == participants.At(choice.Targets[0]).TeamId));
            Process(frame, chosen ?? choices[^1]);
            return true;
        }

        const string label = "选择一名角色，令其将手里的矫诏牌当【无中生有】使用。";
        prompts.Set(new(DecisionKind.ProgramTrigger, binding.OwnerSeat, label, [],
            choices.SelectMany(choice => choice.Targets).ToArray(), binding.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, "殚心", "殚心", label)
        }, isHuman: true);
        return true;
    }

    [ProgramAnswer(PromptAction)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not MobileDanxinOfferFrame { Step: ResolutionFrameStep.AwaitingResponse } frame ||
            prompts.Current?.PlayerSeat != frame.CompletedBinding.OwnerSeat ||
            Choices(frame).SingleOrDefault(candidate => candidate.Id == choice.Id) is not { } accepted)
            throw new InvalidOperationException("殚心需要当前提示中的可用对象。");
        prompts.Clear();
        Process(frame, accepted);
    }

    private void Process(MobileDanxinOfferFrame frame, PromptChoice accepted)
    {
        if (accepted.Targets.Count == 0)
        {
            Finish(frame);
            return;
        }
        var receipt = Materials(frame).Single(row => row.ActorSeat == accepted.Targets.Single());
        frames.ReplaceTop(frame = frame with { Step = ResolutionFrameStep.ResolvingEffect });
        handUse.Begin(frame, receipt);
    }

    [NativeFrameRoute(typeof(MobileDanxinOfferFrame), 0)]
    internal void Continue(MobileDanxinOfferFrame frame)
    {
        if (handUse.TakeResult(frame) is null)
            throw new InvalidOperationException("殚心失去了原生【无中生有】的结算结果。");
        Finish(frame);
    }

    private IReadOnlyList<PromptChoice> Choices(MobileDanxinOfferFrame frame)
    {
        PromptChoice Choice(string key, string label, IReadOnlyList<int> seats) => new(
            new ChoiceId($"{PromptAction}.{frame.Id}.{key}"), label, [], seats,
            new Dictionary<string, string> { ["program-action"] = PromptAction });
        return [.. Materials(frame).Select(material => Choice(material.ActorSeat.ToString(System.Globalization.CultureInfo.InvariantCulture),
            $"令{participants.At(material.ActorSeat).Name}使用【无中生有】", [material.ActorSeat])),
            Choice("decline", "不指定角色", [])];
    }

    private IEnumerable<NativeHandDrawTwoMaterial> Materials(MobileDanxinOfferFrame frame)
    {
        var binding = frame.CompletedBinding;
        var source = new CardConversionSource(Skill, binding.TriggerId!, binding.OwnerSeat, binding.SkillInstanceId);
        return declarations.LiveDeclarations(binding.OwnerSeat).OrderBy(row => row.HolderSeat)
            .Select(row => handUse.Prepare(row.HolderSeat, row.CardId, source))
            .OfType<NativeHandDrawTwoMaterial>();
    }

    private void Finish(MobileDanxinOfferFrame frame)
    {
        if (frames.ParentOf(frame.Id)?.Id != frame.ParentFrameId)
            throw new InvalidOperationException("殚心失去了原技能窗口。");
        frames.Pop(frame.Id, frame.Kind);
        completion.ReturnWindow(frame.CompletedBinding, completed: true);
    }
}
