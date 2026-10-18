using OpenEngine.Contracts.Modules;

namespace OpenEngine.Modules.Loading;

/// <summary>Outcome of one load attempt. Never throws for predictable failures.</summary>
public sealed class ModuleLoadResult
{
    /// <summary>True when every module loaded and initialized.</summary>
    public required bool Success { get; init; }

    /// <summary>Modules in initialization order.</summary>
    public required IReadOnlyList<LoadedModule> Modules { get; init; }

    /// <summary>Service registry shared by the loaded modules.</summary>
    public required IServiceRegistry Services { get; init; }

    /// <summary>Diagnostics collected during validation and initialization.</summary>
    public required IReadOnlyList<ModuleDiagnostic> Diagnostics { get; init; }
}
