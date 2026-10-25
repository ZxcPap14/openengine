using OpenEngine.Core.Diagnostics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;
using OpenEngine.Runtime.Timing;

namespace OpenEngine.Runtime.Looping;

/// <summary>What one frame did.</summary>
/// <param name="FixedSteps">Simulation steps that ran.</param>
/// <param name="Alpha">Fraction of the next step already elapsed, for interpolation.</param>
public readonly record struct FrameReport(int FixedSteps, double Alpha);

/// <summary>
/// Frame loop with phases: input, fixed logic, fixed physics, variable update, late update.
/// </summary>
/// <remarks>
/// Fixed phases run a whole number of times per frame, so physics and gameplay do not depend on
/// the monitor refresh rate. Commands queued by a phase are applied before the next phase starts,
/// which is why a system can spawn an entity and have physics see it in the same frame.
/// </remarks>
public sealed class GameLoop
{
    private readonly FixedStepClock _clock;
    private readonly FrameProfiler? _profiler;

    /// <summary>Creates a loop over the given world.</summary>
    /// <param name="world">World the systems operate on.</param>
    /// <param name="fixedDelta">Length of one simulation step in seconds.</param>
    /// <param name="maxStepsPerCall">Cap on catch-up steps per frame.</param>
    /// <param name="profiler">
    /// Optional frame profiler: the loop measures itself, its phases and every system into it.
    /// Disabled profiler costs nothing; a null one skips even the calls.
    /// </param>
    public GameLoop(
        World world,
        double fixedDelta = 1d / 60d,
        int maxStepsPerCall = FixedStepClock.DefaultMaxStepsPerCall,
        FrameProfiler? profiler = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        World = world;
        Commands = new CommandBuffer(world);
        _clock = new FixedStepClock(fixedDelta, maxStepsPerCall);
        _profiler = profiler;
    }

    /// <summary>World the loop operates on.</summary>
    public World World { get; }

    /// <summary>Command buffer used by every phase.</summary>
    public CommandBuffer Commands { get; }

    /// <summary>Runs once per frame, before simulation.</summary>
    public SystemScheduler Input { get; } = new();

    /// <summary>Runs once per fixed step, before physics.</summary>
    public SystemScheduler Logic { get; } = new();

    /// <summary>Runs once per fixed step, after logic.</summary>
    public SystemScheduler Physics { get; } = new();

    /// <summary>Runs once per frame with the variable delta.</summary>
    public SystemScheduler Update { get; } = new();

    /// <summary>Runs once per frame after <see cref="Update"/>.</summary>
    public SystemScheduler Late { get; } = new();

    /// <summary>Number of completed fixed steps.</summary>
    public long Tick => _clock.Tick;

    /// <summary>Steps dropped because the frame took too long.</summary>
    public long DroppedSteps => _clock.DroppedSteps;

    /// <summary>The profiler this loop feeds, or null when the loop was created without one.</summary>
    public FrameProfiler? Profiler => _profiler;

    /// <summary>Runs one frame.</summary>
    /// <param name="frameDelta">Wall time since the previous frame in seconds.</param>
    /// <param name="elapsed">Seconds since start, used by the variable phases.</param>
    public FrameReport RunFrame(double frameDelta, double elapsed = 0)
    {
        _profiler?.FrameBegin();
        var steps = _clock.Advance(frameDelta);
        var fixedDelta = (float)_clock.FixedDelta;

        RunPhase(Input, (float)frameDelta, elapsed, "input");

        for (var i = 0; i < steps; i++)
        {
            var stepTime = (_clock.Tick - steps + i + 1) * _clock.FixedDelta;
            RunPhase(Logic, fixedDelta, stepTime, "logic");
            RunPhase(Physics, fixedDelta, stepTime, "physics");
        }

        RunPhase(Update, (float)frameDelta, elapsed, "update");
        RunPhase(Late, (float)frameDelta, elapsed, "late");

        _profiler?.NoteDroppedSteps(_clock.DroppedSteps);
        _profiler?.FrameEnd();
        return new FrameReport(steps, _clock.Alpha);
    }

    private void RunPhase(SystemScheduler scheduler, float delta, double elapsed, string phaseName)
    {
        if (scheduler.Count == 0)
        {
            return;
        }

        long start = 0;
        if (_profiler is { Enabled: true })
        {
            start = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        scheduler.Run(new FrameContext(World, Commands, delta, elapsed), _profiler);
        if (!Commands.IsEmpty)
        {
            Commands.Playback();
        }

        if (start != 0)
        {
            _profiler!.SamplePhase(phaseName, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
    }
}
