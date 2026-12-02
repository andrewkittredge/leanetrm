using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Crude;

[EconomicDefinition("indexed_crude_purchase_instrument_v1")]
public sealed record IndexedCrudePurchaseInstrument : SidedInstrument
{
    public PhysicalCrudeSide Delivery => (PhysicalCrudeSide)Sides[0].Side;
    public CrudeAssessmentSide Consideration => (CrudeAssessmentSide)Sides[1].Side;
    public override ReferenceKey Currency => Delivery.Currency;
    public override Quantity UnitQuantity => Delivery.UnitQuantity;
    internal override bool SupportsSettlement => false;
    public IndexedCrudePurchaseInstrument(Guid id, PhysicalCrudeSide delivery, CrudeAssessmentSide consideration,
        FixedSide? fee, ExactDecimal? feeDirection) : base(id, Compose(delivery, consideration, fee, feeDirection)) { }
    public override void ValidateBinding(Quantity quantity, Power.DeliveryCoverage? coverage)
    {
        base.ValidateBinding(quantity, coverage);
        if (quantity is null || quantity.Specification != UnitQuantity.Specification || quantity.Amount.CompareTo(default) <= 0)
            throw new MarketDataException("crude_quantity", "Select a positive fixed total in the exact booked standard-volume quantity specification.");
    }
    private static ImmutableArray<SideMembership> Compose(PhysicalCrudeSide delivery, CrudeAssessmentSide consideration,
        FixedSide? fee, ExactDecimal? feeDirection)
    {
        if (delivery is null || consideration is null || delivery.Currency != consideration.Currency || delivery.UnitQuantity != consideration.UnitQuantity ||
            delivery.DeliveryFrom != consideration.DeliveryFrom || delivery.DeliveryTo != consideration.DeliveryTo ||
            (fee is null ? feeDirection is not null : feeDirection is null || !CrudePhysicalCashRules.Sign(feeDirection.Value))) throw Invalid();
        if (fee is not null)
        {
            if (fee.Price is not FlatPrice || fee.GenerateSchedule() is not SidePaymentSchedule cash || cash.Rows.Count != 1 ||
                cash.Currency != delivery.Currency || cash.UnitQuantity != delivery.UnitQuantity || cash.Rows[0].DeliveryFrom != delivery.DeliveryDateFrom ||
                cash.Rows[0].DeliveryTo != delivery.DeliveryDateTo || fee.Periods[0].DeliveryCompletionAt != delivery.DeliveryTo ||
                cash.Rows[0].AllocatedQuantity != new ExactQuantity(1, 1, delivery.Quantity.Key) ||
                PaymentDatePolicy.Date(cash.Rows[0].PaymentAt) < PaymentDatePolicy.Date(delivery.DeliveryTo)) throw Invalid();
        }
        return fee is null ? [new(delivery, ExactDecimal.Parse("1")), new(consideration, ExactDecimal.Parse("-1"))] :
            [new(delivery, ExactDecimal.Parse("1")), new(consideration, ExactDecimal.Parse("-1")), new(fee, feeDirection!.Value)];
    }
    private static MarketDataException Invalid() => new("crude_indexed_instrument", "Compose matching independent crude delivery, assessment consideration and an explicitly directed optional fee.");
}
