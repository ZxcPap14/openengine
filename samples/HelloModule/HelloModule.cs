using OpenEngine.Contracts.Modules;

namespace HelloModule;

/// <summary>
/// The SDK example module: registers a service in <see cref="Register"/>, uses it in
/// <see cref="Initialize"/> and prints one line so a host run proves the module ran. This is the
/// whole skeleton a third-party module needs — contracts, manifest, an entry point.
/// </summary>
public sealed class HelloModule : IEngineModule
{
    public void Register(IModuleContext context) =>
        context.Services.Add(new Greeter(context.ModuleDirectory));

    public void Initialize(IModuleContext context) =>
        Console.WriteLine($"hello-module: initialized — {context.Services.Get<Greeter>().Hello()}");
}

/// <summary>A service the module provides; anything registered here is visible to the host and later modules.</summary>
public sealed class Greeter(string moduleDirectory)
{
    public string Hello() => $"hello from {moduleDirectory}";
}
