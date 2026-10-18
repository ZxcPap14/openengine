using OpenEngine.Benchmarks;
using Xunit;

namespace OpenEngine.Benchmarks.Tests;

public sealed class BudgetGateTests
{
    [Fact]
    public void Fails_when_metric_is_over_budget()
    {
        var budgets = BuildBudget(unit: "ms", budget: 4.0, absoluteTolerance: 0);

        var result = BudgetGate.Check(new BenchMetric("frame", 4.5, "ms"), budgets, baseline: null, checkRegression: true);

        Assert.True(result.Gated);
        Assert.Contains("over budget", result.Failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Passes_when_metric_is_at_the_budget()
    {
        var budgets = BuildBudget(unit: "ms", budget: 4.0, absoluteTolerance: 0);

        var result = BudgetGate.Check(new BenchMetric("frame", 4.0, "ms"), budgets, baseline: null, checkRegression: true);

        Assert.Null(result.Failure);
    }

    [Fact]
    public void Fails_when_growth_exceeds_tolerance_and_slack()
    {
        var budgets = BuildBudget(unit: "ms", budget: 10.0, absoluteTolerance: 0);
        var baseline = new Dictionary<string, double> { ["frame"] = 1.0 };

        var result = BudgetGate.Check(new BenchMetric("frame", 1.2, "ms"), budgets, baseline, checkRegression: true);

        Assert.Contains("regression", result.Failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Passes_when_growth_stays_within_slack()
    {
        var budgets = BuildBudget(unit: "ms", budget: 10.0, absoluteTolerance: 0.15);
        var baseline = new Dictionary<string, double> { ["frame"] = 1.0 };

        var result = BudgetGate.Check(new BenchMetric("frame", 1.14, "ms"), budgets, baseline, checkRegression: true);

        Assert.Null(result.Failure);
    }

    [Fact]
    public void Skips_regression_when_disabled()
    {
        var budgets = BuildBudget(unit: "ms", budget: 10.0, absoluteTolerance: 0);
        var baseline = new Dictionary<string, double> { ["frame"] = 1.0 };

        var result = BudgetGate.Check(new BenchMetric("frame", 5.0, "ms"), budgets, baseline, checkRegression: false);

        Assert.Null(result.Failure);
    }

    [Fact]
    public void Reports_metrics_missing_from_the_budget_file()
    {
        var budgets = BuildBudget(unit: "ms", budget: 4.0, absoluteTolerance: 0);

        var result = BudgetGate.Check(new BenchMetric("other", 100, "ms"), budgets, baseline: null, checkRegression: true);

        Assert.False(result.Gated);
        Assert.Null(result.Failure);
        Assert.Null(result.Budget);
    }

    [Fact]
    public void Rejects_unit_mismatch()
    {
        var budgets = BuildBudget(unit: "bytes", budget: 0, absoluteTolerance: 0);

        Assert.Throws<InvalidOperationException>(
            () => BudgetGate.Check(new BenchMetric("frame", 1, "ms"), budgets, baseline: null, checkRegression: true));
    }

    [Fact]
    public void Matches_unit_when_comparing_counts()
    {
        var budgets = BuildBudget(unit: "count", budget: 4, absoluteTolerance: 0);

        var over = BudgetGate.Check(new BenchMetric("draws", 5, "count"), budgets, baseline: null, checkRegression: true);
        var within = BudgetGate.Check(new BenchMetric("draws", 4, "count"), budgets, baseline: null, checkRegression: true);

        Assert.NotNull(over.Failure);
        Assert.Null(within.Failure);
    }

    private static BudgetsFile BuildBudget(string unit, double budget, double absoluteTolerance) => new()
    {
        RegressionTolerance = 0.10,
        Metrics = new Dictionary<string, MetricSpec>
        {
            ["frame"] = new() { Unit = unit, Budget = budget, AbsoluteTolerance = absoluteTolerance },
            ["draws"] = new() { Unit = unit, Budget = budget, AbsoluteTolerance = absoluteTolerance },
        },
    };
}
