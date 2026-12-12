namespace CardGame.Core;

/// <summary>
/// One character in one match. General definitions supply initial content;
/// mutable attributes and skill grants belong to this instance, not the engine.
/// </summary>
public sealed partial class CharacterState
{
    private IReadOnlyList<XiaHuiCardRestriction>? _xiaHuiRestrictions;
    internal IReadOnlyList<XiaHuiCardRestriction>? XiaHuiRestrictions
    {
        get => _xiaHuiRestrictions;
        set => _xiaHuiRestrictions = value is null ? null : Array.AsReadOnly(value.ToArray());
    }
    internal QimeiPairGrant? QimeiActivePair { get; set; }
    internal List<ZhuijiPlayGrant> ZhuijiPlayDebts { get; } = [];
    internal IdentityConcealmentState? IdentityConcealment { get; set; }
    public bool IdentityConcealed => IdentityConcealment is not null;
    public bool HasHpValue => !IdentityConcealed;
    private readonly List<ZaowangIdentityGrant> _zaowangGrants = [];
    internal IReadOnlyList<ZaowangIdentityGrant> ZaowangGrants => _zaowangGrants.AsReadOnly();
    internal void AddZaowangGrant(ZaowangIdentityGrant grant)
    {
        if (grant.TargetSeat != Seat || _zaowangGrants.Any(g => g.FrameId == grant.FrameId))
            throw new InvalidOperationException("An identity grant must belong to its unique actual recipient.");
        _zaowangGrants.Add(grant);
    }
    public const string PrimarySkillSource = "template:primary";
    public const string SecondarySkillSource = "template:secondary";
    private GeneralDefinition _general = null!;
    private GeneralDefinition? _secondaryGeneral;
    private Role _role;

    public required int Seat { get; init; }
    public required string Name { get; init; }
    public required bool IsHuman { get; init; }
    public required Role Role { get => _role; init => _role = value; }

    internal void ExchangeIdentityWith(CharacterState other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other) || Seat == other.Seat)
            throw new InvalidOperationException("Identity exchange requires two distinct characters.");
        (_role, other._role) = (other._role, _role);
    }
    public string? TeamId { get; init; }
    public bool TeamRevealed { get; set; }
    public string? NationalFactionId { get; init; }
    public string? ChosenFactionId { get; set; }
    public bool FactionRevealed { get; set; }
    public required bool RoleRevealed { get; set; }
    public required GeneralDefinition General
    {
        get => _general;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            BindTemplateSkills(PrimarySkillSource, value);
            _general = value;
        }
    }
    private bool _generalSelected;
    public required bool GeneralSelected
    {
        get => _generalSelected;
        set { _generalSelected = value; if (value) SkillGrants.AdmitSkillStates(); }
    }
    // Owned by this seat's current setup selection; command replay rebuilds it.
    internal IReadOnlyList<GeneralDefinition>? GeneralDraftCandidates { get; set; }
    private bool _generalRevealed;
    public required bool GeneralRevealed
    {
        get => _generalRevealed;
        set { _generalRevealed = value; if (value) SkillGrants.AdmitSkillStates(); }
    }
    public GeneralDefinition? SecondaryGeneral
    {
        get => _secondaryGeneral;
        set
        {
            BindTemplateSkills(SecondarySkillSource, value);
            _secondaryGeneral = value;
        }
    }
    private bool _secondaryGeneralSelected;
    public bool SecondaryGeneralSelected
    {
        get => _secondaryGeneralSelected;
        set { _secondaryGeneralSelected = value; if (value) SkillGrants.AdmitSkillStates(); }
    }
    private bool _secondaryGeneralRevealed;
    public bool SecondaryGeneralRevealed
    {
        get => _secondaryGeneralRevealed;
        set { _secondaryGeneralRevealed = value; if (value) SkillGrants.AdmitSkillStates(); }
    }
    private int _maxHp;
    public required int MaxHp
    {
        get => HasShenPangTongKunyu ? 1 : _maxHp;
        set
        {
            _maxHp = HasShenPangTongKunyu ? 1 : SkillGrants.Grants.Any(g => g.IsEnabled && g.SkillId == "wushuang:tactic-2020") ? 7 : value;
            SynchronizeHappyQiaoMaximum(_maxHp);
        }
    }
    private int _hp;
    public required int Hp
    {
        get => ReadHappyQiaoHpOrOrdinary(_hp);
        set { if (!TryWriteHappyQiaoHp(value)) _hp = value; }
    }
    internal int AppliedDamageParticipationCount { get; set; }
    internal bool HasEnteredDying { get; set; }
    public GeneralGender? GenderOverride { get; set; }
    internal Func<CharacterState,GeneralGender?>? GeneralLibraryGenderQuery {get;set;}
    public GeneralGender Gender => IdentityConcealed ? GeneralGender.Male : GeneralLibraryGenderQuery?.Invoke(this) ?? GenderOverride ?? General.Gender;
    public bool IsAlive { get; set; } = true;
    internal bool IsResting { get; set; }
    internal bool ReturnedFromRestThisTurn { get; set; }
    internal Func<DeathFrame, bool>? DeathRestRule { get; set; }
    internal bool SkipNextDrawPhase { get; set; }
    public int AlcoholDamageBonus { get; set; }
    public bool HasAlcoholEffect { get => AlcoholDamageBonus > 0; set => AlcoholDamageBonus = value ? 1 : 0; }
    public bool UsedPlayPhaseAlcoholThisTurn { get; set; }
    public bool IsChained { get; set; }
    public bool EquipmentAreaAbolished { get; set; }
    public Dictionary<EquipmentSlot, int> EquipmentSlotCapacities { get; } = [];
    internal int AvailableEquipmentSlotCount => Enum.GetValues<EquipmentSlot>().Count(slot => EquipmentSlotCapacity(slot) > 0);
    public int EquipmentSlotCapacity(EquipmentSlot slot) => EquipmentAreaAbolished ? 0 : EquipmentSlotCapacities.GetValueOrDefault(slot, 1);
    public bool JudgmentAreaAbolished { get; set; }
    public Dictionary<PlayerMarkerKind, int> Markers { get; } = [];
    public Dictionary<(PlayerMarkerKind Marker, int SkillOwnerSeat), int> MarkerSourceCounts { get; } = [];
    public List<OneUseDamageShield> OneUseDamageShields { get; } = [];
    public CharacterSkillSet SkillGrants { get; } = new();
    public IReadOnlyList<string> AcquiredSkillIds => SkillGrants.Grants
        .Where(grant => grant.IsEnabled && grant.SourceId.StartsWith("acquired:", StringComparison.Ordinal))
        .Select(grant => grant.SkillId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    public IReadOnlyList<string> TurnGrantedSkillIds => SkillGrants.Grants
        .Where(grant => grant.IsEnabled && grant.SourceId.StartsWith("turn:", StringComparison.Ordinal))
        .Select(grant => grant.SkillId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    public IReadOnlyList<string> PhaseGrantedSkillIds => SkillGrants.Grants
        .Where(grant => grant.IsEnabled && grant.PhaseExpiry is not null)
        .Select(grant => grant.SkillId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    public bool IsFaceDown { get; set; }

    private void BindTemplateSkills(string sourceId, GeneralDefinition? template)
    {
        var ids = (template?.Skills ?? []).Select(skill => skill.ContentId).OfType<string>()
            .Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        // Validate the complete replacement before removing any current grants.
        foreach (var id in ids)
        {
            _ = new ContentId(id);
            var existing = SkillGrants.Grants.SingleOrDefault(grant => grant.GrantId == $"{sourceId}:{id}");
            if (existing is not null && (existing.SkillId != id || existing.SourceId != sourceId))
                throw new InvalidOperationException($"Default skill grant '{sourceId}:{id}' has a conflicting owner.");
        }
        // A real template replacement clears stale qualification even when
        // the replacement happens to retain the same skill/grant instance.
        foreach (var grant in SkillGrants.Grants.Where(grant => grant.SourceId == sourceId &&
                     grant.PrintedLordQualification is { } q && q.GeneralId != template?.Id))
            SkillGrants.SetPrintedLordQualification(grant.GrantId, null);
        foreach (var grant in SkillGrants.Grants.Where(grant => grant.SourceId == sourceId && !ids.Contains(grant.SkillId)))
            SkillGrants.RemoveGrant(grant.GrantId);
        foreach (var id in ids)
        {
            var grantId = $"{sourceId}:{id}";
            if (SkillGrants.Grants.Any(grant => grant.GrantId == grantId)) continue;
            SkillGrants.Grant(new SkillGrant(grantId, id, grantId, sourceId));
        }
    }
}
