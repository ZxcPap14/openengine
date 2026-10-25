namespace OpenEngine.Core.Systems;

using System.Diagnostics;
using OpenEngine.Core.Diagnostics;
using OpenEngine.Core.ECS;

/// <summary>Data a system reads and writes during one step.</summary>
public readonly ref struct FrameContext
{
    /// <summary>Creates a context for one step.</summary>
    /// <param name="world">World the systems operate on.</param>
    /// <param name="commands">Buffer for structural changes, played back at the phase boundary.</param>
    /// <param name="delta">Step length in seconds.</param>
    /// <param name="elapsed">Seconds since the engine started.</param>
    public FrameContext(World world, CommandBuffer commands, float delta, double elapsed)
    {
        World = world;
        Commands = commands;
        Delta = delta;
        Elapsed = elapsed;
    }

    /// <summary>World the systems operate on.</summary>
    public World World { get; }

    /// <summary>Buffer for structural changes.</summary>
    public CommandBuffer Commands { get; }

    /// <summary>Step length in seconds.</summary>
    public float Delta { get; }

    /// <summary>Seconds since start.</summary>
    public double Elapsed { get; }
}

/// <summary>
/// One unit of game logic. Systems write structural changes to the command buffer instead of
/// mutating the world mid-iteration.
/// </summary>
public interface ISystem
{
    /// <summary>Stable name used by ordering constraints; must be unique inside a scheduler.</summary>
    string Name { get; }

    /// <summary>Runs one step.</summary>
    void Update(in FrameContext context);
}

/// <summary>
/// Runs systems in a deterministic order.
/// </summary>
/// <remarks>
/// <para>
/// Order comes from two sources: registration order and <c>before</c>/<c>after</c> constraints.
/// Constraints are resolved with Kahn's algorithm, and whenever several systems are ready the one
/// registered first runs first. The same graph therefore always produces the same order, and a
/// cycle is reported with the names that form it instead of producing a random order.
/// </para>
/// <para>
/// A constraint that names an unknown system is an error: silently ignoring it would turn a typo
/// into an ordering bug that only shows up as a physics glitch much later.
/// </para>
/// </remarks>
public sealed class SystemScheduler
{
    private readonly List<Entry> _entries = [];
    private ISystem[]? _resolved;
    private string?[]? _resolvedModules;

    /// <summary>Number of registered systems.</summary>
    public int Count => _entries.Count;

    /// <summary>Systems in the order they will run.</summary>
    public IReadOnlyList<ISystem> Systems => _resolved ??= Resolve();

    /// <summary>Module attribution per system, aligned with <see cref="Systems"/>.</summary>
    public IReadOnlyList<string?> Modules
    {
        get
        {
            if (_resolved is null)
            {
                _resolved = Resolve();
            }

            return _resolvedModules!;
        }
    }

    /// <summary>Adds a system that must run after the named ones.</summary>
    /// <param name="system">System to add.</param>
    /// <param name="after">Names of systems that must run first.</param>
    public SystemScheduler Add(ISystem system, params string[] after) => Add(system, [], after);

    /// <summary>Adds a system with both kinds of constraints.</summary>
    /// <param name="system">System to add.</param>
    /// <param name="before">Names of systems that must run after this one.</param>
    /// <param name="after">Names of systems that must run before this one.</param>
    public SystemScheduler Add(ISystem system, string[] before, string[] after)
    {
        ArgumentNullException.ThrowIfNull(system);
        ArgumentException.ThrowIfNullOrEmpty(system.Name);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (_entries.Any(entry => entry.System.Name == system.Name))
        {
            throw new InvalidOperationException($"A system named '{system.Name}' is already registered.");
        }

        _entries.Add(new Entry(system, before, after, system is IModuleScoped scoped ? scoped.ModuleId : null));
        _resolved = null;
        _resolvedModules = null;
        return this;
    }

    /// <summary>Runs every system once, in the resolved order.</summary>
    public void Run(in FrameContext context) => Run(context, null);

    /// <summary>
    /// Runs every system once, in the resolved order, sampling each system into the profiler.
    /// </summary>
    /// <remarks>
    /// Without a profiler this is the plain loop — not a single timer read. With one, each system
    /// is wrapped in a QPC read (~20 ns); the sample writes into the profiler's preallocated
    /// arrays, so the zero-allocation invariant of the frame holds.
    /// </remarks>
    public void Run(in FrameContext context, FrameProfiler? profiler)
    {
        var systems = Systems;
        if (profiler is null || !profiler.Enabled)
        {
            for (var i = 0; i < systems.Count; i++)
            {
                systems[i].Update(context);
            }

            return;
        }

        var modules = Modules;
        for (var i = 0; i < systems.Count; i++)
        {
            var start = Stopwatch.GetTimestamp();
            systems[i].Update(context);
            profiler.SampleSystem(systems[i].Name, modules[i], Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
    }

    private ISystem[] Resolve()
    {
        var indexByName = new Dictionary<string, int>(_entries.Count, StringComparer.Ordinal);
        for (var i = 0; i < _entries.Count; i++)
        {
            indexByName.Add(_entries[i].System.Name, i);
        }

        var outgoing = new List<int>[_entries.Count];
        var incoming = new int[_entries.Count];
        var edges = new HashSet<(int From, int To)>();
        for (var i = 0; i < outgoing.Length; i++)
        {
            outgoing[i] = [];
        }

        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            foreach (var name in entry.After)
            {
                var dependency = IndexOf(indexByName, name, entry.System.Name, "after");
                AddEdge(dependency, i, outgoing, incoming, edges);
            }

            foreach (var name in entry.Before)
            {
                var dependent = IndexOf(indexByName, name, entry.System.Name, "before");
                AddEdge(i, dependent, outgoing, incoming, edges);
            }
        }

        var ready = new SortedSet<int>();
        for (var i = 0; i < incoming.Length; i++)
        {
            if (incoming[i] == 0)
            {
                ready.Add(i);
            }
        }

        var order = new ISystem[_entries.Count];
        var moduleIds = new string?[_entries.Count];
        var written = 0;
        while (ready.Count > 0)
        {
            var current = ready.Min;
            ready.Remove(current);
            order[written] = _entries[current].System;
            moduleIds[written] = _entries[current].ModuleId;
            written++;

            foreach (var next in outgoing[current])
            {
                incoming[next]--;
                if (incoming[next] == 0)
                {
                    ready.Add(next);
                }
            }
        }

        if (written != order.Length)
        {
            var stuck = Enumerable.Range(0, _entries.Count).Where(i => incoming[i] > 0).Select(i => _entries[i].System.Name);
            throw new InvalidOperationException(
                $"System order has a cycle: {string.Join(" -> ", stuck)}.");
        }

        _resolvedModules = moduleIds;
        return order;
    }

    private static int IndexOf(Dictionary<string, int> indexByName, string name, string owner, string relation)
    {
        if (!indexByName.TryGetValue(name, out var index))
        {
            throw new InvalidOperationException(
                $"System '{owner}' declares '{relation} {name}', but no system with that name is registered.");
        }

        return index;
    }

    private static void AddEdge(int from, int to, List<int>[] outgoing, int[] incoming, HashSet<(int, int)> edges)
    {
        if (from == to)
        {
            throw new InvalidOperationException("A system cannot be ordered before or after itself.");
        }

        if (!edges.Add((from, to)))
        {
            return;
        }

        outgoing[from].Add(to);
        incoming[to]++;
    }

    private readonly record struct Entry(ISystem System, string[] Before, string[] After, string? ModuleId);
}
