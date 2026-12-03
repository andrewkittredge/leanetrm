using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal static class CommissionPnlStore
{
    internal static async Task<CommissionPnlPoint> Read(NpgsqlConnection connection,Guid catalog,InputFrame frame,DateTimeOffset knownAt,
        ImmutableArray<Guid> books,ImmutableArray<Guid>? trades,ImmutableArray<AccountingFlow> cash,CancellationToken ct)
    {
        var context=frame.ContextId??throw new MarketDataException("commission_pnl_context","Fee reconciliation needs a certified endpoint.");
        var rows=await PreviewDatabase.Rows(connection,"SELECT value::text FROM security.read_pnl_commission_facts($1,$2,$3,$4::uuid[],$5::uuid[]) value",
            [catalog,context,frame.At,books.ToArray(),(object?)trades?.ToArray()??DBNull.Value],ct);
        if(rows.Length>20000)throw new MarketDataException("commission_pnl_capacity","Select a scope with at most 20,000 known fee facts.");
        var states=await PreviewDatabase.Rows(connection,"""
            WITH revisions AS(
             SELECT trade_id,revision,book_id FROM trading.trade_revisions WHERE catalog_id=$1
             UNION ALL SELECT trade_id,revision,book_id FROM trading.futures_option_trade_revisions WHERE catalog_id=$1
            ),heads AS(SELECT DISTINCT ON(trade_id) * FROM revisions ORDER BY trade_id,revision DESC)
            SELECT json_build_object('trade_id',h.trade_id,'book_id',h.book_id,'revision',h.revision,'kind',s->>'kind',
             'status',s->>'status','reason',s->>'reason','reference_catalog_id',r.reference_catalog_id,
             'reference_revision_id',r.reference_revision_id,'currency_code',r.currency_code)::text
            FROM heads h CROSS JOIN LATERAL jsonb_array_elements(security.execution_commission_state($1,h.trade_id,h.revision)->'commissions') s
            LEFT JOIN trading.execution_commission_rows r ON(r.catalog_id,r.id,r.revision)=($1,(s->'row'->>'id')::uuid,(s->'row'->>'revision')::integer)
            WHERE h.book_id=ANY($2::uuid[]) AND($3::uuid[] IS NULL OR h.trade_id=ANY($3::uuid[]))
            ORDER BY h.trade_id,s->>'kind' LIMIT 20001
            """,[catalog,books.ToArray(),(object?)trades?.ToArray()??DBNull.Value],ct);
        if(states.Length>20000)throw new MarketDataException("commission_pnl_capacity","Select a scope with at most 20,000 commission assessments.");
        return new(context,frame.Id,frame.At,knownAt,
            [..rows.Select(r=>new CommissionPnlFact(r.Id("id"),r.Id("trade_id"),r.Id("book_id"),int.Parse(r.Text("revision"),System.Globalization.CultureInfo.InvariantCulture),r.Text("kind"),
                SchedulePreview.ParseAt(r.Text("effective_at")),SchedulePreview.ParseAt(r.Text("known_at")),ExactMoney.Parse(r.Text("amount"),Currency(r)),
                OptionalId(r,"reverses_id"),OptionalId(r,"binding_id")))],
            [..cash.Where(f=>f.Kind==AccountingFlowKind.Commission)],
            [..states.Select(r=>new CommissionPnlAssessment(r.Id("trade_id"),r.Id("book_id"),int.Parse(r.Text("revision"),System.Globalization.CultureInfo.InvariantCulture),
                new(r.Text("kind"),r.Text("status"),r.OptionalText("reason"),r.OptionalText("currency_code") is null?null:Currency(r))))]);
    }
    internal static JsonElement Receipt(CommissionPnlPoint point)=>JsonSerializer.SerializeToElement(new
    {
        facts=point.Facts.Select(f=>new{f.Id,f.TradeId,f.BookId,f.Revision,f.Kind,f.EffectiveAt,f.KnownAt,amount=f.Amount.ToExactString(),f.Amount.Currency,f.Reverses,f.BindingId}),
        point.Assessments
    },RiskJobs.Json);
    internal static object Wire(CommissionPnlReport report)=>new
    {
        report.Policy,report.OpeningComplete,report.ClosingComplete,
        openingAssessments=report.Opening.Assessments,closingAssessments=report.Closing.Assessments,
        rows=report.Rows.Select(r=>new{r.BookId,r.Currency,openingUnpaid=Money(r.OpeningUnpaid),restatedOpeningUnpaid=Money(r.RestatedOpeningUnpaid),
            priorKnowledgeAdjustment=Money(r.PriorKnowledgeAdjustment),periodDeterminations=Money(r.PeriodDeterminations),periodReversals=Money(r.PeriodReversals),
            periodPayments=Money(r.PeriodPayments),closingUnpaid=Money(r.ClosingUnpaid),openingPaid=Money(r.OpeningPaid),restatedOpeningPaid=Money(r.RestatedOpeningPaid),closingPaid=Money(r.ClosingPaid)})
    };
    private static object Money(ExactMoney value)=>new{amount=value.ToExactString(),value.Currency};
    private static Guid? OptionalId(JsonElement row,string key)=>row.OptionalText(key) is {} value?Guid.Parse(value):null;
    private static ReferenceKey Currency(JsonElement row)=>new(new(row.Id("reference_catalog_id"),row.Id("reference_revision_id")),row.Text("currency_code"));
}
