using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using OpenEtrm.Api;

static class CrudeIndexedCommandChecks
{
    public static void Run()
    {
        var id=Guid.NewGuid();var certificate=new ScheduleContext("2021-02-01",1,"2026-11-01T12:00:00Z",Guid.NewGuid());
        var body=JsonSerializer.SerializeToElement(new{context=new{convention=OperationalBusinessContext.Convention,effectiveOn="2021-02-01",knowledgeMode="current",retained=(object?)null},
            tradeId=Guid.NewGuid(),expectedRevision=1,expectedVersion=6,operationId=id,businessKey="Synthetic bank transfer",profile="crude_indexed_receipt_cash_v1",
            effectiveAt="2021-02-01T15:00:00Z",evidence="Synthetic payment evidence",amount="-16000",allocations=new[]{new{determinationId=Guid.NewGuid(),amount="-15000"},new{determinationId=Guid.NewGuid(),amount="-1000"}},previewHash=new string('a',64)});
        var typed=body.Deserialize<CrudeIndexedPaymentCommand>(JsonSerializerOptions.Web)!;
        if(!JsonElement.DeepEquals(typed.Payload(),body))throw new Exception("Typed payment changed retained request bytes or exact allocation text.");
        foreach(var field in new[]{"amount","operationId","context"})
        {
            var invalid=JsonNode.Parse(body.GetRawText())!.AsObject();invalid.Remove(field);
            try{invalid.Deserialize<CrudeIndexedPaymentCommand>(JsonSerializerOptions.Web);throw new Exception("Missing required payment field admitted.");}catch(JsonException){}
        }
        var unknown=JsonNode.Parse(body.GetRawText())!.AsObject();unknown["allocations"]![0]!["currency"]="inferred";
        try{unknown.Deserialize<CrudeIndexedPaymentCommand>(JsonSerializerOptions.Web);throw new Exception("Unknown allocation policy admitted.");}catch(JsonException){}
        unknown=JsonNode.Parse(body.GetRawText())!.AsObject();unknown["netOpposingCredits"]=true;
        try{unknown.Deserialize<CrudeIndexedPaymentCommand>(JsonSerializerOptions.Web);throw new Exception("Unknown financial policy silently discarded.");}catch(JsonException){}
        var schema=AssistantOperations.Schema(typeof(CrudeIndexedCommandChecks).GetMethod(nameof(Handler))!);
        if(schema["body"]?["properties"]?["allocations"]?["items"]?["properties"]?["amount"]?["type"]?.GetValue<string>()!="string")
            throw new Exception("Assistant allocation schema must expose exact decimal text and typed targets.");
        foreach(var kind in new[]{"receipt","determination","document","payment","credit_application","fee_invoice","fee_payment"})
        {
            var preview=AssistantOperations.RequireRead("crude.indexed."+kind+".preview_v1");
            if(preview.CurrentOnly||!preview.NeedsFinancialContext)throw new Exception("Indexed preview must use the exact question cutoff.");
            var command=AssistantOperations.Find("crude.indexed."+kind+"_v1");
            if(command is not{RequiresApproval:true,CurrentOnly:true}||!command.NeedsFinancialContext)throw new Exception("Indexed cash writes require ordinary approval and explicit context.");
        }
        var request=new AssistantOperationInput(JsonNode.Parse(body.GetRawText()),new JsonObject());
        var payment=AssistantOperations.Find("crude.indexed.payment_v1")!;
        AssistantWorkspace.RequireFacilityContext(payment,request,certificate,true);
        request.Body!["context"]!["effectiveOn"]="2021-02-02";
        try{AssistantWorkspace.RequireFacilityContext(payment,request,certificate,true);throw new Exception("Cash proposal changed the question's business day.");}catch(ToolRefusal e)when(e.Code=="operation_context_mismatch"){}
        var workspace=new AssistantWorkspace(null!,"api","/api",null!,()=>[],new HttpContextAccessor());
        var recorded=JsonSerializer.SerializeToElement(new{input=new{operation=payment.Id,inputJson=JsonSerializer.Serialize(new{body,parameters=new{}})},context=new{mode="current"}});
        var review=workspace.Review(recorded,Guid.NewGuid(),1);
        if(review["body"]?["operationId"]?.GetValue<string>()!=id.ToString()||review["body"]?["previewHash"]?.GetValue<string>()!=new string('a',64))
            throw new Exception("Approval must retain the payment identity covered by the reviewed preview.");
        Console.WriteLine("PASS indexed assistant contracts: typed exact allocations, closed fields, pinned operating context and reviewed command identity");
    }
    public static void Handler(HttpContext _,ReviewedCashRequest<CrudeIndexedPaymentCommand> body){}
}
