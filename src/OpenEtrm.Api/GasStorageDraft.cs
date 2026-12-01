using System.Collections.Immutable;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasStorageSearchInput([property:JsonRequired]string Implementation,[property:JsonRequired]string InventoryStep);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasStorageDraftRequest([property:JsonRequired]FuturesReadRequest Context,[property:JsonRequired]GasStorageTermsInput Terms,
    [property:JsonRequired]GasStorageSearchInput Search);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasStorageProposalRequest([property:JsonRequired]FuturesReadRequest Context,[property:JsonRequired]Guid TradeId,
    [property:JsonRequired]GasStorageSearchInput Search);
internal sealed record GasStorageDraftValue(string Implementation,string InventoryStep,string Objective,string PresentValue,string Currency,
    GasStoragePlanResult Plan,ImmutableArray<GasStorageDayPrice> Prices);

// The optimizer proposes physical quantities. Contract value still comes from
// the ordinary five Sides, including the original monthly capacity payments.
internal static class GasStorageDraft
{
    internal static GasStorageDraftValue Price(PreviewData data,InputFrame frame,GasStorageContract contract,Guid id,GasStorageSearchInput search,CancellationToken ct)
    {
        if(search is null||search.Implementation is not(GasStoragePlanProposals.Implementation or GasStoragePlanProposals.RangeImplementation))
            throw new MarketDataException("gas_storage_search","Select an explicit supported storage plan search.");
        if(string.IsNullOrWhiteSpace(search.InventoryStep))throw new MarketDataException("gas_storage_step","Supply the exact positive inventory step.");
        var step=new Quantity(ExactDecimal.Parse(search.InventoryStep),contract.Entitlement.Quantity);
        if(contract.Opening.At<=frame.At)throw new MarketDataException("gas_storage_started","This profile requires a forward term; started storage needs recorded activity and inventory.");
        ct.ThrowIfCancellationRequested();
        var requests=contract.Days.SelectMany(d=>new[]{d.Injection,d.Withdrawal}).Distinct().ToImmutableArray();
        var build=data.Model.Build(data.Snapshot(frame),requests,ct);
        var forwards=build.Values.ToDictionary(v=>v.Request,v=>v.Price);
        UnitPrice Forward(CurveRequest request)=>forwards.TryGetValue(request,out var price)&&price.Unit==PriceUnit.FromQuote(contract.Quote)?price:
            throw new MarketDataException("gas_storage_price","Every gas day needs its selected contract price in the storage quote.");
        var prices=contract.Days.Select(d=>new GasStorageDayPrice(d.GasDay,Forward(d.Injection).Value+d.InjectionAdjustment+contract.Charges.Injection.Value,
            Forward(d.Withdrawal).Value+d.WithdrawalAdjustment-contract.Charges.Withdrawal.Value)).ToImmutableArray();
        var proposal=GasStoragePlanProposals.Propose(contract.Entitlement,contract.Opening,contract.Terminal,prices,step,search.Implementation,ct);
        var instrument=GasStorageInstrument.Compose(id,contract.Entitlement,contract.Opening,contract.Terminal,contract.Quote,contract.Payment,contract.Charges,
            contract.Days,[..proposal.Plan.Days.Select(d=>d.Day)]);
        var value=instrument.PV(new SideValuationContext(build,new ExplicitDiscounting(ExactDecimal.Parse("1"),DiscountFactorSource.Undiscounted)));
        return new(proposal.Implementation,step.Amount.ToString(),proposal.ObjectiveText,value.PresentValue.ToExactString(),contract.Quote.Currency.Code,proposal.Plan,prices);
    }
}
