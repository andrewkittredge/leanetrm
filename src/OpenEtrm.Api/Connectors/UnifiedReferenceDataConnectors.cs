using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

/// <summary>
/// Unifies the existing CmeReferenceCapture behind IReferenceDataConnector without altering existing intake semantics.
/// </summary>
public sealed class CmeReferenceDataConnector : IReferenceDataConnector
{
    private readonly HttpClient http;
    private readonly CmeReferenceSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public CmeReferenceDataConnector(
        HttpClient http,
        CmeReferenceSettings settings,
        ConnectorProvenanceKind provenanceKind = ConnectorProvenanceKind.OfficialExchangeApi,
        string connectorId = "cme_reference_v3")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit CME reference settings.");
        if (provenanceKind != ConnectorProvenanceKind.OfficialExchangeApi)
            throw new MarketDataException("connector_configuration", "CME Reference Data API v3 connector targets CME's official HTTPS endpoints and supports only OfficialExchangeApi provenance.");
        Descriptor = new(
            "CME",
            connectorId,
            "exchange_reference_capture_v1",
            [ConnectorCapability.ReferenceData],
            ConnectorProvenanceKind.OfficialExchangeApi,
            requiresEntitlement: true,
            "Unified CME Reference Data API v3 connector wrapping CmeReferenceCapture. Grants no CME Group data rights.");
    }

    public async Task<ReferenceCaptureResult> CaptureAsync(ReferenceCaptureRequest request, CancellationToken ct)
    {
        if (request is null) throw new MarketDataException("connector_query", "Supply an explicit reference capture request.");
        if (request.Kind == "products" && !request.Products.IsEmpty)
            throw new MarketDataException("connector_query", "CME product catalog capture does not filter by explicit product targets; pass empty Products or use kind 'instruments'.");
        var capture = new CmeReferenceCapture(http, settings);
        ReferenceCapturePackage package = request.Kind switch
        {
            "products" => await capture.Products(ct),
            "instruments" => await capture.Contracts([.. request.Products.Select(p => new CmeProductSelection(p.ProductId, p.ExchangeCode))], ct),
            _ => throw new MarketDataException("connector_query", $"CME reference connector does not support capture kind '{request.Kind}'.")
        };
        return ReferenceCaptureMapper.ToResult(Descriptor, request, package, null);
    }
}

/// <summary>
/// Unifies the existing IceReferenceCapture (operator-retained files) behind IReferenceDataConnector.
/// </summary>
public sealed class IceReferenceDataConnector : IReferenceDataConnector
{
    private readonly IceReferenceSelection selection;

    public ConnectorDescriptor Descriptor { get; }

    public IceReferenceDataConnector(IceReferenceSelection selection, string connectorId = "ice_reference_files")
    {
        this.selection = selection ?? throw new MarketDataException("connector_configuration", "Supply an explicit ICE reference file selection.");
        Descriptor = new(
            "ICE",
            connectorId,
            "exchange_reference_capture_v1",
            [ConnectorCapability.ReferenceData],
            ConnectorProvenanceKind.OperatorRetainedFile,
            requiresEntitlement: false,
            "Unified ICE operator-retained reference file connector wrapping IceReferenceCapture. Grants no ICE redistribution rights.");
    }

    public async Task<ReferenceCaptureResult> CaptureAsync(ReferenceCaptureRequest request, CancellationToken ct)
    {
        if (request is null) throw new MarketDataException("connector_query", "Supply an explicit reference capture request.");
        if (request.Kind != "website_downloads")
            throw new MarketDataException("connector_query", "ICE file reference connector supports only capture kind 'website_downloads'.");
        if (!request.Products.IsEmpty)
        {
            var available = selection.Files.Select(f => (f.Exchange, f.ProductId)).ToHashSet();
            foreach (var target in request.Products)
            {
                if (!available.Contains((target.ExchangeCode, target.ProductId)))
                    throw new MarketDataException("connector_query", $"Requested ICE reference target {target.ExchangeCode}/{target.ProductId} is not present in the configured operator-retained file selection.");
            }
        }
        var package = await IceReferenceCapture.Files(selection, ct);
        var fileDigests = selection.Files
            .OrderBy(f => f.Exchange, StringComparer.Ordinal).ThenBy(f => f.ProductId, StringComparer.Ordinal).ThenBy(f => f.Sha256, StringComparer.Ordinal)
            .Select(f => new { f.Exchange, f.ProductId, f.Kind, f.Sha256 })
            .ToArray();
        return ReferenceCaptureMapper.ToResult(Descriptor, request, package, fileDigests);
    }
}

internal static class ReferenceCaptureMapper
{
    public static ReferenceCaptureResult ToResult(
        ConnectorDescriptor descriptor,
        ReferenceCaptureRequest request,
        ReferenceCapturePackage package,
        object? additionalInputScope)
    {
        var docs = package.Documents.Select(d => new ConnectorEvidenceDocument(
            d.Url, ConnectorValidation.TruncateToMicroseconds(d.ReceivedAtUtc), d.Sha256,
            d.Url.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || d.Url.EndsWith("/pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "application/octet-stream",
            d.AcquisitionKind, Base64DecodedByteLength(d.ContentBase64))).ToImmutableArray();
        var items = package.Records.Select(r => new ReferenceCapturedItem(
            r.Identity.Provider, r.Identity.Exchange, r.Identity.ProductId, r.Identity.InstrumentId,
            r.DocumentSha256, r.Reported.GetRawText())).ToImmutableArray();

        var inputSha = ConnectorValidation.CanonicalJsonSha256(new { request.RequestId, request.Kind, request.Products, additionalInputScope });
        var outputSha = ConnectorValidation.CanonicalJsonSha256(items.Select(i => new { i.ProviderCode, i.ExchangeCode, i.ProductId, i.InstrumentId, i.DocumentSha256 }));
        var receipt = new ConnectorBatchReceipt(
            package.Schema, descriptor.ConnectorId, descriptor.ProviderCode, descriptor.ProvenanceKind,
            request.RequestId, ConnectorValidation.TruncateToMicroseconds(package.StartedAtUtc),
            ConnectorValidation.TruncateToMicroseconds(package.CompletedAtUtc), inputSha, outputSha, docs, tradingEnabled: false);

        return new(receipt, package.Kind, package.State, package.PointInTimeSnapshot, items);
    }

    private static long Base64DecodedByteLength(string base64)
    {
        if (string.IsNullOrEmpty(base64)) return 0;
        var padding = base64.EndsWith("==", StringComparison.Ordinal) ? 2 : base64.EndsWith('=') ? 1 : 0;
        return Math.Max(0L, (base64.Length * 3L) / 4L - padding);
    }
}
