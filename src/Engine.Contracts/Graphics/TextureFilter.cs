namespace OpenEngine.Contracts.Graphics;

/// <summary>
/// How the GPU samples a sprite texture. Sprite art is magnified on screen, so the choice is
/// visible: <see cref="Point"/> keeps texel edges sharp, <see cref="Linear"/> smooths them.
/// </summary>
public enum TextureFilter
{
    /// <summary>Smooth sampling; the default and the only sensible choice for SDF text.</summary>
    Linear = 0,

    /// <summary>Nearest texel: pixel-art sprites and integer upscales stay crisp.</summary>
    Point = 1,
}
