using System.Numerics;

namespace OpenEngine.Contracts.Graphics;

/// <summary>
/// One sprite to render. Pure data: the renderer receives an array of these and must not
/// touch the world.
/// </summary>
public readonly struct SpriteInstance
{
    /// <summary>Creates a sprite instance.</summary>
    /// <param name="position">World position of the origin.</param>
    /// <param name="size">Quad size in world units.</param>
    /// <param name="uv">Texture rectangle as (u0, v0, u1, v1).</param>
    /// <param name="texture">Texture to sample.</param>
    /// <param name="depth">Sort key inside the same texture; larger is in front.</param>
    /// <param name="rotation">Rotation in radians around the origin.</param>
    /// <param name="origin">Point inside the quad that is placed at <paramref name="position"/>.</param>
    /// <param name="color">Tint; defaults to white.</param>
    public SpriteInstance(
        Vector2 position,
        Vector2 size,
        Vector4 uv,
        TextureHandle texture,
        float depth = 0f,
        float rotation = 0f,
        Vector2 origin = default,
        Vector4? color = null)
    {
        Position = position;
        Size = size;
        Uv = uv;
        Texture = texture;
        Depth = depth;
        Rotation = rotation;
        Origin = origin;
        Color = color ?? Vector4.One;
    }

    /// <summary>World position of the origin.</summary>
    public Vector2 Position { get; }

    /// <summary>Quad size in world units.</summary>
    public Vector2 Size { get; }

    /// <summary>Texture rectangle as (u0, v0, u1, v1).</summary>
    public Vector4 Uv { get; }

    /// <summary>Texture to sample.</summary>
    public TextureHandle Texture { get; }

    /// <summary>Sort key inside the same texture; larger is in front.</summary>
    public float Depth { get; }

    /// <summary>Rotation in radians around the origin.</summary>
    public float Rotation { get; }

    /// <summary>Point inside the quad placed at <see cref="Position"/>.</summary>
    public Vector2 Origin { get; }

    /// <summary>Tint multiplied with the texture sample.</summary>
    public Vector4 Color { get; }
}
