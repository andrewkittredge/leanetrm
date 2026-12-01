using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;

internal static class RiskReportEncodingChecks
{
    internal static void Run()
    {
        var small=new JsonObject{["value"]="9007199254740993.125",["label"]="Synthetic δ / gas"};
        var inline=RiskReportEncoding.Serialize(small,(_,_)=>throw new Exception("Small report uploaded chunks"),CancellationToken.None);
        Require(inline.Artifact is null&&JsonNode.DeepEquals(JsonNode.Parse(inline.Inline!),small),"Small reports must retain exact inline behavior");
        var rows=new JsonArray();
        for(var i=0;i<40000;i++)rows.Add(new JsonObject{["index"]=i,["value"]="-9007199254740993.125",["evidence"]=new string('x',800)+"δ\n\""});
        var report=new JsonObject{["rows"]=rows};var chunks=new List<(RiskReportChunk Part,byte[] Bytes)>();
        var result=RiskReportEncoding.Serialize(report,(part,bytes)=>chunks.Add((part,bytes.ToArray())),CancellationToken.None);
        Require(result.Inline is null&&result.Artifact is {Bytes:>30_000_000},"Reports above 30 MB must publish complete chunk manifests");
        using var joined=new MemoryStream();
        for(var i=0;i<chunks.Count;i++)
        {
            var (part,bytes)=chunks[i];
            Require(part.Index==i&&part.Bytes==bytes.Length&&bytes.Length<=RiskReportEncoding.ChunkBytes,"Chunks must be ordered and bounded");
            Require(part.Sha256==Convert.ToHexStringLower(SHA256.HashData(bytes)),"Chunk digest must identify its exact bytes");
            joined.Write(bytes);
        }
        Require(joined.Length==result.Artifact!.Bytes&&JsonNode.DeepEquals(JsonNode.Parse(joined.ToArray()),report),"Reconstruction must preserve every exact value and UTF-8 boundary");
        var canonical=RiskReportEncoding.Protocol+"\n"+string.Concat(chunks.Select(c=>$"{c.Part.Index}:{c.Part.Bytes}:{c.Part.Sha256}\n"));
        Require(result.Artifact.Digest==Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))),"Manifest digest must bind the complete ordered chunk sequence");
        using var cancel=new CancellationTokenSource();
        try{RiskReportEncoding.Serialize(report,(_,_)=>cancel.Cancel(),cancel.Token);throw new Exception("Cancelled serialization completed");}
        catch(OperationCanceledException){}
        try{RiskReportEncoding.RequireSize(report,1024,CancellationToken.None);throw new Exception("Oversized evidence escaped its selected byte budget");}
        catch(OpenEtrm.MarketData.MarketDataException e)when(e.Code=="risk_result_limit"){}
        Console.WriteLine("PASS risk report encoding: exact inline compatibility, >30 MB reconstruction, ordered bounded chunks, independent digests and cancellation");
    }
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
}
