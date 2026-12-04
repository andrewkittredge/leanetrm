using System.Collections.Immutable;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Settlement;

// One retained revision of an agreement's settlement terms (P46). It governs delivery months from EffectiveMonth until a
// revision with a later effective month, or a higher revision for the same month, supersedes it. Clock is the exact published
// clock capture of a local-date due grouping.
public sealed record SettlementTermsRevision(Guid Id, string AgreementCode, int Revision, DateOnly EffectiveMonth, string Procedure,
    string DueGrouping, ReferenceKey? Clock, ImmutableArray<string> Products, string TaxTreatment);

public static class SettlementTermsPolicy
{
    public const string Scope = "agreement_delivery_month_v1";
    public const string Gross = "gross_each_payee_invoices_v1", NetWeIssue = "net_we_issue_v1", NetCounterpartyIssues = "net_counterparty_issues_v1";
    public const string DueInstant = "due_instant_v1", DueDateInZone = "due_date_in_zone_v1";
    public const string NoTaxLines = "no_tax_lines_v1";
    public const string PhysicalGas = "physical_gas";

    public const string Invoice = "invoice", NetStatement = "net_statement";

    public static bool Nets(string procedure) => procedure is NetWeIssue or NetCounterpartyIssues;

    // The document we issue under a procedure: our invoice of what we receive, our net statement, or none when the
    // counterparty issues the net statement.
    public static string? DocumentKind(string procedure) => procedure switch { Gross => Invoice, NetWeIssue => NetStatement, _ => null };

    // Revisions that agree on every field deciding a month's documents elect the same documents.
    public static bool SameElection(SettlementTermsRevision a, SettlementTermsRevision b) =>
        (a.Procedure, a.DueGrouping, a.Clock, a.TaxTreatment) == (b.Procedure, b.DueGrouping, b.Clock, b.TaxTreatment) && a.Products.SequenceEqual(b.Products);

    public static SettlementTermsRevision? Governing(IEnumerable<SettlementTermsRevision> revisions, string agreementCode, DateOnly month) =>
        revisions.Where(r => r.AgreementCode == agreementCode && r.EffectiveMonth <= month)
            .OrderByDescending(r => r.EffectiveMonth).ThenByDescending(r => r.Revision).FirstOrDefault();
}

// One daily determination on an issued gas trade document of the month, with the agreement its trade revision was admitted
// under (null when that revision has no admission).
public sealed record StatementLineFact(Guid TradeId, Guid BillId, int BillOrdinal, Guid DeterminationId, GasBillDirection Direction,
    DateTimeOffset DueAt, Money Amount, string? AgreementCode);
public sealed record UncoveredPayment(Guid TradeId, int CashSlot, string Code, string Reason);
// One gas trade with activity in the month: its latest visible revision's agreement, its monthly bill state and refusal, the
// determinations its issued documents carry, and the payments monthly bills do not cover.
public sealed record StatementTradeMonth(Guid TradeId, string? AgreementCode, string State, string? Refusal,
    ImmutableArray<StatementLineFact> Lines, ImmutableArray<UncoveredPayment> Uncovered);

public sealed record StatementException(Guid TradeId, string Code, string? Detail);
// DocumentNumber names the counterparty document covering the line's bill direction, if one does.
public sealed record StatementLine(Guid TradeId, Guid BillId, int BillOrdinal, GasBillDirection Direction, DateTimeOffset DueAt, string? DueGroup, Money Amount,
    string? DocumentNumber);
public sealed record StatementDueRow(ReferenceKey Currency, string DueGroup, Money Receive, Money Pay, Money? Net);
// A counterparty document of the month visible in the view, under the terms it was issued with, covering whole bill directions.
public sealed record DocumentCoverage(Guid BillId, GasBillDirection Direction);
public sealed record StatementDocument(Guid Id, string Number, string AgreementCode, ReferenceKey Currency, string Kind, int Ordinal,
    SettlementTermsRevision Terms, ImmutableArray<DocumentCoverage> Covered);
// The document of one currency to issue next: the original, or the adjustment following the latest document.
public sealed record NextDocument(ReferenceKey Currency, string Kind, int Ordinal, Guid? PreviousId, string? Refusal);
public sealed record StatementScope(string? AgreementCode, DateOnly Month, string State, string? Refusal, SettlementTermsRevision? Terms,
    ImmutableArray<StatementLine> Lines, ImmutableArray<StatementDueRow> DueRows, ImmutableArray<StatementException> Exceptions,
    ImmutableArray<UncoveredPayment> NotCovered, ImmutableArray<StatementDocument> Documents, ImmutableArray<NextDocument> Next);

// The settlement statements of one legal entity and counterparty for one delivery month, one per agreement, over the gas
// trade documents already issued. It creates no payable and rounds nothing: every amount is a sum of determinations the
// gas ledger already rounded. Pay amounts keep their negative sign, and a net appears only under a netting procedure.
public static class CounterpartyStatement
{
    public const string Ready = "ready", Incomplete = "incomplete", Refused = "refused", Documented = "documented", AdjustmentDue = "adjustment_due";
    static readonly string[] Precedence = ["agreement_unresolved", "bill_spans_agreements", "settlement_terms_required", "settlement_statement_later_document",
        "settlement_terms_changed_after_issue", "currency_revision_mismatch", "settlement_clock_coverage"];

    // dueGroup names a due instant's group under the governing terms, or null when their clock cannot place it. documents are
    // the month's counterparty documents the view sees; later names the agreements with a known document that takes effect
    // after the view's business time.
    public static ImmutableArray<StatementScope> Assess(DateOnly month, IEnumerable<StatementTradeMonth> trades,
        IEnumerable<SettlementTermsRevision> terms, Func<SettlementTermsRevision, DateTimeOffset, string?> dueGroup,
        IEnumerable<StatementDocument> documents, IReadOnlySet<string> later)
    {
        var all = trades.OrderBy(t => t.TradeId).ToImmutableArray();
        var revisions = terms.ToImmutableArray();
        // Only an admitted trade revision places a trade under an agreement; matching parties never do.
        var unresolved = all.Where(t => t.AgreementCode is null || t.Lines.Any(l => l.AgreementCode is null))
            .Select(t => new StatementException(t.TradeId, "agreement_unresolved", null)).ToImmutableArray();
        var spanning = all.Where(t => t.Lines.Any(l => l.AgreementCode != t.AgreementCode)).Select(t => t.TradeId).ToImmutableHashSet();
        var codes = all.Select(t => t.AgreementCode).Concat(all.SelectMany(t => t.Lines.Select(l => l.AgreementCode)))
            .OfType<string>().Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
        var issued = documents.ToImmutableArray();
        if (codes.IsEmpty)
            return unresolved.IsEmpty ? [] : [new(null, month, Refused, "agreement_unresolved", null, [], [], unresolved, [], [], [])];
        return [.. codes.Select(code => Scope(month, code, all, revisions, unresolved, spanning, dueGroup,
            [.. issued.Where(d => d.AgreementCode == code).OrderBy(d => d.Currency.Code, StringComparer.Ordinal).ThenBy(d => d.Ordinal)], later.Contains(code)))];
    }

    static StatementScope Scope(DateOnly month, string code, ImmutableArray<StatementTradeMonth> all, ImmutableArray<SettlementTermsRevision> revisions,
        ImmutableArray<StatementException> unresolved, ImmutableHashSet<Guid> spanning, Func<SettlementTermsRevision, DateTimeOffset, string?> dueGroup,
        ImmutableArray<StatementDocument> documents, bool later)
    {
        var members = all.Where(t => t.AgreementCode == code || t.Lines.Any(l => l.AgreementCode == code)).ToImmutableArray();
        var terms = SettlementTermsPolicy.Governing(revisions, code, month);
        if (terms is not null && !terms.Products.Contains(SettlementTermsPolicy.PhysicalGas)) terms = null;
        var exceptions = unresolved
            .Concat(members.Where(t => spanning.Contains(t.TradeId)).Select(t => new StatementException(t.TradeId, "bill_spans_agreements", null)))
            .Concat(members.Where(t => t.AgreementCode == code && t.State is not ("issued" or "adjustment_ready"))
                .Select(t => new StatementException(t.TradeId, "trade_bill_missing", t.Refusal ?? t.State)))
            .Concat(members.Where(t => t.AgreementCode == code && t.State == "adjustment_ready")
                .Select(t => new StatementException(t.TradeId, "trade_adjustment_pending", null)))
            .ToImmutableArray();

        var covering = documents.SelectMany(d => d.Covered.Select(c => (c, d.Number))).ToDictionary(x => x.c, x => x.Number);
        var lines = members.SelectMany(t => t.Lines.Where(l => l.AgreementCode == code))
            .GroupBy(l => (l.TradeId, l.BillId, l.BillOrdinal, l.Direction, l.DueAt, l.Amount.Currency))
            .Select(g => new StatementLine(g.Key.TradeId, g.Key.BillId, g.Key.BillOrdinal, g.Key.Direction, g.Key.DueAt,
                terms is null ? null : dueGroup(terms, g.Key.DueAt), g.Skip(1).Aggregate(g.First().Amount, (sum, l) => sum.Add(l.Amount)),
                covering.GetValueOrDefault(new DocumentCoverage(g.Key.BillId, g.Key.Direction))))
            .OrderBy(l => l.TradeId).ThenBy(l => l.BillOrdinal).ThenBy(l => l.Direction).ThenBy(l => l.DueAt).ToImmutableArray();
        var mismatched = lines.Select(l => l.Amount.Currency).Distinct().GroupBy(c => c.Code).Any(g => g.Count() > 1);
        var unplaced = terms is not null && lines.Any(l => l.DueGroup is null);

        var reasons = exceptions.Select(e => e.Code).ToHashSet();
        if (terms is null) reasons.Add("settlement_terms_required");
        // A view that precedes a known document cannot document the month, and a month's documents keep one election.
        if (later) reasons.Add("settlement_statement_later_document");
        if (terms is not null && documents.Any(d => !SettlementTermsPolicy.SameElection(d.Terms, terms))) reasons.Add("settlement_terms_changed_after_issue");
        if (mismatched) reasons.Add("currency_revision_mismatch");
        if (unplaced) reasons.Add("settlement_clock_coverage");
        var refusal = Precedence.FirstOrDefault(reasons.Contains);
        var dueRows = terms is null || mismatched || unplaced ? ImmutableArray<StatementDueRow>.Empty : DueRows(lines, SettlementTermsPolicy.Nets(terms.Procedure));
        var incomplete = exceptions.Any(e => e.Code == "trade_bill_missing");
        var next = refusal is not null || terms is null ? [] : Next(lines, documents, SettlementTermsPolicy.DocumentKind(terms.Procedure), incomplete);
        var state = refusal is not null ? Refused : incomplete ? Incomplete : documents.IsEmpty ? Ready : next.IsEmpty ? Documented : AdjustmentDue;
        return new(code, month, state, refusal, terms, lines, dueRows, exceptions,
            [.. members.Where(t => t.AgreementCode == code).SelectMany(t => t.Uncovered).OrderBy(p => p.TradeId).ThenBy(p => p.CashSlot)], documents, next);
    }

    // For each currency with a line our document would carry and no document covers yet: the original, which waits for every
    // trade's monthly bill, or the adjustment following the currency's latest document.
    static ImmutableArray<NextDocument> Next(ImmutableArray<StatementLine> lines, ImmutableArray<StatementDocument> documents, string? kind, bool incomplete) =>
        kind is null ? [] : [.. lines.Where(l => l.DocumentNumber is null && (kind == SettlementTermsPolicy.NetStatement || l.Direction == GasBillDirection.Receive))
            .Select(l => l.Amount.Currency).Distinct().OrderBy(c => c.Code, StringComparer.Ordinal).Select(currency =>
            {
                var previous = documents.Where(d => d.Currency == currency && d.Kind == kind).MaxBy(d => d.Ordinal);
                var ordinal = (previous?.Ordinal ?? 0) + 1;
                return new NextDocument(currency, kind, ordinal, previous?.Id, ordinal == 1 && incomplete ? "settlement_statement_incomplete" : null);
            })];

    // Lines that share a currency and due group: receive and pay totals, and their sum only where netting is elected.
    static ImmutableArray<StatementDueRow> DueRows(ImmutableArray<StatementLine> lines, bool nets) =>
        [.. lines.GroupBy(l => (l.Amount.Currency, l.DueGroup!)).OrderBy(g => g.Key.Currency.Code, StringComparer.Ordinal).ThenBy(g => g.Key.Item2, StringComparer.Ordinal)
            .Select(g =>
            {
                var zero = new Money(ExactDecimal.Parse("0"), g.Key.Currency);
                Money Total(GasBillDirection direction) => g.Where(l => l.Direction == direction).Aggregate(zero, (sum, l) => sum.Add(l.Amount));
                var receive = Total(GasBillDirection.Receive); var pay = Total(GasBillDirection.Pay);
                return new StatementDueRow(g.Key.Currency, g.Key.Item2, receive, pay, nets ? receive.Add(pay) : null);
            })];
}
