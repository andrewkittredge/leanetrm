using System.Collections.Immutable;
using System.Globalization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;
using OpenEtrm.Shared.Numerics;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.Rates.Tests;

// Monthly forward contracts from 2035 with a flat 5% simple yield curve whose
// pillars are the payment dates; Factors are the independent expected discounts.
internal sealed class MonthlySwapFixture
{
    public QuoteSpecification Quote { get; }
    public CurveModel Model { get; }
    public MarketSnapshot Snapshot { get; }
    public CurrencyDiscountCurve Mapping { get; }
    private readonly ReferenceKey index;
    public ImmutableArray<SeriesKey> CommoditySeries { get; }
    public int[] Days { get; }
    public decimal[] Factors { get; }
    private readonly ImmutableArray<FixedSidePeriod> fixedPeriods;
    private readonly ImmutableArray<FloatingSidePeriod> floatingPeriods;

    public MonthlySwapFixture(int months)
    {
        var definitions = new DefinitionRevision(Guid.NewGuid(), Guid.NewGuid());
        var references = new ReferenceRevision(Guid.NewGuid(), Guid.NewGuid());
        ReferenceKey R(string code) => new(references, code);
        var valuation = new DateTimeOffset(2026, 10, 20, 0, 0, 0, TimeSpan.Zero);
        var referenceDate = DateOnly.FromDateTime(valuation.UtcDateTime);
        Quote = new(R("outright"), QuoteKind.Outright, R("currency"), R("quantity"), D(1),
            ExactDecimal.Parse("0.01"), ExactDecimal.Parse("0.01"), D(-1000), D(1000));
        var curve = new CurveKey(definitions, "monthly_index");index=R("index");
        var contracts = Enumerable.Range(0, months).Select(n =>
        {
            var from = new DateOnly(2035, 1, 1).AddMonths(n);
            return new MarketContract(new(definitions, Guid.NewGuid()), ContractKind.Forward, from, from.AddMonths(1),
                At(from.AddDays(-1)), null);
        }).ToImmutableArray();
        CommoditySeries = contracts.Select(_ => new SeriesKey(definitions, Guid.NewGuid())).ToImmutableArray();
        var rateSeries = contracts.Select(_ => new SeriesKey(definitions, Guid.NewGuid())).ToImmutableArray();
        var rule = new PaymentRule(PaymentFrequency.Monthly, PaymentDateRule.DayOfFollowingMonth, null, 15,
            null, ShortMonth.Reject, DateRoll.Unadjusted, null, PaymentRule.Implementation);
        fixedPeriods = contracts.Select(c => new FixedSidePeriod(c.DeliveryFrom,c.DeliveryTo,At(rule.Generate(c.DeliveryFrom,c.DeliveryTo).Date),ExactRatio.One,rule)).ToImmutableArray();
        floatingPeriods = contracts.Select((c,n) => new FloatingSidePeriod(c.DeliveryFrom,c.DeliveryTo,At(c.DeliveryFrom.AddDays(-1)),At(rule.Generate(c.DeliveryFrom,c.DeliveryTo).Date),FloatingAveraging.MonthlyIndexPrice,
            [new(new(curve,c.Key),c)],[new(index,Quote.Key,c.DeliveryFrom,c.DeliveryTo,At(c.DeliveryFrom.AddDays(-1)),CommoditySeries[n],R("source"),IndexFixing.SupportedImplementation)],null,null,rule,null,ExactRatio.One,FloatingSide.IndexedImplementation)).ToImmutableArray();
        Days = contracts.Select(c => c.DeliveryTo.DayNumber - c.DeliveryFrom.DayNumber).ToArray();
        var payments = fixedPeriods.Select(p => DateOnly.FromDateTime(p.PaymentAt.UtcDateTime)).ToArray();
        Factors = payments.Select(p => decimal.Round(365m / (365m + 0.05m * (p.DayNumber - referenceDate.DayNumber)), 18, MidpointRounding.ToEven)).ToArray();
        Mapping = new(Guid.NewGuid(), Quote.Currency, new(new(definitions, "yield"), Quote.Currency, R("source"), RateConventionSet.Parse("actual_365_fixed","simple","log_linear_discount","none","decimal_per_year"),
            rateSeries.Select((s, n) => new RateTenor($"P{n}", s, payments[n])).ToImmutableArray(), Guid.NewGuid(), 1));
        Model = new(definitions, references,
            [new(Quote.Quantity, R("commodity"), R("basis"), R("unit"), R("dimension"))], [Quote], contracts,
            [new(curve, Quote.Key, R("location"), R("profile"), new(SettlementKind.Index, R("index"), null),
                CurveRule.Direct, contracts.Select(c => c.Key).ToImmutableArray(), [], ObservationRole.TraderMark, R("source"), null)], [],
            [new(R("rate"), NumericKind.Dimensionless, null, null, ExactDecimal.Parse("-0.1"), D(1))],
            CommoditySeries.Select((s, n) => new MarketSeries(s, contracts[n].Key, Quote.Key, null))
                .Concat(rateSeries.Select(s => new MarketSeries(s, null, null, R("rate")))));
        SelectedObservation Select(SeriesKey series, string price, ObservationRole role) =>
            new(new(series, InputUse.Variable), new(new(definitions.CatalogId, Guid.NewGuid()), series, R("source"),
                role, PublicationState.Final, valuation, ExactDecimal.Parse(price)));
        Snapshot = new(Guid.NewGuid(), definitions, valuation, valuation, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            CommoditySeries.Select((s, n) => Select(s, (3m + (n + 1) / 100m).ToString(CultureInfo.InvariantCulture), ObservationRole.TraderMark))
                .Concat(rateSeries.Select(s => Select(s, "0.05", ObservationRole.Parameter))).ToImmutableArray());
    }
    public MonthlyFinancialSwap Swap(MonthlyQuantityBasis basis)
    {
        var quantities=SwapSidePeriods.MonthlyAllocations([..fixedPeriods.Select(p=>new QuantityPeriod(p.DeliveryFrom,p.DeliveryTo))],basis);
        var unit=new Quantity(D(1),Quote.Quantity);
        var fixedSide=new FixedSide(Guid.NewGuid(),new FlatPrice(new(D(3),Quote)),Quote,unit,[..fixedPeriods.Select((p,n)=>p with{Allocation=quantities[n]})],SyntheticSideCalendars.FixedPeriods([..fixedPeriods.Select((p,n)=>p with{Allocation=quantities[n]})]));
        var floating=new FloatingSide(Guid.NewGuid(),PriceSettlementSelection.CurveTarget(index),Quote,unit,[..floatingPeriods.Select((p,n)=>p with{Allocation=quantities[n]})],SyntheticSideCalendars.FloatingPeriods([..floatingPeriods.Select((p,n)=>p with{Allocation=quantities[n]})]));
        return new(Guid.NewGuid(),[new(fixedSide,D(-1)),new(floating,D(1))],MonthlyFinancialSwap.Implementation,true);
    }
    private static ExactDecimal D(int value) => ExactDecimal.Parse(value.ToString(CultureInfo.InvariantCulture));
    private static DateTimeOffset At(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
}
