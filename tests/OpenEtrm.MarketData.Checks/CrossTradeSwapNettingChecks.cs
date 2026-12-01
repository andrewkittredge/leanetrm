using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

internal static class CrossTradeSwapNettingChecks
{
    public static void Run()
    {
        var f = new IndexFixingChecks.FixingFixture(monthly: true);
        var currency = f.Swap().Currency;
        var catalog = Guid.NewGuid();
        var terms = new SwapNetTerms(new(catalog, Guid.NewGuid(), 1), new(catalog, Guid.NewGuid(), 1),
            new(currency, 2, CashTieRule.ToEven, SwapSettlementRounding.Implementation),
            "swap_due_nominal_v1", "swap_completed_period_trading_pnl_v1", "swap_explicit_correction_due_v1");
        ExactMoney Cash(string v) => ExactMoney.Parse(v, currency);
        SwapNetCandidate Candidate(string v) => new(Guid.NewGuid(), new(Guid.NewGuid(), 0, f.From, f.To, 1,
            f.Payment, Cash(v), Cash("0")), terms);
        var pay = Candidate("-300"); var receive = Candidate("350");
        var agreement = new CrossTradeNettingAgreement(Guid.NewGuid(), 1, terms.LegalEntity, terms.Counterparty,
            f.Payment.AddDays(-1), f.Payment.AddDays(1), [pay.TradeId, receive.TradeId]);
        SwapNetPlan Plan(string paid, string received, string total, DateTimeOffset? at = null,
            CrossTradeNettingAgreement? selected = null, SwapNetCandidate? other = null) =>
            CrossTradeSwapNetting.Calculate(selected ?? agreement, [pay, other ?? receive],
                [new(pay.Contribution.Id, Cash(paid)), new(receive.Contribution.Id, Cash(received))],
                Cash(total), at ?? f.Payment, CrossTradeSwapNetting.Policy);
        var full = Plan("-300", "350", "50");
        Equal(full.Cash.ToExactString(), "50");
        Equal(full.Remaining[0].Outstanding.ToExactString(), "0");
        var partial = Plan("-100", "120", "20");
        Equal(partial.Remaining[0].Outstanding.ToExactString(), "-200");
        Equal(partial.Remaining[1].Outstanding.ToExactString(), "230");
        if (!Plan("-200", "200", "0").IsNoncashDischarge) throw new Exception("Expected noncash discharge");
        Refused(() => Plan("-301", "350", "49"));
        Refused(() => Plan("-300", "350", "49"));
        Refused(() => Plan("-300", "350", "50", f.Payment.AddTicks(-10)));
        Refused(() => Plan("-300", "350", "50", selected: agreement with { TradeIds = [pay.TradeId] }));
        Refused(() => Plan("-300", "350", "50", selected: agreement with { Until = f.Payment }));
        Refused(() => Plan("-300", "350", "50", other: receive with { TradeId = pay.TradeId }));
        Refused(() => Plan("-300", "350", "50", other: receive with { Terms = terms with { Counterparty = new(catalog, Guid.NewGuid(), 1) } }));
        Refused(() => Plan("-300", "350", "50", other: receive with { Contribution = receive.Contribution with { DueAt = f.Payment.AddDays(1) } }));
        Refused(() => Plan("-300", "349.999", "49.999"));
        Console.WriteLine("PASS cross-trade netting: independent full, partial, zero and eligibility oracles");
    }
    static void Equal(string actual, string expected) { if (actual != expected) throw new Exception($"Expected {expected}, got {actual}"); }
    static void Refused(Action action) { try { action(); } catch (MarketDataException) { return; } throw new Exception("Expected refusal"); }
}
