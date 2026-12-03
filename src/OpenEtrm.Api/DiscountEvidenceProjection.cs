using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

// API provenance retains exact payment factors and their selected pillars. A
// payment names its market context and curve definition instead of serializing
// the entire market (including unrelated observations) for every payment.
internal static class DiscountEvidenceProjection
{
    internal static object Create(ImmutableArray<PortfolioDiscountEvidence> payments,string errorCode)=>new
    {
        curves=payments.Where(p=>p.Input.Definition is not null).GroupBy(p=>p.Input.MappingId).Select(mapping=>
        {
            var definition=mapping.First().Input.Definition!;
            if(mapping.Any(p=>!SameDefinition(definition,p.Input.Definition!)))
                throw new MarketDataException(errorCode,"One discount mapping resolved to conflicting rate-curve definitions.");
            return new{MappingId=mapping.Key,Definition=definition};
        }).ToArray(),
        snapshots=ProjectSnapshots(payments.Select(p=>p.Input.Snapshot),errorCode),
        payments=payments.Select(p=>new{p.InstrumentId,p.Payment,p.Ppa,p.SettlementDeterminationId,
            input=new{p.Input.Enabled,p.Input.Factor,p.Input.MappingId,p.Input.Curve,p.Input.Currency,p.Input.PaymentDate,p.Input.Timing,
                snapshotId=p.Input.Snapshot.Id,definitions=p.Input.Snapshot.Definitions,p.Input.Pillars,p.Input.Observations,p.Input.RateNumericalPolicy,p.Input.Source}}).ToArray()
    };

    internal static object CreateInstant(ImmutableArray<PortfolioInstantDiscountEvidence> payments,string errorCode)=>new
    {
        snapshots=ProjectSnapshots(payments.Select(p=>p.Input.Snapshot),errorCode),
        payments=payments.Select(p=>new{p.InstrumentId,
            input=new{p.Input.Payment,p.Input.DiscountFactor,snapshotId=p.Input.Snapshot.Id,definitions=p.Input.Snapshot.Definitions,p.Input.Source,
                p.Input.RateDefinition,p.Input.ClockRoll}}).ToArray()
    };

    private static object[] ProjectSnapshots(IEnumerable<MarketSnapshot> source,string errorCode)
    {
        var byDefinition=source.GroupBy(s=>(s.Id,s.Definitions)).Select(group=>
        {
            var snapshot=group.First();
            if(group.Distinct(ReferenceEqualityComparer.Instance).Cast<MarketSnapshot>().Any(other=>!snapshot.HasSameInputs(other)))
                throw new MarketDataException(errorCode,"One discount snapshot identity resolved to conflicting inputs or knowledge.");
            return snapshot;
        }).ToArray();
        foreach(var sameId in byDefinition.GroupBy(s=>s.Id))
        {
            var first=sameId.First();
            if(sameId.Any(s=>s.ValuationAt!=first.ValuationAt||s.MarketCutoff!=first.MarketCutoff||
                s.SelectionPolicy!=first.SelectionPolicy||s.Knowledge!=first.Knowledge))
                throw new MarketDataException(errorCode,"One discount snapshot identity resolved to conflicting inputs or knowledge.");
        }
        return byDefinition.Select(snapshot=>(object)new{snapshot.Id,snapshot.Definitions,snapshot.ValuationAt,snapshot.MarketCutoff,snapshot.SelectionPolicy,snapshot.Knowledge}).ToArray();
    }

    private static bool SameDefinition(RateCurveDefinition a,RateCurveDefinition b)=>ReferenceEquals(a,b)||
        a.DefinitionId==b.DefinitionId&&a.DefinitionVersion==b.DefinitionVersion&&a.Key==b.Key&&a.Currency==b.Currency&&
        a.Source==b.Source&&a.Conventions==b.Conventions&&a.Tenors.SequenceEqual(b.Tenors);
}
