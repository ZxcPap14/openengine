using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpenEngine.Benchmarks;
using OpenEngine.Benchmarks.Cases;

namespace OpenEngine.Benchmarks;

internal static class Program
{
    public static int Main(string[] args)
    {
        BenchOptions options;
        try
        {
            options = BenchOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            BenchOptions.PrintUsage(Console.Error);
            return 2;
        }

        if (options.Help)
        {
            BenchOptions.PrintUsage(Console.Out);
            return 0;
        }

        var scenarios = BenchCatalog.All();
        if (options.List)
        {
            foreach (var scenario in scenarios)
            {
                Console.WriteLine(scenario.Name);
            }

            return 0;
        }

        IReadOnlyList<BenchCase> selected = scenarios;
        if (options.Filter is not null)
        {
            selected = [.. scenarios.Where(scenario => scenario.Name.Contains(options.Filter, StringComparison.OrdinalIgnoreCase))];
        }

        if (selected.Count == 0)
        {
            Console.Error.WriteLine($"No scenario matches '{options.Filter}'.");
            return 2;
        }

        var root = RepoLayout.FindRoot();
        var budgets = BudgetsFile.Load(Path.Combine(root, "benchmarks", "budgets.json"));
        var baselinePath = Path.Combine(root, "benchmarks", "baseline.json");
        var baseline = File.Exists(baselinePath) ? BaselineFile.Load(baselinePath) : null;
        var signature = MachineSignature.Current;
        var machineBaseline = baseline?.ForMachine(signature);
        var checkRegression = !options.NoRegression && !options.UpdateBaseline;

        var machine = DescribeMachine();
        var runtime = RuntimeInformation.FrameworkDescription;

        Console.WriteLine($"runtime: {runtime}");
        Console.WriteLine($"machine: {machine}");
        Console.WriteLine($"signature: {signature}");
        Console.WriteLine($"samples: {options.Samples}, target: {options.TargetSampleMs:F0} ms per sample");
        Console.WriteLine();

        var results = new List<BenchMeasurement>(selected.Count);
        var gates = new List<GateResult>();

        foreach (var scenario in selected)
        {
            try
            {
                var measurement = BenchRunner.Measure(scenario, options.Samples, options.TargetSampleMs);
                results.Add(measurement);
                foreach (var metric in measurement.Metrics)
                {
                    gates.Add(BudgetGate.Check(metric, budgets, machineBaseline?.Metrics, checkRegression));
                }

                Console.Error.WriteLine($"{scenario.Name}: {measurement.Iterations}x{measurement.Samples}");
            }
            finally
            {
                scenario.Dispose();
            }
        }

        PrintTable(gates);

        if (checkRegression && baseline is null)
        {
            Console.WriteLine("note: benchmarks/baseline.json not found, only absolute budgets were checked.");
        }
        else if (checkRegression && machineBaseline is null)
        {
            Console.WriteLine($"note: no baseline for this machine, only absolute budgets were checked. Run --update-baseline to capture one.");
        }
        else if (checkRegression && machineBaseline is not null)
        {
            Console.WriteLine($"baseline: captured {machineBaseline.CapturedAt} with {machineBaseline.Runtime}");
        }

        if (options.UpdateBaseline)
        {
            SaveBaseline(baselinePath, baseline, results, signature, runtime);
        }

        var failures = gates.Where(gate => gate.Failure is not null).ToArray();

        if (options.JsonPath is not null)
        {
            WriteReport(options.JsonPath, results, failures, machine, signature, runtime);
        }

        Console.WriteLine();

        if (failures.Length > 0)
        {
            Console.Error.WriteLine("FAILED:");
            foreach (var failure in failures)
            {
                Console.Error.WriteLine($"  {failure.Metric}: {failure.Failure}");
            }

            return 1;
        }

        Console.WriteLine($"OK: {gates.Count(gate => gate.Gated)} gated metrics within budget.");
        return 0;
    }

    private static void PrintTable(List<GateResult> gates)
    {
        var metricWidth = System.Math.Max(34, gates.Max(gate => gate.Metric.Length) + 2);
        Console.WriteLine(
            $"{Fit("metric", metricWidth)} {FitRight("median", 12)} {FitRight("baseline", 12)} {FitRight("budget", 12)}  status");
        Console.WriteLine(
            new string('-', metricWidth + 12 + 12 + 12 + 9));

        foreach (var gate in gates)
        {
            var median = BudgetGate.Format(gate.Value, gate.Unit);
            var baseline = gate.Baseline is { } reference
                ? BudgetGate.Format(reference, gate.Unit)
                : "-";
            var budget = gate.Budget is { } ceiling
                ? BudgetGate.Format(ceiling, gate.Unit)
                : "-";
            var status = gate.Failure is not null ? "FAIL" : gate.Gated ? "ok" : "report";

            Console.WriteLine(
                $"{Fit(gate.Metric, metricWidth)} {FitRight(median, 12)} {FitRight(baseline, 12)} {FitRight(budget, 12)}  {status}");
        }
    }

    private static string Fit(string text, int width) =>
        text.Length >= width ? text : text.PadRight(width);

    private static string FitRight(string text, int width) =>
        text.Length >= width ? text : text.PadLeft(width);

    private static void SaveBaseline(
        string path,
        BaselineFile? existing,
        IReadOnlyList<BenchMeasurement> results,
        string signature,
        string runtime)
    {
        var baseline = existing ?? new BaselineFile();
        if (!baseline.Machines.TryGetValue(signature, out var machine))
        {
            machine = new MachineBaseline();
            baseline.Machines[signature] = machine;
        }

        foreach (var measurement in results)
        {
            foreach (var metric in measurement.Metrics)
            {
                machine.Metrics[metric.Name] = System.Math.Round(metric.Value, 4);
            }
        }

        machine.CapturedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        machine.Runtime = runtime;
        machine.OperatingSystem = RuntimeInformation.OSDescription;
        baseline.Save(path);

        Console.WriteLine();
        Console.WriteLine($"baseline written for: {signature}");
        Console.WriteLine($"  {path}");
    }

    private static void WriteReport(
        string path,
        IReadOnlyList<BenchMeasurement> results,
        GateResult[] failures,
        string machine,
        string signature,
        string runtime)
    {
        var report = new
        {
            generatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            machine,
            signature,
            runtime,
            ok = failures.Length == 0,
            scenarios = results.Select(measurement => new
            {
                name = measurement.Name,
                iterations = measurement.Iterations,
                samples = measurement.Samples,
                metrics = measurement.Metrics.ToDictionary(metric => metric.Name, metric => System.Math.Round(metric.Value, 4)),
            }).ToArray(),
            failures = failures.Select(failure => new { metric = failure.Metric, reason = failure.Failure }).ToArray(),
        };

        var options = BenchJson.WriteOptions;

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(report, options) + Environment.NewLine);
        Console.WriteLine($"report written: {Path.GetFullPath(path)}");
    }

    private static string DescribeMachine()
    {
        var cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? RuntimeInformation.ProcessArchitecture.ToString();
        return $"{cpu} / {Environment.ProcessorCount} logical cores / {RuntimeInformation.OSDescription}";
    }
}
