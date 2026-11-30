using System.Runtime.CompilerServices;
using OpenEtrm.Api;

static class BlotterPricingChecks
{
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static async IAsyncEnumerable<Func<CancellationToken,int>> Prepared(IEnumerable<Func<CancellationToken,int>> work,
        Action? before=null,[EnumeratorCancellation]CancellationToken ct=default)
    {
        foreach(var calculate in work){ct.ThrowIfCancellationRequested();before?.Invoke();await Task.Yield();yield return calculate;}
    }
    static async Task<int[]> Collect(IAsyncEnumerable<int> values)
    {var result=new List<int>();await foreach(var value in values)result.Add(value);return result.ToArray();}

    internal static async Task Run()
    {
        using var second=new ManualResetEventSlim();using var both=new CountdownEvent(2);
        var active=0;var prepared=0;
        var values=await Collect(BlotterPricing.Run(Prepared([
            ct=>{Interlocked.Increment(ref active);try{both.Signal();Require(both.Wait(TimeSpan.FromSeconds(3),ct),"independent pricing must overlap");Require(second.Wait(TimeSpan.FromSeconds(3),ct),"later pricing may finish first");return 10;}finally{Interlocked.Decrement(ref active);}},
            ct=>{Interlocked.Increment(ref active);try{both.Signal();Require(both.Wait(TimeSpan.FromSeconds(3),ct),"independent pricing must overlap");second.Set();return 20;}finally{Interlocked.Decrement(ref active);}},
            _=>30],()=>prepared++),CancellationToken.None,2));
        Require(values.SequenceEqual([10,20,30])&&active==0&&prepared==3,"pricing preserves input order with two workers");
        await BoundsAndDisposal();
        await OrderedFailure();
        await Cancellation();
        await SharedUnitCancellation();
        Require((await Collect(BlotterPricing.Run(Prepared([_=>1,_=>2]),CancellationToken.None,1))).SequenceEqual([1,2]),"one worker preserves the serial result");
        Console.WriteLine("PASS bounded Blotter pricing: overlap, ordering, preparation bound, failure and joined cancellation");
    }

    static async Task BoundsAndDisposal()
    {
        var prepared=0;var active=0;using var started=new ManualResetEventSlim();
        await using(var read=BlotterPricing.Run(Prepared([
            _=>{Require(started.Wait(TimeSpan.FromSeconds(3)),"second work starts");return 1;},
            ct=>{Interlocked.Increment(ref active);try{started.Set();ct.WaitHandle.WaitOne();ct.ThrowIfCancellationRequested();return 2;}finally{Interlocked.Decrement(ref active);}},
            _=>3],()=>prepared++),CancellationToken.None,2).GetAsyncEnumerator())
        {
            Require(await read.MoveNextAsync()&&read.Current==1,"first result arrives");
            Require(prepared==2&&active==1,"at most two prepared calculations are retained before publication");
        }
        Require(active==0&&prepared==2,"disposing after one result joins the other worker and does not prepare more");
    }
    static async Task OrderedFailure()
    {
        var first=new InvalidOperationException("first calculation");var later=new InvalidOperationException("later preparation");
        async IAsyncEnumerable<Func<CancellationToken,int>> Work()
        {yield return _=>throw first;await Task.Yield();throw later;}
        try{await Collect(BlotterPricing.Run(Work(),CancellationToken.None,2));throw new Exception("missing failure");}
        catch(InvalidOperationException error){Require(ReferenceEquals(error,first),"a later preparation refusal must not replace the first calculation failure");}
    }
    static async Task Cancellation()
    {
        using var abort=new CancellationTokenSource();var active=0;using var started=new CountdownEvent(2);
        int Calculate(CancellationToken ct){Interlocked.Increment(ref active);try{started.Signal();ct.WaitHandle.WaitOne();ct.ThrowIfCancellationRequested();return 1;}finally{Interlocked.Decrement(ref active);}}
        var read=Collect(BlotterPricing.Run(Prepared([Calculate,Calculate]),abort.Token,2));
        Require(await Task.Run(()=>started.Wait(TimeSpan.FromSeconds(3))),"both calculations started before cancellation");
        abort.Cancel();
        try{await read;throw new Exception("cancellation published a result");}catch(OperationCanceledException){}
        Require(active==0,"cancellation joins every calculation");
    }
    static async Task SharedUnitCancellation()
    {
        var calls=0;
        var unit=new BlotterPricing.Once<int>(_=>{Interlocked.Increment(ref calls);return 17;});
        var values=await Collect(BlotterPricing.Run(Prepared([unit.Value,unit.Value]),CancellationToken.None,2));
        Require(values.SequenceEqual([17,17])&&calls==1,"repeated exact units calculate once");
        using var abort=new CancellationTokenSource();using var preparedToken=new CancellationTokenSource();
        var finished=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var active=0;
        var waiting=new BlotterPricing.Once<int>(ct=>
        {
            Interlocked.Increment(ref active);started.SetResult();
            try{ct.WaitHandle.WaitOne();ct.ThrowIfCancellationRequested();return 0;}
            finally{Interlocked.Decrement(ref active);}
        });
        async IAsyncEnumerable<Func<CancellationToken,int>> Work([EnumeratorCancellation]CancellationToken ct=default)
        {
            ct.ThrowIfCancellationRequested();yield return waiting.Value;
            await Task.Yield();finished.SetResult();
        }
        var read=Collect(BlotterPricing.Run(Work(preparedToken.Token),abort.Token,2));
        await Task.WhenAll(finished.Task,started.Task).WaitAsync(TimeSpan.FromSeconds(3));
        // Preparation has exhausted and disposed its combined iterator token.
        abort.Cancel();
        try{await read.WaitAsync(TimeSpan.FromSeconds(3));throw new Exception("a cancelled shared unit published");}
        catch(OperationCanceledException){}
        Require(active==0,"a shared unit uses the worker token after preparation exhausts");
    }
}
