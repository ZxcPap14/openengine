using OpenEngine.Contracts.Modules;

namespace Fixture.Good;

/// <summary>
/// Writes lifecycle events to the file named by <c>OE_FIXTURE_LOG</c>. Used because the test
/// and the module live in different load contexts and cannot share static state.
/// </summary>
internal static class Trace
{
    public static void Write(string message)
    {
        var path = Environment.GetEnvironmentVariable("OE_FIXTURE_LOG");
        if (!string.IsNullOrEmpty(path))
        {
            File.AppendAllText(path, message + Environment.NewLine);
        }
    }
}

/// <summary>Records its lifecycle and does nothing else.</summary>
public sealed class GoodModule : IEngineModule
{
    public void Register(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Trace.Write("good.register");
    }

    public void Initialize(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Trace.Write("good.initialize");
    }
}

/// <summary>Registers a marker service so a dependent module can observe ordering.</summary>
public sealed class OrderA : IEngineModule
{
    public void Register(IModuleContext context)
    {
        Trace.Write("a.register");
        context.Services.Add("a.marker");
    }

    public void Initialize(IModuleContext context)
    {
        Trace.Write("a.initialize");
    }
}

/// <summary>Depends on <see cref="OrderA"/> and checks that its service is already visible.</summary>
public sealed class OrderB : IEngineModule
{
    public void Register(IModuleContext context)
    {
        Trace.Write("b.register");
    }

    public void Initialize(IModuleContext context)
    {
        var found = context.Services.TryGet<string>(out var marker);
        Trace.Write("b.initialize");
        Trace.Write(found && marker == "a.marker" ? "b.sawA" : "b.sawMissing");
    }
}

/// <summary>Not a module: used to check the loader refuses the wrong entry point.</summary>
public sealed class NotAModule
{
}

/// <summary>Fails during initialization.</summary>
public sealed class ThrowingModule : IEngineModule
{
    public void Register(IModuleContext context)
    {
        Trace.Write("throwing.register");
    }

    public void Initialize(IModuleContext context)
    {
        throw new InvalidOperationException("boom");
    }
}
