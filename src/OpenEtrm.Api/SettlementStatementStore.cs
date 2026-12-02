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

// Counterparty settlement statements (D512): for one delivery month, one statement per legal entity, counterparty and
// agreement over the gas trade documents already issued. The database supplies the trades, their admitted agreements and
// the terms; each trade's month is assessed exactly as its monthly bill read assesses it. Nothing is recorded.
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
        _ => "Check the statement selection."
    };
    static int Int(JsonElement row, string name) => int.Parse(row.Text(name), CultureInfo.InvariantCulture);
    static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, SettlementStatementReadRequest request, CancellationToken ct)
    {
        var month = DateWorkspace.Date(request.Month);
        if (month.Day != 1) throw Error("settlement_statement_input", "Name the delivery month by its first day.");
        var context = frame.ContextId ?? throw Error("settlement_statement_context", "Retain the certified statement context.");
        var catalog = database.Manifest.CatalogId;
        var data = await LifecycleNative.Read(c, "SELECT security.read_settlement_gas_trades($1,$2,$3,$4,$5::uuid,$6::uuid)::text", ct,
            catalog, context, frame.At, month, request.LegalEntityId is { } entity ? entity : DBNull.Value,
            request.CounterpartyId is { } party ? party : DBNull.Value);

        var terms = data.GetProperty("terms").EnumerateArray().Select(t => new SettlementTermsRevision(t.Id("id"), t.Text("agreement_code"), Int(t, "revision"),
            DateWorkspace.Date(t.Text("effective_month")), t.Text("procedure"), t.Text("due_grouping"),
            [.. t.GetProperty("products").EnumerateArray().Select(p => p.GetString()!)], t.Text("tax_treatment"))).ToImmutableArray();
        // Only the terms that govern this month group due instants, so only their clocks are read.
        var governing = terms.Select(t => t.AgreementCode).Distinct().Select(code => SettlementTermsPolicy.Governing(terms, code, month)?.Id)
            .OfType<Guid>().ToHashSet();
        var clocks = new Dictionary<Guid, MarketData.Power.PowerClock>();
        foreach (var t in data.GetProperty("terms").EnumerateArray().Where(t => t.OptionalText("clock_code") is not null && governing.Contains(t.Id("id"))))
            clocks[t.Id("id")] = await PublishedClocks.Read(c, new(new(t.Id("clock_catalog_id"), t.Id("clock_revision_id")), t.Text("clock_code")), ct);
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
            var documents = inputs.Documents.Where(b => DateWorkspace.Date(b.Text("month")) == month).ToArray();
            var active = inputs.Expected.Any(e => MonthOf(e.Day) == month) || documents.Length > 0 || inputs.LaterMonths.Contains(month)
                || inputs.Determinations.Any(d => MonthOf(DateWorkspace.Date(d.Text("day"))) == month);
            if (!active) continue;
            var (state, refusal, _) = GasBillStore.MonthState(inputs, month);
            var agreements = row.GetProperty("determinations").EnumerateArray().ToDictionary(d => d.Id("id"), d => d.OptionalText("agreement_code"));
            var determinations = inputs.Determinations.ToDictionary(d => d.Id("id"));
            var lines = documents.SelectMany(b => b.GetProperty("lines").EnumerateArray().Select(l =>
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

        Dictionary<Guid, JsonElement> Parties(string kind) => data.GetProperty("parties").GetProperty(kind).EnumerateArray().ToDictionary(p => p.Id("id"));
        var entities = Parties("entities"); var counterparties = Parties("counterparties");
        var agreementNames = data.GetProperty("agreements").EnumerateArray().ToDictionary(a => a.Text("code"), a => a.Text("name"));
        object Party(Dictionary<Guid, JsonElement> parties, Guid id) =>
            parties.TryGetValue(id, out var p) ? new { id, code = (string?)p.Text("code"), name = (string?)p.Text("name") } : new { id, code = (string?)null, name = (string?)null };
        var scopes = trades.GroupBy(t => (t.Entity, t.Party)).OrderBy(g => g.Key.Entity).ThenBy(g => g.Key.Party).SelectMany(g =>
            CounterpartyStatement.Assess(month, g.Select(t => t.Month), terms, DueGroup).Select(s => new
            {
                legalEntity = Party(entities, g.Key.Entity), counterparty = Party(counterparties, g.Key.Party),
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
                    amount = l.Amount.Amount.ToString(), currency = l.Amount.Currency.Code
                }),
                dueRows = s.DueRows.Select(d => new
                {
                    currency = d.Currency.Code, d.DueGroup, receive = d.Receive.Amount.ToString(), pay = d.Pay.Amount.ToString(), net = d.Net?.Amount.ToString()
                }),
                exceptions = s.Exceptions.Select(e => new { e.TradeId, e.Code, e.Detail }),
                notCovered = s.NotCovered.Select(p => new { p.TradeId, p.CashSlot, p.Code, p.Reason })
            })).ToArray();
        return new
        {
            month = Iso(month), scopePolicy = SettlementTermsPolicy.Scope, amountPolicy = GasMonthlyBill.AmountPolicy, scopes,
            scope = "commercial_statement_only"
        };
    }
}
