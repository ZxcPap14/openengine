using OpenEngine.Core.Diagnostics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;
using OpenEngine.Runtime.Looping;
using Xunit;

namespace OpenEngine.Runtime.Tests;

/// <summary>Position used by the loop tests.</summary>
public struct LoopPosition
{
    public float X;
}

/// <summary>Registers loop test components with fixed ids.</summary>
internal static class LoopComponents
{
    public static void Ensure() => ComponentRegistry.Register<LoopPosition>(0);
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LoopTestSuite
{
    /// <summary>Collection name.</summary>
    public const string Name = "loop";

    static LoopTestSuite() => LoopComponents.Ensure();
}

[Collection(LoopTestSuite.Name)]
public sealed class GameLoopTests
{
    public GameLoopTests() => LoopComponents.Ensure();

    [Fact]
    public void OneSixtiethOfASecondRunsOneStep()
    {
        var loop = new GameLoop(new World(), 1d / 60d);

        var report = loop.RunFrame(1d / 60d);

        Assert.Equal(1, report.FixedSteps);
        Assert.Equal(1, loop.Tick);
    }

    [Fact]
    public void TwoStepsRunWhenTheFrameTookTwoStepsOfTime()
    {
        var loop = new GameLoop(new World(), 1d / 60d);
        var counter = new Counter();
        loop.Logic.Add(counter);

        var report = loop.RunFrame(2d / 60d);

        Assert.Equal(2, report.FixedSteps);
        Assert.Equal(2, counter.Count);
    }

    [Fact]
    public void VariablePhaseRunsOncePerFrame()
    {
        var loop = new GameLoop(new World(), 1d / 60d);
        var counter = new Counter();
        loop.Update.Add(counter);

        loop.RunFrame(3d / 60d);

        Assert.Equal(1, counter.Count);
    }

    [Fact]
    public void StepCapLimitsCatchUpAndCountsDroppedSteps()
    {
        var loop = new GameLoop(new World(), 1d / 60d, maxStepsPerCall: 8);
        var counter = new Counter();
        loop.Logic.Add(counter);

        var report = loop.RunFrame(1.0);

        Assert.Equal(8, report.FixedSteps);
        Assert.Equal(8, counter.Count);
        Assert.Equal(52, loop.DroppedSteps);
    }

    [Fact]
    public void AlphaIsTheRemainderOfAStep()
    {
        var loop = new GameLoop(new World(), 1d / 60d);

        var report = loop.RunFrame(0.5d / 60d);

        Assert.Equal(0, report.FixedSteps);
        Assert.Equal(0.5, report.Alpha, precision: 6);
    }

    [Fact]
    public void PhasesRunInOrder()
    {
        var loop = new GameLoop(new World(), 1d / 60d);
        var log = new List<string>();
        loop.Input.Add(new Recorder("input", log));
        loop.Logic.Add(new Recorder("logic", log));
        loop.Physics.Add(new Recorder("physics", log));
        loop.Update.Add(new Recorder("update", log));
        loop.Late.Add(new Recorder("late", log));

        loop.RunFrame(1d / 60d);

        Assert.Equal(["input", "logic", "physics", "update", "late"], log);
    }

    [Fact]
    public void CommandsFromLogicAreVisibleToPhysicsInTheSameFrame()
    {
        var loop = new GameLoop(new World(), 1d / 60d);
        loop.Logic.Add(new Spawner());
        var observer = new EntityCounter();
        loop.Physics.Add(observer);

        loop.RunFrame(1d / 60d);

        Assert.Equal(1, loop.World.Count);
        Assert.Equal(1, observer.Count);
    }

    [Fact]
    public void CommandsArePlayedBackOncePerPhase()
    {
        var loop = new GameLoop(new World(), 1d / 60d);
        loop.Logic.Add(new Spawner());
        loop.Update.Add(new Spawner());

        loop.RunFrame(1d / 60d);

        Assert.Equal(2, loop.World.Count);
        Assert.True(loop.Commands.IsEmpty);
    }

    [Fact]
    public void FixedPhaseDeltaMatchesTheClock()
    {
        var loop = new GameLoop(new World(), 1d / 30d);
        var recorder = new DeltaRecorder();
        loop.Logic.Add(recorder);

        loop.RunFrame(1d / 30d);

        Assert.Equal(1f / 30f, recorder.LastDelta, precision: 6);
    }

    [Fact]
    public void ProfilerCollectsPhasesSystemsAndDroppedSteps()
    {
        var profiler = new FrameProfiler { Enabled = true };
        var loop = new GameLoop(new World(), 1d / 60d, profiler: profiler);
        loop.Logic.Add(new Counter());
        loop.Update.Add(new ScopedCounter());

        loop.RunFrame(1.0);

        var report = profiler.Report();
        // Empty schedulers are skipped, so input/physics/late stay at zero while logic and
        // update carry the systems; 1.0 s at a 1/60 step with a cap of 8 drops 52 steps.
        Assert.Equal(0, report.Phases.Single(sample => sample.Phase == "input").Ms);
        Assert.True(report.Phases.Single(sample => sample.Phase == "logic").Ms >= 0);
        Assert.True(report.Phases.Single(sample => sample.Phase == "update").Ms >= 0);
        Assert.Equal(0, report.Phases.Single(sample => sample.Phase == "late").Ms);
        Assert.Equal("counter", Assert.Single(report.Systems, sample => sample.Name == "counter").Name);
        Assert.Equal("counter.module", Assert.Single(report.Systems, sample => sample.Name == "scoped-counter").Module);
        Assert.Equal(52, report.DroppedSteps);
        var module = Assert.Single(report.Modules);
        Assert.Equal("counter.module", module.Module);
    }

    [Fact]
    public void ProfilerMeasuresTheWholeFrame()
    {
        var profiler = new FrameProfiler { Enabled = true };
        var loop = new GameLoop(new World(), 1d / 60d, profiler: profiler);
        loop.Update.Add(new Counter());

        for (var frame = 0; frame < 30; frame++)
        {
            loop.RunFrame(1d / 60d);
        }

        var report = profiler.Report();
        Assert.True(report.FrameP50Ms > 0, "Frame percentiles must reflect real frame times.");
        Assert.True(report.FrameP99Ms >= report.FrameP50Ms);
        Assert.True(report.LastFrameMs >= 0);
        Assert.True(profiler.SystemCount > 0);
    }

    [Fact]
    public void SteadyProfilingAllocatesNothingAfterWarmup()
    {
        var profiler = new FrameProfiler { Enabled = true };
        var loop = new GameLoop(new World(), 1d / 60d, profiler: profiler);
        loop.Logic.Add(new Counter());
        loop.Update.Add(new ScopedCounter());
        for (var frame = 0; frame < 10; frame++)
        {
            loop.RunFrame(1d / 60d);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 500; frame++)
        {
            loop.RunFrame(1d / 60d);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 1024, $"Profiled loop allocated {allocated} bytes in steady state.");
    }

    [Fact]
    public void LoopWithoutProfilerRunsThePlainPath()
    {
        var loop = new GameLoop(new World(), 1d / 60d);
        loop.Logic.Add(new Counter());
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 500; frame++)
        {
            loop.RunFrame(1d / 60d);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 1024, $"Unprofiled loop allocated {allocated} bytes.");
        Assert.Null(loop.Profiler);
    }

    private sealed class Counter : ISystem
    {
        public int Count { get; private set; }

        public string Name => "counter";

        public void Update(in FrameContext context) => Count++;
    }

    private sealed class Recorder : ISystem
    {
        private readonly List<string> _log;

        public Recorder(string name, List<string> log)
        {
            Name = name;
            _log = log;
        }

        public string Name { get; }

        public void Update(in FrameContext context) => _log.Add(Name);
    }

    private sealed class Spawner : ISystem
    {
        public string Name => "spawner";

        public void Update(in FrameContext context)
        {
            var entity = context.Commands.Create();
            context.Commands.Add(entity, new LoopPosition { X = 1f });
        }
    }

    private sealed class EntityCounter : ISystem
    {
        public int Count { get; private set; }

        public string Name => "entity-counter";

        public void Update(in FrameContext context)
        {
            foreach (var chunk in context.World.Query<LoopPosition>().Chunks())
            {
                Count += chunk.Count;
            }
        }
    }

    private sealed class DeltaRecorder : ISystem
    {
        public float LastDelta { get; private set; }

        public string Name => "delta-recorder";

        public void Update(in FrameContext context) => LastDelta = context.Delta;
    }

    /// <summary>A system a module would own: ISystem plus the module attribution.</summary>
    private sealed class ScopedCounter : ISystem, IModuleScoped
    {
        public int Count { get; private set; }

        public string Name => "scoped-counter";

        public string ModuleId => "counter.module";

        public void Update(in FrameContext context) => Count++;
    }
}
