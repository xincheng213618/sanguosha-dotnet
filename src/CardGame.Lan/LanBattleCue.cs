using System.Text.Json.Serialization;
using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

/// <summary>Public, ordered presentation facts. Never serialize a host event, prompt or movement.</summary>
public sealed record LanBattleCue(long Sequence, long Revision, BattleCueKind Kind, int SourceSeat,
    IReadOnlyList<int> TargetSeats, string Label, string ActorName, DamageNature Nature)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? CardKind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardSnapshot? PublicCard { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SkillId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HpDelta { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RemainingHp { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaximumHp { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DrawCount { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? OriginSeat { get; init; }
}

/// <summary>
/// The desktop can render local prompts, unlike the shared room stream. Whitelist only public
/// facts and give them contiguous room-local sequence numbers independent of private events.
/// </summary>
internal sealed class PublicBattleFeed
{
    private const int Capacity = 64;
    private readonly BattleCueProjectionState _projection = new();
    private readonly Queue<LanBattleCue> _tail = new();
    private long _sequence;
    public IReadOnlyList<LanBattleCue> Snapshot { get; private set; } = [];

    public void Append(IEnumerable<EventEnvelope> events, GameSnapshot view)
    {
        var batch = BattleCueProjector.Project(events, view, _projection, includeWholeBatch: true);
        var previous = _sequence;
        foreach (var cue in batch)
        {
            if (cue.IsInquiry) continue;
            var actor = view.Players.FirstOrDefault(player => player.Seat == cue.SourceSeat);
            var name = actor is { IsGeneralPublic: true } ? actor.GeneralName :
                cue.SourceSeat >= 0 ? $"{cue.SourceSeat + 1} 号位" : "无来源";
            // Never forward free-form choice text, a viewer-relative turn label, the hidden
            // material ID of a virtual use or an unrevealed owner's skill.
            var label = cue.Kind switch
            {
                BattleCueKind.Card or BattleCueKind.Response when cue.CardKind.HasValue => cue.Label,
                BattleCueKind.Judgment when cue.HasJudgmentCard => cue.Label,
                BattleCueKind.Skill when actor is { IsGeneralPublic: true } && cue.SkillId is not null => cue.Label,
                BattleCueKind.Weapon when cue.IsWeaponActivated && cue.WeaponKind is { } weapon =>
                    CardCatalog.Get(weapon).DisplayName,
                BattleCueKind.Turn => $"{name}的回合",
                BattleCueKind.Damage or BattleCueKind.HpLoss or BattleCueKind.Recovery or BattleCueKind.Draw or
                    BattleCueKind.Dying or BattleCueKind.Death or BattleCueKind.Rescued or BattleCueKind.ChainPropagation => cue.Label,
                _ => null
            };
            if (label is null) continue;
            var face = cue.Kind == BattleCueKind.Judgment ? cue.JudgmentCard : cue.PublicCard;
            _tail.Enqueue(new(++_sequence, cue.Revision, cue.Kind, cue.SourceSeat, cue.TargetSeats, label, name, cue.Nature)
            {
                CardKind = cue.CardKind ?? cue.WeaponKind ?? face?.Kind, SkillId = cue.SkillId, HpDelta = cue.HpDelta,
                RemainingHp = cue.RemainingHp, MaximumHp = cue.MaximumHp, DrawCount = cue.DrawCount,
                OriginSeat = cue.OriginSeat,
                PublicCard = face is null ? null : new(face.Id, face.Kind, face.Suit, face.Rank, face.DisplayName, face.RankText)
            });
            if (_tail.Count > Capacity) _tail.Dequeue();
        }
        if (_sequence != previous) Snapshot = Array.AsReadOnly(_tail.ToArray());
    }
}
