using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;
namespace OpenEtrm.MarketData.Lng;

public enum LngCargoStage { Load = 1, Discharge }
public enum LngCertificateQuality { Conforming = 1, OffSpecification, Unassessed }
public enum LngCargoCashBasis { CertifiedEnergy = 1, FixedPerCargo }
public sealed record LngCargoCertificate(Guid Id, int Revision, Guid? PreviousId, LngCargoStage Stage, LngCargoQuantity Quantity,
    LngCertificateQuality Quality, DateTimeOffset CompletedAt, DateTimeOffset EffectiveAt, string Evidence);
public sealed record LngCertifiedCashComponent(Guid TradeId, Guid InstrumentId, int Slot, LngCargoStage Stage, LngCargoCashBasis Basis,
    PriceUnit Unit, ExactDecimal Rate, ExactDecimal Direction, int DecimalPlaces, DateTimeOffset DueAt);
public sealed record LngCargoCashDetermination(Guid Id, LngCertifiedCashComponent Terms, LngCargoCertificate Certificate,
    DateTimeOffset EffectiveAt, DateTimeOffset DueAt, int Ordinal, Guid? PreviousId, ExactMoney ExactTotal, Money RoundedTotal, Money Contribution);
public static class LngCargoCash
{
    public const string Profile = "fixed_certified_cargo_cash_v1";
    public static void ValidateCertificates(ImmutableArray<LngCargoCertificate> history)
    {
        if (history.IsDefault || history.Length > 10000) throw Error("lng_certificate_history", "Supply the explicitly selected certificate history.");
        var latest = new Dictionary<LngCargoStage, LngCargoCertificate>(); var ids = new HashSet<Guid>();
        foreach (var certificate in history)
        {
            RequireCertificate(certificate);
            latest.TryGetValue(certificate.Stage, out var prior);
            if (!ids.Add(certificate.Id) || certificate.Revision != (prior?.Revision ?? 0) + 1 || certificate.PreviousId != prior?.Id ||
                prior is not null && certificate.EffectiveAt < prior.EffectiveAt)
                throw Error("lng_certificate_history", "Keep a distinct contiguous correction chain for each load or discharge certificate.");
            latest[certificate.Stage] = certificate;
        }
    }
    public static LngCargoCashDetermination Determine(LngCertifiedCashComponent terms, LngCargoCertificate certificate,
        ImmutableArray<LngCargoCashDetermination> history, Guid id, DateTimeOffset effectiveAt, DateTimeOffset dueAt)
    {
        var previous = Read(terms, history);
        if (history.Any(d => d.Id == id)) throw Error("lng_cash_history", "A retried command returns its original determination.");
        return Append(terms, certificate, previous, id, effectiveAt, dueAt);
    }
    public static DocumentedCashState Reconcile(LngCertifiedCashComponent terms, ImmutableArray<LngCargoCashDetermination> history,
        ImmutableArray<DocumentedCashEvent> events, DateTimeOffset asOf)
    {
        _ = Read(terms, history);
        try
        {
            return DocumentedCashLedger.Reconcile(new(terms.Unit.Currency, terms.DecimalPlaces),
            [.. history.Select(d => new DocumentedCashObligation(d.Id, d.PreviousId, d.Contribution, d.EffectiveAt, d.DueAt))], events, asOf);
        }
        catch (MarketDataException ex) when (ex.Code.StartsWith("documented_cash_", StringComparison.Ordinal))
        { throw Error(ex.Code.Replace("documented_cash_", "lng_cash_", StringComparison.Ordinal), ex.Message); }
    }
    private static LngCargoCashDetermination? Read(LngCertifiedCashComponent terms, ImmutableArray<LngCargoCashDetermination> history)
    {
        RequireTerms(terms);
        if (history.IsDefault || history.Length > 10000) throw Error("lng_cash_history", "Supply the explicit retained component history.");
        LngCargoCashDetermination? previous = null; var ids = new HashSet<Guid>();
        foreach (var retained in history)
        {
            if (retained is null || retained.Terms != terms || !ids.Add(retained.Id))
                throw Error("lng_cash_history", "Retain the exact component and distinct determination identities.");
            var expected = Append(terms, retained.Certificate, previous, retained.Id, retained.EffectiveAt, retained.DueAt);
            if (retained != expected) throw Error("lng_cash_history", "The retained amounts and predecessor must reproduce from the original terms and certificate.");
            previous = retained;
        }
        return previous;
    }
    private static LngCargoCashDetermination Append(LngCertifiedCashComponent terms, LngCargoCertificate certificate,
        LngCargoCashDetermination? previous, Guid id, DateTimeOffset effectiveAt, DateTimeOffset dueAt)
    {
        RequireCertificate(certificate); RequireTime(effectiveAt); RequireTime(dueAt);
        if (id == Guid.Empty) throw Error("lng_cash_history", "Retain a distinct determination identity.");
        if (certificate.Stage != terms.Stage) throw Error("lng_cash_stage", "Use the certificate from the explicitly selected billable stage.");
        if (certificate.Quality != LngCertificateQuality.Conforming) throw Error("lng_cash_quality", "This profile requires conforming certified quality before cash determination.");
        if (certificate.Quantity.Energy.Specification != terms.Unit.Quantity)
            throw Error("lng_cash_terms", "Use the component's exact gross-energy specification.");
        if (effectiveAt < certificate.EffectiveAt || previous is not null && effectiveAt < previous.EffectiveAt)
            throw Error("lng_cash_time", "A determination follows its certificate and the preceding determination.");
        if (previous is not null && certificate.Revision <= previous.Certificate.Revision)
            throw Error("lng_cash_history", "A restatement selects a later certificate revision; it does not charge the cargo twice.");
        if (previous is null && dueAt != terms.DueAt)
            throw Error("lng_cash_due", "Initial settlement retains the explicitly booked due instant.");
        // This is full-cargo replacement, not a receipt allocation capped by
        // forecast quantity. A valid actual may exceed that unchanged forecast.
        var exact = ExactMoney.FromMoney(new(terms.Rate, terms.Unit.Currency)).Scale(terms.Direction);
        if (terms.Basis == LngCargoCashBasis.CertifiedEnergy) exact = exact.Scale(certificate.Quantity.Energy.Amount);
        var rounded = exact.ToMoney(new AmountFormat(terms.DecimalPlaces, CashTieRule.ToEven, false, false));
        return new(id, terms, certificate, effectiveAt, dueAt, (previous?.Ordinal ?? 0) + 1, previous?.Id, exact, rounded,
            new(rounded.Amount - (previous?.RoundedTotal.Amount ?? default), terms.Unit.Currency));
    }
    private static void RequireTerms(LngCertifiedCashComponent terms)
    {
        if (terms is null || terms.TradeId == Guid.Empty || terms.InstrumentId == Guid.Empty || terms.Slot is < 1 or > 3 ||
            !Enum.IsDefined(terms.Stage) || !Enum.IsDefined(terms.Basis) || terms.Unit is null ||
            terms.Unit.Multiplier != ExactDecimal.Parse("1") || terms.Unit.Currency.Revision != terms.Unit.Quantity.Revision ||
            terms.Direction != ExactDecimal.Parse("1") && terms.Direction != ExactDecimal.Parse("-1") || terms.DecimalPlaces is < 0 or > 12)
            throw Error("lng_cash_terms", "Retain the exact independently signed cash component, gross-energy unit and currency precision.");
        Money.RequireKey(terms.Unit.Currency); Money.RequireKey(terms.Unit.Quantity); RequireTime(terms.DueAt);
    }
    private static void RequireCertificate(LngCargoCertificate certificate)
    {
        if (certificate is null || certificate.Id == Guid.Empty || certificate.Revision < 1 ||
            (certificate.Revision == 1 ? certificate.PreviousId is not null : certificate.PreviousId is null || certificate.PreviousId == Guid.Empty) ||
            certificate.Quantity is null || !Enum.IsDefined(certificate.Stage) || !Enum.IsDefined(certificate.Quality) ||
            string.IsNullOrWhiteSpace(certificate.Evidence) || certificate.Evidence.Length > 4096)
            throw Error("lng_certificate_history", "Retain stage, original quantity, explicit conversion, quality, revision and evidence.");
        if (certificate.Stage == LngCargoStage.Load && certificate.Quantity.Conversion is not null)
            throw Error("lng_certificate_stage", "A load certificate uses direct gross energy; a discharge mass conversion cannot convert loaded mass.");
        RequireTime(certificate.CompletedAt); RequireTime(certificate.EffectiveAt);
        if (certificate.CompletedAt > certificate.EffectiveAt) throw Error("lng_certificate_time", "Record a completed custody measurement with its explicit effective time.");
    }
    private static void RequireTime(DateTimeOffset at)
    {
        if (!TradingInstant.IsSupported(at)) throw Error("lng_cash_time", "Retain a supported explicit UTC instant.");
    }
    private static MarketDataException Error(string code, string message) => new(code, message);
}
