using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Crude;

public abstract record CrudeIndexedCashEvent(Guid Id, int Ordinal, DateTimeOffset EffectiveAt);
public sealed record CrudeIndexedDocument(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    ImmutableArray<Guid> Determinations, ImmutableArray<Guid> Adjusts) : CrudeIndexedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record CrudeIndexedPayment(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    Guid DeterminationId, Money Amount) : CrudeIndexedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record CrudeIndexedPaymentAllocation(Guid DeterminationId, Money Amount);
public sealed record CrudeIndexedAllocatedPayment(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    Money Amount, ImmutableArray<CrudeIndexedPaymentAllocation> Allocations) : CrudeIndexedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record CrudeIndexedCreditApplication(Guid Id, int Ordinal, DateTimeOffset EffectiveAt,
    Guid PayableId, Guid ReceivableId, Money Amount) : CrudeIndexedCashEvent(Id, Ordinal, EffectiveAt);
public sealed record CrudeIndexedBalance(Guid DeterminationId, Guid? DocumentId, Money Amount, Money Paid, Money Applied,
    Money Open, DateTimeOffset DueAt);
public sealed record CrudeIndexedCashState(ImmutableArray<CrudeIndexedBalance> Balances,
    Money Payable, Money Receivable, Money Paid, Money UnissuedPayable, Money UnissuedReceivable);

public static partial class CrudeIndexedCash
{
    // This consumes facts selected by the authorized temporal reader. Neither
    // document issue nor credit application creates a second entitlement or cash.
    public static CrudeIndexedCashState Reconcile(CrudeIndexedCashTerms terms,
        ImmutableArray<CrudeIndexedDetermination> determinations, ImmutableArray<CrudeIndexedCashEvent> events,
        DateTimeOffset asOf)
    {
        _ = Read(terms, determinations); RequireTime(asOf);
        if (events.IsDefault || events.Length > 10000 || events.Any(e => e is null || e.Id == Guid.Empty) ||
            events.Select(e => e.Id).Distinct().Count() != events.Length || events.Any(e => determinations.Any(d => d.Id == e.Id)))
            throw Error("crude_indexed_history", "Supply distinct durable cash facts in their accepted sequence.");
        if (determinations.Any(d => d.EffectiveAt > asOf))
            throw Error("crude_indexed_time", "Determinations must be effective within the selected context.");
        var byId = determinations.ToDictionary(d => d.Id);
        var documents = new Dictionary<Guid, Guid>();
        var paid = new Dictionary<Guid, ExactDecimal>();
        var applied = new Dictionary<Guid, ExactDecimal>();
        ExactDecimal Open(Guid id) => byId[id].Contribution.Amount - paid.GetValueOrDefault(id) - applied.GetValueOrDefault(id);
        void Pay(Guid id, Money amount)
        {
            if (!documents.ContainsKey(id) || !CashPrecision(terms, amount) || !Fits(amount.Amount, Open(id)))
                throw Error("crude_indexed_payment", "A signed cash payment requires a documented open obligation in its currency and cannot exceed it.");
            paid[id] = paid.GetValueOrDefault(id) + amount.Amount;
        }
        DateTimeOffset? previousAt = null;
        for (var n = 0; n < events.Length; n++)
        {
            var fact = events[n]; RequireTime(fact.EffectiveAt);
            if (fact.Ordinal != n + 1) throw Error("crude_indexed_history", "Cash facts require their exact contiguous accepted sequence.");
            if (fact.EffectiveAt > asOf || previousAt is { } previous && fact.EffectiveAt < previous)
                throw Error("crude_indexed_time", "Cash events must remain chronological within the selected effective context.");
            previousAt = fact.EffectiveAt;
            switch (fact)
            {
                case CrudeIndexedDocument document:
                    RequireIds(document.Determinations, false); RequireIds(document.Adjusts, true);
                    var adjustments = new HashSet<Guid>();
                    var included = document.Determinations.ToHashSet();
                    foreach (var id in document.Determinations)
                    {
                        if (!byId.TryGetValue(id, out var determination) || documents.ContainsKey(id) || determination.EffectiveAt > fact.EffectiveAt)
                            throw Error("crude_indexed_document", "A document covers each accepted contribution at most once, after determination.");
                        if (determination.PreviousReceiptId is { } predecessor && !included.Contains(predecessor))
                        {
                            if (!documents.TryGetValue(predecessor, out var original))
                                throw Error("crude_indexed_document", "Issue the preceding receipt determination before or on the same document as its correction.");
                            adjustments.Add(original);
                        }
                    }
                    if (!adjustments.SetEquals(document.Adjusts))
                        throw Error("crude_indexed_document", "Retain precisely the issued documents whose receipt contributions are adjusted.");
                    foreach (var id in document.Determinations) documents.Add(id, document.Id);
                    break;
                case CrudeIndexedPayment payment:
                    Pay(payment.DeterminationId, payment.Amount);
                    break;
                case CrudeIndexedAllocatedPayment payment:
                    if (!CashPrecision(terms, payment.Amount) || payment.Allocations.IsDefaultOrEmpty || payment.Allocations.Length > 128 ||
                        payment.Allocations.Any(a => a is null || !CashPrecision(terms, a.Amount) || a.Amount.Amount.CompareTo(default) != payment.Amount.Amount.CompareTo(default)) ||
                        payment.Allocations.Select(a => a.DeterminationId).Distinct().Count() != payment.Allocations.Length ||
                        payment.Allocations.Aggregate(default(ExactDecimal), (sum, a) => sum + a.Amount.Amount) != payment.Amount.Amount)
                        throw Error("crude_indexed_payment", "Retain one to 128 distinct same-sign obligation allocations that exactly conserve this external payment in its currency.");
                    foreach (var allocation in payment.Allocations) Pay(allocation.DeterminationId, allocation.Amount);
                    break;
                case CrudeIndexedCreditApplication credit:
                    if (credit.PayableId == credit.ReceivableId || !documents.ContainsKey(credit.PayableId) || !documents.ContainsKey(credit.ReceivableId) ||
                        !CashPrecision(terms, credit.Amount) || credit.Amount.Amount.CompareTo(default) <= 0 ||
                        !Fits(default(ExactDecimal) - credit.Amount.Amount, Open(credit.PayableId)) || !Fits(credit.Amount.Amount, Open(credit.ReceivableId)))
                        throw Error("crude_indexed_credit", "Apply an explicit positive amount between documented opposing obligations in this trade and component, within both balances.");
                    applied[credit.PayableId] = applied.GetValueOrDefault(credit.PayableId) - credit.Amount.Amount;
                    applied[credit.ReceivableId] = applied.GetValueOrDefault(credit.ReceivableId) + credit.Amount.Amount;
                    break;
                default:
                    throw Error("crude_indexed_history", "Select a supported document, external payment or reviewed credit application.");
            }
        }
        Money M(ExactDecimal value) => new(value, terms.Unit.Currency);
        var balances = determinations.Select(d => new CrudeIndexedBalance(d.Id, documents.TryGetValue(d.Id, out var document) ? document : null,
            d.Contribution, M(paid.GetValueOrDefault(d.Id)), M(applied.GetValueOrDefault(d.Id)), M(Open(d.Id)), d.DueAt)).ToImmutableArray();
        Money Total(Func<CrudeIndexedBalance, bool> include, Func<CrudeIndexedBalance, Money> value) =>
            M(balances.Where(include).Aggregate(default(ExactDecimal), (sum, b) => sum + value(b).Amount));
        return new(balances, Total(b => b.DocumentId is not null && b.Open.Amount.CompareTo(default) < 0, b => b.Open),
            Total(b => b.DocumentId is not null && b.Open.Amount.CompareTo(default) > 0, b => b.Open), Total(_ => true, b => b.Paid),
            Total(b => b.DocumentId is null && b.Open.Amount.CompareTo(default) < 0, b => b.Open),
            Total(b => b.DocumentId is null && b.Open.Amount.CompareTo(default) > 0, b => b.Open));
    }

    private static bool CashPrecision(CrudeIndexedCashTerms terms, Money? amount) =>
        amount is not null && amount.Currency == terms.Unit.Currency && amount.Amount != default && Round(terms, ExactMoney.FromMoney(amount)) == amount;
    private static bool Fits(ExactDecimal amount, ExactDecimal open) =>
        amount != default && amount.CompareTo(default) == open.CompareTo(default) &&
        CrudePhysicalCashRules.Magnitude(amount).CompareTo(CrudePhysicalCashRules.Magnitude(open)) <= 0;
    private static void RequireIds(ImmutableArray<Guid> ids, bool allowEmpty)
    {
        if (ids.IsDefault || !allowEmpty && ids.IsEmpty || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw Error("crude_indexed_document", "Retain explicit distinct determination and adjustment-document identities.");
    }
}
