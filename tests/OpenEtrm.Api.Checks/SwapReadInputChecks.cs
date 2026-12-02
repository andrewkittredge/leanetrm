using Npgsql;
using System.Collections.Immutable;
using OpenEtrm.Api;
using OpenEtrm.MarketData;

static class SwapReadInputChecks
{
    internal static async Task Run()
    {
        static void Require(bool value,string message){if(!value)throw new Exception(message);}
        using var connection=new NpgsqlConnection();using var other=new NpgsqlConnection();
        var fixture=PreviewDataChecks.Fixture(1);
        var data=new PreviewData(fixture.Manifest,fixture.Definitions,fixture.References,[]);
        var sameContents=new PreviewData(fixture.Manifest,fixture.Definitions,fixture.References,[]);
        var at=DateTimeOffset.Parse("2040-01-10T17:00:00Z");
        var frame=new InputFrame(Guid.NewGuid(),"Synthetic swap read",at,DateOnly.FromDateTime(at.UtcDateTime),[],
            ImmutableDictionary<string,ImmutableArray<Guid>>.Empty,Guid.NewGuid());
        var currency=new ReferenceKey(data.ReferenceRevision,"test_currency_a");
        var inputs=new SwapReadInputs(connection);var reads=0;
        Task<OpenEtrm.Rates.CurrencyDiscountCurve?> Read(){reads++;return Task.FromResult<OpenEtrm.Rates.CurrencyDiscountCurve?>(null);}
        await inputs.Discount(connection,data,frame,currency,Read,CancellationToken.None);
        await inputs.Discount(connection,data,frame,currency,Read,CancellationToken.None);
        Require(reads==1,"an explicit absent currency default is read once in the same exact market/context");
        await inputs.Discount(connection,sameContents,frame,currency,Read,CancellationToken.None);
        await inputs.Discount(connection,data,frame with{ContextId=Guid.NewGuid()},currency,Read,CancellationToken.None);
        await inputs.Discount(connection,data,frame with{At=frame.At.AddSeconds(1)},currency,Read,CancellationToken.None);
        Require(reads==4,"another data object, financial context or valuation instant cannot share discount admission");
        try{await inputs.Discount(other,data,frame,currency,Read,CancellationToken.None);throw new Exception("another connection reused admission");}
        catch(OpenEtrm.Shared.Temporal.TemporalException){}
        using var stop=new CancellationTokenSource();
        var uncached=frame with{ContextId=Guid.NewGuid()};
        try{await inputs.Discount(connection,data,uncached,currency,()=>{stop.Cancel();return Read();},stop.Token);throw new Exception("cancelled admission cached");}
        catch(OperationCanceledException){}
        await inputs.Discount(connection,data,uncached,currency,Read,CancellationToken.None);
        Require(reads==6,"cancellation after a read cannot populate the cache");
        var contextReads=0;var expected=new ScheduleContext("2040-01-10",1);
        Task<ScheduleContext> Context(){contextReads++;return Task.FromResult(expected);}
        Require(await inputs.Context(connection,frame,Context,CancellationToken.None)==expected&&
            await inputs.Context(connection,frame,Context,CancellationToken.None)==expected&&contextReads==1,"one exact certified context is read once");
        await inputs.Context(connection,frame with{ContextId=Guid.NewGuid()},Context,CancellationToken.None);
        Require(contextReads==2,"another certified context is read independently");
        Console.WriteLine("PASS swap discount reuse: exact context/data/instant isolation, absent mapping and cancelled-read retry");
    }
}
