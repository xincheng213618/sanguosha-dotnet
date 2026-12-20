#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreGameEngineZhaoZhongProvenanceState : Contracts.ICoreGameEngineZhaoZhongProvenanceZhaoZhongDrawInvocationCountsZhaoZhongDrawInvoiceFactsZhaoZhongDrawInvoicesAccess
{
    private Dictionary<long, int> _zhaoZhongDrawInvocationCounts = [];

    private IReadOnlyList<NativeDrawInvocationRecordedEvent>? _zhaoZhongDrawInvoiceFacts = default !;

    private Dictionary<(int Turn, int Recipient), NativeDrawInvocationRecordedEvent[]> _zhaoZhongDrawInvoices = [];

    ref IReadOnlyList<NativeDrawInvocationRecordedEvent>? Contracts.ICoreGameEngineZhaoZhongProvenanceZhaoZhongDrawInvocationCountsZhaoZhongDrawInvoiceFactsZhaoZhongDrawInvoicesAccess._zhaoZhongDrawInvoiceFacts => ref _zhaoZhongDrawInvoiceFacts;

    ref Dictionary<(int Turn, int Recipient), NativeDrawInvocationRecordedEvent[]> Contracts.ICoreGameEngineZhaoZhongProvenanceZhaoZhongDrawInvocationCountsZhaoZhongDrawInvoiceFactsZhaoZhongDrawInvoicesAccess._zhaoZhongDrawInvoices => ref _zhaoZhongDrawInvoices;

    ref Dictionary<long, int> Contracts.ICoreGameEngineZhaoZhongProvenanceZhaoZhongDrawInvocationCountsZhaoZhongDrawInvoiceFactsZhaoZhongDrawInvoicesAccess._zhaoZhongDrawInvocationCounts => ref _zhaoZhongDrawInvocationCounts;
}
