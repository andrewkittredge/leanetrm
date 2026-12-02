using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Lng;

[EconomicDefinition("lng_certified_fee_terms_v1")]
public sealed record LngCertifiedFeeTerms
{
    [IdentityField] public string Role { get; }
    [IdentityField] public LngCargoStage Stage { get; }
    [IdentityField] public LngCargoCashBasis Basis { get; }
    public LngCertifiedFeeTerms(string role, LngCargoStage stage, LngCargoCashBasis basis)
    {
        if (!Enum.IsDefined(stage) || (role, basis) is not
            (("freight", LngCargoCashBasis.FixedPerCargo) or ("handling", LngCargoCashBasis.CertifiedEnergy)))
            throw new MarketDataException("lng_cash_contract", "Select fixed per-cargo freight or certified-energy handling and its own trigger stage.");
        Role = role; Stage = stage; Basis = basis;
    }
}

[EconomicDefinition("lng_certified_cash_contract_v1")]
public sealed record LngCertifiedCashContract
{
    [IdentityField] public LngCargoStage BillableStage { get; }
    [IdentityField] public string QuantityPolicy { get; }
    [IdentityField] public string DuePolicy { get; }
    [IdentityField] public string CorrectionDuePolicy { get; }
    [IdentityField] public string RoundingPolicy { get; }
    [IdentityField] public LngCargoStage TitleClause { get; }
    [IdentityField] public LngCargoStage RiskClause { get; }
    [IdentityField] public ImmutableArray<LngCertifiedFeeTerms> Fees { get; }
    public LngCertifiedCashContract(LngCargoStage billableStage, string quantityPolicy, string duePolicy, string correctionDuePolicy,
        string roundingPolicy, LngCargoStage titleClause, LngCargoStage riskClause, ImmutableArray<LngCertifiedFeeTerms> fees)
    {
        if (!Enum.IsDefined(billableStage) || !Enum.IsDefined(titleClause) || !Enum.IsDefined(riskClause) ||
            quantityPolicy != "full_cargo_certified_energy_v1" || duePolicy != "explicit_due_instant_v1" ||
            correctionDuePolicy != "explicit_per_determination_v1" || roundingPolicy != "currency_minor_units_to_even_v1" ||
            fees.IsDefault || fees.Length > 2 || fees.Any(f => f is null) || fees.Select(f => f.Role).Distinct().Count() != fees.Length)
            throw new MarketDataException("lng_cash_contract", "Select every certified cargo policy, independent title/risk clause and explicit fee list.");
        BillableStage = billableStage; QuantityPolicy = quantityPolicy; DuePolicy = duePolicy; CorrectionDuePolicy = correctionDuePolicy;
        RoundingPolicy = roundingPolicy; TitleClause = titleClause; RiskClause = riskClause; Fees = fees;
    }
    public ExactRatio? Ratio(int slot, Quantity forecast) => slot >= 2 && Fees[slot - 2].Basis == LngCargoCashBasis.FixedPerCargo
        ? new(ExactDecimal.WorkingScale, forecast.Amount.ScaledValue) : null;
}

// The new contract owns a fixed freight amount through an exact normalization
// ratio. It never approximates freight / forecast energy as a decimal rate.
[EconomicDefinition("certified_lng_instrument_v1")]
public sealed record CertifiedLngInstrument : SidedInstrument
{
    public PhysicalLngCargoSide Cargo => (PhysicalLngCargoSide)Sides[0].Side;
    [IdentityField] public LngIncoterms Incoterms { get; }
    [IdentityField] public LngCertifiedCashContract CashContract { get; }
    [IdentityField] public Quantity Forecast { get; }
    public override ReferenceKey Currency => Cargo.Currency;
    public override Quantity UnitQuantity => Cargo.UnitQuantity;
    public override DefinitionIdentity PricingBindingIdentity => Cargo.PricingBindingIdentity;
    internal override bool SupportsSettlement => false;
    public CertifiedLngInstrument(Guid id, PhysicalLngCargoSide cargo, FixedSide consideration, LngIncoterms incoterms,
        ExactDecimal physicalDirection, ExactDecimal cashDirection, LngCertifiedCashContract contract, Quantity forecast,
        ImmutableArray<SideMembership> fees) : base(id, Compose(cargo, consideration, physicalDirection, cashDirection, contract, forecast, fees))
    {
        if (incoterms is null || incoterms.Edition.Revision != cargo.Assignment.Key.Revision)
            throw new MarketDataException("lng_incoterms", "Retain the exact independent Incoterms selection.");
        Incoterms = incoterms; CashContract = contract; Forecast = forecast;
    }
    private static ImmutableArray<SideMembership> Compose(PhysicalLngCargoSide cargo, FixedSide consideration,
        ExactDecimal physicalDirection, ExactDecimal cashDirection, LngCertifiedCashContract contract, Quantity forecast, ImmutableArray<SideMembership> fees)
    {
        var main = PhysicalLngInstrument.Compose(cargo, consideration, physicalDirection, cashDirection);
        if (contract is null || forecast is null || forecast.Specification != cargo.UnitQuantity.Specification || forecast.Amount.CompareTo(default) <= 0 ||
            cargo.Assignment.Quote.Multiplier != ExactDecimal.Parse("1") || fees.IsDefault || fees.Length != contract.Fees.Length)
            throw new MarketDataException("lng_cash_contract", "Retain a positive exact forecast, unit quote multiplier and each selected fee Side.");
        var result = main.ToBuilder();
        for (var n = 0; n < fees.Length; n++)
        {
            var fee = fees[n];
            if (fee is null || fee.Side is not FixedSide cash || fee.QuantityRatio is not null)
                throw new MarketDataException("lng_cash_contract", "Each independent freight or handling obligation owns a fixed-price Side.");
            _ = PhysicalLngInstrument.Compose(cargo, cash, physicalDirection, fee.Coefficient);
            result.Add(new(cash, fee.Coefficient, contract.Ratio(n + 2, forecast)));
        }
        return result.ToImmutable();
    }
    public override void ValidateBinding(Quantity quantity, OpenEtrm.MarketData.Power.DeliveryCoverage? coverage)
    {
        base.ValidateBinding(quantity, coverage);
        if (quantity != Forecast) throw new MarketDataException("lng_quantity", "Retain this cargo's exact booked forecast; certificates do not amend it.");
    }
}

[EconomicDefinition("retained_certified_lng_member_v1")]
public sealed record RetainedCertifiedLngMember : IRetainedProgramMember
{
    [IdentityField] public RetainedLngMember Member { get; }
    [IdentityField] public ExactRatio? Ratio { get; }
    public Guid SideId => Member.SideId;
    public BookedSideProgram Program => Member.Program;
    public string ProgramDigest => Member.ProgramDigest;
    ExactDecimal IRetainedProgramMember.ValuationCoefficient => Member.Coefficient;
    ExactRatio? IRetainedProgramMember.ValuationRatio => Ratio;
    int? IRetainedProgramMember.ValuationSourceSlot => null;
    string? IRetainedProgramMember.ValuationQuantityPolicy => null;
    QuantityPart? IRetainedProgramMember.ValuationPart => null;
    Gas.OwnedQuantity? IRetainedProgramMember.ValuationOwned => null;
    Gas.ReportedBalanceFollow? IRetainedProgramMember.ValuationBalance => null;
    public RetainedCertifiedLngMember(Guid side, ExactDecimal coefficient, BookedSideProgram program, ExactRatio? ratio)
    { Member = new(side, coefficient, program); Ratio = ratio; }
}

[EconomicDefinition("retained_certified_lng_instrument_v1")]
public sealed record RetainedCertifiedLngInstrument : RetainedProgramInstrument<RetainedCertifiedLngMember>
{
    [IdentityField] public override ImmutableArray<RetainedCertifiedLngMember> Members { get; }
    [IdentityField] public LngValuationAssignment Assignment { get; }
    [IdentityField] public LngIncoterms Incoterms { get; }
    [IdentityField] public LngCertifiedCashContract CashContract { get; }
    [IdentityField] public Quantity Forecast { get; }
    public override ReferenceKey Currency => Assignment.Quote.Currency;
    public override Quantity UnitQuantity => new(ExactDecimal.Parse("1"), Assignment.Energy.Key);
    public override DefinitionIdentity PricingBindingIdentity => DefinitionIdentity.For(Assignment);
    public ImmutableArray<SchedulePriceTerm> ActivePrices => [new(ExactDecimal.Parse("1"), null, Assignment.Lookup)];
    public RetainedCertifiedLngInstrument(Guid id, LngValuationAssignment assignment, LngIncoterms incoterms,
        LngCertifiedCashContract contract, Quantity forecast, ImmutableArray<RetainedCertifiedLngMember> members)
        : base(id, members, new(ExactDecimal.Parse("1"), Required(assignment).Energy.Key), Required(assignment).Quote.Currency)
    {
        if (contract is null || forecast is null || forecast.Amount.CompareTo(default) <= 0 || forecast.Specification != assignment.Energy.Key ||
            assignment.Quote.Multiplier != ExactDecimal.Parse("1") || members.IsDefault || members.Length != 2 + contract.Fees.Length)
            throw new MarketDataException("lng_membership", "Retain the entire certified cargo contract and its independent cash Side programs.");
        _ = new RetainedLngInstrument(id, assignment, incoterms, [members[0].Member, members[1].Member]);
        for (var slot = 0; slot < members.Length; slot++)
        {
            if (members[slot].Ratio != contract.Ratio(slot, forecast)) throw new MarketDataException("lng_membership", "Fixed freight retains its exact booked normalization ratio.");
            if (slot >= 2) LngProgramContract.RequireCash(members[slot].Program.Document, assignment, members[0].Program.Document.Grids[0]);
        }
        Assignment = assignment; Incoterms = incoterms; CashContract = contract; Forecast = forecast; Members = members;
    }
    private static LngValuationAssignment Required(LngValuationAssignment? assignment) => assignment ??
        throw new MarketDataException("lng_membership", "Retain the exact LNG assignment.");
    public override void ValidateBinding(Quantity quantity, OpenEtrm.MarketData.Power.DeliveryCoverage? coverage)
    {
        base.ValidateBinding(quantity, coverage);
        if (quantity != Forecast) throw new MarketDataException("lng_quantity", "Retain this cargo's exact booked forecast; certificates do not amend it.");
    }
    public override UnitPricingContract Declare(UnitValuationContext context) => RetainedDeclaration(new(Id, "retained_certified_lng_side_pv_v1",
        PeriodPriceSelector.ProjectionAt(Assignment.Lookup, context.Snapshot) is { } request ? [request] : [],
        UnitQuantity.Specification, Currency)
    { Time = ValuationTimeDependency.Pinned, ScheduleIdentity = RetainedScheduleIdentity });
    protected override ScheduleMarketSources Sources(CurveBuild basis) => ScheduleMarketSources.ForPhysicalLng(basis, [Assignment]);
}
