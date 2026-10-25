namespace OpenEngine.Core.Diagnostics;

using System.Diagnostics;

/// <summary>One phase of the last frame, as the profiler reports it.</summary>
/// <param name="Phase">Phase name: input, logic, physics, update or late.</param>
/// <param name="Ms">Time the phase took; fixed phases sum over all steps of the frame.</param>
public sealed record PhaseSample(string Phase, double Ms);

/// <summary>One system of the last frame, as the profiler reports it.</summary>
/// <param name="Name">Stable system name.</param>
/// <param name="Module">Module the system is attributed to, or null when unscoped.</param>
/// <param name="Ms">Time the system took; fixed-phase systems sum over all steps of the frame.</param>
public sealed record SystemSample(string Name, string? Module, double Ms);

/// <summary>One module's share of the last frame against its declared budget.</summary>
/// <param name="Module">Module id.</param>
/// <param name="Ms">Sum of the module's systems this frame.</param>
/// <param name="BudgetMs">Declared budget, or null when none was set.</param>
public sealed record ModuleSample(string Module, double Ms, double? BudgetMs);

/// <summary>What the profiler saw over its window.</summary>
/// <param name="LastFrameMs">Duration of the most recent frame.</param>
/// <param name="FrameP50Ms">Median frame duration over the window.</param>
/// <param name="FrameP99Ms">99th percentile of frame duration over the window; the manifest budget is 20 ms.</param>
/// <param name="LastFrameAllocatedBytes">Bytes the frame allocated on its thread.</param>
/// <param name="FrameAllocP99Bytes">99th percentile of per-frame allocations over the window.</param>
/// <param name="DroppedSteps">Fixed steps dropped since start because frames ran long.</param>
/// <param name="Phases">Phase breakdown of the last frame.</param>
/// <param name="Systems">Per-system breakdown of the last frame, slowest first.</param>
/// <param name="Modules">Per-module breakdown of the last frame against budgets.</param>
/// <param name="Warnings">
/// Modules over budget two frames in a row — the rule of design §2.2. A warning clears itself
/// once the module is back inside its budget.
/// </param>
public sealed record FrameProfilerReport(
    double LastFrameMs,
    double FrameP50Ms,
    double FrameP99Ms,
    double LastFrameAllocatedBytes,
    double FrameAllocP99Bytes,
    long DroppedSteps,
    IReadOnlyList<PhaseSample> Phases,
    IReadOnlyList<SystemSample> Systems,
    IReadOnlyList<ModuleSample> Modules,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Frame timings for the whole loop: phases, individual systems, module attribution against
/// declared budgets, per-frame allocations and the frame-time percentiles.
/// </summary>
/// <remarks>
/// <para>
/// Lives in the core, not in the contracts — there is one implementation, and the engine rule
/// "two implementations or it is not an interface" does not apply (the precedent is the input
/// actions). Disabled it costs nothing: every sample method returns before touching a timer.
/// Enabled, a steady frame writes into preallocated arrays only — the zero-allocation invariant
/// of the frame budget therefore covers the profiler itself, and the tests hold it to that.
/// </para>
/// <para>
/// Systems are attributed to modules through <see cref="OpenEngine.Core.Systems.IModuleScoped"/>:
/// a module's system type implements both interfaces, and the profiler sums per module id.
/// Budgets follow design §2.2 — the profiler shows a module's contribution on its own line and
/// warns when the budget is exceeded two frames in a row.
/// </para>
/// </remarks>
public sealed class FrameProfiler
{
    /// <summary>Frames kept for percentiles: 600 is ten seconds at 60 Hz.</summary>
    public const int WindowSize = 600;

    private const int PhaseCount = 5;

    private readonly double[] _frameMs = new double[WindowSize];
    private readonly double[] _frameAllocatedBytes = new double[WindowSize];
    private readonly double[] _phaseAccumulator = new double[PhaseCount];
    private readonly double[] _phaseLast = new double[PhaseCount];
    private readonly double[] _percentileScratch = new double[WindowSize];

    private readonly Dictionary<string, int> _systemIndex = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _moduleIndex = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _moduleBudgets = new(StringComparer.Ordinal);
    private readonly List<string> _systemNames = [];
    private readonly List<string?> _systemModules = [];
    private double[] _systemAccumulator = new double[16];
    private double[] _systemLast = new double[16];
    private double[] _moduleAccumulator = new double[8];
    private double[] _moduleLast = new double[8];
    private int[] _moduleOverFrames = new int[8];

    private bool _enabled;
    private bool _frameOpen;
    private int _frameCount;
    private long _frameStart;
    private long _allocationStart;
    private long _droppedSteps;

    /// <summary>Turns sampling on and off. Enabling or disabling clears everything collected.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled != value)
            {
                _enabled = value;
                Reset();
            }
        }
    }

    /// <summary>Fixed steps dropped by the loop, mirrored here by the host.</summary>
    public long DroppedSteps => _droppedSteps;

    /// <summary>Number of distinct systems seen since the last reset.</summary>
    public int SystemCount => _systemNames.Count;

    /// <summary>Declared budget of a module, in milliseconds per frame; null removes it.</summary>
    public void SetModuleBudget(string module, double? budgetMs)
    {
        ArgumentException.ThrowIfNullOrEmpty(module);
        if (budgetMs is { } budget)
        {
            _moduleBudgets[module] = budget;
        }
        else
        {
            _moduleBudgets.Remove(module);
        }
    }

    /// <summary>Clears everything collected so far.</summary>
    public void Reset()
    {
        _frameCount = 0;
        _frameOpen = false;
        _droppedSteps = 0;
        Array.Clear(_phaseAccumulator);
        Array.Clear(_phaseLast);
        Array.Clear(_systemAccumulator);
        Array.Clear(_systemLast);
        Array.Clear(_moduleAccumulator);
        Array.Clear(_moduleLast);
        Array.Clear(_moduleOverFrames);
    }

    /// <summary>Marks the start of a frame; pair with <see cref="FrameEnd"/>.</summary>
    public void FrameBegin()
    {
        if (!_enabled)
        {
            return;
        }

        _frameStart = Stopwatch.GetTimestamp();
        _allocationStart = GC.GetAllocatedBytesForCurrentThread();
        _frameOpen = true;
    }

    /// <summary>Closes the frame opened by <see cref="FrameBegin"/> and records it.</summary>
    public void FrameEnd()
    {
        if (!_enabled || !_frameOpen)
        {
            _frameOpen = false;
            return;
        }

        var ms = Stopwatch.GetElapsedTime(_frameStart).TotalMilliseconds;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - _allocationStart;
        _frameOpen = false;

        var slot = _frameCount % WindowSize;
        _frameMs[slot] = ms;
        _frameAllocatedBytes[slot] = allocated;
        _frameCount++;

        Publish(_systemAccumulator, _systemLast, _systemNames.Count);
        Publish(_moduleAccumulator, _moduleLast, _moduleIndex.Count);
        Publish(_phaseAccumulator, _phaseLast, PhaseCount);
        CheckModuleBudgets();
    }

    /// <summary>Records a phase's time; fixed phases sum over all steps of the frame.</summary>
    public void SamplePhase(string phase, double ms)
    {
        if (!_enabled)
        {
            return;
        }

        _phaseAccumulator[PhaseIndexOf(phase)] += ms;
    }

    /// <summary>Records one system run; a system in a fixed phase sums over all steps of the frame.</summary>
    public void SampleSystem(string name, string? module, double ms)
    {
        if (!_enabled)
        {
            return;
        }

        var slot = SystemSlot(name, module);
        _systemAccumulator[slot] += ms;
        if (module is not null)
        {
            _moduleAccumulator[ModuleSlot(module)] += ms;
        }
    }

    /// <summary>Mirrors the loop's dropped-step counter; the report shows the total.</summary>
    public void NoteDroppedSteps(long droppedSteps)
    {
        if (!_enabled)
        {
            return;
        }

        _droppedSteps = droppedSteps;
    }

    /// <summary>Builds the report; allocates, so hosts call it at display rate, not per system.</summary>
    public FrameProfilerReport Report()
    {
        var frames = System.Math.Min(_frameCount, WindowSize);
        var phases = new List<PhaseSample>(PhaseCount);
        for (var i = 0; i < PhaseCount; i++)
        {
            phases.Add(new PhaseSample(PhaseName(i), _phaseLast[i]));
        }

        var systems = new List<SystemSample>(_systemNames.Count);
        for (var i = 0; i < _systemNames.Count; i++)
        {
            systems.Add(new SystemSample(_systemNames[i], _systemModules[i], _systemLast[i]));
        }

        systems.Sort((left, right) => right.Ms.CompareTo(left.Ms));

        var modules = new List<ModuleSample>(_moduleIndex.Count);
        foreach (var pair in _moduleIndex)
        {
            modules.Add(new ModuleSample(
                pair.Key,
                _moduleLast[pair.Value],
                _moduleBudgets.TryGetValue(pair.Key, out var budget) ? budget : null));
        }

        modules.Sort((left, right) => right.Ms.CompareTo(left.Ms));

        return new FrameProfilerReport(
            _frameCount > 0 ? _frameMs[(_frameCount - 1) % WindowSize] : 0,
            Percentile(_frameMs, frames, 0.5),
            Percentile(_frameMs, frames, 0.99),
            _frameCount > 0 ? _frameAllocatedBytes[(_frameCount - 1) % WindowSize] : 0,
            Percentile(_frameAllocatedBytes, frames, 0.99),
            _droppedSteps,
            phases,
            systems,
            modules,
            CollectWarnings());
    }

    /// <summary>Feeds one synthetic frame; tests use it to build known windows.</summary>
    internal void InjectFrame(double ms, double allocatedBytes)
    {
        var slot = _frameCount % WindowSize;
        _frameMs[slot] = ms;
        _frameAllocatedBytes[slot] = allocatedBytes;
        _frameCount++;
    }

    private static int PhaseIndexOf(string phase) => phase switch
    {
        "input" => 0,
        "logic" => 1,
        "physics" => 2,
        "update" => 3,
        "late" => 4,
        _ => throw new ArgumentException($"Unknown phase '{phase}'.", nameof(phase)),
    };

    private static string PhaseName(int index) => index switch
    {
        0 => "input",
        1 => "logic",
        2 => "physics",
        3 => "update",
        _ => "late",
    };

    private int SystemSlot(string name, string? module)
    {
        if (_systemIndex.TryGetValue(name, out var slot))
        {
            return slot;
        }

        slot = _systemNames.Count;
        _systemIndex[name] = slot;
        _systemNames.Add(name);
        _systemModules.Add(module);
        if (slot == _systemAccumulator.Length)
        {
            _systemAccumulator = Grow(_systemAccumulator);
            _systemLast = Grow(_systemLast);
        }

        return slot;
    }

    private int ModuleSlot(string module)
    {
        if (_moduleIndex.TryGetValue(module, out var slot))
        {
            return slot;
        }

        slot = _moduleIndex.Count;
        _moduleIndex[module] = slot;
        if (slot == _moduleAccumulator.Length)
        {
            _moduleAccumulator = Grow(_moduleAccumulator);
            _moduleLast = Grow(_moduleLast);
            _moduleOverFrames = Grow(_moduleOverFrames);
        }

        return slot;
    }

    private static void Publish(double[] accumulator, double[] last, int count)
    {
        for (var i = 0; i < count && i < accumulator.Length; i++)
        {
            last[i] = accumulator[i];
        }

        Array.Clear(accumulator);
    }

    private void CheckModuleBudgets()
    {
        foreach (var pair in _moduleBudgets)
        {
            var slot = _moduleIndex.TryGetValue(pair.Key, out var index) ? index : -1;
            if (slot < 0)
            {
                continue;
            }

            _moduleOverFrames[slot] = _moduleLast[slot] > pair.Value ? _moduleOverFrames[slot] + 1 : 0;
        }
    }

    private List<string> CollectWarnings()
    {
        var warnings = new List<string>();
        foreach (var pair in _moduleBudgets)
        {
            if (_moduleIndex.TryGetValue(pair.Key, out var slot) && _moduleOverFrames[slot] >= 2)
            {
                warnings.Add(
                    $"module '{pair.Key}' exceeded its {pair.Value} ms budget for {_moduleOverFrames[slot]} frames in a row");
            }
        }

        return warnings;
    }

    private double Percentile(double[] ring, int count, double quantile)
    {
        if (count == 0)
        {
            return 0;
        }

        Array.Copy(ring, _percentileScratch, count);
        Array.Sort(_percentileScratch, 0, count);
        var index = System.Math.Clamp((int)System.Math.Ceiling(quantile * count) - 1, 0, count - 1);
        return _percentileScratch[index];
    }

    private static T[] Grow<T>(T[] source)
    {
        var grown = new T[source.Length * 2];
        Array.Copy(source, grown, source.Length);
        return grown;
    }
}
