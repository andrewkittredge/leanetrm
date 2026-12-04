using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Connectors;

public enum ConnectorCapability
{
    ReferenceData = 1,
    TradeCapture,
    SettlementPrices,
    IntervalPrices,
    ClearingStatements,
    MarginCalculation
}

/// <summary>
/// Distinguishes licensed exchange/clearing sources from operator-retained files and explicitly synthetic proxies.
/// Public source code grants no exchange API access, data redistribution, or margin methodology license.
/// </summary>
public enum ConnectorProvenanceKind
{
    OfficialExchangeApi = 1,
    OperatorRetainedFile,
    SyntheticProxy
}

public sealed record ConnectorDescriptor
{
    public string ProviderCode { get; }
    public string ConnectorId { get; }
    public string ProtocolVersion { get; }
    public ImmutableArray<ConnectorCapability> SupportedCapabilities { get; }
    public ConnectorProvenanceKind ProvenanceKind { get; }
    public bool RequiresEntitlement { get; }
    public string Notice { get; }

    public ConnectorDescriptor(
        string providerCode,
        string connectorId,
        string protocolVersion,
        ImmutableArray<ConnectorCapability> supportedCapabilities,
        ConnectorProvenanceKind provenanceKind,
        bool requiresEntitlement,
        string notice)
    {
        if (!ConnectorValidation.IsCode(providerCode) || !ConnectorValidation.IsCode(connectorId) ||
            !ConnectorValidation.IsVersion(protocolVersion) ||
            supportedCapabilities.IsDefaultOrEmpty ||
            supportedCapabilities.Any(c => !Enum.IsDefined(c)) ||
            supportedCapabilities.Distinct().Count() != supportedCapabilities.Length ||
            !Enum.IsDefined(provenanceKind) ||
            string.IsNullOrWhiteSpace(notice) || notice.Length > 500)
            throw new MarketDataException("connector_descriptor", "Supply explicit provider, connector, protocol version, distinct capabilities, provenance and notice.");
        if (provenanceKind == ConnectorProvenanceKind.OfficialExchangeApi && !requiresEntitlement)
            throw new MarketDataException("connector_descriptor", "Official exchange connectors must declare that external entitlement is required.");
        ProviderCode = providerCode;
        ConnectorId = connectorId;
        ProtocolVersion = protocolVersion;
        SupportedCapabilities = supportedCapabilities;
        ProvenanceKind = provenanceKind;
        RequiresEntitlement = requiresEntitlement;
        Notice = notice;
    }
}

public sealed record ConnectorEvidenceDocument
{
    public string SourceUri { get; }
    public DateTimeOffset RetrievedAtUtc { get; }
    public string Sha256 { get; }
    public string MediaType { get; }
    public string AcquisitionKind { get; }
    public long ByteLength { get; }

    public ConnectorEvidenceDocument(
        string sourceUri,
        DateTimeOffset retrievedAtUtc,
        string sha256,
        string mediaType,
        string acquisitionKind,
        long byteLength)
    {
        if (string.IsNullOrWhiteSpace(sourceUri) || sourceUri.Length > 2048 ||
            !ConnectorValidation.IsStrictUtc(retrievedAtUtc) ||
            !ConnectorValidation.IsSha256(sha256) ||
            string.IsNullOrWhiteSpace(mediaType) || mediaType.Length > 128 ||
            !ConnectorValidation.IsCode(acquisitionKind) ||
            byteLength < 0)
            throw new MarketDataException("connector_evidence", "Supply a valid source URI, strict UTC instant, SHA-256 digest, media type, acquisition kind and nonnegative length.");
        SourceUri = sourceUri;
        RetrievedAtUtc = retrievedAtUtc;
        Sha256 = sha256;
        MediaType = mediaType;
        AcquisitionKind = acquisitionKind;
        ByteLength = byteLength;
    }
}

public sealed record ConnectorBatchReceipt
{
    public const string IntakeSchema = "openetrm_connector_intake_v1";

    public string Schema { get; }
    public string ConnectorId { get; }
    public string ProviderCode { get; }
    public ConnectorProvenanceKind ProvenanceKind { get; }
    public Guid RequestId { get; }
    public DateTimeOffset StartedAtUtc { get; }
    public DateTimeOffset CompletedAtUtc { get; }
    public string InputSha256 { get; }
    public string OutputSha256 { get; }
    public ImmutableArray<ConnectorEvidenceDocument> Documents { get; }
    public bool TradingEnabled { get; }

    public ConnectorBatchReceipt(
        string schema,
        string connectorId,
        string providerCode,
        ConnectorProvenanceKind provenanceKind,
        Guid requestId,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc,
        string inputSha256,
        string outputSha256,
        ImmutableArray<ConnectorEvidenceDocument> documents,
        bool tradingEnabled = false)
    {
        if (string.IsNullOrWhiteSpace(schema) || schema.Length > 80 ||
            !ConnectorValidation.IsCode(connectorId) || !ConnectorValidation.IsCode(providerCode) ||
            !Enum.IsDefined(provenanceKind) || requestId == Guid.Empty ||
            !ConnectorValidation.IsStrictUtc(startedAtUtc) || !ConnectorValidation.IsStrictUtc(completedAtUtc) ||
            completedAtUtc < startedAtUtc ||
            !ConnectorValidation.IsSha256(inputSha256) || !ConnectorValidation.IsSha256(outputSha256) ||
            documents.IsDefault || documents.Any(d => d is null) || tradingEnabled)
            throw new MarketDataException("connector_receipt", "Connector intake receipts require exact UTC bounds, SHA-256 digests, valid provenance and tradingEnabled=false.");
        Schema = schema;
        ConnectorId = connectorId;
        ProviderCode = providerCode;
        ProvenanceKind = provenanceKind;
        RequestId = requestId;
        StartedAtUtc = startedAtUtc;
        CompletedAtUtc = completedAtUtc;
        InputSha256 = inputSha256;
        OutputSha256 = outputSha256;
        Documents = documents;
        TradingEnabled = tradingEnabled;
    }
}

public static partial class ConnectorValidation
{
    public const int MaximumWindowDays = 31;
    public const int MaximumBatchRecords = 10000;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.:/-]{0,127}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"^[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Regex();

    [GeneratedRegex(@"^[A-Z]{3}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyRegex();

    [GeneratedRegex(@"^[0-9]{4}-(0[1-9]|1[0-2])(-(0[1-9]|[12][0-9]|3[01]))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex MaturityRegex();

    public static bool IsCode(string? value) => value is not null && CodeRegex().IsMatch(value);
    public static bool IsVersion(string? value) => value is not null && VersionRegex().IsMatch(value);
    public static bool IsSha256(string? value) => value is not null && Sha256Regex().IsMatch(value);
    public static bool IsIsoCurrency(string? value) => value is not null && CurrencyRegex().IsMatch(value);

    public static bool IsMaturityPeriod(string? value)
    {
        if (value is null || !MaturityRegex().IsMatch(value)) return false;
        return value.Length == 7 ||
            DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static readonly DateTimeOffset MinimumUtcInstant = new(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static bool IsStrictUtc(DateTimeOffset instant) =>
        instant.Offset == TimeSpan.Zero && instant >= MinimumUtcInstant && TradingInstant.IsSupported(instant);

    public static DateTimeOffset ParseStrictUtc(string? value, string errorCode)
    {
        var parsed = TradingInstant.Parse(value, errorCode);
        if (!IsStrictUtc(parsed))
            throw new MarketDataException(errorCode, "Supply an explicit supported UTC instant on or after 1970-01-01T00:00:00Z.");
        return parsed;
    }

    public static DateTimeOffset TruncateToMicroseconds(DateTimeOffset instant) =>
        new(instant.ToUniversalTime().Ticks / 10 * 10, TimeSpan.Zero);

    public static DateTimeOffset UtcNowMicros() =>
        TruncateToMicroseconds(DateTimeOffset.UtcNow);

    public static bool IsSupportedDate(DateOnly date) =>
        date >= new DateOnly(1970, 1, 1) && date < new DateOnly(9999, 12, 31);

    public static string Sha256Hex(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static string Sha256Hex(string utf8Text) =>
        Sha256Hex(Encoding.UTF8.GetBytes(utf8Text));

    public static string CanonicalJsonSha256<T>(T value) =>
        Sha256Hex(JsonSerializer.SerializeToUtf8Bytes(value, CanonicalJson));

    public static string FormatUtc(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    public static readonly JsonSerializerOptions CanonicalJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false
    };
}
