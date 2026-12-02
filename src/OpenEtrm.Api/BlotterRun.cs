using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace OpenEtrm.Api;

// One product's part of a Blotter valuation: how many positions it holds, known before any is valued, and its rows in units
// of completed work. A unit holds whole trades. Units is enumerated once.
internal interface IBlotterProductRun
{
    int Positions{get;}
    IAsyncEnumerable<ImmutableArray<JsonObject>> Units(CancellationToken ct);
}

internal interface IBlotterCalibrationRun:IBlotterProductRun,IAsyncDisposable
{
    bool Calibrating{get;}
    Task Prefetch(CancellationToken ct);
}

// One Blotter valuation over one bound read: its products valued in the Blotter's order (futures, swaps and heat-rate swaps,
// then PPAs, gas, crude and futures options), and the report of all their rows. trading/workspace collects its units; the stream sends each as it completes.
internal sealed class BlotterRun(FuturesBlotterView view,ImmutableArray<FuturesBlotterView> summaries,FuturesStore.FuturesBlotterRun? futures,
    SwapStore.SwapBlotterRun? swaps,PpaBlotter.PpaBlotterRun? ppas,
    Dictionary<Guid,Dictionary<string,DealAmountFormats.Selection>> formats,Func<string,bool> sideSchedules,IBlotterProductRun? gas=null,IBlotterProductRun? crude=null,
    IBlotterProductRun? options=null,IBlotterProductRun? lng=null,IBlotterProductRun? parkLoan=null,IBlotterProductRun? custody=null,IBlotterProductRun? transport=null,ImmutableArray<IBlotterProductRun> additional=default)
{
    // A run of an empty directory has no products (D160).
    internal static BlotterRun Empty(FuturesBlotterView view,ImmutableArray<FuturesBlotterView> summaries,Func<string,bool> sideSchedules)=>new(view,summaries,null,null,null,[],sideSchedules);

    internal int Positions{get;}=(futures?.Positions??0)+(swaps?.Positions??0)+(ppas?.Positions??0)+(gas?.Positions??0)+(crude?.Positions??0)+(options?.Positions??0)+(lng?.Positions??0)+(parkLoan?.Positions??0)+(custody?.Positions??0)+(transport?.Positions??0)+
        (additional.IsDefault?0:additional.Sum(p=>p.Positions));

    // Each unit's rows, decorated as the Blotter lists them.
    internal IAsyncEnumerable<ImmutableArray<JsonObject>> Units(CancellationToken ct)=>Units(ct,Environment.ProcessorCount>1);
    internal async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation]CancellationToken ct,bool allowPrefetch)
    {
        // Only calibration overlaps products. Admission/connected-market reads
        // stay serial, and a running calibration reserves one of the two CPUs.
        var overlap=(swaps?.Positions??0)+(ppas?.Positions??0)+(gas?.Positions??0)>0;
        var optionRun=allowPrefetch&&overlap?options as IBlotterCalibrationRun:null;
        var prefetched=false;
        try
        {
        foreach(var product in new IBlotterProductRun?[]{futures,swaps,ppas,gas,parkLoan,custody,transport,crude,lng,options}.Concat(additional.IsDefault?[]:additional))
        {
            if(product is null)continue;
            if(!ReferenceEquals(product,futures)&&!prefetched&&optionRun is {Positions:>0})
            {
                await optionRun.Prefetch(ct);prefetched=true;
            }
            int? workers=optionRun?.Calibrating==true?1:null;
            var units=product switch{
                SwapStore.SwapBlotterRun swap=>swap.Units(ct,workers),
                PpaBlotter.PpaBlotterRun ppa=>ppa.Units(ct,workers),
                GasBlotter.GasRun gasRun=>gasRun.Units(ct,workers),
                _=>product.Units(ct)};
            await foreach(var unit in units.WithCancellation(ct))
            {
                foreach(var row in unit)
                {
                    TradingBlotter.Listed(row,formats.GetValueOrDefault(Guid.Parse(row["tradeId"]!.GetValue<string>())),sideSchedules);
                }
                yield return unit;
            }
        }
        }
        finally{if(optionRun is not null)await optionRun.DisposeAsync();}
    }

    // The report and summaries of the complete rows, which Units gave in order.
    internal TradingBlotter.BlotterRead Finish(IReadOnlyList<JsonObject> rows)
    {
        if(rows.Count!=Positions)throw new InvalidOperationException($"The run valued {rows.Count} positions of the {Positions} it holds.");
        if(rows.Select(r=>r["tradeId"]!.GetValue<string>()+r["bindingId"]!.GetValue<string>()).Distinct().Count()!=rows.Count)throw TradingBlotter.Invalid();
        List<JsonObject> all=[..rows];
        return new(TradingBlotter.Project(view,all,futures?.EvaluatedContracts??0,futures?.Totals??new JsonArray(),
            new(swaps?.Positions??0,swaps?.Valuations??0,swaps?.SupplementalMarketLoads??0,(gas as GasBlotter.GasRun)?.PreparationWork,swaps?.PreparationWork,
                (options as FuturesOptionBlotter.OptionRun)?.PreparationWork)),TradingBlotter.Summarize(summaries,all));
    }

    // The whole run, collected.
    internal async Task<TradingBlotter.BlotterRead> Collect(CancellationToken ct)
    {
        var rows=new List<JsonObject>();
        await foreach(var unit in Units(ct))rows.AddRange(unit);
        return Finish(rows);
    }
}
