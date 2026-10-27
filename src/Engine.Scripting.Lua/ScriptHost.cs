namespace OpenEngine.Scripting.Lua;

using System.Text;
using MoonSharp.Interpreter;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;

/// <summary>
/// Entity identity as scripts see it: an opaque value that survives being passed around Lua
/// tables. The host resolves it against the live world, so a stale handle is a captured error,
/// never a wrong-entity write.
/// </summary>
public readonly struct ScriptEntity
{
    internal ScriptEntity(Entity entity)
    {
        Index = entity.Index;
        Generation = entity.Generation;
    }

    /// <summary>World slot index.</summary>
    public uint Index { get; }

    /// <summary>Slot generation at the time the handle was made.</summary>
    public uint Generation { get; }

    /// <inheritdoc />
    public override string ToString() => $"entity({Index}:{Generation})";

    internal Entity ToEntity() => new(Index, Generation);
}

/// <summary>A script fault captured during one frame: the handler that failed and the interpreter's message.</summary>
public readonly record struct ScriptError(string Handler, string Message);

/// <summary>Reads handed to a snapshot filler each frame: the world and the table scripts will see.</summary>
/// <remarks>
/// Snapshot tables are reused between frames. Keys written through this context are cleared before
/// the next refill, so a stale entry never leaks into a new frame.
/// </remarks>
public readonly struct SnapshotContext(World world, Table table, HashSet<string> keys)
{
    /// <summary>The world as of this frame; read it to fill the snapshot.</summary>
    public World World { get; } = world;

    private readonly Table _table = table;
    private readonly HashSet<string> _keys = keys;

    /// <summary>Writes a number under a string key.</summary>
    public void PutNumber(string key, double value)
    {
        _table.Set(key, DynValue.NewNumber(value));
        _keys.Add(key);
    }

    /// <summary>Writes an entity identity scripts can pass back to api functions.</summary>
    public void PutEntity(string key, Entity entity)
    {
        _table.Set(key, UserData.Create(new ScriptEntity(entity)));
        _keys.Add(key);
    }

    /// <summary>Writes a nested table; the filler owns its lifetime and must reuse it across frames.</summary>
    public void PutTable(string key, Table value)
    {
        _table.Set(key, DynValue.NewTable(value));
        _keys.Add(key);
    }
}

/// <summary>
/// Runs Lua handlers as one engine system: refills snapshot tables from the world, calls every
/// registered handler with (delta, elapsed), and captures script faults per frame instead of
/// letting them reach the game. Writes a script queues go through the frame's CommandBuffer and
/// apply at the phase boundary, exactly like a native system's.
/// </summary>
public sealed class ScriptHost : ISystem, IModuleScoped
{
    /// <summary>Default system name for ordering constraints.</summary>
    public const string DefaultSystemName = "scripts";

    /// <summary>Default module attribution for the profiler.</summary>
    public const string DefaultModuleId = "scripting";

    static ScriptHost() => UserData.RegisterType<ScriptEntity>();

    private readonly LuaSandbox _sandbox;
    private readonly Table _api;
    private readonly Table _snapshotRoot;
    private readonly List<string> _handlers = [];
    private readonly Dictionary<string, Snapshot> _snapshots = [];
    private readonly List<ScriptError> _errors = [];
    private WatchedSource? _watched;
    private World? _world;
    private CommandBuffer? _commands;

    /// <summary>Creates the host on top of a sandbox.</summary>
    public ScriptHost(LuaSandbox sandbox, string systemName = DefaultSystemName, string moduleId = DefaultModuleId)
    {
        _sandbox = sandbox;
        Name = systemName;
        ModuleId = moduleId;
        _snapshotRoot = new Table(sandbox.Lua);
        sandbox.Globals.Set("snapshot", DynValue.NewTable(_snapshotRoot));

        _api = new Table(sandbox.Lua);
        _api.Set("destroy", DynValue.FromObject(sandbox.Lua, new Action<ScriptEntity>(DestroyEntity)));
        sandbox.Globals.Set("api", DynValue.NewTable(_api));
    }

    /// <summary>System name used by ordering constraints.</summary>
    public string Name { get; }

    /// <summary>Module attribution for the profiler.</summary>
    public string ModuleId { get; }

    /// <summary>Faults captured during the last <see cref="Update"/>; empty when every handler ran clean.</summary>
    public IReadOnlyList<ScriptError> Errors => _errors;

    /// <summary>Successful hot reloads since the start; a failed reload keeps the old chunk and is not counted.</summary>
    public int ReloadCount { get; private set; }

    /// <summary>Compiles and runs a game chunk; its globals are the handlers. Syntax errors throw.</summary>
    public void Load(string source, string chunkName) => _sandbox.Load(source, chunkName);

    /// <summary>
    /// Loads a chunk from a file and watches it: every frame the file's write time is polled, and
    /// a changed hash reloads the chunk in place. Handlers keep working by name — the reloaded
    /// chunk defines them again (design §8.2). A broken reload is a captured error and the old
    /// chunk keeps running until a valid version lands.
    /// </summary>
    public void LoadWatched(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var chunkName = Path.GetFileName(path);
        var source = File.ReadAllText(path);
        _sandbox.Load(source, chunkName);
        _watched = new WatchedSource(path, chunkName, HashSource(source), File.GetLastWriteTimeUtc(path));
    }

    /// <summary>Registers a global function to call each frame, in registration order. Duplicates and unknown names throw.</summary>
    public void RegisterHandler(string functionName)
    {
        if (_handlers.Contains(functionName))
        {
            throw new InvalidOperationException($"Handler '{functionName}' is already registered.");
        }

        if (_sandbox.Globals.Get(functionName).Type != DataType.Function)
        {
            throw new InvalidOperationException($"'{functionName}' is not a function in the script globals.");
        }

        _handlers.Add(functionName);
    }

    /// <summary>
    /// Exposes a C# delegate to scripts under a global name. Expose only primitives and closures
    /// over engine services — never the world itself: writes must go through the command buffer.
    /// </summary>
    public void Expose(string name, Delegate function) =>
        _sandbox.Globals.Set(name, DynValue.FromObject(_sandbox.Lua, function));

    /// <summary>Exposes a C# delegate under <c>api.NAME</c> — the script-visible write surface.</summary>
    public void ExposeApi(string name, Delegate function) =>
        _api.Set(name, DynValue.FromObject(_sandbox.Lua, function));

    /// <summary>Defines a named snapshot: a table under <c>snapshot.NAME</c>, refilled every frame before handlers run.</summary>
    public void DefineSnapshot(string name, Action<SnapshotContext> fill)
    {
        if (_snapshots.ContainsKey(name))
        {
            throw new InvalidOperationException($"Snapshot '{name}' is already defined.");
        }

        var table = new Table(_sandbox.Lua);
        _snapshotRoot.Set(name, DynValue.NewTable(table));
        _snapshots.Add(name, new Snapshot(table, fill));
    }

    /// <summary>One scripted step: hot-reload check, refresh snapshots, call every handler, capture faults.</summary>
    public void Update(in FrameContext context)
    {
        _world = context.World;
        _commands = context.Commands;
        _errors.Clear();
        CheckReload();

        foreach (var snapshot in _snapshots.Values)
        {
            snapshot.Clear();
        }

        foreach (var snapshot in _snapshots.Values)
        {
            snapshot.Fill(context.World);
        }

        var args = new DynValue[] { DynValue.NewNumber(context.Delta), DynValue.NewNumber(context.Elapsed) };
        foreach (var handler in _handlers)
        {
            var function = _sandbox.Globals.Get(handler);
            if (function.Type != DataType.Function)
            {
                _errors.Add(new ScriptError(handler, $"'{handler}' is not a function in the script globals."));
                continue;
            }

            if (!_sandbox.TryCall(function, args, out _, out var error))
            {
                _errors.Add(new ScriptError(handler, error!));
            }
        }
    }

    /// <summary>Resolves a script entity handle against the live world; throws when stale or outside a frame.</summary>
    public Entity Resolve(ScriptEntity handle)
    {
        if (_world is null)
        {
            throw new InvalidOperationException("Script entities resolve only during a frame.");
        }

        var entity = handle.ToEntity();
        if (!_world.IsAlive(entity))
        {
            throw new InvalidOperationException($"{handle} is not alive in this world.");
        }

        return entity;
    }

    private void DestroyEntity(ScriptEntity entity) => _commands!.Destroy(Resolve(entity));

    private void CheckReload()
    {
        if (_watched is null)
        {
            return;
        }

        var writeTime = File.GetLastWriteTimeUtc(_watched.Path);
        if (writeTime == _watched.LastWriteTimeUtc)
        {
            return;
        }

        _watched.LastWriteTimeUtc = writeTime;
        string source;
        try
        {
            source = File.ReadAllText(_watched.Path);
        }
        catch (Exception ex)
        {
            _errors.Add(new ScriptError("reload", $"{ex.GetType().Name}: {ex.Message}"));
            return;
        }

        var hash = HashSource(source);
        if (hash == _watched.Hash)
        {
            return;
        }

        try
        {
            _sandbox.Load(source, _watched.ChunkName);
            _watched.Hash = hash;
            ReloadCount++;
        }
        catch (SyntaxErrorException ex)
        {
            // The old chunk keeps running; the fault surfaces in this frame's errors.
            _errors.Add(new ScriptError("reload", ex.DecoratedMessage));
        }
    }

    private static ulong HashSource(string source)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(source))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }

        return hash;
    }

    private sealed class WatchedSource(string path, string chunkName, ulong hash, DateTime lastWriteTimeUtc)
    {
        public string Path { get; } = path;

        public string ChunkName { get; } = chunkName;

        public ulong Hash { get; set; } = hash;

        public DateTime LastWriteTimeUtc { get; set; } = lastWriteTimeUtc;
    }

    private sealed class Snapshot(Table table, Action<SnapshotContext> fill)
    {
        private readonly Table _table = table;
        private readonly HashSet<string> _keys = [];
        private readonly Action<SnapshotContext> _fill = fill;

        public void Clear()
        {
            foreach (var key in _keys)
            {
                _table.Set(key, DynValue.Nil);
            }

            _keys.Clear();
        }

        public void Fill(World world) => _fill(new SnapshotContext(world, _table, _keys));
    }
}
