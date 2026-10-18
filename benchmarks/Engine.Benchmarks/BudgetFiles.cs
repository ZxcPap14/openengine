using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenEngine.Benchmarks;

/// <summary>One gate in <c>benchmarks/budgets.json</c>.</summary>
internal sealed class MetricSpec
{
    /// <summary>Absolute ceiling; null means report-only.</summary>
    public double? Budget { get; set; }

    /// <summary>Unit of the metric and of the budget: <c>ms</c>, <c>bytes</c> or <c>count</c>.</summary>
    public string Unit { get; set; } = "ms";

    /// <summary>Slack added to the baseline before a change counts as a regression.</summary>
    public double? AbsoluteTolerance { get; set; }
}

/// <summary>Contents of <c>benchmarks/budgets.json</c>: hand-written gates.</summary>
internal sealed class BudgetsFile
{
    /// <summary>Allowed relative growth over the baseline before the gate fails.</summary>
    public double RegressionTolerance { get; set; } = 0.10;

    /// <summary>Gated metrics by name.</summary>
    public Dictionary<string, MetricSpec> Metrics { get; set; } = [];

    /// <summary>Loads the file.</summary>
    /// <param name="path">Path to <c>budgets.json</c>.</param>
    /// <returns>Parsed gates.</returns>
    public static BudgetsFile Load(string path)
    {
        var text = File.ReadAllText(path);
        var parsed = JsonSerializer.Deserialize<BudgetsFile>(text, BenchJson.ReadOptions)
            ?? throw new InvalidOperationException($"{path} is empty.");

        foreach (var pair in parsed.Metrics)
        {
            if (pair.Value.Unit is not ("ms" or "bytes" or "count"))
            {
                throw new InvalidOperationException(
                    $"{path}: metric '{pair.Key}' has unit '{pair.Value.Unit}', expected ms, bytes or count.");
            }
        }

        return parsed;
    }

    /// <summary>Allowed relative growth for a metric.</summary>
    /// <param name="metric">Metric name.</param>
    /// <returns>Fraction, for example 0.1 for ten percent.</returns>
    public double ToleranceFor(string metric) => RegressionTolerance;


    /// <summary>Slack that absorbs timer noise, in the metric's unit.</summary>
    /// <param name="metric">Metric name.</param>
    /// <returns>Absolute slack; zero for counts.</returns>
    public double AbsoluteToleranceFor(string metric)
    {
        var spec = Metrics[metric];
        if (spec.AbsoluteTolerance is { } explicitValue)
        {
            return explicitValue;
        }

        return spec.Unit switch
        {
            "ms" => 0.10,
            "bytes" => 0,
            _ => 0,
        };
    }
}

/// <summary>
/// Contents of <c>benchmarks/baseline.json</c>. Numbers are keyed by machine: a 10% gate is only
/// meaningful when the baseline and the run come from the same hardware, and a shared CI runner is
/// not the developer's laptop.
/// </summary>
internal sealed class BaselineFile
{
    /// <summary>Why the file is shaped this way; written on every save.</summary>
    public string Note { get; set; } =
        "Medians captured per machine signature. A signature is the processor identifier plus the logical core count. Compare only runs whose signature has an entry here; refresh with --update-baseline.";

    /// <summary>Captured baselines by machine signature.</summary>
    public SortedDictionary<string, MachineBaseline> Machines { get; set; } = [];

    /// <summary>Loads the file.</summary>
    /// <param name="path">Path to <c>baseline.json</c>.</param>
    /// <returns>Parsed baseline.</returns>
    public static BaselineFile Load(string path)
    {
        var text = File.ReadAllText(path);

        return JsonSerializer.Deserialize<BaselineFile>(text, BenchJson.ReadOptions)
            ?? throw new InvalidOperationException($"{path} is empty.");
    }

    /// <summary>Returns the baseline captured on the current machine, if any.</summary>
    /// <param name="signature">Current machine signature.</param>
    /// <returns>The entry, or null.</returns>
    public MachineBaseline? ForMachine(string signature) =>
        Machines.TryGetValue(signature, out var machine) ? machine : null;

    /// <summary>Serializes the baseline with stable formatting for reviewable diffs.</summary>
    /// <param name="path">Destination path.</param>
    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(this, BenchJson.WriteOptions) + Environment.NewLine);
    }
}

/// <summary>Medians captured on one machine.</summary>
internal sealed class MachineBaseline
{
    /// <summary>When the baseline was captured.</summary>
    public string CapturedAt { get; set; } = string.Empty;

    /// <summary>Runtime version that produced the numbers.</summary>
    public string Runtime { get; set; } = string.Empty;

    /// <summary>Operating system that produced the numbers.</summary>
    public string OperatingSystem { get; set; } = string.Empty;

    /// <summary>Measured medians by metric name.</summary>
    public SortedDictionary<string, double> Metrics { get; set; } = [];
}
