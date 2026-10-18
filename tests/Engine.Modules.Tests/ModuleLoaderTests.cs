using System.Text.Json;
using OpenEngine.Contracts;
using OpenEngine.Contracts.Modules;
using OpenEngine.Modules.Loading;
using Xunit;

namespace OpenEngine.Modules.Tests;

public sealed class ModuleLoaderTests : IDisposable
{
    private static readonly JsonSerializerOptions ManifestJson = new(JsonSerializerDefaults.Web);

    private readonly string _root;
    private readonly string _trace;
    private readonly ModuleLoader _loader = new();

    public ModuleLoaderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "oe-modules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _trace = Path.Combine(_root, "trace.log");
        Environment.SetEnvironmentVariable("OE_FIXTURE_LOG", _trace);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("OE_FIXTURE_LOG", null);
        try
        {
            Directory.Delete(_root, recursive: true);
        }
#pragma warning disable CA1031 // Cleanup must not fail a test run.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Ignore: the temp folder is disposable.
        }
    }

    [Fact]
    public void Loads_and_initializes_a_single_module()
    {
        var result = _loader.Load([CreateModule("good", "Fixture.Good.GoodModule")]);

        Assert.True(result.Success);
        var module = Assert.Single(result.Modules);
        Assert.Equal("good", module.Manifest.Id);
        Assert.Equal(["good.register", "good.initialize"], ReadTrace());
    }

    [Fact]
    public void Rejects_module_built_for_another_abi()
    {
        var result = _loader.Load([CreateModule("good", "Fixture.Good.GoodModule", abi: EngineAbi.Version + 1)]);

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "abi.mismatch");
        Assert.Empty(result.Modules);
    }

    [Fact]
    public void Rejects_module_with_a_different_api_hash()
    {
        var result = _loader.Load([CreateModule("good", "Fixture.Good.GoodModule", apiHash: "0000000000000000")]);

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "apiHash.mismatch");
    }

    [Fact]
    public void Accepts_module_with_matching_api_hash()
    {
        var hash = ApiSurfaceHash.Compute(typeof(IEngineModule).Assembly);

        var result = _loader.Load([CreateModule("good", "Fixture.Good.GoodModule", apiHash: hash)]);

        Assert.True(result.Success);
    }

    [Fact]
    public void Rejects_missing_dependency()
    {
        var result = _loader.Load([CreateModule("good", "Fixture.Good.GoodModule", dependsOn: "ghost")]);

        Assert.False(result.Success);
        var diagnostic = Assert.Single(result.Diagnostics, item => item.Code == "dependency.missing");
        Assert.Contains("ghost", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_dependency_cycle()
    {
        var first = CreateModule("a", "Fixture.Good.OrderA", dependsOn: "b");
        var second = CreateModule("b", "Fixture.Good.OrderB", dependsOn: "a");

        var result = _loader.Load([first, second]);

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "dependency.cycle");
    }

    [Fact]
    public void Rejects_entry_point_that_is_not_a_module()
    {
        var result = _loader.Load([CreateModule("good", "Fixture.Good.NotAModule")]);

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "entry.notModule");
    }

    [Fact]
    public void Registers_all_modules_before_initializing_and_respects_dependency_order()
    {
        var first = CreateModule("a", "Fixture.Good.OrderA");
        var second = CreateModule("b", "Fixture.Good.OrderB", dependsOn: "a");

        var result = _loader.Load([second, first]);

        Assert.True(result.Success);
        Assert.Equal(["a", "b"], result.Modules.Select(module => module.Manifest.Id));
        Assert.Equal(
            ["a.register", "b.register", "a.initialize", "b.initialize", "b.sawA"],
            ReadTrace());
    }

    [Fact]
    public void Reports_module_that_throws_during_initialization()
    {
        var result = _loader.Load([CreateModule("bad", "Fixture.Good.ThrowingModule")]);

        Assert.False(result.Success);
        var diagnostic = Assert.Single(result.Diagnostics, item => item.Code == "module.initializeFailed");
        Assert.Contains("boom", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Discovers_modules_by_manifest_file()
    {
        var source = CreateModule("discovered", "Fixture.Good.GoodModule");
        var manifestPath = Path.Combine(Path.GetDirectoryName(source.AssemblyPath)!, "module.json");
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(source.Manifest, ManifestJson));

        var discovered = ModuleDiscovery.FromDirectory(_root);
        var result = _loader.Load(discovered);

        Assert.True(result.Success);
        Assert.Equal("discovered", Assert.Single(result.Modules).Manifest.Id);
    }

    private ModuleSource CreateModule(
        string id,
        string entryPoint,
        int abi = EngineAbi.Version,
        string? apiHash = null,
        params string[] dependsOn)
    {
        var directory = Path.Combine(_root, id);
        Directory.CreateDirectory(directory);

        var assemblyPath = Path.Combine(directory, "Fixture.Good.dll");
        File.Copy(TestEnvironment.FixtureAssembly, assemblyPath, overwrite: true);

        return new ModuleSource
        {
            Manifest = new ModuleManifest
            {
                Id = id,
                Version = "1.0.0",
                Assembly = "Fixture.Good.dll",
                EntryPoint = entryPoint,
                Abi = abi,
                ApiHash = apiHash,
                DependsOn = dependsOn,
            },
            AssemblyPath = assemblyPath,
        };
    }

    private string[] ReadTrace() =>
        File.Exists(_trace) ? File.ReadAllLines(_trace) : [];
}
