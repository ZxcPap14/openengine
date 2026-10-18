namespace OpenEngine.Core.ECS;

/// <summary>
/// Entity handle: an index plus a generation, packed into 64 bits.
/// </summary>
/// <remarks>
/// The generation is what makes handles safe to keep: after <c>Destroy</c> the index is reused with
/// a new generation, and an old handle compares unequal to the new entity. <c>default(Entity)</c>
/// is the invalid handle, so index zero is never handed out.
/// </remarks>
public readonly struct Entity : IEquatable<Entity>
{
    /// <summary>Index that is never handed out.</summary>
    public const uint InvalidIndex = 0;

    /// <summary>Creates a handle; the world is the only place that should do this.</summary>
    /// <param name="index">Slot index.</param>
    /// <param name="generation">Generation of that slot.</param>
    public Entity(uint index, uint generation)
    {
        Index = index;
        Generation = generation;
    }

    /// <summary>Slot index; <see cref="InvalidIndex"/> for the invalid handle.</summary>
    public uint Index { get; }

    /// <summary>Generation of the slot at the time the handle was made.</summary>
    public uint Generation { get; }

    /// <summary>False for the invalid handle.</summary>
    public bool IsValid => Index != InvalidIndex;

    /// <summary>The invalid handle.</summary>
    public static Entity None => default;

    /// <inheritdoc />
    public bool Equals(Entity other) => Index == other.Index && Generation == other.Generation;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Entity other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Index, Generation);

    /// <summary>Compares two handles.</summary>
    public static bool operator ==(Entity left, Entity right) => left.Equals(right);

    /// <summary>Compares two handles.</summary>
    public static bool operator !=(Entity left, Entity right) => !left.Equals(right);

    /// <inheritdoc />
    public override string ToString() => IsValid ? $"Entity({Index}:{Generation})" : "Entity(None)";
}
