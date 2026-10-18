namespace OpenEngine.Contracts.Modules;

/// <summary>
/// Contents of a module's <c>module.json</c>. The loader validates this before any code from
/// the module is executed.
/// </summary>
public sealed record ModuleManifest
{
    /// <summary>Stable identifier, for example <c>pap14.physics.minimal</c>.</summary>
    public required string Id { get; init; }

    /// <summary>Semantic version of the module itself.</summary>
    public required string Version { get; init; }

    /// <summary>File name of the module assembly, resolved next to the manifest.</summary>
    public required string Assembly { get; init; }

    /// <summary>Full name of the type implementing <see cref="IEngineModule"/>.</summary>
    public required string EntryPoint { get; init; }

    /// <summary>Major version of the contracts ABI the module was built against.</summary>
    public int Abi { get; init; } = EngineAbi.Version;

    /// <summary>Hash of the contracts surface, when the module pins one.</summary>
    public string? ApiHash { get; init; }

    /// <summary>Identifiers of modules that must initialize before this one.</summary>
    public IReadOnlyList<string> DependsOn { get; init; } = [];

    /// <summary>Declared features, for example <c>joints</c> or <c>raycast</c>.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>Declared per-frame budget in milliseconds, if the module reports one.</summary>
    public double? BudgetMs { get; init; }
}
