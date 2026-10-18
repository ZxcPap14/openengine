using System.Diagnostics;

namespace OpenEngine.Benchmarks;

/// <summary>Result of one scenario: per-iteration medians plus the scenario's own metrics.</summary>
/// <param name="Name">Scenario name.</param>
/// <param name="Iterations">Iterations in one sample.</param>
/// <param name="Samples">Measured samples.</param>
/// <param name="MedianMs">Median time of one iteration, milliseconds.</param>
/// <param name="Metrics">Time, allocation and extra metrics.</param>
internal readonly record struct BenchMeasurement(
    string Name,
    int Iterations,
    int Samples,
    double MedianMs,
    IReadOnlyList<BenchMetric> Metrics);

/// <summary>
/// Times scenarios: calibrates the iteration count, warms the code up, then reports the median of
/// several samples. A single iteration is far too short for a stopwatch, hence batches.
/// </summary>
internal static class BenchRunner
{
    private const int MaxIterations = 200_000;
    private const int MaxWarmupIterations = 4_000;

    /// <summary>Tiered JIT promotes a method only after it has run for a while; warm up for that long.</summary>
    private const double MinWarmupMs = 150;

    /// <summary>Measures one scenario.</summary>
    /// <param name="scenario">Scenario to measure; <see cref="BenchCase.Setup"/> runs first.</param>
    /// <param name="samples">Number of measured samples; the median is reported.</param>
    /// <param name="targetSampleMs">Target duration of one sample.</param>
    /// <returns>The measurement.</returns>
    public static BenchMeasurement Measure(BenchCase scenario, int samples, double targetSampleMs)
    {
        ArgumentNullException.ThrowIfNull(scenario);

        scenario.Setup();

        // Warm the code path before probing: the first calls pay for JIT and tier-0 code.
        for (var i = 0; i < 3; i++)
        {
            scenario.Iterate();
        }

        var iterations = CalibrateIterations(scenario, targetSampleMs);
        WarmUp(scenario, iterations);

        var times = new double[samples];
        var allocations = new double[samples];

        for (var sample = 0; sample < samples; sample++)
        {
            // Start every sample from a clean heap: a scenario that allocates leaves garbage
            // behind, and when the next collection lands would otherwise decide the sample.
            GC.Collect();

            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < iterations; i++)
            {
                scenario.Iterate();
            }

            var elapsed = Stopwatch.GetElapsedTime(start);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            times[sample] = elapsed.TotalMilliseconds / iterations;
            allocations[sample] = (double)allocated / iterations;
        }

        var medianMs = Median(times);
        var medianAlloc = Median(allocations);

        var metrics = new List<BenchMetric>(capacity: 2 + scenario.ExtraMetrics.Count)
        {
            new(scenario.Name, medianMs, "ms"),
            new(scenario.Name + ".alloc", medianAlloc, "bytes"),
        };
        metrics.AddRange(scenario.ExtraMetrics);

        return new BenchMeasurement(scenario.Name, iterations, samples, medianMs, metrics);
    }

    private static void WarmUp(BenchCase scenario, int iterations)
    {
        var minIterations = System.Math.Clamp(iterations / 2, 1, MaxWarmupIterations);
        var start = Stopwatch.GetTimestamp();

        for (var i = 0; i < MaxWarmupIterations; i++)
        {
            scenario.Iterate();

            if (i + 1 >= minIterations && Stopwatch.GetElapsedTime(start).TotalMilliseconds >= MinWarmupMs)
            {
                return;
            }
        }
    }

    private static int CalibrateIterations(BenchCase scenario, double targetSampleMs)
    {
        const int ProbeIterations = 3;
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < ProbeIterations; i++)
        {
            scenario.Iterate();
        }

        var probeMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds / ProbeIterations;
        var target = (int)System.Math.Round(targetSampleMs / System.Math.Max(probeMs, 1e-4));

        // A scenario that allocates a lot (a scene load) is dominated by when a GC happens to
        // land; a couple of iterations per sample makes the median jump. Always take enough
        // iterations for the per-iteration cost to average out.
        return System.Math.Clamp(System.Math.Max(target, scenario.MinIterations), 1, MaxIterations);
    }

    private static double Median(double[] values)
    {
        var copy = (double[])values.Clone();
        Array.Sort(copy);
        var middle = copy.Length / 2;
        return copy.Length % 2 == 0 ? (copy[middle - 1] + copy[middle]) / 2 : copy[middle];
    }
}
