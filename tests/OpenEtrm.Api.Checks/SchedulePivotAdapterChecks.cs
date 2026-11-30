using System.Collections.Immutable;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Trading;

internal static class SchedulePivotAdapterChecks
{
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 internal static void Run()
 {
  var rev=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());ReferenceKey R(string code)=>new(rev,code);
  var at=DateTimeOffset.Parse("2041-01-01T00:00:00Z");var trade=Guid.NewGuid();var binding=Guid.NewGuid();
  PhysicalDeliveryRow Row(string key,string direction,ImmutableArray<PhysicalDeliveryHead> heads)=>new(key,"Synthetic Side","2041-01-01",at,at.AddDays(1),direction,R("point"),"Synthetic point",R("energy"),"MWh","3","4","scheduled","provisional",heads,ImmutableDictionary<string,string>.Empty,new(0,Guid.NewGuid(),Guid.NewGuid(),"program","root",0,0,0,null));
  var view=new PhysicalDeliveryView("physical_delivery_view_v1",trade,binding,1,"Day","operational_projection_v1",[new("allocated","Allocated")],[],[],
   [Row("a","Receive",[new(Guid.NewGuid(),"allocated","final","2","Synthetic")]),Row("b","Receive",[]),Row("c","Deliver",[new(Guid.NewGuid(),"allocated","withdrawn","9","Synthetic")])]);
  var spec=new SchedulePivotSpec(SchedulePivot.Convention,["month"],["contractual","selected","allocated","rowCount"]);
  var physical=PhysicalSchedulePivot.Read(view,spec,default);
  Check(physical.Rows==3&&physical.Groups.Length==2,"Opposite directions retain separate volume groups.");
  Check(physical.Groups[0].Values["contractual"].Value=="6"&&physical.Groups[0].Values["selected"].Value=="8"&&physical.Groups[0].Values["allocated"].Value is null,"Missing stage records never produce a partial allocated total.");
  Check(physical.Groups[1].Values["allocated"].Reason=="withdrawn","Withdrawn evidence never contributes an old value.");
  var outlook=new SchedulePivot(new(SchedulePivot.Convention,["month"],["contracted","scheduled","rowCount"]),GasOutlookPivot.Dimensions,GasOutlookPivot.Measures);
  var path=new GasOutlookPath(rev.CatalogId,rev.RevisionId,"pipeline","zone","point","product","energy","MWh","receive");
  GasOutlookPivot.Add(outlook,new(path,new(2041,1,1),trade,1,"Side","1","3",null,null,new("provisional","2"),null),binding,"Synthetic trade",default);
  GasOutlookPivot.Add(outlook,new(path,new(2041,1,2),trade,1,"Side","2","3",null,null,null,null),binding,"Synthetic trade",default);
  var group=outlook.Finish().Groups.Single();Check(group.Values["contracted"].Value=="1"&&group.Values["scheduled"].Value is null,"Pipeline pivots use exact native fractions and preserve stage gaps.");
  Console.WriteLine("PASS physical pivot adapters: exact direction partitions, selected vs contractual quantities, missing and withdrawn stages, fractional gas-day totals");
 }
}
