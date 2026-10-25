using System.Numerics;
using OpenEngine.Contracts.Graphics;

namespace OpenEngine.Core.Particles;

/// <summary>
/// A fixed-capacity particle pool: bursts of short-lived sprites for pickups, dust and explosions.
/// </summary>
/// <remarks>
/// Plain data like the input actions, not ECS entities: thousands of tiny objects must not create
/// archetypes. Storage is allocated once in the constructor; <see cref="Emit"/>, <see cref="Update"/>
/// and <see cref="Write"/> allocate nothing. The random generator is a seeded xorshift, so the same
/// seed and the same emissions reproduce the same simulation bit for bit — the engine's
/// determinism rule applies to cosmetic systems too. Dead particles are removed by swapping with
/// the last live one, which keeps the arrays dense without allocations.
/// </remarks>
public sealed class ParticleSystem
{
    private readonly Vector2[] _positions;
    private readonly Vector2[] _velocities;
    private readonly Vector2[] _gravity;
    private readonly float[] _life;
    private readonly float[] _maxLife;
    private readonly float[] _size;
    private readonly Vector4[] _colors;
    private uint _state;

    /// <summary>Creates a pool that holds at most <paramref name="capacity"/> live particles.</summary>
    /// <param name="capacity">Maximum live particles; storage is allocated once, here.</param>
    public ParticleSystem(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        Capacity = capacity;
        _positions = new Vector2[capacity];
        _velocities = new Vector2[capacity];
        _gravity = new Vector2[capacity];
        _life = new float[capacity];
        _maxLife = new float[capacity];
        _size = new float[capacity];
        _colors = new Vector4[capacity];
        _state = 0x9E3779B9u;
    }

    /// <summary>Maximum live particles.</summary>
    public int Capacity { get; }

    /// <summary>Live particles right now.</summary>
    public int Count { get; private set; }

    /// <summary>Seed of the xorshift generator; identical seeds reproduce identical bursts.</summary>
    public uint Seed
    {
        get => _state;
        set => _state = value == 0 ? 0x9E3779B9u : value;
    }

    /// <summary>Spawns one burst at the position and returns how many particles were added.</summary>
    /// <param name="position">Burst origin in world units.</param>
    /// <param name="spawn">Burst description.</param>
    /// <returns>Particles actually spawned; fewer than requested when the pool is full.</returns>
    public int Emit(Vector2 position, in ParticleSpawn spawn)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spawn.Count);
        var emitted = 0;
        for (var i = 0; i < spawn.Count; i++)
        {
            if (Count >= Capacity)
            {
                break;
            }

            var angle = spawn.Angle + ((NextFloat() * 2f - 1f) * spawn.Spread);
            var speed = System.MathF.Max(
                0f,
                spawn.Speed + (((NextFloat() * 2f) - 1f) * spawn.Speed * spawn.SpeedJitter));
            var life = System.MathF.Max(
                0.0001f,
                spawn.Life + ((NextFloat() * 2f - 1f) * spawn.Life * spawn.LifeJitter));
            var index = Count;
            _positions[index] = position;
            _velocities[index] = new Vector2(System.MathF.Cos(angle) * speed, System.MathF.Sin(angle) * speed);
            _gravity[index] = spawn.Gravity;
            _life[index] = life;
            _maxLife[index] = life;
            _size[index] = spawn.Size;
            _colors[index] = spawn.Color;
            Count++;
            emitted++;
        }

        return emitted;
    }

    /// <summary>Integrates velocities, applies per-burst gravity and ages every particle.</summary>
    /// <param name="delta">Step length in seconds; must be positive.</param>
    public void Update(float delta)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(delta);
        for (var i = Count - 1; i >= 0; i--)
        {
            _life[i] -= delta;
            if (_life[i] <= 0f)
            {
                Kill(i);
                continue;
            }

            _velocities[i] += _gravity[i] * delta;
            _positions[i] += _velocities[i] * delta;
        }
    }

    /// <summary>Removes every particle; the storage stays allocated.</summary>
    public void Clear()
    {
        Count = 0;
    }

    /// <summary>Writes one centered quad per live particle and returns how many were written.</summary>
    /// <param name="destination">Destination buffer.</param>
    /// <param name="texture">Usually the device's white texture; particles are colored quads.</param>
    /// <param name="depth">Sort key; larger is in front.</param>
    /// <returns>Sprites written.</returns>
    public int Write(Span<SpriteInstance> destination, TextureHandle texture, float depth)
    {
        var written = System.Math.Min(Count, destination.Length);
        for (var i = 0; i < written; i++)
        {
            var fade = _life[i] / _maxLife[i];
            var color = _colors[i];
            color *= new Vector4(1f, 1f, 1f, fade);
            destination[i] = new SpriteInstance(
                _positions[i],
                new Vector2(_size[i], _size[i]),
                new Vector4(0f, 0f, 1f, 1f),
                texture,
                depth,
                origin: new Vector2(0.5f, 0.5f),
                color: color);
        }

        return written;
    }

    private void Kill(int index)
    {
        var last = Count - 1;
        if (index != last)
        {
            _positions[index] = _positions[last];
            _velocities[index] = _velocities[last];
            _gravity[index] = _gravity[last];
            _life[index] = _life[last];
            _maxLife[index] = _maxLife[last];
            _size[index] = _size[last];
            _colors[index] = _colors[last];
        }

        Count = last;
    }

    private float NextFloat()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return (_state & 0xFFFFFF) / 16777216f;
    }
}
