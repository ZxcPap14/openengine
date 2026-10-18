using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.ECS;
using OpenEngine.Graphics;
using OpenEngine.Runtime.Looping;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures a CPU-only frame at <c>N</c> entities: the game loop with fixed steps, the sprite
/// extraction and the batcher. No device is involved, so this is the part of the frame the engine
/// controls; the GPU and the swap chain are not in the number.
/// </summary>
internal sealed class FrameCpuBench : BenchCase
{
    private readonly int _entityCount;
    private readonly SpriteBatcher _batcher = new();

    private World _world = null!;
    private GameLoop _loop = null!;
    private SpriteInstance[] _sprites = [];
    private SpriteVertex[] _vertices = [];
    private ushort[] _indices = [];
    private double _elapsed;
    private int _lastSprites;

    /// <summary>Creates the scenario.</summary>
    /// <param name="entityCount">Entities in the world.</param>
    public FrameCpuBench(int entityCount) => _entityCount = entityCount;

    /// <inheritdoc />
    public override string Name => $"frame.cpu.{_entityCount / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        _world = BenchWorlds.CreateWorld(_entityCount);
        _loop = new GameLoop(_world, 1d / 60d);
        _loop.Logic.Add(new MoveSystem());

        _sprites = new SpriteInstance[_entityCount];
        _vertices = new SpriteVertex[_entityCount * 4];
        _indices = new ushort[_entityCount * 6];
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        _elapsed += 1d / 60d;
        _loop.RunFrame(1d / 60d, _elapsed);

        _lastSprites = BenchSystems.Extract(_world, _sprites);
        _batcher.Build(_sprites.AsSpan(0, _lastSprites), _vertices, _indices);
    }

    /// <inheritdoc />
    public override IReadOnlyList<BenchMetric> ExtraMetrics =>
        [new BenchMetric($"frame.sprites.{_entityCount / 1000}k", _lastSprites, "count")];
}
