using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

// Trading-directory reads remain under the caller's authorized connection.
// Selection never caches authority or interprets product-specific positions. Within
// one bound read, Share lets its product reads use the directory the read listed.
internal static class BookScope
{
    private sealed class Shared(NpgsqlConnection connection)
    {
        internal readonly NpgsqlConnection Connection=connection;
        internal readonly ConcurrentDictionary<Guid,ImmutableArray<JsonElement>> Directories=[];
    }
    private static readonly AsyncLocal<Shared?> shared=new();
    // Until disposed, reads of one catalog's directory on this connection return its first read in the calling flow.
    // Within a flow that already shares this connection's directory, the existing share continues.
    internal static IDisposable Share(NpgsqlConnection connection)
    {
        var prior=shared.Value;
        if(prior is not null&&ReferenceEquals(prior.Connection,connection))return new Restore(()=>{});
        shared.Value=new(connection);
        return new Restore(()=>shared.Value=prior);
    }
    private sealed class Restore(Action restore):IDisposable{public void Dispose()=>restore();}

    internal static async Task<ImmutableArray<JsonElement>> Read(NpgsqlConnection connection, Guid catalog, CancellationToken ct)
    {
        var scope=shared.Value is {} bound&&ReferenceEquals(bound.Connection,connection)?bound:null;
        if(scope?.Directories.TryGetValue(catalog,out var listed)==true)return listed;
        var rows=await PreviewDatabase.Rows(connection,"""
            SELECT row_to_json(r)::text FROM(SELECT b.id,b.name,b.portfolio_id,p.name AS portfolio
            FROM trading.books b JOIN trading.portfolios p ON(p.catalog_id,p.id)=(b.catalog_id,b.portfolio_id)
            WHERE b.catalog_id=$1 ORDER BY b.name,b.id)r
            """, [catalog], ct);
        AsyncReadVisibility.Books(catalog,rows.Select(row=>row.Id("id")));
        scope?.Directories.TryAdd(catalog,rows);
        return rows;
    }

    internal static void Validate(ImmutableArray<JsonElement> books, ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds)
    {
        RequireSelection(bookIds, portfolioIds);
        if (books.IsDefault ||
            bookIds.Any(id => !books.Any(book => book.Id("id") == id)) ||
            portfolioIds.Any(id => !books.Any(book => book.Id("portfolio_id") == id)))
            throw new MarketDataException("blotter_view", "Choose explicit available exact books and portfolios.");
    }

    internal static void RequireSelection(ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds)
    {
        if (bookIds.IsDefault || portfolioIds.IsDefault ||
            bookIds.Distinct().Count() != bookIds.Length || portfolioIds.Distinct().Count() != portfolioIds.Length)
            throw new MarketDataException("blotter_view", "Choose explicit available exact books and portfolios.");
    }

    internal static ImmutableArray<JsonElement> Select(ImmutableArray<JsonElement> books, ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds)
    {
        Validate(books, bookIds, portfolioIds);
        return [..books.Where(book => (bookIds.IsEmpty || bookIds.Contains(book.Id("id"))) &&
            (portfolioIds.IsEmpty || portfolioIds.Contains(book.Id("portfolio_id"))))];
    }
}
