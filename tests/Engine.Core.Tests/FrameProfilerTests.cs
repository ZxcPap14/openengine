using OpenEngine.Core.Diagnostics;
using OpenEngine.Core.Systems;
using Xunit;

namespace OpenEngine.Core.Tests;

public sealed class FrameProfilerTests
{
    [Fact]
    public void DisabledProfilerCostsNothingAndKeepsReportEmpty()
    {
        var profiler = new FrameProfiler();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++)
        {
            profiler.FrameBegin();
            profiler.SamplePhase("logic", 1.0);
            profiler.SampleSystem("system.a", "mod", 0.5);
            profiler.FrameEnd();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 1024, $"Disabled profiler allocated {allocated} bytes.");

        var report = profiler.Report();
        Assert.Equal(0, profiler.SystemCount);
        Assert.Equal(0, report.FrameP50Ms);
        Assert.Empty(report.Systems);
        Assert.Empty(report.Modules);
        Assert.Equal(0, report.DroppedSteps);
    }

    [Fact]
    public void SteadyFramesWithSamplesAllocateNothingAfterTheFirst()
    {
        var profiler = new FrameProfiler { Enabled = true };
        profiler.SetModuleBudget("physics", 2.0);
        profiler.FrameBegin();
        profiler.SamplePhase("logic", 1.0);
        profiler.SampleSystem("physics.step", "physics", 0.5);
        profiler.FrameEnd();

        // Warm-up done; a steady frame must not allocate.
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 1_000; frame++)
        {
            profiler.FrameBegin();
            profiler.SamplePhase("logic", 1.0);
            profiler.SamplePhase("physics", 2.0);
            profiler.SampleSystem("physics.step", "physics", 0.5);
            profiler.SampleSystem("render.emit", null, 0.25);
            profiler.FrameEnd();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 1024, $"Steady profiling allocated {allocated} bytes.");
    }

    [Fact]
    public void PercentilesReflectTheWindow()
    {
        var profiler = new FrameProfiler { Enabled = true };
        for (var frame = 0; frame < 90; frame++)
        {
            profiler.InjectFrame(10.0, 0);
        }

        // One slow frame in ninety-one puts the 99th percentile on the outlier.
        profiler.InjectFrame(40.0, 0);
        var report = profiler.Report();

        Assert.Equal(10.0, report.FrameP50Ms);
        Assert.Equal(40.0, report.FrameP99Ms);
        Assert.Equal(40.0, report.LastFrameMs);
    }

    [Fact]
    public void ModuleBudgetWarnsAfterTwoConsecutiveFramesAndClearsItself()
    {
        var profiler = new FrameProfiler { Enabled = true };
        profiler.SampleSystem("physics.step", "physics", 0.0);
        profiler.SetModuleBudget("physics", 2.0);

        RunEmptyFrame(profiler);
        profiler.FrameBegin();
        profiler.SampleSystem("physics.step", "physics", 3.0);
        profiler.FrameEnd();
        Assert.DoesNotContain(profiler.Report().Warnings, warning => warning.Contains("physics", StringComparison.Ordinal));

        profiler.FrameBegin();
        profiler.SampleSystem("physics.step", "physics", 3.0);
        profiler.FrameEnd();
        var report = profiler.Report();
        var warning = Assert.Single(report.Warnings);
        Assert.Contains("physics", warning, StringComparison.Ordinal);
        Assert.Contains("2 frames", warning, StringComparison.Ordinal);

        // Back inside the budget: the warning clears instead of sticking forever.
        profiler.FrameBegin();
        profiler.SampleSystem("physics.step", "physics", 1.0);
        profiler.FrameEnd();
        Assert.Empty(profiler.Report().Warnings);
    }

    [Fact]
    public void ModulesAndSystemsSumPerFrame()
    {
        var profiler = new FrameProfiler { Enabled = true };
        for (var frame = 0; frame < 5; frame++)
        {
            profiler.FrameBegin();
            profiler.SamplePhase("logic", 1.0);
            profiler.SamplePhase("physics", 2.5);
            profiler.SampleSystem("physics.step", "physics", 2.0);
            profiler.SampleSystem("player.controller", "platformer", 0.5);
            profiler.SampleSystem("sprites.emit", null, 0.25);
            profiler.FrameEnd();
        }

        var report = profiler.Report();
        Assert.Equal(3, profiler.SystemCount);
        Assert.Equal(1.0, report.Phases.Single(sample => sample.Phase == "logic").Ms);
        Assert.Equal(2.5, report.Phases.Single(sample => sample.Phase == "physics").Ms);

        Assert.Equal(2.0, report.Systems.Single(sample => sample.Name == "physics.step").Ms);
        Assert.Equal("physics", report.Systems.Single(sample => sample.Name == "physics.step").Module);
        Assert.Null(report.Systems.Single(sample => sample.Name == "sprites.emit").Module);

        var physics = report.Modules.Single(sample => sample.Module == "physics");
        Assert.Equal(2.0, physics.Ms);
        Assert.Equal(0.5, report.Modules.Single(sample => sample.Module == "platformer").Ms);
    }

    [Fact]
    public void UnknownPhaseNameIsRejected()
    {
        var profiler = new FrameProfiler { Enabled = true };

        Assert.Throws<ArgumentException>(() => profiler.SamplePhase("render", 1.0));
    }

    private static void RunEmptyFrame(FrameProfiler profiler)
    {
        profiler.FrameBegin();
        profiler.FrameEnd();
    }
}
