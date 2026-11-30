using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

// D489: the terms of one commission schedule row revision. Selection of the row
// in force (broker, product, trade date, knowledge time) happens before this.
public sealed record CommissionRate
{
    public Guid Id { get; }
    public int Revision { get; }
    public string Kind { get; }
    public string Product { get; }
    public string Basis { get; }
    public ExactDecimal Rate { get; }
    public ReferenceKey Currency { get; }
    public int DecimalPlaces { get; }
    public string Rounding { get; }
    public string DueRule { get; }
    public int? DueParameter { get; }

    public CommissionRate(Guid id, int revision, string kind, string product, string basis, ExactDecimal rate, ReferenceKey currency,
        int decimalPlaces, string rounding, string dueRule, int? dueParameter)
    {
        Money.RequireKey(currency);
        if (id == Guid.Empty || revision <= 0 || kind is not (ExecutionCommission.Execution or ExecutionCommission.Clearing) ||
            product is not (ExecutionCommission.Futures or ExecutionCommission.FuturesOption) ||
            basis is not (ExecutionCommission.PerLotPerSide or ExecutionCommission.FlatPerExecution or ExecutionCommission.PerRoundTurnOpen or ExecutionCommission.PerNotional) ||
            rate.CompareTo(default) < 0 || decimalPlaces is < 0 or > 12 || rounding != ExecutionCommission.Rounding || !ValidDue(dueRule, dueParameter))
            throw ExecutionCommission.Error("commission_terms", "Select a supported commission kind, product, basis, nonnegative rate, rounding and due rule.");
        if (basis == ExecutionCommission.PerNotional && product != ExecutionCommission.Futures)
            throw ExecutionCommission.Error("commission_terms", "Per-notional commissions need a selected notional definition; only futures have one.");
        Id = id; Revision = revision; Kind = kind; Product = product; Basis = basis; Rate = rate; Currency = currency;
        DecimalPlaces = decimalPlaces; Rounding = rounding; DueRule = dueRule; DueParameter = dueParameter;
    }

    static bool ValidDue(string rule, int? parameter) => rule switch
    {
        ExecutionCommission.TradeDateDue => parameter is null,
        ExecutionCommission.NextMonthDayDue => parameter is >= 1 and <= 28,
        ExecutionCommission.TradeDatePlusDaysDue => parameter is >= 1 and <= 366,
        _ => false
    };

    internal DateOnly PaymentDate(DateOnly tradeDate) => DueRule switch
    {
        ExecutionCommission.TradeDateDue => tradeDate,
        ExecutionCommission.NextMonthDayDue => new DateOnly(tradeDate.Year, tradeDate.Month, 1).AddMonths(1).AddDays(DueParameter!.Value - 1),
        _ => tradeDate.AddDays(DueParameter!.Value)
    };
}

// The money value of one futures execution, from the same lot resolution and quote
// multiplier as execution P&L. Only per-notional rows consume it.
public sealed record CommissionNotional(ExactDecimal LotQuantity, ExactDecimal ExecutionPrice, ExactDecimal Multiplier, ReferenceKey Currency);

public sealed record CommissionExecution(DateOnly TradeDate, ExactDecimal Lots, string? PositionEffect, CommissionNotional? Notional);

// One revision of a schedule row: its terms, broker identity, product and half-open trade-date range.
public sealed record CommissionScheduleRow(CommissionRate Terms, Guid BrokerId, Guid ReferenceCatalogId, string ProductCode,
    DateOnly ValidFrom, DateOnly? ValidTo, string Status);

public sealed record CommissionDetermination(string Status, string? Reason, CommissionRate? Row, Money? ExactAmount, Money? Amount, DateOnly? PaymentDate);

// D494: one applicable commission of a trade's head revision as a read sees it: determined in its row's currency, unassessed
// with its reason, or not yet determined.
public sealed record CommissionKindState(string Kind, string Status, string? Reason, ReferenceKey? Currency);

// One commission cash obligation (a determined fee or its reversal) as a read sees it: what is still unpaid of it and what
// recorded payments have paid, both in its own currency.
public sealed record CommissionCash
{
    public ExactMoney Unpaid { get; }
    public ExactMoney Paid { get; }
    public CommissionCash(ExactMoney unpaid, ExactMoney paid)
    {
        if (unpaid is null || paid is null || unpaid.Currency != paid.Currency)
            throw ExecutionCommission.Error("commission_cash", "A commission's unpaid and paid amounts share its currency.");
        Unpaid = unpaid; Paid = paid;
    }
}

public sealed record CommissionAmounts(ReferenceKey Currency, ExactMoney Unpaid, ExactMoney Paid);

// A trade's commission line: its commission cash netted per currency, beside gross execution P&L and never inside
// instrument PV, risk or margin. It is complete only when every applicable commission is determined.
public sealed record TradeCommissions(ImmutableArray<CommissionKindState> Kinds, ImmutableArray<CommissionAmounts> Amounts)
{
    public bool Complete => Kinds.All(k => k.Status == ExecutionCommission.Determined);
}

public sealed record CommissionTotal(ReferenceKey Currency, ExactMoney Unpaid, ExactMoney Paid, int Trades);
public sealed record CommissionTotals(ImmutableArray<CommissionTotal> Currencies, int Incomplete);

public static class ExecutionCommission
{
    public const string Execution = "execution_commission", Clearing = "clearing_commission";
    public const string Futures = "futures", FuturesOption = "futures_option";
    public const string PerLotPerSide = "per_lot_per_side_v1", FlatPerExecution = "flat_per_execution_v1",
        PerRoundTurnOpen = "per_round_turn_open_v1", PerNotional = "per_notional_v1";
    public const string TradeDateDue = "trade_date_utc_v1", NextMonthDayDue = "next_month_day_utc_v1", TradeDatePlusDaysDue = "trade_date_plus_days_utc_v1";
    public const string Rounding = "currency_minor_units_to_even_v1";
    public const string Open = "open", Close = "close";
    public const string Determined = "determined", UnassessedStatus = "unassessed", Undetermined = "undetermined";
    public const string NoBrokerRecorded = "no_broker_recorded", NoScheduleRow = "no_schedule_row",
        PositionEffectMissing = "position_effect_missing", NotionalUnavailable = "notional_unavailable", EventBookedFuture = "event_booked_future";

    // A fee that cannot be determined is never zero: it carries its structured reason.
    public static CommissionDetermination Unassessed(string reason)
    {
        if (reason is not (NoBrokerRecorded or NoScheduleRow or PositionEffectMissing or NotionalUnavailable or EventBookedFuture))
            throw Error("commission_reason", "Name a supported reason for an unassessed commission.");
        return new(UnassessedStatus, reason, null, null, null, null);
    }

    public static CommissionDetermination Determine(CommissionRate? row, CommissionExecution execution)
    {
        if (execution is null || execution.Lots.CompareTo(default) == 0 || execution.PositionEffect is not (null or Open or Close))
            throw Error("commission_execution", "Supply nonzero lots and an explicit open or close position effect, or none.");
        if (row is null) return Unassessed(NoScheduleRow);
        var lots = execution.Lots.CompareTo(default) < 0 ? -execution.Lots : execution.Lots;
        ExactDecimal charge;
        switch (row.Basis)
        {
            case PerLotPerSide: charge = row.Rate * lots; break;
            case FlatPerExecution: charge = row.Rate; break;
            case PerRoundTurnOpen:
                if (execution.PositionEffect is null) return Unassessed(PositionEffectMissing);
                charge = execution.PositionEffect == Open ? row.Rate * lots : default;
                break;
            default:
                // Without a positive notional in the row's currency the fee is unassessed: no FX conversion or price sign is inferred.
                if (execution.Notional is not { } notional || notional.Currency != row.Currency || notional.LotQuantity.CompareTo(default) <= 0 ||
                    notional.Multiplier.CompareTo(default) <= 0 || notional.ExecutionPrice.CompareTo(default) <= 0)
                    return Unassessed(NotionalUnavailable);
                charge = row.Rate * lots * notional.LotQuantity * notional.ExecutionPrice * notional.Multiplier;
                break;
        }
        var exact = new Money(-charge, row.Currency);
        var increment = ExactDecimal.Parse(row.DecimalPlaces == 0 ? "1" : "0." + new string('0', row.DecimalPlaces - 1) + "1");
        var rounded = exact.Round(new(row.Currency, increment, CashTieRule.ToEven, CashRoundingStage.PaymentTotal), CashRoundingStage.PaymentTotal);
        return new(Determined, null, row, exact, rounded, row.PaymentDate(execution.TradeDate));
    }

    // The row in force for one commission: of each row's current head, the active one of this kind, broker and product whose
    // half-open trade-date range covers the trade date. Current heads of one key never overlap; if they did, nothing is chosen.
    public static CommissionRate? Select(IEnumerable<CommissionScheduleRow> revisions, string kind, Guid broker, string product,
        Guid referenceCatalog, string productCode, DateOnly tradeDate)
    {
        var covering = revisions.GroupBy(r => r.Terms.Id).Select(g => g.MaxBy(r => r.Terms.Revision)!)
            .Where(r => r.Status == "active" && r.Terms.Kind == kind && r.BrokerId == broker && r.Terms.Product == product &&
                r.ReferenceCatalogId == referenceCatalog && r.ProductCode == productCode &&
                r.ValidFrom <= tradeDate && (r.ValidTo is null || tradeDate < r.ValidTo))
            .Take(2).ToArray();
        if (covering.Length > 1)
            throw Error("commission_schedule_ambiguous", "More than one active commission row covers this trade date.");
        return covering.SingleOrDefault()?.Terms;
    }

    // D494: a trade's line nets every commission cash obligation the read sees (determined fees and the reversals an amendment
    // recorded) per currency, so it states the live fee. A determined fee's currency always reads, zero for a determined zero,
    // which owns no cash. A currency no determined fee states reads only while its unpaid or paid amount is not zero.
    public static TradeCommissions Line(IEnumerable<CommissionKindState> kinds, IEnumerable<CommissionCash> cash)
    {
        var states = kinds.ToImmutableArray();
        if (states.IsEmpty || states.Select(k => k.Kind).Distinct().Count() != states.Length || states.Any(k => !Valid(k)))
            throw Error("commission_line", "A commission line needs each applicable commission once, with a supported state.");
        var live = states.Where(k => k.Status == Determined).Select(k => k.Currency!.Value).ToHashSet();
        var amounts = cash.Concat(live.Select(c => new CommissionCash(Zero(c), Zero(c)))).GroupBy(c => c.Unpaid.Currency)
            .Select(g => new CommissionAmounts(g.Key, g.Select(c => c.Unpaid).Aggregate((a, b) => a.Add(b)), g.Select(c => c.Paid).Aggregate((a, b) => a.Add(b))))
            .Where(a => live.Contains(a.Currency) || a.Unpaid.Numerator != "0" || a.Paid.Numerator != "0");
        return new(states, Ordered(amounts, a => a.Currency));
    }

    // Lines added per currency, never across currencies; trades whose line is incomplete are counted.
    public static CommissionTotals Totals(IEnumerable<(Guid Trade, bool Complete, ImmutableArray<CommissionAmounts> Amounts)> trades)
    {
        var all = trades.ToArray();
        if (all.Select(t => t.Trade).Distinct().Count() != all.Length)
            throw Error("commission_line", "Each trade's commission line is added once.");
        var currencies = all.SelectMany(t => t.Amounts).GroupBy(a => a.Currency).Select(g => new CommissionTotal(g.Key,
            g.Select(a => a.Unpaid).Aggregate((a, b) => a.Add(b)), g.Select(a => a.Paid).Aggregate((a, b) => a.Add(b)), g.Count()));
        return new(Ordered(currencies, t => t.Currency), all.Count(t => !t.Complete));
    }

    static bool Valid(CommissionKindState k) => k is not null && k.Kind is Execution or Clearing && k.Status switch
    {
        Determined => k.Reason is null && k.Currency is not null,
        UnassessedStatus => k.Currency is null && k.Reason is NoBrokerRecorded or NoScheduleRow or PositionEffectMissing or NotionalUnavailable or EventBookedFuture,
        Undetermined => k.Reason is null && k.Currency is null,
        _ => false
    };
    static ExactMoney Zero(ReferenceKey currency) => ExactMoney.Parse("0", currency);
    // Currencies read in code order, and one code in several reference revisions in a fixed order of their identities.
    static string Order(ReferenceKey currency) => $"{currency.Code}|{currency.Revision.CatalogId}|{currency.Revision.RevisionId}";
    static ImmutableArray<T> Ordered<T>(IEnumerable<T> items, Func<T, ReferenceKey> currency) =>
        [.. items.OrderBy(i => Order(currency(i)), StringComparer.Ordinal)];

    internal static MarketDataException Error(string code, string message) => new(code, message);
}
