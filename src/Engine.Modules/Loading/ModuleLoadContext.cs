using System.Reflection;
using System.Runtime.Loader;

namespace OpenEngine.Modules.Loading;

/// <summary>
/// Isolated load context for one module. Contracts and math are always resolved from the
/// default context: otherwise the module would get its own copy of the interfaces and every
/// cast across the boundary would fail.
/// </summary>
internal sealed class ModuleLoadContext : AssemblyLoadContext
{
    private static readonly HashSet<string> SharedAssemblies =
    [
        "Engine.Contracts",
        "Engine.Math",
        "Engine.Modules",
    ];

    private readonly string _directory;

    public ModuleLoadContext(string name, string directory)
        : base(name, isCollectible: false)
    {
        _directory = directory;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name is not null && SharedAssemblies.Contains(assemblyName.Name))
        {
            return null;
        }

        var candidate = Path.Combine(_directory, assemblyName.Name + ".dll");
        return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
    }
}
