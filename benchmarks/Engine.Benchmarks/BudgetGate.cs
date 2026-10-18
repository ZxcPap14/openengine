namespace OpenEngine.Benchmarks;

/// <summary>Result of one gate check.</summary>
/// <param name="Metric">Metric name.</param>
/// <param name="Value">Measured value.</param>
/// <param name="Unit">Unit of the metric and the budget.</param>
/// <param name="Budget">Absolute budget, if the metric is gated.</param>
/// <param name="Baseline">Baseline value, if one was captured.</param>
/// <param name="Failure">Null when the gate passed.</param>
/// <param name="Gated">False for report-only metrics.</param>
internal readonly record struct GateResult(
    string Metric,
    double Value,
    string Unit,
    double? Budget,
    double? Baseline,
    string? Failure,
    bool Gated);

/// <summary>
/// Compares measurements with the absolute budgets and the captured baseline. The absolute budget
/// catches a real regression on its own; the baseline catches a slow drift before it reaches the
/// budget.
/// </summary>
internal static class BudgetGate
{
    /// <summary>Checks one metric.</summary>
    /// <param name="metric">Measured metric.</param>
    /// <param name="budgets">Gates from <c>budgets.json</c>.</param>
    /// <param name="baseline">Captured medians for this machine, or null when none exists.</param>
    /// <param name="checkRegression">False skips the baseline comparison.</param>
    /// <returns>The gate result.</returns>
    public static GateResult Check(
        BenchMetric metric,
        BudgetsFile budgets,
        IReadOnlyDictionary<string, double>? baseline,
        bool checkRegression)
    {
        ArgumentNullException.ThrowIfNull(budgets);

        if (!budgets.Metrics.TryGetValue(metric.Name, out var spec))
        {
            return new GateResult(metric.Name, metric.Value, metric.Unit, null, null, null, Gated: false);
        }

        if (!string.Equals(spec.Unit, metric.Unit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"budgets.json declares unit '{spec.Unit}' for '{metric.Name}', but the scenario reports '{metric.Unit}'.");
        }

        double? baselineValue = baseline is not null && baseline.TryGetValue(metric.Name, out var captured)
            ? captured
            : null;

        var failure = CheckBudget(metric, spec);
        failure ??= checkRegression && baselineValue is { } reference
            ? CheckRegression(metric, reference, budgets.ToleranceFor(metric.Name), budgets.AbsoluteToleranceFor(metric.Name))
            : null;

        return new GateResult(metric.Name, metric.Value, metric.Unit, spec.Budget, baselineValue, failure, Gated: true);
    }

    private static string? CheckBudget(BenchMetric metric, MetricSpec spec)
    {
        if (spec.Budget is not { } budget || metric.Value <= budget)
        {
            return null;
        }

        return $"over budget: {Format(metric.Value, metric.Unit)} > {Format(budget, metric.Unit)}";
    }

    private static string? CheckRegression(BenchMetric metric, double baseline, double tolerance, double absoluteTolerance)
    {
        var limit = baseline * (1 + tolerance) + absoluteTolerance;
        if (metric.Value <= limit)
        {
            return null;
        }

        var growth = baseline > 0 ? (metric.Value - baseline) / baseline : double.PositiveInfinity;
        var percent = double.IsInfinity(growth) ? "inf" : $"{growth * 100:F1}%";
        return $"regression: {Format(metric.Value, metric.Unit)} vs baseline {Format(baseline, metric.Unit)} (+{percent})";
    }

    /// <summary>Formats a number with the unit, for tables and logs.</summary>
    /// <param name="value">Value.</param>
    /// <param name="unit">Unit.</param>
    /// <returns>For example <c>0.52 ms</c>.</returns>
    public static string Format(double value, string unit) => unit switch
    {
        "ms" => $"{value:F2} ms",
        "bytes" => $"{value:F0} B",
        _ => $"{value:F0}",
    };
}
