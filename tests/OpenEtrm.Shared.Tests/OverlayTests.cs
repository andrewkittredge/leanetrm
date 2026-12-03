using System.Collections.Immutable;
using OpenEtrm.Shared.Analytics;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class OverlayTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "simple moving average is exact and incomplete windows have no value")]
    public void SimpleMovingAverageIsExactAndIncompleteWindowsHaveNoValue()
    {
        Assert.Equal("null,null,2,3", Values("simple_moving_average_v1", 3, "1", "2", "3", "4"));
        Assert.Equal("window_incomplete,window_incomplete,,", Reasons("simple_moving_average_v1", 3, "1", "2", "3", "4"));
    }

    [Fact(DisplayName = "a missing point blanks every window that touches it and rounds half to even at 18 places")]
    public void MissingPointBlanksEveryTouchingWindow()
    {
        Assert.Equal("null,null,-2.416666666666666667,null,null,null,5", Values("simple_moving_average_v1", 3, "-10.5", "1", "2.25", null, "4", "5", "6"));
    }

    [Fact(DisplayName = "a tie at the eighteenth place rounds to the even digit")]
    public void TieAtEighteenthPlaceRoundsToEven()
    {
        Assert.Equal("null,0.000000000000000002", Values("simple_moving_average_v1", 2, "0.000000000000000001", "0.000000000000000002"));
        Assert.Equal("null,0.000000000000000002", Values("simple_moving_average_v1", 2, "0.000000000000000003", "0.000000000000000002"));
        Assert.Equal("null,-0.000000000000000002", Values("simple_moving_average_v1", 2, "-0.000000000000000001", "-0.000000000000000002"));
    }

    [Fact(DisplayName = "the exponential recurrence carries the previously reported rounded value")]
    public void ExponentialRecurrenceCarriesReportedRoundedValue()
    {
        // Seed 4/3 reports 1.333333333333333333; half of it is a tie at 18 places that rounds to the even digit 6.
        // An exact carry would report ...667.
        Assert.Equal("null,null,1.333333333333333333,0.666666666666666666", Values("exponential_moving_average_v1", 3, "1", "1", "2", "0"));
    }

    [Fact(DisplayName = "exponential moving average seeds with the simple mean and restarts after a missing point")]
    public void ExponentialAverageSeedsWithSimpleMeanAndRestartsAfterGap()
    {
        Assert.Equal("null,null,4,6", Values("exponential_moving_average_v1", 3, "2", "4", "6", "8"));
        Assert.Equal("null,null,4,6,null,null,null,2,3.5", Values("exponential_moving_average_v1", 3, "2", "4", "6", "8", null, "1", "2", "3", "5"));
    }

    [Fact(DisplayName = "rolling range reports the highest and lowest point of each complete window")]
    public void RollingRangeReportsHighAndLowOfCompleteWindows()
    {
        var result = Compute("rolling_range_v1", 2, "3", "-1", "5")[0];
        Assert.Equal("null,3,5", string.Join(",", result.Series["high"].Select(v => v.Value ?? "null")));
        Assert.Equal("null,-1,-1", string.Join(",", result.Series["low"].Select(v => v.Value ?? "null")));
        Assert.Equal(Overlays.Policy, result.Policy);
        Assert.Equal(Start, result.Series["high"][0].At);
    }

    [Fact(DisplayName = "the catalog lists the three versioned definitions with bounds 2 to 250")]
    public void CatalogListsThreeVersionedDefinitions()
    {
        Assert.Equal("simple_moving_average_v1,exponential_moving_average_v1,rolling_range_v1", string.Join(",", Overlays.Catalog.Select(d => d.Code)));
        Assert.Equal("value,value,high+low", string.Join(",", Overlays.Catalog.Select(d => string.Join("+", d.SeriesNames))));
        foreach (var definition in Overlays.Catalog)
        {
            var window = definition.Parameters.Single();
            Assert.Equal("window", window.Name); Assert.Equal(2, window.Minimum); Assert.Equal(250, window.Maximum);
        }
    }

    [Fact(DisplayName = "parameters are required and never defaulted")]
    public void ParametersAreRequiredAndNeverDefaulted()
    {
        Refuse("overlay_parameter", Request("simple_moving_average_v1"));
        Refuse("overlay_parameter", Request("simple_moving_average_v1", ("window", 1)));
        Refuse("overlay_parameter", Request("simple_moving_average_v1", ("window", 251)));
        Refuse("overlay_parameter", Request("simple_moving_average_v1", ("window", 3), ("extra", 1)));
        Refuse("overlay_parameter", Request("simple_moving_average_v1", ("period", 3)));
        Refuse("overlay_parameter", Request("bollinger_v1", ("window", 3)));
        Refuse("overlay_parameter", Enumerable.Repeat(Request("rolling_range_v1", ("window", 3)), 5).ToArray());
        Assert.Equal(2, Overlays.Compute(Points("1", "2"), [Request("simple_moving_average_v1", ("window", 250)), Request("rolling_range_v1", ("window", 2))]).Length);
    }

    [Fact(DisplayName = "missing windows carry the window_incomplete reason on every overlay")]
    public void MissingWindowsCarryIncompleteReasonOnEveryOverlay()
    {
        Assert.Equal("window_incomplete,window_incomplete,,", Reasons("exponential_moving_average_v1", 3, "2", "4", "6", "8"));
        var range = Compute("rolling_range_v1", 2, "3", null, "5")[0];
        foreach (var name in new[] { "high", "low" })
            Assert.Equal("window_incomplete,window_incomplete,window_incomplete", string.Join(",", range.Series[name].Select(v => v.Reason ?? "")));
    }

    [Fact(DisplayName = "a null parameter set is refused and an empty series is computed as empty")]
    public void NullParametersAreRefusedAndEmptySeriesComputesEmpty()
    {
        Refuse("overlay_parameter", new OverlayRequest("simple_moving_average_v1", null!));
        Refuse("overlay_parameter", (OverlayRequest)null!);
        Assert.Empty(Compute("simple_moving_average_v1", 3)[0].Series["value"]);
    }

    [Fact(DisplayName = "the series is capped at one year of half-hour points")]
    public void SeriesIsCappedAtOneYearOfHalfHourPoints()
    {
        var request = Request("simple_moving_average_v1", ("window", 2));
        ImmutableArray<OverlayPoint> Of(int count) => [.. Enumerable.Range(0, count).Select(i => new OverlayPoint(Start.AddMinutes(30 * i), "1"))];
        Assert.Equal(35136, Overlays.Compute(Of(35136), [request])[0].Series["value"].Length);
        Refuse("overlay_input", Of(35137), request);
    }

    [Fact(DisplayName = "series must be strictly ordered exact decimals")]
    public void SeriesMustBeStrictlyOrderedExactDecimals()
    {
        var request = Request("simple_moving_average_v1", ("window", 2));
        Refuse("overlay_input", [new(Start.AddHours(1), "1"), new(Start, "2")], request);
        Refuse("overlay_input", [new(Start, "1"), new(Start, "2")], request);
        foreach (var bad in new[] { "abc", "1e3", "", "NaN", "1.", ".5", "+1", " 1", "1\n", "1.5\n", "\u0661" })
            Refuse("overlay_input", [new(Start, bad), new(Start.AddHours(1), "1")], request);
    }

    private static OverlayRequest Request(string code, params (string Name, int Value)[] parameters) =>
        new(code, parameters.ToDictionary(p => p.Name, p => p.Value));

    private static ImmutableArray<OverlayPoint> Points(params string?[] values) =>
        [.. values.Select((v, i) => new OverlayPoint(Start.AddHours(i), v))];

    private static ImmutableArray<OverlayResult> Compute(string code, int window, params string?[] values) =>
        Overlays.Compute(Points(values), [Request(code, ("window", window))]);

    private static OverlayValue[] First(string code, int window, string?[] values) =>
        [.. Compute(code, window, values)[0].Series["value"]];

    private static string Values(string code, int window, params string?[] values) =>
        string.Join(",", First(code, window, values).Select(v => v.Value ?? "null"));

    private static string Reasons(string code, int window, params string?[] values) =>
        string.Join(",", First(code, window, values).Select(v => v.Reason ?? ""));

    private static void Refuse(string code, params OverlayRequest[] requests) =>
        Refuse(code, [new(Start, "1"), new(Start.AddHours(1), "2")], requests);

    private static void Refuse(string code, ImmutableArray<OverlayPoint> series, params OverlayRequest[] requests) =>
        Assert.Equal(code, Assert.Throws<OverlayException>(() => Overlays.Compute(series, [.. requests])).Code);
}
