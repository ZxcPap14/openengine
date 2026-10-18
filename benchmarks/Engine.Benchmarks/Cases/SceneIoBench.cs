using OpenEngine.Core.ECS;
using OpenEngine.Core.Scenes;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>Measures writing a scene of <c>N</c> entities to a stream.</summary>
internal sealed class SceneSaveBench : BenchCase
{
    private readonly int _entityCount;
    private World _world = null!;
    private MemoryStream _stream = null!;

    /// <summary>Creates the scenario.</summary>
    /// <param name="entityCount">Entities in the scene.</param>
    public SceneSaveBench(int entityCount) => _entityCount = entityCount;

    /// <inheritdoc />
    public override string Name => $"scene.save.{_entityCount / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        _world = BenchWorlds.CreateWorld(_entityCount);
        _stream = new MemoryStream(4 * 1024 * 1024);
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        _stream.Position = 0;
        _stream.SetLength(0);
        SceneWriter.Write(_world, _stream);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stream.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Measures reading a scene of <c>N</c> entities into a fresh world.</summary>
internal sealed class SceneLoadBench : BenchCase
{
    private readonly int _entityCount;
    private byte[] _bytes = [];

    /// <summary>Creates the scenario.</summary>
    /// <param name="entityCount">Entities in the scene.</param>
    public SceneLoadBench(int entityCount) => _entityCount = entityCount;

    /// <inheritdoc />
    public override string Name => $"scene.load.{_entityCount / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        var world = BenchWorlds.CreateWorld(_entityCount);
        using var stream = new MemoryStream(4 * 1024 * 1024);
        SceneWriter.Write(world, stream);
        _bytes = stream.ToArray();
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        var world = new World();
        using var stream = new MemoryStream(_bytes, writable: false);
        SceneReader.Read(stream, world);
    }
}
