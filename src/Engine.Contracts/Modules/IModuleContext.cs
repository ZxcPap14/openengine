using System.Diagnostics.CodeAnalysis;

namespace OpenEngine.Contracts.Modules;

/// <summary>Everything a module may use while registering and initializing.</summary>
public interface IModuleContext
{
    /// <summary>Services registered by the engine and by other modules.</summary>
    IServiceRegistry Services { get; }

    /// <summary>Absolute path to the folder that contains the module assembly.</summary>
    string ModuleDirectory { get; }
}

/// <summary>
/// Type-keyed service registry. Deliberately minimal: the batch APIs that subsystems use
/// arrive with the subsystems themselves.
/// </summary>
public interface IServiceRegistry
{
    /// <summary>Registers a service under its declared type.</summary>
    void Add<T>(T service)
        where T : class;

    /// <summary>Returns the registered service or throws when it is missing.</summary>
    T Get<T>()
        where T : class;

    /// <summary>Attempts to resolve a service without throwing.</summary>
    bool TryGet<T>([NotNullWhen(true)] out T? service)
        where T : class;
}
