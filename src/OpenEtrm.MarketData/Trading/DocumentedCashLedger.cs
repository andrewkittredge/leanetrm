using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

public sealed record DocumentedCashTerms(ReferenceKey Currency, int DecimalPlaces);
public sealed record DocumentedCashObligation(Guid Id, Guid? PreviousId, Money Contribution, DateTimeOffset EffectiveAt, DateTimeOffset DueAt);
public abstract record DocumentedCashEvent(Guid Id, int Ordinal, DateTimeOffset EffectiveAt);
public sealed record DocumentedCashDocument(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    ImmutableArray<Guid> Determinations, ImmutableArray<Guid> Adjusts) : DocumentedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record DocumentedCashPayment(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    Guid DeterminationId, Money Amount) : DocumentedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record DocumentedCashAllocation(Guid DeterminationId, Money Amount);
public sealed record DocumentedCashAllocatedPayment(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    Money Amount, ImmutableArray<DocumentedCashAllocation> Allocations) : DocumentedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record DocumentedCashCreditApplication(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    Guid PayableId, Guid ReceivableId, Money Amount) : DocumentedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record DocumentedCashBalance(Guid DeterminationId, Guid? DocumentId, Money Amount, Money Paid, Money Applied,
    Money Open, DateTimeOffset DueAt);
public sealed record DocumentedCashState(ImmutableArray<DocumentedCashBalance> Balances,
    Money Payable, Money Receivable, Money Paid, Money UnissuedPayable, Money UnissuedReceivable);

public static class DocumentedCashLedger
{
    // Crude indexed settlement and LNG certified cargo cash share these document
    // and allocation rules. Each caller supplies one authorized component/currency.
    // This consumes facts selected by the authorized temporal reader. Neither
    // document issue nor credit application creates a second entitlement or cash.
    public static DocumentedCashState Reconcile(DocumentedCashTerms terms,
        ImmutableArray<DocumentedCashObligation> determinations, ImmutableArray<DocumentedCashEvent> events,
        DateTimeOffset asOf)
    {
        if (terms is null || terms.DecimalPlaces is < 0 or > 12) throw Error("documented_cash_terms", "Select exact currency precision.");
        Money.RequireKey(terms.Currency); RequireTime(asOf);
        if (determinations.IsDefault || determinations.Length > 10000 || determinations.Any(d => d is null || d.Id == Guid.Empty ||
            d.Contribution is null || d.Contribution.Currency != terms.Currency || Round(terms, ExactMoney.FromMoney(d.Contribution)) != d.Contribution) ||
            determinations.Select(d => d.Id).Distinct().Count() != determinations.Length)
            throw Error("documented_cash_history", "Supply distinct rounded obligations in one component and currency.");
        foreach (var obligation in determinations) { RequireTime(obligation.EffectiveAt); RequireTime(obligation.DueAt); }
        if (events.IsDefault || events.Length > 10000 || events.Any(e => e is null || e.Id == Guid.Empty) ||
            events.Select(e => e.Id).Distinct().Count() != events.Length || events.Any(e => determinations.Any(d => d.Id == e.Id)))
            throw Error("documented_cash_history", "Supply distinct durable cash facts in their accepted sequence.");
        if (determinations.Any(d => d.EffectiveAt > asOf))
            throw Error("documented_cash_time", "Determinations must be effective within the selected context.");
        var byId = determinations.ToDictionary(d => d.Id);
        var documents = new Dictionary<Guid, Guid>();
        var paid = new Dictionary<Guid, ExactDecimal>();
        var applied = new Dictionary<Guid, ExactDecimal>();
        ExactDecimal Open(Guid id) => byId[id].Contribution.Amount - paid.GetValueOrDefault(id) - applied.GetValueOrDefault(id);
        void Pay(Guid id, Money amount)
        {
            if (!documents.ContainsKey(id) || !CashPrecision(terms, amount) || !Fits(amount.Amount, Open(id)))
                throw Error("documented_cash_payment", "A signed cash payment requires a documented open obligation in its currency and cannot exceed it.");
            paid[id] = paid.GetValueOrDefault(id) + amount.Amount;
        }
        DateTimeOffset? previousAt = null;
        for (var n = 0; n < events.Length; n++)
        {
            var fact = events[n]; RequireTime(fact.EffectiveAt);
            if (fact.Ordinal != n + 1) throw Error("documented_cash_history", "Cash facts require their exact contiguous accepted sequence.");
            if (fact.EffectiveAt > asOf || previousAt is { } previous && fact.EffectiveAt < previous)
                throw Error("documented_cash_time", "Cash events must remain chronological within the selected effective context.");
            previousAt = fact.EffectiveAt;
            switch (fact)
            {
                case DocumentedCashDocument document:
                    RequireIds(document.Determinations, false); RequireIds(document.Adjusts, true);
                    var adjustments = new HashSet<Guid>();
                    var included = document.Determinations.ToHashSet();
                    foreach (var id in document.Determinations)
                    {
                        if (!byId.TryGetValue(id, out var determination) || documents.ContainsKey(id) || determination.EffectiveAt > fact.EffectiveAt)
                            throw Error("documented_cash_document", "A document covers each accepted contribution at most once, after determination.");
                        if (determination.PreviousId is { } predecessor && !included.Contains(predecessor))
                        {
                            if (!documents.TryGetValue(predecessor, out var original))
                                throw Error("documented_cash_document", "Issue the preceding receipt determination before or on the same document as its correction.");
                            adjustments.Add(original);
                        }
                    }
                    if (!adjustments.SetEquals(document.Adjusts))
                        throw Error("documented_cash_document", "Retain precisely the issued documents whose receipt contributions are adjusted.");
                    foreach (var id in document.Determinations) documents.Add(id, document.Id);
                    break;
                case DocumentedCashPayment payment:
                    Pay(payment.DeterminationId, payment.Amount);
                    break;
                case DocumentedCashAllocatedPayment payment:
                    if (!CashPrecision(terms, payment.Amount) || payment.Allocations.IsDefaultOrEmpty || payment.Allocations.Length > 128 ||
                        payment.Allocations.Any(a => a is null || !CashPrecision(terms, a.Amount) || a.Amount.Amount.CompareTo(default) != payment.Amount.Amount.CompareTo(default)) ||
                        payment.Allocations.Select(a => a.DeterminationId).Distinct().Count() != payment.Allocations.Length ||
                        payment.Allocations.Aggregate(default(ExactDecimal), (sum, a) => sum + a.Amount.Amount) != payment.Amount.Amount)
                        throw Error("documented_cash_payment", "Retain one to 128 distinct same-sign obligation allocations that exactly conserve this external payment in its currency.");
                    foreach (var allocation in payment.Allocations) Pay(allocation.DeterminationId, allocation.Amount);
                    break;
                case DocumentedCashCreditApplication credit:
                    if (credit.PayableId == credit.ReceivableId || !documents.ContainsKey(credit.PayableId) || !documents.ContainsKey(credit.ReceivableId) ||
                        !CashPrecision(terms, credit.Amount) || credit.Amount.Amount.CompareTo(default) <= 0 ||
                        !Fits(default(ExactDecimal) - credit.Amount.Amount, Open(credit.PayableId)) || !Fits(credit.Amount.Amount, Open(credit.ReceivableId)))
                        throw Error("documented_cash_credit", "Apply an explicit positive amount between documented opposing obligations in this trade and component, within both balances.");
                    applied[credit.PayableId] = applied.GetValueOrDefault(credit.PayableId) - credit.Amount.Amount;
                    applied[credit.ReceivableId] = applied.GetValueOrDefault(credit.ReceivableId) + credit.Amount.Amount;
                    break;
                default:
                    throw Error("documented_cash_history", "Select a supported document, external payment or reviewed credit application.");
            }
        }
        Money M(ExactDecimal value) => new(value, terms.Currency);
        var balances = determinations.Select(d => new DocumentedCashBalance(d.Id, documents.TryGetValue(d.Id, out var document) ? document : null,
            d.Contribution, M(paid.GetValueOrDefault(d.Id)), M(applied.GetValueOrDefault(d.Id)), M(Open(d.Id)), d.DueAt)).ToImmutableArray();
        Money Total(Func<DocumentedCashBalance, bool> include, Func<DocumentedCashBalance, Money> value) =>
            M(balances.Where(include).Aggregate(default(ExactDecimal), (sum, b) => sum + value(b).Amount));
        return new(balances, Total(b => b.DocumentId is not null && b.Open.Amount.CompareTo(default) < 0, b => b.Open),
            Total(b => b.DocumentId is not null && b.Open.Amount.CompareTo(default) > 0, b => b.Open), Total(_ => true, b => b.Paid),
            Total(b => b.DocumentId is null && b.Open.Amount.CompareTo(default) < 0, b => b.Open),
            Total(b => b.DocumentId is null && b.Open.Amount.CompareTo(default) > 0, b => b.Open));
    }

    private static bool CashPrecision(DocumentedCashTerms terms, Money? amount) =>
        amount is not null && amount.Currency == terms.Currency && amount.Amount != default && Round(terms, ExactMoney.FromMoney(amount)) == amount;
    private static bool Fits(ExactDecimal amount, ExactDecimal open) =>
        amount != default && amount.CompareTo(default) == open.CompareTo(default) &&
        Magnitude(amount).CompareTo(Magnitude(open)) <= 0;
    private static void RequireIds(ImmutableArray<Guid> ids, bool allowEmpty)
    {
        if (ids.IsDefault || !allowEmpty && ids.IsEmpty || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw Error("documented_cash_document", "Retain explicit distinct determination and adjustment-document identities.");
    }
    private static ExactDecimal Magnitude(ExactDecimal value) => value.CompareTo(default) < 0 ? default(ExactDecimal) - value : value;
    private static Money Round(DocumentedCashTerms terms, ExactMoney value) => value.ToMoney(new AmountFormat(terms.DecimalPlaces, CashTieRule.ToEven, false, false));
    private static void RequireTime(DateTimeOffset at) { if (!TradingInstant.IsSupported(at)) throw Error("documented_cash_time", "Retain a supported explicit UTC instant."); }
    private static MarketDataException Error(string code, string message) => new(code, message);
}
