using System.Diagnostics;

// Repeat only successful reads, never retry a functional failure. Median wall time is resilient
// to two slow samples on a busy runner. Keep the peak in CI logs for cross-run comparisons.
internal readonly record struct PerformanceWindow(string Name, double Median, double Peak, double Target, double Limit)
{
    internal static PerformanceWindow Summarize(string name, double[] samples, double target, double limit)
    {
        if (samples.Length != 5 || target <= 0 || limit < target || samples.Any(ms => ms < 0 || !double.IsFinite(ms)))
            throw new ArgumentException("Expected five valid measurements and a positive target <= limit");
        var ordered = samples.Order().ToArray();
        return new(name, ordered[2], ordered[4], target, limit);
    }

    internal static PerformanceWindow Measure(string name, Action read, int repeat, double target, double limit)
    {
        var samples = new double[5];
        for (int i = 0; i < samples.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            for (int j = 0; j < repeat; j++) read();
            samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        return Summarize(repeat == 1 ? name : $"{name} x{repeat}", samples, target, limit);
    }

    internal bool Regression => Median >= Limit;

    internal void Report()
    {
        string level = Regression ? "FAIL" : Peak >= Target ? "WARN" : "OK";
        Console.WriteLine($"PERF {level} {Name}: median={Median:F2} ms peak={Peak:F2} ms " +
            $"(5 samples, target={Target:F0} ms, limit={Limit:F0} ms)");
    }

    internal void Enforce()
    {
        if (Regression) throw new Exception($"Performance regression: {Name} median {Median:F2} ms >= {Limit:F0} ms");
    }
}
