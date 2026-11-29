using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Crude;

public enum CrudeDeterminationStage { Provisional = 1, Final }

// The native reader binds these coordinates to the booked membership and its
// exact currency/quantity references. Prices and totals retain rational amounts.
public sealed record CrudeIndexedCashTerms(Guid TradeId, Guid InstrumentId, int Component,
    Quantity ContractQuantity, PriceUnit Unit, ExactDecimal Direction, int DecimalPlaces,
    ExactUnitPrice ProvisionalPrice, DateTimeOffset ProvisionalDueAt, DateTimeOffset FinalDueAt);
public sealed record CrudeIndexedReceipt(Guid Id, int Revision, Quantity Quantity, DateTimeOffset AcceptedAt);
public sealed record CrudeIndexedDetermination(Guid Id, CrudeIndexedCashTerms Terms, CrudeIndexedReceipt Receipt,
    CrudeDeterminationStage Stage, ExactUnitPrice Price, Guid PriceEvidenceId, DateTimeOffset EffectiveAt, DateTimeOffset DueAt,
    int Ordinal, Guid? PreviousReceiptId, Guid? PreviousTotalId, ExactMoney Entitlement,
    ExactMoney ExactTotal, Money RoundedTotal, Money Contribution);

public static partial class CrudeIndexedCash
{
    public const string Implementation = "crude_indexed_receipt_cash_v1";

    public static CrudeIndexedDetermination Determine(CrudeIndexedCashTerms terms, CrudeIndexedReceipt receipt,
        CrudeDeterminationStage stage, ExactUnitPrice price, Guid priceEvidenceId,
        ImmutableArray<CrudeIndexedDetermination> history, Guid id, DateTimeOffset effectiveAt, DateTimeOffset dueAt)
    {
        var state = Read(terms, history);
        return Append(state, receipt, stage, price, priceEvidenceId, id, effectiveAt, dueAt);
    }

    private sealed class State(CrudeIndexedCashTerms terms)
    {
        public CrudeIndexedCashTerms Terms { get; } = terms;
        public Dictionary<Guid, CrudeIndexedDetermination> Receipts { get; } = [];
        public HashSet<Guid> Ids { get; } = [];
        public CrudeIndexedDetermination? Previous { get; set; }
        public ExactDecimal Quantity { get; set; }
        public ExactMoney Total { get; set; } = ExactMoney.Parse("0", terms.Unit.Currency);
    }

    private static State Read(CrudeIndexedCashTerms terms, ImmutableArray<CrudeIndexedDetermination> history)
    {
        RequireTerms(terms);
        if (history.IsDefault || history.Length > 10000 || history.Any(d => d is null))
            throw Error("crude_indexed_history", "Supply a bounded, explicit accepted determination history.");
        var state = new State(terms);
        foreach (var retained in history)
        {
            CrudeIndexedDetermination expected;
            try
            {
                expected = Append(state, retained.Receipt, retained.Stage, retained.Price, retained.PriceEvidenceId,
                    retained.Id, retained.EffectiveAt, retained.DueAt);
            }
            catch (MarketDataException)
            { throw Error("crude_indexed_history", "The retained history does not satisfy its booked cash contract."); }
            if (retained != expected)
                throw Error("crude_indexed_history", "Retained coverage, predecessors and exact amounts must match the accepted history.");
        }
        return state;
    }

    private static CrudeIndexedDetermination Append(State state, CrudeIndexedReceipt receipt,
        CrudeDeterminationStage stage, ExactUnitPrice price, Guid priceEvidenceId, Guid id, DateTimeOffset effectiveAt, DateTimeOffset dueAt)
    {
        var terms = state.Terms;
        if (id == Guid.Empty || state.Ids.Contains(id))
            throw Error("crude_indexed_identity", "Use a distinct determination identity; command replay returns its original fact.");
        if (receipt is null || receipt.Id == Guid.Empty || receipt.Revision <= 0 || receipt.Quantity is null ||
            receipt.Quantity.Specification != terms.ContractQuantity.Specification || receipt.Quantity.Amount.CompareTo(default) <= 0)
            throw Error("crude_indexed_coverage", "Retain the exact certified receipt and a positive quantity in the booked specification.");
        RequireTime(receipt.AcceptedAt); RequireTime(effectiveAt); RequireTime(dueAt);
        if (effectiveAt < receipt.AcceptedAt || state.Previous is { } prior && effectiveAt < prior.EffectiveAt)
            throw Error("crude_indexed_time", "A determination follows its receipt and the preceding component determination.");
        state.Receipts.TryGetValue(receipt.Id, out var previousReceipt);
        if (previousReceipt is not null && previousReceipt.Receipt != receipt)
            throw Error("crude_indexed_coverage", "A price correction retains the original exact receipt coverage.");
        if (previousReceipt is null && (state.Quantity + receipt.Quantity.Amount).CompareTo(terms.ContractQuantity.Amount) > 0)
            throw Error("crude_indexed_coverage", "Distinct covered receipts cannot exceed the booked quantity.");
        if (!Enum.IsDefined(stage) || stage == CrudeDeterminationStage.Provisional && previousReceipt is not null)
            throw Error("crude_indexed_stage", "A receipt may start provisionally or finally; later determinations are final corrections.");
        if (price is null || price.Unit != terms.Unit || priceEvidenceId == Guid.Empty ||
            stage == CrudeDeterminationStage.Provisional && (price != terms.ProvisionalPrice || dueAt != terms.ProvisionalDueAt))
            throw Error("crude_indexed_price", "Retain qualified price evidence and the explicit booked provisional price and due date.");

        var entitlement = price.ExactTimes(receipt.Quantity).Scale(terms.Direction);
        var total = state.Total.Add(entitlement);
        if (previousReceipt is not null) total = total.Subtract(previousReceipt.Entitlement);
        var rounded = Round(terms, total);
        var contribution = new Money(rounded.Amount - (state.Previous?.RoundedTotal.Amount ?? default), terms.Unit.Currency);
        // Ordinary final settlement keeps the booked date. A restatement, a
        // resulting credit, or a late first final instead consumes the entered
        // due instant; the command must supply it even when amounts are zero.
        if (stage == CrudeDeterminationStage.Final && previousReceipt?.Stage != CrudeDeterminationStage.Final &&
            contribution.Amount.CompareTo(default) <= 0 && !PaymentDatePolicy.IsOverdue(terms.FinalDueAt, effectiveAt) && dueAt != terms.FinalDueAt)
            throw Error("crude_indexed_due_date", "Ordinary final settlement retains the booked final due date.");
        var result = new CrudeIndexedDetermination(id, terms, receipt, stage, price, priceEvidenceId, effectiveAt, dueAt,
            (state.Previous?.Ordinal ?? 0) + 1, previousReceipt?.Id, state.Previous?.Id, entitlement, total, rounded, contribution);
        state.Ids.Add(id); state.Receipts[receipt.Id] = result; state.Previous = result; state.Total = total;
        if (previousReceipt is null) state.Quantity += receipt.Quantity.Amount;
        return result;
    }

    private static Money Round(CrudeIndexedCashTerms terms, ExactMoney value) =>
        value.ToMoney(new AmountFormat(terms.DecimalPlaces, CashTieRule.ToEven, false, false));

    private static void RequireTerms(CrudeIndexedCashTerms terms)
    {
        if (terms is null || terms.TradeId == Guid.Empty || terms.InstrumentId == Guid.Empty || terms.Component < 0 ||
            terms.ContractQuantity is null || terms.ContractQuantity.Amount.CompareTo(default) <= 0 || terms.Unit is null ||
            terms.ContractQuantity.Specification != terms.Unit.Quantity || terms.Unit.Multiplier != ExactDecimal.Parse("1") ||
            terms.Direction != ExactDecimal.Parse("-1") || terms.DecimalPlaces is < 0 or > 12 ||
            terms.ProvisionalPrice is null || terms.ProvisionalPrice.Unit != terms.Unit)
            throw Error("crude_indexed_terms", "Retain an explicit purchase consideration membership, native quantity and currency precision.");
        Money.RequireKey(terms.Unit.Currency); Money.RequireKey(terms.Unit.Quantity);
        if (terms.Unit.Currency.Revision != terms.Unit.Quantity.Revision)
            throw Error("crude_indexed_terms", "Currency and quantity must belong to the exact booked reference revision.");
        RequireTime(terms.ProvisionalDueAt); RequireTime(terms.FinalDueAt);
    }
    private static void RequireTime(DateTimeOffset at)
    {
        if (!TradingInstant.IsSupported(at)) throw Error("crude_indexed_time", "Retain an explicit supported UTC instant.");
    }
    private static MarketDataException Error(string code, string message) => new(code, message);
}
