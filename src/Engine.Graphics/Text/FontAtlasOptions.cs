namespace OpenEngine.Graphics.Text;

/// <summary>
/// Tunables for <see cref="FontAtlas.Bake" />. Defaults cover Latin, Cyrillic and the
/// punctuation a v1 HUD needs inside a 1024×1024 atlas.
/// </summary>
public sealed class FontAtlasOptions
{
    /// <summary>Atlas texture side, in pixels. The default holds ~200 glyphs at 48 px.</summary>
    public int AtlasSize { get; init; } = 1024;

    /// <summary>
    /// Signed distance range in atlas texels: distances are clamped to ±<see cref="Range" />
    /// and 0 maps to the glyph edge. Also the anti-aliasing width the shader works with.
    /// </summary>
    public int Range { get; init; } = 4;

    /// <summary>Coverage is rasterized at <c>Supersample ×</c> resolution before the distance transform.</summary>
    public int Supersample { get; init; } = 4;

    /// <summary>Inclusive codepoint ranges to bake, on top of the default set.</summary>
    public IReadOnlyList<(int First, int Last)> ExtraRanges { get; init; } = [];

    /// <summary>Individual codepoints to bake, on top of the default set and ranges.</summary>
    public IReadOnlyList<char> ExtraCharacters { get; init; } = [];

    /// <summary>The default baked set: printable ASCII, Cyrillic А–я with Ё/ё, and common punctuation.</summary>
    public static IReadOnlyList<(int First, int Last)> DefaultRanges { get; } =
    [
        (0x20, 0x7E),      // printable ASCII
        (0x0401, 0x0401),  // Ё
        (0x0410, 0x044F),  // А..я
        (0x0451, 0x0451),  // ё
        (0x00AB, 0x00AB),  // «
        (0x00BB, 0x00BB),  // »
        (0x2013, 0x2014),  // – —
        (0x2018, 0x2019),  // ‘ ’
        (0x201C, 0x201D),  // “ ”
        (0x2026, 0x2026),  // …
    ];
}
