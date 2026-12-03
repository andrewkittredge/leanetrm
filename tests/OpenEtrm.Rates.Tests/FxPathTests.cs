using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.Shared.Numerics;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class FxPathTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2031-01-01T00:00:00Z");
    private static readonly DateTimeOffset Known = At.AddDays(3);

    private readonly ReferenceRevision refs = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly FxForwardCurve usdGbp;
    private readonly FxReportingRate direct;
    private readonly FxReportingRate inverse;

    public FxPathTests()
    {
        var eurUsd = FxPnlFixture.Curve(R("eur"), R("usd"), At, Known, "2", "0", "0.365", 2);
        usdGbp = FxPnlFixture.Curve(R("usd"), R("gbp"), At, Known, "3", "0.365", "0", 1);
        direct = FxReportingRate.FromQuote(eurUsd.At(At), false, Known);
        inverse = FxReportingRate.FromQuote(eurUsd.At(At), true, Known);
    }

    private ReferenceKey R(string code) => new(refs, code);

    [Fact(DisplayName = "FX routes: exact inversion")]
    public void InverseFactorIsExact() =>
        Assert.Equal(new SignedRatio(1, 1), FxReportingNumerics.Multiply(direct.Factor, inverse.Factor));

    [Fact(DisplayName = "FX routes: common-date triangulation with different spot lags and retained directions")]
    public void TriangulationNormalizesDifferentSpotDates()
    {
        var cross = direct.Then(FxReportingRate.FromQuote(usdGbp.At(At), false, Known));
        // Normalize each different spot date first. Rounded native DFs are
        // 0.998003992015968064 (two days) and 0.999000999000999001 (one day).
        Assert.False(cross.Factor != new SignedRatio(5988023952095808384, 999000999000999001) || cross.Legs.Length != 2 || cross.Source != R("eur") || cross.Target != R("gbp"),
            "Triangulation multiplied raw spots or lost its ordered primitive legs.");
    }

    [Fact(DisplayName = "FX routes: no round trips, mixed instants or knowledge, and no code-based currency remapping")]
    public void InconsistentRoutesAreRefused()
    {
        Rejects.Code("fx_path", () => direct.Then(inverse));
        Rejects.Code("fx_path", () => direct.Then(FxReportingRate.FromQuote(usdGbp.At(At.AddHours(1)), false, Known)));
        Rejects.Code("fx_path", () => direct.Then(FxReportingRate.FromQuote(usdGbp.At(At), false, Known.AddHours(1))));
        var sameCode = R("usd") with { Revision = new(refs.CatalogId, Guid.NewGuid()) };
        Rejects.Code("fx_path", () => direct.Then(FxPnlFixture.Rate(sameCode, R("gbp") with { Revision = sameCode.Revision }, At, Known, "3")));
    }
}
