using System.Collections.Immutable;
using static OpenEtrm.MarketData.Crude.CrudePhysicalCashRules;

namespace OpenEtrm.MarketData.Crude;

public sealed record CrudeReceiptTerms(Guid TradeId, Guid OwnerLegalEntityId, CrudeDeliveryLocation Location,
    ReferenceKey Grade, Quantity ContractQuantity, CrudeDeliveryWindow Delivery)
{
    public CrudeQuantityEquivalence? QuantityEquivalence { get; init; }
}
public sealed record CrudeReceiptQuantityState(Quantity Accepted, Quantity Remaining);

// The booked physical Side qualifies the grade, custody and volume basis.
// Receipt conservation is independent of the consideration's pricing method.
public static class CrudeReceiptQuantities
{
    public static CrudeReceiptQuantityState Assess(CrudeReceiptTerms terms, ImmutableArray<CrudeAcceptedReceipt> receipts, DateTimeOffset asOf)
    {
        if (terms is null || terms.TradeId == Guid.Empty || terms.OwnerLegalEntityId == Guid.Empty ||
            terms.Location is null || terms.ContractQuantity is null || terms.Delivery is null)
            throw Error("crude_receipt_terms", "Select the exact booked physical membership, owner, grade, custody and delivery window.");
        Money.RequireKey(terms.Grade); Money.RequireKey(terms.ContractQuantity.Specification);
        var equivalence = terms.QuantityEquivalence;
        if (terms.Location.Facility.Revision != terms.Grade.Revision ||
            (equivalence is null ? terms.Grade.Revision != terms.ContractQuantity.Specification.Revision :
                equivalence.Delivery.Key.Revision != terms.Grade.Revision || equivalence.Pricing.Key != terms.ContractQuantity.Specification))
            throw Error("crude_receipt_terms", "Receipt references must retain the exact physical definition revision.");
        RequireQuantity(terms.ContractQuantity, terms.ContractQuantity.Specification, "crude_receipt_terms");
        RequireTime(asOf, "crude_context"); RequireFacts(receipts, r => r.Id);
        var accepted = default(ExactDecimal);
        foreach (var receipt in receipts)
        {
            RequireQuantity(receipt.Quantity, terms.ContractQuantity.Specification, "crude_receipt_quantity");
            if (receipt.Grade != terms.Grade || receipt.Location != terms.Location)
                throw Error("crude_receipt_reference", "Accepted receipt must retain the exact contractual grade and custody references.");
            if (receipt.Title != CrudeReceiptTitle.Transferred)
                throw Error("crude_receipt_title", "This receipt profile requires explicit title transfer at acceptance.");
            RequireTime(receipt.AcceptedAt, "crude_receipt_time");
            if (receipt.AcceptedAt < terms.Delivery.From || receipt.AcceptedAt >= terms.Delivery.To || receipt.AcceptedAt > asOf)
                throw Error("crude_receipt_time", "Receipt acceptance must belong to the contractual window and selected effective context.");
            accepted += receipt.Quantity.Amount;
        }
        if (accepted.CompareTo(terms.ContractQuantity.Amount) > 0)
            throw Error("crude_receipt_quantity", "Accepted quantity cannot exceed the zero-tolerance contractual total.");
        return new(new(accepted, terms.ContractQuantity.Specification), new(terms.ContractQuantity.Amount - accepted, terms.ContractQuantity.Specification));
    }
}
