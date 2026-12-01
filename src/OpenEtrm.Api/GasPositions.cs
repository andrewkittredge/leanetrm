using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

// One gas trade holds one retained instrument for each binding of its head revision; the immutable instrument identity
// is the position binding. A binding governs the gas days of its coverage. Physical sides remain obligations of that position.
internal sealed record GasPosition(JsonElement Head, JsonElement Book, ImmutableArray<JsonElement> Physical)
{
    internal Guid Trade => Head.Id("trade_id");
    internal Guid Binding => Head.Id("instrument_id");
    internal Guid Definition => Head.Id("definition_revision_id");
    // The revision that booked this binding's instrument. The head revision is the trade's.
    internal int BindingRevision => int.Parse(Head.Text("binding_revision"), CultureInfo.InvariantCulture);
    // Only an earlier binding is cut, and only at the effective day that ended it: the writer admits a successor whose
    // every term is on or after its own effective day, so the last binding governs its whole instrument.
    internal DeliveryDayCoverage? Coverage => Head.OptionalText("coverage_to") is { } to ?
     new(Head.OptionalText("coverage_from") is { } from ? DateWorkspace.Date(from) : DateOnly.MinValue, DateWorkspace.Date(to)) : null;
    internal string From => Physical.Select(p => p.Text("delivery_from")).Min(StringComparer.Ordinal)!;
    internal string To
    {
        get
        {
            var end = Physical.Select(p => p.Text("delivery_to")).Max(StringComparer.Ordinal)!;
            return Head.OptionalText("coverage_to") is { } cut && string.CompareOrdinal(cut, end) < 0 ? cut : end;
        }
    }
    internal string[] Curves => [.. Physical.Select(p => p.Text("curve_code")).Distinct().Order(StringComparer.Ordinal)];
    internal string MarketLabel => string.Join(" / ", Physical.Select(p => p.Text("curve_name")).Distinct().Order(StringComparer.Ordinal));
    internal ReferenceRevision Reference => new(Physical[0].Id("reference_catalog_id"), Physical[0].Id("reference_revision_id"));
    internal ReferenceKey Quantity => new(Reference, Physical[0].Text("quantity_code"));
    internal ReferenceKey Currency => new(Reference, Physical[0].Text("currency_code"));
    internal TradePositionFact Fact() => new(Trade, Binding, int.Parse(Head.Text("revision"), CultureInfo.InvariantCulture), TradingReference.Trade(Head), Book.Id("id"), Book.Text("name"),
     GasPositions.Type, MarketLabel, From, To, null, null);
    internal JsonObject Holding() => JsonSerializer.SerializeToNode(new
    {
        booking = new
        {
            tradeDate = Head.Text("trade_date"),
            legalEntityId = Head.Id("legal_entity_id"),
            legalEntityRevision = int.Parse(Head.Text("legal_entity_revision"), CultureInfo.InvariantCulture),
            legalEntity = Head.Text("legal_entity"),
            counterpartyId = Head.Id("counterparty_id"),
            counterpartyRevision = int.Parse(Head.Text("counterparty_revision"), CultureInfo.InvariantCulture),
            counterparty = Head.Text("counterparty")
        },
        traderId = Head.Id("booker_id"),
        trader = Head.Text("booker_name"),
        traderCode = Head.Text("booker_login"),
        memo = (string?)null,
        tradeId = Trade,
        bindingId = Binding,
        instrumentId = Binding,
        revision = Head.Text("revision"),
        tradeReference = TradingReference.Trade(Head),
        instrumentReference = TradingReference.Instrument(Head),
        bookId = Book.Id("id"),
        book = Book.Text("name"),
        portfolioId = Book.Id("portfolio_id"),
        portfolio = Book.Text("portfolio"),
        instrumentType = GasPositions.Type,
        gasComposition = Head.GetProperty("composition").GetBoolean(),
        contractIdentityKind = "gas_instrument",
        contractId = Binding,
        definitionRevisionId = Definition,
        curve = Curves[0],
        projectionCurves = Curves,
        marketKey = JsonSerializer.Serialize(Curves),
        marketLabel = MarketLabel,
        commodity = new { code = Physical[0].Text("commodity_code"), name = Physical[0].Text("commodity_name") },
        direction = "multi_side",
        deliveryFrom = From,
        deliveryTo = To,
        lots = (string?)null,
        quantity = (string?)null,
        unit = Physical[0].Text("unit"),
        quantitySpecification = Quantity,
        currency = Physical[0].Text("currency"),
        currencyReference = Currency,
        quoteMultiplier = Physical[0].Text("multiplier"),
        executedAt = Head.Text("executed_at"),
        bookingFacts = new { implementation = Head.Text("booking_implementation"), labelCapturedAt = Head.Text("label_captured_at") },
        executionPrice = (string?)null,
        fixedPrice = (string?)null,
        mark = (string?)null,
        markMinusPrice = (string?)null,
        executionPnl = (string?)null,
        settlement = "unprocessed",
        measure = GasPositions.Measure,
        measureLabel = "Contractual PV",
        quantityPolicy = "contractual_side_schedules_v1",
        presentValue = (string?)null,
        unrealized = (string?)null,
        realizedUnsettled = (string?)null,
        discounting = (string?)null,
        unavailableReason = (string?)null
    }, TradingBlotter.Json)!.AsObject();
}

internal static class GasPositions
{
    internal const string Type = "physical_gas";
    internal const string Measure = "gas_contractual_present_value";
    // A started-delivery trade (D360) reports unrealized plus realized unsettled under its own versioned code; older programs keep Measure.
    internal const string LifecycleMeasure = "gas_lifecycle_value_v1";
    internal const string LifecycleLabel = "Unrealized + realized unsettled";
    internal static async Task<ImmutableArray<GasPosition>> ReadComplete(NpgsqlConnection connection, PreviewManifest manifest,
     ImmutableArray<Guid> books, ImmutableArray<Guid> portfolios, CancellationToken ct, ImmutableHashSet<Guid>? trades = null)
    {
        try { return await Read(connection, manifest, books, portfolios, ct, trades: trades); }
        catch (MarketDataException error) when (error.Code == "position_facts")
        { throw new MarketDataException("risk_contract", "Every held gas position must have its exact visible retained valuation inputs."); }
    }
    internal static async Task<ImmutableArray<GasPosition>> Read(NpgsqlConnection connection, PreviewManifest manifest,
     ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds, CancellationToken ct, TradePositionSelection? position = null, Guid? trade = null, ImmutableHashSet<Guid>? trades = null)
    {
        var books = await BookScope.Read(connection, manifest.CatalogId, ct);
        BookScope.RequireSelection(bookIds, portfolioIds);
        // Resolve the temporal head before source-authority filtering. An inaccessible
        // latest revision must never resurrect an earlier authorized contract.
        var selectedTrades = trades ?? ((position?.TradeId ?? trade) is { } id ? ImmutableHashSet.Create(id) : null);
        var args = new object[] { manifest.CatalogId, bookIds.ToArray(), portfolioIds.ToArray() };
        var scope = await PreviewDatabase.Rows(connection, selectedTrades is null ?
         "SELECT value::text FROM jsonb_array_elements(security.gas_position_scope($1,$2::uuid[],$3::uuid[]))" :
         "SELECT value::text FROM jsonb_array_elements(security.gas_position_scope($1,$2::uuid[],$3::uuid[],$4::uuid[]))",
         selectedTrades is null ? args : [.. args, selectedTrades.ToArray()], ct);
        var selected = BookScope.Select(books, bookIds, portfolioIds).ToImmutableDictionary(b => b.Id("id"));
        if (selected.IsEmpty) return [];
        // Each gas revision and instrument row costs a row-security evaluation, so both are read once by key: a selected trade's
        // revisions (its head is still its latest visible one), and the scope's instruments, never every instrument per head.
        // A visible head whose instrument is outside the scope is kept and refused below, as an earlier revision of a moved trade.
        var heads = await PreviewDatabase.Rows(connection, """
   WITH latest AS(SELECT DISTINCT ON(trade_id) * FROM trading.gas_trade_revisions WHERE catalog_id=$1
    AND($3::uuid IS NULL OR trade_id=$3) AND($4::uuid[] IS NULL OR trade_id=ANY($4::uuid[])) ORDER BY trade_id,revision DESC),
   -- One row for each binding of the head revision: the head's booking facts, with the binding's own instrument and the
   -- quantity of the revision that booked it.
   heads AS(SELECT(jsonb_populate_record(NULL::trading.gas_trade_revisions,to_jsonb(h)||jsonb_build_object('instrument_id',b.instrument_id,'quantity',o.quantity))).*,
     o.revision binding_revision,b.ordinal binding_ordinal,b.coverage_from,b.coverage_to
    FROM latest h JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision)=(h.catalog_id,h.trade_id,h.revision)
    CROSS JOIN LATERAL(SELECT o.revision,o.quantity FROM trading.gas_trade_revisions o
     WHERE(o.catalog_id,o.trade_id,o.instrument_id)=(b.catalog_id,b.trade_id,b.instrument_id) AND o.revision<=h.revision ORDER BY o.revision DESC LIMIT 1)o),
   instruments AS MATERIALIZED(SELECT * FROM trading.gas_instruments WHERE catalog_id=$1 AND instrument_id=ANY($5::uuid[]))
   SELECT row_to_json(x)::text FROM(
    SELECT r.*,r.instrument_id binding_id,i.catalog_id IS NOT NULL instrument_in_scope,i.definition_revision_id,i.composition,i.gas_setup_id,i.quantity_basis,i.fixed_price,i.usage_fee,i.usage_tariff_code,i.usage_fee_direction,i.payment_at,
     tr.reference_number trade_reference,ir.reference_number instrument_reference,
     f.trade_date,f.booker_id,f.booker_name,f.booker_login,f.executed_at,f.implementation booking_implementation,f.label_captured_at,
     e.name legal_entity,p.name counterparty
    FROM heads r LEFT JOIN instruments i USING(catalog_id,instrument_id)
    JOIN trading.trade_references tr ON(tr.catalog_id,tr.trade_id)=(r.catalog_id,r.trade_id)
    JOIN trading.instrument_references ir ON(ir.catalog_id,ir.instrument_id)=(r.catalog_id,r.instrument_id)
    JOIN trading.booking_facts f ON(f.catalog_id,f.trade_id)=(r.catalog_id,r.trade_id)
    JOIN trading.legal_entities e ON(e.catalog_id,e.id,e.revision)=(r.catalog_id,r.legal_entity_id,r.legal_entity_revision)
    JOIN trading.counterparties p ON(p.catalog_id,p.id,p.revision)=(r.catalog_id,r.counterparty_id,r.counterparty_revision)
    WHERE r.book_id=ANY($2::uuid[]) ORDER BY tr.reference_number,r.binding_ordinal)x
   """, [manifest.CatalogId,selected.Keys.ToArray(),(position?.TradeId??trade) is {} tradeId?(object)tradeId:DBNull.Value,(object?)trades?.ToArray()??DBNull.Value,
    scope.Select(p=>p.Id("binding_id")).Distinct().ToArray()], ct);
        if (scope.Length != heads.Length || heads.Any(h => !h.GetProperty("instrument_in_scope").GetBoolean()) || !scope.Select(p => (p.Id("trade_id"), p.Id("binding_id"), p.Id("book_id"))).ToHashSet()
         .SetEquals(heads.Select(p => (p.Id("trade_id"), p.Id("instrument_id"), p.Id("book_id")))))
            throw new MarketDataException("position_facts", "Every held gas position requires its exact authorized temporal head and sources.");
        if (position is not null) { position.Require(heads); heads = [.. heads.Where(h => h.Id("binding_id") == position.BindingId)]; }
        if (heads.IsEmpty) return [];
        // Resolve only the held memberships once; reference joins must not repeat
        // their row-security checks for unrelated catalogue combinations.
        var physical = await PreviewDatabase.Rows(connection, """
   WITH members AS MATERIALIZED(
    SELECT i.catalog_id,i.instrument_id,i.definition_revision_id,i.assignment_code,0 slot,i.delivery_from,i.delivery_to
     FROM trading.gas_instruments i WHERE i.catalog_id=$1 AND i.instrument_id=ANY($2::uuid[]) AND NOT i.composition
    UNION ALL SELECT m.catalog_id,m.instrument_id,m.definition_revision_id,m.assignment_code,m.slot,m.delivery_from,m.delivery_to
     FROM trading.gas_component_terms m WHERE m.catalog_id=$1 AND m.instrument_id=ANY($2::uuid[]) AND m.role='physical'
   )
   SELECT row_to_json(x)::text FROM(
    SELECT m.*,a.reference_catalog_id,a.reference_revision_id,a.curve_code,a.pipeline_code,a.zone_code,a.point_code,a.product_code,c.name curve_name,
     pipeline.name pipeline_name,zone.name zone_name,point.name point_name,product.name product_name,
     q.quantity_code,q.currency_code,q.multiplier,n.commodity_code,co.name commodity_name,u.symbol unit,cu.display_code currency
    FROM members m
    JOIN market_data.gas_valuation_assignments a ON(a.catalog_id,a.revision_id,a.code)=(m.catalog_id,m.definition_revision_id,m.assignment_code)
    JOIN market_data.curves c ON(c.catalog_id,c.revision_id,c.code)=(a.catalog_id,a.revision_id,a.curve_code)
    JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(a.reference_catalog_id,a.reference_revision_id,c.quote_code)
    JOIN ref_data.quantity_specifications n ON(n.catalog_id,n.revision_id,n.code)=(q.catalog_id,q.revision_id,q.quantity_code)
    JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(n.catalog_id,n.revision_id,n.unit_code)
    JOIN ref_data.commodities co ON(co.catalog_id,co.revision_id,co.code)=(n.catalog_id,n.revision_id,n.commodity_code)
    JOIN ref_data.currencies cu ON(cu.catalog_id,cu.revision_id,cu.code)=(q.catalog_id,q.revision_id,q.currency_code)
    LEFT JOIN ref_data.locations pipeline ON(pipeline.catalog_id,pipeline.revision_id,pipeline.code)=(a.reference_catalog_id,a.reference_revision_id,a.pipeline_code)
    LEFT JOIN ref_data.locations zone ON(zone.catalog_id,zone.revision_id,zone.code)=(a.reference_catalog_id,a.reference_revision_id,a.zone_code)
    LEFT JOIN ref_data.locations point ON(point.catalog_id,point.revision_id,point.code)=(a.reference_catalog_id,a.reference_revision_id,a.point_code)
    LEFT JOIN ref_data.commodities product ON(product.catalog_id,product.revision_id,product.code)=(a.reference_catalog_id,a.reference_revision_id,a.product_code)
    ORDER BY m.instrument_id,m.slot)x
   """, [manifest.CatalogId, heads.Select(h => h.Id("instrument_id")).Distinct().ToArray()], ct);
        var byInstrument = physical.ToLookup(p => p.Id("instrument_id"));
        var result = ImmutableArray.CreateBuilder<GasPosition>();
        foreach (var head in heads)
        {
            var members = byInstrument[head.Id("instrument_id")].ToImmutableArray();
            if (members.IsEmpty || members.Select(m => (m.Id("reference_catalog_id"), m.Id("reference_revision_id"), m.Text("quantity_code"), m.Text("currency_code"))).Distinct().Count() != 1)
                throw new MarketDataException("position_facts", "The gas instrument requires its exact visible physical-side metadata and common native quote.");
            result.Add(new(head, selected[head.Id("book_id")], members));
        }
        foreach (var item in result) AsyncReadVisibility.Bundle(manifest with
        {
            RevisionId = item.Definition,
            ReferenceCatalogId = item.Reference.CatalogId,
            ReferenceRevisionId = item.Reference.RevisionId
        });
        return result.ToImmutable();
    }
}
