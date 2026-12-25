using CardGame.Core;

namespace CardGame.Lan.Shanhe;

/// <summary>Shanhe has a single, explicit form transition. The event stream already
/// supplies the boundary, including when the transition occurs during startup.
/// Never infer a change from a lethal hit, an HP reset or a log string.</summary>
public sealed class ShanheBattleFeed
{
    private readonly PublicBattleFeed _feed = new(preserveTargetNames: true);
    public IReadOnlyList<LanBattleCue> Snapshot => _feed.Snapshot;
    public IReadOnlyDictionary<int, IReadOnlyList<LanPublicHandCard>>? PublicHands { get; private set; }

    public void Append(EventEnvelope[] events, GameSnapshot view, ContentRegistry registry, GameSnapshot? before = null,
        IReadOnlyList<CardMovementRecord>? movements = null)
    {
        AppendCues(events, view, registry, before);
        if (movements is not null) _feed.Hands.CheckDepartures(events, movements);
        PublicHands = _feed.Hands.ForViewer(view);
    }

    private void AppendCues(EventEnvelope[] events, GameSnapshot view, ContentRegistry registry, GameSnapshot? before)
    {
        var cut = Array.FindIndex(events, e => e.Payload is ShanheBossStageStartedEvent);
        if (cut < 0 || events[cut].Payload is not ShanheBossStageStartedEvent stage ||
            view.Players.FirstOrDefault(p => p.Seat == stage.BossSeat) is not
                { IsGeneralPublic: true, IdentityConcealed: false } current ||
            stage.GeneralId != current.GeneralId || !registry.Generals.TryGetValue(stage.PreviousGeneralId, out var previous))
        {
            _feed.Append(events, view);
            return;
        }

        // Only the publicly revealed boss changes identity. Keep all other seats
        // and hidden hand information exactly as the viewer's projection supplied.
        var outgoing = before?.Players.FirstOrDefault(p => p.Seat == stage.BossSeat && p.IsGeneralPublic &&
            !p.IdentityConcealed && p.GeneralId == stage.PreviousGeneralId);
        var earlier = current with
        {
            GeneralId = previous.Id, GeneralName = previous.Name, PortraitKey = previous.PortraitKey,
            MaxHp = outgoing?.MaxHp ?? previous.BaseHp, Skills = outgoing?.Skills ?? []
        };
        _feed.Append(events.Take(cut), view with
        {
            Players = view.Players.Select(p => p.Seat == stage.BossSeat ? earlier : p).ToArray()
        });
        _feed.AppendStage(events[cut].Revision, stage, earlier.GeneralName, current.GeneralName);
        _feed.Append(events.Skip(cut + 1), view);
    }
}
