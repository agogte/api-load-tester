using System.Numerics;
using LoadTester.Api.Models;

namespace LoadTester.Api.Services.Engine;

/// <summary>
/// Lock-free, fixed-memory latency histogram (HDR-style log-linear buckets).
/// Values are microseconds; relative error is under 0.1%. Thread-safe for recording.
/// </summary>
internal sealed class LatencyHistogram
{
    private const int SubBucketBits = 11;                  // 2048 linear buckets for 0..2047us
    private const int SubBucketCount = 1 << SubBucketBits;
    private const int HalfSubBucket = SubBucketCount / 2;  // 1024 buckets per power of two above that
    private const int MaxShift = 20;                       // covers up to ~2^31us (~35 min)
    public const long MaxValue = ((long)SubBucketCount << MaxShift) - 1;

    private readonly long[] _counts = new long[SubBucketCount + MaxShift * HalfSubBucket];
    private long _totalCount;
    private long _sum;
    private long _min = long.MaxValue;
    private long _max;

    public long TotalCount => Interlocked.Read(ref _totalCount);

    public void Record(long micros)
    {
        if (micros < 0) micros = 0;
        if (micros > MaxValue) micros = MaxValue;

        Interlocked.Increment(ref _counts[IndexOf(micros)]);
        Interlocked.Increment(ref _totalCount);
        Interlocked.Add(ref _sum, micros);

        long current;
        while (micros < (current = Volatile.Read(ref _min)) &&
               Interlocked.CompareExchange(ref _min, micros, current) != current) { }
        while (micros > (current = Volatile.Read(ref _max)) &&
               Interlocked.CompareExchange(ref _max, micros, current) != current) { }
    }

    /// <summary>Value (in microseconds) at the given percentile, 0-100.</summary>
    public long ValueAtPercentile(double percentile)
    {
        long total = TotalCount;
        if (total == 0) return 0;

        long target = Math.Max(1, (long)Math.Ceiling(percentile / 100.0 * total));
        long seen = 0;
        for (int i = 0; i < _counts.Length; i++)
        {
            seen += Volatile.Read(ref _counts[i]);
            if (seen >= target)
                return Math.Min(HighestEquivalentValue(i), Volatile.Read(ref _max));
        }
        return Volatile.Read(ref _max);
    }

    public LatencyStats ToStats()
    {
        long total = TotalCount;
        if (total == 0) return new LatencyStats();

        static double Ms(long micros) => Math.Round(micros / 1000.0, 3);
        return new LatencyStats
        {
            MinMs = Ms(Volatile.Read(ref _min)),
            MeanMs = Math.Round(Interlocked.Read(ref _sum) / (double)total / 1000.0, 3),
            P50Ms = Ms(ValueAtPercentile(50)),
            P75Ms = Ms(ValueAtPercentile(75)),
            P90Ms = Ms(ValueAtPercentile(90)),
            P95Ms = Ms(ValueAtPercentile(95)),
            P99Ms = Ms(ValueAtPercentile(99)),
            P999Ms = Ms(ValueAtPercentile(99.9)),
            MaxMs = Ms(Volatile.Read(ref _max))
        };
    }

    /// <summary>Non-empty buckets as (upper bound in ms, count), for distribution charts.</summary>
    public IEnumerable<(double UpperMs, long Count)> Buckets()
    {
        for (int i = 0; i < _counts.Length; i++)
        {
            long c = Volatile.Read(ref _counts[i]);
            if (c > 0) yield return (HighestEquivalentValue(i) / 1000.0, c);
        }
    }

    internal static int IndexOf(long value)
    {
        if (value < SubBucketCount) return (int)value;
        int msb = 63 - BitOperations.LeadingZeroCount((ulong)value);
        int shift = msb - (SubBucketBits - 1);              // value >> shift lands in [1024, 2047]
        return SubBucketCount + (shift - 1) * HalfSubBucket + (int)((value >> shift) - HalfSubBucket);
    }

    internal static long HighestEquivalentValue(int index)
    {
        if (index < SubBucketCount) return index;
        int k = index - SubBucketCount;
        int shift = k / HalfSubBucket + 1;
        long mantissa = k % HalfSubBucket + HalfSubBucket;
        return (mantissa << shift) + (1L << shift) - 1;
    }
}
