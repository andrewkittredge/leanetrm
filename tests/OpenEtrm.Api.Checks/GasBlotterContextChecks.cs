using System.Collections.Immutable;
using OpenEtrm.Api;
using OpenEtrm.Shared.Temporal;

internal static class GasBlotterContextChecks
{
 internal static void Run()
 {
  var catalog=Guid.NewGuid();var day=new DateOnly(2040,1,10);
  var at=DateTimeOffset.Parse("2040-01-10T17:00:00Z");
  var cut=new CalendarReadCut(catalog,at,3,"123456",1);var context=cut.On(day);
  var frame=new InputFrame(Guid.NewGuid(),"Synthetic gas read",at,day,[],ImmutableDictionary<string,ImmutableArray<Guid>>.Empty,context.ContextId);
  GasCompositionStore.RequireBlotterContext(catalog,frame,context);
  void Refuse(ScheduleContext changed,InputFrame? changedFrame=null)
  {
   try{GasCompositionStore.RequireBlotterContext(catalog,changedFrame??frame,changed);}
   catch(TemporalException error)when(error.Code=="temporal_context"){return;}
   throw new Exception("Gas preparation accepted a different or incomplete pinned read.");
  }
  Refuse(context with{KnownAt=at.AddHours(1).ToString("O")});
  Refuse(context with{EffectiveOn="2040-01-11"});
  Refuse(context with{KnownThrough=4});
  Refuse(context with{ReadCut=null});
  Refuse(context with{ReadCut=cut with{Catalog=Guid.NewGuid()}});
  Refuse(context with{KnownAt=null});
  Refuse(context with{ContextId=Guid.NewGuid()});
  Refuse(context,frame with{ContextId=Guid.NewGuid()});
  Refuse(context,frame with{BusinessDate=day.AddDays(1)});
  Console.WriteLine("PASS gas preparation context: exact certified coordinates; altered cutoff, prefix, day, correlation and missing cut refuse");
 }
}
