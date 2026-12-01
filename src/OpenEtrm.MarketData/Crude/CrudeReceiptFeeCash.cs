using System.Collections.Immutable;
using static OpenEtrm.MarketData.Crude.CrudePhysicalCashRules;

namespace OpenEtrm.MarketData.Crude;

public sealed record CrudeReceiptFeeTerms(Quantity ContractQuantity, CrudeCashRate Rate, DateTimeOffset DueAt, CrudeCashRounding Rounding);
public sealed record CrudeReceiptFeeState(ImmutableArray<CrudeInvoiceBalance> Invoices, CrudeComponentCashBalance Cash);

// The fixed handling membership keeps the existing receipt-allocation contract
// independently of the purchase consideration's price determination policy.
public static class CrudeReceiptFeeCash
{
    public static CrudeReceiptFeeState Reconcile(CrudeReceiptFeeTerms terms, ImmutableArray<CrudeAcceptedReceipt> receipts,
        ImmutableArray<CrudeCashInvoice> invoices, ImmutableArray<CrudeCashPayment> payments, DateTimeOffset asOf)
    {
        if (terms?.Rate?.Price is null || terms.ContractQuantity is null || terms.Rate.Price.Unit.Multiplier != ExactDecimal.Parse("1") ||
            terms.Rate.Price.Value.CompareTo(default) < 0 || !Sign(terms.Rate.Direction)) throw Error("crude_invoice_terms", "Retain the exact fixed fee membership, direction and due date.");
        RequireQuantity(terms.ContractQuantity, terms.Rate.Price.Unit.Quantity, "crude_invoice_terms");
        RequireTime(terms.DueAt, "crude_invoice_terms"); RequireTime(asOf, "crude_context"); RequireRounding(terms.Rounding);
        RequireFacts(receipts, r => r.Id); RequireFacts(invoices, i => i.Id); RequireFacts(payments, p => p.Id);
        var result = CrudeCashLedger.Reconcile(terms.ContractQuantity, terms.Rounding, [new(CrudeCashComponent.HandlingFee, terms.Rate, terms.DueAt)],
            [.. receipts.Select(r => new CrudeCashSource(r.Id, r.AcceptedAt, r.Quantity))], invoices, payments, asOf, false);
        return new(result.Invoices, result.Cash.Single());
    }
}
