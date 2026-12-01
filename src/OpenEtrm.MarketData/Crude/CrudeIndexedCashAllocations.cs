using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;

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
    public static CrudeIndexedCashState Reconcile(CrudeIndexedCashTerms terms,
        ImmutableArray<CrudeIndexedDetermination> determinations, ImmutableArray<CrudeIndexedCashEvent> events, DateTimeOffset asOf)
    {
        _ = Read(terms, determinations);
        if (events.IsDefault || events.Any(e => e is null)) throw Error("crude_indexed_history", "Supply explicit cash facts.");
        var facts = events.Select(e => e switch
        {
            CrudeIndexedDocument d => (DocumentedCashEvent)new DocumentedCashDocument(d.Id, d.Ordinal, d.EffectiveAt, d.Determinations, d.Adjusts),
            CrudeIndexedPayment p => new DocumentedCashPayment(p.Id, p.Ordinal, p.EffectiveAt, p.DeterminationId, p.Amount),
            CrudeIndexedAllocatedPayment p => new DocumentedCashAllocatedPayment(p.Id, p.Ordinal, p.EffectiveAt, p.Amount,
                p.Allocations.IsDefault ? default : [.. p.Allocations.Select(a => a is null ? null! : new DocumentedCashAllocation(a.DeterminationId, a.Amount))]),
            CrudeIndexedCreditApplication c => new DocumentedCashCreditApplication(c.Id, c.Ordinal, c.EffectiveAt, c.PayableId, c.ReceivableId, c.Amount),
            _ => throw Error("crude_indexed_history", "Select a supported cash fact.")
        }).ToImmutableArray();
        try
        {
            var result = DocumentedCashLedger.Reconcile(new(terms.Unit.Currency, terms.DecimalPlaces),
                [.. determinations.Select(d => new DocumentedCashObligation(d.Id, d.PreviousReceiptId, d.Contribution, d.EffectiveAt, d.DueAt))], facts, asOf);
            return new([.. result.Balances.Select(b => new CrudeIndexedBalance(b.DeterminationId, b.DocumentId, b.Amount, b.Paid, b.Applied, b.Open, b.DueAt))],
                result.Payable, result.Receivable, result.Paid, result.UnissuedPayable, result.UnissuedReceivable);
        }
        catch (MarketDataException ex) when (ex.Code.StartsWith("documented_cash_", StringComparison.Ordinal))
        { throw Error(ex.Code.Replace("documented_cash_", "crude_indexed_", StringComparison.Ordinal), ex.Message); }
    }
}
