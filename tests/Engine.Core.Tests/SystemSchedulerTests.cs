using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;
using Xunit;

namespace OpenEngine.Core.Tests;

[Collection(EcsTestSuite.Name)]
public sealed class SystemSchedulerTests
{
    public SystemSchedulerTests() => EcsTestComponents.Ensure();

    [Fact]
    public void SystemsRunInRegistrationOrderWithoutConstraints()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler()
            .Add(new Recorder("a", log))
            .Add(new Recorder("b", log))
            .Add(new Recorder("c", log));

        RunAll(scheduler);

        Assert.Equal(["a", "b", "c"], log);
    }

    [Fact]
    public void AfterConstraintMovesSystemDown()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler()
            .Add(new Recorder("a", log))
            .Add(new Recorder("b", log), after: "a")
            .Add(new Recorder("c", log), after: "b");

        RunAll(scheduler);

        Assert.Equal(["a", "b", "c"], log);
    }

    [Fact]
    public void BeforeConstraintMovesSystemUp()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler()
            .Add(new Recorder("late", log))
            .Add(new Recorder("early", log), before: ["late"], after: []);

        RunAll(scheduler);

        Assert.Equal(["early", "late"], log);
    }

    [Fact]
    public void TiesKeepRegistrationOrder()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler()
            .Add(new Recorder("a", log))
            .Add(new Recorder("b", log))
            .Add(new Recorder("c", log), after: "a");

        RunAll(scheduler);

        Assert.Equal(["a", "b", "c"], log);
    }

    [Fact]
    public void CycleIsReportedWithNames()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler()
            .Add(new Recorder("a", log), after: "b")
            .Add(new Recorder("b", log), after: "a");

        var error = Assert.Throws<InvalidOperationException>(() => RunAll(scheduler));

        Assert.Contains("cycle", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("a", error.Message);
        Assert.Contains("b", error.Message);
    }

    [Fact]
    public void UnknownConstraintNameThrows()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler().Add(new Recorder("a", log), after: "missing");

        var error = Assert.Throws<InvalidOperationException>(() => RunAll(scheduler));

        Assert.Contains("missing", error.Message);
    }

    [Fact]
    public void DuplicateSystemNameThrows()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler().Add(new Recorder("a", log));

        Assert.Throws<InvalidOperationException>(() => scheduler.Add(new Recorder("a", log)));
    }

    [Fact]
    public void SelfConstraintThrows()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler().Add(new Recorder("a", log), after: "a");

        Assert.Throws<InvalidOperationException>(() => RunAll(scheduler));
    }

    [Fact]
    public void SystemsSeeTheSameWorldAndDelta()
    {
        var world = new World();
        var commands = new CommandBuffer(world);
        var scheduler = new SystemScheduler().Add(new Mutator());
        var context = new FrameContext(world, commands, 0.5f, 10.0);

        scheduler.Run(context);

        Assert.Equal(5f, Mutator.LastValue);
        Assert.Equal(0.5f, Mutator.LastDelta);
    }

    [Fact]
    public void StructuralChangesAreQueuedNotApplied()
    {
        var world = new World();
        var commands = new CommandBuffer(world);
        var scheduler = new SystemScheduler().Add(new Spawner());

        scheduler.Run(new FrameContext(world, commands, 0.016f, 0));

        Assert.Equal(0, world.Count);

        commands.Playback();

        Assert.Equal(1, world.Count);
    }

    [Fact]
    public void ResolvedOrderCanBeInspectedBeforeRunning()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler()
            .Add(new Recorder("b", log))
            .Add(new Recorder("a", log), before: ["b"], after: []);

        Assert.Equal(["a", "b"], scheduler.Systems.Select(system => system.Name));
        Assert.Equal(2, scheduler.Count);
    }

    [Fact]
    public void AddingASystemInvalidatesResolvedOrder()
    {
        var log = new List<string>();
        var scheduler = new SystemScheduler().Add(new Recorder("a", log));
        _ = scheduler.Systems;

        scheduler.Add(new Recorder("b", log), before: ["a"], after: []);

        Assert.Equal(["b", "a"], scheduler.Systems.Select(system => system.Name));
    }

    private static void RunAll(SystemScheduler scheduler)
    {
        var world = new World();
        scheduler.Run(new FrameContext(world, new CommandBuffer(world), 1f, 0));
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

    private sealed class Mutator : ISystem
    {
        public static int LastValue { get; private set; }

        public static float LastDelta { get; private set; }

        public string Name => "mutator";

        public void Update(in FrameContext context)
        {
            LastValue = (int)(context.Delta * 10f);
            LastDelta = context.Delta;
        }
    }

    private sealed class Spawner : ISystem
    {
        public string Name => "spawner";

        public void Update(in FrameContext context) => context.Commands.Create();
    }
}
