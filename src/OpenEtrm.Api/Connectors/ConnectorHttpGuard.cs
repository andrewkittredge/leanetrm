using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExchangeApiConnectionSettings(
    string BaseUrl,
    string ClientId,
    string ClientSecret,
    bool AllowSyntheticLoopback,
    int MaximumResponseBytes)
{
    public override string ToString() => "Exchange connector connection (credentials hidden)";

    public Uri ValidateAndParseBaseUri(string errorCode = "connector_configuration") =>
        ConnectorHttpGuard.ValidateEndpointAndCredentials(BaseUrl, ClientId, ClientSecret, AllowSyntheticLoopback, MaximumResponseBytes, errorCode);

    public ConnectorProvenanceKind Provenance =>
        AllowSyntheticLoopback ? ConnectorProvenanceKind.SyntheticProxy : ConnectorProvenanceKind.OfficialExchangeApi;
}

internal static class ConnectorHttpGuard
{
    public const string SyntheticProxyHeader = "X-OpenEtrm-Synthetic-Proxy";

    public static Uri ValidateEndpointAndCredentials(
        string baseUrl,
        string clientId,
        string clientSecret,
        bool allowSyntheticLoopback,
        int maximumResponseBytes,
        string errorCode)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret) ||
            maximumResponseBytes is < 1024 or > 32 * 1024 * 1024)
            throw new MarketDataException(errorCode, "Supply explicit bounded endpoint, credentials and byte limit.");
        if (clientId.Contains(':') || HasControlChar(clientId) || HasControlChar(clientSecret))
            throw new MarketDataException(errorCode, "Client credentials must not contain colons in ClientId or control characters.");
        return ValidateEndpointUri(baseUrl, allowSyntheticLoopback, errorCode, requireHttpsAlways: false);
    }

    public static Uri ValidateEndpointUri(
        string rawUrl,
        bool allowSyntheticLoopback,
        string errorCode,
        bool requireHttpsAlways = false)
    {
        if (string.IsNullOrWhiteSpace(rawUrl) ||
            !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
            throw new MarketDataException(errorCode, "Endpoint must be an absolute base URL without credentials, query or fragment.");
        ValidateTransportUri(uri, allowSyntheticLoopback, errorCode, requireHttpsAlways);
        return uri;
    }

    public static void ValidateTransportUri(
        Uri uri,
        bool allowSyntheticLoopback,
        string errorCode,
        bool requireHttpsAlways = false)
    {
        var isLocal = IsLocalOrLoopbackHost(uri);
        if (allowSyntheticLoopback)
        {
            var validScheme = requireHttpsAlways ? uri.Scheme == "https" : uri.Scheme is ("http" or "https");
            if (!validScheme || !isLocal)
                throw new MarketDataException(errorCode, "Synthetic loopback mode only permits loopback hosts (127.0.0.1 / localhost).");
        }
        else
        {
            if (uri.Scheme != "https")
                throw new MarketDataException(errorCode, "Official exchange and margin endpoints require HTTPS.");
            if (isLocal)
                throw new MarketDataException(errorCode, "Official mode forbids loopback or unspecified local hosts; opt in explicitly via AllowSyntheticLoopback for synthetic proxies.");
        }
    }

    public static bool IsLocalOrLoopbackHost(Uri uri)
    {
        if (uri.IsLoopback) return true;
        var host = uri.DnsSafeHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (host.Length == 0 || host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal))
            return true;
        if (IPAddress.TryParse(host, out var ip))
        {
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
                return true;
        }
        return false;
    }

    private static bool HasControlChar(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsControl(ch)) return true;
        }
        return false;
    }

    public static async Task<(byte[] Bytes, string Sha256, DateTimeOffset ReceivedAtUtc)> SendBoundedAsync(
        HttpClient http,
        HttpRequestMessage request,
        int maximumResponseBytes,
        bool allowSyntheticProxyHeader,
        string authCode,
        string entitlementCode,
        string rateLimitCode,
        string unavailableCode,
        string limitCode,
        string proxyNotPermittedCode,
        CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException)
        {
            throw new MarketDataException(unavailableCode, "The external provider endpoint could not be reached.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MarketDataException(unavailableCode, "The external provider endpoint timed out.");
        }

        using (response)
        {
            var finalUri = response.RequestMessage?.RequestUri ?? request.RequestUri;
            if (finalUri is not null)
                ValidateTransportUri(finalUri, allowSyntheticProxyHeader, proxyNotPermittedCode, requireHttpsAlways: false);

            if (!allowSyntheticProxyHeader &&
                (response.Headers.Contains(SyntheticProxyHeader) || response.Content.Headers.Contains(SyntheticProxyHeader)))
                throw new MarketDataException(proxyNotPermittedCode,
                    "Official endpoint returned a synthetic proxy header; refusing to treat synthetic output as official.");
            if (!response.IsSuccessStatusCode)
            {
                var status = response.StatusCode;
                // Never inspect or leak raw provider error text or credentials.
                var code = status switch
                {
                    HttpStatusCode.Unauthorized => authCode,
                    HttpStatusCode.Forbidden => entitlementCode,
                    HttpStatusCode.TooManyRequests => rateLimitCode,
                    _ => unavailableCode
                };
                throw new MarketDataException(code, $"External provider rejected the request with HTTP {(int)status}. No partial result was accepted.");
            }
            if (response.StatusCode != HttpStatusCode.OK)
                throw new MarketDataException(unavailableCode,
                    $"External provider returned HTTP {(int)response.StatusCode}; only complete HTTP 200 OK payload envelopes are accepted.");

            byte[] bytes;
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var output = new MemoryStream();
                var buffer = new byte[8192];
                int count;
                while ((count = await stream.ReadAsync(buffer, ct)) != 0)
                {
                    if (output.Length + count > maximumResponseBytes)
                        throw new MarketDataException(limitCode, "External provider payload exceeded the explicit byte limit.");
                    await output.WriteAsync(buffer.AsMemory(0, count), ct);
                }
                bytes = output.ToArray();
            }
            catch (MarketDataException) { throw; }
            catch (Exception e) when (e is HttpRequestException or IOException)
            {
                throw new MarketDataException(unavailableCode, "External provider stream was interrupted before completion.");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new MarketDataException(unavailableCode, "External provider timed out while streaming the response.");
            }

            if (!allowSyntheticProxyHeader && response.TrailingHeaders.Contains(SyntheticProxyHeader))
                throw new MarketDataException(proxyNotPermittedCode,
                    "Official endpoint returned a synthetic proxy trailing header; refusing to treat synthetic output as official.");

            return (bytes, ConnectorValidation.Sha256Hex(bytes), ConnectorValidation.UtcNowMicros());
        }
    }

    public static AuthenticationHeaderValue BasicAuth(string clientId, string clientSecret)
    {
        if (string.IsNullOrEmpty(clientId) || clientId.Contains(':') || HasControlChar(clientId) || HasControlChar(clientSecret))
            throw new MarketDataException("connector_configuration", "Invalid Basic authentication credentials.");
        return new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{clientSecret}")));
    }

    public static JsonDocument ParseStrictJson(byte[] bytes, string errorCode)
    {
        try
        {
            var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
            try
            {
                RejectDuplicateProperties(document.RootElement, errorCode);
                return document;
            }
            catch
            {
                document.Dispose();
                throw;
            }
        }
        catch (MarketDataException) { throw; }
        catch (JsonException)
        {
            throw new MarketDataException(errorCode, "External provider returned malformed JSON.");
        }
    }

    public static XDocument ParseSafeXml(byte[] bytes, string errorCode)
    {
        try
        {
            var text = new UTF8Encoding(false, true).GetString(bytes);
            using var stringReader = new StringReader(text);
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 1,
                MaxCharactersInDocument = Math.Max(bytes.Length * 2L, 1024L),
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            };
            using var reader = XmlReader.Create(stringReader, settings);
            return XDocument.Load(reader, LoadOptions.None);
        }
        catch (Exception e) when (e is XmlException or DecoderFallbackException or InvalidOperationException)
        {
            throw new MarketDataException(errorCode, "External provider returned invalid or prohibited XML.");
        }
    }

    public static void RejectDuplicateProperties(JsonElement element, string errorCode)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name))
                    throw new MarketDataException(errorCode, $"Duplicate JSON property '{property.Name}' is ambiguous.");
                RejectDuplicateProperties(property.Value, errorCode);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                RejectDuplicateProperties(item, errorCode);
        }
    }

    public static string RequiredString(JsonElement obj, string name, string errorCode) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String && prop.GetString() is { Length: > 0 } value
            ? value
            : throw new MarketDataException(errorCode, $"Required field '{name}' is missing or empty.");

    public static string? OptionalString(JsonElement obj, string name, string errorCode)
    {
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null) return null;
        return prop.ValueKind == JsonValueKind.String && prop.GetString() is { Length: > 0 } value
            ? value
            : throw new MarketDataException(errorCode, $"Optional field '{name}' has an invalid type.");
    }

    public static int RequiredPositiveInt(JsonElement obj, string name, string errorCode)
    {
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.Number ||
            !prop.TryGetInt32(out var value) || value < 1)
            throw new MarketDataException(errorCode, $"Required positive integer field '{name}' is missing or invalid.");
        return value;
    }

    public static ExactDecimal RequiredDecimal(JsonElement obj, string name, string errorCode)
    {
        if (!obj.TryGetProperty(name, out var prop))
            throw new MarketDataException(errorCode, $"Required decimal field '{name}' is missing.");
        var raw = prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(raw))
            throw new MarketDataException(errorCode, $"Required decimal field '{name}' has an invalid type.");
        try { return ExactDecimal.Parse(raw); }
        catch (MarketDataException) { throw new MarketDataException(errorCode, $"Field '{name}' is not a valid exact decimal."); }
    }

    public static ExactDecimal? OptionalDecimal(JsonElement obj, string name, string errorCode)
    {
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null) return null;
        return RequiredDecimal(obj, name, errorCode);
    }
}
