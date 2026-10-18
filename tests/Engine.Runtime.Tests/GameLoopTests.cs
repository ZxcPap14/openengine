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
}
