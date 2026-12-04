using System.Collections.Immutable;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Margin;

public sealed record NativeScenarioScanContext
{
    public DateOnly EffectiveDate { get; }
    public DateOnly PublicationDate { get; }
    public string ParameterSetVersion { get; }
    public DateTimeOffset MarketCutUtc { get; }
    public string ExchangeCode { get; }
    public string ProductCode { get; }
    public string ContractCode { get; }
    public string MaturityPeriod { get; }
    public CurveModel Model { get; }
    public MarketSnapshot Snapshot { get; }
    public FuturesMarketBinding Binding { get; }
    public InputKey Input { get; }
    public FuturesSettlementFact Settlement { get; }
    public ExactDecimal ShockFraction { get; }
    public ExactDecimal? MinimumAbsoluteShock { get; }

    public NativeScenarioScanContext(
        DateOnly effectiveDate,
        DateOnly publicationDate,
        string parameterSetVersion,
        DateTimeOffset marketCutUtc,
        string exchangeCode,
        string productCode,
        string contractCode,
        string maturityPeriod,
        CurveModel model,
        MarketSnapshot snapshot,
        FuturesMarketBinding binding,
        InputKey input,
        FuturesSettlementFact settlement,
        ExactDecimal shockFraction,
        ExactDecimal? minimumAbsoluteShock = null)
    {
        if (!ConnectorValidation.IsSupportedDate(effectiveDate) ||
            !ConnectorValidation.IsSupportedDate(publicationDate) ||
            !ConnectorValidation.IsVersion(parameterSetVersion) ||
            !ConnectorValidation.IsStrictUtc(marketCutUtc) ||
            !ConnectorValidation.IsCode(exchangeCode) ||
            !ConnectorValidation.IsCode(productCode) ||
            !ConnectorValidation.IsCode(contractCode) ||
            !ConnectorValidation.IsMaturityPeriod(maturityPeriod) ||
            model is null || snapshot is null || snapshot.Knowledge is null || binding is null || settlement is null ||
            shockFraction.CompareTo(default) <= 0 ||
            (minimumAbsoluteShock is not null && minimumAbsoluteShock.Value.CompareTo(default) <= 0))
            throw new MarketDataException("margin_parameter_format", "Supply explicit dates, parameter version, contract coordinates, model, knowledge-pinned snapshot, binding, settlement and positive shock policy.");
        if (snapshot.MarketCutoff != marketCutUtc || settlement.EffectiveAt > snapshot.ValuationAt ||
            settlement.KnownAt > snapshot.Knowledge.KnownAt ||
            !snapshot.HasCoherentSelections() ||
            input.Series != settlement.NativeObservation.Series ||
            !snapshot.Selections.Any(s => s.Input == input && s.Observation == settlement.NativeObservation))
            throw new MarketDataException("margin_knowledge_cutoff",
                "Scenario snapshot must pin the exact visible settlement observation and agree with MarketCutUtc and ValuationAt.");
        EffectiveDate = effectiveDate;
        PublicationDate = publicationDate;
        ParameterSetVersion = parameterSetVersion;
        MarketCutUtc = marketCutUtc;
        ExchangeCode = exchangeCode;
        ProductCode = productCode;
        ContractCode = contractCode;
        MaturityPeriod = maturityPeriod;
        Model = model;
        Snapshot = snapshot;
        Binding = binding;
        Input = input;
        Settlement = settlement;
        ShockFraction = shockFraction;
        MinimumAbsoluteShock = minimumAbsoluteShock;
    }
}

/// <summary>
/// Reprices real FuturesMarketBinding holdings once under shared ±shock QuoteBump scenarios using
/// LeanETRM's native RiskEngine.Prepare + RiskEngine.CalculateExact valuation boundary.
/// Emits InternalEstimate or SyntheticProxy provenance; never presents results as official clearing margin.
/// </summary>
public sealed class NativeScenarioScanMarginAdapter : IMarginMethodologyAdapter
{
    public const string MethodVersion = "native_futures_pv_scenario_scan_v1";
    public const string SoftwareVersion = "openetrm_native_pv_scan_1.0";

    private readonly NativeScenarioScanContext context;
    private readonly MarginResultKind resultKind;

    public MarginAdapterDescriptor Descriptor { get; }

    public NativeScenarioScanMarginAdapter(
        NativeScenarioScanContext context,
        MarginResultKind resultKind,
        string adapterId = "native_futures_pv_scenario_scan")
    {
        if (context is null) throw new MarketDataException("margin_parameter_missing", "Supply an explicit native scenario scan context.");
        if (resultKind is not (MarginResultKind.SyntheticProxy or MarginResultKind.InternalEstimate))
            throw new MarketDataException("margin_policy_unsupported",
                "Native scenario-scan margin adapter may only emit SyntheticProxy or InternalEstimate provenance.");
        this.context = context;
        this.resultKind = resultKind;
        Descriptor = new(
            adapterId,
            MarginMethodFamily.InternalScenarioScan,
            MethodVersion,
            [resultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: false,
            "Project-owned native futures PV scenario-scan margin estimator using shared RiskEngine quote shocks.");
    }

    public Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != MarginMethodFamily.InternalScenarioScan || request.MethodVersion != MethodVersion)
            throw new MarketDataException("margin_policy_unsupported", "Request method does not match native futures PV scenario-scan adapter.");
        if (resultKind == MarginResultKind.SyntheticProxy && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy margin evaluation.");
        if (request.Scope.Direction != MarginDirection.ClearedAccountRequirement)
            throw new MarketDataException("margin_scope_mismatch", "Native futures scenario-scan margin requires ClearedAccountRequirement scope.");
        if (request.ParameterSetVersion != context.ParameterSetVersion)
            throw new MarketDataException("margin_parameter_missing", "Requested parameter version does not match loaded scenario context.");
        if (request.EffectiveDate != context.EffectiveDate)
            throw new MarketDataException("margin_parameter_missing", "Requested effective date does not match loaded scenario context.");
        if (context.PublicationDate > DateOnly.FromDateTime(request.KnowledgeCutoffUtc.UtcDateTime) ||
            context.Settlement.KnownAt > request.KnowledgeCutoffUtc)
            throw new MarketDataException("margin_knowledge_cutoff", "Scenario settlement or parameters became known after the requested knowledge cutoff.");
        if (context.Snapshot.Knowledge is not { } knowledge ||
            knowledge.KnownAt != request.KnowledgeCutoffUtc ||
            context.Snapshot.ValuationAt != request.ValuationAtUtc ||
            context.Snapshot.MarketCutoff != context.MarketCutUtc)
            throw new MarketDataException("margin_knowledge_cutoff", "Scenario snapshot valuation instant, market cutoff and knowledge cutoff must match the margin request.");
        if (request.CalculationCurrency != context.Binding.Quote.Currency)
            throw new MarketDataException("margin_currency_mismatch", "Calculation currency must match the futures contract quote currency.");

        var currency = request.CalculationCurrency;
        var zero = ExactMoney.Parse("0", currency);

        var shockSize = ResolveShockSize(context.Settlement.NativeObservation.Value, context.ShockFraction, context.MinimumAbsoluteShock);
        var bump = new QuoteBump(context.Input, context.Binding.Quote.Key, PriceUnit.FromQuote(context.Binding.Quote), shockSize, QuoteBump.Convention);

        ExactMoney totalBasePv = zero;
        ExactMoney totalDownPv = zero;
        ExactMoney totalUpPv = zero;
        ExactMoney totalMarginExact = zero;
        var breakdowns = ImmutableArray.CreateBuilder<MarginGroupBreakdown>();

        var grouped = request.Positions.GroupBy(p => p.OffsetGroupCode, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in grouped)
        {
            var items = group.ToArray();
            foreach (var pos in items)
            {
                if (pos.InstrumentKind != ExecutionInstrumentKind.Future)
                    throw new MarketDataException("margin_policy_unsupported", "Native futures PV scenario scan supports listed Future positions only.");
                if (pos.ExchangeCode != context.ExchangeCode ||
                    pos.ProductCode != context.ProductCode ||
                    pos.ContractCode != context.ContractCode ||
                    pos.MaturityPeriod != context.MaturityPeriod)
                    throw new MarketDataException("margin_position_unmapped",
                        $"Position {pos.ExchangeCode}/{pos.ProductCode}/{pos.ContractCode}/{pos.MaturityPeriod} does not match scenario binding {context.ExchangeCode}/{context.ProductCode}/{context.ContractCode}/{context.MaturityPeriod}.");
            }

            ExactMoney groupStandalone = zero;
            ExactMoney groupMargin;
            ExactMoney groupBase = zero;
            ExactMoney groupDown = zero;
            ExactMoney groupUp = zero;

            if (request.Scope.GrossPositionMargined)
            {
                groupMargin = zero;
                foreach (var pos in items)
                {
                    if (pos.LongLots.CompareTo(default) > 0)
                    {
                        var (b, d, u, loss) = EvaluatePortfolio(request, [(pos.PositionId, pos.LongLots)], bump, ct);
                        groupBase = groupBase.Add(b);
                        groupDown = groupDown.Add(d);
                        groupUp = groupUp.Add(u);
                        groupStandalone = groupStandalone.Add(loss);
                        groupMargin = groupMargin.Add(loss);
                    }
                    if (pos.ShortLots.CompareTo(default) > 0)
                    {
                        var (b, d, u, loss) = EvaluatePortfolio(request, [(pos.PositionId, -pos.ShortLots)], bump, ct);
                        groupBase = groupBase.Add(b);
                        groupDown = groupDown.Add(d);
                        groupUp = groupUp.Add(u);
                        groupStandalone = groupStandalone.Add(loss);
                        groupMargin = groupMargin.Add(loss);
                    }
                }
            }
            else
            {
                foreach (var pos in items)
                {
                    if (pos.NetLots.CompareTo(default) != 0)
                    {
                        var (_, _, _, singleLoss) = EvaluatePortfolio(request, [(pos.PositionId, pos.NetLots)], bump, ct);
                        groupStandalone = groupStandalone.Add(singleLoss);
                    }
                }
                var nonZero = items.Where(p => p.NetLots.CompareTo(default) != 0).Select(p => (p.PositionId, p.NetLots)).ToArray();
                if (nonZero.Length == 0)
                {
                    groupMargin = zero;
                }
                else
                {
                    var (b, d, u, loss) = EvaluatePortfolio(request, nonZero, bump, ct);
                    groupBase = b;
                    groupDown = d;
                    groupUp = u;
                    groupMargin = loss;
                }
            }

            totalBasePv = totalBasePv.Add(groupBase);
            totalDownPv = totalDownPv.Add(groupDown);
            totalUpPv = totalUpPv.Add(groupUp);
            totalMarginExact = totalMarginExact.Add(groupMargin);

            var rStandalone = groupStandalone.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var rPortfolio = groupMargin.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var scenarioExpl = $"Native futures PV scan (shock=+/-{shockSize}): base-pv={groupBase.ToExactString()}, down-pv={groupDown.ToExactString()}, up-pv={groupUp.ToExactString()}";
            breakdowns.Add(new(group.Key, rStandalone, rPortfolio, rPortfolio.Subtract(rStandalone),
                "native_futures_pv_symmetric_shock",
                [new(ClearingMarginComponent.InitialMargin, rPortfolio, group.Key, scenarioExpl)]));
        }

        var totalIm = totalMarginExact.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
        var inputSha = request.ComputeInputSha256();
        var outputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            resultKind = resultKind.ToString(),
            initialMargin = totalIm.ToExactString(),
            basePv = totalBasePv.ToExactString(),
            downPv = totalDownPv.ToExactString(),
            upPv = totalUpPv.ToExactString(),
            shock = shockSize.ToString(),
            currency = currency.Code
        });

        var summaryExpl = $"Native futures PV two-scenario scan: base-pv={totalBasePv.ToExactString()}, down-pv={totalDownPv.ToExactString()}, up-pv={totalUpPv.ToExactString()}";
        return Task.FromResult(new MarginAssessmentReceipt(
            request.RequestId, Descriptor.AdapterId, MarginMethodFamily.InternalScenarioScan,
            MethodVersion, context.ParameterSetVersion, SoftwareVersion, resultKind, request.Purpose,
            request.Scope, context.EffectiveDate, context.PublicationDate, request.ValuationAtUtc,
            request.KnowledgeCutoffUtc, currency, totalIm, null, null, totalIm, breakdowns.ToImmutable(),
            [new(ClearingMarginComponent.InitialMargin, totalIm, null, summaryExpl)],
            [.. request.Positions.Select(p => p.PositionId)], inputSha, outputSha, [], isOfficialClearingStatement: false));
    }

    private (ExactMoney BasePv, ExactMoney DownPv, ExactMoney UpPv, ExactMoney WorstLoss) EvaluatePortfolio(
        MarginCalculationRequest request,
        (Guid PositionId, ExactDecimal SignedLots)[] legs,
        QuoteBump bump,
        CancellationToken ct)
    {
        var knowledge = context.Snapshot.Knowledge!;
        var book = ContractIdentity.FromCanonical($"openetrm-native-margin-scan-v1:{request.CalculationCurrency.Revision.CatalogId:D}:book");
        var trades = ImmutableArray.CreateBuilder<Trade>(legs.Length);
        var states = ImmutableDictionary.CreateBuilder<MeasureBinding, IBindingValuationState>();
        var executedAt = context.Binding.EligibleFrom;
        var executionPrice = new UnitPrice(context.Settlement.NativeObservation.Value, context.Binding.Quote);

        foreach (var (positionId, signedLots) in legs)
        {
            var holding = FuturesExecution.Bind(positionId, context.Binding, signedLots, executionPrice,
                executedAt, FuturesSettlementState.Unprocessed);
            trades.Add(new(positionId, book, [holding]));
            states.Add(new(positionId, holding.Id), new FuturesMarginState(
                positionId, holding.Id, book, holding.Quantity, context.Binding.Instrument.SeriesKey,
                context.Settlement.Price, context.Settlement.EffectiveAt, context.Settlement.KnownAt,
                FuturesMarginState.Version, FuturesMarginStatus.Open, context.Settlement,
                knowledge.ContextId, knowledge.KnownAt, 1, 1));
        }

        var setup = new ValuationSetup(ValuationMeasure.PresentValue,
            ImmutableDictionary<Guid, FuturesMarketBinding>.Empty.Add(context.Binding.Instrument.Id, context.Binding), null)
        {
            BindingStates = states.ToImmutable()
        };
        var portfolio = ValuationPortfolio.FromTrades(trades.MoveToImmutable(), setup);
        var prepared = RiskEngine.Prepare(context.Model, context.Snapshot, [portfolio], ct);
        var values = RiskEngine.CalculateExact(prepared, [bump], RiskEngine.ExactNumericalPolicy, ct)
            .Groups.Single().Factors.Single().Totals.Single().Values;

        var zero = ExactMoney.Parse("0", request.CalculationCurrency);
        var upLoss = values.Base.Subtract(values.Up);
        var downLoss = values.Base.Subtract(values.Down);
        var worst = upLoss.CompareTo(downLoss) > 0 ? upLoss : downLoss;
        if (worst.CompareTo(zero) < 0) worst = zero;
        return (values.Base, values.Down, values.Up, worst);
    }

    private static ExactDecimal ResolveShockSize(ExactDecimal mark, ExactDecimal shockFraction, ExactDecimal? minAbsoluteShock)
    {
        var absMark = mark.CompareTo(default) < 0 ? -mark : mark;
        var ratio = new SignedRatio(absMark.ScaledValue, ExactDecimal.WorkingScale) *
                    new SignedRatio(shockFraction.ScaledValue, ExactDecimal.WorkingScale);
        var scaled = IntegerRounding.RoundQuotient(ratio.Numerator * ExactDecimal.WorkingScale, ratio.Denominator, MidpointRounding.ToEven);
        var pctShock = ExactDecimal.FromScaled(scaled);
        if (minAbsoluteShock is { } floor && floor.CompareTo(pctShock) > 0)
            return floor;
        if (pctShock.CompareTo(default) <= 0)
            throw new MarketDataException("margin_numeric",
                "Percentage shock produced a zero shock for a zero settlement price; supply an explicit MinimumAbsoluteShock policy.");
        return pctShock;
    }
}

public enum SyntheticScenarioVenue { Cme = 1, Ice }

public sealed record SyntheticScenarioMarginResult(
    SyntheticScenarioVenue Venue,
    CapturedSettlementPrice Settlement,
    MarginCalculationRequest Request,
    MarginAssessmentReceipt Receipt);

/// <summary>
/// Offline synthetic CME/ICE temporal settlement-correction + native futures PV margin demo runner.
/// Uses invented synthetic contracts (XTS currency) and exercises D375 knowledge cutoffs through native RiskEngine PV.
/// </summary>
public static class SyntheticScenarioMarginDemo
{
    public static readonly DateOnly BusinessDate = new(2040, 11, 15);
    public static readonly DateTimeOffset MarketCutUtc = new(2040, 11, 15, 20, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset OriginalCutoffUtc = MarketCutUtc.AddMinutes(20);
    public static readonly DateTimeOffset CorrectedCutoffUtc = OriginalCutoffUtc.AddDays(1);

    public static async Task<SyntheticScenarioMarginResult> RunAsync(
        SyntheticScenarioVenue venue,
        DateTimeOffset knowledgeCutoffUtc,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!ConnectorValidation.IsStrictUtc(knowledgeCutoffUtc))
            throw new MarketDataException("margin_request", "Supply an explicit supported UTC knowledge cutoff.");

        var (venueCode, provider, exchange, clearingHouse, originalPrice, correctedPrice, lotSize, firstLots, secondLots) = venue switch
        {
            SyntheticScenarioVenue.Cme => ("cme", "CME", "NYMEX", "CME_CLEARING", "80", "84", "10", "3", "-1"),
            SyntheticScenarioVenue.Ice => ("ice", "ICE", "IFED", "ICE_CLEAR_US", "50", "55", "5", "-4", "1"),
            _ => throw new MarketDataException("margin_request", "Select SyntheticScenarioVenue.Cme or SyntheticScenarioVenue.Ice.")
        };

        Guid Id(string key) => ContractIdentity.FromCanonical($"openetrm-synthetic-margin-demo-v1:{venueCode}:{key}");
        var reference = new ReferenceRevision(Id("catalog"), Id("reference"));
        var definitions = new DefinitionRevision(reference.CatalogId, Id("definitions"));
        ReferenceKey Ref(string code) => new(reference, code);

        var source = Ref($"synthetic-{venueCode}-settlements-v1");
        var currency = Ref("XTS");
        var quantity = new QuantitySpecification(Ref("synth-qty"), Ref("synth-commodity"), Ref("synth-basis"),
            Ref("synth-unit"), Ref("synth-dimension"));
        var tick = ExactDecimal.Parse("0.01");
        var quote = new QuoteSpecification(Ref("synth-quote"), QuoteKind.Outright, currency, quantity.Key,
            ExactDecimal.Parse("1"), tick, tick, ExactDecimal.Parse("0.01"), ExactDecimal.Parse("1000"));
        var from = new DateOnly(2040, 12, 1);
        var to = new DateOnly(2041, 1, 1);
        var expiry = new DateTimeOffset(2040, 11, 30, 20, 0, 0, TimeSpan.Zero);
        var series = new FuturesSeriesSpecification(Ref("synth-futures-series"), quantity.Key, currency, quote.Multiplier,
            tick, Ref("synth-location"), Ref("synth-profile"), from, to, expiry, quantity.Key, ExactDecimal.Parse(lotSize),
            LotBasis.FixedTotal, MarketCutUtc.AddDays(-10), "cash");
        var contract = new MarketContract(new(definitions, Id("contract")), ContractKind.Future, from, to, expiry, series.Key);
        var seriesKey = new SeriesKey(definitions, Id("price-series"));
        var curve = new Curve(new(definitions, "synthetic-settlement"), quote.Key, series.Location, series.DeliveryProfile,
            new(SettlementKind.FutureSeries, null, null), CurveRule.Direct, [contract.Key], [],
            ObservationRole.DailySettlement, source, null);

        var productCode = $"SYN_{venueCode.ToUpperInvariant()}_FUT";
        var contractCode = $"{productCode}_204012";
        var origDocSha = ConnectorValidation.Sha256Hex($"synthetic:{venueCode}:rev1:{originalPrice}");
        var corrDocSha = ConnectorValidation.Sha256Hex($"synthetic:{venueCode}:rev2:{correctedPrice}");

        var history = ImmutableArray.Create(
            (KnownAt: OriginalCutoffUtc, Settlement: new CapturedSettlementPrice(
                provider, exchange, productCode, contractCode, "2040-12", ExecutionInstrumentKind.Future, null, null,
                BusinessDate, MarketCutUtc, ObservationRole.DailySettlement, PublicationState.Final, 1,
                ExactDecimal.Parse(originalPrice), "XTS", "UNIT", null, null, origDocSha)),
            (KnownAt: CorrectedCutoffUtc, Settlement: new CapturedSettlementPrice(
                provider, exchange, productCode, contractCode, "2040-12", ExecutionInstrumentKind.Future, null, null,
                BusinessDate, MarketCutUtc, ObservationRole.DailySettlement, PublicationState.Final, 2,
                ExactDecimal.Parse(correctedPrice), "XTS", "UNIT", null, null, corrDocSha)));

        var visible = history.Where(h => h.KnownAt <= knowledgeCutoffUtc).OrderByDescending(h => h.KnownAt).ToArray();
        if (visible.Length == 0)
            throw new MarketDataException("synthetic_settlement_unavailable", "No synthetic settlement revision is visible at the requested knowledge cutoff.");
        var selected = visible[0];

        var input = new InputKey(seriesKey, InputUse.Variable);
        var observation = new MarketObservation(new(reference.CatalogId, Id($"obs-rev-{selected.Settlement.RevisionNumber}")),
            seriesKey, source, ObservationRole.DailySettlement, PublicationState.Final, MarketCutUtc, selected.Settlement.Price);
        var knowledgeId = Id($"knowledge:{knowledgeCutoffUtc.UtcTicks}");
        var snapshot = new MarketSnapshot(Id($"snapshot:{knowledgeId:D}"), definitions, MarketCutUtc, MarketCutUtc,
            InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering, [new(input, observation)])
            .WithKnowledge(knowledgeId, knowledgeCutoffUtc);
        var model = new CurveModel(definitions, reference, [quantity], [quote], [contract], [curve], [series], [],
            [new(seriesKey, contract.Key, quote.Key, null)]);
        var binding = new FuturesMarketBinding(Id("market-binding"), new(curve.Key, contract.Key), contract, series, quote,
            "cash", FuturesMarketBinding.Implementation);
        var fact = binding.Instrument.ResolveSettlementFact(binding, curve.Key, model, snapshot, observation.Key,
            selected.KnownAt, MarketCutUtc, false);

        var rounding = new CashRoundingConvention(currency, ExactDecimal.Parse("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
        var scope = new MarginAccountScope(Ref("le_synth"), clearingHouse, $"FCM-{venueCode.ToUpperInvariant()}", null,
            $"ACCT-{venueCode.ToUpperInvariant()}-01", ClearingAccountClass.CustomerSegregated, "SYNTH_PV_SCAN", "2040.1",
            MarginDirection.ClearedAccountRequirement, grossPositionMargined: false);

        static MarginPositionItem MakePos(Guid id, string exch, string prod, string cont, string lotsText)
        {
            var net = ExactDecimal.Parse(lotsText);
            var longLots = net.CompareTo(default) > 0 ? net : default;
            var shortLots = net.CompareTo(default) < 0 ? -net : default;
            return new(id, id, id, exch, prod, cont, "2040-12", ExecutionInstrumentKind.Future, null, null,
                prod, net, longLots, shortLots);
        }

        var positions = ImmutableArray.Create(
            MakePos(Id("pos-1"), exchange, productCode, contractCode, firstLots),
            MakePos(Id("pos-2"), exchange, productCode, contractCode, secondLots));

        var scanContext = new NativeScenarioScanContext(
            BusinessDate, DateOnly.FromDateTime(selected.KnownAt.UtcDateTime), "synthetic-ten-percent-v1", MarketCutUtc,
            exchange, productCode, contractCode, "2040-12",
            model, snapshot, binding, input, fact, ExactDecimal.Parse("0.10"));
        var adapter = new NativeScenarioScanMarginAdapter(scanContext, MarginResultKind.SyntheticProxy, $"native_pv_scan_{venueCode}");
        var request = new MarginCalculationRequest(
            Id($"req:{snapshot.Id:D}"), scope, MarginMethodFamily.InternalScenarioScan,
            NativeScenarioScanMarginAdapter.MethodVersion, scanContext.ParameterSetVersion, MarginPurpose.HypotheticalWhatIf,
            BusinessDate, MarketCutUtc, knowledgeCutoffUtc, currency, rounding, allowSyntheticProxy: true, positions, []);

        var receipt = await MarginAssessment.CalculateAsync(adapter, request, ct);
        return new(venue, selected.Settlement, request, receipt);
    }
}
