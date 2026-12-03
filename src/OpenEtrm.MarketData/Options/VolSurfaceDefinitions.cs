using System.Collections.Immutable;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Options;

/// <summary>Exact published volatility surface definition version that owns dated volatility shock defaults (D512).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockOwner(Guid CatalogId, Guid DefinitionId, int Version)
{
    public void RequireValid()
    {
        if (CatalogId == Guid.Empty || DefinitionId == Guid.Empty || Version is < 1 or > VolSurfaceDefinitions.MaxVersion)
            throw new MarketDataException("vol_surface_shock_owner", "Name an exact published volatility surface definition version.");
    }
}

/// <summary>A surface definition's default volatility shock: either an exact positive absolute annualized volatility amount
/// below 1.0 (100 volatility points) or an exact positive relative fraction below 0.5 (50% of volatility, so double-down
/// central differences remain strictly positive), each admitting an exact half step.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefault(string Basis, string? Amount)
{
    public const string Absolute = "absolute";
    public const string Relative = "relative";
    public static readonly ImmutableArray<string> SupportedBases = [Absolute, Relative];
    private static readonly ExactDecimal Two = ExactDecimal.Parse("2");
    private static readonly ExactDecimal AbsoluteBound = ExactDecimal.Parse("1");
    private static readonly ExactDecimal RelativeBound = ExactDecimal.Parse("0.5");

    public VolSurfaceShockDefault Normalize()
    {
        if (Basis is not (Absolute or Relative) || Amount is null)
            throw Invalid("State an absolute or relative annualized volatility shock default (for example 0.01 for one volatility point or 0.05 for 5% relative).");
        var amount = Number(Amount);
        RequireSize(Basis, amount);
        return this with { Amount = amount.ToString() };
    }

    public ExactDecimal Size() => ExactDecimal.Parse(Normalize().Amount!);

    private static ExactDecimal Number(string text)
    {
        try { return ExactDecimal.Parse(text); }
        catch (MarketDataException error)
        {
            throw new MarketDataException("vol_surface_shock_default", "State the amount as a plain decimal with at most 18 fractional digits.", error);
        }
    }

    private static void RequireSize(string basis, ExactDecimal size)
    {
        if (size.CompareTo(default) <= 0) throw Invalid("A volatility default shock must be positive.");
        if (basis == Absolute && size.CompareTo(AbsoluteBound) >= 0)
            throw Invalid("An absolute volatility default shock must be below 1 (100 volatility points).");
        if (basis == Relative && size.CompareTo(RelativeBound) >= 0)
            throw Invalid("A relative volatility default shock must be below 0.5 (50% of volatility) so double-down shifts stay positive.");
        try { _ = size.DivideExact(Two); }
        catch (MarketDataException error)
        {
            throw new MarketDataException("vol_surface_shock_default", "A volatility default shock must have an exact half step.", error);
        }
    }

    private static MarketDataException Invalid(string message) => new("vol_surface_shock_default", message);
}

/// <summary>Draft terms of a versioned volatility surface definition (D512, Increment 1).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceDefinitionDraft(string? Code, string? Name, string? ProductCode, string? ModelId, string? SolverPolicy);

/// <summary>Exact published surface definition reference retained on a fitted surface revision.</summary>
public sealed record SurfaceDefinitionRef(Guid Id, int Version, string Code, string Name);

/// <summary>Exact dated shock-default revision retained on a fitted surface revision.</summary>
public sealed record SurfaceShockDefaultRef(Guid RevisionId, int Revision, string Basis, ExactDecimal Amount);

/// <summary>Exact certified binding, published surface definition version and stored surface revision behind a surface-backed valuation (D512 Increment 2).</summary>
public sealed record VolSurfaceAnchorRef(Guid BindingId, Guid DefinitionId, int DefinitionVersion, Guid SurfaceRevisionId);

/// <summary>A pinned stored volatility surface resolved through a product's certified binding for surface-backed option valuation.</summary>
public sealed record BoundVolSurface(
    VolSurfaceAnchorRef Source,
    string ProductCode,
    string ModelId,
    string SolverPolicy,
    DateTimeOffset ValuationAt,
    VolSurfaceResult Result,
    System.Collections.Immutable.ImmutableHashSet<Guid> InputObservationIds,
    bool InputsRevised);

public static partial class VolSurfaceDefinitions
{
    public const int MaxDefinitions = 64;
    public const int MaxVersion = 64;

    /// <summary>Deterministic parallel-surface target identity for a listed option product when no stored surface revision is bound (such as during surface fitting).</summary>
    public static Guid ProductTargetId(ReferenceKey product) =>
        ContractIdentity.FromCanonical($"vol_surface_product_target_v1:{product.Revision.CatalogId:D}:{product.Revision.RevisionId:D}:{product.Code}");

    [GeneratedRegex("^[a-z][a-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    /// <summary>The option numerical policy required for fitting a surface of a product with this exercise style.</summary>
    public static string SolverPolicyFor(string? exerciseStyle) => exerciseStyle switch
    {
        FuturesOptionTerms.American => OptionNumericalPolicies.CoxRossRubinstein,
        FuturesOptionTerms.European => OptionNumericalPolicies.Black76,
        _ => throw new MarketDataException("option_terms", $"Unsupported exercise style '{exerciseStyle}'."),
    };

    public static VolSurfaceDefinitionDraft Validate(VolSurfaceDefinitionDraft? draft, string? exerciseStyle)
    {
        if (draft is null) throw Invalid("Supply the volatility surface definition terms.");
        var code = draft.Code?.Trim() ?? "";
        if (!CodePattern().IsMatch(code))
            throw Invalid("Use a lowercase code of 1 to 64 characters starting with a letter (letters, digits, '.', '_' or '-').");
        var name = draft.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 80)
            throw Invalid("State a definition name of 1 to 80 characters.");
        var product = draft.ProductCode?.Trim() ?? "";
        if (product.Length is < 1 or > 64)
            throw Invalid("Select an exact listed futures option product.");
        var model = VolModels.Require(draft.ModelId ?? "");
        var expectedSolver = SolverPolicyFor(exerciseStyle);
        if (draft.SolverPolicy != expectedSolver)
            throw Invalid($"Select solver policy '{expectedSolver}' for exercise style '{exerciseStyle}'.");
        return new(code, name, product, model.Id, expectedSolver);
    }

    private static MarketDataException Invalid(string message) => new("vol_surface_definition", message);
}
