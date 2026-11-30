using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

// A calculation input resolved from exact native agreement/membership versions.
// It is not evidence of authority or a substitute for commit admission.
public sealed record CrossTradeNettingAgreement(Guid Id, int Revision, PartyKey LegalEntity,
    PartyKey Counterparty, DateTimeOffset From, DateTimeOffset Until, ImmutableArray<Guid> TradeIds);

public static class CrossTradeSwapNetting
{
    public const string Policy = "explicit_cross_trade_swap_net_v1";

    public static SwapNetPlan Calculate(CrossTradeNettingAgreement agreement,
        ImmutableArray<SwapNetCandidate> candidates, ImmutableArray<SwapNetAllocation> allocations,
        ExactMoney cash, DateTimeOffset effectiveAt, string policy)
    {
        if (agreement is null || agreement.Id == Guid.Empty || agreement.Revision < 1 || policy != Policy ||
            !TradingInstant.IsSupported(effectiveAt) || !TradingInstant.IsSupported(agreement.From) ||
            !TradingInstant.IsSupported(agreement.Until) || agreement.From >= agreement.Until ||
            effectiveAt < agreement.From || effectiveAt >= agreement.Until ||
            agreement.TradeIds.IsDefault || agreement.TradeIds.Length < 2 || agreement.TradeIds.Contains(Guid.Empty) ||
            agreement.TradeIds.Distinct().Count() != agreement.TradeIds.Length || candidates.IsDefaultOrEmpty ||
            candidates.Any(c => c is null || c.Terms is null || c.Contribution is null ||
                !agreement.TradeIds.Contains(c.TradeId) || c.Terms.LegalEntity != agreement.LegalEntity ||
                c.Terms.Counterparty != agreement.Counterparty || c.Contribution.DueAt > effectiveAt) ||
            candidates.Select(c => c.TradeId).Distinct().Count() < 2)
            throw new MarketDataException("netting_eligibility", "Select an effective agreement and eligible due obligations from at least two enrolled trades.");
        return SwapNetSettlement.CalculateAllocations(candidates, allocations, cash, policy, false);
    }
}
