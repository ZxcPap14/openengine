using OpenEngine.Contracts.Modules;

namespace OpenEngine.Modules.Loading;

/// <summary>Manifest plus the location its assembly was resolved from.</summary>
public sealed class ModuleSource
{
    /// <summary>Parsed <c>module.json</c>.</summary>
    public required ModuleManifest Manifest { get; init; }

    /// <summary>Absolute or relative path to the module assembly.</summary>
    public required string AssemblyPath { get; init; }
}
