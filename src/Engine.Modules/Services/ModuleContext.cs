using OpenEngine.Contracts.Modules;

namespace OpenEngine.Modules.Services;

/// <summary>Module-scoped view over the shared service registry.</summary>
internal sealed class ModuleContext : IModuleContext
{
    public ModuleContext(IServiceRegistry services, string moduleDirectory)
    {
        Services = services;
        ModuleDirectory = moduleDirectory;
    }

    public IServiceRegistry Services { get; }

    public string ModuleDirectory { get; }
}
