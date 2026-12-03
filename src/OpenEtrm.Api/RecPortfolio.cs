using System.Collections.Immutable;
using System.Globalization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal sealed record RecPortfolioInput(PreviewData Data,InputFrame Frame,MarketSnapshot Snapshot,
    ValuationPortfolio Portfolio,ImmutableArray<PortfolioPositionEvidence> Evidence);

internal static class RecPortfolio
{
    internal static async Task<ImmutableArray<RecPortfolioInput>> Prepare(NpgsqlConnection connection,
        PreviewDatabase database,InputFrame frame,ImmutableArray<RecPosition> positions,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplied,bool requirePinnedSources,CancellationToken ct)
    {
        if(positions.IsDefault||supplied.IsDefault||frame.ContextId is not {} contextId)
            throw Invalid("Select exact certificate holdings and admitted sources under a certified context.");
        if(positions.IsEmpty)return [];
        var context=PinnedContext.Exact((await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection,contextId,ct)).Context);
        var result=ImmutableArray.CreateBuilder<RecPortfolioInput>();var retained=new RetainedScheduleStore(database);
        foreach(var group in positions.GroupBy(p=>p.Definition).OrderBy(g=>g.Key))
        {
            var references=group.Select(p=>p.Reference).Distinct().ToArray();if(references.Length!=1)throw Invalid("One held definition requires one exact reference revision.");
            var source=await MarketInputSelection.Resolve(database,connection,frame,new(group.Key,references[0].CatalogId,references[0].RevisionId),supplied,requirePinnedSources,ct);
            MarketInputSelection.Require(source,frame,new(group.Key,references[0].CatalogId,references[0].RevisionId));
            var snapshot=MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame),contextId,SchedulePreview.ParseAt(context.KnownAt));
            var identities=new InstrumentIdentityMap(database.Manifest.CatalogId);
            var sideIdentities=new Dictionary<Guid,(DefinitionIdentity Economics,DefinitionIdentity? Binding,string? Schedule)>();
            var instruments=new Dictionary<Guid,RetainedRecForwardInstrument>();var trades=ImmutableArray.CreateBuilder<Trade>();
            var evidence=ImmutableArray.CreateBuilder<PortfolioPositionEvidence>();
            foreach(var position in group)
            {
                if(!instruments.TryGetValue(position.InstrumentId,out var instrument))
                {
                    var programs=await retained.LoadPrograms(connection,position.InstrumentId,contextId,frame.At,ct);
                    var members=position.Head.GetProperty("members").EnumerateArray().ToArray();
                    if(programs.IsDefaultOrEmpty||programs.Length!=members.Length||!programs.Select(p=>p.Slot).Order().SequenceEqual(Enumerable.Range(0,programs.Length)))
                        throw Invalid("A certificate holding requires every independently retained program.");
                    var selected=programs.OrderBy(p=>p.Slot).Select(p=>
                    {
                        var member=members.Single(m=>int.Parse(m.Text("slot"),CultureInfo.InvariantCulture)==p.Slot);
                        if(member.Id("sideId")!=p.SideId)throw Invalid("A retained certificate Side must match its owned membership.");
                        return new RetainedOperatingMember(p.SideId,ExactDecimal.Parse(member.Text("coefficient")),p.Program);
                    }).ToImmutableArray();
                    instrument=new RetainedRecForwardInstrument(position.InstrumentId,new(position.Reference,position.Product.Text("code")),
                        DateWorkspace.Date(position.Head.Text("vintage_from")),DateWorkspace.Date(position.Head.Text("vintage_to")),
                        new(ExactDecimal.Parse("1"),position.Quantity),position.Currency,selected);
                    foreach(var side in instrument.Sides.Select(m=>m.Side))
                    {
                        var sideKey=(DefinitionIdentity.For(side),side.PricingBindingIdentity,side.RetainedSchedule?.Manifest);
                        if(sideIdentities.TryGetValue(side.Id,out var priorSide)&&priorSide!=sideKey)
                            throw new MarketDataException("side_identity","An exact side identity cannot reinterpret its immutable economics.");
                        sideIdentities[side.Id]=sideKey;
                    }
                    // Post-0469 deduplicated REC forwards (binding_id != instrument_id) enforce canonical Retain;
                    // legacy pre-0469 immutable rows (binding_id == instrument_id) preserve their original distinct IDs.
                    if(position.Binding!=position.InstrumentId)instrument=identities.Retain(instrument);
                    instruments.Add(position.InstrumentId,instrument);
                }
                var quantity=new Quantity(position.TotalQuantity,position.Quantity);var book=position.Book.Id("id");trades.Add(new(position.Trade,book,[new(position.Binding,instrument,quantity)]));
                evidence.Add(new(position.Trade,int.Parse(position.Head.Text("revision"),CultureInfo.InvariantCulture),position.Binding,position.InstrumentId,position.InstrumentId,book,
                    RecPositions.Measure,group.Key,int.Parse(position.Head.Text("publication_order"),CultureInfo.InvariantCulture),quantity)
                    {TradeReference=TradingReference.Trade(position.Head),InstrumentReference=TradingReference.Instrument(position.Head),InstrumentType=RecPositions.Type});
            }
            var portfolio=ValuationPortfolio.FromTrades(trades.ToImmutable(),new(ValuationMeasure.PresentValue,
                ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,new ExplicitDiscounting(ExactDecimal.Parse("1"),DiscountFactorSource.Undiscounted)));
            result.Add(new(source.Data,source.Frame,snapshot,portfolio,evidence.ToImmutable()));
        }
        return result.ToImmutable();
    }
    internal static Task<CustomCurves.PreparedMarket> PrepareMarket(NpgsqlConnection connection,PreviewDatabase database,
        RecPortfolioInput group,ScheduleContext context,CancellationToken ct)
    {
        var dependencies=group.Portfolio.Declare(group.Snapshot).SelectMany(c=>c.Dependencies).Distinct().ToImmutableArray();
        return CustomCurves.PrepareMarket(connection,database,group.Data,group.Frame,group.Snapshot,context,
            group.Portfolio.Instruments,dependencies,CustomCurves.MarketPreparation.ValuationDependencies,ct,activePrices:[]);
    }
    internal static async Task<ImmutableDictionary<(Guid TradeId,Guid BindingId),ExactMoney>> Values(NpgsqlConnection connection,PreviewDatabase database,
        InputFrame frame,ImmutableArray<RecPosition> positions,CancellationToken ct)
    {
        var groups=await Prepare(connection,database,frame,positions,[],false,ct);var values=ImmutableDictionary.CreateBuilder<(Guid TradeId,Guid BindingId),ExactMoney>();
        if(groups.IsEmpty)return values.ToImmutable();
        var context=PinnedContext.Exact((await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection,frame.ContextId!.Value,ct)).Context);
        foreach(var group in groups)
        {
            var market=await PrepareMarket(connection,database,group,context,ct);
            var prepared=RiskEngine.PrepareConnected(market.Valuation,market.Bindings,[group.Portfolio],market.Authority,ct);
            var run=RiskEngine.CalculateExact(prepared,[],RiskEngine.ExactNumericalPolicy,ct,RiskDetail.Holdings);
            foreach(var value in run.Groups.Single().BasePositions)values.Add((value.TradeId,value.BindingId),value.Value);
        }
        return values.ToImmutable();
    }
    private static MarketDataException Invalid(string message)=>new("rec_market_context",message);
}
