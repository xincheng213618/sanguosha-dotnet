using System.Text.Json.Serialization;

namespace CardGame.Core;

[JsonDerivedType(typeof(JieFumanRewardFrame), "card-jie-fuman-reward")]
public abstract partial record ResolutionFrame;

public sealed record JieFumanRewardFrame(long Id, long ParentFrameId, int LossIndex, int DrawIndex = 0,
    bool DrawingChildren = false)
    : ResolutionFrame(Id, ResolutionFrameKind.JieFumanReward, ResolutionFrameStep.ResolvingEffect), INativeMovementSettlementFrame;
