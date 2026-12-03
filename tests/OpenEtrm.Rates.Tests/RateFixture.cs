using System.Globalization;
using OpenEtrm.MarketData;

namespace OpenEtrm.Rates.Tests;

// One final 5% one-year rate observed at its own valuation instant.
internal sealed class RateFixture
{
    public DefinitionRevision Revision { get; } = new(Guid.NewGuid(), Guid.NewGuid());
    public ReferenceRevision Reference { get; } = new(Guid.NewGuid(), Guid.NewGuid());
    public SeriesKey Series { get; }
    public MarketObservation Observation { get; }
    public RateCurveDefinition Definition { get; }
    public MarketSnapshot Snapshot { get; }

    public RateFixture()
    {
        Series = new(Revision, Guid.NewGuid());
        Observation = new(new(Revision.CatalogId, Guid.NewGuid()), Series, R("source"), ObservationRole.Parameter, PublicationState.Final,
            DateTimeOffset.Parse("2021-01-01T00:00:00Z", CultureInfo.InvariantCulture), ExactDecimal.Parse("0.05"));
        Definition = new(new(Revision, "rates"), R("currency"), R("source"),
            RateConventionSet.Parse("actual_365_fixed", "simple", "log_linear_discount", "none", "decimal_per_year"),
            [new("1Y", Series, new(2022, 1, 1))], Guid.NewGuid(), 1);
        Snapshot = new(Guid.NewGuid(), Revision, Observation.ObservedAt, Observation.ObservedAt,
            InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering, [new(new(Series, InputUse.Variable), Observation)]);
    }

    public ReferenceKey R(string code) => new(Reference, code);
}
