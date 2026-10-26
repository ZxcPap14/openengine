namespace OpenEngine.Scripting.Lua;

using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

/// <summary>
/// A MoonSharp interpreter locked to the engine's whitelist (design.md §8.2): base Lua, math,
/// string, table, bit32 and error handling. There is no io, os, debug, load or dynamic evaluation,
/// and no access to the host's CLR types — scripts only see what the host exposes. Every call runs
/// under an instruction budget, so a runaway script costs one frame, not the game.
/// </summary>
public sealed class LuaSandbox
{
    /// <summary>Default instruction budget applied to every call.</summary>
    public const long DefaultInstructionBudget = 1_000_000;

    private readonly InstructionBudgetGuard _guard;

    /// <summary>Creates the sandbox with the given per-call instruction budget.</summary>
    public LuaSandbox(long instructionBudget = DefaultInstructionBudget)
    {
        Lua = new Script(
            CoreModules.Basic
            | CoreModules.GlobalConsts
            | CoreModules.Math
            | CoreModules.String
            | CoreModules.Table
            | CoreModules.TableIterators
            | CoreModules.Bit32
            | CoreModules.ErrorHandling);
        Lua.DebuggerEnabled = true;
        _guard = new InstructionBudgetGuard(instructionBudget);
        Lua.AttachDebugger(_guard);
    }

    /// <summary>The interpreter; only the sandbox and the host drive it.</summary>
    internal Script Lua { get; }

    /// <summary>The script globals: handlers, the api table, exposed delegates.</summary>
    internal Table Globals => Lua.Globals;

    /// <summary>Instruction budget applied to every <see cref="TryCall"/>. Lower it for tighter frames.</summary>
    public long InstructionBudget
    {
        get => _guard.Budget;
        set => _guard.Budget = value;
    }

    /// <summary>
    /// Compiles and runs a chunk, defining its globals. Syntax errors throw: they are load-time
    /// bugs, not per-frame faults. The budget guard resets here too — the budget is per call.
    /// </summary>
    public void Load(string source, string chunkName)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        _guard.Reset();
        Lua.DoString(source, null, chunkName);
    }

    /// <summary>
    /// Calls a function under the instruction budget. Script faults — runtime errors, budget
    /// overruns, exceptions from exposed C# code — are captured and reported instead of reaching
    /// the game frame.
    /// </summary>
    /// <returns>True when the call completed and <paramref name="result"/> holds its value.</returns>
    public bool TryCall(DynValue function, DynValue[] args, out DynValue? result, out string? error)
    {
        ArgumentNullException.ThrowIfNull(function);
        _guard.Reset();
        try
        {
            result = Lua.Call(function, args);
            error = null;
            return true;
        }
        catch (InterpreterException ex)
        {
            result = null;
            error = ex.DecoratedMessage;
            return false;
        }
        catch (Exception ex)
        {
            // Faults from exposed C# code arrive unwrapped through the interpreter; capture them
            // like script errors — a broken api callback costs a frame, not the game.
            result = null;
            error = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    /// <summary>Runs a fragment and returns its value; for tests and diagnostics, not the frame path.</summary>
    public DynValue Eval(string source)
    {
        _guard.Reset();
        return Lua.DoString(source, null, "eval");
    }

    /// <summary>
    /// Counts instructions through the debugger hook and aborts when the budget is spent.
    /// IsPauseRequested runs once per instruction while the debugger is attached; GetAction is
    /// entered only after it returns true, so the steady-frame cost is one virtual call and a
    /// counter increment.
    /// </summary>
    private sealed class InstructionBudgetGuard(long budget) : IDebugger
    {
        private long _count;

        public long Budget { get; set; } = budget;

        public void Reset() => _count = 0;

        public bool IsPauseRequested() => ++_count > Budget;

        public DebuggerAction GetAction(int instructionPtr, SourceRef sourceRef)
        {
            if (_count > Budget)
            {
                throw new ScriptRuntimeException($"script instruction budget of {Budget} exceeded");
            }

            return new DebuggerAction { Action = DebuggerAction.ActionType.Run };
        }

        public DebuggerCaps GetDebuggerCaps() => DebuggerCaps.HasLineBasedBreakpoints;

        public List<DynamicExpression> GetWatchItems() => [];

        public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

        public void SetByteCode(string[] byteCode) { }

        public void SetDebugService(DebugService service) { }

        public void SetSourceCode(SourceCode sourceCode) { }

        public void SignalExecutionEnded() { }

        public bool SignalRuntimeException(ScriptRuntimeException exception) => false;

        public void Update(WatchType watchType, IEnumerable<WatchItem> items) { }
    }
}
