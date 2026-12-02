using System.Collections.Immutable;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Lng;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCertifiedFeeInput([property: JsonRequired] string Role, [property: JsonRequired] string Stage,
    [property: JsonRequired] string Basis, [property: JsonRequired] string Amount, [property: JsonRequired] string Direction,
    [property: JsonRequired] string PaymentAt, [property: JsonRequired] SideCalendarPolicyInput CalendarPolicy);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCertifiedCashInput([property: JsonRequired] string BillableStage, [property: JsonRequired] string QuantityPolicy,
    [property: JsonRequired] string DuePolicy, [property: JsonRequired] string CorrectionDuePolicy, [property: JsonRequired] string RoundingPolicy,
    [property: JsonRequired] string TitleClause, [property: JsonRequired] string RiskClause, [property: JsonRequired] LngCertifiedFeeInput[] Fees);

public sealed partial class PhysicalLngStore
{
    internal static LngCargoStage Stage(string? stage) => stage switch
    {
        "load" => LngCargoStage.Load,
        "discharge" => LngCargoStage.Discharge,
        _ => throw Invalid("Choose the load or discharge stage explicitly.")
    };
    internal static LngCargoCashBasis CashBasis(string? basis) => basis switch
    {
        "fixed_per_cargo" => LngCargoCashBasis.FixedPerCargo,
        "certified_energy" => LngCargoCashBasis.CertifiedEnergy,
        _ => throw Invalid("Choose an admitted fee quantity basis explicitly.")
    };
    internal static LngCertifiedCashContract CashContract(PhysicalLngWriteRequest body)
    {
        var cash = body.CertifiedCash ?? throw Invalid("Select the complete certified LNG cash contract.");
        if (body.Profile != LngCargoCash.Profile || cash.Fees is null || cash.Fees.Any(f => f is null)) throw Invalid("Select an explicit fee list.");
        return new(Stage(cash.BillableStage), cash.QuantityPolicy, cash.DuePolicy, cash.CorrectionDuePolicy, cash.RoundingPolicy,
            Stage(cash.TitleClause), Stage(cash.RiskClause), [.. cash.Fees.Select(f => new LngCertifiedFeeTerms(f.Role, Stage(f.Stage), CashBasis(f.Basis)))]);
    }
    internal static ExactDecimal MemberDirection(PhysicalLngWriteRequest body, int slot) => slot switch
    {
        0 => Sign(body.Direction, true),
        1 => Sign(body.ConsiderationDirection),
        _ => Sign(body.CertifiedCash!.Fees[slot - 2].Direction)
    };
    internal static SidedInstrument Retain(Guid id, PhysicalLngWriteRequest body, LngValuationAssignment assignment, LngIncoterms incoterms,
        Quantity quantity, ImmutableArray<RetainedSideProgram> programs)
    {
        if (programs.IsDefault || !programs.Select(p => p.Slot).Order().SequenceEqual(Enumerable.Range(0, programs.Length))) throw Invalid("Retain every ordered LNG Side program.");
        if (body.Profile == Profile && body.CertifiedCash is null)
        {
            if (programs.Length != 2) throw Invalid("Retain exactly one forecast cargo and one fixed consideration.");
            return new RetainedLngInstrument(id, assignment, incoterms, [..programs.OrderBy(p=>p.Slot).Select(p=>
                new RetainedLngMember(p.SideId,MemberDirection(body,p.Slot),p.Program))]);
        }
        var contract = CashContract(body);
        if (programs.Length != 2 + contract.Fees.Length) throw Invalid("Retain the cargo, consideration and each explicitly selected fee.");
        return new RetainedCertifiedLngInstrument(id, assignment, incoterms, contract, quantity, [..programs.OrderBy(p=>p.Slot).Select(p=>
            new RetainedCertifiedLngMember(p.SideId,MemberDirection(body,p.Slot),p.Program,contract.Ratio(p.Slot,quantity)))]);
    }
}
