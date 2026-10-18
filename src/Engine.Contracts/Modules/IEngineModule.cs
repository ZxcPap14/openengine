namespace OpenEngine.Contracts.Modules;

/// <summary>
/// Entry point of a module. The engine calls <see cref="Register"/> for every module first,
/// then <see cref="Initialize"/> in dependency order.
/// </summary>
public interface IEngineModule
{
    /// <summary>
    /// Declares services and dependencies. Must not depend on other modules being initialized:
    /// only registrations and configuration belong here.
    /// </summary>
    /// <param name="context">Module context with a service registry.</param>
    void Register(IModuleContext context);

    /// <summary>
    /// Starts the module after all registrations are complete.
    /// </summary>
    /// <param name="context">Module context with a service registry.</param>
    void Initialize(IModuleContext context);
}
