using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace OpenEtrm.Api;

// Preparation uses the admitted connection on the enumerating thread. A prepared
// calculation owns its mutable pricing state and must not read the database.
internal static class BlotterPricing
{
    internal static int Workers=>Math.Min(2,Environment.ProcessorCount);

    // One drainer runs during foreground preparation. The second starts only
    // when that work finishes: no idle peer blocks a ThreadPool worker needed
    // by the admitted connection's asynchronous reads.
    internal sealed class CalibrationWorkers:IDisposable
    {
        private readonly object gate=new();
        private bool expanded,used,closed,joined;
        private Action? expand;
        internal TResult[] Select<T,TResult>(T[] inputs,Func<T,TResult> calculate,CancellationToken ct)
        {
            var next=-1;var outcomes=new Outcome<TResult>[inputs.Length];Task? peer=null;
            void Drain()
            {
                for(var index=Interlocked.Increment(ref next);index<inputs.Length;index=Interlocked.Increment(ref next))
                    outcomes[index]=Outcome<TResult>.Calculate(token=>{token.ThrowIfCancellationRequested();return calculate(inputs[index]);},ct);
            }
            lock(gate)
            {
                if(used||closed)throw new InvalidOperationException("A calibration allocation has one owner.");
                used=true;expand=()=>peer=Task.Run(Drain,CancellationToken.None);
                if(expanded){expand();expand=null;}
            }
            try{Drain();}
            finally
            {
                // Expansion and closing share one boundary. A completion can
                // never miss a peer launched concurrently by FinishOverlap.
                Task? remaining;
                lock(gate){closed=true;expand=null;remaining=peer;}
                try{remaining?.GetAwaiter().GetResult();}
                finally{lock(gate)joined=true;}
            }
            var result=new TResult[inputs.Length];
            for(var index=0;index<result.Length;index++){outcomes[index].Error?.Throw();result[index]=outcomes[index].Value;}
            ct.ThrowIfCancellationRequested();return result;
        }
        internal void FinishOverlap()
        {
            lock(gate){if(closed)return;expanded=true;expand?.Invoke();expand=null;}
        }
        public void Dispose()
        {
            lock(gate)
            {
                if(used&&!joined)throw new InvalidOperationException("Join calibration before disposing its allocation.");
                closed=true;expand=null;
            }
        }
    }

    // One already-admitted, connection-free calculation. Its owner keeps this
    // alive through publication and joins it even when another product fails.
    internal sealed class Background<T>:IAsyncDisposable
    {
        private readonly CancellationTokenSource stop;
        private readonly Task<Outcome<T>> outcome;
        internal Background(Func<CancellationToken,T> calculate,CancellationToken ct)
        {
            stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
            outcome=Task.Run(()=>Outcome<T>.Calculate(calculate,stop.Token),CancellationToken.None);
        }
        internal bool Running=>!outcome.IsCompleted;
        internal async Task<T> Value(CancellationToken ct)
        {
            var result=await outcome;
            ct.ThrowIfCancellationRequested();result.Error?.Throw();return result.Value;
        }
        public async ValueTask DisposeAsync()
        {
            stop.Cancel();
            // Outcome retains failure until Value asks for it. Cleanup must not
            // replace an earlier publication, authority or product failure.
            await outcome;stop.Dispose();
        }
    }

    // Repeated bindings share one exact unit evaluation. The first worker supplies
    // its live cancellation token: an iterator's linked token can be disposed as
    // soon as preparation finishes, before its last calculation has completed.
    internal sealed class Once<T>(Func<CancellationToken,T> calculate)
    {
        private readonly object gate=new();
        private Func<CancellationToken,T>? prepare=calculate;
        private Lazy<T>? result;
        internal T Value(CancellationToken ct)
        {
            Lazy<T> selected;
            lock(gate)
            {
                if(result is null)
                {
                    var work=prepare!;prepare=null;
                    result=new(()=>work(ct));
                }
                selected=result;
            }
            ct.ThrowIfCancellationRequested();
            return selected.Value;
        }
    }

    internal static async IAsyncEnumerable<T> Run<T>(IAsyncEnumerable<Func<CancellationToken,T>> prepared,
        [EnumeratorCancellation]CancellationToken ct,int? workers=null)
    {
        var degree=workers??Workers;
        if(degree is <1 or >2)throw new ArgumentOutOfRangeException(nameof(workers));
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var source=prepared.GetAsyncEnumerator(stop.Token);
        var pending=new Queue<Task<Outcome<T>>>();var ended=false;
        try
        {
            while(!ended||pending.Count!=0)
            {
                // No preparation is pending when a result is yielded. The stream
                // can use the same connection for its authority check and flush.
                while(!ended&&pending.Count<degree)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if(!await source.MoveNextAsync()){ended=true;break;}
                        var calculate=source.Current;
                        pending.Enqueue(Task.Run(()=>Outcome<T>.Calculate(calculate,stop.Token),CancellationToken.None));
                    }
                    catch(Exception error)
                    {
                        // Earlier calculations still determine the first failure.
                        pending.Enqueue(Task.FromResult(new Outcome<T>(default!,ExceptionDispatchInfo.Capture(error))));ended=true;
                    }
                }
                if(pending.Count==0)break;
                var result=await pending.Peek();_ = pending.Dequeue();
                ct.ThrowIfCancellationRequested();result.Error?.Throw();
                yield return result.Value;
            }
        }
        finally
        {
            stop.Cancel();
            // A failed publication or abandoned enumerator must not leave work
            // running after the admitted read and its evidence collector close.
            await Task.WhenAll(pending);
        }
    }

    private sealed record Outcome<T>(T Value,ExceptionDispatchInfo? Error)
    {
        internal static Outcome<T> Calculate(Func<CancellationToken,T> calculate,CancellationToken ct)
        {
            try{ct.ThrowIfCancellationRequested();var value=calculate(ct);ct.ThrowIfCancellationRequested();return new(value,null);}
            catch(Exception error){return new(default!,ExceptionDispatchInfo.Capture(error));}
        }
    }
}
