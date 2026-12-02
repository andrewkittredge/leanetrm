using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FxReportingLegSelection(Guid DefinitionRevisionId,string Curve,string Session,int SessionVersion,bool Inverse);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FxReportingPath(ReferenceKey Currency,ImmutableArray<FxReportingLegSelection> Legs);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FxReportingSelection(ReferenceKey Currency,string NumericalPolicy,string ValuePolicy,ImmutableArray<FxReportingPath> Paths)
{
    public const string CurrentPv="fx_declared_current_pv_v1";
    internal void Require()
    {
        if(ValuePolicy!=CurrentPv||NumericalPolicy!=FxReportingNumerics.Policy||Currency.Revision.CatalogId==Guid.Empty||
            Currency.Revision.RevisionId==Guid.Empty||string.IsNullOrWhiteSpace(Currency.Code)||Paths.IsDefault||Paths.Length>32||
            Paths.Any(p=>p is null||p.Currency==Currency||p.Currency.Revision!=Currency.Revision||string.IsNullOrWhiteSpace(p.Currency.Code)||
                p.Legs.IsDefaultOrEmpty||p.Legs.Length>2||p.Legs.Any(l=>l is null||l.DefinitionRevisionId==Guid.Empty||
                    string.IsNullOrWhiteSpace(l.Curve)||string.IsNullOrWhiteSpace(l.Session)||l.SessionVersion<1))||
            Paths.Select(p=>p.Currency).Distinct().Count()!=Paths.Length)
            throw new MarketDataException("fx_reporting_selection","Select an exact reporting currency, distinct one- or two-leg paths, and the supported numerical and declared-current-PV policies.");
    }
}

internal sealed record FxSourceReceipt(FxReportingLegSelection Selection,FxPnlRateQuery Query,ReadInputCoordinates ProfileInputs,
    ReadInputCoordinates SourceInputs,Guid CloseId,JsonElement Evidence);
internal sealed record FxReportingPrepared(FxReportingMarket Market,ImmutableArray<FxSourceReceipt> Receipts,ImmutableArray<object> Diagnostics);

// Every conversion reads its own source-day context. Native close history owns
// bundle revisions; native observation metadata owns the original release.
internal sealed class FxReportingStore(PreviewDatabase database)
{
    private sealed record CachedBundle(FxMarketBundle Bundle,FxFixingSchedule Schedule,PowerClock SourceClock,DateOnly Day,
        ReadInputCoordinates ProfileInputs,ReadInputCoordinates SourceInputs,Guid CloseId,JsonElement BaseEvidence);

    internal async Task<FxReportingPrepared> Prepare(NpgsqlConnection connection,FxReportingSelection selection,
        IEnumerable<FxPnlRateQuery> requested,CancellationToken ct)
    {
        selection.Require();
        var queries=requested.Where(q=>q.Currency!=selection.Currency).Distinct().ToArray();
        if(queries.Length>4096)throw new MarketDataException("fx_reporting_capacity","Select at most 4,096 distinct FX currency/instant/knowledge/purpose queries.");
        var rates=new List<KeyValuePair<FxPnlRateQuery,FxReportingRate>>();
        var receipts=ImmutableArray.CreateBuilder<FxSourceReceipt>();var diagnostics=ImmutableArray.CreateBuilder<object>();
        var cache=new Dictionary<(FxReportingLegSelection,FxPnlRateQuery),(FxReportingRate Rate,FxSourceReceipt Receipt)>();
        var bundleCache=new Dictionary<(FxReportingLegSelection,DateOnly,DateTimeOffset,DateTimeOffset),CachedBundle>();
        foreach(var query in queries)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var path=selection.Paths.SingleOrDefault(p=>p.Currency==query.Currency)??
                    throw new MarketDataException("fx_rate_missing","No exact currency path was selected for this amount.");
                FxReportingRate? rate=null;
                foreach(var leg in path.Legs)
                {
                    if(!cache.TryGetValue((leg,query),out var source))
                    {
                        source=await Read(connection,leg,query,ct,bundleCache:bundleCache);cache.Add((leg,query),source);receipts.Add(source.Receipt);
                    }
                    rate=rate is null?source.Rate:rate.Then(source.Rate);
                }
                if(rate!.Source!=query.Currency||rate.Target!=selection.Currency)
                    throw new MarketDataException("fx_path","The selected ordered legs do not connect these exact source and reporting currencies.");
                rates.Add(KeyValuePair.Create(query,rate));
            }
            catch(MarketDataException error)when(Missing(error))
            {diagnostics.Add(new{query,code=error.Code,detail=error.Message});}
        }
        return new(new(selection.Currency,selection.NumericalPolicy,rates),receipts.ToImmutable(),diagnostics.ToImmutable());
    }
    private static bool Missing(MarketDataException e)=>e.Code is "fx_rate_missing" or "fx_fixing_missing" or "fx_bundle_missing" or
        "fx_carry_age" or "fx_endpoint_anchor" or "rate_coverage" or "discount_coverage";

    private async Task<(FxReportingRate Rate,FxSourceReceipt Receipt)> Read(NpgsqlConnection connection,FxReportingLegSelection selected,
        FxPnlRateQuery query,CancellationToken ct,FxSourceReceipt? retained=null,
        Dictionary<(FxReportingLegSelection,DateOnly,DateTimeOffset,DateTimeOffset),CachedBundle>? bundleCache=null)
    {
        var catalog=database.Manifest.CatalogId;
        var profile=await database.TemporaryView(connection,"fx_reporting_source",async()=>
        {
        var profileContext=retained is null?(await new KnowledgeResolver(catalog).Source(connection,
            new(DateOnly.FromDateTime(query.At.UtcDateTime).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),query.KnownAt.ToString("O"),"at"),ct)).Context:
            await retained.ProfileInputs.Resolve(connection,catalog,ct);
        await PinnedContext.BindExact(connection,catalog,profileContext,ct);
        var terms=await MarketInputSelection.ReadTerms(database,connection,selected.DefinitionRevisionId,ct);
        var definitions=terms.Definitions.GetValueOrDefault("fx_curves",[]).Where(r=>r.Text("code")==selected.Curve).ToArray();
        if(definitions.Length!=1)throw new MarketDataException("fx_bundle_missing","The exact selected FX definition is unavailable in this view.");
        var definition=definitions[0];
        ReferenceKey R(string field)=>new(terms.ReferenceRevision,definition.Text(field));
        var calendarKeys=new[]{R("publication_calendar_code"),R("counting_calendar_code"),R("value_calendar_code")};
        terms=await SideCalendarPolicies.PrepareReferences(connection,terms,calendarKeys,ct);
        var sourceClock=await PublishedClocks.Read(connection,R("source_clock_code"),ct);
        var settlementClock=await PublishedClocks.Read(connection,R("settlement_clock_code"),ct);
        var schedule=new FxFixingSchedule(R("publication_calendar_code"),CalendarDefinitions.From(terms,calendarKeys[0]),sourceClock,
            TimeOnly.Parse(definition.Text("anchor_time"),CultureInfo.InvariantCulture),TimeOnly.Parse(definition.Text("release_time"),CultureInfo.InvariantCulture),
            definition.Text("fixing_policy"),definition.Text("carry_policy"));
        // Endpoint PV is at its own bundle anchor, even when publication follows
        // the anchor. Cash instead selects the latest scheduled released bundle.
        var anchor=query.Use==FxPnlRateUse.Endpoint?query.At:schedule.Expected(query.At).Anchor;
        var day=sourceClock.OperatingDate(anchor);
        if(query.Use==FxPnlRateUse.Endpoint&&(!schedule.Calendar.BusinessDays.Contains(day)||
            sourceClock.AtLocal(day,schedule.AnchorTime).ToUniversalTime()!=anchor))
            throw new MarketDataException("fx_endpoint_anchor","An endpoint conversion requires its exact scheduled same-anchor bundle.");
        return (terms,definition,calendarKeys,sourceClock,settlementClock,schedule,anchor,day,profileContext);
        },ct);
        var (terms,definition,calendarKeys,sourceClock,settlementClock,schedule,anchor,day,profileContext)=profile;
        var bundleKey=(selected,day,anchor,query.KnownAt);
        if(retained is null&&bundleCache is not null&&bundleCache.TryGetValue(bundleKey,out var cached))
            return Finish(selected,query,cached,retained);
        ReferenceKey R(string field)=>new(terms.ReferenceRevision,definition.Text(field));
        // Each phase has restored the request's original bindings before the next.
        var loaded=await database.TemporaryView(connection,"fx_bundle_source",async()=>
        {
            var sourceContext=retained is null?(await new KnowledgeResolver(catalog).Source(connection,
                new(day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),query.KnownAt.ToString("O"),"at"),ct)).Context:
                await retained.SourceInputs.Resolve(connection,catalog,ct);
            await PinnedContext.BindExact(connection,catalog,sourceContext,ct);
            await SelectedClose.BindSession(connection,catalog,selected.Session,ct);
            Guid id;
            await using(var command=ScheduleStore.Command(connection,"SELECT security.close_in_force($1,$2,$3)",catalog,selected.Session,day))
                id=await command.ExecuteScalarAsync(ct) is Guid found?found:throw new MarketDataException("fx_bundle_missing","The scheduled FX close is missing at this knowledge cutoff.");
            if(retained is not null&&retained.CloseId!=id)throw new MarketDataException("fx_receipt","The retained FX close is unavailable at its original input coordinates.");
            var root=await MarketCloses.Frame(connection,catalog,id,sourceContext.ContextId,ct);
            if(root.At!=anchor||root.Close?.SessionVersion!=selected.SessionVersion)
                throw new MarketDataException("fx_bundle_missing","The close in force does not match the selected FX session version and exact anchor.");
            if(root.SourceInputs?.GetValueOrDefault(selected.DefinitionRevisionId) is not {} part)
                throw new MarketDataException("fx_bundle_missing","The selected FX definition is not a retained source of this close.");
            var frame=part.Project(root);
            await TradingContext.Bind(connection,catalog,frame,sourceContext,ct);
            var data=await MarketInputSelection.Root(database,connection,frame,ct);
            if(data.ReferenceRevision!=terms.ReferenceRevision)throw new MarketDataException("fx_bundle","FX source and policy references differ.");
            var pair=new FxPairDefinition(new(data.DefinitionRevision,selected.Curve),R("base_currency_code"),R("quote_currency_code"),
                new(data.DefinitionRevision,definition.Id("spot_series_id")),R("source_code"),definition.Text("basis_policy"));
            var snapshot=data.Snapshot(frame).WithKnowledge(sourceContext.ContextId!.Value,query.KnownAt);
            var spot=snapshot.Selections.SingleOrDefault(s=>s.Input==new InputKey(pair.SpotSeries,InputUse.FrozenFact))?.Observation??
                throw new MarketDataException("fx_fixing_missing","The close does not pin the selected final FX fixing as a frozen fact.");
            var releases=await PreviewDatabase.Rows(connection,"SELECT row_to_json(r)::text FROM market_data.fx_fixing_releases r WHERE(catalog_id,observation_id)=($1,$2)",[catalog,spot.Key.Id],ct);
            if(releases.Length!=1)throw new MarketDataException("fx_fixing_missing","The fixing lacks its immutable original release evidence.");
            var release=releases[0];
            var closeReceipts=await PreviewDatabase.Rows(connection,"SELECT row_to_json(r)::text FROM market_data.market_closes c JOIN market_data.market_close_receipts r USING(catalog_id,publication_order) WHERE(c.catalog_id,c.id)=($1,$2)",[catalog,id],ct);
            if(closeReceipts.Length!=1)throw new MarketDataException("fx_bundle_missing","The selected close lacks its certified knowledge receipt.");
            var settlement=new FxSpotSettlement(int.Parse(definition.Text("spot_lag"),CultureInfo.InvariantCulture),
                CalendarDefinitions.From(terms,calendarKeys[1]),CalendarDefinitions.From(terms,calendarKeys[2]),definition.Text("settlement_policy"));
            var dates=new FxSpotDateRule(sourceClock,settlementClock,TimeOnly.Parse(definition.Text("settlement_time"),CultureInfo.InvariantCulture),definition.Text("date_policy"));
            var spotAt=settlementClock.AtLocal(settlement.ValueDate(day),dates.SettlementTime).ToUniversalTime();
            async Task<CurrencyDiscountCurve> Mapping(ReferenceKey currency,string field)
            {
                var mapping=await SwapStore.CurrencyDefault(connection,catalog,data,frame,currency,ct);
                if(mapping is null||mapping.Definition.Key!=new CurveKey(data.DefinitionRevision,definition.Text(field)))
                    throw new MarketDataException("fx_bundle_missing","The exact selected currency discount mapping is unavailable or differs from the FX profile.");
                return mapping;
            }
            var first=await Mapping(pair.BaseCurrency,"base_rate_curve_code");var last=await Mapping(pair.QuoteCurrency,"quote_rate_curve_code");
            var fixing=new FxSpotFixing(release.Id("first_observation_id"),int.Parse(closeReceipts[0].Text("publication_order"),CultureInfo.InvariantCulture),pair,snapshot,
                spot.Key,day,spotAt,release.Instant("published_at"),closeReceipts[0].Instant("known_from"),settlement,dates);
            var bundle=new FxMarketBundle(fixing,first,snapshot,last,snapshot,definition.Text("bundle_policy"),RateDiscountTiming.Version);
            var baseEvidence=JsonSerializer.SerializeToElement(new{definition,frame=RetainedFrames.Record(frame),release,
                closeReceipt=closeReceipts[0],calendars=calendarKeys.Select(k=>new{key=k,CalendarDefinitions.From(terms,k).Digest,CalendarDefinitions.From(terms,k).Publication}),
                sourceClock=sourceClock.Rules,settlementClock=settlementClock.Rules,baseMapping=first,quoteMapping=last},RiskJobs.Json);
            return new CachedBundle(bundle,schedule,sourceClock,day,ReadInputCoordinates.From(profileContext),ReadInputCoordinates.From(sourceContext),id,baseEvidence);
        },ct);
        bundleCache?.TryAdd(bundleKey,loaded);
        return Finish(selected,query,loaded,retained);
    }
    private static (FxReportingRate Rate,FxSourceReceipt Receipt) Finish(FxReportingLegSelection selected,FxPnlRateQuery query,
        CachedBundle loaded,FxSourceReceipt? retained)
    {
        if(query.Use!=FxPnlRateUse.Endpoint)_=FxFixingSelection.Select(loaded.Bundle.Fixing.Pair,loaded.Schedule,[loaded.Bundle],query.At,query.KnownAt);
        else if(loaded.Bundle.Fixing.PublishedAt<loaded.SourceClock.AtLocal(loaded.Day,loaded.Schedule.ReleaseTime).ToUniversalTime())
            throw new MarketDataException("fx_fixing_revision","Original release predates the scheduled publication.");
        var rate=FxReportingRate.FromQuote(new FxForwardCurve(loaded.Bundle).At(query.At),selected.Inverse,query.KnownAt);
        var evidence=JsonSerializer.SerializeToElement(new{loaded.BaseEvidence,
            numerator=rate.Factor.Numerator.ToString(CultureInfo.InvariantCulture),denominator=rate.Factor.Denominator.ToString(CultureInfo.InvariantCulture)},RiskJobs.Json);
        var receipt=new FxSourceReceipt(selected,query,loaded.ProfileInputs,loaded.SourceInputs,loaded.CloseId,evidence);
        if(retained is not null&&!JsonElement.DeepEquals(retained.Evidence,evidence))
            throw new MarketDataException("fx_receipt","Retained FX source evidence differs at its original coordinates.");
        return(rate,receipt);
    }
    internal async Task Reauthorize(NpgsqlConnection connection,ImmutableArray<FxSourceReceipt> receipts,CancellationToken ct)
    {
        foreach(var receipt in receipts)await Read(connection,receipt.Selection,receipt.Query,ct,receipt);
    }
    internal static IEnumerable<FxPnlRateQuery> Queries(PnlAccountingPoint point)=>
        point.Positions.Select(p=>new FxPnlRateQuery(p.RemainingValue.Currency,point.At,point.KnownAt,FxPnlRateUse.Endpoint))
            .Concat(point.Flows.Where(f=>f.EffectiveAt<=point.At).Select(f=>new FxPnlRateQuery(f.Amount.Currency,f.EffectiveAt,point.KnownAt,
                f.Kind==AccountingFlowKind.NonEarningTransfer?FxPnlRateUse.Transfer:FxPnlRateUse.Cash)));
    internal static FxPnlPoint Point(PnlAccountingPoint point)=>new(point,point.Positions.ToImmutableDictionary(p=>p.Position,
        p=>p.ValueBasis==ValuationValueBasis.CurrentPresentValue?FxPnlValueBasis.CurrentPresentValue:FxPnlValueBasis.Unsupported));
    internal static object Wire(FxPnlReport result,ImmutableArray<object> diagnostics,FxCommissionReport? commissionBridge=null)=>new
    {
        result.Currency,result.NumericalPolicy,result.TotalError,total=result.Total is {} total?Amounts(total):null,
        commissions=new{amount=result.Commissions.Amount is {} fees?Money(fees):null,result.Commissions.ErrorCode,result.Commissions.Detail},
        commissionBridge=commissionBridge is null?null:new
        {
            commissionBridge.Policy,commissionBridge.Currency,commissionBridge.OpeningComplete,commissionBridge.ClosingComplete,
            rows=commissionBridge.Rows.Select(r=>new{r.Native.BookId,nativeCurrency=r.Native.Currency,r.ErrorCode,r.Detail,
                values=r.Values is not {} v?null:new{openingUnpaid=Money(v.OpeningUnpaid),restatedOpeningUnpaid=Money(v.RestatedOpeningUnpaid),
                    priorKnowledgeAdjustment=Money(v.PriorKnowledgeAdjustment),periodDeterminations=Money(v.PeriodDeterminations),
                    periodReversals=Money(v.PeriodReversals),periodPayments=Money(v.PeriodPayments),fxRemeasurement=Money(v.FxRemeasurement),
                    closingUnpaid=Money(v.ClosingUnpaid),openingPaid=Money(v.OpeningPaid),restatedOpeningPaid=Money(v.RestatedOpeningPaid),closingPaid=Money(v.ClosingPaid)}})
        },
        positions=result.Positions.Select(p=>new{p.Native.Position,values=p.Values is {} values?Amounts(values):null,p.ErrorCode,p.Detail}),diagnostics,
        rates=result.Market.Rates.Select(r=>new{query=r.Key,numerator=r.Value.Factor.Numerator.ToString(CultureInfo.InvariantCulture),
            denominator=r.Value.Factor.Denominator.ToString(CultureInfo.InvariantCulture),legs=r.Value.Legs.Select(l=>new{l.Inverse,l.Quote.Fixing.Pair,
                l.Quote.Fixing.BundleId,l.Quote.Fixing.Revision,l.Quote.Fixing.PublishedAt,l.Quote.Fixing.KnownAt,l.Quote.Fixing.SpotAt,
                l.Quote.BaseSpot,l.Quote.QuoteSpot,l.Quote.BaseMaturity,l.Quote.QuoteMaturity})})
    };
    private static object Amounts(FxPnlAmounts a)=>new{openingValue=Money(a.OpeningValue),closingValue=Money(a.ClosingValue),valueMovement=Money(a.ValueMovement),
        cash=Money(a.PeriodCash),priorCash=Money(a.PriorCashKnowledgeAdjustment),transfers=Money(a.NonEarningTransfers),economicPnl=Money(a.EconomicPnl)};
    private static object Money(ExactMoney m)=>new{amount=m.ToExactString(),m.Currency};
}
