using System.Collections.Immutable;
using System.Numerics;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Options;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Margin;

public sealed record StandardizedScheduleAddOnRate
{
    public string AssetClassCode { get; }
    public string MaturityBucketCode { get; }
    public ExactDecimal AddOnRate { get; }

    public StandardizedScheduleAddOnRate(string assetClassCode, string maturityBucketCode, ExactDecimal addOnRate)
    {
        if (!ConnectorValidation.IsCode(assetClassCode) || !ConnectorValidation.IsCode(maturityBucketCode) ||
            addOnRate.CompareTo(default) < 0)
            throw new MarketDataException("margin_parameter_format", "Add-on rate requires valid asset class/bucket codes and nonnegative rate.");
        AssetClassCode = assetClassCode;
        MaturityBucketCode = maturityBucketCode;
        AddOnRate = addOnRate;
    }
}

public sealed record StandardizedSchedulePolicy
{
    public string Version { get; }
    public DateOnly PublicationDate { get; }
    public DateTimeOffset PublishedAtUtc { get; }
    public MarginDirection Direction { get; }
    public ExactDecimal GrossWeight { get; }
    public ExactDecimal NgrWeight { get; }
    public ExactDecimal NetToGrossRatio { get; }
    public ImmutableArray<StandardizedScheduleAddOnRate> AddOnRates { get; }

    public StandardizedSchedulePolicy(
        string version,
        DateOnly publicationDate,
        DateTimeOffset publishedAtUtc,
        MarginDirection direction,
        ExactDecimal grossWeight,
        ExactDecimal ngrWeight,
        ExactDecimal netToGrossRatio,
        ImmutableArray<StandardizedScheduleAddOnRate> addOnRates)
    {
        if (!ConnectorValidation.IsVersion(version) || !ConnectorValidation.IsSupportedDate(publicationDate) ||
            !ConnectorValidation.IsStrictUtc(publishedAtUtc) ||
            DateOnly.FromDateTime(publishedAtUtc.UtcDateTime) != publicationDate ||
            direction is not (MarginDirection.Posted or MarginDirection.Received) ||
            grossWeight.CompareTo(default) < 0 || ngrWeight.CompareTo(default) < 0 ||
            (grossWeight + ngrWeight) != ExactDecimal.Parse("1") ||
            netToGrossRatio.CompareTo(default) < 0 || netToGrossRatio.CompareTo(ExactDecimal.Parse("1")) > 0 ||
            addOnRates.IsDefaultOrEmpty || addOnRates.Any(r => r is null) ||
            addOnRates.Select(r => (r.AssetClassCode, r.MaturityBucketCode)).Distinct().Count() != addOnRates.Length)
            throw new MarketDataException("margin_parameter_format", "Supply explicit Posted/Received direction, matching UTC publication instant, weights summing to 1, NGR in [0, 1], and distinct nonnegative add-on rates.");
        Version = version;
        PublicationDate = publicationDate;
        PublishedAtUtc = publishedAtUtc;
        Direction = direction;
        GrossWeight = grossWeight;
        NgrWeight = ngrWeight;
        NetToGrossRatio = netToGrossRatio;
        AddOnRates = addOnRates;
    }
}

/// <summary>
/// Bilateral standardized schedule (BCBS-IOSCO grid) IM evaluator: NetIM = GrossWeight * GrossIM + NgrWeight * NGR * GrossIM.
/// Binds NGR explicitly to Posted or Received direction and performs exact rational scaling without intermediate decimal overflow.
/// </summary>
public sealed class StandardizedScheduleMarginAdapter : IMarginMethodologyAdapter
{
    public const string MethodVersion = "bcbs_iosco_standardized_schedule_v1";
    public const string SoftwareVersion = "openetrm_schedule_margin_1.0";

    private readonly StandardizedSchedulePolicy policy;
    private readonly MarginResultKind resultKind;
    private readonly Dictionary<(string AssetClass, string Bucket), ExactDecimal> rates;

    public MarginAdapterDescriptor Descriptor { get; }

    public StandardizedScheduleMarginAdapter(StandardizedSchedulePolicy policy, MarginResultKind resultKind, string adapterId = "bilateral_standardized_schedule")
    {
        if (policy is null) throw new MarketDataException("margin_parameter_missing", "Supply an explicit standardized schedule policy.");
        if (resultKind is not (MarginResultKind.InternalEstimate or MarginResultKind.SyntheticProxy))
            throw new MarketDataException("margin_policy_unsupported", "Standardized schedule adapter emits InternalEstimate or SyntheticProxy.");
        this.policy = policy;
        this.resultKind = resultKind;
        rates = policy.AddOnRates.ToDictionary(r => (r.AssetClassCode, r.MaturityBucketCode), r => r.AddOnRate);
        Descriptor = new(
            adapterId,
            MarginMethodFamily.BilateralStandardizedSchedule,
            MethodVersion,
            [resultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: false,
            "BCBS-IOSCO standardized schedule bilateral IM evaluator using caller-supplied directional rates and NGR.");
    }

    public Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != MarginMethodFamily.BilateralStandardizedSchedule || request.MethodVersion != MethodVersion)
            throw new MarketDataException("margin_policy_unsupported", "Request method does not match standardized schedule adapter.");
        if (resultKind == MarginResultKind.SyntheticProxy && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy evaluation.");
        if (request.Scope.Direction == MarginDirection.ClearedAccountRequirement || request.Scope.Direction != policy.Direction)
            throw new MarketDataException("margin_scope_mismatch",
                $"Standardized schedule policy is bound to {policy.Direction}, not {request.Scope.Direction}.");
        if (request.Scope.GrossPositionMargined)
            throw new MarketDataException("margin_scope_mismatch",
                "Bilateral standardized schedule requires netted agreement scope (grossPositionMargined = false).");
        if (request.ParameterSetVersion != policy.Version)
            throw new MarketDataException("margin_parameter_missing", "Requested policy version does not match loaded standardized schedule policy.");
        if (policy.PublishedAtUtc > request.KnowledgeCutoffUtc ||
            policy.PublicationDate > DateOnly.FromDateTime(request.KnowledgeCutoffUtc.UtcDateTime))
            throw new MarketDataException("margin_knowledge_cutoff", "Standardized schedule policy was published after the requested knowledge cutoff.");

        var currency = request.CalculationCurrency;
        var zero = ExactMoney.Parse("0", currency);
        var grossTotal = zero;

        var byAsset = new Dictionary<string, ExactMoney>(StringComparer.Ordinal);
        foreach (var pos in request.Positions)
        {
            if (pos.NotionalAmount is null || pos.AssetClassCode is null || pos.MaturityBucketCode is null)
                throw new MarketDataException("margin_parameter_missing", $"Position {pos.ContractCode} requires explicit notional, asset class and maturity bucket.");
            if (pos.NotionalAmount.Currency != currency)
                throw new MarketDataException("margin_currency_mismatch", "Position notional currency must match calculation currency.");
            if (!rates.TryGetValue((pos.AssetClassCode, pos.MaturityBucketCode), out var rate))
                throw new MarketDataException("margin_parameter_missing", $"No add-on rate defined for ({pos.AssetClassCode}, {pos.MaturityBucketCode}).");

            var absNotional = pos.NotionalAmount.CompareTo(zero) < 0
                ? pos.NotionalAmount.Scale(ExactDecimal.Parse("-1"))
                : pos.NotionalAmount;
            var posGross = absNotional.Scale(rate);
            grossTotal = grossTotal.Add(posGross);
            byAsset[pos.AssetClassCode] = byAsset.TryGetValue(pos.AssetClassCode, out var prev) ? prev.Add(posGross) : posGross;
        }

        // Exact rational formula: GrossWeight * GrossIM + NgrWeight * NGR * GrossIM (avoids ExactDecimal * ExactDecimal overflow).
        ExactMoney ApplyNgr(ExactMoney gross) =>
            gross.Scale(policy.GrossWeight).Add(gross.Scale(policy.NgrWeight).Scale(policy.NetToGrossRatio));

        var netIm = ApplyNgr(grossTotal).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);

        var breakdowns = ImmutableArray.CreateBuilder<MarginGroupBreakdown>();
        foreach (var kv in byAsset.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var standalone = kv.Value.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var scaled = ApplyNgr(kv.Value).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            breakdowns.Add(new(kv.Key, standalone, scaled, scaled.Subtract(standalone), "schedule_ngr",
                [new(ClearingMarginComponent.InitialMargin, scaled, kv.Key, $"Asset class {kv.Key} schedule IM (NGR={policy.NetToGrossRatio})")]));
        }

        var inputSha = request.ComputeInputSha256();
        var outputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            resultKind = resultKind.ToString(),
            direction = request.Scope.Direction.ToString(),
            grossIm = grossTotal.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal).ToExactString(),
            netIm = netIm.ToExactString()
        });

        return Task.FromResult(new MarginAssessmentReceipt(
            request.RequestId, Descriptor.AdapterId, MarginMethodFamily.BilateralStandardizedSchedule,
            MethodVersion, policy.Version, SoftwareVersion, resultKind, request.Purpose, request.Scope,
            request.EffectiveDate, policy.PublicationDate, request.ValuationAtUtc, request.KnowledgeCutoffUtc,
            currency, netIm, null, null, netIm, breakdowns.ToImmutable(),
            [new(ClearingMarginComponent.InitialMargin, netIm, null, $"BCBS-IOSCO schedule IM ({request.Scope.Direction}, NGR={policy.NetToGrossRatio})")],
            [.. request.Positions.Select(p => p.PositionId)], inputSha, outputSha, [], isOfficialClearingStatement: false));
    }
}

public sealed record SimmBucketParameter
{
    public SimmRiskClass RiskClass { get; }
    public string BucketCode { get; }
    public ExactDecimal RiskWeight { get; }
    public ExactDecimal IntraBucketCorrelation { get; }
    public ExactDecimal ConcentrationThreshold { get; }

    public SimmBucketParameter(
        SimmRiskClass riskClass,
        string bucketCode,
        ExactDecimal riskWeight,
        ExactDecimal intraBucketCorrelation,
        ExactDecimal concentrationThreshold)
    {
        var minusOne = ExactDecimal.Parse("-1");
        var one = ExactDecimal.Parse("1");
        if (!Enum.IsDefined(riskClass) || !ConnectorValidation.IsCode(bucketCode) ||
            riskWeight.CompareTo(default) < 0 ||
            intraBucketCorrelation.CompareTo(minusOne) < 0 || intraBucketCorrelation.CompareTo(one) > 0 ||
            concentrationThreshold.CompareTo(default) <= 0)
            throw new MarketDataException("margin_parameter_format", "SIMM bucket parameter requires valid risk class, code, nonnegative weight, correlation in [-1, 1] and positive concentration threshold.");
        RiskClass = riskClass;
        BucketCode = bucketCode;
        RiskWeight = riskWeight;
        IntraBucketCorrelation = intraBucketCorrelation;
        ConcentrationThreshold = concentrationThreshold;
    }
}

public sealed record SimmInterBucketCorrelation
{
    public SimmRiskClass RiskClass { get; }
    public string BucketA { get; }
    public string BucketB { get; }
    public ExactDecimal Correlation { get; }

    public SimmInterBucketCorrelation(SimmRiskClass riskClass, string bucketA, string bucketB, ExactDecimal correlation)
    {
        var minusOne = ExactDecimal.Parse("-1");
        var one = ExactDecimal.Parse("1");
        if (!Enum.IsDefined(riskClass) || !ConnectorValidation.IsCode(bucketA) || !ConnectorValidation.IsCode(bucketB) ||
            bucketA == bucketB || correlation.CompareTo(minusOne) < 0 || correlation.CompareTo(one) > 0)
            throw new MarketDataException("margin_parameter_format", "Inter-bucket correlation requires valid risk class, two distinct bucket codes and correlation in [-1, 1].");
        RiskClass = riskClass;
        BucketA = bucketA;
        BucketB = bucketB;
        Correlation = correlation;
    }
}

public sealed record SimmCrossRiskClassCorrelation
{
    public SimmRiskClass RiskClassA { get; }
    public SimmRiskClass RiskClassB { get; }
    public ExactDecimal Correlation { get; }

    public SimmCrossRiskClassCorrelation(SimmRiskClass riskClassA, SimmRiskClass riskClassB, ExactDecimal correlation)
    {
        var minusOne = ExactDecimal.Parse("-1");
        var one = ExactDecimal.Parse("1");
        if (!Enum.IsDefined(riskClassA) || !Enum.IsDefined(riskClassB) || riskClassA == riskClassB ||
            correlation.CompareTo(minusOne) < 0 || correlation.CompareTo(one) > 0)
            throw new MarketDataException("margin_parameter_format", "Cross-risk-class correlation requires two distinct valid risk classes and correlation in [-1, 1].");
        RiskClassA = riskClassA;
        RiskClassB = riskClassB;
        Correlation = correlation;
    }
}

public sealed record SimmParameterSchedule
{
    public string Version { get; }
    public DateOnly PublicationDate { get; }
    public DateTimeOffset PublishedAtUtc { get; }
    public ImmutableArray<SimmBucketParameter> Buckets { get; }
    public ImmutableArray<SimmInterBucketCorrelation> InterBucketCorrelations { get; }
    public ImmutableArray<SimmCrossRiskClassCorrelation> CrossRiskClassCorrelations { get; }

    public SimmParameterSchedule(
        string version,
        DateOnly publicationDate,
        DateTimeOffset publishedAtUtc,
        ImmutableArray<SimmBucketParameter> buckets,
        ImmutableArray<SimmInterBucketCorrelation> interBucketCorrelations,
        ImmutableArray<SimmCrossRiskClassCorrelation> crossRiskClassCorrelations)
    {
        if (!ConnectorValidation.IsVersion(version) || !ConnectorValidation.IsSupportedDate(publicationDate) ||
            !ConnectorValidation.IsStrictUtc(publishedAtUtc) ||
            DateOnly.FromDateTime(publishedAtUtc.UtcDateTime) != publicationDate ||
            buckets.IsDefaultOrEmpty || buckets.Any(b => b is null) ||
            interBucketCorrelations.IsDefault || interBucketCorrelations.Any(c => c is null) ||
            crossRiskClassCorrelations.IsDefault || crossRiskClassCorrelations.Any(c => c is null))
            throw new MarketDataException("margin_parameter_format", "Supply explicit SIMM version, matching UTC publication instant, buckets and correlation schedules.");

        var bucketSet = new HashSet<(SimmRiskClass, string)>();
        foreach (var b in buckets)
        {
            if (!bucketSet.Add((b.RiskClass, b.BucketCode)))
                throw new MarketDataException("margin_parameter_format", $"Duplicate SIMM bucket ({b.RiskClass}, {b.BucketCode}).");
        }

        var interPairs = new HashSet<(SimmRiskClass, string, string)>();
        foreach (var c in interBucketCorrelations)
        {
            if (!bucketSet.Contains((c.RiskClass, c.BucketA)) || !bucketSet.Contains((c.RiskClass, c.BucketB)))
                throw new MarketDataException("margin_parameter_format", $"Inter-bucket correlation references undeclared bucket in {c.RiskClass}.");
            var pair = string.CompareOrdinal(c.BucketA, c.BucketB) < 0
                ? (c.RiskClass, c.BucketA, c.BucketB)
                : (c.RiskClass, c.BucketB, c.BucketA);
            if (!interPairs.Add(pair))
                throw new MarketDataException("margin_parameter_format", $"Duplicate or reversed inter-bucket correlation ({c.RiskClass}, {c.BucketA}, {c.BucketB}).");
        }

        var crossPairs = new HashSet<(SimmRiskClass, SimmRiskClass)>();
        foreach (var c in crossRiskClassCorrelations)
        {
            var pair = c.RiskClassA < c.RiskClassB ? (c.RiskClassA, c.RiskClassB) : (c.RiskClassB, c.RiskClassA);
            if (!crossPairs.Add(pair))
                throw new MarketDataException("margin_parameter_format", $"Duplicate or reversed cross-risk-class correlation ({c.RiskClassA}, {c.RiskClassB}).");
        }

        Version = version;
        PublicationDate = publicationDate;
        PublishedAtUtc = publishedAtUtc;
        Buckets = buckets;
        InterBucketCorrelations = interBucketCorrelations;
        CrossRiskClassCorrelations = crossRiskClassCorrelations;
    }
}

/// <summary>
/// Clean-room variance-covariance Delta sensitivity aggregator following public SIMM bucket-aggregation structure.
/// Refuses Vega/Curvature and multi-tenor IR/Credit curve netting (delegate those to ExternalSimmMarginAdapter
/// or dedicated tenor/vega schedules). Ships zero copyrighted ISDA calibration weights.
/// Uses scaled deterministic 30-digit fixed-point LatticeDecimal.Sqrt to prevent squaring overflow and double rounding.
/// </summary>
public sealed class IsdaSimmMarginAdapter : IMarginMethodologyAdapter
{
    public const string MethodVersion = "clean_room_simm_sensitivity_v1";
    public const string SoftwareVersion = "openetrm_simm_clean_room_1.0";

    private static readonly BigInteger LatticeScale = BigInteger.Pow(10, LatticeDecimal.FractionDigits);

    private readonly SimmParameterSchedule schedule;
    private readonly MarginResultKind resultKind;
    private readonly Dictionary<(SimmRiskClass, string), SimmBucketParameter> bucketMap;
    private readonly Dictionary<(SimmRiskClass, string, string), ExactDecimal> interMap;
    private readonly Dictionary<(SimmRiskClass, SimmRiskClass), ExactDecimal> crossMap;

    public MarginAdapterDescriptor Descriptor { get; }

    public IsdaSimmMarginAdapter(SimmParameterSchedule schedule, MarginResultKind resultKind, string adapterId = "isda_simm_clean_room")
    {
        if (schedule is null) throw new MarketDataException("margin_parameter_missing", "Supply an explicit SIMM parameter schedule.");
        if (resultKind is not (MarginResultKind.SyntheticProxy or MarginResultKind.InternalEstimate))
            throw new MarketDataException("margin_policy_unsupported",
                "Local clean-room SIMM evaluator may only emit SyntheticProxy or InternalEstimate; official SIMM requires a licensed engine and calibration.");
        this.schedule = schedule;
        this.resultKind = resultKind;
        bucketMap = schedule.Buckets.ToDictionary(b => (b.RiskClass, b.BucketCode));
        interMap = new();
        foreach (var c in schedule.InterBucketCorrelations)
        {
            interMap[(c.RiskClass, c.BucketA, c.BucketB)] = c.Correlation;
            interMap[(c.RiskClass, c.BucketB, c.BucketA)] = c.Correlation;
        }
        crossMap = new();
        foreach (var c in schedule.CrossRiskClassCorrelations)
        {
            crossMap[(c.RiskClassA, c.RiskClassB)] = c.Correlation;
            crossMap[(c.RiskClassB, c.RiskClassA)] = c.Correlation;
        }
        Descriptor = new(
            adapterId,
            MarginMethodFamily.IsdaSimm,
            MethodVersion,
            [resultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: false,
            "Clean-room SIMM Delta sensitivity aggregation using caller-supplied schedules; ships no ISDA calibration weights and grants no ISDA SIMM license.");
    }

    public Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != MarginMethodFamily.IsdaSimm || request.MethodVersion != MethodVersion)
            throw new MarketDataException("margin_policy_unsupported", "Request method does not match clean-room SIMM adapter.");
        if (resultKind == MarginResultKind.SyntheticProxy && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy SIMM evaluation.");
        if (request.Scope.Direction == MarginDirection.ClearedAccountRequirement)
            throw new MarketDataException("margin_scope_mismatch", "Bilateral SIMM requires separate Posted or Received direction.");
        if (request.Scope.GrossPositionMargined)
            throw new MarketDataException("margin_scope_mismatch", "Bilateral SIMM requires netted agreement scope (grossPositionMargined = false).");
        if (request.ParameterSetVersion != schedule.Version)
            throw new MarketDataException("margin_parameter_missing", "Requested SIMM schedule version does not match loaded schedule.");
        if (schedule.PublishedAtUtc > request.KnowledgeCutoffUtc ||
            schedule.PublicationDate > DateOnly.FromDateTime(request.KnowledgeCutoffUtc.UtcDateTime))
            throw new MarketDataException("margin_knowledge_cutoff", "SIMM parameter schedule was published after the requested knowledge cutoff.");
        if (request.Positions.IsEmpty)
            throw new MarketDataException("margin_request", "SIMM calculation requires an explicit position manifest matching all sensitivities.");
        if (request.Sensitivities.IsEmpty)
            throw new MarketDataException("margin_sensitivities_missing", "SIMM calculation requires explicit typed sensitivities.");

        var currency = request.CalculationCurrency;
        var positionIds = request.Positions.Select(p => p.PositionId).ToHashSet();
        var coveredIds = new HashSet<Guid>();
        var curveTenorsByQualifier = new Dictionary<(SimmRiskClass, string, string), HashSet<(string, string?)>>();
        foreach (var s in request.Sensitivities)
        {
            if (!positionIds.Contains(s.PositionId))
                throw new MarketDataException("margin_position_unmapped", $"Sensitivity references position {s.PositionId} outside the request manifest.");
            coveredIds.Add(s.PositionId);
            if (s.Amount.Currency != currency)
                throw new MarketDataException("margin_currency_mismatch", "All SIMM sensitivities must share the calculation currency.");
            if (s.SensitivityKind != SimmSensitivityKind.Delta)
                throw new MarketDataException("margin_policy_unsupported",
                    $"Clean-room local SIMM evaluator supports Delta sensitivities only; '{s.SensitivityKind}' requires an explicit multi-component schedule or external SIMM engine.");
            if (!bucketMap.ContainsKey((s.RiskClass, s.BucketCode)))
                throw new MarketDataException("margin_parameter_missing", $"Missing SIMM parameters for ({s.RiskClass}, bucket {s.BucketCode}).");
            if (s.RiskClass is SimmRiskClass.InterestRate or SimmRiskClass.CreditQualifying or SimmRiskClass.CreditNonQualifying)
            {
                var qKey = (s.RiskClass, s.BucketCode, s.Qualifier);
                if (!curveTenorsByQualifier.TryGetValue(qKey, out var tenors))
                    curveTenorsByQualifier[qKey] = tenors = new();
                tenors.Add((s.Label1, s.Label2));
                if (tenors.Count > 1)
                    throw new MarketDataException("margin_policy_unsupported",
                        $"Multi-tenor {s.RiskClass} sensitivities for qualifier '{s.Qualifier}' require an explicit tenor-correlation schedule or external SIMM engine rather than 1-for-1 curve netting.");
            }
        }
        if (coveredIds.Count != positionIds.Count)
            throw new MarketDataException("margin_position_unmapped",
                "Every position in the SIMM request manifest must have at least one typed sensitivity; uncovered positions cannot be stamped as covered.");

        var zeroL = LatticeDecimal.Parse("0");
        var oneL = LatticeDecimal.Parse("1");
        var twoL = LatticeDecimal.Parse("2");

        var riskClassMargins = new Dictionary<SimmRiskClass, LatticeDecimal>();
        var breakdowns = ImmutableArray.CreateBuilder<MarginGroupBreakdown>();

        foreach (var rcGroup in request.Sensitivities.GroupBy(s => s.RiskClass).OrderBy(g => g.Key))
        {
            var bucketResults = new List<(string Bucket, LatticeDecimal K, LatticeDecimal S)>();
            var rcStandalone = zeroL;

            foreach (var bGroup in rcGroup.GroupBy(s => s.BucketCode, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var p = bucketMap[(rcGroup.Key, bGroup.Key)];
                var rw = LatticeDecimal.From(p.RiskWeight);
                var rho = LatticeDecimal.From(p.IntraBucketCorrelation);
                var threshold = LatticeDecimal.From(p.ConcentrationThreshold);

                var qualifierNets = bGroup.GroupBy(s => s.Qualifier, StringComparer.Ordinal)
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g =>
                    {
                        var netMoney = ExactMoney.Parse("0", currency);
                        foreach (var item in g) netMoney = netMoney.Add(item.Amount);
                        var scaled30 = IntegerRounding.RoundQuotient(
                            netMoney.Ratio.Numerator * LatticeScale, netMoney.Ratio.Denominator, MidpointRounding.ToEven);
                        var netDec = LatticeDecimal.FromScaledInteger(scaled30);
                        var absNet = AbsLattice(netDec, zeroL);
                        var cr = LatticeDecimal.Max(oneL, (absNet / threshold).Sqrt());
                        var ws = rw * netDec * cr;
                        return (Qualifier: g.Key, Ws: ws, Cr: cr);
                    })
                    .ToArray();

                var scale = MaxAbsLattice(qualifierNets.Select(q => q.Ws), zeroL);
                var sumWs = zeroL;
                foreach (var q in qualifierNets)
                {
                    sumWs += q.Ws;
                    rcStandalone += AbsLattice(q.Ws, zeroL);
                }

                LatticeDecimal kb;
                if (scale.CompareTo(zeroL) == 0)
                {
                    kb = zeroL;
                }
                else
                {
                    var normSumSq = zeroL;
                    for (var i = 0; i < qualifierNets.Length; i++)
                    {
                        var ni = qualifierNets[i].Ws / scale;
                        normSumSq += ni * ni;
                        for (var j = i + 1; j < qualifierNets.Length; j++)
                        {
                            var nj = qualifierNets[j].Ws / scale;
                            var crI = qualifierNets[i].Cr;
                            var crJ = qualifierNets[j].Cr;
                            var f = crI.CompareTo(crJ) <= 0 ? crI / crJ : crJ / crI;
                            normSumSq += twoL * rho * f * ni * nj;
                        }
                    }
                    if (normSumSq.CompareTo(zeroL) < 0)
                        throw new MarketDataException("margin_numeric", "SIMM intra-bucket variance matrix is not positive semidefinite.");
                    kb = normSumSq.Sqrt() * scale;
                }

                var sb = sumWs.CompareTo(kb) > 0 ? kb : sumWs.CompareTo(zeroL - kb) < 0 ? (zeroL - kb) : sumWs;
                bucketResults.Add((bGroup.Key, kb, sb));
            }

            var rcScale = MaxAbsLattice(bucketResults.Select(b => b.K), zeroL);
            LatticeDecimal rcMargin;
            if (rcScale.CompareTo(zeroL) == 0)
            {
                rcMargin = zeroL;
            }
            else
            {
                var rcNormVar = zeroL;
                for (var i = 0; i < bucketResults.Count; i++)
                {
                    var ki = bucketResults[i].K / rcScale;
                    var si = bucketResults[i].S / rcScale;
                    rcNormVar += ki * ki;
                    for (var j = i + 1; j < bucketResults.Count; j++)
                    {
                        if (!interMap.TryGetValue((rcGroup.Key, bucketResults[i].Bucket, bucketResults[j].Bucket), out var gammaDec))
                            throw new MarketDataException("margin_parameter_missing",
                                $"Missing inter-bucket correlation for {rcGroup.Key} ({bucketResults[i].Bucket}, {bucketResults[j].Bucket}).");
                        var gamma = LatticeDecimal.From(gammaDec);
                        var sj = bucketResults[j].S / rcScale;
                        rcNormVar += twoL * gamma * si * sj;
                    }
                }
                if (rcNormVar.CompareTo(zeroL) < 0)
                    throw new MarketDataException("margin_numeric", "SIMM inter-bucket variance is negative.");
                rcMargin = rcNormVar.Sqrt() * rcScale;
            }
            riskClassMargins[rcGroup.Key] = rcMargin;

            // Convert 30-digit LatticeDecimal directly to exact rational ExactMoney to avoid double rounding.
            var roundedStandalone = ToExactMoney(rcStandalone, currency).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var roundedPortfolio = ToExactMoney(rcMargin, currency).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            breakdowns.Add(new(rcGroup.Key.ToString(), roundedStandalone, roundedPortfolio, roundedPortfolio.Subtract(roundedStandalone),
                "simm_variance_covariance",
                [new(ClearingMarginComponent.InitialMargin, roundedPortfolio, rcGroup.Key.ToString(), $"SIMM {rcGroup.Key} margin")]));
        }

        var orderedClasses = riskClassMargins.OrderBy(kv => kv.Key).ToArray();
        var totalScale = MaxAbsLattice(orderedClasses.Select(c => c.Value), zeroL);
        LatticeDecimal totalExactL;
        if (totalScale.CompareTo(zeroL) == 0)
        {
            totalExactL = zeroL;
        }
        else
        {
            var totalNormVar = zeroL;
            for (var i = 0; i < orderedClasses.Length; i++)
            {
                var mi = orderedClasses[i].Value / totalScale;
                totalNormVar += mi * mi;
                for (var j = i + 1; j < orderedClasses.Length; j++)
                {
                    if (!crossMap.TryGetValue((orderedClasses[i].Key, orderedClasses[j].Key), out var psiDec))
                        throw new MarketDataException("margin_parameter_missing",
                            $"Missing cross-risk-class correlation for ({orderedClasses[i].Key}, {orderedClasses[j].Key}).");
                    var psi = LatticeDecimal.From(psiDec);
                    var mj = orderedClasses[j].Value / totalScale;
                    totalNormVar += twoL * psi * mi * mj;
                }
            }
            if (totalNormVar.CompareTo(zeroL) < 0)
                throw new MarketDataException("margin_numeric", "SIMM cross-risk-class variance is negative.");
            totalExactL = totalNormVar.Sqrt() * totalScale;
        }

        var totalIm = ToExactMoney(totalExactL, currency).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);

        var inputSha = request.ComputeInputSha256();
        var outputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            resultKind = resultKind.ToString(),
            direction = request.Scope.Direction.ToString(),
            initialMargin = totalIm.ToExactString(),
            classes = breakdowns.Select(b => new { b.GroupCode, portfolio = b.PortfolioRequirement.ToExactString() })
        });

        return Task.FromResult(new MarginAssessmentReceipt(
            request.RequestId, Descriptor.AdapterId, MarginMethodFamily.IsdaSimm,
            MethodVersion, schedule.Version, SoftwareVersion, resultKind, request.Purpose, request.Scope,
            request.EffectiveDate, schedule.PublicationDate, request.ValuationAtUtc, request.KnowledgeCutoffUtc,
            currency, totalIm, null, null, totalIm, breakdowns.ToImmutable(),
            [new(ClearingMarginComponent.InitialMargin, totalIm, null, $"Clean-room SIMM IM ({request.Scope.Direction})")],
            [.. request.Positions.Select(p => p.PositionId)], inputSha, outputSha, [], isOfficialClearingStatement: false));
    }

    private static ExactMoney ToExactMoney(LatticeDecimal value, ReferenceKey currency) =>
        ExactMoney.FromFraction(value.ScaledInteger, LatticeScale, currency);

    private static LatticeDecimal AbsLattice(LatticeDecimal v, LatticeDecimal zero) =>
        v.CompareTo(zero) < 0 ? zero - v : v;

    private static LatticeDecimal MaxAbsLattice(IEnumerable<LatticeDecimal> values, LatticeDecimal zero)
    {
        var max = zero;
        foreach (var v in values)
        {
            var abs = AbsLattice(v, zero);
            if (abs.CompareTo(max) > 0) max = abs;
        }
        return max;
    }
}
