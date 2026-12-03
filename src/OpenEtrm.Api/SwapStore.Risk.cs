using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

public sealed partial class SwapStore
{
    internal sealed record ResolvedSwapHolding(JsonElement Row,SidedInstrument Instrument,Quantity Quantity,ISideDiscounting Discounting,
        PreviewData Data,InputFrame Frame,MarketSnapshot Snapshot,SwapSettlementInputs? Settlement);

    internal static ImmutableArray<PortfolioDiscountEvidence> DiscountEvidence(ImmutableArray<ResolvedSwapHolding> holdings) =>
        holdings.SelectMany(h=>
        {
            var keys=h.Settlement is not null
                ?h.Settlement.DiscountKeys(h.Instrument,h.Snapshot).ToHashSet()
                :h.Instrument.Sides.SelectMany(m=>((SidePaymentSchedule)m.Side.GenerateSchedule()).Payments).Select(p=>p.Key).ToHashSet();
            return ((CurrencyDefaultDiscounting)h.Discounting).Inputs
                .Where(p=>keys.Contains(p.Key))
                .OrderBy(p=>p.Key.SideId).ThenBy(p=>p.Key.Ordinal)
                .Select(p=>new PortfolioDiscountEvidence(h.Instrument.Id,p.Key,p.Value)
                { SettlementDeterminationId=h.Settlement?.Contributions.Any(c=>c.DiscountKey==p.Key)==true?p.Key.SideId:null });
        })
        .Distinct().ToImmutableArray();

    // Resolves every held swap in scope except exactly the excluded ones (D220).
    internal async Task<ImmutableArray<ResolvedSwapHolding>> ReadRiskHoldings(NpgsqlConnection connection,PreviewData data,InputFrame frame,
        ImmutableArray<Guid> bookIds,ImmutableArray<ExcludedPosition> excluded,CancellationToken ct,MarketSnapshot? snapshot=null,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental=default,ImmutableHashSet<Guid>? trades=null)
    {
        var books=await BookScope.Read(connection,manifest.CatalogId,ct);
        BookScope.Validate(books,bookIds,[]);
        var rows=ExcludedPosition.Keep(await Rows(connection,null,ct,bookIds,trades),excluded);
        snapshot??=data.Snapshot(frame);
        if(snapshot.Id!=frame.Id||snapshot.Definitions!=data.DefinitionRevision||snapshot.ValuationAt!=frame.At)
            throw Error("swap_context","Swap risk requires the exact selected model and snapshot context.");
        if(supplemental.IsDefault)
        {
            var revisions=rows.Select(r=>r.Id("definition_revision_id")).Where(r=>r!=data.DefinitionRevision.RevisionId).ToHashSet();
            supplemental=revisions.Count==0?[]:await database.ReadInputMarkets(connection,frame,ct,data,revisions);
        }
        var knowledge=snapshot.Knowledge;
        var markets=new[]{(Data:data,Frame:frame,Snapshot:snapshot)}.Concat((supplemental.IsDefault?[]:supplemental)
            .Select(m=>(m.Data,m.Frame,Snapshot:knowledge is null?m.Data.Snapshot(m.Frame):
                MarketSnapshotBinding.Bind(m.Data.Snapshot(m.Frame),knowledge.ContextId,knowledge.KnownAt)))).ToArray();
        if(markets.Select(m=>m.Data.DefinitionRevision).Distinct().Count()!=markets.Length||markets.Any(m=>
            m.Frame.Id!=frame.Id||m.Frame.At!=frame.At||m.Frame.ContextId!=frame.ContextId||
            m.Data.DefinitionRevision.CatalogId!=data.DefinitionRevision.CatalogId))
            throw Error("swap_context","Supplemental markets require unique exact revisions and the same retained context and instant, each with its exact pinned references.");
        var identities=new InstrumentIdentityMap(manifest.CatalogId);
        var schedules=new RetainedScheduleStore(database);
        var inputs=frame.ContextId is not null?new SwapReadInputs(connection):null;
        var settlementStates=await SettlementStates(connection,[..rows.Select(r=>r.Id("trade_id"))],ct);
        var cachedInstruments=new Dictionary<(Guid RevisionId,Guid InstrumentId),SidedInstrument>();
        var staged=new List<(JsonElement Row,SidedInstrument Instrument,Quantity Quantity,(PreviewData Data,InputFrame Frame,MarketSnapshot Snapshot) Market,SwapSettlementInputs? Settlement,bool Discounting)>(rows.Length);
        foreach(var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            var revisionId=row.Id("definition_revision_id");
            var selected=markets.Where(m=>m.Data.DefinitionRevision.RevisionId==revisionId).ToArray();
            if(selected.Length!=1)throw Error("swap_risk_model","Every held swap requires its exact explicitly retained market revision.");
            var market=selected[0];
            var terms=Terms(market.Data,row,market.Frame.Id);
            var instrumentId=row.Id("instrument_id");
            SidedInstrument instrument;
            Quantity quantity;
            if(terms.Scheduled is null&&cachedInstruments.TryGetValue((revisionId,instrumentId),out var reused))
            {
                if(reused.Sides.Length!=2||
                    (row.OptionalId("first_floating_side_id")??row.Id("fixed_side_id"))!=reused.Sides[0].Side.Id||
                    row.Id("floating_side_id")!=reused.Sides[1].Side.Id)
                    throw Error("instrument_identity","Equivalent retained terms cannot replace an exact published instrument identity.");
                instrument=reused;
                quantity=new Quantity(ExactDecimal.Parse(Required(terms.Quantity)),instrument.UnitQuantity.Specification);
                if(quantity.Amount.CompareTo(default)<=0)throw Error("swap_quantity","Trade quantity must be positive; each membership specifies pay/receive direction.");
            }
            else
            {
                var resolved=await ResolveRetained(connection,market.Data,market.Frame,terms,instrumentId,row.Id("fixed_side_id"),row.Id("floating_side_id"),ct,schedules);
                instrument=identities.Retain(resolved.Instrument);
                if(instrument.Id!=instrumentId)
                    throw Error("instrument_identity","Equivalent retained terms cannot replace an exact published instrument identity.");
                if(instrument is FinancialSwapInstrument primitive)ValidateProjections(primitive.Floating.GenerateDatedSchedule().Payments.SelectMany(payment=>payment.Prices),row);
                if(instrument is FinancialSwapInstrument primitiveFirst&&row.OptionalId("first_floating_side_id") is not null)ValidateProjections(((SidePaymentSchedule)primitiveFirst.First.GenerateSchedule()).Payments.SelectMany(payment=>payment.Prices),row,"first_projection_contracts","first_projection_weights");
                if(terms.Scheduled is null)cachedInstruments.Add((revisionId,instrumentId),instrument);
                quantity=resolved.Quantity;
            }
            var state=settlementStates[row.Id("trade_id")];
            var settlement=state.GetProperty("occurrences").GetArrayLength()==0?null:SettlementInputs(row,quantity,instrument.Currency,state,SettlementCompletions(instrument));
            var enabled=settlement is not null
                ?(terms.Discounting??throw Error("settlement_policy","Retain the explicit swap discount policy."))
                :instrument switch { FinancialSwapInstrument swap=>swap.Discounting,ScheduledFinancialSwap scheduled=>scheduled.Discounting,CrossCommodityScheduledSwap cross=>cross.Discounting,_=>throw Error("swap_definition","Unsupported swap version.") };
            staged.Add((row,instrument,quantity,market,settlement,enabled));
        }
        // Share one CurrencyDefaultDiscounting per (market revision, currency, discounting policy) across unsettled
        // swaps so distinct instruments sharing an immutable Side (e.g., multi-strike FloatingSide) reuse Side.PV.
        var sharedProviders=new Dictionary<(Guid RevisionId,ReferenceKey Currency,bool Enabled),ISideDiscounting>();
        foreach(var group in staged.Where(item=>item.Settlement is null)
            .GroupBy(item=>(RevisionId:item.Market.Data.DefinitionRevision.RevisionId,Currency:item.Instrument.Currency,Enabled:item.Discounting)))
        {
            var first=group.First();
            var mapping=group.Key.Enabled?await Discount(connection,first.Market.Data,first.Market.Frame,group.Key.Currency,ct,inputs):null;
            var instruments=group.Select(item=>item.Instrument).DistinctBy(i=>i.Id);
            sharedProviders.Add(group.Key,FinancialSwapValuation.CreateDiscounting(instruments,group.Key.Enabled,first.Market.Snapshot,mapping));
        }
        var result=ImmutableArray.CreateBuilder<ResolvedSwapHolding>(staged.Count);
        foreach(var item in staged)
        {
            ISideDiscounting provider;
            if(item.Settlement is not null)
            {
                var mapping=item.Discounting?await Discount(connection,item.Market.Data,item.Market.Frame,item.Instrument.Currency,ct,inputs):null;
                provider=new CurrencyDefaultDiscounting(item.Settlement.DiscountKeys(item.Instrument,item.Market.Snapshot),item.Market.Snapshot,item.Discounting,mapping);
            }
            else provider=sharedProviders[(item.Market.Data.DefinitionRevision.RevisionId,item.Instrument.Currency,item.Discounting)];
            result.Add(new(item.Row,item.Instrument,item.Quantity,provider,item.Market.Data,item.Market.Frame,item.Market.Snapshot,item.Settlement));
        }
        return result.MoveToImmutable();
    }
}
