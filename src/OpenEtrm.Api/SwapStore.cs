using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.CustomCurves;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.Api;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapPaymentInput(string? Frequency, string? Rule, int? Days, int? DayOfMonth, string? DayBasis, string? ShortMonth, string? Adjustment, string? Calendar, string? Implementation);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapFixedInput(string? Price, string? Currency, string? DeliveryFrom, string? DeliveryTo, string? PaymentAt = null, SwapPaymentInput? PaymentSchedule = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SideCalendarPolicyInput? CalendarPolicy { get; init; }
}
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record CustomCurveProjectionInput(Guid CatalogId, Guid CurveId, int Version, string OutputNode,
 [property: System.Text.Json.Serialization.JsonRequired] int? Position, string Selection, string Implementation)
{
    public CustomCurveProjectionBinding ToBinding() => new(CatalogId, CurveId, Version, OutputNode, Position, Selection, Implementation);
    public static CustomCurveProjectionInput FromBinding(CustomCurveProjectionBinding b) => new(b.CatalogId, b.CurveId, b.Version, b.OutputNode, b.Position, b.Selection, b.Implementation);
}
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapFloatingInput(string? Curve, string? Index, string? Currency, string? DeliveryFrom, string? DeliveryTo, string? FirstFixingAt = null, string? PaymentAt = null, string? Averaging = null, SwapPaymentInput? PaymentSchedule = null, string? ResetFrequency = null, string? AveragingMethod = null, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] CustomCurveProjectionInput? CustomProjection = null, string? Spread = null, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SwapObservationScheduleInput? ObservationSchedule = null, [property: System.Text.Json.Serialization.JsonRequired] PriceSettlementInput? Settlement = null, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SwapContractObservationsInput? ContractObservations = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SideCalendarPolicyInput? CalendarPolicy { get; init; }
}
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapWriteRequest(Guid SnapshotId, string? Convention, string? KnowledgeMode, Guid OperationId, Guid BookId, string? ExecutedAt,
 string? Quantity, string? FixedCoefficient, bool? Discounting, SwapFixedInput? Fixed, SwapFloatingInput? Floating,
 Guid? TradeId = null, int? ExpectedRevision = null, string? EffectiveAt = null, string? Reason = null, Guid DefinitionRevisionId = default, string? Commodity = null, Guid? TraderId = null, int? TraderRevision = null, string? Memo = null, string? TradeDate = null, Guid? LegalEntityId = null, int? LegalEntityRevision = null, Guid? CounterpartyId = null, int? CounterpartyRevision = null, SwapFloatingInput? FirstFloating = null, string? SwapType = null, string? FirstCoefficient = null, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SwapScheduledInput? Scheduled = null);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapEditorRequest(FuturesReadRequest Context, Guid TradeId, int? Revision);

public sealed partial class SwapStore(PreviewDatabase database)
{
    private PreviewManifest manifest => database.Manifest;
    public const string Convention = "independent_side_financial_swap_v2";
    private static MarketDataException Error(string code, string text) => new(code, text);
    private static string Required(string? value) => !string.IsNullOrWhiteSpace(value) ? value : throw Error("swap_input", "Supply every selected swap term explicitly.");
    private static DateOnly Date(string? value) => DateWorkspace.Date(Required(value));
    private static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static T One<T>(IEnumerable<T> source)
    { var rows = source.Take(2).ToArray(); return rows.Length == 1 ? rows[0] : throw Error("swap_definition", "An exact side reference is missing or ambiguous."); }
    private static string Exact(ExactMoney value) => value.ToExactString();
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private PaymentRule Payment(PreviewData data, SwapPaymentInput input, SideCalendarPolicy policy)
    {
        if (input.Calendar is not null) throw Error("side_calendar_conflict", "Select the payment calendar in the Side policy, not inside a period rule.");
        var binding = policy.For(CalendarPurpose.Payment);
        PaymentCalendar? calendar = input.DayBasis == "business_days" || input.Adjustment != "unadjusted" ? new(binding.Key, binding.BusinessDays) : null;
        return new(SwapPaymentOptions.Parse(SwapPaymentOptions.Frequencies, input.Frequency), SwapPaymentOptions.Parse(SwapPaymentOptions.Rules, input.Rule),
         input.Days, input.DayOfMonth, input.DayBasis is null ? null : SwapPaymentOptions.Parse(SwapPaymentOptions.DayBases, input.DayBasis),
         input.ShortMonth is null ? null : SwapPaymentOptions.Parse(SwapPaymentOptions.ShortMonths, input.ShortMonth),
         SwapPaymentOptions.Parse(SwapPaymentOptions.Adjustments, input.Adjustment), calendar, Required(input.Implementation));
    }
    public static string? PaymentCalendarCode(string? value) => value is null || !string.IsNullOrWhiteSpace(value) ? value :
     throw Error("payment_calendar", "Choose the payment calendar that the business-day basis or date adjustment uses.");
    private static string Sampling(SwapFloatingInput input)
    {
        if (input.Averaging is not null) throw Error("swap_averaging", "Supply one explicit sampling definition.");
        return SwapObservationCompatibility.Parse(input.ResetFrequency, input.AveragingMethod) switch
        { FloatingAveraging.MonthlyIndexPrice => "monthly_index_price", FloatingAveraging.CalendarDayArithmetic => "calendar_day_arithmetic", _ => input.AveragingMethod! };
    }
    private static string Coefficient(SwapWriteRequest body) => Required(body.FirstFloating is null ? body.FixedCoefficient : body.FirstCoefficient);
    private static void RequireSideKinds(SwapWriteRequest body)
    {
        if (body.FirstFloating is null ? body.Fixed is null || body.FirstCoefficient is not null || body.SwapType is not (null or "financial_fixed_floating") :
         body.Fixed is not null || body.FixedCoefficient is not null || body.SwapType != "financial_floating_floating")
            throw Error("swap_input", "Choose a supported swap type with its explicit independent sides and first-side direction.");
    }
    private void RequireWriteRules(PreviewData data, SwapWriteRequest body)
    {
        RequireSideKinds(body);
        if (new[] { body.FirstFloating, body.Floating }.OfType<SwapFloatingInput>().Any(side => side.ContractObservations is not null))
            throw Error("contract_observation_scope", "Contract observations require an explicit scheduled swap.");
        if (body.Floating?.Spread is null || body.FirstFloating is { } first && first.Spread is null) throw Error("swap_input", "Choose an explicit fixed spread on each floating side; use zero for no spread.");
        if (body.Floating is null || body.Fixed is { } a && (a.PaymentAt is not null || a.PaymentSchedule is null) ||
         new[] { body.FirstFloating, body.Floating }.OfType<SwapFloatingInput>().Any(b => b.PaymentAt is not null || b.PaymentSchedule is null || b.Averaging is not null) || string.IsNullOrWhiteSpace(body.Commodity))
            throw Error("swap_input", "Select commodity, independent payment rules, reset frequency and averaging method; payment dates are generated by the backend.");
        if (new[] { body.FirstFloating, body.Floating }.OfType<SwapFloatingInput>().Any(side => side.FirstFixingAt is not null)) throw Error("swap_fixing_read_only", "Fixing dates come from the selected index convention and cannot be supplied as trade terms.");
        _ = One(data.References["commodities"].Where(c => c.Text("code") == body.Commodity));
    }
    private FloatingSide ResolveFloating(PreviewData data, SwapFloatingInput b, string? commodity, Guid? id, string sideLabel = "Floating side")
    {
        if (b.ContractObservations is not null) throw Error("contract_observation_scope", "Contract observations require an explicit scheduled swap.");
        var parameters = ResolveFloatingPeriod(data, b, commodity, sideLabel: sideLabel);
        return new(id ?? Guid.NewGuid(), parameters.Settlement!, parameters.Quote, parameters.UnitQuantity, [parameters.Period], parameters.CalendarPolicy);
    }
    private ResolvedFloatingSwapPeriod ResolveFloatingPeriod(PreviewData data, SwapFloatingInput b, string? commodity, JsonElement? retained = null, SideCalendarPolicy? parentPolicy = null, string sideLabel = "Floating side")
    {
        var policy = parentPolicy ?? SideCalendarPolicies.Resolve(data, b.CalendarPolicy, sideLabel);
        if (parentPolicy is not null && b.CalendarPolicy is not null) throw Error("side_calendar_conflict", $"{sideLabel}: supply one policy on the whole Side, without nested period policies.");
        policy.RequirePurposes(true, true, true, sideLabel);
        if (b.ContractObservations is not null) return ResolveContractObservationPeriod(data, b, commodity, retained, policy);
        var averaging = StoredAveraging(Sampling(b));
        var curve = One(data.Definitions["curves"].Where(c => c.Text("code") == b.Curve));
        var target = One(data.References["settlement_targets"].Where(t => t.Text("code") == curve.Text("settlement_target_code")));
        var quote = One(data.Quotes.Where(q => q.Key.Code == curve.Text("quote_code")));
        if (commodity is not null && commodity != curve.Text("commodity_code") || target.Text("kind") != "index" || target.Text("index_a_code") != b.Index || quote.Kind != QuoteKind.Outright || b.Currency != quote.Currency.Code)
            throw Error("swap_definition", "The selected curve, index, currency and exact unit must agree. Currency conversion is unsupported.");
        var settlement = PriceSettlementInputs.Resolve(data, curve, quote, b.Settlement);
        var from = Date(b.DeliveryFrom); var to = Date(b.DeliveryTo);
        var ids = data.Definitions["curve_members"].Where(m => m.Text("curve_code") == b.Curve).Select(m => m.Id("contract_id")).ToHashSet();
        if (from.Day != 1 || from.Year == 9999 || from.AddMonths(1) != to) throw Error("swap_projection", "This booking model selects one complete delivery month per side.");
        var selected = data.Contracts.Where(c => ids.Contains(c.Key.Id) && c.Kind == ContractKind.Forward &&
         (averaging == FloatingAveraging.MonthlyIndexPrice ? c.DeliveryFrom == from && c.DeliveryTo == to : from <= c.DeliveryFrom && c.DeliveryFrom < to && c.DeliveryTo.DayNumber - c.DeliveryFrom.DayNumber == 1)).OrderBy(c => c.DeliveryFrom).ToArray();
        if (averaging == FloatingAveraging.MonthlyIndexPrice) _ = One(selected);
        var unit = new Quantity(ExactDecimal.Parse("1"), quote.Quantity);
        if (b.Spread is null) throw Error("swap_input", "Choose an explicit fixed spread on every floating side; use zero for no spread.");
        var spread = SwapScheduledAssembly.Spread(b.Spread, quote);
        var projections = selected.Select(c => new SwapProjection(new(new(data.DefinitionRevision, Required(b.Curve)), c.Key), c)).ToImmutableArray();
        // Every period resolves its exact immutable observation terms from the selected bundle.
        policy.For(CalendarPurpose.Observation).RequireCoverage(from, to);
        var observations = ObservationTerms(data, b, averaging, policy);
        var customBinding = b.CustomProjection?.ToBinding();
        if (b.FirstFixingAt is not null) throw Error("swap_fixing_read_only", "Fixing dates come from the exact index observation contract.");
        var planned = SwapObservationCompatibility.Validate(data, curve, settlement, quote, from, to, averaging, observations.Calendar, observations.Quantities, customBinding);
        projections = planned.Projections;
        if (b.PaymentSchedule is not { } floatingRule) throw Error("payment_rule", "Index-based swaps require an explicit payment convention.");
        var rule = Payment(data, floatingRule, policy);
        var payment = new DateTimeOffset(rule.Generate(from, to).Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return new(settlement, quote, unit, new(from, to, planned.Fixings.Min(f => f.FixingAt), payment, averaging, projections, planned.Fixings,
         observations.Calendar, spread, rule, customBinding, OpenEtrm.Shared.Numerics.ExactRatio.One, FloatingSide.IndexedImplementation), policy);
    }
    private FixedSide ResolveFixed(PreviewData data, SwapFixedInput input, QuoteSpecification quote, Guid? id)
    {
        var parameters = ResolveFixedPeriod(data, input, quote);
        return new(id ?? Guid.NewGuid(), new FlatPrice(parameters.Price), parameters.Quote, parameters.UnitQuantity, [parameters.Period], parameters.CalendarPolicy);
    }
    private ResolvedFixedSwapPeriod ResolveFixedPeriod(PreviewData data, SwapFixedInput input, QuoteSpecification quote, SideCalendarPolicy? parentPolicy = null, string sideLabel = "Fixed side")
    {
        var policy = parentPolicy ?? SideCalendarPolicies.Resolve(data, input.CalendarPolicy, sideLabel);
        if (parentPolicy is not null && input.CalendarPolicy is not null) throw Error("side_calendar_conflict", $"{sideLabel}: supply one policy on the whole Side, without nested period policies.");
        policy.RequirePurposes(true, false, true, sideLabel);
        if (input.Currency != quote.Currency.Code) throw Error("swap_definition", "The fixed currency must match the exact floating quote.");
        var price = new UnitPrice(ExactDecimal.Parse(Required(input.Price)), PriceUnit.FromQuote(quote));
        var quantity = new Quantity(ExactDecimal.Parse("1"), quote.Quantity);
        var from = Date(input.DeliveryFrom); var to = Date(input.DeliveryTo);
        if (input.PaymentSchedule is not { } selected || input.PaymentAt is not null) throw Error("payment_rule", "Fixed swap periods require an explicit payment convention.");
        var rule = Payment(data, selected, policy);
        var payment = new DateTimeOffset(rule.Generate(from, to).Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return new(quote, quantity, price, new(from, to, payment, OpenEtrm.Shared.Numerics.ExactRatio.One, rule), policy);
    }

    private (FinancialSwapInstrument Instrument, Quantity Quantity) Resolve(PreviewData data, SwapWriteRequest body, Guid? instrumentId = null, Guid? fixedId = null, Guid? floatingId = null)
    {
        RequireSideKinds(body);
        if (body.Convention != Convention || body.KnowledgeMode is not ("current" or "retained") || body.Discounting is null || body.Floating is null)
            throw Error("swap_input", "Select explicit side terms, quantity, direction and discounting policy.");
        if (body.DefinitionRevisionId != data.DefinitionRevision.RevisionId) throw Error("swap_definition", "Select the exact supported definition revision.");
        var floating = ResolveFloating(data, body.Floating, body.Commodity, floatingId, body.FirstFloating is not null ? "Second floating side" : "Floating side");
        Side first;
        if (body.FirstFloating is { } firstFloating) first = ResolveFloating(data, firstFloating, body.Commodity, fixedId, "First floating side");
        else
        {
            first = ResolveFixed(data, body.Fixed!, floating.Quote, fixedId);
        }
        var coefficient = ExactDecimal.Parse(Coefficient(body));
        var instrument = new FinancialSwapInstrument(instrumentId ?? Guid.NewGuid(), [new(first, coefficient), new(floating, ExactDecimal.Parse("0") - coefficient)], Convention, body.Discounting.Value);
        var quantity = new Quantity(ExactDecimal.Parse(Required(body.Quantity)), floating.Quote.Quantity);
        if (quantity.Amount.CompareTo(default) <= 0) throw Error("swap_quantity", "Trade quantity must be positive; each membership specifies pay/receive direction.");
        return (instrument, quantity);
    }
    private Task<CurrencyDiscountCurve?> Discount(NpgsqlConnection connection, PreviewData data, InputFrame frame, ReferenceKey currency, CancellationToken ct) =>
     CurrencyDefault(connection, manifest.CatalogId, data, frame, currency, ct);
    // The context's payment-discount selection for a currency: its configured default curve in this exact market at the frame,
    // or none. Swaps and futures-option values and premiums select discounting through it.
    internal static async Task<CurrencyDiscountCurve?> CurrencyDefault(NpgsqlConnection connection, Guid catalog, PreviewData data, InputFrame frame, ReferenceKey currency, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT security.swap_discount_default($1,$2,$3,$4,$5,$6)::text", catalog, currency.Revision.CatalogId, currency.Revision.RevisionId, currency.Code, data.DefinitionRevision.RevisionId, frame.At);
        if (await command.ExecuteScalarAsync(ct) is not string text) return null;
        var row = JsonSerializer.Deserialize<JsonElement>(text);
        if (row.Id("definition_revision_id") != data.DefinitionRevision.RevisionId) throw Error("discount_curve", "The configured currency default has a different exact definition revision.");
        return new(row.Id("id"), currency, await RateCurveResolver.Resolve(connection, data, frame, row.Text("curve_code"), ct));
    }
    private async Task<FinancialSwapEvaluation> Evaluate(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body,
     Guid? instrumentId, Guid? fixedId, Guid? floatingId, CancellationToken ct, ImmutableArray<(PreviewData Data, InputFrame Frame)>? markets = null, FinancialSwapInstrument? retained = null, CustomCurves.PreparationScope? preparationScope = null)
     => (await PrepareEvaluation(connection, data, frame, body, instrumentId, fixedId, floatingId, ct, markets, retained, preparationScope))(ct);
    private async Task<Func<CancellationToken, FinancialSwapEvaluation>> PrepareEvaluation(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body,
     Guid? instrumentId, Guid? fixedId, Guid? floatingId, CancellationToken ct, ImmutableArray<(PreviewData Data, InputFrame Frame)>? markets = null, FinancialSwapInstrument? retained = null, CustomCurves.PreparationScope? preparationScope = null)
    {
        if (body.DefinitionRevisionId != data.DefinitionRevision.RevisionId)
        {
            var selected = (markets ?? await database.ReadInputMarkets(connection, frame, ct, data)).Where(m => m.Data.DefinitionRevision.RevisionId == body.DefinitionRevisionId).ToArray();
            if (selected.Length != 1) throw Error("swap_definition", "The selected exact swap market is unavailable in this historical context.");
            data = selected[0].Data; frame = selected[0].Frame;
        }
        if (frame.ContextId is not { } contextId) throw Error("swap_context", "Pricing requires the retained financial context.");
        var context = (await new KnowledgeResolver(manifest.CatalogId).Read(connection, contextId, ct)).Context;
        if (retained is not null) body = SideCalendarPolicies.Retain(body, slot => DefinitionIdentity.For(retained.Sides[slot].Side).Canonical);
        else if (instrumentId is { } published) body = await RetainedTerms(connection, frame, body, published, ct);
        else data = await SideCalendarPolicies.Prepare(connection, data, SideCalendarPolicies.Inputs(body), ct);
        var terms = Resolve(data, body, instrumentId, fixedId, floatingId); var snapshot = data.Snapshot(frame).WithKnowledge(contextId, SchedulePreview.ParseAt(context.KnownAt));
        if (retained is not null)
        {
            if (retained.Id != instrumentId || retained.EconomicIdentity != terms.Instrument.EconomicIdentity) throw Error("side_schedule_definition", "Retained valuation must use the exact booked instrument definition.");
            terms = (retained, terms.Quantity);
        }
        else if (instrumentId is { } storedId)
            terms = (RetainedSideSchedules.Attach(terms.Instrument, await new RetainedScheduleStore(database).Load(connection, storedId, frame.ContextId, frame.ContextId is null ? null : frame.At, ct)), terms.Quantity);
        var mapping = body.Discounting == true ? await Discount(connection, data, frame, terms.Instrument.Currency, ct) : null;
        var dependencies = terms.Instrument.DependenciesAt(snapshot);
        var connected = await CustomCurves.PrepareMarket(connection, database, data, frame, snapshot, context, [terms.Instrument], dependencies, CustomCurves.MarketPreparation.ValuationDependencies, ct, preparationScope: preparationScope);
        return cancellation => FinancialSwapValuation.Evaluate(terms.Instrument, connected.Valuation, connected.Bindings, connected.Authority, mapping, cancellation);
    }
    private static FinancialSwapValue Scale(FinancialSwapEvaluation value, SwapWriteRequest terms) =>
     value.Scale(new Quantity(ExactDecimal.Parse(Required(terms.Quantity)), value.Instrument.UnitQuantity.Specification));
    private async Task<FinancialSwapValue> Price(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body, Guid? instrumentId, Guid? fixedId, Guid? floatingId, CancellationToken ct) =>
     body.Scheduled is not null ? await ScheduledPrice(connection, data, frame, body, instrumentId, ct) : Scale(await Evaluate(connection, data, frame, body, instrumentId, fixedId, floatingId, ct), body);
    private static object Value(FinancialSwapValue value) => Value(value.Instrument, value.Sides, value.Quantity, Exact(value.ExactPresentValue), value.NumericalPolicy);
    private static object DraftValue(FinancialSwapEvaluation value, Quantity quantity) => Value(value.Instrument, value.Sides, quantity, Exact(value.Instrument.PresentValue.Scale(quantity.Amount)), DealRisk.NumericalPolicy);
    private static object Value(InstrumentValuation instrument, ImmutableArray<DiscountedSideValuation> sides, Quantity quantity, string presentValue, string numericalPolicy) => new
    {
        presentValue = presentValue,
        currency = instrument.Currency,
        quantity = quantity.Amount.ToString(),
        quantityApplication = ScheduledPriceApplication,
        instrumentPresentValue = Exact(instrument.PresentValue),
        numericalPolicy = numericalPolicy,
        instrument.CurveNumericalPolicy,
        instrument.ScenarioId,
        snapshotId = instrument.Snapshot.Id,
        definitions = instrument.Snapshot.Definitions,
        asOf = instrument.Snapshot.ValuationAt,
        marketCutoff = instrument.Snapshot.MarketCutoff,
        sides = sides.Select(s => new
        {
            sideId = s.Contribution.SideId,
            kind = s.Contribution.Value is PaymentSideValuation pv && pv.Payments.All(p => p.Prices.All(r => r.Term.FixedPrice is not null)) ? "fixed" : "floating",
            coefficient = s.Contribution.Coefficient.ToString(),
            quantityRatio = new { numerator = s.Contribution.QuantityRatio.Numerator.ToString(CultureInfo.InvariantCulture), denominator = s.Contribution.QuantityRatio.Denominator.ToString(CultureInfo.InvariantCulture) },
            presentValue = Exact(s.Contribution.Value.PresentValue),
            contribution = Exact(s.Contribution.Contribution),
            slot = instrument.Sides.IndexOf(s.Contribution),
            implementation = s.Contribution.Value.Schedule.Implementation,
            payments = s.Payments.Select(p => new
            {
                ordinal = p.Cashflow.Plan.Key.Ordinal,
                deliveryFrom = Date(p.Cashflow.Plan.DeliveryFrom),
                deliveryTo = Date(p.Cashflow.Plan.DeliveryTo),
                paymentAt = p.Cashflow.Plan.PaymentAt,
                paymentDate = Date(p.Cashflow.Plan.PaymentDate),
                generatedDate = p.Cashflow.Plan.GeneratedDate,
                paymentConvention = p.Cashflow.Plan.PaymentConvention is { } rule ? new { implementation = PaymentRule.Implementation, rule.Frequency, rule.Rule, rule.Days, rule.DayOfMonth, rule.DayBasis, rule.ShortMonthPolicy, rule.Adjustment, calendar = rule.Calendar?.Key, calendarFrom = rule.Calendar?.BusinessDays.From, calendarTo = rule.Calendar?.BusinessDays.To } : null,
                resolvedQuantity = p.Cashflow.Plan.AllocatedQuantity.Scale(s.Contribution.QuantityRatio).Scale(quantity.Amount).ToExactString(),
                tradeCashAmount = Exact(p.Cashflow.CashAmount.Scale(s.Contribution.QuantityRatio).Scale(s.Contribution.Coefficient).Scale(quantity.Amount)),
                tradePresentValue = Exact(p.Cashflow.RequirePresentValue().Scale(s.Contribution.QuantityRatio).Scale(s.Contribution.Coefficient).Scale(quantity.Amount)),
                cashAmount = Exact(p.Cashflow.CashAmount),
                discountFactor = p.Discount.Factor.ToString(),
                presentValue = Exact(p.Cashflow.RequirePresentValue()),
                discountMappingId = p.Discount.MappingId,
                discountCurve = p.Discount.Curve,
                discountConventions = p.Discount.Conventions,
                pillars = p.Discount.Pillars,
                observationSchedule = ObservationInspection(p.Cashflow),
                resets = p.Cashflow.Resets.Select(reset => new
                {
                    cashContribution = Exact(reset.CashContribution),
                    fixingState = reset.Price.State.ToString(),
                    fixingAt = reset.Price.Term.ContractObservation?.FixingAt ?? reset.Price.Term.Lookup?.Fixing?.FixingAt,
                    fixing = reset.Price.Term.Lookup?.Fixing,
                    from = reset.Price.Term.ContractObservation is { } observation ? Date(observation.From) : reset.Price.Term.Lookup is { } l ? Date(l.Contract.DeliveryFrom) : Date(p.Cashflow.Plan.DeliveryFrom),
                    to = reset.Price.Term.ContractObservation is { } endObservation ? Date(endObservation.To) : reset.Price.Term.Lookup is { } e ? Date(e.Contract.DeliveryTo) : Date(p.Cashflow.Plan.DeliveryTo),
                    weight = reset.Price.Term.Weight.ToString(),
                    price = ExactPrice(reset.Price.ExactPrice),
                    exactPrice = new { reset.Price.ExactPrice.Numerator, reset.Price.ExactPrice.Denominator },
                    spread = reset.Price.Term.Spread?.Value.ToString(),
                    currency = reset.Price.ExactPrice.Unit.Currency,
                    quantity = reset.Price.ExactPrice.Unit.Quantity,
                    multiplier = reset.Price.ExactPrice.Unit.Multiplier.ToString(),
                    lookup = reset.Price.Term.Lookup,
                    contractObservation = reset.Price.Term.ContractObservation,
                    lineage = reset.Price.Lineage
                })
            })
        })
    };
    private static string ExactPrice(ExactUnitPrice price) => price.ToExactString();
    // Pay or receive fixed, from the stored membership coefficient of the fixed side: the first side of a fixed/floating swap,
    // whose periods are all fixed when it is scheduled. A swap of two floating sides has no fixed side to pay or receive.
    private static string Direction(SidedInstrument instrument)
    {
        var first = instrument.Sides[0];
        if (first.Side is not FixedSide) return "multi_side";
        return first.Coefficient == ExactDecimal.Parse("-1") ? "pay_fixed" : first.Coefficient == ExactDecimal.Parse("1") ? "receive_fixed" :
         throw Error("swap_instrument", "The fixed side's coefficient is neither pay (-1) nor receive (1).");
    }
    // Each membership's side kind and direction, which a read with no pure valuation to state them in states this way (D207).
    private static object[] Memberships(SidedInstrument instrument) => instrument.Sides.Select((membership, slot) => (object)new
    {
        slot,
        kind = membership.Side is FixedSide ? "fixed" : "floating",
        coefficient = membership.Coefficient.ToString()
    }).ToArray();
    // The mark less the fixed price, exactly. A swap without one fixed price or without one mark states none.
    private static string? MarkMinusPrice(SidedInstrument instrument, ExactUnitPrice? mark) =>
     mark is not null && instrument.Sides[0].Side is FixedSide { Price: FlatPrice fixedPrice } ? ExactPrice(mark.Subtract(ExactUnitPrice.FromPrice(fixedPrice.Price))) : null;
    public Task<object> Catalog(NpgsqlConnection connection, PreviewData data, InputFrame frame, CancellationToken ct) => Catalog(connection, data, frame, ct, null);
    private async Task<object> Catalog(NpgsqlConnection connection, PreviewData data, InputFrame frame, CancellationToken ct, SwapWriteRequest? retained)
    {
        var indices = new List<object>();
        var markets = new List<(PreviewData Data, InputFrame Frame)> { (data, frame) }; markets.AddRange((await database.ReadInputMarkets(connection, frame, ct, data)).Where(m => m.Data.DefinitionRevision != data.DefinitionRevision));
        foreach (var market in markets)
        {
            data = market.Data; frame = market.Frame;
            var names = await IndexDisplayNames.Read(connection, IndexDisplayNames.Keys(data), ct);
            var customProjections = await CustomCurves.ProjectionChoices(connection, database, data, frame, ct);
            foreach (var curve in data.Definitions["curves"])
            {
                var target = One(data.References["settlement_targets"].Where(t => t.Text("code") == curve.Text("settlement_target_code")));
                var quote = One(data.Quotes.Where(q => q.Key.Code == curve.Text("quote_code")));
                if (target.Text("kind") != "index" || quote.Kind != QuoteKind.Outright) continue;
                var samplings = SwapObservationCompatibility.SupportedSamplings(data, curve);
                var settlementIndices = PriceSettlementInputs.CompatibleIndices(data, quote, names).Where(index => index.Code != target.Text("index_a_code")).ToArray();
                // Retained terms remain inspectable without acquiring new-pricing eligibility.
                var retainedIndex = retained?.DefinitionRevisionId == data.DefinitionRevision.RevisionId &&
                 new[] { retained.Floating, retained.FirstFloating }.Concat(retained.Scheduled is { } scheduled ? new[] { scheduled.First, scheduled.Second }.SelectMany(s => s.Periods).Select(p => p.Floating) : []).Any(side => side?.Curve == curve.Text("code") && side.Index == target.Text("index_a_code"));
                if (samplings.IsEmpty && settlementIndices.Length == 0 && !retainedIndex) continue;
                var ids = data.Definitions["curve_members"].Where(m => m.Text("curve_code") == curve.Text("code")).Select(m => m.Id("contract_id")).ToHashSet();
                var contracts = data.Contracts.Where(c => ids.Contains(c.Key.Id) && c.Kind == ContractKind.Forward && c.DeliveryFrom.Day == 1 && c.DeliveryFrom.Year < 9999 && c.DeliveryFrom.AddMonths(1) == c.DeliveryTo).GroupBy(c => (c.DeliveryFrom, c.DeliveryTo)).Where(g => g.Count() == 1 && (frame.At < g.Single().Expiry || FixingPublished(data, target.Text("index_a_code"), quote.Key, g.Single(), frame.At))).Select(g => g.Single()).OrderBy(c => c.DeliveryFrom).ToArray();
                var daily = data.Contracts.Where(c => ids.Contains(c.Key.Id) && c.Kind == ContractKind.Forward && c.DeliveryTo.DayNumber - c.DeliveryFrom.DayNumber == 1)
                 .GroupBy(c => (c.DeliveryFrom.Year, c.DeliveryFrom.Month)).Where(g => g.Count() == DateTime.DaysInMonth(g.Key.Year, g.Key.Month) && g.All(c => frame.At < c.Expiry || FixingPublished(data, target.Text("index_a_code"), quote.Key, c, frame.At)) && g.Select(c => c.DeliveryFrom).Distinct().Count() == g.Count()).ToArray();
                var dailyCandidates = data.Contracts.Where(c => ids.Contains(c.Key.Id) && c.Kind == ContractKind.Forward && c.DeliveryTo.DayNumber - c.DeliveryFrom.DayNumber == 1 && c.DeliveryFrom.Year < 9999)
                 .Select(c => new DateOnly(c.DeliveryFrom.Year, c.DeliveryFrom.Month, 1)).Distinct().Order().ToArray();
                var quantity = One(data.References["quantity_specifications"].Where(q => q.Text("code") == quote.Quantity.Code));
                var currency = One(data.References["currencies"].Where(c => c.Text("code") == quote.Currency.Code));
                var unit = One(data.References["units"].Where(u => u.Text("code") == quantity.Text("unit_code")));
                var mapping = await Discount(connection, data, frame, quote.Currency, ct);
                indices.Add(new
                {
                    customProjections = customProjections.Where(p => p.Unit == PriceUnit.FromQuote(quote) &&
                 (p.Reference.Selection == CustomCurveProjectionBinding.SupportedSelection ? contracts.Length > 0 :
                  p.Reference.Selection == CustomCurveProjectionBinding.ContainingDeliverySelection ?
                   contracts.Any(contract => p.Covers([new(contract.DeliveryFrom, contract.DeliveryTo)])) || daily.Any(g => p.Covers(g.Select(c => new ProjectionDelivery(c.DeliveryFrom, c.DeliveryTo)))) :
                   daily.Any(g => p.Covers(g.Select(c => new ProjectionDelivery(c.DeliveryFrom, c.DeliveryTo))))))
                 .Select(p => new
                 {
                     p.Label,
                     p.Reference,
                     p.SelectedInContext,
                     samplings = p.Reference.Selection == CustomCurveProjectionBinding.SupportedSelection ?
                  new[] { new { resetFrequency = "monthly", averagingMethod = "none" } } : p.Reference.Selection == CustomCurveProjectionBinding.ContainingDeliverySelection ?
                   new[] { new { resetFrequency = "monthly", averagingMethod = "none" }, new { resetFrequency = "daily", averagingMethod = "arithmetic" } } :
                   new[] { new { resetFrequency = "daily", averagingMethod = "arithmetic" } }
                 }).ToArray(),
                    definitionRevisionId = data.DefinitionRevision.RevisionId,
                    primitiveEntrySupported = !samplings.IsEmpty || settlementIndices.Length > 0,
                    curve = curve.Text("code"),
                    curveName = curve.Text("name"),
                    index = target.Text("index_a_code"),
                    indexName = names.Name(data.ReferenceRevision, target.Text("index_a_code")),
                    settlementIndices,
                    commodity = curve.Text("commodity_code"),
                    currencyCode = quote.Currency.Code,
                    currency = currency.Text("display_code"),
                    fixingConvention = data.Definitions["index_fixing_observations"].Any(f => f.Text("index_code") == target.Text("index_a_code")) ? IndexFixing.SupportedImplementation : null,
                    fixingUnavailableReason = data.Definitions["index_fixing_observations"].Any(f => f.Text("index_code") == target.Text("index_a_code")) ? null : "This index has no qualified fixing schedule for the selected observations.",
                    quantityCode = quote.Quantity.Code,
                    powerQuantitySupported = quantity.Text("unit_code") == "megawatt_hour" && quantity.Text("dimension_code") == "energy",
                    quantityChoices = DraftQuantities(data, quote.Quantity),
                    unit = unit.Text("symbol"),
                    quoteMultiplier = quote.Multiplier.ToString(),
                    minimumPrice = quote.Minimum.ToString(),
                    maximumPrice = quote.Maximum.ToString(),
                    samplings,
                    defaultDiscountCurve = mapping?.Definition.Key.Code,
                    averaging = samplings.Select(s => s.Averaging switch { FloatingAveraging.MonthlyIndexPrice => "monthly_index_price", FloatingAveraging.CalendarDayArithmetic => "calendar_day_arithmetic", _ => s.AveragingMethod }),
                    contracts = contracts.Select(c => new { deliveryFrom = Date(c.DeliveryFrom), deliveryTo = Date(c.DeliveryTo) }).Concat(dailyCandidates.Select(from => new { deliveryFrom = Date(from), deliveryTo = Date(from.AddMonths(1)) })).Distinct()
                });
            }
        }
        var sideCalendars = await SideCalendarPolicies.Catalog(connection, ct);
        var referenceChoices = markets.Select(m => new
        {
            definitionRevisionId = m.Data.DefinitionRevision.RevisionId,
            commodities = m.Data.References["commodities"].Select(c => new { code = c.Text("code"), name = c.Text("name"), reference = new ReferenceKey(m.Data.ReferenceRevision, c.Text("code")) }).ToArray(),
            paymentCalendars = m.Data.References["calendars"].Select(c => new { code = c.Text("code"), reference = new ReferenceKey(m.Data.ReferenceRevision, c.Text("code")), from = c.Text("coverage_from"), to = c.Text("coverage_to") }).ToArray(),
            powerQuantities = m.Data.References["quantity_specifications"].Where(q => q.Text("unit_code") == "megawatt" && q.Text("dimension_code") == "power").Select(q => new { specification = new ReferenceKey(m.Data.ReferenceRevision, q.Text("code")), unit = m.Data.QuantityUnit(q.Text("code")), commodity = q.Text("commodity_code") }).ToArray(),
            clocks = m.Data.References["clock_rules"].Select(c => new { reference = new ReferenceKey(m.Data.ReferenceRevision, c.Text("code")), label = c.OptionalText("iana_zone") ?? c.Text("code") }).ToArray()
        }).ToArray();
        var contractObservationSources = markets.SelectMany(m => ContractObservationSources(m.Data)).ToArray();
        return new
        {
            books = await BookScope.Read(connection, manifest.CatalogId, ct),
            bookingActor = await TradeAnnotations.Actor(connection, manifest.CatalogId, ct),
            legalEntities = await TradeParties.Catalog(connection, manifest.CatalogId, true, ct),
            counterparties = await TradeParties.Catalog(connection, manifest.CatalogId, false, ct),
            indices,
            priceSourceUnavailable = PriceSourceUnavailable(indices.Count > 0, contractObservationSources.Length > 0),
            referenceChoices,
            contractObservationSources,
            commodities = markets.SelectMany(m => m.Data.References["commodities"]).DistinctBy(c => c.Text("code")).Select(c => new { code = c.Text("code"), name = c.Text("name") }),
            sideCalendars,
            paymentCalendars = markets.SelectMany(m => m.Data.References["calendars"].Select(c => new { definitionRevisionId = m.Data.DefinitionRevision.RevisionId, code = c.Text("code"), reference = new ReferenceKey(m.Data.ReferenceRevision, c.Text("code")), from = c.Text("coverage_from"), to = c.Text("coverage_to") })),
            factorOptions = new { swapImplementation = CrossCommodityScheduledSwap.Implementation, factorImplementation = QuantityFactor.Implementation, unitConversionImplementation = UnitConverter.Implementation, quantityBasis = "factor_of_first_side_v1" },
            scheduledOptions = new
            {
                implementation = ScheduledFinancialSwap.Implementation,
                priceApplication = ScheduledPriceApplication,
                maximumPeriods = 120,
                powerQuantities = markets.SelectMany(m => m.Data.References["quantity_specifications"].Where(q => q.Text("unit_code") == "megawatt" && q.Text("dimension_code") == "power").Select(q => new { definitionRevisionId = m.Data.DefinitionRevision.RevisionId, specification = new ReferenceKey(m.Data.ReferenceRevision, q.Text("code")), unit = m.Data.QuantityUnit(q.Text("code")), commodity = q.Text("commodity_code") })),
                clocks = markets.SelectMany(m => m.Data.References["clock_rules"].Select(c => new { definitionRevisionId = m.Data.DefinitionRevision.RevisionId, reference = new ReferenceKey(m.Data.ReferenceRevision, c.Text("code")), label = c.OptionalText("iana_zone") ?? c.Text("code") }))
            },
            sideStructures = SwapPaymentOptions.SideStructures,
            parRateOptions = new { implementation = FinancialSwapValuation.ParRatePolicy, initialDecimalPlaces = 6, tieRule = "to_even" },
            entryTemplate = SwapPaymentOptions.EntryTemplate,
            paymentOptions = SwapPaymentOptions.Catalog,
            convention = Convention
        };
    }
    // Why the ticket lists no floating index here, or null when it lists one (a retained swap's own index included): the ticket explains the market instead of offering empty choices.
    public static object? PriceSourceUnavailable(bool indexListed, bool contractScheduleOffered) => indexListed ? null : contractScheduleOffered ?
     new { code = "swap_index_unavailable", message = "This market has no swap-eligible index. Its published contract schedules price swaps in the scheduled swap ticket." } :
     new { code = "swap_price_source_unavailable", message = "This market has no swap-eligible index or published contract schedule, so a swap has no floating price to choose." };
    private static SwapPaymentInput? StoredPayment(JsonElement row, string key)
    {
        var input = row.GetProperty(key); return input.ValueKind == JsonValueKind.Null ? null : JsonSerializer.Deserialize<SwapPaymentInput>(input.GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
    // Position and risk reads select RLS-visible heads before book scope and term
    // hydration, so an older book cannot resurrect a moved trade.
    // History callers retain every visible revision and the same exact projections.
    internal async Task<ImmutableArray<JsonElement>> Rows(NpgsqlConnection connection, Guid? trade, CancellationToken ct, ImmutableArray<Guid>? latestBooks = null, ImmutableHashSet<Guid>? trades = null)
    {
        var args = new object[] { manifest.CatalogId, trade is { } id ? id : DBNull.Value, latestBooks.HasValue, latestBooks.GetValueOrDefault().IsDefault ? Array.Empty<Guid>() : latestBooks.GetValueOrDefault().ToArray() };
        var rows = await PreviewDatabase.Rows(connection, trades is null ?
         "SELECT x::text FROM trading.read_swap_revisions($1,$2,$3,$4) x ORDER BY (x->>'trade_id')::uuid,(x->>'revision')::integer" :
         "SELECT x::text FROM trading.read_swap_revisions($1,$2,$3,$4,$5::uuid[]) x ORDER BY (x->>'trade_id')::uuid,(x->>'revision')::integer",
         trades is null ? args : [.. args, trades.ToArray()], ct);
        // A visible selected parent cannot disappear through a separately authorized
        // required child join. Compare exact keys in the same statement/snapshot.
        if (rows.Any(row => row.TryGetProperty("__missing_swap_revision", out _))) throw new PreviewDeniedException();
        TradeAnnotations.RequireFacts(rows);
        return await ObservationSchedules(connection, rows, ct);
    }
    // Headers and children are immutable, published atomically no later than a
    // referencing side. The selected knowledge context therefore qualifies the
    // same exact references across both bounded reads; current RLS remains active
    // on this connection, and absent required rows remain absent.
    private async Task<ImmutableArray<JsonElement>> ObservationSchedules(NpgsqlConnection connection, ImmutableArray<JsonElement> rows, CancellationToken ct)
    {
        var ids = rows.SelectMany(row => new[] { row.OptionalId("observation_schedule_id"), row.OptionalId("first_observation_schedule_id") })
         .OfType<Guid>().Distinct().ToArray();
        if (ids.Length == 0) return rows;
        var schedules = await PreviewDatabase.Rows(connection, """
   SELECT x::text FROM trading.swap_observation_terms($1,$2) x
   """, [manifest.CatalogId, ids], ct);
        var byId = schedules.ToDictionary(row => row.Id("id"), row => row.GetProperty("terms"));
        JsonNode? Terms(Guid? id) => id is { } key && byId.TryGetValue(key, out var value) ? JsonNode.Parse(value.GetRawText()) : null;
        return rows.Select(row =>
        {
            var retained = JsonNode.Parse(row.GetRawText())!.AsObject();
            retained["observation_schedule"] = Terms(row.OptionalId("observation_schedule_id"));
            if (retained["first_floating"] is JsonObject first) first["observationSchedule"] = Terms(row.OptionalId("first_observation_schedule_id"));
            return JsonSerializer.SerializeToElement(retained);
        }).ToImmutableArray();
    }
    private SwapWriteRequest Terms(PreviewData data, JsonElement row, Guid snapshot)
    {
        if (row.OptionalId("scheduled_first_id") is not null) return ScheduledTerms(row, snapshot);
        var custom = row.GetProperty("custom_projection");
        var observation = row.GetProperty("observation_schedule");
        if (row.GetProperty("observation_schedule_id").ValueKind != JsonValueKind.Null && observation.ValueKind == JsonValueKind.Null)
            throw Error("swap_averaging", "The exact retained observation schedule is unavailable under the selected context and current authority.");
        if (row.GetProperty("custom_projection_id").ValueKind != JsonValueKind.Null && custom.ValueKind == JsonValueKind.Null)
            throw Error("custom_projection", "The retained custom pricing definition is unavailable under the current context and authority.");
        if (row.Id("definition_revision_id") != data.DefinitionRevision.RevisionId || row.Id("reference_catalog_id") != data.ReferenceRevision.CatalogId ||
         row.Id("reference_revision_id") != data.ReferenceRevision.RevisionId || row.Text("implementation") != Convention)
            throw Error("swap_definition", "The retained swap requires its exact supported reference and model versions.");
        SideCalendarPolicyInput? CalendarPolicy(string key) => row.TryGetProperty(key, out var policy) && policy.ValueKind == JsonValueKind.Object ?
         JsonSerializer.Deserialize<SideCalendarPolicyInput>(policy.GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web)) : null;
        var sampling = SwapObservationCompatibility.Mode(StoredAveraging(row.Text("averaging")));
        var first = row.GetProperty("first_floating");
        if (row.OptionalId("first_floating_side_id") is not null && first.ValueKind == JsonValueKind.Null)
            throw Error("swap_definition", "The exact first floating side is unavailable under the selected context and current authority.");
        if (row.GetProperty("first_custom_projection_id").ValueKind != JsonValueKind.Null && first.GetProperty("customProjection").ValueKind == JsonValueKind.Null)
            throw Error("custom_projection", "The retained first floating projection is unavailable under the selected context and current authority.");
        if (row.GetProperty("first_observation_schedule_id").ValueKind != JsonValueKind.Null && first.GetProperty("observationSchedule").ValueKind == JsonValueKind.Null)
            throw Error("swap_averaging", "The exact first floating observation schedule is unavailable under the selected context and current authority.");
        var fixedPayment = row.OptionalId("first_floating_side_id") is null ? StoredPayment(row, "fixed_payment_rule") ??
         throw Error("payment_rule", "The current fixed side requires its exact retained payment rule.") : null;
        var floatingPayment = StoredPayment(row, "floating_payment_rule") ?? throw Error("payment_rule", "The current floating side requires its exact retained payment rule.");
        if (row.Text("floating_implementation") != FloatingSide.IndexedImplementation)
            throw Error("swap_definition", "The retained floating side uses an obsolete observation contract; rebook it with explicit published fixing terms.");
        return new(snapshot, Convention, "retained", Guid.Empty, row.Id("book_id"), row.Text("execution_at"), row.Text("quantity"), row.OptionalId("first_floating_side_id") is null ? row.Text("fixed_coefficient") : null, row.GetProperty("discounting").GetBoolean(),
         row.OptionalId("first_floating_side_id") is null ? new(row.Text("fixed_price"), row.Text("quote_currency_code"), row.Text("fixed_from"), row.Text("fixed_to"), null, fixedPayment) { CalendarPolicy = CalendarPolicy("fixed_calendar_policy") } : null,
         new(row.Text("curve_code"), row.Text("index_code"), row.Text("quote_currency_code"), row.Text("floating_from"), row.Text("floating_to"), null,
          null, null, floatingPayment, sampling.ResetFrequency, sampling.AveragingMethod,
          custom.ValueKind == JsonValueKind.Null ? null : JsonSerializer.Deserialize<CustomCurveProjectionInput>(custom.GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web)), row.Text("floating_spread"),
          observation.ValueKind == JsonValueKind.Null ? null : JsonSerializer.Deserialize<SwapObservationScheduleInput>(observation.GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web)),
          new(row.Text("settlement_mode"), row.Text("settlement_mode") == "override" ? row.Text("settlement_index_code") : null, row.OptionalText("settlement_projection_policy")))
         { CalendarPolicy = CalendarPolicy("floating_calendar_policy") }, DefinitionRevisionId: row.Id("definition_revision_id"),
          Commodity: row.Text("quote_commodity_code"), TraderId: row.OptionalId("trader_id"), TraderRevision: row.OptionalText("trader_revision") is { } tv ? int.Parse(tv, CultureInfo.InvariantCulture) : null, Memo: row.OptionalText("memo"), TradeDate: row.OptionalText("trade_date") ?? row.Text("booking_date"), LegalEntityId: row.OptionalId("legal_entity_id"), LegalEntityRevision: row.OptionalText("legal_entity_revision") is { } lev ? int.Parse(lev, CultureInfo.InvariantCulture) : null, CounterpartyId: row.OptionalId("counterparty_id"), CounterpartyRevision: row.OptionalText("counterparty_revision") is { } cpv ? int.Parse(cpv, CultureInfo.InvariantCulture) : null,
          FirstFloating: first.ValueKind == JsonValueKind.Null ? null : JsonSerializer.Deserialize<SwapFloatingInput>(first.GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web)), SwapType: row.OptionalId("first_floating_side_id") is null ? "financial_fixed_floating" : "financial_floating_floating", FirstCoefficient: row.OptionalId("first_floating_side_id") is null ? null : row.Text("fixed_coefficient"));
    }
    private static void ValidateProjections(FinancialSwapValue value, JsonElement row)
    {
        ValidateProjections(value.Sides[1].Payments.SelectMany(p => p.Cashflow.Prices).Select(r => r.Term), row);
        if (row.OptionalId("first_floating_side_id") is not null) ValidateProjections(value.Sides[0].Payments.SelectMany(p => p.Cashflow.Prices).Select(r => r.Term), row, "first_projection_contracts", "first_projection_weights");
    }
    private static void ValidateProjections(IEnumerable<SchedulePriceTerm> actual, JsonElement row, string contractField = "projection_contracts", string weightField = "projection_weights")
    {
        var terms = actual.ToArray();
        var stored = row.GetProperty(contractField);
        var weights = row.GetProperty(weightField);
        if (stored.ValueKind != JsonValueKind.Array || weights.ValueKind != JsonValueKind.Array ||
         !terms.Select(t => t.Lookup!.Contract.Key.Id).SequenceEqual(stored.EnumerateArray().Select(v => v.GetGuid())) ||
         !terms.Select(t => t.Weight).SequenceEqual(weights.EnumerateArray().Select(v => ExactDecimal.Parse(v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetRawText()))))
            throw Error("swap_projection", "The retained reset references and weights do not match this side's exact schedule.");
    }
    private object State(PreviewData data, JsonElement row, Guid snapshot) => new
    {
        booking = TradeParties.State(manifest.CatalogId, row),
        bookingFacts = TradeAnnotations.Facts(row),
        traderId = row.Id("booker_id"),
        traderRevision = int.Parse(row.Text("booker_version"), CultureInfo.InvariantCulture),
        trader = row.Text("booker_name"),
        traderCode = row.Text("booker_login"),
        executedAt = row.Text("booked_at"),
        memo = row.OptionalText("memo"),
        tradeId = row.Id("trade_id"),
        tradeReference = TradingReference.Trade(row),
        instrumentId = row.Id("instrument_id"),
        instrumentReference = TradingReference.Instrument(row),
        revision = int.Parse(row.Text("revision"), CultureInfo.InvariantCulture),
        eventId = row.Id("event_id"),
        kind = row.Text("event_kind"),
        effectiveAt = row.Text("effective_at"),
        recordedAt = row.Text("recorded_at"),
        reason = row.Text("reason"),
        quantity = row.Text("quantity"),
        terms = Terms(data, row, snapshot)
    };
    public async Task<object> Editor(NpgsqlConnection connection, PreviewData data, InputFrame frame, Guid tradeId, int? revision, CancellationToken ct)
    {
        var rows = await Rows(connection, tradeId, ct); if (rows.IsEmpty) throw Error("swap_trade", "This trade is unavailable in the selected context.");
        var selected = revision ?? rows.Max(r => int.Parse(r.Text("revision"), CultureInfo.InvariantCulture));
        var row = One(rows.Where(r => r.Number("revision") == ExactDecimal.Parse(selected.ToString(CultureInfo.InvariantCulture))));
        (data, frame) = await ScheduledMarket(connection, data, frame, row.Id("definition_revision_id"), ct);
        var history = ImmutableArray.CreateBuilder<object>(rows.Length);
        foreach (var revisionRow in rows)
        {
            var exact = await ScheduledMarket(connection, data, frame, revisionRow.Id("definition_revision_id"), ct);
            history.Add(State(exact.Data, revisionRow, exact.Frame.Id));
        }
        var settlement = await SettlementState(connection, tradeId, ct);
        var behind = await SettlementOrderRefusal(connection, tradeId, frame.At, ct);
        if (settlement.GetProperty("occurrences").GetArrayLength() != 0)
        {
            if (selected != int.Parse(rows[^1].Text("revision"), CultureInfo.InvariantCulture)) throw Error("settlement_revision", "Select the effective trade head or its original certified historical context.");
            var lifecycle = await EvaluateLifecycle(connection, data, frame, row, Terms(data, row, frame.Id), settlement, ct);
            var scheduled = row.OptionalId("scheduled_first_id") is not null;
            return new
            {
                state = State(data, row, frame.Id),
                history = history.ToImmutable(),
                valuation = (object?)null,
                memberships = Memberships(lifecycle.Instrument),
                settlementValuation = LifecycleValue(lifecycle.Value),
                settlement,
                catalog = await Catalog(connection, data, frame, ct, Terms(data, row, frame.Id)),
                quantityInputs = scheduled ? await RetainedQuantityInputs(connection, row, ct) : null,
                lockedPeriods = scheduled ? LockedPeriods(StartedPeriods(lifecycle.Instrument, frame.At), settlement, frame.At) : (object?)null,
                lifecycleEligible = behind is null && scheduled && frame.At >= row.Instant("effective_at") && RunningAmendmentCovers(Terms(data, row, frame.Id).Scheduled!),
                lifecycleReason = behind
            };
        }
        var terms = await RetainedTerms(connection, frame, Terms(data, row, frame.Id), row.Id("instrument_id"), ct); var value = await Price(connection, data, frame, terms, row.Id("instrument_id"), row.Id("fixed_side_id"), row.Id("floating_side_id"), ct);
        if (terms.Scheduled is null) ValidateProjections(value, row);
        var locked = terms.Scheduled is null ? (ImmutableArray<SwapLockedPeriod>?)null : LockedPeriods(StartedPeriods(ResolveScheduled((await ScheduledMarket(connection, data, frame, terms.DefinitionRevisionId, ct)).Data, terms, row.Id("instrument_id")).Instrument, frame.At), settlement, frame.At);
        return new
        {
            state = State(data, row, frame.Id),
            history = history.ToImmutable(),
            valuation = Value(value),
            quantityInputs = terms.Scheduled is null ? null : await RetainedQuantityInputs(connection, row, ct),
            catalog = await Catalog(connection, data, frame, ct, terms),
            lockedPeriods = locked,
            lifecycleReason = behind,
            lifecycleEligible = behind is null && (terms.Scheduled is not null ? frame.At >= row.Instant("effective_at") && (locked!.Value.IsEmpty || RunningAmendmentCovers(terms.Scheduled)) : frame.At < row.Instant("first_fixing_at") && (row.OptionalText("first_floating_fixing") is not { } firstFixing || frame.At < SchedulePreview.ParseAt(firstFixing)) && frame.At >= row.Instant("effective_at"))
        };
    }
    internal async Task<SideScheduleSnapshot> InspectSchedule(NpgsqlConnection connection, PreviewData data, InputFrame frame, JsonElement row,
     ImmutableArray<BookedScheduleSide> headers, int slot, CancellationToken ct)
    {
        (data, frame) = await ScheduledMarket(connection, data, frame, row.Id("definition_revision_id"), ct);
        var side = headers.Single(s => s.Slot == slot); var terms = Terms(data, row, frame.Id);
        var settlement = await SettlementState(connection, row.Id("trade_id"), ct);
        async Task<SideScheduleSnapshot> Plan(string refusal)
        {
            var program = (await new RetainedScheduleStore(database).LoadPrograms(connection, row.Id("instrument_id"), frame.ContextId, frame.At, ct)).Single(p => p.Slot == slot);
            var context = (await new KnowledgeResolver(manifest.CatalogId).Read(connection, frame.ContextId!.Value, ct)).Context;
            return SideScheduleSnapshot.Plan(side.SideId, frame.Id, frame.ContextId.Value, $"side_{slot}", program.Program, BookedScheduleSources.Utc, frame.At, SchedulePreview.ParseAt(context.KnownAt), refusal);
        }
        // Binding cash must never be substituted by ordinary reusable Side PV.
        if (settlement.GetProperty("occurrences").GetArrayLength() != 0) return await Plan("swap_binding_cash_inspection_unavailable");
        try
        {
            var value = await Price(connection, data, frame, terms, row.Id("instrument_id"), row.Id("fixed_side_id"), row.Id("floating_side_id"), ct);
            if (terms.Scheduled is null) ValidateProjections(value, row);
            return BookedScheduleSources.Inspect(value.Instrument, headers, value.Quantity.Amount)[slot];
        }
        catch (MarketDataException error) when (error.Code == "side_payment_due") { return await Plan(error.Code); }
    }
    private static object? CanonicalFloating(SwapFloatingInput? side) => side is null ? null : new
    {
        curve = Required(side.Curve),
        index = side.ContractObservations is null ? Required(side.Index) : side.Index,
        currency = Required(side.Currency),
        from = Date(side.DeliveryFrom),
        to = Date(side.DeliveryTo),
        fixing = side.FirstFixingAt is { } fixing ? SchedulePreview.ParseAt(fixing).ToUniversalTime() : (DateTimeOffset?)null,
        payment = side.PaymentAt is { } payment ? SchedulePreview.ParseAt(payment).ToUniversalTime() : (DateTimeOffset?)null,
        side.PaymentSchedule,
        averaging = Sampling(side),
        spread = ExactDecimal.Parse(side.Spread ?? "0").ToString(),
        side.CustomProjection,
        side.Settlement,
        side.ContractObservations,
        observationSchedule = side.ObservationSchedule is { } observation ? observation with
        {
            Quantities = observation.Quantities is { } quantities ? quantities.Select(row => row with { Quantity = row.Quantity with { Value = ExactDecimal.Parse(row.Quantity.Value).ToString() } }).ToImmutableArray() : null
        } : null
    };
    private async Task<SwapWriteRequest> BookingTerms(NpgsqlConnection connection, InputFrame frame, SwapWriteRequest body, CancellationToken ct)
    {
        TradeAnnotations.RequireServerFacts(body.ExecutedAt, body.TraderId, body.TraderRevision, body.TradeDate);
        if (body.TradeId is not { } trade) return body with { ExecutedAt = frame.At.ToString("O", CultureInfo.InvariantCulture), TradeDate = Date(DateOnly.FromDateTime(DateTime.UtcNow)) };
        var rows = await Rows(connection, trade, ct); if (rows.IsEmpty) throw Error("swap_trade", "The retained trade is unavailable.");
        var head = rows[^1]; return body with { ExecutedAt = head.Text("execution_at"), TradeDate = head.OptionalText("trade_date") ?? head.Text("booking_date"), TraderId = head.OptionalId("trader_id"), TraderRevision = head.OptionalText("trader_revision") is { } version ? int.Parse(version, CultureInfo.InvariantCulture) : null };
    }
    // Every floating side's own projection, before any other term is read (CustomCurves.RequireTradeProjections).
    private Task RequireTradeProjections(NpgsqlConnection connection, SwapWriteRequest body, CancellationToken ct) =>
     CustomCurves.RequireTradeProjections(connection, database, new[] { body.Floating, body.FirstFloating }
      .Concat(body.Scheduled is { } scheduled ? new[] { scheduled.First, scheduled.Second }.SelectMany(side => side is { Periods.IsDefault: false } ? side.Periods : []).Select(period => period?.Floating) : [])
      .Select(floating => floating?.CustomProjection), ct);
    public async Task<object> Preview(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body, CancellationToken ct)
    {
        await RequireTradeProjections(connection, body, ct);
        if (body.Scheduled is not null) return await PreviewScheduled(connection, data, frame, body, ct);
        body = await BookingTerms(connection, frame, body, ct);
        RequireWriteRules(data, body);
        await TradeAnnotations.Validate(connection, manifest.CatalogId, body.TraderId, body.TraderRevision, body.Memo, SchedulePreview.ParseAt(body.ExecutedAt), ct);
        await TradeParties.Validate(connection, manifest.CatalogId, TradeParties.Payload(body.TradeDate, body.LegalEntityId, body.LegalEntityRevision, body.CounterpartyId, body.CounterpartyRevision), SchedulePreview.ParseAt(body.ExecutedAt), ct);
        if (SchedulePreview.ParseAt(body.ExecutedAt) > frame.At || !(await BookScope.Read(connection, manifest.CatalogId, ct)).Any(b => b.Id("id") == body.BookId))
            throw Error("swap_input", "Choose an available book and execution no later than As of.");
        SwapWriteRequest? booked = null;
        if (body.TradeId is { } trade)
        {
            var rows = await Rows(connection, trade, ct); if (rows.IsEmpty) throw Error("swap_trade", "The retained trade is unavailable.");
            var head = rows[^1]; var original = await ScheduledMarket(connection, data, frame, head.Id("definition_revision_id"), ct);
            await RequireSettlementOrder(connection, trade, frame.At, ct);
            var retained = Terms(original.Data, head, original.Frame.Id); booked = retained;
            if (body.ExpectedRevision != int.Parse(head.Text("revision"), CultureInfo.InvariantCulture) || body.ExpectedRevision >= 256 ||
             SchedulePreview.ParseAt(body.EffectiveAt) != frame.At || frame.At < head.Instant("effective_at") ||
             string.IsNullOrWhiteSpace(body.Reason) || body.Reason.Length > 500 ||
             frame.At >= head.Instant("first_fixing_at") || (head.OptionalText("fixed_payment") is { } fp && PaymentDatePolicy.IsOverdue(SchedulePreview.ParseAt(fp), frame.At)) || PaymentDatePolicy.IsOverdue(head.Instant("floating_payment"), frame.At) ||
             body.Fixed?.Currency != retained.Fixed?.Currency || body.FirstFloating?.Currency != retained.FirstFloating?.Currency || body.Floating?.Currency != retained.Floating!.Currency)
                throw Error("swap_amendment", "Amend only the latest eligible revision at As of, with a reason and compatible exact market and currency references.");
            if (head.OptionalText("first_floating_fixing") is { } firstFixing && frame.At >= SchedulePreview.ParseAt(firstFixing)) throw Error("swap_amendment", "The retained first floating side requires actual fixing state.");
            var selectedData = data;
            if (body.DefinitionRevisionId != data.DefinitionRevision.RevisionId)
                selectedData = One((await database.ReadInputMarkets(connection, frame, ct, data)).Where(m => m.Data.DefinitionRevision.RevisionId == body.DefinitionRevisionId)).Data;
            if (One(selectedData.Definitions["curves"].Where(c => c.Text("code") == body.Floating!.Curve)).Text("quote_code") != head.Text("quote_code"))
                throw Error("swap_amendment", "The replacement curve must preserve the retained exact quote and quantity specification.");
        }
        else if (body.ExpectedRevision is not null) throw Error("swap_input", "A new trade has no prior revision.");
        var value = await Price(connection, data, frame, body, null, null, null, ct); return new { expectedRevision = body.ExpectedRevision, valuation = Value(value), changeReview = booked is null ? null : ReviewChanges(booked, body) };
    }
    public async Task<JsonElement> Save(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body, CancellationToken ct)
    {
        if (body.DefinitionRevisionId != data.DefinitionRevision.RevisionId)
        {
            var selected = One((await database.ReadInputMarkets(connection, frame, ct, data)).Where(m => m.Data.DefinitionRevision.RevisionId == body.DefinitionRevisionId));
            data = selected.Data; frame = selected.Frame;
        }
        if (body.Scheduled is not null) return await SaveScheduled(connection, data, frame, body, ct);
        RequireSideKinds(body);
        return await SaveComposed(connection, data, frame, body, ct);
    }
    internal async Task<RetainedScheduleTerms> PrepareScheduleTerms(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body, CancellationToken ct)
    {
        await RequireTradeProjections(connection, body, ct);
        await RetainedScheduleStore.RequireOperationProduct(connection, manifest.CatalogId, body.OperationId, false, ct);
        if (body.DefinitionRevisionId != data.DefinitionRevision.RevisionId)
        {
            var market = One((await database.ReadInputMarkets(connection, frame, ct, data)).Where(m => m.Data.DefinitionRevision.RevisionId == body.DefinitionRevisionId));
            data = market.Data; frame = market.Frame;
        }
        SidedInstrument instrument;
        if (body.Scheduled is not null) instrument = await WithBookingRead(connection, frame, async (selected, pinned) =>
        {
            var preview = (ScheduledPreview)await PreviewScheduled(connection, selected, pinned, body, ct);
            if (preview.ChangeReview is { Action: "keep_booked_terms" }) throw Error("swap_no_change", "Change at least one booked trade term before submitting an amendment.");
            return preview.Prepared.Instrument;
        }, ct);
        else
        {
            RequireWriteRules(data, body); await ValidateBookingPrice(connection, data, frame, body, ct);
            data = await SideCalendarPolicies.Prepare(connection, data, SideCalendarPolicies.Inputs(body), ct);
            instrument = Resolve(data, body).Instrument;
        }
        return new(data.DefinitionRevision, data.ReferenceRevision, instrument);
    }
    private async Task ValidateBookingPrice(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapWriteRequest body, CancellationToken ct) =>
     _ = await WithBookingRead(connection, frame, (selected, pinned) => Price(connection, selected, pinned, body, null, null, null, ct), ct);
    private Task<T> WithBookingRead<T>(NpgsqlConnection connection, InputFrame frame, Func<PreviewData, InputFrame, Task<T>> read, CancellationToken ct) =>
     TradingBookingRead.Run(database, connection, frame, read, ct);
    public async Task<JsonElement> Status(NpgsqlConnection connection, Guid operation, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw Error("swap_input", "A retained operation identity is required.");
        await using var command = ScheduleStore.Command(connection, "SELECT security.swap_operation_status($1,$2)::text", manifest.CatalogId, operation);
        return JsonSerializer.Deserialize<JsonElement>(await command.ExecuteScalarAsync(ct) is string text ? text : "{\"found\":false}");
    }
    internal sealed record HoldingsResult(ImmutableArray<JsonObject> Rows, int Valuations, int SupplementalMarketLoads, ImmutableArray<(JsonElement Row, string Reason)> Unvalued);
    internal async Task<HoldingsResult> Holdings(NpgsqlConnection connection, PreviewData data, InputFrame frame, ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds, CancellationToken ct, TradePositionSelection? selected = null, ImmutableHashSet<Guid>? trades = null)
    {
        var run = await BlotterRun(connection, data, frame, bookIds, portfolioIds, ct, selected, trades);
        var rows = ImmutableArray.CreateBuilder<JsonObject>();
        await foreach (var unit in run.Units(ct)) rows.AddRange(unit);
        return new(rows.ToImmutable(), run.Valuations, run.SupplementalMarketLoads, run.Unvalued);
    }
    // The Blotter's swaps and heat-rate swaps: each held trade's head revision in scope, read before any is valued.
    internal async Task<SwapBlotterRun> BlotterRun(NpgsqlConnection connection, PreviewData data, InputFrame frame, ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds, CancellationToken ct, TradePositionSelection? selected = null, ImmutableHashSet<Guid>? trades = null)
    {
        var books = await BookScope.Read(connection, manifest.CatalogId, ct);
        var scope = BookScope.Select(books, bookIds, portfolioIds).Select(book => book.Id("id")).ToImmutableArray();
        JsonElement[] rows = scope.IsEmpty ? [] : (await Rows(connection, selected?.TradeId, ct, scope, trades)).ToArray();
        selected?.Require(rows);
        if (selected is not null && rows.Any(r => (r.Text("implementation") == CrossCommodityScheduledSwap.Implementation ? "heat_rate" : "financial_swap") != selected.InstrumentType))
            throw TradePositionSelection.Unavailable();
        return new(this, connection, data, frame, books, rows);
    }
    internal sealed class SwapBlotterRun(SwapStore store, NpgsqlConnection connection, PreviewData data, InputFrame frame, ImmutableArray<JsonElement> books, JsonElement[] rows) : IBlotterProductRun
    {
        public int Positions => rows.Length;
        // Known once Units completes.
        internal int Valuations { get; private set; }
        internal int SupplementalMarketLoads { get; private set; }
        internal ImmutableArray<(JsonElement Row, string Reason)> Unvalued { get; private set; } = [];
        // Each held trade is one unit, in the order of its rows; the run's caches are shared by its trades.
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation] CancellationToken ct)
        {
            var work = new Work();
            await foreach (var unit in store.Value(connection, data, frame, books, rows, work, ct).WithCancellation(ct))
            {
                // Request-local work so far: each valuation attempted, whether or not the close could value it.
                (Valuations, SupplementalMarketLoads, Unvalued) = (work.Valuations, work.SupplementalMarketLoads, work.Unvalued.ToImmutable());
                yield return unit;
            }
        }
    }
    // The request-local work a run has done so far: valuations attempted, market loads beyond the context's own and positions left unvalued.
    private sealed class Work { internal int Valuations; internal int SupplementalMarketLoads; internal readonly ImmutableArray<(JsonElement Row, string Reason)>.Builder Unvalued = ImmutableArray.CreateBuilder<(JsonElement Row, string Reason)>(); }
    private async IAsyncEnumerable<ImmutableArray<JsonObject>> Value(NpgsqlConnection connection, PreviewData data, InputFrame frame, ImmutableArray<JsonElement> books, JsonElement[] rows,
     Work work, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var valued in BlotterPricing.Run(PrepareRows(connection, data, frame, books, rows, work, ct), ct))
        {
            if (valued.Reason is { } reason) work.Unvalued.Add((valued.Head, reason));
            yield return [valued.Row];
        }
    }
    private sealed record PricedRow(JsonObject Row, JsonElement Head, string? Reason);
    private sealed record PreparedUnit(SidedInstrument Instrument, BlotterPricing.Once<(FinancialSwapEvaluation? Value, string? Reason)> Value);
    private static BlotterPricing.Once<(FinancialSwapEvaluation? Value, string? Reason)> Unit(Func<CancellationToken, FinancialSwapEvaluation> calculate) => new(ct =>
    {
        try { return (calculate(ct), null); }
        catch (MarketDataException error) when (ValuationStatus.PositionSpecific(error)) { return (null, error.Code); }
    });
    private async IAsyncEnumerable<Func<CancellationToken, PricedRow>> PrepareRows(NpgsqlConnection connection, PreviewData data, InputFrame frame, ImmutableArray<JsonElement> books, JsonElement[] rows,
     Work work, [EnumeratorCancellation] CancellationToken ct)
    {
        // This cache cannot outlive the authorized read operation. Economic identity
        // includes discounting and distinguishes unit work under this context.
        // Every other bundle a held swap is booked in is required at this close: one with no frame there refuses the read, saying so.
        var required = rows.Select(r => r.Id("definition_revision_id")).Where(r => r != data.DefinitionRevision.RevisionId).ToHashSet();
        var markets = required.Count == 0 ? [] : await database.ReadInputMarkets(connection, frame, ct, data, required);
        var values = new Dictionary<(DefinitionIdentity Economics, DefinitionIdentity Binding, Guid RetainedId), PreparedUnit>();
        var identities = new Dictionary<Guid, ((DefinitionIdentity Economics, DefinitionIdentity Binding, Guid RetainedId) Key, FinancialSwapInstrument Instrument)>();
        var scheduledValues = new Dictionary<(DefinitionRevision Definition, Guid Instrument), PreparedUnit>();
        var schedules = new RetainedScheduleStore(database);
        var sourceHistories = new ContractObservationSamples.History();
        var preparationScope = new CustomCurves.PreparationScope();
        // Settlement lifecycle remains specific to each binding. Projected scheduled
        // positions share only the unit value of their exact retained instrument.
        var bindingValuations = 0;
        work.SupplementalMarketLoads = markets.IsEmpty ? 0 : 1;
        foreach (var row in rows)
        {
            var revision = row.Id("definition_revision_id");
            var market = data.DefinitionRevision.RevisionId == revision ? (Data: data, Frame: frame) : One(markets.Where(m => m.Data.DefinitionRevision.RevisionId == revision));
            var terms = Terms(market.Data, row, market.Frame.Id); var id = row.Id("instrument_id");
            var source = market.Data;
            var book = One(books.Where(b => b.Id("id") == row.Id("book_id")));
            SidedInstrument instrument; Func<CancellationToken, HeldValue> calculate;
            // D220: a position-specific failure leaves the position unvalued at the close, with that code; any other failure fails the read.
            var settlement = await SettlementState(connection, row.Id("trade_id"), ct);
            if (settlement.GetProperty("occurrences").GetArrayLength() != 0)
            {
                bindingValuations++;
                PreparedLifecycle? lifecycle = null; string? reason = null;
                try { lifecycle = await PrepareLifecycle(connection, source, market.Frame, row, terms, settlement, ct, schedules, sourceHistories, preparationScope); }
                catch (MarketDataException error) when (ValuationStatus.PositionSpecific(error)) { reason = error.Code; }
                instrument = lifecycle?.Instrument ?? (await ResolveRetained(connection, source, market.Frame, terms, id, row.Id("fixed_side_id"), row.Id("floating_side_id"), ct, schedules)).Instrument;
                calculate = cancellation =>
                {
                    if (lifecycle is null) return new(null, null, reason, "Active", null);
                    try { var value = lifecycle.Calculate(cancellation); return new(Exact(value.Value.RemainingValue), null, null, "Active", LifecycleValue(value.Value)); }
                    catch (MarketDataException error) when (ValuationStatus.PositionSpecific(error)) { return new(null, null, error.Code, "Active", null); }
                };
            }
            else if (terms.Scheduled is not null)
            {
                var key = (source.DefinitionRevision, id);
                if (!scheduledValues.TryGetValue(key, out var scheduled))
                {
                    try
                    {
                        var priced = await PrepareScheduledPrice(connection, source, market.Frame, terms, id, ct, schedules, sourceHistories, preparationScope);
                        scheduled = new(priced.Resolved.Instrument, Unit(priced.Calculate));
                    }
                    catch (MarketDataException error) when (ValuationStatus.PositionSpecific(error))
                    {
                        scheduled = new((await ResolveRetained(connection, source, market.Frame, terms, id, row.Id("fixed_side_id"), row.Id("floating_side_id"), ct, schedules)).Instrument, new(_ => (null, error.Code)));
                    }
                    scheduledValues.Add(key, scheduled);
                }
                instrument = scheduled.Instrument;
                if (instrument.Id != id || !instrument.SupportsQuantityScaling)
                    throw Error("instrument_identity", "Scheduled valuation reuse requires the exact retained instrument and its declared quantity scaling capability.");
                calculate = cancellation =>
                {
                    var unit = scheduled.Value.Value(cancellation);
                    var value = unit.Value?.Scale(new Quantity(ExactDecimal.Parse(Required(terms.Quantity)), instrument.UnitQuantity.Specification));
                    return value is null ? new(null, null, unit.Reason, "Projection", null) : new(Exact(value.ExactPresentValue), null, null, "Projection", null);
                };
            }
            else
            {
                if (!identities.TryGetValue(id, out var identity))
                {
                    var resolved = (FinancialSwapInstrument)(await ResolveRetained(connection, source, market.Frame, terms, id, row.Id("fixed_side_id"), row.Id("floating_side_id"), ct, schedules)).Instrument;
                    identity = ((resolved.EconomicIdentity, resolved.PricingBindingIdentity, id), resolved); identities.Add(id, identity);
                }
                var key = identity.Key; instrument = identity.Instrument;
                // A position-specific failure leaves the unit, and each position holding it, unvalued.
                if (!values.TryGetValue(key, out var prepared))
                {
                    try { prepared = new(instrument, Unit(await PrepareEvaluation(connection, data, frame, terms, id, row.Id("fixed_side_id"), row.Id("floating_side_id"), ct, markets, identity.Instrument, preparationScope))); }
                    catch (MarketDataException error) when (ValuationStatus.PositionSpecific(error)) { prepared = new(instrument, new(_ => (null, error.Code))); }
                    values.Add(key, prepared);
                }
                calculate = cancellation =>
                {
                    var unit = prepared.Value.Value(cancellation);
                    if (unit.Value is not { } unitValue) return new(null, null, unit.Reason, "Projection", null);
                    if (unitValue.Instrument.InstrumentId != id) throw Error("instrument_identity", "Equivalent retained terms cannot silently replace an exact published instrument identity.");
                    var value = Scale(unitValue, terms); ValidateProjections(value, row);
                    // A mark is the floating side's one reset price; an averaged side has several and so no mark.
                    return new(Exact(value.ExactPresentValue), value.Sides[1].Payments[0].Cashflow.Prices is { Length: 1 } resets ? resets[0].ExactPrice : null, null, "Projection", null);
                };
            }
            work.Valuations = values.Count + scheduledValues.Count + bindingValuations;
            yield return cancellation =>
            {
                var held = calculate(cancellation);
                return new(JsonNode.Parse(HoldingRow(source, row, book, terms, instrument, held).GetRawText())!.AsObject(), row, held.Reason);
            };
        }
    }
    // What a held swap's valuation at the close states: its value, its mark when it has one curve price, or the position-specific
    // reason the close cannot value it; whether it is valued as a projection or by its settlement lifecycle, and that lifecycle's measures.
    private sealed record HeldValue(string? PresentValue, ExactUnitPrice? Mark, string? Reason, string Settlement, object? Lifecycle);
    // A held swap's Blotter row: its booked facts from its retained terms and resolved instrument, and what its valuation states.
    // A scheduled swap states no single quantity or mark, a fixed price only when every fixed period shares it, its delivery as the
    // envelope of its periods and, when its periods project from several curves, those markets together. A swap valued by its
    // settlement lifecycle states no curve mark.
    private JsonElement HoldingRow(PreviewData source, JsonElement row, JsonElement book, SwapWriteRequest terms, SidedInstrument instrument, HeldValue held)
    {
        var scheduled = terms.Scheduled;
        var plans = instrument.Sides.SelectMany(s => ((SidePaymentSchedule)s.Side.GenerateSchedule()).Payments).ToArray();
        var fixedPrices = ((SidePaymentSchedule)instrument.Sides[0].Side.GenerateSchedule()).Payments
         .SelectMany(payment => payment.Prices.Select(term => term.FixedPrice?.At(term.FixedPriceDate ?? payment.DeliveryFrom))).Distinct().ToArray();
        var commonFixedPrice = fixedPrices is [ExactUnitPrice price] ? price.ToUnitPriceExact().Value.ToString() : null;
        var projectionCurves = scheduled is null ? null : new[] { scheduled.First, scheduled.Second }.SelectMany(s => s.Periods).Select(p => p.Floating?.Curve).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();
        var marketKey = projectionCurves is { Length: > 1 } ? JsonSerializer.Serialize(projectionCurves) : null;
        var marketLabel = marketKey is null ? null : string.Join(" / ", projectionCurves!.Select(code => One(source.Definitions["curves"].Where(c => c.Text("code") == code)).Text("name")));
        var quote = ((FloatingSide)instrument.Sides[1].Side).Quote;
        // A scheduled swap's binding holds its first side's canonical total, which is no single quantity of the trade.
        var quantity = scheduled is null ? new Quantity(ExactDecimal.Parse(Required(terms.Quantity)), instrument.UnitQuantity.Specification).Amount.ToString() : null;
        var currency = One(source.References["currencies"].Where(c => c.Text("code") == instrument.Currency.Code));
        var specification = One(source.References["quantity_specifications"].Where(q => q.Text("code") == instrument.UnitQuantity.Specification.Code));
        var unit = One(source.References["units"].Where(u => u.Text("code") == specification.Text("unit_code")));
        return Json(new
        {
            booking = TradeParties.State(manifest.CatalogId, row),
            bookingFacts = TradeAnnotations.Facts(row),
            traderId = row.Id("booker_id"),
            trader = row.Text("booker_name"),
            traderCode = row.Text("booker_login"),
            memo = row.OptionalText("memo"),
            tradeId = row.Id("trade_id"),
            tradeReference = TradingReference.Trade(row),
            instrumentId = row.Id("instrument_id"),
            instrumentReference = TradingReference.Instrument(row),
            bindingId = row.Id("binding_id"),
            revision = row.Text("revision"),
            bookId = row.Id("book_id"),
            book = book.Text("name"),
            portfolioId = book.Id("portfolio_id"),
            portfolio = book.Text("portfolio"),
            instrumentType = instrument is CrossCommodityScheduledSwap ? "heat_rate" : "financial_swap",
            definitionRevisionId = row.Id("definition_revision_id"),
            contractId = row.Id("instrument_id"),
            contractIdentityKind = scheduled is null ? "swap_instrument" : "scheduled_swap_instrument",
            curve = row.Text("curve_code"),
            marketKey,
            marketLabel,
            projectionCurves,
            commodity = source.Commodity(row.Text("curve_code")),
            direction = Direction(instrument),
            deliveryFrom = scheduled is null ? row.Text("floating_from") : Date(plans.Min(p => p.DeliveryFrom)),
            deliveryTo = scheduled is null ? row.Text("floating_to") : Date(plans.Max(p => p.DeliveryTo)),
            quoteMultiplier = quote.Multiplier.ToString(),
            lots = (string?)null,
            quantity,
            unit = unit.Text("symbol"),
            quantitySpecification = instrument.UnitQuantity.Specification,
            currencyReference = instrument.Currency,
            priceUnitReference = new { quote.Currency, quote.Quantity, multiplier = quote.Multiplier.ToString() },
            priceUnitLabel = source.UnitLabel(PriceUnit.FromQuote(quote)),
            executedAt = row.Text("booked_at"),
            executionPrice = (string?)null,
            fixedPrice = scheduled is null ? row.OptionalText("fixed_price") : commonFixedPrice,
            mark = held.Mark is null ? null : ExactPrice(held.Mark),
            markMinusPrice = MarkMinusPrice(instrument, held.Mark),
            executionPnl = (string?)null,
            presentValue = held.PresentValue,
            currency = currency.Text("display_code"),
            settlement = held.Settlement,
            lifecycle = held.Lifecycle,
            unavailableReason = held.Reason
        });
    }
}
