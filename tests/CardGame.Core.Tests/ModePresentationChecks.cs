using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Modes.Standard;

internal static class ModePresentationChecks
{
    public static void RevealCommandValidatesPromptBeforeSlot()
    {
        var host = new RevealHost();
        var feature = (IMatchModeCommandHandler)Feature(Mode("national:test", ContentModeKind.NationalWarLite), () => host);
        var command = new RevealGeneralCommand(0, GeneralSelectionSlot.Primary, 0, new PromptId(5));
        Require(feature.Submit(command).Accepted, "A response prompt permits a legal reveal.");
        host.Validation = new(CommandErrorCode.InvalidPrompt, "stale");
        Require(feature.Submit(command with { Slot = (GeneralSelectionSlot)999 }).Error?.Code == CommandErrorCode.InvalidPrompt,
            "Prompt validation retains precedence over malformed slots and never opens a second payment or action boundary.");
        host.Validation = null; host.Kind = DecisionKind.SelectGeneral;
        Require(feature.Submit(command).Error?.Code == CommandErrorCode.IllegalAction,
            "A general-selection prompt cannot become a revealable response merely because the mode supports reveal.");
        host.Kind = DecisionKind.PlayCard;
        var ordinary = (IMatchModeCommandHandler)Feature(Mode("identity:test", ContentModeKind.Identity), () => host);
        Require(!ordinary.Submit(command).Accepted, "An ordinary identity game cannot reveal a general.");
    }

    private static IMatchModePresentation Feature(ContentModeDefinition mode, Func<IModeNationalRevealHost>? reveal = null,
        GameOptions? options = null) =>
        (IMatchModePresentation)new StandardModeProfileFactory().Create(Context(mode, reveal, options));

    private static ModeFeatureCreationContext Context(ContentModeDefinition mode,
        Func<IModeNationalRevealHost>? reveal = null, GameOptions? options = null)
    {
        var hosts = new ModeHostRegistry().Register<IModeSetupRandom>(() => new NoRandom());
        if (reveal is not null) hosts.Register(reveal);
        return new ModeFeatureCreationContext(
            options ?? new GameOptions { PlayerCount = 8, AdvanceAfterHumanCommands = false }, mode, ContentRegistry.Build(), hosts);
    }
    private static ContentModeDefinition Mode(string id, ContentModeKind kind) => new(id, "测试", 8, 8,
        new Dictionary<string, int>(), ModeKind: kind,
        TeamCounts: kind == ContentModeKind.Team ? new Dictionary<string, int> { ["team:a"] = 4, ["team:b"] = 4 } : null);
    private sealed class NoRandom : IModeSetupRandom
    {
        public int Next(int maximum) => throw new InvalidOperationException("A presentation constructor cannot consume gameplay random.");
        public void Shuffle<T>(IList<T> values) => throw new InvalidOperationException("A presentation constructor cannot shuffle gameplay state.");
    }
    private sealed class RevealHost : IModeNationalRevealHost
    {
        internal DecisionKind Kind { get; set; } = DecisionKind.RespondDodge;
        internal CommandError? Validation { get; set; }
        public DecisionKind? PendingKind => Kind;
        public CommandError? ValidateHumanPrompt(int actorSeat, DecisionKind expectedKind, PromptId? promptId, CommandErrorCode inactiveCode)
        { return Validation; }
        public IReadOnlyList<GeneralSelectionSlot> LegalRevealSlots(int actorSeat) { return [GeneralSelectionSlot.Primary]; }
        public CommandResult Accept(Action action) { action(); return new(true, null, 0, null!); }
        public CommandResult Reject(CommandErrorCode code, string message) { return new(false, new(code, message), 0, null!); }
        public void RevealHumanGeneral(GeneralSelectionSlot slot, bool advanceToHumanBoundary) {}
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
