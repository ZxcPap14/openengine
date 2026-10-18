using OpenEngine.Contracts;
using OpenEngine.Contracts.Modules;
using OpenEngine.Modules.Services;

namespace OpenEngine.Modules.Loading;

/// <summary>
/// Validates manifests, orders modules by dependencies and runs their lifecycle:
/// every module registers first, then every module initializes.
/// </summary>
public sealed class ModuleLoader
{
    private readonly ServiceRegistry _services = new();

    /// <summary>
    /// Loads the given modules. Predictable problems are reported through
    /// <see cref="ModuleLoadResult.Diagnostics"/>; only unusable input throws.
    /// </summary>
    public ModuleLoadResult Load(IEnumerable<ModuleSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var diagnostics = new List<ModuleDiagnostic>();
        var byId = new Dictionary<string, ModuleSource>(StringComparer.Ordinal);
        var contractsHash = ApiSurfaceHash.Compute(typeof(IEngineModule).Assembly);

        foreach (var source in sources)
        {
            var manifest = source.Manifest;

            if (string.IsNullOrWhiteSpace(manifest.Id) ||
                string.IsNullOrWhiteSpace(manifest.Version) ||
                string.IsNullOrWhiteSpace(manifest.Assembly) ||
                string.IsNullOrWhiteSpace(manifest.EntryPoint))
            {
                diagnostics.Add(new ModuleDiagnostic(
                    "manifest.invalid",
                    string.IsNullOrWhiteSpace(manifest.Id) ? null : manifest.Id,
                    "Manifest requires non-empty Id, Version, Assembly and EntryPoint."));
                continue;
            }

            if (!byId.TryAdd(manifest.Id, source))
            {
                diagnostics.Add(new ModuleDiagnostic(
                    "module.duplicate",
                    manifest.Id,
                    $"Module id '{manifest.Id}' is declared more than once."));
                continue;
            }

            if (manifest.Abi != EngineAbi.Version)
            {
                diagnostics.Add(new ModuleDiagnostic(
                    "abi.mismatch",
                    manifest.Id,
                    $"Module targets ABI {manifest.Abi}, engine provides {EngineAbi.Version}."));
            }

            if (!string.IsNullOrEmpty(manifest.ApiHash) &&
                !string.Equals(manifest.ApiHash, contractsHash, StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(new ModuleDiagnostic(
                    "apiHash.mismatch",
                    manifest.Id,
                    $"Module was built against contracts {manifest.ApiHash}, engine provides {contractsHash}."));
            }

            if (!File.Exists(source.AssemblyPath))
            {
                diagnostics.Add(new ModuleDiagnostic(
                    "assembly.missing",
                    manifest.Id,
                    $"Assembly '{source.AssemblyPath}' was not found."));
            }
        }

        foreach (var source in byId.Values)
        {
            foreach (var dependency in source.Manifest.DependsOn)
            {
                if (!byId.ContainsKey(dependency))
                {
                    diagnostics.Add(new ModuleDiagnostic(
                        "dependency.missing",
                        source.Manifest.Id,
                        $"Depends on '{dependency}', which is not installed."));
                }
            }
        }

        if (diagnostics.Count > 0)
        {
            return Failed(diagnostics);
        }

        var ordered = Sort(byId, diagnostics);
        if (ordered is null)
        {
            return Failed(diagnostics);
        }

        var loaded = new List<LoadedModule>(ordered.Count);
        foreach (var source in ordered)
        {
            try
            {
                var module = LoadModule(source, out var errorCode, out var errorMessage);
                if (module is null)
                {
                    diagnostics.Add(new ModuleDiagnostic(errorCode!, source.Manifest.Id, errorMessage!));
                    return Failed(diagnostics);
                }

                loaded.Add(module);
            }
#pragma warning disable CA1031 // Loading arbitrary module assemblies must not take the host down.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                diagnostics.Add(new ModuleDiagnostic("module.loadFailed", source.Manifest.Id, exception.Message));
                return Failed(diagnostics);
            }
        }

        foreach (var module in loaded)
        {
            try
            {
                module.Instance.Register(new ModuleContext(_services, module.Directory));
            }
#pragma warning disable CA1031 // Module code is third-party; report instead of crashing.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                diagnostics.Add(new ModuleDiagnostic("module.registerFailed", module.Manifest.Id, exception.Message));
                return Failed(diagnostics);
            }
        }

        foreach (var module in loaded)
        {
            try
            {
                module.Instance.Initialize(new ModuleContext(_services, module.Directory));
            }
#pragma warning disable CA1031 // Module code is third-party; report instead of crashing.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                diagnostics.Add(new ModuleDiagnostic("module.initializeFailed", module.Manifest.Id, exception.Message));
                return Failed(diagnostics);
            }
        }

        return new ModuleLoadResult
        {
            Success = true,
            Modules = loaded,
            Services = _services,
            Diagnostics = diagnostics,
        };
    }

    private static LoadedModule? LoadModule(ModuleSource source, out string? errorCode, out string? errorMessage)
    {
        errorCode = null;
        errorMessage = null;

        var path = Path.GetFullPath(source.AssemblyPath);
        var directory = Path.GetDirectoryName(path)!;
        var context = new ModuleLoadContext($"module:{source.Manifest.Id}", directory);
        var assembly = context.LoadFromAssemblyPath(path);

        var type = assembly.GetType(source.Manifest.EntryPoint, throwOnError: false);
        if (type is null)
        {
            errorCode = "entry.notFound";
            errorMessage = $"Entry point '{source.Manifest.EntryPoint}' was not found in '{source.Manifest.Assembly}'.";
            return null;
        }

        if (!typeof(IEngineModule).IsAssignableFrom(type))
        {
            errorCode = "entry.notModule";
            errorMessage = $"Type '{type.FullName}' does not implement {nameof(IEngineModule)}.";
            return null;
        }

        if (Activator.CreateInstance(type) is not IEngineModule instance)
        {
            errorCode = "entry.createFailed";
            errorMessage = $"Type '{type.FullName}' could not be constructed as a module.";
            return null;
        }

        return new LoadedModule
        {
            Manifest = source.Manifest,
            Instance = instance,
            Directory = directory,
        };
    }

    private static List<ModuleSource>? Sort(
        Dictionary<string, ModuleSource> byId,
        List<ModuleDiagnostic> diagnostics)
    {
        var result = new List<ModuleSource>(byId.Count);
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new List<string>();

        bool Visit(string id)
        {
            if (state.TryGetValue(id, out var current))
            {
                if (current == 1)
                {
                    var cycle = string.Join(" -> ", stack.SkipWhile(entry => entry != id).Append(id));
                    diagnostics.Add(new ModuleDiagnostic("dependency.cycle", id, $"Dependency cycle: {cycle}."));
                    return false;
                }

                return current == 2;
            }

            state[id] = 1;
            stack.Add(id);

            foreach (var dependency in byId[id].Manifest.DependsOn)
            {
                if (!Visit(dependency))
                {
                    return false;
                }
            }

            stack.RemoveAt(stack.Count - 1);
            state[id] = 2;
            result.Add(byId[id]);
            return true;
        }

        foreach (var id in byId.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            if (!Visit(id))
            {
                return null;
            }
        }

        return result;
    }

    private ModuleLoadResult Failed(List<ModuleDiagnostic> diagnostics) => new()
    {
        Success = false,
        Modules = [],
        Services = _services,
        Diagnostics = diagnostics,
    };
}
