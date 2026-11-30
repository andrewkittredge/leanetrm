using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

internal static class SchedulePivotChecks
{
 static void Require(bool condition,string why){if(!condition)throw new Exception(why);}
 internal static void Run()
 {
  var revision=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());var unit=new ReferenceKey(revision,"synthetic_energy");var currency=new ReferenceKey(revision,"synthetic_currency");
  var spec=new SchedulePivotSpec(SchedulePivot.Convention,["side","month"],["quantity","presentValue","rowCount"]);
  SchedulePivotRecord Row(string side,string month,string? quantity,string? pv,ReferenceKey? q=null,string kind="Delivery")=>new(
   new Dictionary<string,SchedulePivotDimension>{{"side",new(side,"Same display label")},{"month",new(month,month)}}.ToImmutableDictionary(),
   kind,q??unit,ScheduleReferenceKinds.Quantity,currency,
   new Dictionary<string,SchedulePivotNumber>{{"quantity",new(quantity,quantity is null?"missing_values":null)},{"presentValue",new(pv,pv is null?"missing_values":null)}}.ToImmutableDictionary());
  var pivot=new SchedulePivot(spec,["side","month"],["quantity","presentValue","rowCount"]);
  for(var i=0;i<130;i++)pivot.Add(Row("a","2041-01","1/3","-0.25"));
  pivot.Add(Row("b","2041-01","2","1"));pivot.Add(Row("a","2041-02",null,"3"));pivot.Add(Row("a","2041-02","4","4"));
  pivot.Add(Row("a","2041-01","5","5",unit with{Revision=new(Guid.NewGuid(),Guid.NewGuid())}));
  pivot.Add(Row("a","2041-01","7","7",kind:"Payment"));
  var result=pivot.Finish();
  Require(result.Rows==135&&result.Groups.Length==5,"Pivot covers every row and partitions exact unit revisions, row kinds and dimension identities, not labels.");
  var first=result.Groups[0];
  Require(first.Values["quantity"].Value=="130/3"&&first.Values["presentValue"].Value=="-32.5"&&first.Values["rowCount"].Value=="130","All pages contribute exact signed values once.");
  var missing=result.Groups.Single(g=>g.Dimensions["month"].Key=="2041-02");
  Require(missing.Values["quantity"].Value is null&&missing.Values["quantity"].Reason=="missing_values"&&missing.Values["presentValue"].Value=="7","Missing quantities never become zero or discard independently complete measures.");
  Require(new SchedulePivot(spec,["side","month"],["quantity","presentValue","rowCount"]).Finish().Groups.IsEmpty,"An empty source produces no invented zero cell.");
  void Refused(SchedulePivotSpec bad){try{_ =new SchedulePivot(bad,["side","month"],["quantity","presentValue","rowCount"]);}catch(MarketDataException e)when(e.Code=="schedule_pivot"){return;}throw new Exception("An unsupported or ambiguous pivot must be refused.");}
  Refused(spec with{Convention="unknown"});Refused(spec with{GroupBy=["side","side"]});Refused(spec with{GroupBy=["price"]});Refused(spec with{Measures=["price"]});Refused(spec with{Measures=[]});
  var counted=new SchedulePivot(spec,["side","month"],["quantity","presentValue","rowCount"]);counted.Add(Row("a","2041-01","6","3") with{Rows=744});
  Require(counted.Finish().Rows==744&&counted.Finish().Groups.Single().Values["quantity"].Value=="6","Pre-totalled native periods retain their row count without multiplying their totals again.");
  var bounded=new SchedulePivot(spec,["side","month"],["quantity","presentValue","rowCount"]);
  try{bounded.Add(Row("a","2041-01","1","1") with{Rows=SchedulePivot.MaximumRows+1});throw new Exception("Oversized pivots must be refused.");}catch(MarketDataException e)when(e.Code=="schedule_pivot_limit"){}
  using var cancelled=new CancellationTokenSource();cancelled.Cancel();
  try{bounded.Add(Row("a","2041-01","1","1"),cancelled.Token);throw new Exception("Pivot cancellation must stop work.");}catch(OperationCanceledException){}
  Console.WriteLine("PASS schedule pivot: exact full-source sums, separate identities, unit revisions and components, explicit missing values and validated axes/measures");
 }
}
