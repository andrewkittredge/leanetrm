namespace OpenEtrm.MarketData.Fx;

// The ordered currency quotient is a declared definition, not a commodity quote
// or an untyped numeric parameter. Its observed final mid is a frozen fact.
public sealed record FxPairDefinition(CurveKey Key,ReferenceKey BaseCurrency,ReferenceKey QuoteCurrency,
    SeriesKey SpotSeries,ReferenceKey Source,string BasisPolicy);
