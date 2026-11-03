namespace OpenEngine.Core.Assets;

/// <summary>
/// A component field that points at an asset by its <see cref="AssetMeta.Id"/>.
/// </summary>
/// <remarks>
/// <para>
/// The reference is a GUID, not a path, so moving or renaming an asset keeps every scene pointing
/// at it. It is 16 bytes and unmanaged, so it can live inside an ECS component without heap
/// indirection, and the scene writer finds these fields by reflection to build the dependency
/// table (see <see cref="Scenes.SceneFormat"/> version 4).
/// </para>
/// <para>
/// An empty reference (<see cref="Guid.Empty"/>) means "no asset" and is not a dependency.
/// </para>
/// </remarks>
public readonly struct AssetRef : IEquatable<AssetRef>
{
    /// <summary>Creates a reference to the asset with the given GUID.</summary>
    /// <param name="id">GUID from the asset's `.meta` file.</param>
    public AssetRef(Guid id) => Id = id;

    /// <summary>The asset GUID; <see cref="Guid.Empty"/> when the field is unset.</summary>
    public Guid Id { get; }

    /// <summary>A reference that points at nothing.</summary>
    public static AssetRef None => default;

    /// <summary>True when the reference points at nothing.</summary>
    public bool IsEmpty => Id == Guid.Empty;

    /// <inheritdoc/>
    public bool Equals(AssetRef other) => Id.Equals(other.Id);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is AssetRef other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Id.GetHashCode();

    /// <summary>GUID in `D` form, or `none`.</summary>
    public override string ToString() => IsEmpty ? "none" : Id.ToString("D");

    /// <summary>Compares two references by GUID.</summary>
    public static bool operator ==(AssetRef left, AssetRef right) => left.Equals(right);

    /// <summary>Compares two references by GUID.</summary>
    public static bool operator !=(AssetRef left, AssetRef right) => !left.Equals(right);
}
