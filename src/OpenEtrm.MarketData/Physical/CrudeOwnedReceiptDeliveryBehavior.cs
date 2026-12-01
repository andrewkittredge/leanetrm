using System.Collections.Immutable;
using OpenEtrm.MarketData.Crude;

namespace OpenEtrm.MarketData.Physical;

public sealed record CrudeOwnedReceiptDeliveryInput(CrudeReceiptTerms Terms, ImmutableArray<CrudeAcceptedReceipt> Receipts, DateTimeOffset AsOf);

public sealed class CrudeOwnedReceiptDeliveryBehavior : DeliveryBehavior<CrudeOwnedReceiptDeliveryInput>
{
    public override string Profile => "crude_owned_receipt_transfer_v1";
    protected override DeliveryAssessment AssessResolved(CrudeOwnedReceiptDeliveryInput input)
    {
        var state = CrudeReceiptQuantities.Assess(input.Terms, input.Receipts, input.AsOf);
        return new(Profile, input.Terms.ContractQuantity.Specification,
            [.. input.Receipts.Select(r => new DeliveryActivity(r.Id, "accepted_receipt", "Accepted receipt", new DeliveryTransferGeometry(r.AcceptedAt), r.Location.CustodyPoint, r.Quantity.Amount.ToString()))],
            [new("contractual","Contractual receipt",input.Terms.ContractQuantity.Amount.ToString()),new("accepted","Accepted receipt",state.Accepted.Amount.ToString()),
             new("remaining","Contract remaining",state.Remaining.Amount.ToString()),new("owned","Owned inventory",state.Accepted.Amount.ToString())],
            [new("receipt_reconciliation", "Native accepted-receipt reconciliation", "within_limit", null, null, state.Accepted.Amount.ToString(), input.Terms.ContractQuantity.Amount.ToString(), state.Remaining.Amount.ToString(), "quantity")],
            [new("accepted_receipt_events", "Certified native receipt transfers"), new("owned_inventory", "Accepted title in owned inventory")]);
    }
}
