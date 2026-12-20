#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreGameEngineRecipientCategoryMarksState : Contracts.ICoreGameEngineRecipientCategoryMarksRecipientCategoryMarkLedgerStartedRecipientCategoryMarksAccess
{
    private bool _recipientCategoryMarkLedgerStarted = default !;

    // Durable gameplay tokens only. Every unfinished choice/payment belongs to its ProgramSkillFrame.
    private Dictionary<GameEngine.RecipientCategoryMarkKey, RecipientCategoryMarkToken> _recipientCategoryMarks = new();

    ref bool Contracts.ICoreGameEngineRecipientCategoryMarksRecipientCategoryMarkLedgerStartedRecipientCategoryMarksAccess._recipientCategoryMarkLedgerStarted => ref _recipientCategoryMarkLedgerStarted;

    ref readonly Dictionary<GameEngine.RecipientCategoryMarkKey, RecipientCategoryMarkToken> Contracts.ICoreGameEngineRecipientCategoryMarksRecipientCategoryMarkLedgerStartedRecipientCategoryMarksAccess._recipientCategoryMarks => ref _recipientCategoryMarks;
}
