using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.Rates;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.Api;

internal sealed record SwapPreparationWork(int ContextReads,int DiscountReads);

// One admitted Blotter read owns these immutable inputs. Each binding still
// reads its own settlement facts, retained schedules and authority evidence.
internal sealed class SwapReadInputs(NpgsqlConnection connection)
{
    private readonly Dictionary<Guid,ScheduleContext> contexts=[];
    private readonly Dictionary<(PreviewData Data,InputFrame Frame,ReferenceKey Currency),CurrencyDiscountCurve?> discounts=[];
    internal SwapPreparationWork Work=>new(contexts.Count,discounts.Count);

    private void Require(NpgsqlConnection c,InputFrame frame)
    {
        if(!ReferenceEquals(connection,c)||frame.ContextId is null)
            throw new TemporalException("temporal_context","Swap input reuse requires the same admitted connection and an exact financial context.");
    }
    internal async Task<ScheduleContext> Context(NpgsqlConnection c,InputFrame frame,Func<Task<ScheduleContext>> read,CancellationToken ct)
    {
        Require(c,frame);ct.ThrowIfCancellationRequested();
        if(contexts.TryGetValue(frame.ContextId!.Value,out var value))return value;
        value=await read();ct.ThrowIfCancellationRequested();
        contexts.Add(frame.ContextId.Value,value);return value;
    }
    internal async Task<CurrencyDiscountCurve?> Discount(NpgsqlConnection c,PreviewData data,InputFrame frame,ReferenceKey currency,
        Func<Task<CurrencyDiscountCurve?>> read,CancellationToken ct)
    {
        Require(c,frame);ct.ThrowIfCancellationRequested();
        var key=(data,frame,currency);
        if(discounts.TryGetValue(key,out var value))return value;
        value=await read();ct.ThrowIfCancellationRequested();
        discounts.Add(key,value);return value;
    }
}
