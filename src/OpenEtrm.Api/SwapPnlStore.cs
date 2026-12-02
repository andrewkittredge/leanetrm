using System.Collections.Immutable;
using System.Globalization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal static class SwapPnlStore
{
    internal static async Task<ImmutableArray<AccountingFlow>> Ledger(NpgsqlConnection connection,Guid catalog,InputFrame frame,
        DateTimeOffset knownAt,ImmutableArray<Guid> books,ImmutableArray<Guid>? trades,CancellationToken ct)
    {
        var rows=await PreviewDatabase.Rows(connection,"SELECT value::text FROM security.read_pnl_swap_cash($1,$2,$3,$4,$5) value",
            [catalog,frame.ContextId!.Value,frame.At,books.ToArray(),(object?)trades?.ToArray()??DBNull.Value],ct);
        if(rows.Length>20000)throw new MarketDataException("pnl_swap_capacity","Select at most 20,000 known native swap cash allocation leaves.");
        return SwapAccountingAllocation.Flows([..rows.Select(r=>new SwapAccountingAllocation(r.Id("payment_id"),r.Id("contribution_id"),
            new(r.Id("trade_id"),r.Id("binding_id"),r.Id("book_id")),r.Instant("paid_at"),r.Instant("known_at"),
            int.Parse(r.Text("publication_order"),CultureInfo.InvariantCulture),ExactMoney.Parse(r.Text("amount"),
                new(new(r.Id("reference_catalog_id"),r.Id("reference_revision_id")),r.Text("currency_code")))))],knownAt);
    }
}
