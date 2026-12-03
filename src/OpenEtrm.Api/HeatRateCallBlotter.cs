using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

// Each option is valued on its own: one that lacks marks or holds an elapsed exercise is listed with its reason
// and does not withhold the others.
internal static class HeatRateCallBlotter
{
    internal static async Task<OptionRun> Run(NpgsqlConnection connection,PreviewDatabase database,InputFrame frame,
        ImmutableArray<Guid> books,ImmutableArray<Guid> portfolios,CancellationToken ct,TradePositionSelection? position=null)=>
        new(connection,database,frame,await HeatRateCallPositions.Read(connection,database.Manifest,books,portfolios,ct,position));
    internal sealed class OptionRun(NpgsqlConnection connection,PreviewDatabase database,InputFrame frame,ImmutableArray<HeatRateCallPosition> positions):IBlotterProductRun
    {
        public int Positions=>positions.Length;
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation]CancellationToken ct)
        {
            if(positions.IsEmpty)yield break;
            var values=await HeatRateCallPortfolio.Values(connection,database,frame,positions,ct);
            foreach(var position in positions)
            {
                var row=position.Holding();
                var (value,reason)=values[(position.Trade,position.Binding)];
                if(value is not null)row["presentValue"]=value.ToExactString();
                else row["unavailableReason"]=reason;
                yield return [row];
            }
        }
    }
}
