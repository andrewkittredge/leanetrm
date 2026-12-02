using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Settlement;
using OpenEtrm.Shared.Numerics;

// The worked example of the counterparty statement design (P46), with every total summed by hand.
internal static class CounterpartyStatementChecks
{
    static readonly ReferenceKey Usd = new(new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), Guid.Parse("00000000-0000-0000-0000-0000000000b1")), "USD");
    static readonly DateOnly November = new(2026, 11, 1);
    static readonly DateTimeOffset December25 = new(2026, 12, 25, 17, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset January15 = new(2027, 1, 15, 17, 0, 0, TimeSpan.Zero);
    const string Code = "SYN-GAS-01";

    internal static void Run()
    {
        Governing();
        WorkedExample();
        DueGrouping();
        Refusals();
        Console.WriteLine("PASS counterparty statements: governing terms, worked example, due grouping and refusals");
    }

    static Money M(string value, ReferenceKey? currency = null) => new(ExactDecimal.Parse(value), currency ?? Usd);

    static SettlementTermsRevision Terms(string procedure, int revision = 1, DateOnly? from = null, string grouping = SettlementTermsPolicy.DueInstant,
        string[]? products = null) =>
        new(Guid.NewGuid(), Code, revision, from ?? new DateOnly(2026, 1, 1), procedure, grouping, [.. products ?? [SettlementTermsPolicy.PhysicalGas]], SettlementTermsPolicy.NoTaxLines);

    // One issued trade document of the month: every day's rounded determination, all in one direction and due instant.
    static ImmutableArray<StatementLineFact> Days(Guid trade, Guid bill, int ordinal, GasBillDirection direction, string daily, int days, DateTimeOffset due, string? code = Code,
        ReferenceKey? currency = null) =>
        [.. Enumerable.Range(0, days).Select(_ => new StatementLineFact(trade, bill, ordinal, Guid.NewGuid(), direction, due, M(daily, currency), code))];

    static StatementTradeMonth Issued(Guid trade, params ImmutableArray<StatementLineFact>[] lines) =>
        new(trade, Code, "issued", null, [.. lines.SelectMany(l => l)], []);

    static string? DueGroup(SettlementTermsRevision terms, DateTimeOffset due) =>
        terms.DueGrouping == SettlementTermsPolicy.DueInstant ? due.UtcDateTime.ToString("O") : due.ToOffset(TimeSpan.FromHours(-6)).ToString("yyyy-MM-dd");

    static StatementScope Only(IEnumerable<StatementTradeMonth> trades, params SettlementTermsRevision[] terms)
    {
        var scopes = CounterpartyStatement.Assess(November, trades, terms, DueGroup);
        Equal(scopes.Length.ToString(), "1");
        return scopes[0];
    }

    static string Rows(StatementScope scope) => string.Join(";", scope.DueRows.Select(r =>
        $"{r.DueGroup}|{r.Receive.Amount}|{r.Pay.Amount}|{(r.Net is null ? "-" : r.Net.Amount.ToString())}"));

    static void Governing()
    {
        var first = Terms(SettlementTermsPolicy.Gross, 1, new DateOnly(2026, 1, 1));
        var december = Terms(SettlementTermsPolicy.NetWeIssue, 2, new DateOnly(2026, 12, 1));
        var restated = Terms(SettlementTermsPolicy.Gross, 3, new DateOnly(2026, 12, 1));
        Equal(SettlementTermsPolicy.Governing([december, first], Code, November)!.Revision.ToString(), "1");
        Equal(SettlementTermsPolicy.Governing([december, first], Code, new DateOnly(2026, 12, 1))!.Revision.ToString(), "2");
        // A later revision for the same month supersedes the earlier one, in whatever order the revisions arrive.
        Equal(SettlementTermsPolicy.Governing([december, restated, first], Code, new DateOnly(2026, 12, 1))!.Revision.ToString(), "3");
        Equal(SettlementTermsPolicy.Governing([restated, december, first], Code, new DateOnly(2026, 12, 1))!.Revision.ToString(), "3");
        if (SettlementTermsPolicy.Governing([december], Code, November) is not null) throw new Exception("No terms govern a month before their first.");
        if (SettlementTermsPolicy.Governing([first], "OTHER", November) is not null) throw new Exception("Terms belong to their own agreement.");
    }

    static void WorkedExample()
    {
        Guid t1 = Guid.NewGuid(), t2 = Guid.NewGuid(), t3 = Guid.NewGuid(), t4 = Guid.NewGuid();
        Guid b1 = Guid.NewGuid(), b2 = Guid.NewGuid(), b3 = Guid.NewGuid(), b4 = Guid.NewGuid(), note = Guid.NewGuid();
        StatementTradeMonth[] trades =
        [
            Issued(t1, Days(t1, b1, 1, GasBillDirection.Receive, "30000.00", 30, December25)),
            Issued(t2, Days(t2, b2, 1, GasBillDirection.Pay, "-14750.00", 30, December25)),
            Issued(t3, Days(t3, b3, 1, GasBillDirection.Receive, "6210.00", 30, December25), Days(t3, b3, 1, GasBillDirection.Pay, "-40.00", 30, December25)),
        ];

        var gross = Only(trades, Terms(SettlementTermsPolicy.Gross));
        Equal(gross.State, "ready");
        Equal(gross.Refusal ?? "-", "-");
        Equal(Rows(gross), "2026-12-25T17:00:00.0000000Z|1086300|-443700|-");
        // One line for each trade document, direction and due group, summing its days.
        Equal(string.Join(",", gross.Lines.Select(l => $"{l.Direction}:{l.Amount.Amount}").Order()),
            "Pay:-1200,Pay:-442500,Receive:186300,Receive:900000");

        var net = Only(trades, Terms(SettlementTermsPolicy.NetWeIssue));
        Equal(Rows(net), "2026-12-25T17:00:00.0000000Z|1086300|-443700|642600");

        // The correction of T1's 14 November restates 30,000.00 as 29,400.00 and is carried by T1's adjustment note.
        var adjusted = trades.ToList();
        adjusted[0] = adjusted[0] with { Lines = [.. adjusted[0].Lines, .. Days(t1, note, 2, GasBillDirection.Receive, "-600.00", 1, January15)] };
        var corrected = Only(adjusted, Terms(SettlementTermsPolicy.NetWeIssue));
        Equal(Rows(corrected), "2026-12-25T17:00:00.0000000Z|1086300|-443700|642600;2027-01-15T17:00:00.0000000Z|-600|0|-600");

        // Daily rounding stands: thirty days of 3,003.50 are 90,105.00, never a month rounded once to 90,105.02.
        var t4Month = Only([Issued(t4, Days(t4, b4, 1, GasBillDirection.Receive, "3003.50", 30, December25))], Terms(SettlementTermsPolicy.Gross));
        Equal(Rows(t4Month), "2026-12-25T17:00:00.0000000Z|90105|0|-");
    }

    static void DueGrouping()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        // 17:00 UTC on 25 December and 03:00 UTC on 26 December are both 25 December at UTC-6.
        var late = new DateTimeOffset(2026, 12, 26, 3, 0, 0, TimeSpan.Zero);
        StatementTradeMonth[] trades =
        [
            Issued(a, Days(a, Guid.NewGuid(), 1, GasBillDirection.Receive, "100.00", 1, December25)),
            Issued(b, Days(b, Guid.NewGuid(), 1, GasBillDirection.Pay, "-40.00", 1, late)),
        ];
        Equal(Rows(Only(trades, Terms(SettlementTermsPolicy.NetWeIssue))),
            "2026-12-25T17:00:00.0000000Z|100|0|100;2026-12-26T03:00:00.0000000Z|0|-40|-40");
        Equal(Rows(Only(trades, Terms(SettlementTermsPolicy.NetWeIssue, grouping: SettlementTermsPolicy.DueDateInZone))), "2026-12-25|100|-40|60");
    }

    static void Refusals()
    {
        Guid t = Guid.NewGuid(), bill = Guid.NewGuid();
        var issued = Issued(t, Days(t, bill, 1, GasBillDirection.Receive, "10.00", 2, December25));
        var gross = Terms(SettlementTermsPolicy.Gross);

        var none = Only([issued]);
        Equal($"{none.State}:{none.Refusal}", "refused:settlement_terms_required");
        Equal(none.DueRows.Length.ToString(), "0");
        Equal(none.Lines.Length.ToString(), "1");
        var notGas = Only([issued], Terms(SettlementTermsPolicy.Gross, products: ["financial_swap"]));
        Equal($"{notGas.State}:{notGas.Refusal}", "refused:settlement_terms_required");

        // A trade whose monthly bill is not issued keeps the original from being documented.
        var late = new StatementTradeMonth(Guid.NewGuid(), Code, "incomplete", null, [], []);
        var incomplete = Only([issued, late], gross);
        Equal($"{incomplete.State}:{incomplete.Refusal ?? "-"}", "incomplete:-");
        Equal(string.Join(",", incomplete.Exceptions.Select(e => $"{e.TradeId == late.TradeId}:{e.Code}:{e.Detail}")), "True:trade_bill_missing:incomplete");
        var refusedMonth = new StatementTradeMonth(Guid.NewGuid(), Code, "refused", "gas_bill_revision", [], []);
        Equal(Only([issued, refusedMonth], gross).Exceptions.Single().Detail ?? "-", "gas_bill_revision");

        // New determinations awaiting a trade adjustment note are named but do not block.
        var pending = Only([issued with { State = "adjustment_ready" }], gross);
        Equal($"{pending.State}:{pending.Exceptions.Single().Code}", "ready:trade_adjustment_pending");

        // A trade booked before agreements were linked refuses every statement of its parties and month.
        var orphan = Guid.NewGuid();
        var unresolved = new StatementTradeMonth(orphan, null, "issued", null, Days(orphan, Guid.NewGuid(), 1, GasBillDirection.Pay, "-1.00", 1, December25, null), []);
        var blocked = Only([issued, unresolved], gross);
        Equal($"{blocked.AgreementCode}:{blocked.State}:{blocked.Refusal}", $"{Code}:refused:agreement_unresolved");
        var alone = Only([unresolved]);
        Equal($"{alone.AgreementCode ?? "-"}:{alone.State}:{alone.Refusal}", "-:refused:agreement_unresolved");

        // A bill whose determinations resolve to another agreement refuses both statements.
        var spanning = Issued(t, [.. Days(t, bill, 1, GasBillDirection.Receive, "10.00", 1, December25), .. Days(t, bill, 1, GasBillDirection.Receive, "10.00", 1, December25, "OTHER")]);
        var spans = CounterpartyStatement.Assess(November, [spanning], [gross, gross with { AgreementCode = "OTHER" }], DueGroup);
        Equal(string.Join(",", spans.Select(s => $"{s.AgreementCode}:{s.Refusal}")), "OTHER:bill_spans_agreements,SYN-GAS-01:bill_spans_agreements");

        // The same currency code under another reference revision is not the same currency.
        var other = new ReferenceKey(new(Usd.Revision.CatalogId, Guid.Parse("00000000-0000-0000-0000-0000000000b2")), "USD");
        var u = Guid.NewGuid();
        var mixed = Only([issued, Issued(u, Days(u, Guid.NewGuid(), 1, GasBillDirection.Receive, "5.00", 1, December25, currency: other))], gross);
        Equal($"{mixed.State}:{mixed.Refusal}", "refused:currency_revision_mismatch");

        // A due instant the governing clock cannot place refuses its own statement, with no due rows.
        var unplaced = CounterpartyStatement.Assess(November, [issued], [gross with { DueGrouping = SettlementTermsPolicy.DueDateInZone }], (_, _) => null).Single();
        Equal($"{unplaced.State}:{unplaced.Refusal}:{unplaced.DueRows.Length}", "refused:settlement_clock_coverage:0");

        // Payments monthly bills do not cover are listed with their reason.
        var uncovered = Only([issued with { Uncovered = [new(t, 3, "charge", "payment_kind")] }], gross);
        Equal(string.Join(",", uncovered.NotCovered.Select(p => $"{p.CashSlot}:{p.Reason}")), "3:payment_kind");
    }

    static void Equal(string actual, string expected)
    { if (actual != expected) throw new Exception($"Expected {expected}, got {actual}"); }
}
