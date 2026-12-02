using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Rates;

public static class FxFixingSelection
{
    // The caller reads complete authorized revision history at the stated cutoff.
    // Source publication is the original release; correction knowledge is separate.
    public static FxMarketBundle Select(FxPairDefinition pair,FxFixingSchedule schedule,ImmutableArray<FxMarketBundle> history,
        DateTimeOffset paymentAt,DateTimeOffset knownAt)
    {
        if(pair is null||schedule is null||history.IsDefault||!TradingInstant.IsSupported(knownAt)||
            history.Any(b=>b?.Fixing is not {} f||f.Pair!=pair||f.Snapshot is null||f.BundleId==Guid.Empty||f.Revision<1||
                !TradingInstant.IsSupported(f.KnownAt)||!TradingInstant.IsSupported(f.PublishedAt)||
                f.PublishedAt<f.Snapshot.ValuationAt||f.KnownAt<f.PublishedAt))
            throw new MarketDataException("fx_fixing_revision","Supply complete exact-pair fixing revisions with distinct source publication and knowledge times.");
        var expected=schedule.Expected(paymentAt);
        var revisions=history.Where(b=>b.Fixing.Snapshot.ValuationAt==expected.Anchor&&b.Fixing.KnownAt<=knownAt).OrderBy(b=>b.Fixing.KnownAt).ToArray();
        if(revisions.Length==0)throw Missing();
        var first=revisions[0].Fixing;
        if(first.PublishedAt<expected.ReleaseAt||revisions.Any(b=>b.Fixing.BundleId!=first.BundleId||b.Fixing.PublishedAt!=first.PublishedAt||b.Fixing.TradeDate!=first.TradeDate||b.Fixing.SpotAt!=first.SpotAt)||
            revisions.Zip(revisions.Skip(1)).Any(p=>p.First.Fixing.KnownAt>=p.Second.Fixing.KnownAt||p.First.Fixing.Revision>=p.Second.Fixing.Revision))
            throw new MarketDataException("fx_fixing_revision","A scheduled fixing keeps one lineage and original release, with strictly increasing revisions and knowledge times.");
        var selected=revisions[^1];
        if(selected.Fixing.PublishedAt>paymentAt)throw Missing();
        if(new[]{selected.Fixing.Snapshot,selected.BaseSource,selected.QuoteSource}.Any(s=>s?.Knowledge is null||s.Knowledge.KnownAt>knownAt))
            throw new MarketDataException("fx_bundle_knowledge","The selected complete bundle must not carry curve or fixing contexts beyond the requested knowledge cutoff.");
        return selected;
    }
    private static MarketDataException Missing()=>new("fx_fixing_missing","The scheduled FX bundle required at this payment instant is unavailable under the selected knowledge cutoff; no earlier release is substituted.");
}
