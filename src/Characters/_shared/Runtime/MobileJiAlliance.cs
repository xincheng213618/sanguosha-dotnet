using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal enum MobileJiGeneral { LiDian, YueJin, ZhangLiao }

internal interface IMobileJiAlliance : IProgramRuntimeOperations
{
    bool Active(int owner, MobileJiGeneral ally);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class MobileJiAlliance(IMatchParticipantStateAccess participants, IProgramSkillGrantQueries skills,
    ICoreMatchDefinitionModeDefinitionAccess mode, CoreMatchSetupDefinitionsEntries setup) : IMobileJiAlliance
{
    private const string LiDian = "mobile:ji-li-dian";
    private const string YueJin = "mobile:ji-yue-jin";
    private const string ZhangLiao = "mobile:ji-zhang-liao";

    public bool Active(int owner, MobileJiGeneral ally)
    {
        var required = ally switch
        {
            MobileJiGeneral.LiDian => LiDian,
            MobileJiGeneral.YueJin => YueJin,
            MobileJiGeneral.ZhangLiao => ZhangLiao,
            _ => null
        };
        if (required is null || (uint)owner >= (uint)participants.Players.Count) return false;
        var self = participants.At(owner);
        if (!self.IsAlive || !skills.ActiveGrants(owner).Any(grant => grant.SkillId switch
        {
            LiDian + "-heyu" => required != LiDian && HasGeneral(self, LiDian),
            YueJin + "-heyu" => required != YueJin && HasGeneral(self, YueJin),
            ZhangLiao + "-heyu" => required != ZhangLiao && HasGeneral(self, ZhangLiao),
            _ => false
        })) return false;

        // Only the owner's Heyu must be effective. The other seat supplies the named general.
        return participants.Players.Any(other => other.Seat != owner && other.IsAlive &&
            HasGeneral(other, required) && SameCamp(self, other));
    }

    private static bool HasGeneral(CharacterState player, string id) =>
        player.GeneralSelected && player.General.Id == id ||
        player.SecondaryGeneralSelected && player.SecondaryGeneral?.Id == id;

    private bool SameCamp(CharacterState self, CharacterState other) => mode._modeDefinition.ModeKind switch
    {
        ContentModeKind.Identity or ContentModeKind.Team =>
            CoreGameEngineProgramOwnedCardDistributionsRuntime.AreProgramDistributionAllies(self, other),
        ContentModeKind.NationalWarLite => setup.GetEffectiveFactionId(self) is { } faction &&
            setup.GetEffectiveFactionId(other) == faction,
        _ => false
    };
}
