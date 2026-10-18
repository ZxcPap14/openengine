using System.Diagnostics.CodeAnalysis;
using OpenEngine.Contracts.Modules;

namespace OpenEngine.Modules.Services;

/// <summary>Type-keyed registry shared by the engine and every loaded module.</summary>
internal sealed class ServiceRegistry : IServiceRegistry
{
    private readonly Dictionary<Type, object> _services = [];

    public void Add<T>(T service)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(service);
        _services[typeof(T)] = service;
    }

    public T Get<T>()
        where T : class
    {
        if (_services.TryGetValue(typeof(T), out var service))
        {
            return (T)service;
        }

        throw new InvalidOperationException($"Service '{typeof(T).FullName}' is not registered.");
    }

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
