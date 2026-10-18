using OpenEngine.Runtime.Hosting;
using OpenEngine.Runtime.Timing;
using Xunit;

namespace OpenEngine.Runtime.Tests;

public sealed class FixedStepClockTests
{
    private const double ExactStep = 1d / 64d;
    private const double Quarter = 0.25d;

    [Fact]
    public void Produces_one_step_per_fixed_delta()
    {
        var clock = new FixedStepClock(ExactStep, maxStepsPerCall: 128);

        var steps = clock.Advance(ExactStep * 64);

        Assert.Equal(64, steps);
        Assert.Equal(64, clock.Tick);
        Assert.Equal(0, clock.DroppedSteps);
        Assert.Equal(0d, clock.Accumulator, 12);
    }

    [Fact]
    public void Zero_delta_produces_no_steps()
    {
        var clock = new FixedStepClock(ExactStep);

        Assert.Equal(0, clock.Advance(0d));
        Assert.Equal(0, clock.Tick);
    }

    [Fact]
    public void Keeps_remainder_for_interpolation()
    {
        var clock = new FixedStepClock(Quarter);

        Assert.Equal(0, clock.Advance(0.125d));
        Assert.Equal(0.5d, clock.Alpha, 12);

        Assert.Equal(1, clock.Advance(0.125d));
        Assert.Equal(0d, clock.Alpha, 12);
    }

    [Fact]
    public void Caps_steps_and_counts_dropped_time()
    {
        var clock = new FixedStepClock(Quarter, maxStepsPerCall: 2);

        var steps = clock.Advance(1.0d);

        Assert.Equal(2, steps);
        Assert.Equal(2, clock.Tick);
        Assert.Equal(2, clock.DroppedSteps);
    }

    [Theory]
    [InlineData(-0.016d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Rejects_invalid_delta(double delta)
    {
        var clock = new FixedStepClock(ExactStep);

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(delta));
    }

    [Fact]
    public void Rejects_non_positive_fixed_delta()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FixedStepClock(0d));
    }

    [Fact]
    public void Two_clocks_with_the_same_input_stay_in_sync()
    {
        var first = new FixedStepClock(ExactStep);
        var second = new FixedStepClock(ExactStep);

        for (var frame = 0; frame < 1000; frame++)
        {
            var delta = ExactStep * (1 + (frame % 3));
            Assert.Equal(first.Advance(delta), second.Advance(delta));
        }

        Assert.Equal(first.Tick, second.Tick);
        Assert.Equal(first.Accumulator, second.Accumulator, 12);
    }

    [Fact]
    public void Headless_host_runs_ten_thousand_ticks()
    {
        var host = new HeadlessHost(ExactStep);
        var ticks = 0;
        host.Tick += () => ticks++;

        host.Run(10_000);

        Assert.Equal(10_000, ticks);
        Assert.Equal(10_000, host.Clock.Tick);
    }

    [Fact]
    public void Steady_state_tick_does_not_allocate()
    {
        var clock = new FixedStepClock(ExactStep);
        for (var warmup = 0; warmup < 1000; warmup++)
        {
            clock.Advance(ExactStep);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 10_000; frame++)
        {
            clock.Advance(ExactStep);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 1024, $"Steady-state ticking allocated {allocated} bytes.");
    }
}
