using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;

namespace OpenEtrm.Api;

/// <summary>Exact reference product coordinate pinned by a volatility surface definition.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceProductRef(
    [property: JsonRequired] Guid ReferenceCatalogId,
    [property: JsonRequired] Guid ReferenceRevisionId,
    [property: JsonRequired] string Code);

/// <summary>Immutable whole-term settings of a volatility surface definition version (D512, Increment 1; D522 optional transport wing rule).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceDefinitionTerms(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Name,
    [property: JsonRequired] VolSurfaceProductRef Product,
    [property: JsonRequired] string Model,
    [property: JsonRequired] string SolverPolicy,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TransportWingRule = null);

/// <summary>Request to save a new draft (version 1), edit an existing draft, or branch a new draft from a published version.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceDefinitionSaveRequest(
    [property: JsonRequired] Guid RequestId,
    [property: JsonRequired] VolSurfaceDefinitionTerms Definition,
    Guid? Id = null,
    int? Version = null,
    int? Generation = null,
    string? ExpectedState = null);

/// <summary>Request to atomically publish a draft volatility surface definition version with its required initial absolute shock default.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceDefinitionPublishRequest(
    [property: JsonRequired] Guid RequestId,
    [property: JsonRequired] Guid Id,
    [property: JsonRequired] int Version,
    [property: JsonRequired] int Generation,
    VolSurfaceShockDefault? ShockDefault = null);

/// <summary>D512: versioned volatility surface definitions governed in market_data without ReadTrades.</summary>
internal sealed class VolSurfaceDefinitionStore(PreviewDatabase database)
{
    internal static readonly JsonSerializerOptions Json = CurveMarkEditorEndpoints.Json;
    private Guid Catalog => database.Manifest.CatalogId;

    internal static void Map(RouteGroupBuilder api, PreviewDatabase database,
        Func<HttpContext, Func<PreviewSession, Task<IResult>>, Task<IResult>> locked, Func<PreviewSession, string> profile)
    {
        var store = new VolSurfaceDefinitionStore(database);
        api.MapGet("/vol-surface-definitions", (Func<HttpContext, Task<IResult>>)(http => locked(http, session =>
            database.WithIdentity(profile(session), "ReadMarketData", async (connection, ct) =>
                Results.Ok(await store.Read(connection, session, ct)), http.RequestAborted))));
        api.MapPost("/vol-surface-definitions/save", (HttpContext http, VolSurfaceDefinitionSaveRequest body) => locked(http, session =>
        {
            if (session.MarketContext is not null)
                throw new MarketDataException("historical_read_only", "Author volatility surface definitions in the current workspace.");
            var normalized = NormalizeSave(body);
            return database.WithIdentity(profile(session), "WriteMarketDefinitions", async (connection, ct) =>
                Results.Ok(await store.Save(connection, normalized, ct)), http.RequestAborted);
        }));
        api.MapPost("/vol-surface-definitions/publish", (HttpContext http, VolSurfaceDefinitionPublishRequest body) => locked(http, session =>
        {
            if (session.MarketContext is not null)
                throw new MarketDataException("historical_read_only", "Publish volatility surface definitions in the current workspace.");
            var normalized = NormalizePublish(body);
            return database.WithIdentity(profile(session), "SealMarketDefinitions", async (connection, ct) =>
                Results.Ok(await store.Publish(connection, normalized, ct)), http.RequestAborted);
        }));
    }

    internal static VolSurfaceDefinitionSaveRequest NormalizeSave(VolSurfaceDefinitionSaveRequest? body)
    {
        if (body is null || body.RequestId == Guid.Empty || body.Definition is null)
            throw new MarketDataException("vol_surface_definition", "Supply a stable request identity and complete volatility surface definition terms.");
        var terms = body.Definition;
        if (terms.Product is null || terms.Product.ReferenceCatalogId == Guid.Empty || terms.Product.ReferenceRevisionId == Guid.Empty ||
            string.IsNullOrWhiteSpace(terms.Product.Code))
            throw new MarketDataException("vol_surface_product", "Select an exact listed futures option product.");
        var model = VolModels.Require(terms.Model);
        var code = terms.Code?.Trim() ?? "";
        var name = terms.Name?.Trim() ?? "";
        var productCode = terms.Product.Code.Trim();
        var exerciseStyle = terms.SolverPolicy switch
        {
            OptionNumericalPolicies.CoxRossRubinstein => FuturesOptionTerms.American,
            OptionNumericalPolicies.Black76 => FuturesOptionTerms.European,
            _ => throw new MarketDataException("vol_surface_definition", "Select a supported option solver policy for the product's exercise style.")
        };
        var validated = VolSurfaceDefinitions.Validate(new VolSurfaceDefinitionDraft(code, name, productCode, model.Id, terms.SolverPolicy, terms.TransportWingRule), exerciseStyle);
        return body with
        {
            Definition = new VolSurfaceDefinitionTerms(
                validated.Code!, validated.Name!,
                terms.Product with { Code = validated.ProductCode! },
                validated.ModelId!, validated.SolverPolicy!,
                validated.TransportWingRule)
        };
    }

    internal static VolSurfaceDefinitionPublishRequest NormalizePublish(VolSurfaceDefinitionPublishRequest? body)
    {
        if (body is null || body.RequestId == Guid.Empty || body.Id == Guid.Empty ||
            body.Version is < 1 or > VolSurfaceDefinitions.MaxVersion || body.Generation <= 0)
            throw new MarketDataException("vol_surface_definition", "Supply a stable request identity and exact draft definition version and generation.");
        if (body.ShockDefault is null)
            throw new MarketDataException("vol_surface_shock_default_required",
                "State the surface definition's initial default volatility shock (for example absolute 0.01 for one volatility point or relative 0.05 for 5% of volatility).");
        var shock = body.ShockDefault.Normalize();
        return body with { ShockDefault = shock };
    }

    internal async Task<object> Read(NpgsqlConnection connection, PreviewSession session, CancellationToken ct)
    {
        Guid? contextId = null;
        if (session.MarketContext is { } selected)
        {
            var exact = await new KnowledgeResolver(Catalog).Retained(connection, selected, ct);
            await exact.ReadCut!.Bind(connection, Catalog, exact, ct);
            contextId = exact.ContextId;
        }
        var definitions = await LifecycleNative.Read(connection, "SELECT security.read_vol_surface_definitions($1,$2::uuid)::text", ct,
            Catalog, (object?)contextId ?? DBNull.Value);
        var working = session.MarketContext is null;
        return new
        {
            catalogId = Catalog,
            definitions,
            canEdit = working && await PreviewDatabase.HasPermission(connection, "WriteMarketDefinitions", ct),
            canPublish = working && await PreviewDatabase.HasPermission(connection, "SealMarketDefinitions", ct)
        };
    }

    internal async Task<JsonElement> Save(NpgsqlConnection connection, VolSurfaceDefinitionSaveRequest body, CancellationToken ct) =>
        await LifecycleNative.Read(connection, "SELECT security.save_vol_surface_definition($1,$2::jsonb)::text", ct,
            Catalog, JsonSerializer.Serialize(body, Json));

    internal async Task<JsonElement> Publish(NpgsqlConnection connection, VolSurfaceDefinitionPublishRequest body, CancellationToken ct) =>
        await LifecycleNative.Read(connection, "SELECT security.publish_vol_surface_definition($1,$2::jsonb)::text", ct,
            Catalog, JsonSerializer.Serialize(body, Json));

    internal static string Refusal(string code) => code switch
    {
        "vol_surface_definition_denied" => "Current market authority does not permit this operation on volatility surface definitions.",
        "vol_surface_definition_conflict" => "This volatility surface definition or request changed. Reload it or retry the exact original command.",
        "vol_surface_definition_context" => "Select a certified knowledge cutoff for reading volatility surface definitions.",
        "vol_surface_definition_required" => "Select an exact published volatility surface definition version.",
        "vol_surface_definition_ambiguous" => "Multiple volatility surfaces exist for this product at this close. Select an explicit surface definition.",
        "vol_surface_definition_source" => "Select a published volatility surface definition that is visible and known at the selected context.",
        "vol_surface_definition_mismatch" => "The selected volatility surface definition does not match this product, model and solver policy.",
        _ => "Supply a valid code, name, exact listed option product, volatility model and matching solver policy."
    };
}
