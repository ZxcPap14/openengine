namespace OpenEngine.Contracts.Graphics;

/// <summary>How a sprite batch samples its texture.</summary>
public enum SpriteDrawMode : byte
{
    /// <summary>Plain RGBA multiply — sprites, fills, UI panels.</summary>
    Textured,

    /// <summary>
    /// The red channel is a normalized signed distance (0.5 = edge, range baked into the
    /// atlas); alpha comes from a screen-space smoothstep, giving crisp anti-aliased text
    /// at any scale.
    /// </summary>
    SignedDistanceField,
}
