using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

internal sealed record OptionPreparationWork(int Sources,int PrefetchedSources,FuturesOptionWork Pricing);

// Each option trade's option and premium cash rows, valued together as one unit. An option the close cannot value keeps
// its structured reason and no value; its premium cash is still valued. The option row states the trade's commission line
// (D496), which is never part of either row's value.
internal static class FuturesOptionBlotter
{
    internal static async Task<OptionRun> Run(NpgsqlConnection connection,PreviewDatabase database,PreviewData data,InputFrame frame,
        ImmutableArray<Guid> books,ImmutableArray<Guid> portfolios,CancellationToken ct,TradePositionSelection? position=null)
    {
        var positions=await FuturesOptionPositions.Read(connection,database.Manifest,books,portfolios,ct,position);
        var commissions=await CommissionLines.Read(connection,database.Manifest.CatalogId,data,frame,[..positions.Select(p=>(p.Trade,p.Revision))],ct);
        return new(connection,database,data,frame,positions,commissions);
    }

    internal sealed class OptionRun(NpgsqlConnection connection,PreviewDatabase database,PreviewData data,InputFrame frame,
        ImmutableArray<FuturesOptionPosition> positions,ImmutableDictionary<Guid,CommissionLines.Line> commissions):IBlotterCalibrationRun
    {
        public int Positions=>positions.Length*2;
        private ImmutableArray<FuturesOptionPortfolio.Input> inputs;
        private FuturesOptionPortfolio.PreparedValues? prepared;
        private BlotterPricing.Background<FuturesOptionMarket>? calibration;
        private BlotterPricing.CalibrationWorkers? workers;
        private readonly List<FuturesOptionWork> work=[];
        internal OptionPreparationWork? PreparationWork=>positions.IsEmpty?null:new(work.Count,calibration is null?0:1,
            new(work.Sum(w=>w.Positions),work.Sum(w=>w.UniqueSeries),work.Sum(w=>w.SolvedSeries),work.Sum(w=>w.FallbackSeries),work.Sum(w=>w.CalibrationTreePrices))
            {ScenarioTreePrices=work.Sum(w=>w.ScenarioTreePrices)});
        public bool Calibrating=>calibration?.Running==true;
        public async Task Prefetch(CancellationToken ct)
        {
            if(!inputs.IsDefault)throw new InvalidOperationException("An option run can be prepared only once.");
            // Preserve source-admission order: every source resolves before any
            // calibration, as in the serial path. All SQL stays on this caller.
            inputs=await FuturesOptionPortfolio.Inputs(connection,database,frame,positions,[(data,frame)],false,ct);
            if(inputs.IsEmpty)return;
            var source=inputs[0];
            workers=new();
            prepared=await FuturesOptionPortfolio.PrepareValues(connection,database,source.Data,source.Frame,source.Positions,ct,workers);
            calibration=new(prepared.Calculate,ct);
        }
        public async ValueTask DisposeAsync()
        {
            if(calibration is not null)await calibration.DisposeAsync();
            workers?.Dispose();
        }
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation]CancellationToken ct)
        {
            if(positions.IsEmpty)yield break;
            workers?.FinishOverlap();
            if(inputs.IsDefault)inputs=await FuturesOptionPortfolio.Inputs(connection,database,frame,positions,[(data,frame)],false,ct);
            for(var index=0;index<inputs.Length;index++)
            {
                var source=inputs[index];
                var (market,values)=index==0&&calibration is not null
                    ?await FuturesOptionPortfolio.CompleteValues(connection,database,source.Data,source.Frame,source.Positions,prepared!,await calibration.Value(ct),ct)
                    :await FuturesOptionPortfolio.Values(connection,database,source.Data,source.Frame,source.Positions,ct);
                work.Add(market.Work(source.Positions) with{ScenarioTreePrices=market.TreePrices});
                foreach(var position in source.Positions)
                {
                    var option=position.Row(true);var premium=position.Row(false);
                    option["commissions"]=JsonSerializer.SerializeToNode(CommissionLines.Wire(commissions[position.Trade]),TradingBlotter.Json);
                    if(market.Bindings.TryGetValue(position.OptionBinding,out var binding))
                    {
                        var receipt=binding.Receipt;
                        option["settlement"]=market.Settlements[position.OptionBinding].ToString();option["impliedVolatility"]=receipt.Volatility;
                        option["calibrationMode"]=receipt.Mode;option["numericalPolicy"]=receipt.NumericalPolicy;
                    }
                    Value(option,market.Reason(position),position.OptionBinding);
                    // Premium cash is pending until its payment date and settled from then on, when it adds no further value.
                    premium["cashState"]=market.PremiumState(position);
                    Value(premium,market.PremiumReason(position),position.PremiumBinding);
                    yield return [option,premium];
                }
                void Value(JsonObject row,string? reason,Guid binding)
                {
                    var trade=Guid.Parse(row["tradeId"]!.GetValue<string>());
                    if(reason is not null)row["unavailableReason"]=reason;
                    // A closed option binding holds no lots and is worth nothing; every valued binding has its value.
                    else if(values.TryGetValue((trade,binding),out var value))
                    {
                        row["presentValue"]=value.ToExactString();
                        // An option is valued per contract and scaled by its signed open lots, so its value per contract is that value over them.
                        if(row["component"]!.GetValue<string>()=="option")
                        {
                            var lots=ExactDecimal.Parse(row["openLots"]!.GetValue<string>());
                            row["unitPresentValue"]=(lots.CompareTo(default)<0?value.Scale(ExactDecimal.Parse("-1")).DivideBy(-lots):value.DivideBy(lots)).ToExactString();
                        }
                    }
                    else row["presentValue"]=
                        row["component"]!.GetValue<string>()=="option"&&row["openLots"]!.GetValue<string>()=="0"?"0":
                        throw new MarketDataException("option_portfolio","Every held option and premium binding must have exactly one value.");
                }
            }
        }
    }
}
