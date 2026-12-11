#nullable enable

namespace CardGame.Core.EngineOwners;

internal interface ICharacterHeQiOlCoreProgramSelectionModulesOperations : IProgramRuntimeOperations
{
    IProgramSelectionQueries ProgramSelectionQueries { get; }
}
