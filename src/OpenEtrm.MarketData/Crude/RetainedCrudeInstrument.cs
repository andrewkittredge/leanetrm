using System.Collections.Immutable;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Crude;

[EconomicDefinition("retained_crude_member_v1")]
public sealed record RetainedCrudeMember : IRetainedProgramMember
{
    public Guid SideId { get; }
    public BookedSideProgram Program { get; }
    [IdentityField] public ExactDecimal Coefficient { get; }
    [IdentityField] public string ProgramDigest { get; }
    ExactDecimal IRetainedProgramMember.ValuationCoefficient => Coefficient;
    OpenEtrm.Shared.Numerics.ExactRatio? IRetainedProgramMember.ValuationRatio => null;
    int? IRetainedProgramMember.ValuationSourceSlot => null;
    string? IRetainedProgramMember.ValuationQuantityPolicy => null;
    QuantityPart? IRetainedProgramMember.ValuationPart => null;
    Gas.OwnedQuantity? IRetainedProgramMember.ValuationOwned => null;
    Gas.ReportedBalanceFollow? IRetainedProgramMember.ValuationBalance => null;

    public RetainedCrudeMember(Guid sideId, ExactDecimal coefficient, BookedSideProgram program)
    {
        if (sideId == Guid.Empty || program is null ||
            (coefficient != ExactDecimal.Parse("1") && coefficient != ExactDecimal.Parse("-1")))
            throw new MarketDataException("crude_membership", "Retained crude memberships require an exact side program and explicit unit direction.");
        SideId = sideId;
        Coefficient = coefficient;
        Program = program;
        ProgramDigest = BookedSideProgram.Digest(program.Write());
    }
}

// Genuine Sides execute the exact booked programs without replacement generators.
[EconomicDefinition("retained_crude_instrument_v1")]
public sealed record RetainedCrudeInstrument : RetainedProgramInstrument<RetainedCrudeMember>
{
    [IdentityField] public override ImmutableArray<RetainedCrudeMember> Members { get; }
    [IdentityField] public CrudeValuationAssignment Assignment { get; }
    [IdentityField] public ImmutableArray<AssessmentPriceLookup> Assessments { get; }
    public ImmutableArray<SchedulePriceTerm> ActivePrices => [new(ExactDecimal.Parse("1"), null, Assignment.Lookup),
        ..Assessments.Select(SchedulePriceTerm.FromAssessment)];
    public override ReferenceKey Currency => Assignment.Quote.Currency;
    public override Quantity UnitQuantity => new(ExactDecimal.Parse("1"), Assignment.Quantity.Key);
    public override DefinitionIdentity PricingBindingIdentity => DefinitionIdentity.For(Assignment);

    public RetainedCrudeInstrument(Guid id, CrudeValuationAssignment assignment, ImmutableArray<RetainedCrudeMember> members,
        ImmutableArray<AssessmentPriceLookup> assessments = default) : base(id, members, new(ExactDecimal.Parse("1"), Required(assignment).Quantity.Key), Required(assignment).Quote.Currency)
    {
        if (assignment is null || members.IsDefault || members.Length is < 2 or > 3 || members.Any(m => m is null) ||
            members[0].Program.Document.Family != "crude" ||
            members[1].Program.Document.Family != (assessments.IsDefaultOrEmpty ? "fixed" : "crude_assessment") ||
            members.Skip(2).Any(m => m.Program.Document.Family != "fixed"))
            throw new MarketDataException("crude_membership", "Select one retained crude delivery, fixed consideration and optional fixed handling fee.");
        Assignment = assignment;
        Members = members;
        Assessments = assessments.IsDefault ? [] : assessments;
        if (!Assessments.IsEmpty)
        {
            var inputs = members[1].Program.Document.Instructions.Where(i => i.Output.Operation == AssessmentScheduleSource.Operation).ToArray();
            if (inputs.Length != Assessments.Length || Assessments.Any(a => a is null) ||
                members[0].Coefficient != ExactDecimal.Parse("1") || members[1].Coefficient != ExactDecimal.Parse("-1") ||
                inputs.Where((i, n) => !AssessmentScheduleSource.Matches(i, Assessments[n])).Any())
                throw new MarketDataException("crude_membership", "The indexed purchase must retain its exact complete ordered assessment sources and membership signs.");
        }
    }

    private static CrudeValuationAssignment Required(CrudeValuationAssignment? assignment) => assignment ??
        throw new MarketDataException("crude_membership", "Select the exact retained source assignment before constructing its Side definitions.");

    public override void ValidateBinding(Quantity quantity, OpenEtrm.MarketData.Power.DeliveryCoverage? coverage)
    {
        base.ValidateBinding(quantity, coverage);
        if (quantity is null || quantity.Specification != UnitQuantity.Specification || quantity.Amount.CompareTo(default) <= 0)
            throw new MarketDataException("crude_quantity", "Select a positive total in the exact retained standard-volume specification.");
    }

    public override UnitPricingContract Declare(UnitValuationContext context) => RetainedDeclaration(new(Id, Assessments.IsEmpty ? "retained_crude_side_pv_v2" : "retained_indexed_crude_side_pv_v1",
        SidePaymentSchedule.PriceDependencies(ActivePrices, context.Snapshot),
        UnitQuantity.Specification, Currency)
    { Time = ValuationTimeDependency.Pinned, ScheduleIdentity = RetainedScheduleIdentity });

    protected override ScheduleMarketSources Sources(CurveBuild basis) => ScheduleMarketSources.ForPhysicalCrude(basis, [Assignment], Assessments);
}
