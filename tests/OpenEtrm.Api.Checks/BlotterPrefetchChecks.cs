using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using OpenEtrm.Api;

static class BlotterPrefetchChecks
{
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private sealed class Product(Func<CancellationToken,Task> before):IBlotterProductRun
    {
        public int Positions=>1;
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation]CancellationToken ct)
        {await before(ct);yield return [];}
    }
    private sealed class Options(Func<CancellationToken,int> calculate):IBlotterCalibrationRun
    {
        private BlotterPricing.Background<int>? work;
        internal int Starts,Active;
        internal bool Joined;
        internal TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Positions=>2;
        public bool Calibrating=>work?.Running==true;
        public Task Prefetch(CancellationToken ct)
        {
            Starts++;
            work=new(cancellation=>
            {
                Interlocked.Increment(ref Active);Started.TrySetResult();
                try{return calculate(cancellation);}finally{Interlocked.Decrement(ref Active);}
            },ct);
            return Task.CompletedTask;
        }
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation]CancellationToken ct)
        {if(work is not null)_=await work.Value(ct);else _=calculate(ct);yield return [];}
        internal Task<int> Outcome(CancellationToken ct)=>work!.Value(ct);
        public async ValueTask DisposeAsync(){if(work is not null)await work.DisposeAsync();Joined=true;}
    }
    private static BlotterRun Run(IBlotterProductRun gas,IBlotterProductRun options)=>
        new(new("trades",[],[],[],[],null),[],null,null,null,[],_=>false,gas:gas,options:options);

    internal static async Task Check()
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct=deadline.Token;
        var optionFailure=new InvalidOperationException("option calibration");
        var gasFailure=new InvalidOperationException("gas calculation");
        var options=new Options(_=>throw optionFailure);
        var gas=new Product(async token=>
        {
            await options.Started.Task.WaitAsync(token);
            try{_=await options.Outcome(token);throw new Exception("missing option failure");}
            catch(InvalidOperationException error){Require(ReferenceEquals(error,optionFailure),"the option result has already failed");}
            throw gasFailure;
        });
        try{await foreach(var _ in Run(gas,options).Units(ct,true)){}throw new Exception("missing product failure");}
        catch(InvalidOperationException error){Require(ReferenceEquals(error,gasFailure),"the earlier product failure wins over a prefetched option failure");}
        Require(options.Starts==1&&options.Active==0&&options.Joined,"failure joins the prefetched job");

        options=new(ct=>{ct.WaitHandle.WaitOne();ct.ThrowIfCancellationRequested();return 1;});
        gas=new(async ct=>await options.Started.Task.WaitAsync(ct));
        var read=Run(gas,options).Units(ct,true).GetAsyncEnumerator();
        try
        {
            Require(await read.MoveNextAsync(),"a foreground unit arrives before the option result");
            Require(options.Active==1&&!options.Joined,"the calibration is still owned while the foreground unit is published");
        }
        finally{await read.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));}
        Require(options.Active==0&&options.Joined,"abandoning the actual product sequence joins calibration before returning");
        options=new(_=>7);gas=new(_=>Task.CompletedTask);
        await foreach(var _ in Run(gas,options).Units(ct,false)){}
        Require(options.Starts==0,"one-processor execution keeps option work at its original stage");
        var emptyView=new FuturesBlotterView("trades",[],[],[],[],null);
        var emptyReport=await BlotterRun.Empty(emptyView,[],_=>false).Collect(ct);
        var zeroProducts=await new BlotterRun(emptyView,[],null,null,null,[],_=>false,
            gas:new GasBlotter.GasRun(null!,null!,null!,[]),
            options:new FuturesOptionBlotter.OptionRun(null!,null!,null!,null!,[],ImmutableDictionary<Guid,CommissionLines.Line>.Empty)).Collect(ct);
        Require(System.Text.Json.JsonSerializer.Serialize(emptyReport.Blotter,TradingBlotter.Json)==
            System.Text.Json.JsonSerializer.Serialize(zeroProducts.Blotter,TradingBlotter.Json),
            "empty directory and zero-position product runs must produce identical blotter metadata");
        Console.WriteLine("PASS Blotter orchestration: product failure precedence, abandonment joining, serial execution and empty-run work parity");
    }
}
