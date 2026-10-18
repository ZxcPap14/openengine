using OpenEngine.Benchmarks;
using Xunit;

namespace OpenEngine.Benchmarks.Tests;

public sealed class BenchOptionsTests
{
    [Fact]
    public void Uses_defaults_without_arguments()
    {
        var options = BenchOptions.Parse([]);

        Assert.Equal(5, options.Samples);
        Assert.Equal(200, options.TargetSampleMs);
        Assert.Null(options.Filter);
        Assert.False(options.UpdateBaseline);
        Assert.False(options.NoRegression);
    }

    [Fact]
    public void Parses_values_and_flags()
    {
        var options = BenchOptions.Parse(
            ["--samples", "7", "--target-ms", "50", "--filter", "sprites", "--no-regression", "--json", "report.json"]);

        Assert.Equal(7, options.Samples);
        Assert.Equal(50, options.TargetSampleMs);
        Assert.Equal("sprites", options.Filter);
        Assert.True(options.NoRegression);
        Assert.Equal("report.json", options.JsonPath);
    }

    [Fact]
    public void Parses_the_baseline_flag()
    {
        var options = BenchOptions.Parse(["--update-baseline"]);

        Assert.True(options.UpdateBaseline);
    }

    [Fact]
    public void Rejects_an_unknown_argument()
    {
        Assert.Throws<ArgumentException>(() => BenchOptions.Parse(["--fast"]));
    }

    [Fact]
    public void Rejects_a_flag_without_a_value()
    {
        Assert.Throws<ArgumentException>(() => BenchOptions.Parse(["--samples"]));
    }

    [Fact]
    public void Rejects_a_non_positive_sample_count()
    {
        Assert.Throws<ArgumentException>(() => BenchOptions.Parse(["--samples", "0"]));
    }
}
