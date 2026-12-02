using System.Collections.Immutable;
using System.Numerics;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Gas;

// The storage objective is affine in each direction: at opening level i, choosing
// j > i earns injection * (j-i); choosing j < i earns withdrawal * (i-j).
// Range maxima over the next day's values therefore replace visiting every move.
// This is specific to this one-state storage contract, not a general plan solver.
internal static class GasStorageRangeSearch
{
    // At most 1,830 days and 4,001 levels: two range queries per day/state,
    // logarithmic in levels. Retain one 32-bit chosen move per day/state and
    // only two score layers. No grid coarsening or floating-point arithmetic.
    internal const long MaximumStates = 8_000_000;
    private static readonly LevelPlanResult WorkLimit = new(LevelPlanStatus.WorkLimit, [], null);
    private static readonly LevelPlanResult Infeasible = new(LevelPlanStatus.Infeasible, [], null);

    internal static LevelPlanResult Search(int origin, int[] up, int[] down,
        (BigInteger Injection, BigInteger Withdrawal)[] rewards, Func<int, bool> terminal,
        int maximumScoreBits, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var levels = up.Length;
        if ((long)(rewards.Length + 1) * levels > MaximumStates) return WorkLimit;
        var choices = new int[rewards.Length][];
        var after = new BigInteger?[levels];
        var current = new BigInteger?[levels];
        for (var i = 0; i < levels; i++) if (terminal(i)) after[i] = BigInteger.Zero;
        var inject = up.Any(limit => limit > 0) ? new Maximum(levels, preferLower: true) : null;
        var withdraw = down.Any(limit => limit > 0) ? new Maximum(levels, preferLower: false) : null;
        for (var day = rewards.Length - 1; day >= 0; day--)
        {
            ct.ThrowIfCancellationRequested();
            var reward = rewards[day];
            // A direction with no admitted move has no rewards to evaluate. In
            // particular an unusable fuel-adjusted injection step may be huge.
            inject?.Build(after, reward.Injection, ct);
            withdraw?.Build(after, -reward.Withdrawal, ct);
            var moves = choices[day] = new int[levels];
            for (var i = 0; i < levels; i++)
            {
                ct.ThrowIfCancellationRequested();
                BigInteger? best = after[i];
                var move = 0;
                void Consider(int target, BigInteger perStep)
                {
                    if (target < 0) return;
                    var candidateMove = target - i;
                    var candidate = after[target]!.Value + perStep * Math.Abs(candidateMove);
                    if (best is null || candidate > best || candidate == best &&
                        (Math.Abs(candidateMove) < Math.Abs(move) || Math.Abs(candidateMove) == Math.Abs(move) && candidateMove < move))
                    { best = candidate; move = candidateMove; }
                }
                if (up[i] > 0) Consider(inject!.Query(i + 1, i + up[i]), reward.Injection);
                if (down[i] > 0) Consider(withdraw!.Query(i - down[i], i - 1), reward.Withdrawal);
                if (best is { } score && BigInteger.Abs(score).GetBitLength() > maximumScoreBits) return WorkLimit;
                current[i] = best;
                moves[i] = move;
            }
            (after, current) = (current, after);
        }
        if (after[origin] is not { } objective) return Infeasible;
        var path = ImmutableArray.CreateBuilder<int>(rewards.Length);
        var at = origin;
        foreach (var layer in choices)
        {
            ct.ThrowIfCancellationRequested();
            var move = layer[at];
            path.Add(move);
            at += move;
        }
        return new(LevelPlanStatus.Optimal, path.MoveToImmutable(), objective);
    }

    // A direction's tie chooses the nearest target: lower for injection,
    // higher for withdrawal. The caller compares the two directions and rest.
    private sealed class Maximum(int levels, bool preferLower)
    {
        private readonly int[] winners = new int[levels * 2];
        private readonly BigInteger?[] values = new BigInteger?[levels];

        internal void Build(BigInteger?[] after, BigInteger slope, CancellationToken ct)
        {
            for (var i = 0; i < levels; i++)
            {
                ct.ThrowIfCancellationRequested();
                values[i] = after[i] is { } score ? score + slope * i : null;
                winners[levels + i] = values[i] is null ? -1 : i;
            }
            for (var i = levels - 1; i > 0; i--) winners[i] = Better(winners[i * 2], winners[i * 2 + 1]);
        }

        internal int Query(int from, int through)
        {
            var best = -1;
            for (int left = from + levels, right = through + levels + 1; left < right; left /= 2, right /= 2)
            {
                if ((left & 1) != 0) best = Better(best, winners[left++]);
                if ((right & 1) != 0) best = Better(best, winners[--right]);
            }
            return best;
        }

        private int Better(int left, int right)
        {
            if (left < 0) return right;
            if (right < 0) return left;
            var order = values[left]!.Value.CompareTo(values[right]!.Value);
            if (order != 0) return order > 0 ? left : right;
            return preferLower ? Math.Min(left, right) : Math.Max(left, right);
        }
    }
}
