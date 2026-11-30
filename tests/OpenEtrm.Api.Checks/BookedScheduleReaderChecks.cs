using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

internal static class BookedScheduleReaderChecks
{
 sealed class Values(Guid side,TradingView view):SideScheduleSnapshot(side,view.Frame.Id,view.Context.ContextId!.Value,"synthetic-manifest",view.Frame.At,SchedulePreview.ParseAt(view.Context.KnownAt))
 {
  // Two rows without reference units, so that no label is read; a page shows those it covers.
  public override ScheduleInspectionPage Read(int offset,int limit,CancellationToken ct=default)=>new(SideId.ToString(),Manifest,ValuationAt,KnownAt,offset,2,
   [..new[]{"1.25","2.5"}.Select((amount,n)=>new ScheduleInspectionRow($"row-{n}","output_guard","Payment",null,null,null,null,null,null,ValuationAt,"1",null,amount,"1",amount,null,[],new("NotApplicable",null,null,null,"Discounted",null))).Skip(offset).Take(limit)]);
  public override ScheduleCalculationPage Calculation(string contribution,int offset,int limit,CancellationToken ct=default)=>new(SideId.ToString(),Manifest,contribution,"unit_side_v1","1","1","1",offset,0,[]);
 }
 sealed class Source:IBookedScheduleSource
 {
  public ImmutableArray<string> InstrumentTypes=>["synthetic_unlisted_product"];
  internal readonly Guid Side=Guid.NewGuid();internal int Evaluations,Rechecks;internal bool Revoked,WrongContext;
  public Task<BookedSchedulePosition> Open(NpgsqlConnection c,TradingView view,TradePositionSelection selected,CancellationToken ct)
  {
   Task<SideScheduleSnapshot> Evaluate(int slot,string? window,CancellationToken token)
   {
    Evaluations++;
    var bound=WrongContext?new TradingView(view.Frame,view.Context with{ContextId=Guid.NewGuid()},false):view;
    return Task.FromResult<SideScheduleSnapshot>(new Values(Side,bound));
   }
   Task Recheck(CancellationToken token){Rechecks++;if(Revoked)throw new PreviewDeniedException();return Task.CompletedTask;}
   return Task.FromResult(new BookedSchedulePosition(selected,Guid.NewGuid(),[new(7,Side,"synthetic","synthetic-manifest",[new("opaque-period","Synthetic period")])],Evaluate,Recheck));
  }
 }
 internal static async Task Run()
 {
  var frame=new InputFrame(Guid.NewGuid(),"Synthetic schedule reader",new(2040,12,18,0,0,0,TimeSpan.Zero),OpenEtrm.Shared.Temporal.BusinessTime.UtcSnapshot(new(2040,12,18,0,0,0,TimeSpan.Zero)).Date,[],ImmutableDictionary<string,ImmutableArray<Guid>>.Empty);
  var view=new TradingView(frame,new("2040-12-18",1,"2040-12-19T00:00:00Z",Guid.NewGuid()),false);
  var position=new TradePositionReadRequest(new(frame.Id,TradingBlotter.Convention,"retained",view.Context.ContextId),Guid.NewGuid(),Guid.NewGuid(),3,"synthetic_unlisted_product");
  var selected=TradePositionSelection.From(position);var source=new Source();var reader=new BookedScheduleReader([source]);using var connection=new NpgsqlConnection();
  var request=new SideScheduleReadRequest(position,null,null,0,8);
  JsonElement Json(object value)=>JsonSerializer.SerializeToElement(value,new JsonSerializerOptions(JsonSerializerDefaults.Web));
  var directory=Json(await reader.Read(connection,view,selected,request,default));
  if(source.Evaluations!=0||source.Rechecks!=1||directory.GetProperty("sides")[0].GetProperty("slot").GetInt32()!=7)throw new Exception("The shared directory must discover a new product lazily through its native registration.");
  var page=Json(await reader.Read(connection,view,selected,request with{SideSlot=7,Window="opaque-period",Offset=1},default));
  if(source.Evaluations!=1||page.GetProperty("page").GetProperty("offset").GetInt32()!=1)throw new Exception("The shared reader must page an unlisted instrument without a product branch.");
  if(page.GetProperty("page").TryGetProperty("totals",out var unasked)&&unasked.ValueKind!=JsonValueKind.Null)throw new Exception("A page carries its window's totals only when they are asked for.");
  var totalled=Json(await reader.Read(connection,view,selected,request with{SideSlot=7,Window="opaque-period",Limit=1,Totals=true},default)).GetProperty("page");
  var totals=totalled.GetProperty("totals");
  if(source.Evaluations!=2||totalled.GetProperty("rows").GetArrayLength()!=1||totals.GetProperty("rows").GetInt32()!=2||totals.GetProperty("presentValueReason").GetString()!="missing_values"||totals.GetProperty("kinds")[0].GetProperty("rows").GetInt32()!=2)
   throw new Exception("A page asked for its totals carries every row's totals, read from the same evaluation as the page.");
  await reader.Read(connection,view,selected,request with{SideSlot=7,Window="opaque-period",Contribution="native-key"},default);
  async Task Refused(SideScheduleReadRequest input,string code)
  {
   try{await reader.Read(connection,view,selected,input,default);}catch(MarketDataException error)when(error.Code==code){return;}
   throw new Exception("The generic reader must refuse an ambiguous or mismatched exact schedule selection.");
  }
  await Refused(request with{SideSlot=7},"side_schedule_inspection");
  await Refused(request with{Totals=true},"side_schedule_inspection");
  await Refused(request with{SideSlot=7,Window="opaque-period",Contribution="native-key",Totals=true},"side_schedule_inspection");
  await Refused(request with{SideSlot=7,Window="not-retained"},"side_schedule_inspection");
  await Refused(request with{SideSlot=8},"side_schedule_inspection");
  source.WrongContext=true;await Refused(request with{SideSlot=7,Window="opaque-period"},"side_schedule_inspection");source.WrongContext=false;
  var spec=new SchedulePivotSpec(SchedulePivot.Convention,["side","window"],["rowCount","quantity","presentValue"]);
  var pivotRequest=new SideSchedulePivotRequest(position,null,spec);
  var before=source.Evaluations;
  var pivot=Json(await reader.Pivot(connection,view,selected,pivotRequest,default)).GetProperty("pivot");
  if(source.Evaluations!=before+1||pivot.GetProperty("rows").GetInt32()!=2||pivot.GetProperty("groups")[0].GetProperty("values").GetProperty("rowCount").GetProperty("value").GetString()!="2")
   throw new Exception("A pivot reads every row of every declared window once, including unopened windows.");
  async Task BadPivot(SideSchedulePivotRequest bad,string code){try{await reader.Pivot(connection,view,selected,bad,default);}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception("Invalid pivot scope must fail.");}
  await BadPivot(pivotRequest with{SideSlot=8},"side_schedule_inspection");
  source.WrongContext=true;await BadPivot(pivotRequest,"side_schedule_inspection");source.WrongContext=false;
  source.Revoked=true;try{await reader.Pivot(connection,view,selected,pivotRequest,default);throw new Exception("Pivot publication must recheck authority.");}catch(PreviewDeniedException){}source.Revoked=false;
  source.Revoked=true;try{await reader.Read(connection,view,selected,request with{SideSlot=7,Window="opaque-period"},default);throw new Exception("Publication must recheck current authority.");}catch(PreviewDeniedException){}
  // A Blotter row says whether its position has Side schedules to read, from the same registration that reads them.
  System.Text.Json.Nodes.JsonObject Listed(string type){var row=new System.Text.Json.Nodes.JsonObject{["instrumentType"]=type};TradingBlotter.Listed(row,null,reader.Covers);return row;}
  if(!reader.Covers("synthetic_unlisted_product")||reader.Covers("synthetic_unregistered_product")||
   Listed("synthetic_unlisted_product")["sideSchedules"]!.GetValue<bool>()!=true||Listed("synthetic_unregistered_product")["sideSchedules"]!.GetValue<bool>()!=false||
   Listed("synthetic_unlisted_product")["amountFormat"] is null)
   throw new Exception("A listed position must state whether its instrument type has a registered Side schedule source, beside its display formats.");
  Console.WriteLine("PASS shared schedule reader: new registered product, lazy directory, native slot and window, paging, detail, exact context, revoked authority and listed capability");
 }
}
