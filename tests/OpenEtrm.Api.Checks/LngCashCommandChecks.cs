using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
static class LngCashCommandChecks
{
    public static void Run()
    {
        var lng=JsonSerializer.SerializeToNode(new{context=new FacilityQuantityContext("2021-01-16","current",null,OperationalBusinessContext.Convention),
            tradeId=Guid.NewGuid(),expectedRevision=1,expectedVersion=4,operationId=Guid.NewGuid(),businessKey="Synthetic bank transfer",profile="fixed_certified_cargo_cash_v1",
            effectiveAt="2021-01-16T15:00:00Z",evidence="Synthetic evidence",slot=1,amount="-1000",allocations=new[]{new{determinationId=Guid.NewGuid(),amount="-1000"}}},JsonSerializerOptions.Web)!;
        _=lng.Deserialize<LngCashPaymentCommand>(JsonSerializerOptions.Web);
        foreach(var kind in new[]{"certificate","determination","document","payment","credit_application"})
        {
            var command=AssistantOperations.Find("lng.cash."+kind+"_v1");
            if(command is not{RequiresApproval:true,CurrentOnly:true}||!command.NeedsFinancialContext)throw new Exception("LNG cash writes need typed ordinary approval and operating context.");
            var preview=AssistantOperations.RequireRead("lng.cash."+kind+".preview_v1");
            if(preview.CurrentOnly||!preview.NeedsFinancialContext)throw new Exception("LNG previews must retain the exact question cutoff.");
        }
        var certificate=new ScheduleContext("2021-01-16",1,"2026-11-01T12:00:00Z",Guid.NewGuid());
        var payment=AssistantOperations.Find("lng.cash.payment_v1")!;
        var request=new AssistantOperationInput(lng,new JsonObject());
        AssistantWorkspace.RequireFacilityContext(payment,request,certificate,true);
        request.Body!["context"]!["effectiveOn"]="2021-01-17";
        try{AssistantWorkspace.RequireFacilityContext(payment,request,certificate,true);throw new Exception("LNG proposal changed the question date.");}catch(ToolRefusal e)when(e.Code=="operation_context_mismatch"){}
        var schema=AssistantOperations.Schema(typeof(LngCashCommandChecks).GetMethod(nameof(Handler))!);
        if(schema["body"]?["properties"]?["conversionCode"]?["nullable"]?.GetValue<bool>()!=true)
            throw new Exception("Direct-energy certificate discovery must admit an explicit null conversion code.");
        Console.WriteLine("PASS certified LNG assistant contracts: exact typed allocations, ordinary approval and pinned operating date");
    }
    public static void Handler(Microsoft.AspNetCore.Http.HttpContext _,ReviewedCashRequest<LngCertificateCommand> body){}
}
