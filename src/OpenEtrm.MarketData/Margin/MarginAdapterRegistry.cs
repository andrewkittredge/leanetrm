using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Margin;

/// <summary>
/// Centralized contract-enforcement facade for any IMarginMethodologyAdapter (built-in or private).
/// Enforces request/receipt parity, declared provenance, synthetic opt-in, and knowledge cutoff bounds.
/// </summary>
public static class MarginAssessment
{
    public static async Task<MarginAssessmentReceipt> CalculateAsync(
        IMarginMethodologyAdapter adapter,
        MarginCalculationRequest request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (adapter is null || adapter.Descriptor is null)
            throw new MarketDataException("margin_adapter_registry", "Supply a valid margin methodology adapter.");
        if (request is null)
            throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (adapter.Descriptor.MethodFamily != request.MethodFamily ||
            adapter.Descriptor.MethodVersion != request.MethodVersion)
            throw new MarketDataException("margin_policy_unsupported",
                $"Margin adapter '{adapter.Descriptor.AdapterId}' serves {adapter.Descriptor.MethodFamily}/{adapter.Descriptor.MethodVersion}, not {request.MethodFamily}/{request.MethodVersion}.");
        if (request.Purpose == MarginPurpose.HypotheticalWhatIf && !adapter.Descriptor.SupportsWhatIf)
            throw new MarketDataException("margin_policy_unsupported",
                $"Margin adapter '{adapter.Descriptor.AdapterId}' does not support hypothetical what-if calculations.");

        var receipt = await adapter.CalculateAsync(request, ct);
        ct.ThrowIfCancellationRequested();
        if (receipt is null)
            throw new MarketDataException("margin_receipt", "Margin adapter returned no assessment receipt.");

        if (receipt.ResultKind == MarginResultKind.SyntheticProxy && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted",
                "Margin adapter returned SyntheticProxy provenance without explicit caller permission.");

        var cutoffDate = DateOnly.FromDateTime(request.KnowledgeCutoffUtc.UtcDateTime);
        if (receipt.PublicationDate > cutoffDate ||
            receipt.SourceDocuments.Any(d =>
                d.AcquisitionKind is not ("http_response" or "synthetic_loopback_http") &&
                d.RetrievedAtUtc > request.KnowledgeCutoffUtc))
            throw new MarketDataException("margin_knowledge_cutoff",
                "Margin assessment consumed parameters or evidence published or retained after the explicit knowledge cutoff.");

        var expectedInputSha = request.ComputeInputSha256();
        if (receipt.RequestId != request.RequestId ||
            receipt.AdapterId != adapter.Descriptor.AdapterId ||
            receipt.MethodFamily != request.MethodFamily ||
            receipt.MethodVersion != request.MethodVersion ||
            receipt.ParameterSetVersion != request.ParameterSetVersion ||
            receipt.Purpose != request.Purpose ||
            receipt.Scope != request.Scope ||
            receipt.EffectiveDate != request.EffectiveDate ||
            receipt.ValuationAtUtc != request.ValuationAtUtc ||
            receipt.KnowledgeCutoffUtc != request.KnowledgeCutoffUtc ||
            receipt.CalculationCurrency != request.CalculationCurrency ||
            !adapter.Descriptor.SupportedResultKinds.Contains(receipt.ResultKind) ||
            receipt.InputSha256 != expectedInputSha)
            throw new MarketDataException("margin_receipt",
                "Margin assessment receipt identity, scope, provenance, dates or input digest disagree with the request.");

        return receipt;
    }
}

/// <summary>
/// Explicit, fail-closed dispatch table for registered margin methodology adapters.
/// Never falls back from an official/external adapter to a synthetic proxy or alternate methodology.
/// </summary>
public sealed class MarginAdapterRegistry
{
    private readonly ImmutableDictionary<string, IMarginMethodologyAdapter> byId;

    public ImmutableArray<MarginAdapterDescriptor> Descriptors { get; }

    public MarginAdapterRegistry(IEnumerable<IMarginMethodologyAdapter> adapters)
    {
        if (adapters is null)
            throw new MarketDataException("margin_adapter_registry", "Supply an explicit collection of margin adapters.");
        var builder = ImmutableDictionary.CreateBuilder<string, IMarginMethodologyAdapter>(StringComparer.Ordinal);
        var desc = ImmutableArray.CreateBuilder<MarginAdapterDescriptor>();
        foreach (var adapter in adapters)
        {
            if (adapter is null || adapter.Descriptor is null)
                throw new MarketDataException("margin_adapter_registry", "Registered margin adapters cannot be null.");
            if (!builder.TryAdd(adapter.Descriptor.AdapterId, adapter))
                throw new MarketDataException("margin_adapter_registry", $"Duplicate margin adapter id '{adapter.Descriptor.AdapterId}'.");
            desc.Add(adapter.Descriptor);
        }
        byId = builder.ToImmutable();
        Descriptors = desc.ToImmutable();
    }

    public IMarginMethodologyAdapter Resolve(string adapterId, MarginMethodFamily expectedMethodFamily)
    {
        if (string.IsNullOrWhiteSpace(adapterId) || !byId.TryGetValue(adapterId, out var adapter))
            throw new MarketDataException("margin_adapter_not_found", $"Margin adapter '{adapterId}' is not registered.");
        if (adapter.Descriptor.MethodFamily != expectedMethodFamily)
            throw new MarketDataException("margin_policy_unsupported",
                $"Margin adapter '{adapterId}' serves {adapter.Descriptor.MethodFamily}, not {expectedMethodFamily}.");
        return adapter;
    }

    public Task<MarginAssessmentReceipt> CalculateAsync(string adapterId, MarginCalculationRequest request, CancellationToken ct)
    {
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        var adapter = Resolve(adapterId, request.MethodFamily);
        // Never catch and fall back to another adapter or synthetic proxy.
        return MarginAssessment.CalculateAsync(adapter, request, ct);
    }
}
