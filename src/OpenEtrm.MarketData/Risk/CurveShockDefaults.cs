using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace OpenEtrm.MarketData.Risk;

// D502: the curve whose coordinate a price shock moves owns that shock's default size. These identities are the
// persisted owners: a seeded curve in its market revision, an exact curve-definition version or an exact custom-curve version.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(NativeCurveShockOwner), "native_curve")]
[JsonDerivedType(typeof(DefinedCurveShockOwner), "defined_curve")]
[JsonDerivedType(typeof(CustomCurveShockOwner), "custom_curve")]
public abstract record CurveShockOwner;
public sealed record NativeCurveShockOwner(CurveKey Curve) : CurveShockOwner;
public sealed record DefinedCurveShockOwner(Guid CatalogId, Guid DefinitionId, int Version) : CurveShockOwner;
public sealed record CustomCurveShockOwner(Guid CatalogId, Guid CurveId, int Version) : CurveShockOwner;

/// <summary>A curve's default price shock: an exact positive amount in the curve's own price unit, or a whole number of
/// the shocked quote's trading ticks. It sizes the symmetric bumps of a risk run; it is not a shock itself.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefault(string Basis, string? Amount, int? Ticks)
{
    public const string Absolute = "absolute", TradingTicks = "trading_ticks";
    public const int MaximumTicks = 1000;
    private static readonly ExactDecimal Two = ExactDecimal.Parse("2"), Bound = ExactDecimal.Parse("500000000000000000000000");

    /// <summary>The validated default, with its amount in canonical decimal text.</summary>
    public CurveShockDefault Normalize()
    {
        switch (Basis)
        {
            case Absolute when Amount is not null && Ticks is null:
                var amount = Number(Amount);
                RequireSize(amount);
                return this with { Amount = amount.ToString() };
            case TradingTicks when Amount is null && Ticks is >= 1 and <= MaximumTicks:
                return this;
            default:
                throw Invalid($"State either an absolute amount or 1 to {MaximumTicks} trading ticks, and only that basis's field.");
        }
    }

    /// <summary>The bump this default gives a coordinate quoted with <paramref name="tradingTick"/>; a computed output has none.</summary>
    public ExactDecimal Size(ExactDecimal? tradingTick)
    {
        var selected = Normalize();
        if (selected.Basis == Absolute) return ExactDecimal.Parse(selected.Amount!);
        if (tradingTick is not { } tick || tick.CompareTo(default) <= 0)
            throw Invalid("This coordinate has no trading tick, so a default in trading ticks cannot size it; state an absolute amount.");
        ExactDecimal size;
        try { size = ExactDecimal.Parse(selected.Ticks!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)) * tick; }
        catch (MarketDataException error) { throw new MarketDataException("curve_shock_default", "The ticks and the quote's tick give no exact size.", error); }
        RequireSize(size);
        return size;
    }

    private static ExactDecimal Number(string text)
    {
        try { return ExactDecimal.Parse(text); }
        catch (MarketDataException error) { throw new MarketDataException("curve_shock_default", "State the amount as a plain decimal with at most 18 fractional digits.", error); }
    }
    // Risk evaluates the half, nominal and double steps exactly; each must be representable and within the stored bound.
    private static void RequireSize(ExactDecimal size)
    {
        if (size.CompareTo(default) <= 0) throw Invalid("A default shock must be positive.");
        // Twice the size stays within the stored exact-number range, as the database checks.
        if (size.CompareTo(Bound) >= 0) throw Invalid("A default shock must be below 500,000,000,000,000,000,000,000.");
        try { _ = size.DivideExact(Two); }
        catch (MarketDataException error) { throw new MarketDataException("curve_shock_default", "A default shock must have an exact half step.", error); }
    }
    private static MarketDataException Invalid(string message) => new("curve_shock_default", message);
}

public sealed record CurveShockSource(CurveShockOwner Owner, CurveShockDefault? Default);

/// <summary>What one shocked coordinate's sources say about its size. Only <see cref="Configured"/> carries one.</summary>
public sealed record CurveShockResolution(string Status, ExactDecimal? Size, ImmutableArray<CurveShockOwner> MissingSources, string? Reason)
{
    public const string Configured = "configured", Missing = "missing", Conflict = "conflict", Invalid = "invalid";
    public ExactDecimal Require() => Status switch
    {
        Configured => Size!.Value,
        Missing => throw new MarketDataException("curve_shock_default_missing", Reason!),
        Conflict => throw new MarketDataException("curve_shock_default_conflict", Reason!),
        _ => throw new MarketDataException("curve_shock_default", Reason!)
    };
}

public static class CurveShockDefaults
{
    /// <summary>Every curve that publishes the shocked coordinate is a source. They must all state a default, and their
    /// defaults must give one size for the coordinate's trading tick; how each states it does not matter.</summary>
    public static CurveShockResolution Agree(ImmutableArray<CurveShockSource> sources, ExactDecimal? tradingTick)
    {
        if (sources.IsDefaultOrEmpty || sources.Any(s => s?.Owner is null) || sources.Select(s => s.Owner).Distinct().Count() != sources.Length)
            throw new MarketDataException("curve_shock_owner", "Name each distinct curve that publishes the shocked coordinate.");
        var missing = sources.Where(s => s.Default is null).Select(s => s.Owner).ToImmutableArray();
        if (!missing.IsEmpty)
            return new(CurveShockResolution.Missing, null, missing, missing.Length == sources.Length ? "This coordinate's curve has no default shock; enter a size." :
                "Not every curve that publishes this coordinate has a default shock; enter a size.");
        var sizes = new List<ExactDecimal>();
        foreach (var source in sources)
        {
            try { sizes.Add(source.Default!.Size(tradingTick)); }
            catch (MarketDataException error) when (error.Code == "curve_shock_default") { return new(CurveShockResolution.Invalid, null, [], error.Message); }
        }
        return sizes.Distinct().Count() == 1 ? new(CurveShockResolution.Configured, sizes[0], [], null) :
            new(CurveShockResolution.Conflict, null, [], "The curves that publish this coordinate have default shocks that differ; enter a size.");
    }
}
