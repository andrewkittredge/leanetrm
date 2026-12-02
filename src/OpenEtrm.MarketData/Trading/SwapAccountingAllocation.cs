using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

// Native payment/contribution is the immutable monetary leaf. The originating
// occurrence owns the binding and book, independently of the current trade head.
public sealed record SwapAccountingAllocation(Guid PaymentId,Guid ContributionId,AccountingPositionKey Owner,
    DateTimeOffset EffectiveAt,DateTimeOffset KnownAt,int PublicationOrder,ExactMoney Amount)
{
    public static ImmutableArray<AccountingFlow> Flows(ImmutableArray<SwapAccountingAllocation> allocations,DateTimeOffset knownAt)
    {
        if(!TradingInstant.IsSupported(knownAt)||allocations.IsDefault||allocations.Any(a=>a is null||a.PaymentId==Guid.Empty||
            a.ContributionId==Guid.Empty||!a.Owner.IsValid||a.Amount is null||a.PublicationOrder<1||!TradingInstant.IsSupported(a.EffectiveAt)||
            !TradingInstant.IsSupported(a.KnownAt)||a.KnownAt>knownAt)||allocations.Select(a=>(a.PaymentId,a.ContributionId)).Distinct().Count()!=allocations.Length)
            throw new MarketDataException("pnl_swap_cash","Retain distinct native payment/contribution leaves and original owners at the explicit source cutoff.");
        return [..allocations.Select(a=>new AccountingFlow(ContractIdentity.FromCanonical(
            DefinitionIdentity.CanonicalTerm(new object[]{"swap_payment_allocation_v1",a.PaymentId,a.ContributionId})),a.PublicationOrder,a.Owner,
            a.EffectiveAt,a.KnownAt,a.Amount,AccountingFlowKind.EconomicCash)).OrderBy(f=>f.AllocationId)];
    }
}
