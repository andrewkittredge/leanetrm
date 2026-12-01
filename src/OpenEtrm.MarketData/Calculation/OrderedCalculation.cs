using System.Collections.Immutable;
using System.Runtime.ExceptionServices;

namespace OpenEtrm.MarketData.Calculation;

// Independent CPU work returns in input order; the caller owns all inputs and admission.
internal static class OrderedCalculation
{
    internal const int MaximumConcurrency = 4;
    internal static ImmutableArray<T> Run<T>(int count, int concurrency, Func<int, T> calculate, CancellationToken cancellation)
    {
        if (count < 0 || concurrency is < 1 or > MaximumConcurrency) throw new ArgumentOutOfRangeException(nameof(concurrency));
        cancellation.ThrowIfCancellationRequested();
        var result = new T[count];
        if (concurrency == 1 || count < 2)
        {
            for (var index = 0; index < count; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                result[index] = calculate(index);
            }
        }
        else
        {
            var failures = new ExceptionDispatchInfo?[count];
            // Parallel.For joins every worker, including on cancellation. Errors
            // retain input order rather than whichever worker finishes first.
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = cancellation }, index =>
            {
                try { result[index] = calculate(index); }
                catch (Exception error) { failures[index] = ExceptionDispatchInfo.Capture(error); }
            });
            cancellation.ThrowIfCancellationRequested();
            foreach (var failure in failures) failure?.Throw();
        }
        cancellation.ThrowIfCancellationRequested();
        return [.. result];
    }
}
