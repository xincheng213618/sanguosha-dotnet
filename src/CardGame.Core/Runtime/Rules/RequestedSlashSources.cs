namespace CardGame.Core;

// A declaration-only activation can supply a named Slash to an existing
// request. The request still owns the target, range, debit and continuation.
internal interface IRequestedSlashSource
{
    bool CanProvide(CharacterState actor, int round);
    void Commit(CharacterState actor, int round, CardKind kind);
}

public sealed partial record CardUseFrame
{
    internal CardConversionSource? RequestedSlashSource { get; init; }
}
