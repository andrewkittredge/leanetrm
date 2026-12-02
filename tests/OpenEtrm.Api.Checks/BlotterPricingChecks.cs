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
        await PrefetchedCalculation();
        await CalibrationAllocation();
        await BlotterPrefetchChecks.Check();
        Require((await Collect(BlotterPricing.Run(Prepared([_=>1,_=>2]),CancellationToken.None,1))).SequenceEqual([1,2]),"one worker preserves the serial result");
        Console.WriteLine("PASS bounded Blotter pricing: overlap, ordering, preparation bound, failure and joined cancellation");
    }

    static async Task CalibrationAllocation()
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var workers=new BlotterPricing.CalibrationWorkers();
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release=new ManualResetEventSlim();var active=0;var peak=0;
        var selected=Task.Run(()=>workers.Select(new[]{1,2,3},number=>
        {
            var running=Interlocked.Increment(ref active);int seen;do{seen=Volatile.Read(ref peak);}while(running>seen&&Interlocked.CompareExchange(ref peak,running,seen)!=seen);
            try
            {
                if(number==1){started.SetResult();release.Wait(deadline.Token);}
                else second.TrySetResult();
                return number;
            }
            finally{Interlocked.Decrement(ref active);}
        },deadline.Token));
        try
        {
            await started.Task.WaitAsync(deadline.Token);
            Require(await Task.WhenAny(second.Task,Task.Delay(100,deadline.Token))!=second.Task,"only one calibration runs while foreground work owns the other CPU");
            workers.FinishOverlap();workers.FinishOverlap();
            await second.Task.WaitAsync(deadline.Token);
            Require(peak==2,"after foreground completion a second series finishes while the first remains busy");
        }
        finally{release.Set();}
        Require((await selected.WaitAsync(deadline.Token)).SequenceEqual([1,2,3])&&active==0,"calibration joins both drainers and retains input order");
        workers.FinishOverlap();Require(active==0,"late expansion after completion starts no calculation");

        using var early=new BlotterPricing.CalibrationWorkers();early.FinishOverlap();early.FinishOverlap();
        using var both=new CountdownEvent(2);
        Require((await Task.Run(()=>early.Select(new[]{1,2},number=>
        {both.Signal();Require(both.Wait(TimeSpan.FromSeconds(5),deadline.Token),"expansion before registration is retained");return number;},deadline.Token))).SequenceEqual([1,2]),"early expansion preserves order");

        using var cancelled=new BlotterPricing.CalibrationWorkers();using var abort=new CancellationTokenSource();
        started=new(TaskCreationOptions.RunContinuationsAsynchronously);var calls=0;
        selected=Task.Run(()=>cancelled.Select(new[]{1,2,3},number=>
        {Interlocked.Increment(ref calls);started.TrySetResult();abort.Token.WaitHandle.WaitOne();abort.Token.ThrowIfCancellationRequested();return number;},abort.Token));
        await started.Task.WaitAsync(deadline.Token);abort.Cancel();cancelled.FinishOverlap();
        try{await selected.WaitAsync(deadline.Token);throw new Exception("cancelled calibration returned");}
        catch(OperationCanceledException){}
        Require(calls==1,"cancellation and expansion join the owner without starting further series");
        Console.WriteLine("PASS calibration allocation: one worker during overlap, early/mid/late expansion, ordered results and joined cancellation");
    }

    static async Task PrefetchedCalculation()
    {
        var active=0;using var started=new ManualResetEventSlim();using var release=new ManualResetEventSlim();
        await using(var work=new BlotterPricing.Background<int>(ct=>
        {
            Interlocked.Increment(ref active);
            try{started.Set();Require(release.Wait(TimeSpan.FromSeconds(3),ct),"foreground work releases the calculation");return 71;}
            finally{Interlocked.Decrement(ref active);}
        },CancellationToken.None))
        {
            Require(await Task.Run(()=>started.Wait(TimeSpan.FromSeconds(3))),"prefetch starts before its value is requested");
            Require(work.Running&&active==1,"one owned calculation overlaps the foreground");
            release.Set();Require(await work.Value(CancellationToken.None)==71,"prefetch returns its exact value");
            Require(await work.Value(CancellationToken.None)==71&&!work.Running&&active==0,"awaiting again never recalculates");
        }
        var failure=new InvalidOperationException("deferred calculation");
        await using(var failed=new BlotterPricing.Background<int>(_=>throw failure,CancellationToken.None))
        {
            try{await failed.Value(CancellationToken.None);throw new Exception("missing failure");}
            catch(InvalidOperationException error){Require(ReferenceEquals(error,failure),"deferred failure preserves its original identity");}
        }
        started.Reset();
        await using(var abandoned=new BlotterPricing.Background<int>(ct=>
        {
            Interlocked.Increment(ref active);started.Set();
            try{ct.WaitHandle.WaitOne();ct.ThrowIfCancellationRequested();return 0;}
            finally{Interlocked.Decrement(ref active);}
        },CancellationToken.None))
            Require(await Task.Run(()=>started.Wait(TimeSpan.FromSeconds(3))),"abandoned prefetch starts");
        Require(active==0,"disposing joins cancellation before the admitted read closes");
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();var calls=0;
        await using(var work=new BlotterPricing.Background<int>(_=>{calls++;return 0;},cancelled.Token))
        {
            try{await work.Value(cancelled.Token);throw new Exception("cancelled work published");}catch(OperationCanceledException){}
        }
        Require(calls==0,"already cancelled prefetch does not calculate");
        // Cleanup of an unobserved failed calculation must not replace an earlier product/authority failure.
        await using(var failed=new BlotterPricing.Background<int>(_=>throw failure,CancellationToken.None)){}
        Console.WriteLine("PASS calibration prefetch: one calculation, deferred exact outcome, joined abandonment and cancellation");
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
