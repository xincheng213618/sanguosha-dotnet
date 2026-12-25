using System.Text.Json;
using System.Text.Json.Serialization;
using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

public static class LanProtocol
{
    public const int Version = 1;
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, MaxDepth = 64
    };
}

public enum RoomSeatKind { Empty, Human, Ai }
public enum RoomPhase { Waiting, Playing, Completed, Faulted }
public sealed record LanOption(string Id, string Name);
public sealed record LanMode(string Id, string Name, int PlayerCount, string DeckId = "classic:standard-108")
{
    // The public room identifier remains stable. Core selects the classic identity setup
    // and battle profile by the registered mode's identity:classic- prefix.
    [JsonIgnore] public string ContentModeId { get; init; } = Id;
    public string Category { get; init; } = "identity";
    public string GroupId { get; init; } = "quick";
    public string GroupName { get; init; } = "经典身份";
    public string Description { get; init; } = "初代 25 位武将，三选一";
    public bool Multiplayer => Category is "identity" or "national" or "team" or "wushuang" ||
        GroupId is "guandu" or "wenhe" || HumanSeatSlots is not null;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? HumanSeatSlots { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LanOption>? DeckChoices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LanOption>? TeamChoices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LanOption>? GuanduRoleChoices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? AspirationRanks { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Difficulty { get; init; }
    [JsonIgnore] public IReadOnlyDictionary<string, string>? TeamNames { get; init; }
}
public sealed record RoomSeat(int Seat, RoomSeatKind Kind, string Name, bool Ready, bool IsHost)
{
    public bool CanRelease { get; init; }
    public bool FixedAi { get; init; }
}
public sealed record RoomSummary(string Id, string Name, string ModeId, string ModeName, int Capacity,
    int Humans, int Ai, RoomPhase Phase)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? TeamNames { get; init; }
    public string? DeckId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HumanTeamId { get; init; }
}
public sealed record RoomConnection(string RoomId, string Token, int Seat);
public sealed record JoinRoomResult(RoomConnection Connection, RoomView View);
public sealed partial record RoomView(RoomSummary Room, long Version, int ViewerSeat, bool IsHost,
    IReadOnlyList<RoomSeat> Seats, GameSnapshot? Game, IReadOnlyList<LanAction> Actions,
    IReadOnlyList<string> Messages)
{
    public IReadOnlyList<LanBattleCue> Cues { get; init; } = [];
    // A subset of the public hand count, never usable as a material or a hand slot.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<int, IReadOnlyList<LanPublicHandCard>>? PublicHands { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? PrintedFactions { get; init; }

    // A nameplate is artwork, not an effective faction or a revealed identity.
    // Use only the current room registry and the seat's already public faces.
    internal static IReadOnlyDictionary<string, string>? Nameplates(GameSnapshot? view, ContentRegistry? registry)
    {
        if (view is null || registry is null || view.ModeKind == ContentModeKind.NationalWarLite) return null;
        Dictionary<string, string>? result = null;
        foreach (var player in view.Players)
        {
            if (player.IdentityConcealed || !player.IsGeneralPublic || player.FactionId is not null) continue;
            if (registry.Generals.TryGetValue(player.GeneralId, out var general) && general.FactionId is { Length: > 0 } faction)
                (result ??= new(StringComparer.Ordinal))[player.GeneralId] = faction;
        }
        return result;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CreateRoomRequest? QuickIdentity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ClockRunning { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ShopRemainingMilliseconds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LanDecisionClock? DecisionClock { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LanTactic>? WushuangTactics { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SkillProgress>? SkillProgress { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HandCardGuidance>? HandGuidance { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StageText { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LanNianStatus? Nian { get; init; }
}
// A room-local window id, never a private prompt id. Only the responder and
// observers of an ordinary public play phase can identify the acting seat.
public sealed record LanDecisionClock(long WindowId, int? Seat, int DurationMilliseconds,
    int RemainingMilliseconds, int DelayMilliseconds);
public sealed record LanNianStatus(int RemainingMilliseconds, int SharedRevives, int RemainingRevives);
public sealed record LanTactic(int Id, string Name, string Description, int Quality);
public sealed record LanGeneral(string Id, string Name, string? FactionId, int BaseHp, IReadOnlyList<LanSkill> Skills)
{
    public string RosterCategory => GeneralRosterCatalog.Label(Id);
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Variant { get; init; }
    public string? PortraitKey { get; init; }
    public string? CharacterId { get; init; }
}
public sealed record LanSkill(string Id, string Name, string Description);
public sealed record LanAction(string Id, string Label, int MinCards = 0, int MaxCards = 0,
    int MinTargets = 0, int MaxTargets = 0, IReadOnlyList<int>? CardIds = null,
    IReadOnlyList<int>? TargetSeats = null)
{
    // The action ID already binds the fixed values. Only CardIds and TargetSeats describe
    // variable input that the client submits, e.g. skill costs or a discard selection.
    public string Kind { get; init; } = "Choice";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GeneralSelectionSlot? GeneralSlot { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FullRoster { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OfferId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReplaceSkillId { get; init; }
    public IReadOnlyList<int> FixedCardIds { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? RecommendedCardIds { get; init; }
    public IReadOnlyList<int> FixedTargetSeats { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LanGeneral? General { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsDecline { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? PlayedCardKind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TargetCardId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DeferTargetHand { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SkillId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? EquipmentKind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SelectedCardCountMatchesTargets { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SelectedCardsSameSuit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SelectedCardsDistinctSuits { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SelectedCardsSameNameOrAllEquipment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? SelectableEquipmentCardIds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<int, Suit>? SelectableCardSuitOverrides { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ActiveSkillCardTarget>? SelectableCardTargets { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ActiveSkillCardGroupTarget>? SelectableCardGroupTargets { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<IReadOnlyList<int>>? SelectableTargetSequences { get; init; }
}
public sealed partial record CreateRoomRequest(string Name, string PlayerName, string ModeId, int ProtocolVersion = LanProtocol.Version)
{
    public string? DeckId { get; init; }
    public Role? HumanRole { get; init; }
    public string? HumanTeamId { get; init; }
    public GuanduSeatRole? HumanGuanduRole { get; init; }
    public int? WenheAspirationRank { get; init; }
    public bool ConfirmOpeningHand { get; init; }
    public bool ManualDiscard { get; init; } = true;
    public bool UseCustomGenerals { get; init; }
}
public sealed record JoinRoomRequest(string PlayerName, int? Seat = null, int ProtocolVersion = LanProtocol.Version);
public sealed record RoomEditRequest(long ExpectedVersion, string Operation, int? Seat = null, bool? Ready = null);
public sealed record RoomInput(Guid RequestId, long ExpectedRevision, long PromptId, string ActionId,
    int[]? CardIds = null, int[]? TargetSeats = null)
{
    // Opaque, zero-based position on a public hand count. No physical card ID travels here.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TargetHandSlot { get; init; }
}
public sealed record RoomReply(bool Accepted, string? Error, RoomView View);
public sealed record LanError(string Error);

public sealed class RoomException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
