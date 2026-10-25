using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.Particles;
using Xunit;

namespace OpenEngine.Core.Tests;

public class ParticleSystemTests
{
    [Fact]
    public void Emitting_past_capacity_drops_extras()
    {
        var particles = new ParticleSystem(100);
        var emitted = particles.Emit(Vector2.Zero, Burst(count: 150));

        Assert.Equal(100, emitted);
        Assert.Equal(100, particles.Count);
        Assert.Equal(100, particles.Capacity);
    }

    [Fact]
    public void The_same_seed_reproduces_the_same_simulation()
    {
        var first = new ParticleSystem(64) { Seed = 42 };
        var second = new ParticleSystem(64) { Seed = 42 };
        first.Emit(new Vector2(5f, 7f), Burst(count: 20));
        second.Emit(new Vector2(5f, 7f), Burst(count: 20));

        for (var i = 0; i < 10; i++)
        {
            first.Update(1f / 60f);
            second.Update(1f / 60f);
        }

        var firstSprites = new SpriteInstance[64];
        var secondSprites = new SpriteInstance[64];
        Assert.Equal(first.Write(firstSprites, default, 0f), second.Write(secondSprites, default, 0f));
        for (var i = 0; i < first.Count; i++)
        {
            Assert.Equal(firstSprites[i].Position, secondSprites[i].Position);
            Assert.Equal(firstSprites[i].Color, secondSprites[i].Color);
        }
    }

    [Fact]
    public void A_burst_travels_in_its_base_direction()
    {
        var particles = new ParticleSystem(8) { Seed = 7 };
        particles.Emit(new Vector2(0f, 0f), new ParticleSpawn(
            Count: 1,
            Angle: 0f,
            Spread: 0f,
            Speed: 100f,
            SpeedJitter: 0f,
            Life: 2f,
            LifeJitter: 0f,
            Size: 4f,
            Gravity: Vector2.Zero,
            Color: Vector4.One));
        particles.Update(0.1f);

        var sprites = new SpriteInstance[8];
        particles.Write(sprites, default, 0f);
        Assert.Equal(new Vector2(10f, 0f), sprites[0].Position);
        Assert.Equal(new Vector2(4f, 4f), sprites[0].Size);
    }

    [Fact]
    public void Gravity_pulls_particles_down()
    {
        var particles = new ParticleSystem(8) { Seed = 7 };
        particles.Emit(new Vector2(0f, 0f), new ParticleSpawn(
            Count: 1,
            Angle: -System.MathF.PI / 2f,
            Spread: 0f,
            Speed: 0f,
            SpeedJitter: 0f,
            Life: 2f,
            LifeJitter: 0f,
            Size: 4f,
            Gravity: new Vector2(0f, 1000f),
            Color: Vector4.One));
        particles.Update(0.1f);

        var sprites = new SpriteInstance[8];
        particles.Write(sprites, default, 0f);
        // Semi-implicit Euler: the gravity applied this step moves the particle this step too.
        Assert.Equal(new Vector2(0f, 10f), sprites[0].Position);
    }

    [Fact]
    public void A_dead_particle_is_removed_and_fades_before_that()
    {
        var particles = new ParticleSystem(8) { Seed = 7 };
        particles.Emit(new Vector2(0f, 0f), new ParticleSpawn(
            Count: 1,
            Angle: 0f,
            Spread: 0f,
            Speed: 0f,
            SpeedJitter: 0f,
            Life: 1f,
            LifeJitter: 0f,
            Size: 4f,
            Gravity: Vector2.Zero,
            Color: new Vector4(1f, 1f, 1f, 0.8f)));

        particles.Update(0.5f);
        var sprites = new SpriteInstance[8];
        particles.Write(sprites, default, 0f);
        Assert.Equal(1, particles.Count);
        Assert.Equal(0.4f, sprites[0].Color.W, 3f);

        particles.Update(0.5f);
        Assert.Equal(0, particles.Count);
        Assert.Equal(0, particles.Write(sprites, default, 0f));
    }

    [Fact]
    public void Emit_update_and_write_allocate_nothing()
    {
        var particles = new ParticleSystem(256);
        var sprites = new SpriteInstance[256];
        var burst = Burst(count: 128);
        particles.Emit(Vector2.Zero, burst);
        particles.Update(1f / 60f);
        particles.Write(sprites, default, 0f);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++)
        {
            particles.Clear();
            particles.Emit(Vector2.Zero, burst);
            particles.Update(1f / 60f);
            particles.Write(sprites, default, 0f);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    private static ParticleSpawn Burst(int count) => new(
        Count: count,
        Angle: 0f,
        Spread: System.MathF.PI,
        Speed: 60f,
        SpeedJitter: 0.5f,
        Life: 0.5f,
        LifeJitter: 0.3f,
        Size: 4f,
        Gravity: new Vector2(0f, 600f),
        Color: new Vector4(1f, 0.9f, 0.3f, 1f));
}
