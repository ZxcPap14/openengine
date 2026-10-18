using OpenEngine.Contracts.Modules;

namespace OpenEngine.Modules.Loading;

/// <summary>A module that was loaded and initialized successfully.</summary>
public sealed class LoadedModule
{
    /// <summary>Manifest the module was loaded from.</summary>
    public required ModuleManifest Manifest { get; init; }

    /// <summary>Live instance of the module entry point.</summary>
    public required IEngineModule Instance { get; init; }

    /// <summary>Directory that contains the module assembly.</summary>
    public required string Directory { get; init; }
}
