#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CharacterHuangChongMobileShiState : Contracts.ICharacterHuangChongMobileShiShiHcLedgerCacheShiHcLedgerCacheCountShiHcLedgerCacheHeadShiHcLedgerCacheTailAccess
{
    private NativeOwners.ShiHcLedgerView? _shiHcLedgerCache = default !;

    private int _shiHcLedgerCacheCount = -1;

    private IGameEvent? _shiHcLedgerCacheHead = default !;

    private IGameEvent? _shiHcLedgerCacheTail = default !;

    ref NativeOwners.ShiHcLedgerView? Contracts.ICharacterHuangChongMobileShiShiHcLedgerCacheShiHcLedgerCacheCountShiHcLedgerCacheHeadShiHcLedgerCacheTailAccess._shiHcLedgerCache => ref _shiHcLedgerCache;

    ref int Contracts.ICharacterHuangChongMobileShiShiHcLedgerCacheShiHcLedgerCacheCountShiHcLedgerCacheHeadShiHcLedgerCacheTailAccess._shiHcLedgerCacheCount => ref _shiHcLedgerCacheCount;

    ref IGameEvent? Contracts.ICharacterHuangChongMobileShiShiHcLedgerCacheShiHcLedgerCacheCountShiHcLedgerCacheHeadShiHcLedgerCacheTailAccess._shiHcLedgerCacheHead => ref _shiHcLedgerCacheHead;

    ref IGameEvent? Contracts.ICharacterHuangChongMobileShiShiHcLedgerCacheShiHcLedgerCacheCountShiHcLedgerCacheHeadShiHcLedgerCacheTailAccess._shiHcLedgerCacheTail => ref _shiHcLedgerCacheTail;
}
