using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Power;

namespace OpenEtrm.MarketData.Trading;

public sealed record IntervalValuationRequest(PpaInstrument Instrument, DeliveryCoverage Coverage, ISideDiscounting Discounting);

// A prepared request may price independent instruments concurrently. Every
// instrument stays on one bounded worker, including all coverages and unit reuse.
public static class IntervalValuationBatch
{
    public static ImmutableArray<ValueMeasureSet> Measures(IntervalValuationInputs inputs, CurveBuild scenario,
        ImmutableArray<IntervalValuationRequest> requests, int concurrency, CancellationToken cancellation = default) =>
        Calculate(inputs, scenario, requests, concurrency, ValueMeasures.From, true, cancellation);

    public static ImmutableArray<InstrumentValuation> Value(IntervalValuationInputs inputs, CurveBuild scenario,
        ImmutableArray<IntervalValuationRequest> requests, int concurrency, CancellationToken cancellation = default) =>
        Calculate(inputs, scenario, requests, concurrency, static value => value, false, cancellation);

    private static ImmutableArray<T> Calculate<T>(IntervalValuationInputs inputs, CurveBuild scenario,
        ImmutableArray<IntervalValuationRequest> requests, int concurrency, Func<InstrumentValuation, T> project,
        bool releaseAfterInstrument, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (requests.IsDefault) throw new ArgumentException("Supply an explicit valuation scope.", nameof(requests));
        if (concurrency is < 1 or > OrderedCalculation.MaximumConcurrency) throw new ArgumentOutOfRangeException(nameof(concurrency));
        cancellation.ThrowIfCancellationRequested();
        IntervalValuationSession.RequireContext(inputs, scenario, null);
        var results = new T[requests.Length];
        var failures = new ExceptionDispatchInfo?[requests.Length];
        var discounts = new ISideDiscounting[requests.Length];
        var units = new Dictionary<(Guid, DeliveryCoverage), List<ImmutableArray<SidePaymentFactor>>>(); long rows = 0;
        var work = new Dictionary<Guid, long>();
        // Providers may record evidence. Resolve them sequentially, then give
        // workers only these immutable factors under their exact admitted keys.
        for (var index = 0; index < requests.Length; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                var request = requests[index];
                ArgumentNullException.ThrowIfNull(request);
                inputs.ValidateCoverage(request.Instrument, request.Coverage);
                var scope = inputs.Scope(request.Instrument, request.Coverage, cancellation);
                IntervalValuationSession.RequireWork(scope.Rows, scope.DetailRows);
                if (request.Discounting is null) throw PpaErrors.Error("ppa_context", "discounting", "Select explicit discount inputs.");
                var factors = scope.FutureKeys.IsEmpty ? ImmutableArray<SidePaymentFactor>.Empty : request.Discounting.Resolve(scope.FutureKeys, scenario.Snapshot);
                IntervalValuationSession.ValidateFactors(request.Instrument, scope.FutureKeys, factors, scenario.Snapshot);
                var byKey = factors.ToImmutableDictionary(factor => factor.Payment);
                factors = [.. scope.FutureKeys.Select(key => byKey[key])];
                var key = (request.Instrument.Id, request.Coverage);
                if (!units.TryGetValue(key, out var prior)) units.Add(key, prior = []);
                if (!prior.Any(retained => IntervalValuationSession.SameFactors(retained, factors)))
                {
                    rows = checked(rows + scope.Rows); IntervalValuationSession.RequireWork(rows, scope.DetailRows); prior.Add(factors);
                    work[request.Instrument.Id] = work.GetValueOrDefault(request.Instrument.Id) + scope.Rows;
                }
                discounts[index] = new FrozenDiscounting(scenario.Snapshot, scope.FutureKeys, factors);
            }
            catch (MarketDataException error) when (error.Code == "ppa_size") { throw; }
            catch (Exception error) { failures[index] = ExceptionDispatchInfo.Capture(error); }
        }
        var groups = requests.Select((request, index) => (request, index)).Where(item => failures[item.index] is null)
            .GroupBy(item => item.request.Instrument.Id).Select(group => group.ToArray()).ToArray();
        var workers = Math.Min(concurrency, groups.Length);
        var assignments = Enumerable.Range(0, workers).Select(_ => new List<int>()).ToArray();
        var loads = new long[workers];
        // Assign the largest admitted units first. Stable ties and whole-instrument
        // ownership preserve reuse while avoiding one long contract plus half of
        // the smaller contracts all landing on the same worker.
        foreach (var group in Enumerable.Range(0, groups.Length).OrderByDescending(index => work[groups[index][0].request.Instrument.Id]))
        {
            var worker = Array.IndexOf(loads, loads.Min()); assignments[worker].Add(group);
            loads[worker] += work[groups[group][0].request.Instrument.Id];
        }
        _ = OrderedCalculation.Run(workers, concurrency, worker =>
        {
            // Keep admitted price months reusable across instruments. Detached
            // measures let the worker discard completed unit graphs after all of
            // one instrument's repeats, without discarding its price resolver.
            var session = inputs.Session(scenario);
            foreach (var group in assignments[worker])
            {
                PriceGroup(group, session);
                if (releaseAfterInstrument) session.ReleaseUnitValues();
            }
            return true;
        }, cancellation);
        cancellation.ThrowIfCancellationRequested();
        // Original binding order, including interleaved instruments, selects the
        // failure. All workers have joined before any value or error is returned.
        foreach (var failure in failures) failure?.Throw();
        return [.. results];

        void PriceGroup(int group, IntervalValuationSession session)
        {
            var projected = new Dictionary<InstrumentValuation, T>(ReferenceEqualityComparer.Instance);
            foreach (var (request, index) in groups[group])
            {
                cancellation.ThrowIfCancellationRequested();
                try
                {
                    var value = session.Value(request.Instrument, request.Coverage, discounts[index], cancellation);
                    if (!projected.TryGetValue(value, out var result)) projected.Add(value, result = project(value));
                    results[index] = result;
                }
                catch (Exception error) { failures[index] = ExceptionDispatchInfo.Capture(error); }
            }
        }
    }
    private sealed class FrozenDiscounting(MarketSnapshot snapshot, ImmutableArray<SidePaymentKey> keys,
        ImmutableArray<SidePaymentFactor> factors) : ISideDiscounting
    {
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> requested, MarketSnapshot current)
        {
            if (!snapshot.HasSameInputs(current) || !requested.SequenceEqual(keys))
                throw PpaErrors.Error("ppa_context", "discounting", "Prepared discount factors retain their exact payment keys and immutable market inputs.");
            return factors;
        }
    }
}
