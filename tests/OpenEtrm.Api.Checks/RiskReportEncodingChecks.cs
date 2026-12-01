using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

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
        catch(MarketDataException e)when(e.Code=="risk_result_limit"){}
        VerifyCompactDiscountEvidence();
        Console.WriteLine("PASS risk report encoding: exact inline compatibility, >30 MB reconstruction, ordered bounded chunks, independent digests, compact discount evidence and cancellation");
    }

    private static void VerifyCompactDiscountEvidence()
    {
        var catalog=Guid.NewGuid();var defRev=new DefinitionRevision(catalog,Guid.NewGuid());
        var refRev=new ReferenceRevision(catalog,Guid.NewGuid());
        var currency=new ReferenceKey(refRev,"synthetic_usd");var source=new ReferenceKey(refRev,"synthetic_src");
        var at=new DateTimeOffset(2026,6,1,16,0,0,TimeSpan.Zero);
        var selections=Enumerable.Range(0,250).Select(i=>{
            var series=new SeriesKey(defRev,Guid.NewGuid());
            return new SelectedObservation(new(series,InputUse.Variable),
                new(new(catalog,Guid.NewGuid()),series,source,ObservationRole.TraderMark,PublicationState.Final,at,ExactDecimal.Parse($"{40+i}.25")));
        }).ToImmutableArray();
        var snapshot=new MarketSnapshot(Guid.NewGuid(),defRev,at,at,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,selections);
        var instrument=Guid.NewGuid();var side=Guid.NewGuid();
        var payments=Enumerable.Range(0,20).Select(i=>{
            var payDate=new DateOnly(2026,6,10).AddDays(i);
            var key=new SidePaymentKey(side,i,new DateTimeOffset(payDate.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero),currency);
            return new PortfolioDiscountEvidence(instrument,key,PaymentDiscount.Resolve(false,currency,payDate,snapshot,null));
        }).ToImmutableArray();
        var rawBytes=JsonSerializer.SerializeToUtf8Bytes(payments,RiskJobs.Json).Length;
        var compact=DiscountEvidenceProjection.Create(payments,"risk_discount_evidence");
        var compactJson=JsonSerializer.SerializeToUtf8Bytes(compact,RiskJobs.Json);
        Require(compactJson.Length*10<rawBytes,$"Compact discount evidence ({compactJson.Length} B) must omit repeated MarketSnapshot selections ({rawBytes} B)");
        using var doc=JsonDocument.Parse(compactJson);
        Require(doc.RootElement.GetProperty("snapshots").GetArrayLength()==1,"Repeated snapshot must be emitted once");
        Require(doc.RootElement.GetProperty("payments").GetArrayLength()==20,"Every payment discount entry must be preserved");
        var firstInput=doc.RootElement.GetProperty("payments")[0].GetProperty("input");
        Require(firstInput.GetProperty("snapshotId").GetGuid()==snapshot.Id,"Payment discount must reference snapshotId");
        Require(!firstInput.TryGetProperty("snapshot",out _),"Payment discount must not embed full MarketSnapshot");

        var instant=payments.Select(p=>new PortfolioInstantDiscountEvidence(instrument,
            new SidePaymentFactor(p.Payment,ExactDecimal.Parse("1"),snapshot,DiscountFactorSource.Undiscounted))).ToImmutableArray();
        var rawInstantBytes=JsonSerializer.SerializeToUtf8Bytes(instant,RiskJobs.Json).Length;
        var compactInstant=DiscountEvidenceProjection.CreateInstant(instant,"risk_discount_evidence");
        var compactInstantJson=JsonSerializer.SerializeToUtf8Bytes(compactInstant,RiskJobs.Json);
        Require(compactInstantJson.Length*10<rawInstantBytes,$"Compact instant discount evidence ({compactInstantJson.Length} B) must omit repeated MarketSnapshot selections ({rawInstantBytes} B)");
        using var instantDoc=JsonDocument.Parse(compactInstantJson);
        Require(instantDoc.RootElement.GetProperty("snapshots").GetArrayLength()==1,"Instant discount snapshot must be emitted once");
        Require(instantDoc.RootElement.GetProperty("payments")[0].GetProperty("input").GetProperty("snapshotId").GetGuid()==snapshot.Id,"Instant payment must reference snapshotId");
        Require(!instantDoc.RootElement.GetProperty("payments")[0].GetProperty("input").TryGetProperty("snapshot",out _),"Instant payment must not embed full MarketSnapshot");

        var conflicting=snapshot with{Selections=selections.Take(1).ToImmutableArray()};
        try{DiscountEvidenceProjection.CreateInstant([instant[0],new(instrument,new SidePaymentFactor(payments[1].Payment,ExactDecimal.Parse("1"),conflicting,DiscountFactorSource.Undiscounted))],"risk_discount_evidence");
            throw new Exception("Conflicting snapshot identity was accepted");}
        catch(MarketDataException e)when(e.Code=="risk_discount_evidence"){}
    }
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
}
