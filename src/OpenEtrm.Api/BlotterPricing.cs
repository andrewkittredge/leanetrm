using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace OpenEtrm.Api;

// Preparation uses the admitted connection on the enumerating thread. A prepared
// calculation owns its mutable pricing state and must not read the database.
internal static class BlotterPricing
{
    internal static int Workers => Math.Min(2, Environment.ProcessorCount);

    // Repeated bindings share one exact unit evaluation. The first worker supplies
    // its live cancellation token: an iterator's linked token can be disposed as
    // soon as preparation finishes, before its last calculation has completed.
    internal sealed class Once<T>(Func<CancellationToken, T> calculate)
    {
        private readonly object gate = new();
        private Func<CancellationToken, T>? prepare = calculate;
        private Lazy<T>? result;
        internal T Value(CancellationToken ct)
        {
            Lazy<T> selected;
            lock (gate)
            {
                if (result is null)
                {
                    var work = prepare!; prepare = null;
                    result = new(() => work(ct));
                }
                selected = result;
            }
            ct.ThrowIfCancellationRequested();
            return selected.Value;
        }
    }

    internal static async IAsyncEnumerable<T> Run<T>(IAsyncEnumerable<Func<CancellationToken, T>> prepared,
        [EnumeratorCancellation] CancellationToken ct, int? workers = null)
    {
        var degree = workers ?? Workers;
        if (degree is < 1 or > 2) throw new ArgumentOutOfRangeException(nameof(workers));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var source = prepared.GetAsyncEnumerator(stop.Token);
        var pending = new Queue<Task<Outcome<T>>>(); var ended = false;
        try
        {
            while (!ended || pending.Count != 0)
            {
                // No preparation is pending when a result is yielded. The stream
                // can use the same connection for its authority check and flush.
                while (!ended && pending.Count < degree)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if (!await source.MoveNextAsync()) { ended = true; break; }
                        var calculate = source.Current;
                        pending.Enqueue(Task.Run(() => Outcome<T>.Calculate(calculate, stop.Token), CancellationToken.None));
                    }
                    catch (Exception error)
                    {
                        // Earlier calculations still determine the first failure.
                        pending.Enqueue(Task.FromResult(new Outcome<T>(default!, ExceptionDispatchInfo.Capture(error)))); ended = true;
                    }
                }
                if (pending.Count == 0) break;
                var result = await pending.Peek(); _ = pending.Dequeue();
                ct.ThrowIfCancellationRequested(); result.Error?.Throw();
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

    private sealed record Outcome<T>(T Value, ExceptionDispatchInfo? Error)
    {
        internal static Outcome<T> Calculate(Func<CancellationToken, T> calculate, CancellationToken ct)
        {
            try { ct.ThrowIfCancellationRequested(); var value = calculate(ct); ct.ThrowIfCancellationRequested(); return new(value, null); }
            catch (Exception error) { return new(default!, ExceptionDispatchInfo.Capture(error)); }
        }
    }
}
