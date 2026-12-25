using System.Text.Json.Serialization;
using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

public sealed record LanHarvest(string Stage, long Key,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CardSnapshot>? Cards = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Slot = null);

/// <summary>Public, ordered presentation facts. Never serialize a host event, prompt or movement.</summary>
public sealed record LanBattleCue(long Sequence, long Revision, BattleCueKind Kind, int SourceSeat,
    IReadOnlyList<int> TargetSeats, string Label, string ActorName, DamageNature Nature)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? CardKind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardSnapshot? PublicCard { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayCounters? Counters { get; init; }
    // Only for the publicly identified field card of Snatch/Dismantlement.
    // A concealed equipment slot can be known even if its face is not.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PublicCardId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardZoneKind? OriginZone { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JudgmentCueStage? JudgmentStage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JudgmentTitle { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JudgmentOutcome { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DuelOpponentSeat { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? EffectCardKind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? EffectNullified { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ChainDepth { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsChained { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsFaceDown { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FireAttackPaymentCue? FireAttackPayment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Suit? RevealedSuit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LanHarvest? Harvest { get; init; }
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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? TargetNames { get; init; }
}

/// <summary>
/// Whitelist only public facts and give them contiguous room-local sequence numbers
/// independent of private events. Historical names are kept for multi-stage bosses.
/// </summary>
internal sealed class PublicBattleFeed(bool preserveTargetNames = false)
{
    private const int Capacity = 64;
    private const int HistoryCapacity = 4096;
    private readonly BattleCueProjectionState _projection = new();
    private readonly Dictionary<long, (long Key, Dictionary<int, int> Slots)> _harvestPools = [];
    private readonly Queue<LanBattleCue> _tail = new();
    private readonly Queue<LanBattleCue> _history = new();
    private long _sequence;
    public IReadOnlyList<LanBattleCue> Snapshot { get; private set; } = [];
    internal PublicHandProjection Hands { get; } = new();

    private static string PublicName(GameSnapshot view, int seat)
    {
        if (seat < 0) return "无来源";
        var player = view.Players.FirstOrDefault(p => p.Seat == seat);
        if (player is { IsGeneralPublic: true, IdentityConcealed: false }) return player.GeneralName;
        if (player is { IsSecondaryGeneralPublic: true, SecondaryGeneralName: { Length: > 0 } secondary }) return secondary;
        if (view.TableOrder is { } order)
            for (var i = 0; i < order.Count; i++)
                if (order[i] == seat) return $"{i + 1} 号位";
        return $"{seat + 1} 号位";
    }

    private void Push(LanBattleCue cue)
    {
        _tail.Enqueue(cue);
        if (_tail.Count <= Capacity) return;
        _history.Enqueue(_tail.Dequeue());
        if (_history.Count > HistoryCapacity - Capacity) _history.Dequeue();
    }

    // Live snapshots stay small. A single long AI turn or a coalesced stream
    // update may need more than one tail to play through from the last cue.
    internal IReadOnlyList<LanBattleCue> ReadRange(long after, long through)
    {
        if (after < 0 || through < after || through > _sequence)
            throw new RoomException("演出序号超出本局范围。", 400);
        if (after < _sequence - _history.Count - _tail.Count)
            throw new RoomException("这段演出已过期，请查看当前牌桌。", 410);
        return _history.Concat(_tail).Where(cue => cue.Sequence > after && cue.Sequence <= through).ToArray();
    }

    internal void AppendStage(long revision, ShanheBossStageStartedEvent stage, string before, string after)
    {
        Hands.Forget(stage.BossSeat);
        Push(new(++_sequence, revision, BattleCueKind.Stage, stage.BossSeat, [stage.BossSeat],
            $"转为 {after} · 体力 {stage.Hp}/{stage.MaxHp}", before, DamageNature.Normal)
        {
            RemainingHp = stage.Hp, MaximumHp = stage.MaxHp, TargetNames = [after]
        });
        Snapshot = Array.AsReadOnly(_tail.ToArray());
    }

    private static CardSnapshot Printed(CardSnapshot card) =>
        new(card.Id, card.Kind, card.Suit, card.Rank, card.DisplayName, card.RankText);

    // Only the public opening sequence is sent as an identifier. A repeated
    // effect under the same use still opens a new ordered pool of cards.
    private LanHarvest? HarvestCue(BattleCue cue)
    {
        if (cue.SourceCardUseResolutionId is not { } use) return null;
        if (cue is { Kind: BattleCueKind.PublicReveal, HarvestCards: { Count: > 0 } cards })
        {
            _harvestPools[use] = (_sequence + 1, cards.Select((card, index) => (card.Id, index))
                .ToDictionary(entry => entry.Id, entry => entry.index));
            return new("Open", _sequence + 1, Array.AsReadOnly(cards.Select(Printed).ToArray()));
        }
        if (!_harvestPools.TryGetValue(use, out var pool)) return null;
        if (cue is { Kind: BattleCueKind.PublicReveal, IsUseCompletion: true })
        {
            _harvestPools.Remove(use);
            return new("Close", pool.Key);
        }
        // A pickup can only consume a slot previously opened in this use. A
        // transfer never introduces a face or emits an arbitrary physical ID.
        return cue is { Kind: BattleCueKind.CardTransfer, OriginZone: CardZoneKind.Processing,
            SourceSeat: -1, PublicCardId: { } id, TargetSeats.Count: 1 } && pool.Slots.Remove(id, out var slot)
            ? new("Pick", pool.Key, Slot: slot) : null;
    }

    // Use only committed acquisitions and public player data. The host's
    // shopping page, payment, replacement choices and card faces stay private.
    private static IEnumerable<BattleCue> DuelNotices(IEnumerable<EventEnvelope> events, GameSnapshot view)
    {
        foreach (var fact in events)
        {
            BattleCue Notice(int seat, string label) => new(fact.Sequence, BattleCueKind.DuelNotice, seat,
                [], label, PublicName(view, seat)) { Revision = fact.Revision };
            switch (fact.Payload)
            {
                case GameStartedEvent:
                    foreach (var player in view.Players)
                        if (player is { IsGeneralPublic: true, IdentityConcealed: false })
                            yield return Notice(player.Seat, "出战");
                    break;
                case WushuangTacticAcquiredEvent t when
                    view.Players.Any(p => p.Seat == t.Seat && p.WushuangTacticIds?.Contains(t.TacticId) == true) &&
                    WushuangTactics.ById.TryGetValue(t.TacticId, out var tactic):
                    yield return Notice(t.Seat, (t.IsOpening ? "选择初始战法" : "购买战法") + $"【{tactic.Name}】");
                    break;
                case WushuangOfferBoughtEvent { OfferKind: WushuangOfferKind.Card } card:
                    yield return Notice(card.Seat, "购买了一张卡牌");
                    break;
                case WushuangOfferBoughtEvent { SkillId: { } id } purchase:
                    var owner = view.Players.FirstOrDefault(p => p.Seat == purchase.Seat);
                    if (owner is { IsGeneralPublic: true, IdentityConcealed: false } &&
                        owner.Skills?.FirstOrDefault(s => s.Id == id) is { } skill)
                        yield return Notice(purchase.Seat, $"购买技能【{skill.Name}】");
                    break;
            }
        }
    }

    public void Append(IEnumerable<EventEnvelope> events, GameSnapshot view)
    {
        var committed = events as EventEnvelope[] ?? events.ToArray();
        IEnumerable<BattleCue> batch = BattleCueProjector.Project(committed, view, _projection, includeWholeBatch: true);
        if (view.Wushuang is not null)
            batch = batch.Concat(DuelNotices(committed, view)).OrderBy(cue => cue.Sequence);
        List<BattleCue>? publicGains = null;
        var previous = _sequence;
        foreach (var cue in batch)
        {
            // An actual armor judgment has begun. Other inquiries (including
            // private response offers) remain outside the room's public stream.
            if (cue.IsInquiry && cue is not { Kind: BattleCueKind.Judgment,
                JudgmentStage: JudgmentCueStage.Requested, JudgmentOutcome: not null }) continue;
            var actor = view.Players.FirstOrDefault(player => player.Seat == cue.SourceSeat);
            var name = PublicName(view, cue.SourceSeat);
            var harvest = HarvestCue(cue);
            // Only public outcomes of explicit target selections are marked.
            // Generic transfers (e.g. gifts) and arbitrary moves stay out.
            var targetEffect = cue.IsTargetMovement;
            var targetCard = targetEffect && cue.CardKind is { } kind
                ? $"【{CardCatalog.Get(kind).DisplayName}】"
                : cue.OriginZone switch
                {
                    CardZoneKind.Equipment => "一张装备牌",
                    CardZoneKind.Judgment => "一张判定牌",
                    _ => "一张手牌"
                };
            // Never forward free-form choice text, a viewer-relative turn label, the hidden
            // material ID of a virtual use or an unrevealed owner's skill.
            var label = cue.Kind switch
            {
                BattleCueKind.Card or BattleCueKind.Response when cue.CardKind.HasValue => cue.Label,
                BattleCueKind.Judgment when cue.JudgmentStage.HasValue && cue.JudgmentOutcome is not null => cue.Label,
                BattleCueKind.FaceState when cue.IsFaceDown.HasValue && cue.TargetSeats.Count == 1 => cue.Label,
                BattleCueKind.ChainState when cue.IsChained.HasValue && cue.TargetSeats.Count == 1 => cue.Label,
                BattleCueKind.LightningTransfer when cue.TargetSeats.Count == 1 => cue.Label,
                BattleCueKind.FireAttackResult when cue.FireAttackPayment.HasValue && cue.TargetSeats.Count == 1 => cue.Label,
                BattleCueKind.Skill when actor is not null && cue.SkillId is { } skill &&
                    (actor.IsGeneralPublic && actor.Skills?.Any(s => s.ContentId == skill) == true ||
                     actor.IsSecondaryGeneralPublic && actor.SecondarySkills?.Any(s => s.ContentId == skill) == true) => cue.Label,
                BattleCueKind.Weapon when cue.IsWeaponActivated && cue.WeaponKind is { } weapon =>
                    CardCatalog.Get(weapon).DisplayName,
                BattleCueKind.Turn => $"{name}的回合",
                BattleCueKind.DuelNotice => cue.Label,
                BattleCueKind.PublicReveal when harvest is not null || cue.PublicCard is not null ||
                    cue is { RevealedSuit: not null, CardKind: not null, OriginSeat: not null } => cue.Label,
                BattleCueKind.CardTransfer when harvest is { Stage: "Pick" } =>
                    cue.PublicCard is { } picked ? $"获得【{CardCatalog.Get(picked.Kind).DisplayName}】" : "获得一张牌",
                BattleCueKind.CardTransfer when targetEffect => "获得" + targetCard,
                BattleCueKind.CardDiscard when targetEffect => "弃置" + targetCard,
                BattleCueKind.CardRemoved when targetEffect => targetCard + "移出游戏",
                BattleCueKind.Damage or BattleCueKind.HpLoss or BattleCueKind.Recovery or BattleCueKind.Draw or
                    BattleCueKind.Dying or BattleCueKind.Death or BattleCueKind.Rescued or BattleCueKind.ChainPropagation => cue.Label,
                _ => null
            };
            if (label is null) continue;
            if (cue is { Kind: BattleCueKind.CardTransfer, TargetSeats.Count: 1, PublicCard: { IsBone: false } } &&
                (harvest is { Stage: "Pick" } ||
                 targetEffect && cue.OriginZone is CardZoneKind.Equipment or CardZoneKind.Judgment))
                (publicGains ??= []).Add(cue);
            var face = harvest is not null ? null : cue.HasJudgmentCard ? cue.JudgmentCard : cue.PublicCard;
            Push(new(++_sequence, cue.Revision, cue.Kind, cue.SourceSeat, cue.TargetSeats, label, name, cue.Nature)
            {
                CardKind = harvest is not null ? null : cue.CardKind ?? cue.WeaponKind ?? face?.Kind,
                SkillId = cue.SkillId, HpDelta = cue.HpDelta,
                Counters = cue.Kind is BattleCueKind.Card or BattleCueKind.Turn &&
                    actor is { IsGeneralPublic: true, IdentityConcealed: false }
                    ? cue.Counters : null,
                RemainingHp = cue.RemainingHp, MaximumHp = cue.MaximumHp, DrawCount = cue.DrawCount,
                OriginSeat = cue.OriginSeat,
                OriginZone = targetEffect ? cue.OriginZone : null,
                PublicCardId = targetEffect ? cue.PublicCardId : null,
                JudgmentStage = cue.JudgmentStage, JudgmentTitle = cue.JudgmentTitle, JudgmentOutcome = cue.JudgmentOutcome,
                DuelOpponentSeat = cue.DuelOpponentSeat,
                EffectCardKind = cue.EffectCardKind, EffectNullified = cue.EffectNullified, ChainDepth = cue.ChainDepth,
                IsChained = cue.IsChained, IsFaceDown = cue.IsFaceDown, FireAttackPayment = cue.FireAttackPayment,
                RevealedSuit = cue.RevealedSuit,
                TargetNames = preserveTargetNames && cue.TargetSeats.Count > 0
                    ? Array.AsReadOnly(cue.TargetSeats.Select(seat => PublicName(view, seat)).ToArray()) : null,
                Harvest = harvest, PublicCard = face is null ? null : Printed(face)
            });
        }
        Hands.Observe(committed, view, publicGains);
        if (_sequence != previous) Snapshot = Array.AsReadOnly(_tail.ToArray());
    }
}
