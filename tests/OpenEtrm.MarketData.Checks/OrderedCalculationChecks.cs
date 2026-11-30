using OpenEtrm.MarketData.Calculation;

internal static class OrderedCalculationChecks
{
    internal static void Run()
    {
        using var entered = new CountdownEvent(2);
        var active = 0; var peak = 0; var arrivals = 0;
        var values = OrderedCalculation.Run(8, 2, index =>
        {
            var running = Interlocked.Increment(ref active);
            int prior;
            do { prior = Volatile.Read(ref peak); } while (running > prior && Interlocked.CompareExchange(ref peak, running, prior) != prior);
            try
            {
                if (Interlocked.Increment(ref arrivals) <= 2)
                {
                    entered.Signal();
                    if (!entered.Wait(TimeSpan.FromSeconds(3))) throw new Exception("Independent pricing work must overlap.");
                }
                return index * index;
            }
            finally { Interlocked.Decrement(ref active); }
        }, CancellationToken.None);
        if (peak != 2 || active != 0 || !values.SequenceEqual(Enumerable.Range(0, 8).Select(index => index * index)))
            throw new Exception("Bounded pricing must preserve input order and finish every worker.");
        Console.WriteLine("PASS ordered calculation: independent work overlaps within the cap and returns in input order");
        using var laterFailed = new ManualResetEventSlim();
        try
        {
            OrderedCalculation.Run<int>(2, 2, index =>
            {
                if (index == 1) { laterFailed.Set(); throw new InvalidOperationException("later"); }
                if (!laterFailed.Wait(TimeSpan.FromSeconds(3))) throw new Exception("The later work did not run concurrently.");
                throw new InvalidOperationException("first");
            }, CancellationToken.None);
            throw new Exception("Failed calculations must not return partial results.");
        }
        catch (InvalidOperationException error) when (error.Message == "first") { }
        Console.WriteLine("PASS ordered calculation: the first input error wins despite opposite completion order");
        using var cancellation = new CancellationTokenSource();
        using var working = new CountdownEvent(2);
        active = 0;
        var cancelled = Task.Run(() => OrderedCalculation.Run(8, 2, index =>
        {
            Interlocked.Increment(ref active);
            try
            {
                working.Signal();
                cancellation.Token.WaitHandle.WaitOne();
                cancellation.Token.ThrowIfCancellationRequested();
                return index;
            }
            finally { Interlocked.Decrement(ref active); }
        }, cancellation.Token));
        try
        {
            if (!working.Wait(TimeSpan.FromSeconds(3))) throw new Exception("Both bounded workers must begin.");
        }
        finally { cancellation.Cancel(); }
        try { cancelled.GetAwaiter().GetResult(); throw new Exception("Cancellation must refuse the calculation."); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        if (active != 0) throw new Exception("Cancellation returned while work was still running.");
        Console.WriteLine("PASS ordered calculation: cancellation joins active work and prevents a partial result");
    }
}
