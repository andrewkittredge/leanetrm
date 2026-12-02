using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

// D496: each trade's commission line at a read's business and knowledge time, beside gross execution P&L and never inside
// instrument PV, risk or margin. A determined fee or reversal counts from the effective time of the revision that recorded
// it, a recorded payment from its paid time, and each only once the read's knowledge cutoff knows it. The line nets every
// fee and reversal of the trade, so after an amendment it states the live fee.
internal static class CommissionLines
{
    // A trade's line and the display code of each currency it states.
    internal sealed record Line(TradeCommissions Commissions, ImmutableDictionary<ReferenceKey, string> Currencies);

    internal static async Task<ImmutableDictionary<Guid, Line>> Read(NpgsqlConnection connection, Guid catalog, PreviewData data, InputFrame frame,
        IReadOnlyCollection<(Guid Trade, int Revision)> heads, CancellationToken ct)
    {
        if (heads.Count == 0) return ImmutableDictionary<Guid, Line>.Empty;
        if (frame.ContextId is not { } contextId || heads.Select(h => h.Trade).Distinct().Count() != heads.Count)
            throw new MarketDataException("commission_line", "Commission lines require the read's certified context and each trade's head revision once.");
        var trades = heads.Select(h => h.Trade).ToArray();
        // The head revision's applicable commissions as the trade's editor states them, each determined one with its row's currency.
        var kinds = await PreviewDatabase.Rows(connection, """
            SELECT json_build_object('trade_id',x.trade,'kind',c->>'kind','status',c->>'status','reason',c->>'reason','currency_display',c->>'currencyDisplay',
              'reference_catalog_id',r.reference_catalog_id,'reference_revision_id',r.reference_revision_id,'currency_code',r.currency_code)::text
            FROM unnest($2::uuid[],$3::integer[]) x(trade,revision)
            CROSS JOIN LATERAL jsonb_array_elements(security.execution_commission_state($1,x.trade,x.revision)->'commissions') c
            LEFT JOIN trading.execution_commission_rows r ON(r.catalog_id,r.id,r.revision)=($1,(c->'row'->>'id')::uuid,(c->'row'->>'revision')::integer)
            """, [catalog, trades, heads.Select(h => h.Revision).ToArray()], ct);
        // Every commission cash obligation of these trades the read sees: each determined fee and reversal, in the book that carries it.
        var obligations = await PreviewDatabase.Rows(connection, """
            SELECT json_build_object('trade_id',d.trade_id,'binding_id',d.cash_binding_id,'book_id',m.book_id,'instrument_id',m.instrument_id,'amount',trim_scale(d.amount)::text,
              'cash_readable',m.binding_id IS NOT NULL AND i.instrument_id IS NOT NULL,
              'reference_catalog_id',i.reference_catalog_id,'reference_revision_id',i.reference_revision_id,'currency_code',i.currency_code,
              'payment_date',i.payment_date,'payment_at',i.payment_at,'currency_display',c.display_code)::text
            FROM settlement_data.execution_commission_determinations d
            LEFT JOIN trading.cash_payment_memberships m ON(m.catalog_id,m.trade_id,m.binding_id)=(d.catalog_id,d.trade_id,d.cash_binding_id)
            LEFT JOIN trading.cash_payment_instruments i ON(i.catalog_id,i.instrument_id)=(m.catalog_id,m.instrument_id)
            LEFT JOIN ref_data.currencies c ON(c.catalog_id,c.revision_id,c.code)=(i.reference_catalog_id,i.reference_revision_id,i.currency_code)
            WHERE d.catalog_id=$1 AND d.trade_id=ANY($2::uuid[]) AND d.cash_binding_id IS NOT NULL
            """, [catalog, trades], ct);
        var held = obligations.Select(r =>
        {
            if (!r.GetProperty("cash_readable").GetBoolean())
                throw new MarketDataException("commission_line", "A known commission requires its readable cash membership and definition.");
            var instrument = CashPaymentStore.Materialize(r);
            return new CashPaymentStore.Held(new(r.Id("trade_id"), r.Id("binding_id"), r.Id("book_id")), instrument, new(ExactDecimal.Parse(r.Text("amount")), instrument.Currency));
        }).ToImmutableArray();
        // Paid cash resolves exactly as every other trade cash does: payment revisions by knowledge time, recognized by paid time.
        var cash = Enumerable.Empty<CommissionCash>().ToLookup(_ => Guid.Empty);
        if (!held.IsEmpty)
        {
            var context = PinnedContext.Exact((await new KnowledgeResolver(catalog).Read(connection, contextId, ct)).Context);
            var snapshot = MarketSnapshotBinding.Bind(data.Snapshot(frame), contextId, SchedulePreview.ParseAt(context.KnownAt));
            var states = await CashPaymentStore.Read(connection, catalog, frame, snapshot, held, ct);
            cash = held.ToLookup(h => h.Position.TradeId, h =>
            {
                var state = states[new(h.Position.TradeId, h.Position.BindingId)];
                return new CommissionCash(state.Outstanding(snapshot), state.Paid(snapshot));
            });
        }
        // A currency the read cannot name is refused, never shown without its name or left out of the line.
        var labels = obligations.Concat(kinds.Where(k => k.OptionalText("currency_code") is not null))
            .Select(r => (Key: Currency(r), Label: r.OptionalText("currency_display") ?? throw new MarketDataException("commission_line",
                "A commission's currency is not readable in this context.")))
            .DistinctBy(c => c.Key).ToImmutableDictionary(c => c.Key, c => c.Label);
        var byTrade = kinds.ToLookup(k => k.Id("trade_id"));
        return heads.ToImmutableDictionary(h => h.Trade, h => new Line(ExecutionCommission.Line(byTrade[h.Trade].Select(k => new CommissionKindState(k.Text("kind"), k.Text("status"),
            k.OptionalText("reason"), k.OptionalText("currency_code") is null ? null : Currency(k))), cash[h.Trade]), labels));
    }

    // A trade's line as reads state it: whether every applicable commission is determined, each one's state, and per currency
    // what is unpaid and what is paid.
    internal static object Wire(Line line) => new
    {
        complete = line.Commissions.Complete,
        kinds = line.Commissions.Kinds.Select(k => new { k.Kind, k.Status, k.Reason }),
        amounts = line.Commissions.Amounts.Select(a => new { currencyReference = a.Currency, currency = line.Currencies[a.Currency], unpaid = a.Unpaid.ToExactString(), paid = a.Paid.ToExactString() })
    };

    // The commission totals of a Blotter read's rows: each trade's line once, per currency, and how many trades' lines are
    // incomplete. Rows of other products, and an option's premium row, carry no line.
    internal static object Totals(IEnumerable<JsonObject> rows, JsonSerializerOptions json)
    {
        string Text(JsonNode? node) => node?.GetValue<string>() ?? throw new MarketDataException("commission_line", "A commission line states each amount.");
        var labels = new Dictionary<ReferenceKey, string>();
        var totals = ExecutionCommission.Totals(rows.Where(r => r["commissions"] is JsonObject).Select(r =>
        {
            var line = r["commissions"]!.AsObject();
            return (Guid.Parse(Text(r["tradeId"])), line["complete"]!.GetValue<bool>(), line["amounts"]!.AsArray().Select(a =>
            {
                var currency = a!["currencyReference"].Deserialize<ReferenceKey>(json); labels[currency] = Text(a["currency"]);
                return new CommissionAmounts(currency, ExactMoney.Parse(Text(a["unpaid"]), currency), ExactMoney.Parse(Text(a["paid"]), currency));
            }).ToImmutableArray());
        }));
        return new
        {
            currencies = totals.Currencies.Select(t => new
            {
                currencyReference = t.Currency,
                currency = labels[t.Currency],
                unpaid = t.Unpaid.ToExactString(),
                paid = t.Paid.ToExactString(),
                trades = t.Trades
            }),
            incompleteTrades = totals.Incomplete
        };
    }

    static ReferenceKey Currency(JsonElement row) => new(new(row.Id("reference_catalog_id"), row.Id("reference_revision_id")), row.Text("currency_code"));
}
