using System.Text.Json;
using OpenEtrm.Api;
using OpenEtrm.MarketData;

internal static class PnlKnowledgeChecks
{
    internal static void Run()
    {
        const string first="2026-11-20T18:00:00Z",last="2026-11-23T18:00:00Z";
        TradingPnlRequest Request(string? shared,PnlKnowledgeSelection? knowledge)=>
            new(null!,null!,[],[],null,"","","",shared,null!,null){Knowledge=knowledge};
        static void Reject(Action action)
        {try{action();}catch(MarketDataException e)when(e.Code=="pnl_knowledge"){return;}throw new Exception("Expected explicit P&L knowledge refusal.");}
        var original=PnlKnowledge.Resolve(Request(null,new(PnlKnowledge.Original,first,last)));
        if(original.Opening!=DateTimeOffset.Parse(first)||original.Closing!=DateTimeOffset.Parse(last)||original.Mode!=PnlKnowledge.Original)
            throw new Exception("Original endpoints lost their independent knowledge cutoffs.");
        var restated=PnlKnowledge.Resolve(Request(null,new(PnlKnowledge.Restated,last,last)));
        if(restated.Opening!=original.Closing||restated.Closing!=original.Closing)
            throw new Exception("Restatement must apply the explicitly selected later cutoff to both endpoints.");
        if(PnlKnowledge.Resolve(Request(last,null))!=restated)
            throw new Exception("The retained shared-cutoff request must keep its existing restatement meaning.");
        foreach(var request in new[]{Request(null,null),Request(last,new(PnlKnowledge.Original,first,last)),
            Request(null,new(PnlKnowledge.Original,last,first)),Request(null,new(PnlKnowledge.Restated,first,last)),
            Request(null,new("latest",first,last)),Request(null,new(PnlKnowledge.Original,"",last)),
            Request(null,new(PnlKnowledge.Original,"2026-11-20",last)),Request(null,new(PnlKnowledge.Original,null!,last))})
            Reject(()=>PnlKnowledge.Resolve(request));
        var saved=JsonSerializer.Serialize(Request(null,new(PnlKnowledge.Original,first,last)),RiskJobs.Json);
        if(PnlKnowledge.Resolve(JsonSerializer.Deserialize<TradingPnlRequest>(saved,RiskJobs.Json)!)!=original)
            throw new Exception("Saved request lost its endpoint knowledge selection.");
        Console.WriteLine("PASS P&L knowledge: independent original endpoints, explicit common-cutoff restatement, retained request compatibility and ambiguous/decreasing selections refused.");
    }
}
