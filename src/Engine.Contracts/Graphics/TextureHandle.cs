namespace OpenEngine.Contracts.Graphics;

/// <summary>Opaque identifier of a texture owned by the graphics device.</summary>
/// <param name="Id">Device-assigned identifier; negative values are invalid.</param>
public readonly record struct TextureHandle(int Id)
{
    /// <summary>Handle that refers to no texture.</summary>
    public static TextureHandle Invalid => new(-1);

    /// <summary>True when the handle refers to a texture.</summary>
    public bool IsValid => Id >= 0;
}
