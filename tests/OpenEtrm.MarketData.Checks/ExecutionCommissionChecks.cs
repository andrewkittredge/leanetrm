using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

// Hand-computed synthetic oracles for D489 broker commissions.
internal static class ExecutionCommissionChecks
{
    internal static void Run()
    {
        var usd = new ReferenceKey(new(Guid.NewGuid(), Guid.NewGuid()), "usd");
        var eur = usd with { Code = "eur" };
        var trade = new DateOnly(2026, 11, 30);
        CommissionRate Row(string basis, string rate, string due, int? parameter = null, int places = 2,
            string product = ExecutionCommission.Futures, ReferenceKey? currency = null, string kind = ExecutionCommission.Clearing,
            string rounding = ExecutionCommission.Rounding) =>
            new(Guid.NewGuid(), 1, kind, product, basis, ExactDecimal.Parse(rate), currency ?? usd, places, rounding, due, parameter);
        CommissionExecution Fill(string lots, string? effect = null, CommissionNotional? notional = null, DateOnly? on = null) =>
            new(on ?? trade, ExactDecimal.Parse(lots), effect, notional);

        // Per lot per side ignores the execution's direction and rounds once, ties to even: 0.415 x 3 = 1.245 -> 1.24.
        var perLot = ExecutionCommission.Determine(Row(ExecutionCommission.PerLotPerSide, "0.415", ExecutionCommission.TradeDateDue), Fill("-3"));
        Determined(perLot, "-1.245", "-1.24", trade);
        Determined(ExecutionCommission.Determine(Row(ExecutionCommission.PerLotPerSide, "0.415", ExecutionCommission.TradeDateDue), Fill("3")),
            "-1.245", "-1.24", trade);

        // Flat per execution ignores lots; day 15 of the next month crosses a year end.
        Determined(ExecutionCommission.Determine(Row(ExecutionCommission.FlatPerExecution, "7.5", ExecutionCommission.NextMonthDayDue, 15), Fill("40")),
            "-7.5", "-7.5", new(2026, 12, 15));
        Determined(ExecutionCommission.Determine(Row(ExecutionCommission.FlatPerExecution, "7.5", ExecutionCommission.NextMonthDayDue, 28),
            Fill("1", on: new(2026, 12, 31))), "-7.5", "-7.5", new(2027, 1, 28));

        // Calendar days after the trade date, without business-day adjustment.
        Determined(ExecutionCommission.Determine(Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDatePlusDaysDue, 30), Fill("2")),
            "-2", "-2", new(2026, 12, 30));

        // Round turn charges opening lots only and needs an explicit position effect.
        var roundTurn = Row(ExecutionCommission.PerRoundTurnOpen, "1.1", ExecutionCommission.TradeDateDue);
        Determined(ExecutionCommission.Determine(roundTurn, Fill("-5", ExecutionCommission.Open)), "-5.5", "-5.5", trade);
        var closing = ExecutionCommission.Determine(roundTurn, Fill("5", ExecutionCommission.Close));
        Determined(closing, "0", "0", trade);
        Unassessed(ExecutionCommission.Determine(roundTurn, Fill("5")), ExecutionCommission.PositionEffectMissing);

        // Per notional: |lots| x lot quantity x price x quote multiplier x rate.
        // 2 x 10,000 x 312.5 cents x 0.01 = 62,500; x 0.0001 = 6.25.
        var notional = Row(ExecutionCommission.PerNotional, "0.0001", ExecutionCommission.TradeDateDue);
        Determined(ExecutionCommission.Determine(notional, Fill("-2", notional: new(ExactDecimal.Parse("10000"), ExactDecimal.Parse("312.5"), ExactDecimal.Parse("0.01"), usd))),
            "-6.25", "-6.25", trade);
        // Without a positive notional in the row's currency the fee is unassessed, never zero: no FX conversion or price sign is inferred.
        Unassessed(ExecutionCommission.Determine(notional, Fill("2")), "notional_unavailable");
        Unassessed(ExecutionCommission.Determine(notional, Fill("2", notional: new(ExactDecimal.Parse("10000"), ExactDecimal.Parse("3.125"), ExactDecimal.Parse("1"), eur))), "notional_unavailable");
        Unassessed(ExecutionCommission.Determine(notional, Fill("2", notional: new(ExactDecimal.Parse("2500"), ExactDecimal.Parse("-0.25"), ExactDecimal.Parse("1"), usd))), "notional_unavailable");
        Unassessed(ExecutionCommission.Determine(notional, Fill("2", notional: new(ExactDecimal.Parse("2500"), ExactDecimal.Parse("0"), ExactDecimal.Parse("1"), usd))), "notional_unavailable");

        // Zero decimal places still ties to even: 2.5 -> 2.
        Determined(ExecutionCommission.Determine(Row(ExecutionCommission.FlatPerExecution, "2.5", ExecutionCommission.TradeDateDue, places: 0), Fill("1")),
            "-2.5", "-2", trade);

        // Missing coverage is unassessed, never zero.
        var uncovered = ExecutionCommission.Determine(null, Fill("1"));
        Unassessed(uncovered, ExecutionCommission.NoScheduleRow);
        Unassessed(ExecutionCommission.Unassessed(ExecutionCommission.NoBrokerRecorded), ExecutionCommission.NoBrokerRecorded);
        Unassessed(ExecutionCommission.Unassessed(ExecutionCommission.EventBookedFuture), ExecutionCommission.EventBookedFuture);
        Reject(() => ExecutionCommission.Unassessed("missing"));

        // Row terms are explicit and supported, or refused.
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "-0.01", ExecutionCommission.TradeDateDue));
        Reject(() => Row("per_lot_v0", "1", ExecutionCommission.TradeDateDue));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue, 1));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.NextMonthDayDue));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.NextMonthDayDue, 29));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDatePlusDaysDue, 0));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDatePlusDaysDue, 367));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue, places: 13));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue, rounding: "currency_minor_units_away_v1"));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue, kind: "exchange_fee"));
        Reject(() => Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue, product: "swap"));
        Reject(() => Row(ExecutionCommission.PerNotional, "0.0001", ExecutionCommission.TradeDateDue, product: ExecutionCommission.FuturesOption));
        Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue, product: ExecutionCommission.FuturesOption);
        Reject(() => ExecutionCommission.Determine(Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue), Fill("0")));
        Reject(() => ExecutionCommission.Determine(Row(ExecutionCommission.PerLotPerSide, "1", ExecutionCommission.TradeDateDue), Fill("1", "both")));
        Console.WriteLine("PASS execution commissions: four bases, three due rules, ties-to-even rounding, unassessed reasons and refused terms");
        Selection(usd);
        Lines(usd, eur);
    }

    // D494: a trade's commission line nets every commission cash obligation the read sees, by currency, into what is unpaid
    // and what is paid, and says whether every applicable commission of the head revision is determined.
    static void Lines(ReferenceKey usd, ReferenceKey eur)
    {
        ExactMoney M(string value, ReferenceKey currency) => ExactMoney.Parse(value, currency);
        CommissionCash Cash(string unpaid, string paid, ReferenceKey? currency = null) => new(M(unpaid, currency ?? usd), M(paid, currency ?? usd));
        CommissionKindState Kind(string kind, string status, string? reason = null, ReferenceKey? currency = null) => new(kind, status, reason, currency);
        var clearing = Kind(ExecutionCommission.Clearing, ExecutionCommission.Determined, currency: usd);
        var execution = Kind(ExecutionCommission.Execution, ExecutionCommission.Determined, currency: usd);
        string Text(TradeCommissions line) => string.Join(";", line.Amounts.Select(a => $"{a.Currency.Code}:{a.Unpaid.ToExactString()}/{a.Paid.ToExactString()}"));

        // A clearing fee of -1.24 not yet paid and an execution fee of -3.3 paid in full.
        var booked = ExecutionCommission.Line([clearing, execution], [Cash("-1.24", "0"), Cash("0", "-3.3")]);
        Equal(Text(booked), "usd:-1.24/-3.3");
        if (!booked.Complete) throw new Exception("Every applicable commission is determined.");

        // An amendment: the paid -1.24 fee is reversed by +1.24, still unpaid, and the revised -0.83 is unpaid. The live fee is
        // -0.83: 0.41 unpaid (-0.83 + 1.24) and -1.24 paid.
        Equal(Text(ExecutionCommission.Line([clearing], [Cash("0", "-1.24"), Cash("1.24", "0"), Cash("-0.83", "0")])), "usd:0.41/-1.24");

        // Each currency is its own line, never converted, in currency-code order.
        Equal(Text(ExecutionCommission.Line([clearing with { Currency = eur }, execution], [Cash("-2.2", "0"), Cash("-7.5", "0", eur)])),
            "eur:-7.5/0;usd:-2.2/0");

        // A determined zero (a closing round turn) owns no cash but is a fact: its currency reads zero, not nothing.
        Equal(Text(ExecutionCommission.Line([clearing, execution], [Cash("-1.24", "0")])), "usd:-1.24/0");
        Equal(Text(ExecutionCommission.Line([execution with { Currency = eur }], [])), "eur:0/0");

        // An unassessed or undetermined commission is never zero: the line is incomplete and states only what is determined.
        var unassessed = ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.UnassessedStatus, ExecutionCommission.NoScheduleRow), execution],
            [Cash("-2.2", "0")]);
        Equal(Text(unassessed), "usd:-2.2/0");
        if (unassessed.Complete) throw new Exception("An unassessed commission leaves the line incomplete.");
        var undetermined = ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.Undetermined)], [Cash("-1.24", "0")]);
        if (undetermined.Complete || Text(undetermined) != "usd:-1.24/0") throw new Exception("A fee not yet determined leaves the earlier live fee and an incomplete line.");
        var none = ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.UnassessedStatus, ExecutionCommission.NoBrokerRecorded)], []);
        if (none.Complete || !none.Amounts.IsEmpty) throw new Exception("A trade with no broker has no amount and is incomplete.");
        // An amendment reversed the -1.24 fee and its revision's fee is unassessed: nothing is live, so no zero is stated.
        var reversed = ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.UnassessedStatus, ExecutionCommission.NoScheduleRow)],
            [Cash("-1.24", "0"), Cash("1.24", "0")]);
        if (reversed.Complete || !reversed.Amounts.IsEmpty) throw new Exception("A reversed fee whose replacement is unassessed leaves no amount, not a zero.");
        // A paid fee whose replacement is unassessed leaves its receivable: 1.24 unpaid against -1.24 paid.
        Equal(Text(ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.UnassessedStatus, ExecutionCommission.NoScheduleRow)],
            [Cash("0", "-1.24"), Cash("1.24", "0")])), "usd:1.24/-1.24");

        Reject(() => ExecutionCommission.Line([clearing, clearing], []));
        Reject(() => ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.Determined)], []));
        Reject(() => ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.UnassessedStatus)], []));
        Reject(() => ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.UnassessedStatus, "missing")], []));
        Reject(() => ExecutionCommission.Line([Kind(ExecutionCommission.Clearing, ExecutionCommission.Undetermined, currency: usd)], []));
        Reject(() => ExecutionCommission.Line([Kind("exchange_fee", ExecutionCommission.Determined, currency: usd)], []));
        Reject(() => ExecutionCommission.Line([], []));
        Reject(() => new CommissionCash(M("-1", usd), M("0", eur)));
        Console.WriteLine("PASS execution commissions: a trade's line nets its fees and reversals by currency into unpaid and paid, and is incomplete while any fee is not determined");

        // Totals add trades' lines per currency and count the trades whose line is incomplete.
        (Guid, bool, System.Collections.Immutable.ImmutableArray<CommissionAmounts>) Of(Guid trade, TradeCommissions line) => (trade, line.Complete, line.Amounts);
        var totals = ExecutionCommission.Totals([
            Of(Guid.NewGuid(), booked),
            Of(Guid.NewGuid(), ExecutionCommission.Line([clearing, execution], [Cash("-7.5", "0", eur), Cash("0", "-1.24"), Cash("1.24", "0"), Cash("-0.83", "0")])),
            Of(Guid.NewGuid(), unassessed)]);
        // usd unpaid -1.24 + 0.41 - 2.2 = -3.03 and paid -3.3 - 1.24 = -4.54 over three trades.
        Equal(string.Join(";", totals.Currencies.Select(t => $"{t.Currency.Code}:{t.Unpaid.ToExactString()}/{t.Paid.ToExactString()}/{t.Trades}")),
            "eur:-7.5/0/1;usd:-3.03/-4.54/3");
        if (totals.Incomplete != 1) throw new Exception("One trade's commissions are incomplete.");
        var trade = Guid.NewGuid();
        Reject(() => ExecutionCommission.Totals([Of(trade, booked), Of(trade, booked)]));
        Console.WriteLine("PASS execution commissions: totals per currency never add across currencies and count incomplete trades");
    }

    // The row in force: the current head of each row, active, of the same kind, broker and product, whose half-open
    // trade-date range covers the trade date.
    static void Selection(ReferenceKey usd)
    {
        var broker = Guid.NewGuid(); var catalog = Guid.NewGuid(); var first = Guid.NewGuid(); var second = Guid.NewGuid();
        CommissionScheduleRow Revision(Guid id, int revision, string from, string? to, string rate, string status = "active",
            string kind = ExecutionCommission.Clearing, Guid? by = null, string code = "synthetic_future", Guid? reference = null) =>
            new(new(id, revision, kind, ExecutionCommission.Futures, ExecutionCommission.PerLotPerSide, ExactDecimal.Parse(rate), usd, 2,
                ExecutionCommission.Rounding, ExecutionCommission.TradeDateDue, null), by ?? broker, reference ?? catalog, code,
                DateOnly.Parse(from), to is null ? null : DateOnly.Parse(to), status);
        CommissionRate? On(string day, IEnumerable<CommissionScheduleRow> rows) =>
            ExecutionCommission.Select(rows, ExecutionCommission.Clearing, broker, ExecutionCommission.Futures, catalog, "synthetic_future", DateOnly.Parse(day));
        var rows = new[]
        {
            Revision(first, 1, "2020-01-01", null, "1"),           // superseded: its head ends earlier
            Revision(first, 2, "2020-01-01", "2021-01-01", "1.5"),
            Revision(second, 1, "2021-01-01", null, "2"),
            Revision(Guid.NewGuid(), 1, "2020-01-01", null, "9", kind: ExecutionCommission.Execution),
            Revision(Guid.NewGuid(), 1, "2020-01-01", null, "9", by: Guid.NewGuid()),
            Revision(Guid.NewGuid(), 1, "2020-01-01", null, "9", code: "other_future"),
            Revision(Guid.NewGuid(), 1, "2020-01-01", null, "9", reference: Guid.NewGuid()),
        };
        Equal(On("2020-06-30", rows)!.Rate.ToString(), "1.5");
        Equal(On("2020-12-31", rows)!.Rate.ToString(), "1.5");
        Equal(On("2021-01-01", rows)!.Rate.ToString(), "2");
        if (On("2019-12-31", rows) is not null) throw new Exception("A date before every row has no row in force.");
        var withdrawn = rows.Append(Revision(second, 2, "2021-01-01", null, "2", "withdrawn")).ToArray();
        if (On("2021-06-01", withdrawn) is not null) throw new Exception("A withdrawn head covers nothing.");
        var overlapping = rows.Append(Revision(Guid.NewGuid(), 1, "2021-06-01", null, "3")).ToArray();
        try { On("2021-07-01", overlapping); throw new Exception("Two active heads covering one date are ambiguous."); }
        catch (MarketDataException e) when (e.Code == "commission_schedule_ambiguous") { }
        Console.WriteLine("PASS execution commissions: the head row in force by kind, broker, product and half-open trade dates; withdrawn and superseded revisions cover nothing");
    }

    static void Determined(CommissionDetermination result, string exact, string rounded, DateOnly payment)
    {
        Equal(result.Status, ExecutionCommission.Determined);
        if (result.Reason is not null) throw new Exception("A determined fee has no unassessed reason.");
        Equal(result.ExactAmount!.Amount.ToString(), exact);
        Equal(result.Amount!.Amount.ToString(), rounded);
        if (result.PaymentDate != payment) throw new Exception($"Expected payment {payment}, got {result.PaymentDate}");
    }
    static void Unassessed(CommissionDetermination result, string reason)
    {
        Equal(result.Status, ExecutionCommission.UnassessedStatus);
        Equal(result.Reason!, reason);
        if (result.Amount is not null || result.ExactAmount is not null || result.PaymentDate is not null)
            throw new Exception("An unassessed fee has no amount or payment date.");
    }
    static void Equal(string actual, string expected) { if (actual != expected) throw new Exception($"Expected {expected}, got {actual}"); }
    static void Reject(Action action) { try { action(); } catch (MarketDataException) { return; } throw new Exception("Expected a commission refusal"); }
}
