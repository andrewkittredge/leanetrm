using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal sealed record GasOwnedMarket(PreviewData Data, InputFrame Frame, MarketSnapshot Snapshot);
internal sealed record GasOwnedPosition(AccountingPositionKey Position, Guid AccountId, PartyKey LegalOwner, string Kind, string SettlementMode,
    int Revision, int PublicationOrder, DateTimeOffset EffectiveAt, Guid EvidenceId, Instrument Instrument, Quantity Quantity)
{
    internal Guid DefinitionRevisionId { get; init; }
    internal int MarkRevision { get; init; }
    internal int MarkPublicationOrder { get; init; }
    internal string AccountCode { get; init; } = ""; internal string SourceReference { get; init; } = "";
}
internal sealed record GasOwnedCashPosition(AccountingPositionKey Position, Guid AccountId, Guid? LoanId, TimedCashPayment Instrument,
    Quantity Quantity, RecordedCashValuation State)
{
    internal Guid DefinitionRevisionId { get; init; }
    internal int PublicationOrder { get; init; }
    internal GasPrincipalCarrying? PrincipalCarrying { get; init; }
    internal string AccountCode { get; init; } = ""; internal string SourceReference { get; init; } = "";
}
internal sealed record GasPrincipalCarrying(Guid ProfileId, int ProfileRevision, Guid TermsId, Guid PositionId, Guid AccountId,
    CurveRequest Mark, ReferenceKey Currency, DateTimeOffset DueAt, GasHoldingCarrying Carrying, int PublicationOrder, DateTimeOffset KnownAt);
internal sealed record GasOwnedPortfolioRead(Guid ContextId, DateTimeOffset At, DateTimeOffset KnownAt,
    ImmutableArray<GasOwnedPosition> Positions, ImmutableArray<GasOwnedCashPosition> Fees,
    ImmutableDictionary<Guid, GasOwnedMarket> Markets, ImmutableDictionary<MeasureBinding, BindingAccountingFacts> AccountingFacts)
{ internal ImmutableArray<GasOwnedCashPosition> Principal { get; init; } = []; internal string? PrincipalCarryingImplementation { get; init; } }

// Inventory is captured by its independent owner/book, never by whether a
// source purchase or loan trade remains in the requested trade population.
internal static class GasOwnedHoldings
{
    internal static async Task<GasOwnedPortfolioRead> Read(NpgsqlConnection connection, PreviewDatabase database,
        InputFrame frame, MarketSnapshot snapshot, ImmutableArray<Guid> bookIds, CancellationToken ct,
        ImmutableArray<(PreviewData Data, InputFrame Frame)> supplied = default, bool requirePinnedSources = false, GasOwnedValuationPolicy? policy = null)
    {
        if (frame.ContextId is not { } context || snapshot.Knowledge?.ContextId != context || snapshot.ValuationAt != frame.At || bookIds.IsDefault)
            throw Error("Select exact certified gas-owned holdings, an explicit book scope and their source frame.");
        var catalog = database.Manifest.CatalogId;
        policy?.Validate(); var savedPrincipal = policy?.PrincipalCarrying == GasOwnedValuationPolicy.SavedPrincipal;
        await using var command = ScheduleStore.Command(connection, savedPrincipal ?
            "SELECT security.read_gas_owned_profile_holdings($1,$2,$3,$4::uuid[])::text" :
            "SELECT security.read_gas_owned_holdings($1,$2,$3,$4::uuid[])::text", catalog, context, frame.At, bookIds.ToArray());
        var envelope = JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
        if (envelope.Id("contextId") != context || envelope.Instant("knownAt") != snapshot.Knowledge.KnownAt || envelope.Instant("asOf") != frame.At ||
            DateWorkspace.Date(envelope.Text("effectiveOn")) != frame.BusinessDate)
            throw Error("The gas-owned read must retain the exact business and knowledge coordinates.");
        var admission = new GasOwnedSourceReadAdmission(catalog, context, frame.At, envelope.Instant("authorityUntil"));
        database.RegisterCommitAdmission(connection, admission);
        if (savedPrincipal && envelope.OptionalText("principalCarryingImplementation") != GasOwnedValuationPolicy.SavedPrincipal)
            throw Error("The principal source must attest its exact selected saved-profile carrying projection.");
        GasOwnedAppliedSources.RequireClear(await GasOwnedAppliedSources.Read(connection, database, frame, snapshot, bookIds, ct), frame.At);
        // Retained workers already supply their admitted source matrix.
        var available = supplied;
        if (available.IsDefault) available = [(await MarketInputSelection.Root(database, connection, frame, ct), frame)];
        var markets = ImmutableDictionary.CreateBuilder<Guid, GasOwnedMarket>();
        foreach (var group in envelope.GetProperty("positions").EnumerateArray().Concat(envelope.GetProperty("fees").EnumerateArray()).Concat(envelope.GetProperty("deliveryCash").EnumerateArray()).GroupBy(r => r.Id("definition_revision_id")))
        {
            var sources = group.Select(r => new CatalogueSource(group.Key, r.Id("reference_catalog_id"), r.Id("reference_revision_id"))).Distinct().ToArray();
            if (sources.Length != 1) throw Error("Each owned gas source requires one exact definition and reference bundle.");
            var source = await MarketInputSelection.Resolve(database, connection, frame, sources[0], available, requirePinnedSources, ct);
            markets.Add(group.Key, new(source.Data, source.Frame, source.Data.Snapshot(source.Frame).WithKnowledge(context, snapshot.Knowledge.KnownAt)));
        }
        var positions = ImmutableArray.CreateBuilder<GasOwnedPosition>();
        var fees = ImmutableArray.CreateBuilder<GasOwnedCashPosition>();
        var principal = ImmutableArray.CreateBuilder<GasOwnedCashPosition>();
        var accounting = ImmutableDictionary.CreateBuilder<MeasureBinding, BindingAccountingFacts>();
        foreach (var row in envelope.GetProperty("positions").EnumerateArray())
        {
            if (row.GetProperty("requires_reconciliation").GetBoolean())
                throw new MarketDataException("gas_owned_reconciliation", "Accepted gas ownership references corrected source evidence. Reconcile it before a complete valuation.");
            if (row.GetProperty("requires_cashout_determination").GetBoolean())
                throw new MarketDataException("gas_owned_cashout_required", "Determine the operator cashout from its selected final source before valuing the remaining claim.");
            var reference = new ReferenceRevision(row.Id("reference_catalog_id"), row.Id("reference_revision_id"));
            var revision = new DefinitionRevision(catalog, row.Id("definition_revision_id"));
            var position = new AccountingPositionKey(new AccountingOwnerKey(AccountingOwnerKind.NativeHolding, row.Id("id")), row.Id("id"), row.Id("book_id"));
            var due = row.OptionalText("due_at") is { } dueText ? TradingInstant.Parse(dueText, "gas_holding_terms") : (DateTimeOffset?)null;
            var markRevision = row.GetProperty("mark_revision").GetInt32();
            var mark = new CurveRequest(new(revision, row.Text("mark_curve_code")), new(revision, row.Id("mark_contract_id")));
            var instrumentId = GasCommodityHoldingInstrument.SelectedNativeMarkIdentity(row.Id("id"), mark, markRevision);
            Instrument instrument = row.Text("kind") == "delivery_obligation" ? await FuturesPhysicalDeliveryStore.ReadForPosition(connection, database, frame, row, ct) : new GasCommodityHoldingInstrument(instrumentId, mark,
                new(reference, row.Text("quantity_code")), new(reference, row.Text("currency_code")), due, row.Text("carrying") switch
                {
                    "nominal_mark_v1" => GasHoldingCarrying.Nominal,
                    "currency_curve_v1" => GasHoldingCarrying.CurrencyCurve,
                    _ => throw Error("Unknown gas carrying convention.")
                });
            if (markets[revision.RevisionId].Data.ReferenceRevision != reference) throw Error("Gas holdings require their exact mark-reference revision.");
            positions.Add(new(position, row.Id("account_id"), new(catalog, row.Id("legal_entity_id"), Integer(row, "legal_entity_revision")), row.Text("kind"), row.Text("settlement_mode"),
                Integer(row, "financial_revision"), Integer(row, "publication_order"), row.Instant("effective_at"), row.Id("evidence_id"), instrument, new(row.Number("remaining_quantity"), instrument.UnitQuantity.Specification))
            {
                DefinitionRevisionId = revision.RevisionId,
                MarkRevision = markRevision,
                AccountCode = row.Text("account_code"),
                SourceReference = BusinessReference(row),
                MarkPublicationOrder = markRevision == 0 ? Integer(row, "publication_order") : Integer(row, "mark_publication_order")
            });
            // This quantity ledger alone cannot attest purchase cash or capital
            // transfers. The actual P&L adapter must require the native source
            // handoff ledger rather than treating missing coverage as no cash.
        }
        foreach (var entry in envelope.GetProperty("fees").EnumerateArray().Select(row => (Row: row, Principal: false))
            .Concat(envelope.GetProperty("deliveryCash").EnumerateArray().Select(row => (Row: row, Principal: true))))
        {
            var row = entry.Row;
            var reference = new ReferenceRevision(row.Id("reference_catalog_id"), row.Id("reference_revision_id"));
            var instrument = new TimedCashPayment(new(reference, row.Text("currency_code")), row.Instant("due_at"));
            var position = new AccountingPositionKey(new AccountingOwnerKey(AccountingOwnerKind.NativeHolding, row.Id("position_id")), row.Id("id"), row.Id("book_id"));
            var quantity = new Quantity(row.Number("amount"), instrument.Currency);
            var flows = envelope.GetProperty(entry.Principal ? "deliveryPayments" : "payments").EnumerateArray().Where(p => p.Id(entry.Principal ? "cash_id" : "fee_id") == row.Id("id")).Select(p =>
                new AccountingFlow(p.Id("allocation_id"), Integer(p, "revision"), position, p.Instant("paid_at"), p.Instant("known_at"),
                    ExactMoney.Parse(p.Text("amount"), instrument.Currency), AccountingFlowKind.EconomicCash)).ToImmutableArray();
            if (flows.Any(f => f.EffectiveAt < row.Instant("effective_at")))
                throw new MarketDataException("gas_owned_payment_origin", "A payment before this owned cash obligation existed requires a separately qualified advance asset.");
            var state = new RecordedCashValuation(position, instrument, quantity, flows, RecordedCashValuation.Policy, context, snapshot.Knowledge.KnownAt);
            (entry.Principal ? principal : fees).Add(new(position, row.Id("account_id"), entry.Principal ? null : row.OptionalId("loan_id"), instrument, quantity, state)
            {
                DefinitionRevisionId = row.Id("definition_revision_id"),
                PublicationOrder = Integer(row, "publication_order"),
                PrincipalCarrying = entry.Principal && savedPrincipal ? Principal(row) : null,
                AccountCode = row.Text("account_code"),
                SourceReference = BusinessReference(row)
            });
            accounting.Add(new(position.Owner, position.BindingId), new(position, context, snapshot.Knowledge.KnownAt, flows));
        }
        await admission.RequireCommit(connection, ct);
        return new(context, frame.At, snapshot.Knowledge.KnownAt, positions.ToImmutable(), fees.ToImmutable(), markets.ToImmutable(), accounting.ToImmutable())
        { Principal = principal.ToImmutable(), PrincipalCarryingImplementation = savedPrincipal ? GasOwnedValuationPolicy.SavedPrincipal : null };
        GasPrincipalCarrying Principal(JsonElement row)
        {
            var p = row.GetProperty("principalCarrying"); var reference = new ReferenceRevision(p.Id("referenceCatalogId"), p.Id("referenceRevisionId"));
            var definition = new DefinitionRevision(catalog, p.Id("definitionRevisionId")); var known = p.Instant("knownAt");
            var carrying = p.Text("carrying") switch
            {
                "nominal_mark_v1" => GasHoldingCarrying.Nominal,
                "currency_curve_v1" => GasHoldingCarrying.CurrencyCurve,
                _ => throw Error("Select an explicit supported saved principal carrying law.")
            };
            if (p.Text("implementation") != GasOwnedValuationPolicy.SavedPrincipal || p.Id("profileId") == Guid.Empty || Integer(p, "profileRevision") < 1 ||
                p.Id("termsId") == Guid.Empty || p.Id("positionId") != row.Id("position_id") || p.Id("accountId") != row.Id("account_id") ||
                definition.RevisionId != row.Id("definition_revision_id") || p.Id("markContractId") == Guid.Empty || string.IsNullOrWhiteSpace(p.Text("markCurve")) ||
                reference != new ReferenceRevision(row.Id("reference_catalog_id"), row.Id("reference_revision_id")) || p.Text("currency") != row.Text("currency_code") ||
                p.Instant("dueAt") != row.Instant("due_at") || Integer(p, "publicationOrder") < 1 || known > snapshot.Knowledge.KnownAt)
                throw Error("Retain the exact native principal, immutable saved profile and original certified knowledge cutoff.");
            return new(p.Id("profileId"), Integer(p, "profileRevision"), p.Id("termsId"), p.Id("positionId"), p.Id("accountId"),
                new(new(definition, p.Text("markCurve")), new(definition, p.Id("markContractId"))), new(reference, p.Text("currency")), p.Instant("dueAt"), carrying, Integer(p, "publicationOrder"), known);
        }
    }
    private static int Integer(JsonElement row, string field) => int.Parse(row.Text(field), CultureInfo.InvariantCulture);
    private static string BusinessReference(JsonElement row) => row.OptionalText("origin_trade_reference") is { } reference ?
        TradingReference.Trade(int.Parse(reference, CultureInfo.InvariantCulture)) : row.Text("source_reference");
    private static MarketDataException Error(string message) => new("gas_owned_context", message);
}
