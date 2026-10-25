using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Particles;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures one particle-heavy frame at 1,000 particles: four bursts emitted into a cleared
/// pool, one integration step and the copy into a preallocated sprite buffer — the CPU part
/// a particle-heavy frame owns before the sprite pipeline takes over.
/// </summary>
internal sealed class ParticlesEmitBench : BenchCase
{
    private const int Particles = 1_000;

    private ParticleSystem _particles = null!;
    private SpriteInstance[] _sprites = null!;
    private ParticleSpawn[] _bursts = null!;

    /// <inheritdoc />
    public override string Name => $"particles.emit.{Particles / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        _particles = new ParticleSystem(Particles);
        _sprites = new SpriteInstance[Particles];

        // Bursts are built once: real games emit fixed effects (coin pickup, landing dust),
        // so the bench measures spawn, integration and quad emission, not burst construction.
        _bursts = new ParticleSpawn[4];
        for (var i = 0; i < _bursts.Length; i++)
        {
            _bursts[i] = new ParticleSpawn(
                Count: Particles / _bursts.Length,
                Angle: -System.MathF.PI / 2f,
                Spread: System.MathF.PI,
                Speed: 120f,
                SpeedJitter: 0.5f,
                Life: 0.6f,
                LifeJitter: 0.4f,
                Size: 4f,
                Gravity: new Vector2(0f, 600f),
                Color: new Vector4(1f, 0.9f, 0.3f, 1f));
        }
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        _particles.Clear();
        for (var i = 0; i < _bursts.Length; i++)
        {
            _particles.Emit(new Vector2(64 + (i * 32), 64), in _bursts[i]);
        }

        _particles.Update(1f / 60f);
        _particles.Write(_sprites, default, 0.5f);
    }
}
