using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

internal static class UnitReuseChecks
{
    public static int Run()
    {
        var count = 0;
        void Check(string name, Action test)
        {
            test();
            count++;
            Console.WriteLine("PASS unit reuse: " + name);
        }
        void Reject(string code, Action test)
        {
            try { test(); }
            catch (MarketDataException e) when (e.Code == code) { return; }
            throw new Exception("Expected " + code);
        }

        // 1. Multi-strike retained swaps sharing one FloatingSide across distinct instruments & books.
        //    Even when FixedSide has distinct retained schedules and FloatingSide is hydrated as two
        //    separate immutable instances with the same SideId & economics, FloatingSide.PV evaluates
        //    once per affected scenario under the same discount provider.
        Check("multi-strike retained swaps reuse shared FloatingSide across instruments, books and scenarios", () =>
        {
            var source = new IndexFixingChecks.FixingFixture(monthly: true);
            var baseSwap = source.Swap();
            var secondFixed = new FixedSide(Guid.NewGuid(), new(ExactDecimal.Parse("16"), source.Quote), baseSwap.UnitQuantity,
                baseSwap.Fixed.DeliveryFrom, baseSwap.Fixed.DeliveryTo, baseSwap.Fixed.PaymentAt,
                FixedSide.Implementation, source.Quote, SyntheticSideCalendars.Dated(false));
            // Distinct C# FloatingSide instance with identical SideId and economic terms (simulating independent hydration).
            var clonedFloating = baseSwap.Floating with { };
            var rawA = new FinancialSwapInstrument(Guid.NewGuid(),
                [new(baseSwap.Fixed, ExactDecimal.Parse("-1")), new(baseSwap.Floating, ExactDecimal.Parse("1"))],
                FinancialSwapInstrument.Implementation, true);
            var rawB = new FinancialSwapInstrument(Guid.NewGuid(),
                [new(secondFixed, ExactDecimal.Parse("-1")), new(clonedFloating, ExactDecimal.Parse("1"))],
                FinancialSwapInstrument.Implementation, true);
            var swapA = RetainedSideSchedules.Attach(rawA, new Dictionary<Guid, ScheduleDefinition>
            {
                [rawA.Fixed.Id] = ScheduleDefinitionCompiler.Generate(rawA.Fixed),
                [rawA.Floating.Id] = ScheduleDefinitionCompiler.Generate(rawA.Floating)
            });
            var swapB = RetainedSideSchedules.Attach(rawB, new Dictionary<Guid, ScheduleDefinition>
            {
                [rawB.Fixed.Id] = ScheduleDefinitionCompiler.Generate(rawB.Fixed),
                [rawB.Floating.Id] = ScheduleDefinitionCompiler.Generate(rawB.Floating)
            });
            if (swapA.RetainedScheduleIdentity == swapB.RetainedScheduleIdentity)
                throw new Exception("Distinct fixed strikes must produce distinct instrument retained-schedule identities.");
            if (ReferenceEquals(swapA.Floating, swapB.Floating))
                throw new Exception("Test requires distinct FloatingSide object instances with identical identity.");

            var snapshot = source.Snapshot(source.Fixings[0].FixingAt.AddDays(-2));
            var factorValue = ExactDecimal.Parse("0.95");
            var sharedProvider = new ExplicitDiscounting(factorValue, DiscountFactorSource.Explicit);
            var bookA = Guid.NewGuid();
            var bookB = Guid.NewGuid();
            var tradeA = new Trade(Guid.NewGuid(), bookA, [new(Guid.NewGuid(), swapA, new(ExactDecimal.Parse("2"), swapA.UnitQuantity.Specification))]);
            var tradeB = new Trade(Guid.NewGuid(), bookB, [new(Guid.NewGuid(), swapB, new(ExactDecimal.Parse("3"), swapB.UnitQuantity.Specification))]);
            var setup = new ValuationSetup(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
            {
                InstrumentDiscounting = new Dictionary<Guid, ISideDiscounting>
                {
                    [swapA.Id] = sharedProvider,
                    [swapB.Id] = sharedProvider
                }.ToImmutableDictionary()
            };
            var portfolio = ValuationPortfolio.FromTrades([tradeA, tradeB], setup);
            var quoteFactor = source.Model.QuoteFactors(snapshot).Single();
            var bump = new QuoteBump(quoteFactor.Input, quoteFactor.Quote, quoteFactor.Unit, ExactDecimal.Parse("0.5"), QuoteBump.Convention);
            var run = RiskEngine.CalculateExact(RiskEngine.Prepare(source.Model, snapshot, [portfolio]), [bump], RiskEngine.ExactNumericalPolicy);

            // Base + Up + Down = 3 scenarios; per scenario: 2 distinct FixedSides + 1 shared FloatingSide = 3 => 9 total (not 12).
            if (run.Work.UniqueSideCalculations != 9)
                throw new Exception($"Expected 9 unique side calculations (3 per scenario across 3 scenarios), observed {run.Work.UniqueSideCalculations}.");

            // Independent exact arithmetic oracle:
            // Index base = 11, DF = 0.95:
            //   Book A (qty 2, strike 15): 2 * (11 - 15) * 0.95 = -7.6; Up (11.5): -6.65; Down (10.5): -8.55; Delta = ( -6.65 - -8.55 ) / 1.0 = 1.90
            //   Book B (qty 3, strike 16): 3 * (11 - 16) * 0.95 = -14.25; Up (11.5): -12.825; Down (10.5): -15.675; Delta = 2.85
            var group = run.Groups.Single();
            var byBook = group.BaseValues.ToDictionary(b => b.BookId, b => decimal.Parse(b.Value.ToMoney().Amount.ToString(), CultureInfo.InvariantCulture));
            if (byBook[bookA] != -7.6m || byBook[bookB] != -14.25m)
                throw new Exception($"Base oracle mismatch: bookA={byBook[bookA]}, bookB={byBook[bookB]}.");
            var fTotals = group.Factors.Single().Totals.ToDictionary(t => t.BookId);
            if (decimal.Parse(fTotals[bookA].Values.Delta.Value.ToMoney().Amount.ToString(), CultureInfo.InvariantCulture) != 1.9m ||
                decimal.Parse(fTotals[bookB].Values.Delta.Value.ToMoney().Amount.ToString(), CultureInfo.InvariantCulture) != 2.85m ||
                fTotals[bookA].Values.Gamma.Value.Numerator != "0" || fTotals[bookB].Values.Gamma.Value.Numerator != "0")
                throw new Exception("Central-difference delta/gamma must match exact analytical sensitivities.");
        });

        // 2. Declaration fence: a cached SideValuation from a valid instrument MUST NOT satisfy
        //    another instrument that omitted the Side's market dependency from Declare().
        Check("shared Side cache preserves every instrument's declaration fence", () =>
        {
            var source = new IndexFixingChecks.FixingFixture(monthly: true);
            var valid = source.Swap();
            var omitted = new UndeclaredDependencySwap(Guid.NewGuid(), valid.Fixed, valid.Floating);
            var snapshot = source.Snapshot(source.Fixings[0].FixingAt.AddDays(-2));
            var provider = new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted);
            var book = Guid.NewGuid();
            var t1 = new Trade(Guid.NewGuid(), book, [new(Guid.NewGuid(), valid, new(ExactDecimal.Parse("1"), valid.UnitQuantity.Specification))]);
            var t2 = new Trade(Guid.NewGuid(), book, [new(Guid.NewGuid(), omitted, new(ExactDecimal.Parse("1"), omitted.UnitQuantity.Specification))]);
            var portfolio = ValuationPortfolio.FromTrades([t1, t2],
                new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, provider));
            Reject("risk_dependency", () => RiskEngine.CalculateExact(RiskEngine.Prepare(source.Model, snapshot, [portfolio]), [], RiskEngine.ExactNumericalPolicy));
        });

        // 3. Different discount providers MUST NOT share a SideValuation even for identical Side instances.
        Check("distinct discount providers isolate shared Side valuations", () =>
        {
            var source = new IndexFixingChecks.FixingFixture(monthly: true);
            var swapA = source.Swap();
            var fixedB = new FixedSide(Guid.NewGuid(), new(ExactDecimal.Parse("16"), source.Quote), swapA.UnitQuantity,
                swapA.Fixed.DeliveryFrom, swapA.Fixed.DeliveryTo, swapA.Fixed.PaymentAt,
                FixedSide.Implementation, source.Quote, SyntheticSideCalendars.Dated(false));
            var swapB = new FinancialSwapInstrument(Guid.NewGuid(),
                [new(fixedB, ExactDecimal.Parse("-1")), new(swapA.Floating, ExactDecimal.Parse("1"))],
                FinancialSwapInstrument.Implementation, true);
            var swapADisc = new FinancialSwapInstrument(Guid.NewGuid(),
                [new(swapA.Fixed, ExactDecimal.Parse("-1")), new(swapA.Floating, ExactDecimal.Parse("1"))],
                FinancialSwapInstrument.Implementation, true);
            var snapshot = source.Snapshot(source.Fixings[0].FixingAt.AddDays(-2));
            var book = Guid.NewGuid();
            var t1 = new Trade(Guid.NewGuid(), book, [new(Guid.NewGuid(), swapADisc, new(ExactDecimal.Parse("2"), swapADisc.UnitQuantity.Specification))]);
            var t2 = new Trade(Guid.NewGuid(), book, [new(Guid.NewGuid(), swapB, new(ExactDecimal.Parse("2"), swapB.UnitQuantity.Specification))]);
            var portfolio = ValuationPortfolio.FromTrades([t1, t2],
                new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
                {
                    InstrumentDiscounting = new Dictionary<Guid, ISideDiscounting>
                    {
                        [swapADisc.Id] = new ExplicitDiscounting(ExactDecimal.Parse("0.5"), DiscountFactorSource.Explicit),
                        [swapB.Id] = new ExplicitDiscounting(ExactDecimal.Parse("0.75"), DiscountFactorSource.Explicit)
                    }.ToImmutableDictionary()
                });
            var run = RiskEngine.CalculateExact(RiskEngine.Prepare(source.Model, snapshot, [portfolio]), [], RiskEngine.ExactNumericalPolicy);
            // 2 * (11-15) * 0.5 = -4; 2 * (11-16) * 0.75 = -7.5; total = -11.5; 4 independent side evaluations.
            if (run.Groups.Single().BaseValues.Single().Value.ToMoney().Amount.ToString() != "-11.5" || run.Work.UniqueSideCalculations != 4)
                throw new Exception($"Expected -11.5 and 4 side calculations under distinct providers; got {run.Groups.Single().BaseValues.Single().Value.ToMoney().Amount} and {run.Work.UniqueSideCalculations}.");
        });

        // 4. Reflection conformance gate (D516): every concrete non-test Instrument in OpenEtrm.MarketData
        //    must declare [EconomicDefinition] with at least one marked [IdentityField].
        Check("every concrete Instrument in OpenEtrm.MarketData declares [EconomicDefinition] and [IdentityField]", () =>
        {
            var assembly = typeof(Instrument).Assembly;
            var concrete = assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(Instrument).IsAssignableFrom(t))
                .OrderBy(t => t.FullName, StringComparer.Ordinal)
                .ToArray();
            if (concrete.Length == 0) throw new Exception("No concrete Instrument subclasses discovered.");
            foreach (var type in concrete)
            {
                if (type.GetCustomAttribute<EconomicDefinitionAttribute>(false) is null)
                    throw new Exception($"{type.FullName} is missing [EconomicDefinition].");
                var fields = type.GetProperties().Where(p => p.IsDefined(typeof(IdentityFieldAttribute))).ToArray();
                if (fields.Length == 0)
                    throw new Exception($"{type.FullName} declares no [IdentityField] properties.");
            }
        });

        // 5. Unpaid CashPayment unit-scope sharing (D516): multiple trades holding the same
        //    deterministic CashPayment (same currency and due date) with empty allocation history,
        //    nonzero quantity, matching knowledge fence and no binding-specific discount override
        //    share one unit valuation scope; part-paid, zero-quantity, binding-discounted and
        //    differently fenced bindings remain isolated.
        Check("unpaid CashPayments share one unit scope while part-paid and binding-discounted holdings stay isolated", () =>
        {
            var source = new Fixture();
            var currency = source.R("usd");
            var snapshot = source.Snapshot().WithKnowledge(Guid.Parse("c0000000-0000-0000-0000-000000000099"), Fixture.Utc("2040-12-18T16:00:00Z"));
            var cash = new CashPayment(currency, new DateOnly(2041, 2, 1));
            var bookA = Guid.Parse("a1000000-0000-0000-0000-000000000011");
            var bookB = Guid.Parse("a1000000-0000-0000-0000-000000000012");
            var t1 = new Trade(Guid.Parse("b1000000-0000-0000-0000-000000000001"), bookA, [new(Guid.Parse("d1000000-0000-0000-0000-000000000001"), cash, new(ExactDecimal.Parse("100"), currency))]);
            var t2 = new Trade(Guid.Parse("b1000000-0000-0000-0000-000000000002"), bookB, [new(Guid.Parse("d1000000-0000-0000-0000-000000000002"), cash, new(ExactDecimal.Parse("-250"), currency))]);
            var t3 = new Trade(Guid.Parse("b1000000-0000-0000-0000-000000000003"), bookA, [new(Guid.Parse("d1000000-0000-0000-0000-000000000003"), cash, new(ExactDecimal.Parse("400"), currency))]);
            var t4 = new Trade(Guid.Parse("b1000000-0000-0000-0000-000000000004"), bookB, [new(Guid.Parse("d1000000-0000-0000-0000-000000000004"), cash, new(ExactDecimal.Parse("100"), currency))]);
            var t5 = new Trade(Guid.Parse("b1000000-0000-0000-0000-000000000005"), bookB, [new(Guid.Parse("d1000000-0000-0000-0000-000000000005"), cash, new(ExactDecimal.Parse("50"), currency))]);
            var knownAt = snapshot.Knowledge!.KnownAt;
            var contextId = snapshot.Knowledge.ContextId;
            var partFlow = new AccountingFlow(Guid.Parse("e1000000-0000-0000-0000-000000000001"), 1,
                new(t4.Id, t4.Instruments[0].Id, bookB), Fixture.Utc("2040-12-17T12:00:00Z"), Fixture.Utc("2040-12-17T12:00:00Z"),
                ExactMoney.Parse("30", currency), AccountingFlowKind.EconomicCash);
            var states = ImmutableDictionary.CreateRange<MeasureBinding, IBindingValuationState>([
                new(new(t1.Id, t1.Instruments[0].Id), new RecordedCashValuation(t1, t1.Instruments[0].Id, [], RecordedCashValuation.Policy, contextId, knownAt)),
                new(new(t2.Id, t2.Instruments[0].Id), new RecordedCashValuation(t2, t2.Instruments[0].Id, [], RecordedCashValuation.Policy, contextId, knownAt)),
                new(new(t3.Id, t3.Instruments[0].Id), new RecordedCashValuation(t3, t3.Instruments[0].Id, [], RecordedCashValuation.Policy, contextId, knownAt)),
                new(new(t4.Id, t4.Instruments[0].Id), new RecordedCashValuation(t4, t4.Instruments[0].Id, [partFlow], RecordedCashValuation.Policy, contextId, knownAt)),
                new(new(t5.Id, t5.Instruments[0].Id), new RecordedCashValuation(t5, t5.Instruments[0].Id, [], RecordedCashValuation.Policy, contextId, knownAt)),
            ]);
            var baseDiscount = new ExplicitDiscounting(ExactDecimal.Parse("0.95"), DiscountFactorSource.Explicit);
            var overrideDiscount = new ExplicitDiscounting(ExactDecimal.Parse("0.8"), DiscountFactorSource.Explicit);
            var portfolio = ValuationPortfolio.FromTrades([t1, t2, t3, t4, t5],
                new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
                {
                    BindingStates = states,
                    InstrumentDiscounting = ImmutableDictionary<Guid, ISideDiscounting>.Empty.Add(cash.Id, baseDiscount),
                    BindingDiscounting = ImmutableDictionary<MeasureBinding, ISideDiscounting>.Empty.Add(new(t5.Id, t5.Instruments[0].Id), overrideDiscount)
                });
            // Expected scopes: 1 shared unpaid (t1, t2, t3) + 1 part-paid (t4) + 1 binding-discounted (t5) = 3.
            if (portfolio.Scopes.Length != 3)
                throw new Exception($"Expected 3 unit valuation scopes (1 shared unpaid + 1 part-paid + 1 binding-discounted), observed {portfolio.Scopes.Length}.");
            var run = RiskEngine.CalculateExact(RiskEngine.Prepare(source.Model(), snapshot, [portfolio]), [], RiskEngine.ExactNumericalPolicy, detail: RiskDetail.Holdings);
            if (run.Work.UnitPricerCalls != 3)
                throw new Exception($"Expected 3 unit valuations across 5 cash holdings, observed {run.Work.UnitPricerCalls}.");
            var byTrade = run.Groups.Single().BasePositions.ToDictionary(p => p.TradeId, p => p.Value.ToMoney().Amount.ToString());
            if (byTrade[t1.Id] != "95" || byTrade[t2.Id] != "-237.5" || byTrade[t3.Id] != "380" || byTrade[t4.Id] != "66.5" || byTrade[t5.Id] != "40")
                throw new Exception($"Unexpected holding PVs: {string.Join(", ", byTrade.Select(kv => kv.Key + "=" + kv.Value))}");
            // Also verify a narrower KnownThrough fence on one unpaid holding refuses beyond its coverage rather than silently inheriting a wider sibling's fence.
            var narrower = new Trade(Guid.Parse("b1000000-0000-0000-0000-000000000006"), bookA, [new(Guid.Parse("d1000000-0000-0000-0000-000000000006"), cash, new(ExactDecimal.Parse("10"), currency))]);
            var fencedStates = ImmutableDictionary.CreateRange<MeasureBinding, IBindingValuationState>([
                new(new(t1.Id, t1.Instruments[0].Id), new RecordedCashValuation(t1, t1.Instruments[0].Id, [], RecordedCashValuation.Policy, contextId, knownAt)),
                new(new(narrower.Id, narrower.Instruments[0].Id), new RecordedCashValuation(narrower, narrower.Instruments[0].Id, [], RecordedCashValuation.Policy, contextId, knownAt.AddMinutes(-5)))
            ]);
            var fenced = ValuationPortfolio.FromTrades([t1, narrower],
                new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
                {
                    BindingStates = fencedStates,
                    InstrumentDiscounting = ImmutableDictionary<Guid, ISideDiscounting>.Empty.Add(cash.Id, baseDiscount)
                });
            if (fenced.Scopes.Length != 2)
                throw new Exception($"Holdings with distinct KnownThrough fences must not share a unit scope; observed {fenced.Scopes.Length}.");
            try
            {
                _ = RiskEngine.Prepare(source.Model(), snapshot, [fenced]);
                throw new Exception("Narrower KnownThrough cash fence was silently bypassed.");
            }
            catch (MarketDataException error) when (error.Code == "payment_state") { }
        });

        // 6. Cross-family Intern/Retain and linear scaling conformance (D516):
        //    scalable product families deduplicate equivalent definitions via InstrumentIdentityMap.Intern,
        //    reject conflicting IDs via InstrumentIdentityMap.Retain, and scale linearly in external quantity.
        Check("scalable product families pass InstrumentIdentityMap.Intern/Retain and scale linearly", () =>
        {
            var catalog = Guid.Parse("c1000000-0000-0000-0000-000000000001");
            var f = new Fixture();
            var quote = f.Quotes[0];
            var contract = f.Contracts[0];
            var snapshot = f.Snapshot();
            var unit = new Quantity(ExactDecimal.Parse("1"), quote.Quantity);
            var payment = Fixture.Utc("2041-02-18T00:00:00Z");

            // (a) FinancialSwapInstrument
            var swapMap = new InstrumentIdentityMap(catalog);
            var swapSource = new IndexFixingChecks.FixingFixture(monthly: true);
            var swap1 = swapSource.Swap();
            var swapDup = new FinancialSwapInstrument(Guid.Parse("d2000000-0000-0000-0000-000000000011"), swap1.Sides, FinancialSwapInstrument.Implementation, swap1.Discounting);
            if (!ReferenceEquals(swapMap.Intern(swap1), swap1) || !ReferenceEquals(swapMap.Intern(swapDup), swap1))
                throw new Exception("Equivalent FinancialSwapInstrument definitions must intern to the first retained instance.");
            try { _ = swapMap.Retain(swapDup); throw new Exception("Retain accepted a conflicting Instrument.Id for equivalent swap economics."); }
            catch (MarketDataException e) when (e.Code == "instrument_identity") { }

            // (b) HeatRateCallInstrument + linear scaling across positive/negative quantities
            var strip = new HeatRateCallChecks.Strip();
            var hrc1 = strip.Instrument();
            var hrcDup = new OpenEtrm.MarketData.Power.Structured.HeatRateCallInstrument(Guid.NewGuid(), strip.Terms, strip.Marks);
            var hrcMap = new InstrumentIdentityMap(catalog);
            if (!ReferenceEquals(hrcMap.Intern(hrc1), hrc1) || !ReferenceEquals(hrcMap.Intern(hrcDup), hrc1))
                throw new Exception("Equivalent HeatRateCallInstrument strips must intern to one instance.");
            try { _ = hrcMap.Retain(hrcDup); throw new Exception("Retain accepted a conflicting Instrument.Id for equivalent heat-rate call strips."); }
            catch (MarketDataException e) when (e.Code == "instrument_identity") { }
            var hrcBookA = Guid.Parse("a2000000-0000-0000-0000-000000000001");
            var hrcBookB = Guid.Parse("a2000000-0000-0000-0000-000000000002");
            var hrcPortfolio = ValuationPortfolio.FromTrades([
                new(Guid.NewGuid(), hrcBookA, [new(Guid.NewGuid(), hrc1, new(ExactDecimal.Parse("50"), hrc1.UnitQuantity.Specification))]),
                new(Guid.NewGuid(), hrcBookA, [new(Guid.NewGuid(), hrc1, new(ExactDecimal.Parse("-50"), hrc1.UnitQuantity.Specification))]),
                new(Guid.NewGuid(), hrcBookB, [new(Guid.NewGuid(), hrc1, new(ExactDecimal.Parse("25"), hrc1.UnitQuantity.Specification))])
            ], strip.Setup);
            var hrcRun = RiskEngine.CalculateExact(RiskEngine.Prepare(strip.Model, strip.Snapshot, [hrcPortfolio]), [strip.PowerBump], RiskEngine.ExactNumericalPolicy, detail: RiskDetail.Holdings);
            if (hrcRun.Work.UnitPricerCalls != 3)
                throw new Exception($"Expected 3 unit evaluations across 3 heat-rate call holdings (1 strip × 3 scenarios), observed {hrcRun.Work.UnitPricerCalls}.");
            var hrcTotals = hrcRun.Groups.Single().BaseValues.ToDictionary(v => v.BookId, v => v.Value);
            if (hrcTotals[hrcBookA].Numerator != "0" || hrcTotals[hrcBookB] != strip.Expected("25"))
                throw new Exception($"Heat-rate call linear scaling mismatch across books: A={hrcTotals[hrcBookA]}, B={hrcTotals[hrcBookB]}.");

            // (c) Deterministic cash instruments (CashPayment & TimedCashPayment)
            var cash1 = new CashPayment(f.R("usd"), new DateOnly(2041, 3, 1));
            var cash2 = new CashPayment(f.R("usd"), new DateOnly(2041, 3, 1));
            var timed1 = new TimedCashPayment(f.R("usd"), Fixture.Utc("2041-03-01T15:00:00Z"));
            var timed2 = new TimedCashPayment(f.R("usd"), Fixture.Utc("2041-03-01T15:00:00Z"));
            if (cash1.Id != cash2.Id || timed1.Id != timed2.Id || cash1.EconomicIdentity != cash2.EconomicIdentity || timed1.EconomicIdentity != timed2.EconomicIdentity)
                throw new Exception("Deterministic CashPayment and TimedCashPayment must produce identical IDs and EconomicIdentities.");

            // (d) FuturesContract deterministic identity
            var series = new FuturesSeriesSpecification(f.R("future_jan"), quote.Quantity, quote.Currency, quote.Multiplier, quote.TradingTick,
                f.R("location"), f.R("uniform"), contract.DeliveryFrom, contract.DeliveryTo, contract.Expiry, quote.Quantity, ExactDecimal.Parse("40"), LotBasis.FixedTotal,
                Fixture.Utc("2040-01-01T00:00:00Z"), "cash");
            var fut1 = new FuturesContract(series);
            var fut2 = new FuturesContract(series);
            if (fut1.Id != fut2.Id || fut1.EconomicIdentity != fut2.EconomicIdentity || !fut1.SupportsQuantityScaling)
                throw new Exception("FuturesContract must produce deterministic IDs and declare linear quantity scaling.");
        });

        // 7. ValueSide shared-cache fence on declaration.DiscountInputs:
        //    (a) omitting DiscountInputs from Declare() must fail closed with risk_dependency instead of hitting another instrument's cached ValueSide;
        //    (b) two instruments sharing one ValueSide with distinct DiscountInput providers must stay isolated and return exact distinct PVs.
        Check("shared Side cache isolates distinct DiscountInputs and enforces DiscountInputs declaration fence", () =>
        {
            var strip = new HeatRateCallChecks.Strip(discounted: true);
            var baseInstrument = new OpenEtrm.MarketData.Power.Structured.HeatRateCallInstrument(
                Guid.Parse("00000001-0000-0000-0000-000000000001"), strip.Terms, strip.Marks);
            var sharedSide = (OpenEtrm.MarketData.Power.Structured.HeatRateCallSide)baseInstrument.Sides[0].Side;
            var book = Guid.Parse("a7000000-0000-0000-0000-000000000001");
            var oneMw = new Quantity(ExactDecimal.Parse("1"), baseInstrument.UnitQuantity.Specification);

            // (a) Missing DiscountInputs in Declare() must NOT hit baseInstrument's cached SideValuation.
            var omittedDiscount = new CustomDiscountHeatRateCall(Guid.Parse("00000002-0000-0000-0000-000000000002"), baseInstrument, sharedSide, []);
            var fencePortfolio = ValuationPortfolio.FromTrades([
                new(Guid.NewGuid(), book, [new(Guid.NewGuid(), baseInstrument, oneMw)]),
                new(Guid.NewGuid(), book, [new(Guid.NewGuid(), omittedDiscount, oneMw)])
            ], strip.Setup);
            Reject("risk_dependency", () => RiskEngine.CalculateExact(
                RiskEngine.Prepare(strip.Model, strip.Snapshot, [fencePortfolio]), [], RiskEngine.ExactNumericalPolicy, detail: RiskDetail.Holdings));

            // (b) Two instruments sharing sharedSide under the same Setup.Discounting (1.0)
            //     but declaring distinct DiscountInput providers (0.95 vs 0.80) must NOT share SideValuation.
            var providerA = new ExplicitDiscounting(ExactDecimal.Parse("0.95"), DiscountFactorSource.Explicit);
            var providerB = new ExplicitDiscounting(ExactDecimal.Parse("0.80"), DiscountFactorSource.Explicit);
            var unitSetup = new ValuationSetup(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty,
                new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted));
            var baseContract = baseInstrument.Declare(new UnitValuationContext(strip.Snapshot, unitSetup));
            var payments = baseContract.DiscountInputs.Select(d => d.Payment).ToImmutableArray();
            var instA = new CustomDiscountHeatRateCall(Guid.Parse("00000003-0000-0000-0000-000000000003"), baseInstrument, sharedSide,
                [..payments.Select(p => new DiscountInput(p, providerA))]);
            var instB = new CustomDiscountHeatRateCall(Guid.Parse("00000004-0000-0000-0000-000000000004"), baseInstrument, sharedSide,
                [..payments.Select(p => new DiscountInput(p, providerB))]);
            var tA = Guid.NewGuid(); var tB = Guid.NewGuid();
            var isolatedPortfolio = ValuationPortfolio.FromTrades([
                new(tA, book, [new(Guid.NewGuid(), instA, oneMw)]),
                new(tB, book, [new(Guid.NewGuid(), instB, oneMw)])
            ], unitSetup);
            var run = RiskEngine.CalculateExact(RiskEngine.Prepare(strip.Model, strip.Snapshot, [isolatedPortfolio]), [],
                RiskEngine.ExactNumericalPolicy, detail: RiskDetail.Holdings);
            if (run.Work.UniqueSideCalculations != 2)
                throw new Exception($"Distinct DiscountInput providers must evaluate shared ValueSide separately; observed {run.Work.UniqueSideCalculations}.");
            var byTrade = run.Groups.Single().BasePositions.ToDictionary(p => p.TradeId, p => p.Value);
            var undiscounted = strip.Expected("1").DivideBy(ExactDecimal.Parse("0.99"));
            if (byTrade[tA] != undiscounted.Scale(ExactDecimal.Parse("0.95")) ||
                byTrade[tB] != undiscounted.Scale(ExactDecimal.Parse("0.80")))
                throw new Exception($"Distinct DiscountInput providers leaked PV: A={byTrade[tA]}, B={byTrade[tB]}.");
        });

        return count;
    }

    [EconomicDefinition("synthetic_undeclared_swap_v1")]
    private sealed record UndeclaredDependencySwap : SidedInstrument
    {
        public override ReferenceKey Currency { get; }
        public override Quantity UnitQuantity { get; }
        public UndeclaredDependencySwap(Guid id, FixedSide fixedSide, FloatingSide floatingSide)
            : base(id, [new(fixedSide, ExactDecimal.Parse("-1")), new(floatingSide, ExactDecimal.Parse("1"))])
        {
            Currency = floatingSide.Quote.Currency;
            UnitQuantity = floatingSide.UnitQuantity;
        }
        // Deliberately omits FloatingSide's curve dependency to verify cache fence enforcement.
        public override UnitPricingContract Declare(UnitValuationContext context) =>
            new(Id, "synthetic_undeclared_swap_v1", [], UnitQuantity.Specification, Currency) { Time = ValuationTimeDependency.Pinned };
    }

    [EconomicDefinition("synthetic_custom_discount_hrc_v1")]
    private sealed record CustomDiscountHeatRateCall : SidedInstrument
    {
        private readonly OpenEtrm.MarketData.Power.Structured.HeatRateCallInstrument inner;
        private readonly ImmutableArray<DiscountInput> discountInputs;
        public override ReferenceKey Currency => inner.Currency;
        public override Quantity UnitQuantity => inner.UnitQuantity;
        public CustomDiscountHeatRateCall(Guid id, OpenEtrm.MarketData.Power.Structured.HeatRateCallInstrument inner,
            OpenEtrm.MarketData.Power.Structured.HeatRateCallSide side, ImmutableArray<DiscountInput> discountInputs)
            : base(id, [new(side, ExactDecimal.Parse("1"))])
        {
            this.inner = inner;
            this.discountInputs = discountInputs;
        }
        public override UnitPricingContract Declare(UnitValuationContext context)
        {
            var baseContract = inner.Declare(context);
            return baseContract with { Id = Id, DiscountInputs = discountInputs };
        }
    }
}
