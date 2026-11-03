using System.Diagnostics.CodeAnalysis;
using OpenEngine.Contracts.Modules;
using OpenEngine.Contracts.Physics;
using OpenEngine.Modules.Loading;
using OpenEngine.Physics.Minimal;
using OpenEngine.Runtime.Hosting;
using Xunit;

namespace OpenEngine.Runtime.Tests;

/// <summary>
/// The promise of ADR-07 and ADR-20: game.json picks the physics implementation, the game's C#
/// code does not. These tests are the gate that keeps the composition root from constructing a
/// subsystem itself again.
/// </summary>
public sealed class SubsystemCatalogTests
{
    [Fact]
    public void CreatePhysics_UsesTheBuiltInRegisteredUnderTheId()
    {
        var catalog = new SubsystemCatalog();
        catalog.AddPhysics("minimal", () => new PhysicsWorld());

        var world = catalog.CreatePhysics("minimal");

        Assert.IsType<PhysicsWorld>(world);
        Assert.Equal(["minimal"], catalog.PhysicsIds);
    }

    [Fact]
    public void CreatePhysics_TakesTheModuleImplementation_WhenTheIdNamesTheModule()
    {
        var moduleWorld = new PhysicsWorld();
        var services = new StubServices();
        services.Add<IPhysicsWorld>(moduleWorld);
        var modules = Loaded("pap14.physics.aether", services);

        var world = new SubsystemCatalog().CreatePhysics("pap14.physics.aether", modules);

        Assert.Same(moduleWorld, world);
    }

    [Fact]
    public void CreatePhysics_UnknownId_NamesWhatIsAvailableInsteadOfDefaultingSilently()
    {
        var catalog = new SubsystemCatalog();
        catalog.AddPhysics("minimal", () => new PhysicsWorld());

        var error = Assert.Throws<InvalidOperationException>(() => catalog.CreatePhysics("aether"));

        Assert.Contains("'aether'", error.Message, StringComparison.Ordinal);
        Assert.Contains("minimal", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CreatePhysics_ModuleNamedButWithoutTheService_IsStillAnError()
    {
        var modules = Loaded("pap14.physics.aether", new StubServices());

        var error = Assert.Throws<InvalidOperationException>(() => new SubsystemCatalog().CreatePhysics("pap14.physics.aether", modules));

        Assert.Contains("IPhysicsWorld", error.Message, StringComparison.Ordinal);
    }

    private static ModuleLoadResult Loaded(string id, IServiceRegistry services) => new()
    {
        Success = true,
        Modules =
        [
            new LoadedModule
            {
                Manifest = new ModuleManifest { Id = id, Version = "0.1.0", Assembly = "physics.dll", EntryPoint = "Physics.Module" },
                Instance = new StubModule(),
                Directory = ".",
            },
        ],
        Services = services,
        Diagnostics = [],
    };

    private sealed class StubModule : IEngineModule
    {
        public void Register(IModuleContext context)
        {
        }

        public void Initialize(IModuleContext context)
        {
        }
    }

    private sealed class StubServices : IServiceRegistry
    {
        private readonly Dictionary<Type, object> _services = [];

        public void Add<T>(T service)
            where T : class => _services[typeof(T)] = service;

        public T Get<T>()
            where T : class => _services.TryGetValue(typeof(T), out var service)
                ? (T)service
                : throw new InvalidOperationException($"Service '{typeof(T).FullName}' is not registered.");

        public bool TryGet<T>([NotNullWhen(true)] out T? service)
            where T : class
        {
            if (_services.TryGetValue(typeof(T), out var found))
            {
                service = (T)found;
                return true;
            }

            service = null;
            return false;
        }
    }
}
