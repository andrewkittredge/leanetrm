using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

internal static partial class LifecyclePortfolioProjection
{
    private sealed record LifecycleMarketSource(PreviewData Data, InputFrame Frame, MarketSnapshot Snapshot);
    private sealed record LifecycleSourceComponents(LifecycleMarketSource Source, ImmutableArray<ILifecycleProjection> Components,
        ImmutableDictionary<ReferenceKey, ISideDiscounting> Curves, ImmutableArray<ValuationPortfolio> Histories,
        ImmutableDictionary<CurveRequest, CurveKey> Officials, ImmutableArray<SchedulePriceTerm> ActivePrices);
    private sealed record Assembly(LifecycleHorizonSource Horizon, ImmutableArray<LifecycleSourceComponents> Sources,
        ImmutableArray<JsonElement> ProductEvidence, ImmutableArray<FuturesOptionCalibrationReceipt> Receipts,
        ImmutableArray<LifecycleEconomicOwnerDescription> AdditionalOwners, ImmutableArray<PortfolioInputMarket> Inputs);
    internal static async Task<PreparedLifecyclePortfolio> Prepare(NpgsqlConnection connection, PreviewDatabase database,
        PortfolioValuation.Prepared opening, PortfolioEconomicProjectionRequest request, ImmutableArray<ConnectedMarketEvidence>? retainedGraphs, CancellationToken ct)
    {
        request.Validate();
        var assembled = await Assemble(connection, database, opening, request, ct);
        return await Finish(connection, database, opening, request, assembled, retainedGraphs, ct);
    }
    private static async Task<Assembly> Assemble(NpgsqlConnection connection, PreviewDatabase database,
        PortfolioValuation.Prepared opening, PortfolioEconomicProjectionRequest request, CancellationToken ct)
    {
        if (opening.Sources.Any(source => source.Measure == GasParkLoanTicket.Measure && !source.Portfolio.Positions.IsEmpty))
            throw Error("projection_service_transition", "Complete economic horizon projection requires a qualified continuation for the selected Park and Loan service, principal and fee contract. Its remaining service plan PV qualifies the current clock only.");
        if (opening.Sources.Any(source => source.Measure == GasParkCustodyTicket.Measure && !source.Portfolio.Positions.IsEmpty))
            throw Error("projection_service_transition", "Complete economic horizon projection requires a separately qualified custody continuation, including reservation releases and independent cash. Remaining custody service PV qualifies the current clock only.");
        var horizon = await ReadHorizon(connection, database, opening, request, ct);
        var scope = opening.OpeningScope ?? throw Error("projection_scope", "Retain the original opening market and exact book/holding scope.");
        await using (var transportFence = ScheduleStore.Command(connection,
            "SELECT security.gas_transport_financial_projection_fence($1,$2,$3,$4,$5::uuid[],$6::uuid[])", database.Manifest.CatalogId,
            scope.Frame.ContextId!.Value, scope.Frame.At, horizon.Horizon.Closes.Max(close => close.Instant), scope.Books.ToArray(), (object?)scope.SelectedTrades?.ToArray() ?? DBNull.Value))
            if (Equals(await transportFence.ExecuteScalarAsync(ct), true))
                throw Error("projection_service_transition", "Complete economic horizon projection requires qualified Transport mark, expiry and independent cash continuation. Current-clock valuation and price stress remain available.");
        await using (var serviceFence = ScheduleStore.Command(connection,
            "SELECT security.gas_park_loan_projection_fence($1,$2,$3,$4,$5::uuid[],$6::uuid[])", database.Manifest.CatalogId,
            scope.Frame.ContextId!.Value, scope.Frame.At, horizon.Horizon.Closes.Max(close => close.Instant), scope.Books.ToArray(), scope.SelectedTrades?.ToArray() ?? Array.Empty<Guid>()))
            if (Equals(await serviceFence.ExecuteScalarAsync(ct), true))
                throw Error("projection_service_transition", "A source-known Park and Loan contract in this horizon requires a qualified complete economic continuation, including principal events and independent fee cash.");
        await using (var custodyFence = ScheduleStore.Command(connection,
            "SELECT security.gas_park_custody_projection_fence($1,$2,$3,$4,$5::uuid[],$6::uuid[])", database.Manifest.CatalogId,
            scope.Frame.ContextId!.Value, scope.Frame.At, horizon.Horizon.Closes.Max(close => close.Instant), scope.Books.ToArray(), scope.SelectedTrades?.ToArray() ?? Array.Empty<Guid>()))
            if (Equals(await custodyFence.ExecuteScalarAsync(ct), true))
                throw Error("projection_service_transition", "A source-known custody agreement in this horizon requires a qualified complete economic continuation, including title-preserving reservations and independent cash.");
        if (!scope.WholeBooks && (!request.GasOwned.IsEmpty || opening.Policy.GasOwned is not null))
            throw Error("projection_gas_scope", "Independent ownership projection requires the explicit complete book scope.");
        var gasPresent = scope.WholeBooks && await GasOwnedKnownHistoryStore.RequireScope(connection, database, scope.Frame, scope.Books, opening.Policy.GasOwned is not null, ct);
        var knownGas = gasPresent ? await GasOwnedKnownHistoryStore.Read(connection, database, scope.Frame, scope.Snapshot, scope.Books, ct) : null;
        if (!gasPresent && !request.GasOwned.IsEmpty) throw Error("projection_gas_policy", "The selected source has no independent gas quantity owners for these account profiles.");
        if (!FuturesMarginValuationPolicy.IsNative(opening.Policy.FuturesConvention))
            throw Error("projection_futures_state", "Economic risk requires the explicit native margin remaining-value profile.");
        var selectedHorizon = horizon.Horizon.Closes.First(c => c.Instant > scope.Frame.At).Instant;
        var physicalRead = knownGas is not null && knownGas.Positions.Values.Any(p => p.Kind == "delivery_obligation") ?
            await GasPhysicalKnownAttachmentStore.Read(connection, database, scope.Frame, scope.Snapshot, scope.Books, ct) : null;
        if (physicalRead is not null)
        {
            GasOwnedAppliedSources.RequireClear(physicalRead.Journal.SourceConflicts, selectedHorizon);
            if (opening.Policy.GasOwned?.PrincipalCarrying != GasOwnedValuationPolicy.SavedPrincipal)
                throw Error("projection_physical_policy", "Select saved-profile principal carrying for complete physical lifecycle wealth.");
        }
        var physicalFinals = ImmutableDictionary.CreateBuilder<AccountingPositionKey, KnownFuturesPhysicalFinal>();
        var physicalChildren = new Dictionary<AccountingPositionKey, FuturesLifecycleProjection>();
        var sources = ImmutableArray.CreateBuilder<LifecycleSourceComponents>();
        var productEvidence = ImmutableArray.CreateBuilder<JsonElement>(); var receipts = ImmutableArray.CreateBuilder<FuturesOptionCalibrationReceipt>();
        var additionalOwners = ImmutableArray.CreateBuilder<LifecycleEconomicOwnerDescription>();
        var childCarrying = ImmutableArray.CreateBuilder<(MarketSnapshot Source, ISideDiscounting Provider)>();
        var nativePrincipal = opening.OwnedGas?.Principal ?? [];
        var nominalPrincipal = opening.Policy.GasOwned?.PrincipalCarrying == GasOwnedValuationPolicy.SavedPrincipal ?
            nativePrincipal.Where(p => p.PrincipalCarrying?.Carrying == GasHoldingCarrying.Nominal)
                .Select(p => new MeasureBinding(p.Position.Owner, p.Position.BindingId)).ToHashSet() : [];
        foreach (var group in opening.Sources.GroupBy(s => s.Snapshot.Definitions).OrderBy(g => g.Key.RevisionId))
        {
            var first = group.First();
            if (group.Any(s => !s.Snapshot.HasSameInputs(first.Snapshot))) throw Error("projection_source", "A market partition requires one exact source certificate and input selection.");
            var currencies = ResidualCurrencies([.. group], request, horizon.Horizon.Closes.First(c => c.Instant > first.Snapshot.ValuationAt).Instant, nominalPrincipal);
            var curves = ImmutableDictionary.CreateBuilder<ReferenceKey, ISideDiscounting>();
            foreach (var currency in currencies)
            {
                var mapping = await SwapStore.CurrencyDefault(connection, database.Manifest.CatalogId, first.Data, first.Frame, currency, ct) ??
                    throw Error("projection_cash_policy", "The selected exact-instant economic profile requires an explicit captured currency curve.");
                curves.Add(currency, new LifecycleCurrencyDiscounting(mapping, first.Snapshot, request.RateTimingPolicy, ClockChange.FrozenInputs));
            }
            var components = ImmutableArray.CreateBuilder<ILifecycleProjection>(); var histories = ImmutableArray.CreateBuilder<ValuationPortfolio>(); var officials = ImmutableDictionary.CreateBuilder<CurveRequest, CurveKey>(); var activePrices = ImmutableArray.CreateBuilder<SchedulePriceTerm>();
            foreach (var source in group)
            {
                var setup = source.Portfolio.Setup with { Discounting = null, InstrumentDiscounting = source.Portfolio.Instruments.Where(i => curves.ContainsKey(i.Currency)).ToImmutableDictionary(i => i.Id, i => curves[i.Currency]) };
                var calibrated = ImmutableDictionary.CreateBuilder<Guid, FuturesOptionMarketBinding>();
                if (!setup.OptionBindings.IsEmpty)
                {
                    var options = ProjectedOptions(setup.OptionBindings.Values);
                    var retainedOptions = source.Portfolio.Positions.Where(p => setup.PhysicalOptionValueBindings.ContainsKey(new(p.Owner, p.BindingId)) ||
                        setup.CashOptionValueBindings.ContainsKey(new(p.Owner, p.BindingId))).Select(p => p.ValuationId).ToHashSet();
                    var p = opening.Policy.FuturesOptions ?? throw Error("option_policy", "Select the exact option calibration and fallback policy.");
                    p.Validate();
                    var build = source.Data.Model.Build(source.Snapshot, [..options.SelectMany(o=>{
                        var r=FuturesOptionPricing.Requests(source.Data.Model,o.Series,p.ObservationRole);return new[]{r.Underlying,r.Settlement};}).Distinct()], ct);
                    foreach (var option in options)
                    {
                        // Selected full models retain their already qualified
                        // reference quote calibration and original carrying.
                        // Their margin/delivery curves are separate inputs.
                        var binding = retainedOptions.Contains(option.Id) ? setup.OptionBindings[option.Id] :
                            FuturesOptionPortfolio.Bind(option, build, source.Snapshot, curves[option.Currency], p, ct);
                        calibrated.Add(option.Id, binding); receipts.Add(binding.Receipt);
                    }
                    setup = setup with { OptionBindings = calibrated.ToImmutable() };
                    setup = RetainOptionPremiums(source.Portfolio, setup, [..source.Options.Where(o=>setup.PhysicalOptionValueBindings.ContainsKey(new(o.Trade,o.OptionBinding))||
                        setup.CashOptionValueBindings.ContainsKey(new(o.Trade,o.OptionBinding)))]);
                }
                histories.Add(new(source.Portfolio.Instruments, source.Portfolio.Positions, setup));
                foreach (var position in source.Portfolio.Positions)
                {
                    var instrument = source.Portfolio.Instruments.Single(i => i.Id == position.ValuationId);
                    var owner = new AccountingPositionKey(position.Owner, position.BindingId, position.BookId);
                    var key = new MeasureBinding(position.Owner, position.BindingId);
                    switch (instrument)
                    {
                        case GasPhysicalDeliveryObligationInstrument:
                        case GasCommodityHoldingInstrument:
                            // Connected physical resources are prepared once
                            // after every exact source graph is available.
                            if (knownGas is null) throw Error("projection_gas_source", "Retain complete source-known independent gas ownership.");
                            break;
                        case CashPaymentInstrument cash:
                            if (setup.BindingStates.GetValueOrDefault(key) is not RecordedCashValuation paid)
                                throw Error("projection_cash_state", "Every native cash membership requires its complete recorded payment history.");
                            // The cash instrument's declared due treatment is
                            // nominal after due; no unused rate curve is read.
                            components.Add(new CashLifecycleProjection(owner, cash, paid, setup.BindingDiscounting.GetValueOrDefault(key) ?? curves.GetValueOrDefault(cash.Currency), source.Snapshot));
                            break;
                        case FuturesContract:
                            {
                                var trade = source.Trades.SingleOrDefault(t => t.Id == owner.TradeId) ?? throw Error("projection_futures_state", "Retain original futures execution and booking facts.");
                                if (!opening.FuturesMargin.TryGetValue(key, out var actual)) throw Error("projection_futures_state", "Retain the complete native accepted margin prefix.");
                                var holding = trade.Instruments.Single(h => h.Id == owner.BindingId); var market = FuturesExecution.Require(holding).MarketBinding;
                                if (!actual.History.Determinations.IsEmpty)
                                {
                                    var past = market.Instrument.RequiredMarginOccurrences(trade, owner.BindingId, actual.History.Terms.Policy, source.Snapshot,
                                        actual.History.Determinations[^1].OccurrenceId, actual.History);
                                    var current = await FuturesMarginSources.ReadForProjection(connection, database, source.Data, source.Frame, opening.Context, owner, market, actual.History.Terms.Policy, past, ct);
                                    if (actual.History.Determinations.Any(d => current[d.OccurrenceId] != d.Evidence))
                                        throw Error("projection_margin_pending", "Accept every source-known margin correction before projecting full economic risk.");
                                    var closure = market.Instrument.PlanMarginTrajectory(trade, owner.BindingId, actual.History.Terms.Policy, source.Snapshot, past[^1].Id, current,
                                        actual.History, ImmutableDictionary<Guid, DateTimeOffset>.Empty);
                                    if (closure.Steps.Any(s => !s.NoChange)) throw Error("projection_margin_pending", "Accept every source-known margin correction before projecting full economic risk.");
                                }
                                var known = await FuturesKnownHistoryStore.Read(connection, database, source.Data, source.Frame, source.Snapshot, trade, owner.BindingId, actual, ct);
                                SelectOfficial(officials, market.Market, actual.History.Terms.Policy.SettlementCurve);
                                FuturesDeliveryProjectionMarket? deliveryMarket = null;
                                if (setup.FuturesValueBindings.GetValueOrDefault(key)?.Physical is { } physical)
                                {
                                    var asset = physical.Asset.Snapshot;
                                    var input = asset.HasSameInputs(source.Snapshot) ? source.Data :
                                        OriginalMarketSource(opening, asset).Data;
                                    if (actual.History.Terms.Policy.Delivery?.Terms is not GasPhysicalDeliveryTerms terms)
                                        throw Error("projection_delivery_source", "Retain this future's exact saved gas continuation profile.");
                                    deliveryMarket = new(terms, input.Model, asset, physical.Carrying);
                                }
                                KnownFuturesPhysicalFinal? nativeFinal = null;
                                if (market.SettlementMethod == "physical" && known.Determinations.Any(d => d.Occurrence.Phase == FuturesMarginPhase.Final) &&
                                    physicalRead?.Attachments.Any(a => a.FutureOwner == owner) != true)
                                    throw Error("projection_gas_scope", "Accepted native physical final requires the complete independently owned delivery, title and principal source in the selected book scope.");
                                if (physicalRead?.Attachments.SingleOrDefault(a => a.FutureOwner == owner) is { } attached)
                                {
                                    nativeFinal = PhysicalFinal(attached, known, source.Snapshot, market.Instrument);
                                    physicalFinals.Add(owner, nativeFinal);
                                }
                                var projected = new FuturesLifecycleProjection(trade, owner.BindingId, actual.State, actual.History, setup, market.Market, source.Data.Model, source.Snapshot, known, deliveryMarket,
                                    nativeFinal?.Determination.Occurrence.At > source.Snapshot.ValuationAt ? nativeFinal : null);
                                components.Add(projected);
                                if (nativeFinal?.Determination.Occurrence.At > source.Snapshot.ValuationAt) physicalChildren.Add(owner, projected);
                                productEvidence.Add(JsonSerializer.SerializeToElement(known, RiskJobs.Json)); break;
                            }
                        case FuturesOptionInstrument option:
                            {
                                var native = source.Options.Single(p => p.Trade == owner.TradeId && p.OptionBinding == owner.BindingId);
                                var known = await FuturesOptionKnownHistoryStore.Read(connection, database, source.Data, source.Frame, opening.Context, native, ct);
                                var futureHistories = ImmutableDictionary.CreateBuilder<Guid, FuturesKnownHistory>();
                                foreach (var e in known.Events.Where(e => e.EffectiveAt > source.Snapshot.ValuationAt && e.Future is not null))
                                    futureHistories.Add(e.EventId, await FuturesKnownHistoryStore.ReadLinkedFuture(connection, database, source.Data, source.Frame, source.Snapshot, e, ct));
                                var profile = await FuturesOptionProjectionProfileStore.Read(connection, database, source.Frame, opening.Context, native, ct);
                                var margin = await FuturesPhysicalDeliveryStore.ReadPolicy(connection, database, source.Frame,
                                    profile.GetProperty("policy"), profile.GetProperty("occurrences"), ct);
                                var selected = profile.GetProperty("profile"); var contract = new ContractKey(source.Snapshot.Definitions, selected.Id("underlying_contract_id"));
                                var mark = new CurveRequest(new(source.Snapshot.Definitions, selected.Text("future_mark_curve")), contract);
                                var expiryMarket = new CurveRequest(new(source.Snapshot.Definitions, selected.Text("expiry_curve")), contract);
                                var physicalOption = setup.PhysicalOptionValueBindings.GetValueOrDefault(key);
                                var cashOption = setup.CashOptionValueBindings.GetValueOrDefault(key);
                                var future = physicalOption?.Underlying ?? cashOption?.Underlying ?? FuturesStore.Binding(source.Data, mark.Curve.Code, mark.Contract.Id, owner.BindingId, FuturesMarketBinding.Implementation);
                                RequireFullOptionValue(future, opening.Policy, physicalOption, cashOption);
                                var optionDelivery = OptionDeliveryMarket(opening, source, physicalOption, margin);
                                var r = source.Data.References["futures_option_rules"].Single(r => r.Text("code") == option.Series.AutomaticExerciseRule);
                                var rule = new FuturesOptionAutomaticRule(new(source.Data.ReferenceRevision, r.Text("code")), Integer(r, "version"), r.Text("evaluation"), r.Number("in_the_money_threshold"), r.Text("at_the_money_call"), r.Text("at_the_money_put"));
                                var instruction = known.Events.Where(e => e.Kind is "exercise_instruction" or "abandon_instruction").OrderBy(e => e.PublicationOrder).LastOrDefault();
                                var choice = instruction is null ? null : new KnownFuturesOptionInstruction(instruction.EventId, instruction.Kind == "exercise_instruction" ? "exercise" : "abandon", instruction.EffectiveAt, instruction.KnownAt, known.SourceContextId);
                                var trade = source.Trades.Single(t => t.Id == owner.TradeId); SelectOfficial(officials, mark, margin.SettlementCurve);
                                foreach (var e in known.Events.Where(e => e.EffectiveAt > source.Snapshot.ValuationAt && e.Future is not null))
                                {
                                    var heldFuture = e.Future!; var mapped = FuturesExecution.Require(heldFuture.Trade.Instruments.Single(h => h.Id == heldFuture.BindingId)).MarketBinding.Market;
                                    if (officials.TryGetValue(mapped, out var previous) && previous != heldFuture.MarginPolicy.SettlementCurve)
                                        throw Error("projection_input_evidence", "A selected native input has conflicting official final sources.");
                                    officials[mapped] = heldFuture.MarginPolicy.SettlementCurve;
                                }
                                ImmutableDictionary<Guid, FuturesLifecycleProjection>? continuations = null;
                                if (physicalOption is not null || cashOption is not null)
                                {
                                    var prepared = await OptionChildren(connection, database, opening, source, physicalOption, cashOption, known, futureHistories.ToImmutable(),
                                        curves.ToImmutable(), physicalRead, physicalFinals, additionalOwners, TradingReference.Trade(native.Head), ct);
                                    continuations = prepared.Children; opening = opening with { InputMarkets = prepared.Inputs }; childCarrying.AddRange(prepared.Carrying);
                                    foreach (var child in continuations.Values)
                                    {
                                        components.Add(child);
                                        if (physicalFinals.ContainsKey(child.Owner)) physicalChildren.Add(child.Owner, child);
                                    }
                                }
                                components.Add(new FuturesOptionLifecycleProjection(trade, owner.BindingId, setup, future, margin, rule, choice, expiryMarket, mark,
                                    source.Data.Model, source.Snapshot, known, physicalOption is null && cashOption is null ? futureHistories.ToImmutable() : null, optionDelivery, continuations));
                                productEvidence.Add(JsonSerializer.SerializeToElement(new { profile, known, futureHistories = futureHistories.OrderBy(p => p.Key) }, RiskJobs.Json)); break;
                            }
                        case SidedInstrument swap when swap is FinancialSwapInstrument or MonthlyFinancialSwap or ScheduledFinancialSwap or CrossCommodityScheduledSwap:
                            {
                                var held = source.Swaps.Single(h => h.Row.Id("trade_id") == owner.TradeId && h.Row.Id("binding_id") == owner.BindingId);
                                var profiles = await SwapProfiles(connection, database, source, opening.Context, held, ct);
                                var due = profiles.Select(p => p.Text("due_policy")).Distinct().Single(); var recognition = profiles.Select(p => p.Text("recognition_policy")).Distinct().Single();
                                var accepted = SwapStore.ProjectionSettlement(held, due, recognition);
                                var enabled = swap switch
                                {
                                    FinancialSwapInstrument s => s.Discounting,
                                    MonthlyFinancialSwap s => s.Discounting,
                                    ScheduledFinancialSwap s => s.Discounting,
                                    CrossCommodityScheduledSwap s => s.Discounting,
                                    _ => throw Error("projection_swap_source", "Select a qualified financial swap.")
                                };
                                ISideDiscounting discounting = enabled ? curves[swap.Currency] : new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted);
                                var actual = new SwapBindingValuation(accepted, discounting, owner.BookId);
                                setup = setup with { BindingStates = setup.BindingStates.SetItem(key, actual) };
                                var swapSetup = setup; histories[^1] = new(source.Portfolio.Instruments, source.Portfolio.Positions, setup);
                                var required = accepted.RequiredPrices(swap); activePrices.AddRange(required);
                                var dependencies = swap.DependenciesAt(source.Snapshot);
                                var market = await CustomCurves.PrepareMarket(connection, database, source.Data, source.Frame, source.Snapshot, opening.Context,
                                    [swap], dependencies, CustomCurves.MarketPreparation.ValuationDependencies, ct, activePrices: required);
                                var sourcePrices = market.Valuation.PaymentContext(market.Bindings, market.Authority, discounting, ct);
                                var mappings = SwapLifecycleProjection.ProjectedPriceMappings(swap, accepted, sourcePrices);
                                var payments = await SwapKnownPaymentStore.Read(connection, database, source.Frame, opening.Context, owner, Integer(held.Row, "revision"), ct);
                                var roundings = profiles.ToImmutableDictionary(p => new SwapProjectionPeriod(Integer(p, "membership_ordinal"), DateWorkspace.Date(p.Text("delivery_from")), DateWorkspace.Date(p.Text("delivery_to"))),
                                    p => new SwapSettlementRounding(swap.Currency, Integer(p, "decimal_places"), CashTieRule.ToEven, p.Text("rounding_policy")));
                                components.Add(new SwapLifecycleProjection(source.Trades.Single(t => t.Id == owner.TradeId), owner.BindingId, actual, swapSetup, sourcePrices, mappings, payments, roundings, source.Snapshot));
                                productEvidence.Add(JsonSerializer.SerializeToElement(new { owner, profiles, payments }, RiskJobs.Json)); break;
                            }
                        default: throw Error("projection_product_unavailable", "This held instrument has no qualified economic lifecycle projection adapter.");
                    }
                }
            }
            sources.Add(new(new(first.Data, first.Frame, first.Snapshot), components.ToImmutable(), curves.ToImmutable(), histories.ToImmutable(), officials.ToImmutable(), [.. activePrices.Distinct()]));
        }
        foreach (var input in opening.InputMarkets.Where(m => !sources.Any(s => s.Source.Snapshot.Definitions == m.Snapshot.Definitions)))
            sources.Add(new(new(input.Data, input.Frame, input.Snapshot), [], ImmutableDictionary<ReferenceKey, ISideDiscounting>.Empty, [],
                ImmutableDictionary<CurveRequest, CurveKey>.Empty, []));
        foreach (var snapshot in sources.SelectMany(s => s.Components).SelectMany(c => c.MarketSources).DistinctBy(s => s.Definitions).ToArray())
            if (!sources.Any(s => s.Source.Snapshot.HasSameInputs(snapshot)))
                sources.Add(new(OriginalMarketSource(opening, snapshot), [], ImmutableDictionary<ReferenceKey, ISideDiscounting>.Empty, [],
                    ImmutableDictionary<CurveRequest, CurveKey>.Empty, []));
        // Native fee cash retains its account's original source independently
        // of the asset mark. Only an unpaid future-due endpoint needs a curve.
        if (knownGas is not null)
            foreach (var cashSource in knownGas.Fees.Where(f => f.Time.EffectiveAt > scope.Snapshot.ValuationAt && f.Time.EffectiveAt <= selectedHorizon &&
                f.Instrument.PaymentAt > selectedHorizon && f.State.UnitOutstanding(knownGas.Source, selectedHorizon).Numerator != "0")
                .GroupBy(f => knownGas.Accounts[f.AccountId].Definition))
            {
                var matching = Enumerable.Range(0, sources.Count).Where(i => sources[i].Source.Snapshot.Definitions == cashSource.Key).ToArray();
                if (matching.Length != 1) throw Error("projection_cash_policy", "Retain the future cash membership's exact original account market source.");
                var index = matching[0]; var part = sources[index]; var curves = part.Curves.ToBuilder();
                foreach (var currency in cashSource.Select(f => f.Instrument.Currency).Distinct().Where(c => !curves.ContainsKey(c)))
                {
                    var mapping = await SwapStore.CurrencyDefault(connection, database.Manifest.CatalogId, part.Source.Data, part.Source.Frame, currency, ct) ??
                        throw Error("projection_cash_policy", "Select exact captured currency inputs for unpaid future native cash at the horizon.");
                    curves.Add(currency, new LifecycleCurrencyDiscounting(mapping, part.Source.Snapshot, request.RateTimingPolicy, ClockChange.FrozenInputs));
                }
                sources[index] = part with { Curves = curves.ToImmutable() };
            }
        RetainPhysicalCarrying(sources, opening);
        foreach (var (source, provider) in childCarrying) RetainCarrying(sources, source, provider);
        if (knownGas is not null)
        {
            var markets = sources.ToImmutableDictionary(s => s.Source.Snapshot.Definitions, s => new GasOwnedProjectionMarket(s.Source.Snapshot, s.Curves));
            var supplement = physicalRead is null ? null : GasPhysicalQuantityMapping.Build(physicalRead.Attachments, knownGas, opening.OwnedGas, physicalFinals.ToImmutable(), markets);
            var preparedGas = await GasOwnedProjection.PreparePartitions(connection, database, knownGas, opening.OwnedGas, scope.Snapshot,
                selectedHorizon, request.GasOwned, markets, ct, supplement);
            ComposePhysical(sources, opening, physicalRead, physicalFinals.ToImmutable(), physicalChildren, preparedGas, additionalOwners);
            productEvidence.Add(JsonSerializer.SerializeToElement(new { known = knownGas, profiles = preparedGas.ProfileEvidence }, RiskJobs.Json));
            if (physicalRead is not null) productEvidence.Add(JsonSerializer.SerializeToElement(new { implementation = "accepted_native_physical_projection_source_v1", source = physicalRead }, RiskJobs.Json));
        }
        return new(horizon, sources.ToImmutable(), productEvidence.ToImmutable(), receipts.ToImmutable(), additionalOwners.ToImmutable(), opening.InputMarkets);
    }
    internal static async Task<JsonElement> CashFundingChoices(NpgsqlConnection connection, PreviewDatabase database,
        PortfolioValuation.Prepared opening, PortfolioEconomicProjectionRequest request, CancellationToken ct)
    {
        request.ValidateCashFundingRead();
        var assembled = await Assemble(connection, database, opening, request, ct);
        return await LifecycleCashAccumulationInputs.Choices(connection, database, opening, request,
            [.. assembled.Sources.SelectMany(s => s.Components).Select(c => c.Currency).Distinct()], ct);
    }
    private static async Task<PreparedLifecyclePortfolio> Finish(NpgsqlConnection connection, PreviewDatabase database,
        PortfolioValuation.Prepared opening, PortfolioEconomicProjectionRequest request, Assembly assembled,
        ImmutableArray<ConnectedMarketEvidence>? retainedGraphs, CancellationToken ct)
    {
        opening = opening with { InputMarkets = assembled.Inputs };
        var horizon = assembled.Horizon; var sources = assembled.Sources;
        var scope = opening.OpeningScope ?? throw Error("projection_scope", "Retain the original opening market and exact book/holding scope.");
        var productEvidence = assembled.ProductEvidence.ToBuilder(); var finalEvidence = ImmutableArray.CreateBuilder<JsonElement>();
        var allComponents = sources.SelectMany(s => s.Components).ToImmutableArray();
        var allOfficials = sources.SelectMany(s => s.Officials).GroupBy(p => p.Key).ToImmutableDictionary(g => g.Key, g => g.Select(p => p.Value).Distinct().Single());
        var common = opening.Policy.NativeFutures?.Economic is null ? null : CustomCurves.CompleteContext(scope.Frame, scope.Snapshot, opening.Context);
        var preparedMarkets = new Dictionary<DefinitionRevision, (CustomCurves.PreparedMarket Market, ImmutableArray<LifecycleInputFinal> Finals)>();
        foreach (var (source, components, curves, histories, officials, activePrices) in sources)
        {
            var portfolios = components.SelectMany(c => c.Opening.Residuals).ToImmutableArray();
            var dependencies = components.SelectMany(c => c.Dependencies).Concat(allComponents.SelectMany(c =>
                c.Dependencies.Where(d => c.DependencySource(d).HasSameInputs(source.Snapshot)))).Distinct().ToImmutableArray();
            var retained = retainedGraphs?.SingleOrDefault(g => g.RevisionId == source.Snapshot.Definitions.RevisionId);
            if (retainedGraphs is not null && retained is null) throw Error("risk_graph_manifest", "Retain every complete economic market partition.");
            var foreign = components.SelectMany(c => c.MarketSources).Where(s => !s.HasSameInputs(source.Snapshot)).DistinctBy(s => s.Definitions).ToArray();
            var linked = foreign.Select(s => OriginalMarket(opening, s, [.. allComponents.SelectMany(c => c.Dependencies.Where(d => c.DependencySource(d).HasSameInputs(s))).Distinct()])).ToImmutableArray();
            var connected = await CustomCurves.PrepareMarket(connection, database, source.Data, source.Frame, source.Snapshot, opening.Context,
                portfolios.IsEmpty ? [] : ValuationPortfolio.DistinctInstruments(portfolios), dependencies, CustomCurves.MarketPreparation.ScenarioUniverse, ct, retained, activePrices,
                calculationContext: common, linkedMarkets: linked);
            var finals = await FinalInputs(connection, database, source, allComponents, allOfficials, request.Policy, horizon.Horizon.Closes.First(c => c.Instant > source.Snapshot.ValuationAt).Instant, connected.Valuation.Scenario.Plan, ct);
            productEvidence.AddRange(finals.Evidence); finalEvidence.AddRange(finals.Evidence);
            preparedMarkets.Add(source.Snapshot.Definitions, (connected, finals.Inputs));
        }
        var accumulation = await LifecycleCashAccumulationInputs.Prepare(connection, database, opening, request,
            [.. sources.SelectMany(s => s.Components).Select(c => c.Currency).Distinct()], ct);
        var projections = ImmutableArray.CreateBuilder<PreparedLifecycleProjection>(); var markets = ImmutableArray.CreateBuilder<PortfolioValuation.MarketPartition>();
        foreach (var (source, components, curves, histories, officials, activePrices) in sources)
        {
            var (connected, finals) = preparedMarkets[source.Snapshot.Definitions];
            var foreign = components.SelectMany(c => c.MarketSources).Where(s => !s.HasSameInputs(source.Snapshot)).DistinctBy(s => s.Definitions).ToArray();
            var additional = foreign.Select(s =>
            {
                var part = preparedMarkets[s.Definitions]; var own = sources.Single(m => m.Source.Snapshot.HasSameInputs(s));
                return new LifecycleProjectionMarket(part.Market.Valuation, part.Market.Bindings, part.Market.Authority, own.Curves, part.Finals);
            }).ToImmutableArray();
            PreparedLifecycleProjection? projection = null;
            if (!components.IsEmpty)
            {
                projection = LifecycleProjection.Prepare(connected.Valuation, connected.Bindings, connected.Authority, horizon.Horizon, request.Policy, components, [], curves, ct, finals, additional, cashAccumulation: accumulation.For(components));
                projections.Add(projection);
            }
            var dependencies = allComponents.SelectMany(c => c.Dependencies.Where(d => c.DependencySource(d).HasSameInputs(source.Snapshot))).Distinct().ToImmutableArray();
            var portfolio = histories.IsEmpty ? RiskEngine.PrepareConnectedInputs(connected.Valuation, connected.Bindings, dependencies, connected.Authority, ct) :
                RiskEngine.PrepareConnected(connected.Valuation, connected.Bindings, histories, connected.Authority, ct);
            markets.Add(new(source.Data, source.Frame, source.Snapshot, portfolio, [.. histories.Select(_ => "economic_opening_present_value")], connected.Evidence, connected.Preparation)
            { EconomicFactors = projection is null ? portfolio.Factors : [.. projection.Factors.Where(f => f.Input.Series.Revision == source.Snapshot.Definitions)] });
        }
        if (retainedGraphs is not null && retainedGraphs.Value.Length != markets.Count) throw Error("risk_graph_manifest", "The retained economic market set differs from its complete prepared source.");
        if (!LifecycleEconomicRisk.Factors(projections.ToImmutable()).Select(f => f.Input).ToHashSet().SetEquals(markets.SelectMany(m => m.Factors).Select(f => f.Input)))
            throw Error("projection_source", "Every projected native factor requires its exact retained market and complete history-source partition.");
        return LifecycleEconomicOwners.Attach(new(request, horizon.Evidence, projections.ToImmutable(), opening with { Markets = markets.ToImmutable() },
            productEvidence.ToImmutable(), assembled.Receipts, finalEvidence.ToImmutable())
        {
            CashAccumulationEvidence = accumulation.Evidence,
            CashAccumulationInputs = accumulation.Inputs
        }, assembled.AdditionalOwners);
    }
    private static async Task<DateTimeOffset> ConfigurationAuthority(NpgsqlConnection connection, Guid catalog, CancellationToken ct)
    {
        await using var capture = ScheduleStore.Command(connection, "SELECT settlement_data.futures_margin_preview_authority($1)", catalog);
        return new DateTimeOffset((DateTime)(await capture.ExecuteScalarAsync(ct))!);
    }
    internal static ImmutableArray<ReferenceKey> ResidualCurrencies(ImmutableArray<PortfolioProductSource> sources,
        PortfolioEconomicProjectionRequest request, DateTimeOffset horizon, IReadOnlySet<MeasureBinding> nominalPrincipal)
    {
        if (request?.Policy is null || request.Implementation is not (PortfolioEconomicProjectionRequest.Version or PortfolioEconomicProjectionRequest.Version2))
            throw Error("projection_policy", "Select the exact supported residual carrying input contract.");
        var legacy = request.Implementation == PortfolioEconomicProjectionRequest.Version;
        return [.. sources.SelectMany(s => s.Portfolio.Instruments.Where(i => Requires(s, i))).Select(i => i.Currency).Distinct()];
        bool Requires(PortfolioProductSource source, Instrument instrument)
        {
            if (legacy && request.Policy.CashAccumulation == LifecycleProjectionPolicy.Accumulated) return true;
            return instrument switch
            {
                FinancialSwapInstrument swap => swap.Discounting,
                MonthlyFinancialSwap swap => swap.Discounting,
                ScheduledFinancialSwap swap => swap.Discounting,
                CrossCommodityScheduledSwap swap => swap.Discounting,
                CashPaymentInstrument cash => CashRequires(source, cash),
                GasCommodityHoldingInstrument gas => gas.Carrying == GasHoldingCarrying.CurrencyCurve && gas.ReturnAt > source.Snapshot.ValuationAt,
                GasPhysicalDeliveryObligationInstrument delivery => legacy || !delivery.RequiredDiscounts(source.Snapshot.ValuationAt).IsEmpty,
                FuturesContract future => legacy || source.Portfolio.Positions.Where(p => p.ValuationId == future.Id).Any(p =>
                    source.Portfolio.Setup.BindingStates.GetValueOrDefault(new(p.Owner, p.BindingId)) is FuturesMarginState native ?
                        native.Status != FuturesMarginStatus.FinalMarginDetermined :
                        throw Error("projection_futures_state", "Retain exact accepted futures state before selecting its residual carrying inputs.")),
                _ => true
            };
        }
        bool CashRequires(PortfolioProductSource source, CashPaymentInstrument cash)
        {
            if (cash.PaymentAt <= source.Snapshot.ValuationAt) return false;
            foreach (var position in source.Portfolio.Positions.Where(p => p.ValuationId == cash.Id))
            {
                var key = new MeasureBinding(position.Owner, position.BindingId);
                if (nominalPrincipal.Contains(key)) continue;
                if (legacy) return true;
                if (source.Portfolio.Setup.BindingStates.GetValueOrDefault(key) is not RecordedCashValuation state)
                    throw Error("projection_cash_state", "Retain complete recorded cash state before selecting its residual carrying inputs.");
                if (state.UnitOutstanding(source.Snapshot).Numerator != "0" ||
                    horizon < cash.PaymentAt && state.UnitOutstanding(source.Snapshot, horizon).Numerator != "0") return true;
            }
            return false;
        }
    }
    private sealed record ConfigurationAdmission(Guid Catalog, Guid Trade, string Kind, Guid? Profile, int Revision, Guid Context,
        DateTimeOffset At, DateOnly Day, DateTimeOffset Until) : ICommitAdmission
    {
        public async Task RequireCommit(NpgsqlConnection connection, CancellationToken ct)
        {
            await using var reference = ScheduleStore.Command(connection, "SELECT security.require_lifecycle_projection_profile($1,$2,$3,$4,$5,$6,$7,$8,$9)",
                Catalog, Kind, Trade, (object?)Profile ?? DBNull.Value, Revision, Context, At, Day, Until);
            reference.Parameters[3].NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid; await reference.ExecuteNonQueryAsync(ct);
        }
    }
    private static async Task<ImmutableArray<JsonElement>> SwapProfiles(NpgsqlConnection connection, PreviewDatabase database, PortfolioProductSource source,
        ScheduleContext context, SwapStore.ResolvedSwapHolding holding, CancellationToken ct)
    {
        var until = await ConfigurationAuthority(connection, database.Manifest.CatalogId, ct);
        var profiles = await Profiles(connection, database, source, context, "financial_swap", holding.Row.Id("trade_id"), Integer(holding.Row, "revision"), until, ct);
        var periods = holding.Instrument.Sides.SelectMany((m, n) => ((SidePaymentSchedule)m.Side.GenerateSchedule()).Payments.Select(p =>
            (Membership: n, From: p.DeliveryFrom, To: p.DeliveryTo, Ordinal: p.Key.Ordinal))).ToHashSet();
        if (profiles.IsEmpty || !periods.SetEquals(profiles.Select(p => (Integer(p, "membership_ordinal"), DateWorkspace.Date(p.Text("delivery_from")), DateWorkspace.Date(p.Text("delivery_to")), Integer(p, "payment_ordinal")))) ||
            profiles.Length != periods.Count || profiles.Any(p => p.Text("due_policy") != "swap_due_nominal_v1" || p.Text("recognition_policy") != "swap_completed_period_trading_pnl_v1" ||
                p.Text("correction_policy") != "swap_explicit_correction_due_v1" || p.Text("rounding_policy") != SwapSettlementRounding.Implementation ||
                new ReferenceKey(new(p.Id("reference_catalog_id"), p.Id("reference_revision_id")), p.Text("currency_code")) != holding.Instrument.Currency))
            throw Error("projection_swap_policy", "Save exact settlement and rounding settings for every contractual swap payment period before economic projection.");
        foreach (var profile in profiles)
        {
            var admission = new ConfigurationAdmission(database.Manifest.CatalogId, holding.Row.Id("trade_id"), "financial_swap", profile.Id("id"), Integer(profile, "revision"), context.ContextId!.Value, source.Frame.At, source.Frame.Time.Date, until);
            database.RegisterCommitAdmission(connection, admission); await admission.RequireCommit(connection, ct);
        }
        return profiles;
    }
    private static async Task<ImmutableArray<JsonElement>> Profiles(NpgsqlConnection connection, PreviewDatabase database, PortfolioProductSource source,
        ScheduleContext context, string kind, Guid trade, int revision, DateTimeOffset until, CancellationToken ct)
    {
        var rows = await LifecycleNative.Read(connection, "SELECT security.read_lifecycle_projection_profiles($1,$2,$3,$4,$5,$6,$7,$8)::text", ct,
            database.Manifest.CatalogId, kind, trade, revision, context.ContextId!.Value, source.Frame.At, source.Frame.Time.Date, until);
        return [.. rows.EnumerateArray()];
    }
    private static void SelectOfficial(ImmutableDictionary<CurveRequest, CurveKey>.Builder selections, CurveRequest market, CurveKey official)
    {
        if (selections.TryGetValue(market, out var existing) && existing != official)
            throw Error("projection_input_evidence", "A selected native market cannot have conflicting official final sources.");
        selections[market] = official;
    }
    private static int Integer(JsonElement row, string name) => int.Parse(row.Text(name), CultureInfo.InvariantCulture);
    private static MarketDataException Error(string code, string message) => new(code, message);
}
