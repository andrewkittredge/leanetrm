using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Settlement;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettlementStatementReadRequest(FuturesReadRequest Context, string Month, Guid? LegalEntityId, Guid? CounterpartyId);

// One assessed statement with its parties.
internal sealed record PartyStatement(Guid LegalEntityId, Guid CounterpartyId, StatementScope Scope);

// Counterparty settlement statements (D515): for one delivery month, one statement per legal entity, counterparty and
// agreement over the gas trade documents already issued. The database supplies the trades, their admitted agreements, the
// terms and the counterparty documents (D523); each trade's month is assessed exactly as its monthly bill read assesses it.
// Nothing is recorded.
public sealed class SettlementStatementStore(PreviewDatabase database, GasBillStore bills)
{
    static MarketDataException Error(string code, string message) => new(code, message);
    internal static string Refusal(string code) => code switch
    {
        "settlement_terms_input" => "Supply the agreement, the first day of the effective delivery month, every policy and the expected terms revision.",
        "settlement_terms_product" => "Settlement terms cover physical gas only.",
        "settlement_terms_policy" => "Choose a supported procedure, due grouping, scope policy and tax treatment.",
        "settlement_terms_clock" => "Grouping due dates by local date needs one exact published clock; grouping by due instant takes none.",
        "settlement_terms_agreement" => "Choose the current revision of a visible agreement that covers physical gas.",
        "settlement_statement_input" => "Name the delivery month by its first day.",
        "settlement_statement_limit" => "More than 256 gas trades match. Choose a legal entity and counterparty.",
        "settlement_statement_incomplete" => "Every trade of the agreement needs its issued monthly bill before the original document is issued.",
        "settlement_statement_later_document" => "A document of this month takes effect after the selected business time. Select a business time at or after it.",
        "settlement_terms_required" => "Record settlement terms for physical gas that govern this month.",
        "settlement_terms_changed_after_issue" => "The governing terms change the election of documents already issued for this month. State that election again.",
        "agreement_unresolved" => "A trade of these parties was booked without an agreement admission.",
        "bill_spans_agreements" => "A trade's documented determinations resolve to another agreement than its latest revision.",
        "currency_revision_mismatch" => "One currency code appears under two reference revisions.",
        "settlement_clock_coverage" => "A date falls outside the captured coverage of the clock that groups or dates it.",
        "settlement_series_input" => "Supply a lower-case code, the legal entity, a prefix of capitals, digits, '/' or '-', a width of 1 to 12 and a first number that fits it.",
        "settlement_series_clock" => "Choose a sealed published clock capture you may read.",
        "settlement_series_entity" => "Choose a visible legal entity; a series numbers one legal entity's documents.",
        "settlement_series_conflict" => "A series with this code has another format. A changed format needs a new series code.",
        "settlement_series_exhausted" => "The series has no number left at its width. Create a new series.",
        "settlement_billing_details_input" => "Supply 1 to 6 address lines, a two-letter country code, an invoice contact, an optional tax registration and the expected revision.",
        "settlement_billing_details_party" => "Choose a visible legal entity or counterparty of that kind.",
        "settlement_billing_details_required" => "Both parties need billing details in force before a document is issued.",
        "settlement_document_input" => "Supply the working context, month, parties, agreement, currency and series of a statement.",
        "settlement_document_procedure" => "Under these terms the counterparty issues the month's document.",
        "settlement_document_empty" => "Every line of this currency that our document would carry is already on a document.",
        "settlement_document_date_out_of_order" => "The series already holds a document dated after this business time. Issue at a later business time.",
        "settlement_document_stale_preview" => "The statement or its inputs changed. Preview and review the current document.",
        "settlement_document_conflict" => "Another document follows the reviewed predecessor. Refresh the statement.",
        "settlement_document_limit" => "Too many documents match. Choose a legal entity and counterparty.",
        "settlement_document_integrity" => "The document would not conserve its bills, totals or digest. Nothing was issued.",
        _ => "Check the statement selection."
    };
    // The refusals the statement and document operations raise, and those that ask the caller to refresh and review again.
    internal static bool Owns(string code) => code.StartsWith("settlement_terms_", StringComparison.Ordinal) || code.StartsWith("settlement_statement_", StringComparison.Ordinal)
        || code.StartsWith("settlement_series_", StringComparison.Ordinal) || code.StartsWith("settlement_billing_details_", StringComparison.Ordinal)
        || code.StartsWith("settlement_document_", StringComparison.Ordinal)
        || code is "agreement_unresolved" or "bill_spans_agreements" or "currency_revision_mismatch" or "settlement_clock_coverage";
    internal static bool Conflict(string code) => code is "settlement_series_conflict" or "settlement_document_conflict" or "settlement_document_stale_preview";
    static int Int(JsonElement row, string name) => int.Parse(row.Text(name), CultureInfo.InvariantCulture);
    static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);
    internal static object Currency(ReferenceKey key) => new { catalogId = key.Revision.CatalogId, revisionId = key.Revision.RevisionId, code = key.Code };

    internal static DateOnly Month(string month)
    {
        var day = DateWorkspace.Date(month);
        return day.Day == 1 ? day : throw Error("settlement_statement_input", "Name the delivery month by its first day.");
    }

    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, SettlementStatementReadRequest request, CancellationToken ct)
    {
        var month = Month(request.Month);
        var (scopes, data, documents) = await Assess(c, frame, month, request.LegalEntityId, request.CounterpartyId, ct);
        // Issuing is offered only on working data, to a reader who may issue, for a document the statement can name.
        var mayIssue = request.Context is { KnowledgeMode: "current", ContextId: null } && await PreviewDatabase.HasPermission(c, "IssueSettlementDocuments", ct);
        Dictionary<Guid, JsonElement> Parties(string kind) => data.GetProperty("parties").GetProperty(kind).EnumerateArray().ToDictionary(p => p.Id("id"));
        var entities = Parties("entities"); var counterparties = Parties("counterparties");
        var agreementNames = data.GetProperty("agreements").EnumerateArray().ToDictionary(a => a.Text("code"), a => a.Text("name"));
        var issued = documents.ToDictionary(d => d.Id("id"));
        object Party(Dictionary<Guid, JsonElement> parties, Guid id) =>
            parties.TryGetValue(id, out var p) ? new { id, code = (string?)p.Text("code"), name = (string?)p.Text("name") } : new { id, code = (string?)null, name = (string?)null };
        return new
        {
            month = Iso(month), scopePolicy = SettlementTermsPolicy.Scope, amountPolicy = GasMonthlyBill.AmountPolicy, scope = "commercial_statement_only",
            scopes = scopes.Select(x =>
            {
                var s = x.Scope;
                return new
                {
                    legalEntity = Party(entities, x.LegalEntityId), counterparty = Party(counterparties, x.CounterpartyId),
                    agreement = s.AgreementCode is null ? null : new { code = s.AgreementCode, name = agreementNames.GetValueOrDefault(s.AgreementCode) },
                    state = s.State, refusal = s.Refusal,
                    terms = s.Terms is not { } r ? null : new
                    {
                        r.Id, r.Revision, effectiveMonth = Iso(r.EffectiveMonth), r.Procedure, r.DueGrouping, r.Products, r.TaxTreatment,
                        nets = SettlementTermsPolicy.Nets(r.Procedure)
                    },
                    lines = s.Lines.Select(l => new
                    {
                        l.TradeId, l.BillId, l.BillOrdinal, direction = l.Direction == GasBillDirection.Receive ? "receive" : "pay", l.DueAt, l.DueGroup,
                        amount = l.Amount.Amount.ToString(), currency = l.Amount.Currency.Code, l.DocumentNumber
                    }),
                    dueRows = s.DueRows.Select(d => new
                    {
                        currency = d.Currency.Code, d.DueGroup, receive = d.Receive.Amount.ToString(), pay = d.Pay.Amount.ToString(), net = d.Net?.Amount.ToString()
                    }),
                    exceptions = s.Exceptions.Select(e => new { e.TradeId, e.Code, e.Detail }),
                    notCovered = s.NotCovered.Select(p => new { p.TradeId, p.CashSlot, p.Code, p.Reason }),
                    documents = s.Documents.Select(d => Summary(issued[d.Id])),
                    next = s.Next.Select(n => new { currency = Currency(n.Currency), n.Kind, n.Ordinal, n.PreviousId, n.Refusal }),
                    canIssue = mayIssue && s.Next.Any(n => n.Refusal is null)
                };
            }).ToArray()
        };
    }

    static object Summary(JsonElement d) => new
    {
        id = d.Id("id"), number = d.Text("number"), kind = d.Text("kind"), label = d.Text("label"), ordinal = Int(d, "ordinal"), previousId = d.OptionalId("previousId"),
        currency = d.GetProperty("currency").Text("code"), documentDate = d.Text("documentDate"), issuedAfterDue = d.GetProperty("issuedAfterDue").GetBoolean(),
        totals = d.GetProperty("totals")
    };

    // The month's statements of the selected parties, with the inputs they were assessed from and the documents the view sees.
    internal async Task<(ImmutableArray<PartyStatement> Scopes, JsonElement Data, ImmutableArray<JsonElement> Documents)> Assess(NpgsqlConnection c,
        InputFrame frame, DateOnly month, Guid? entity, Guid? party, CancellationToken ct)
    {
        var context = frame.ContextId ?? throw Error("settlement_statement_context", "Retain the certified statement context.");
        var catalog = database.Manifest.CatalogId;
        object Optional(Guid? id) => id is { } value ? value : DBNull.Value;
        var data = await LifecycleNative.Read(c, "SELECT security.read_settlement_gas_trades($1,$2,$3,$4,$5::uuid,$6::uuid)::text", ct,
            catalog, context, frame.At, month, Optional(entity), Optional(party));
        var known = await LifecycleNative.Read(c, "SELECT security.read_counterparty_documents($1,$2,$3,$4,$5::uuid,$6::uuid)::text", ct,
            catalog, context, frame.At, month, Optional(entity), Optional(party));

        var terms = data.GetProperty("terms").EnumerateArray().Select(t => new SettlementTermsRevision(t.Id("id"), t.Text("agreement_code"), Int(t, "revision"),
            DateWorkspace.Date(t.Text("effective_month")), t.Text("procedure"), t.Text("due_grouping"),
            t.OptionalText("clock_code") is { } clock ? new ReferenceKey(new(t.Id("clock_catalog_id"), t.Id("clock_revision_id")), clock) : null,
            [.. t.GetProperty("products").EnumerateArray().Select(p => p.GetString()!)], t.Text("tax_treatment"))).ToImmutableArray();
        // Only the terms that govern this month group due instants, so only their clocks are read.
        var governing = terms.Select(t => t.AgreementCode).Distinct().Select(code => SettlementTermsPolicy.Governing(terms, code, month)?.Id)
            .OfType<Guid>().ToHashSet();
        var clocks = new Dictionary<Guid, MarketData.Power.PowerClock>();
        foreach (var t in terms.Where(t => t.Clock is not null && governing.Contains(t.Id)))
            clocks[t.Id] = await PublishedClocks.Read(c, t.Clock!.Value, ct);
        string? DueGroup(SettlementTermsRevision revision, DateTimeOffset due)
        {
            switch (revision.DueGrouping)
            {
                case SettlementTermsPolicy.DueInstant: return due.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
                case SettlementTermsPolicy.DueDateInZone:
                    // A due instant outside the clock's captured coverage refuses its own statement, not the whole read.
                    try { return Iso(DateOnly.FromDateTime(clocks[revision.Id].LocalAt(due).DateTime)); }
                    catch (MarketDataException error) when (error.Code == "clock_rule") { return null; }
                default: throw Error("settlement_terms_policy", "The terms name an unsupported due grouping.");
            }
        }

        var trades = new List<(Guid Entity, Guid Party, StatementTradeMonth Month)>();
        foreach (var row in data.GetProperty("trades").EnumerateArray())
        {
            var trade = row.Id("trade_id");
            var inputs = await bills.Load(c, trade, context, frame.At, ct);
            var monthBills = inputs.Documents.Where(b => DateWorkspace.Date(b.Text("month")) == month).ToArray();
            var active = inputs.Expected.Any(e => MonthOf(e.Day) == month) || monthBills.Length > 0 || inputs.LaterMonths.Contains(month)
                || inputs.Determinations.Any(d => MonthOf(DateWorkspace.Date(d.Text("day"))) == month);
            if (!active) continue;
            var (state, refusal, _) = GasBillStore.MonthState(inputs, month);
            var agreements = row.GetProperty("determinations").EnumerateArray().ToDictionary(d => d.Id("id"), d => d.OptionalText("agreement_code"));
            var determinations = inputs.Determinations.ToDictionary(d => d.Id("id"));
            var lines = monthBills.SelectMany(b => b.GetProperty("lines").EnumerateArray().Select(l =>
            {
                var d = determinations[l.Id("determination_id")];
                return new StatementLineFact(trade, b.Id("id"), Int(b, "ordinal"), d.Id("id"), Int(d, "direction") == 1 ? GasBillDirection.Receive : GasBillDirection.Pay,
                    d.GetProperty("due_at").GetDateTimeOffset(),
                    new Money(ExactDecimal.Parse(l.Text("amount")), new(new(d.Id("reference_catalog_id"), d.Id("reference_revision_id")), d.Text("currency_code"))),
                    agreements.TryGetValue(d.Id("id"), out var code) ? code : throw Error("settlement_statement_input", "A documented determination is outside the statement month."));
            }));
            var uncovered = inputs.Payments.Where(p => p.OptionalText("reason") is not null)
                .Select(p => new UncoveredPayment(trade, Int(p, "slot"), p.Text("code"), p.Text("reason")));
            trades.Add((row.Id("legal_entity_id"), row.Id("counterparty_id"),
                new(trade, row.OptionalText("agreement_code"), state, refusal, [.. lines], [.. uncovered])));
        }

        var documents = known.GetProperty("documents").EnumerateArray().ToImmutableArray();
        var later = known.GetProperty("later").EnumerateArray().Select(code => code.GetString()!).ToImmutableHashSet();
        var scopes = trades.GroupBy(t => (t.Entity, t.Party)).OrderBy(g => g.Key.Entity).ThenBy(g => g.Key.Party).SelectMany(g =>
            CounterpartyStatement.Assess(month, g.Select(t => t.Month), terms, DueGroup,
                documents.Where(d => d.GetProperty("legalEntity").Id("id") == g.Key.Entity && d.GetProperty("counterparty").Id("id") == g.Key.Party).Select(Document), later)
            .Select(s => new PartyStatement(g.Key.Entity, g.Key.Party, s))).ToImmutableArray();
        return (scopes, data, documents);
    }

    // An issued document as the statement assesses it: its scope, the terms it was issued under and the bill directions it covers.
    static StatementDocument Document(JsonElement d)
    {
        static ReferenceKey Key(JsonElement k) => new(new(k.Id("catalogId"), k.Id("revisionId")), k.Text("code"));
        var t = d.GetProperty("terms");
        var terms = new SettlementTermsRevision(t.Id("id"), d.GetProperty("agreement").Text("code"), Int(t, "revision"), DateWorkspace.Date(t.Text("effectiveMonth")),
            t.Text("procedure"), t.Text("dueGrouping"), t.GetProperty("clock").ValueKind == JsonValueKind.Object ? Key(t.GetProperty("clock")) : null,
            [.. t.GetProperty("products").EnumerateArray().Select(p => p.GetString()!)], t.Text("taxTreatment"));
        return new(d.Id("id"), d.Text("number"), d.GetProperty("agreement").Text("code"), Key(d.GetProperty("currency")), d.Text("kind"), Int(d, "ordinal"), terms,
            [.. d.GetProperty("lines").EnumerateArray().Select(l => new DocumentCoverage(l.Id("billId"),
                l.Text("direction") == "receive" ? GasBillDirection.Receive : GasBillDirection.Pay)).Distinct()]);
    }
}
