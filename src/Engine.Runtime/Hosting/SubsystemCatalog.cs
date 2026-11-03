using OpenEngine.Contracts.Modules;
using OpenEngine.Contracts.Physics;
using OpenEngine.Modules.Loading;

namespace OpenEngine.Runtime.Hosting;

/// <summary>
/// Resolves the subsystem id <c>game.json</c> names into an implementation: one the host registered
/// itself, or one a module published through <see cref="IServiceRegistry"/>.
/// </summary>
/// <remarks>
/// <para>
/// This is the seam ADR-07 promised and the composition roots used to bypass by constructing
/// <c>new PhysicsWorld()</c> inside the game: swapping physics is a manifest edit, not a code edit.
/// </para>
/// <para>
/// A module cannot reach ECS: it registers its implementation as a service, and the host decides
/// which id maps to which subsystem.
/// </para>
/// </remarks>
public sealed class SubsystemCatalog
{
    private readonly Dictionary<string, Func<IPhysicsWorld>> _physics = new(StringComparer.Ordinal);

    /// <summary>Ids of the physics implementations the host registered itself.</summary>
    public IReadOnlyCollection<string> PhysicsIds => _physics.Keys;

    /// <summary>Registers a physics implementation under the id <c>game.json</c> uses.</summary>
    /// <param name="id">Subsystem id, for example <c>minimal</c>.</param>
    /// <param name="factory">Creates the world; called once per game start.</param>
    public void AddPhysics(string id, Func<IPhysicsWorld> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(factory);

        if (!_physics.TryAdd(id, factory))
        {
            throw new InvalidOperationException($"Physics subsystem '{id}' is already registered.");
        }
    }

    /// <summary>
    /// Creates the physics world named by <paramref name="id"/>.
    /// </summary>
    /// <param name="id">Id from <c>game.json</c>.</param>
    /// <param name="modules">Modules loaded for this game, when any: the id may name one of them.</param>
    /// <returns>The physics world.</returns>
    /// <exception cref="InvalidOperationException">No built-in or loaded module provides that id.</exception>
    public IPhysicsWorld CreatePhysics(string id, ModuleLoadResult? modules = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        if (_physics.TryGetValue(id, out var factory))
        {
            return factory();
        }

        // A module that implements physics registers IPhysicsWorld; naming the module in game.json
        // selects it. The registry is type-keyed, so the id must name the module to stay unambiguous.
        if (modules is not null &&
            modules.Modules.Any(module => string.Equals(module.Manifest.Id, id, StringComparison.Ordinal)) &&
            modules.Services.TryGet<IPhysicsWorld>(out var provided))
        {
            return provided;
        }

        var builtIn = _physics.Count == 0 ? "none" : string.Join(", ", _physics.Keys);
        throw new InvalidOperationException(
            $"Physics subsystem '{id}' is not available: game.json must name a built-in ({builtIn}) " +
            $"or a loaded module that registered {nameof(IPhysicsWorld)}.");
    }
}
