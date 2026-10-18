using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>Measures the CPU cost of turning <c>N</c> sprites into draw ranges.</summary>
internal sealed class SpriteBuildBench : BenchCase
{
    private readonly int _spriteCount;
    private readonly SpriteBatcher _batcher = new();

    private SpriteInstance[] _sprites = [];
    private SpriteVertex[] _vertices = [];
    private ushort[] _indices = [];
    private int _drawCalls;

    /// <summary>Creates the scenario.</summary>
    /// <param name="spriteCount">Sprites per build.</param>
    public SpriteBuildBench(int spriteCount) => _spriteCount = spriteCount;

    /// <inheritdoc />
    public override string Name => $"sprites.build.{_spriteCount / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        _sprites = new SpriteInstance[_spriteCount];
        _vertices = new SpriteVertex[_spriteCount * 4];
        _indices = new ushort[_spriteCount * 6];

        for (var i = 0; i < _spriteCount; i++)
        {
            _sprites[i] = new SpriteInstance(
                new Vector2(i % 1000, i / 1000),
                new Vector2(16f, 16f),
                new Vector4(0f, 0f, 1f, 1f),
                BenchWorlds.Texture,
                i * 1e-6f);
        }
    }

    /// <inheritdoc />
    public override void Iterate() => _drawCalls = _batcher.Build(_sprites, _vertices, _indices).Length;

    /// <inheritdoc />
    public override IReadOnlyList<BenchMetric> ExtraMetrics =>
        [new BenchMetric($"sprites.draws.{_spriteCount / 1000}k", _drawCalls, "count")];
}
