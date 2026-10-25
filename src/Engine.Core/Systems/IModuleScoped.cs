namespace OpenEngine.Core.Systems;

/// <summary>
/// Optional attribution of a system to the module that registered it: the frame profiler sums
/// each module's systems onto one line against the module's declared budget. A module's system
/// implements this together with <see cref="ISystem"/>; systems of the game itself stay unscoped.
/// </summary>
public interface IModuleScoped
{
    /// <summary>Module id the system is attributed to.</summary>
    string ModuleId { get; }
}
