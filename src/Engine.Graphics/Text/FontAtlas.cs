using System.Numerics;
using OpenEngine.Contracts.Graphics;
using StbTrueTypeSharp;

namespace OpenEngine.Graphics.Text;

/// <summary>
/// A baked SDF font atlas: glyphs of one font rasterized once into a single texture with
/// per-glyph metrics and a kerning table, plus the shaping helpers to turn text into
/// sprite quads.
/// </summary>
/// <remarks>
/// Baking happens once at load — with the M3 asset pipeline this call becomes the import
/// step. Rendering: each glyph is a <see cref="SpriteInstance" /> over its atlas rectangle,
/// drawn with <c>SpriteDrawMode.SignedDistanceField</c>; the red channel carries the
/// normalized distance (0.5 = edge) and the shader anti-aliases against it, so text stays
/// smooth at any scale. Glyphs are padded in the atlas, so same-atlas text never bleeds.
/// Dynamic glyph addition (CJK-scale sets) is out of scope — the atlas is fixed at bake time.
/// </remarks>
public sealed class FontAtlas
{
    private readonly Dictionary<char, Glyph> _glyphs;
    private readonly Dictionary<long, float> _kerning;
    private readonly Glyph _missing;

    private FontAtlas(TextureHandle texture, int pixelHeight, int atlasWidth, int atlasHeight, float ascent, float descent, float lineGap, Dictionary<char, Glyph> glyphs, Dictionary<long, float> kerning, Glyph missing)
    {
        Texture = texture;
        PixelHeight = pixelHeight;
        AtlasWidth = atlasWidth;
        AtlasHeight = atlasHeight;
        Ascent = ascent;
        Descent = descent;
        LineHeight = ascent - descent + lineGap;
        _glyphs = glyphs;
        _kerning = kerning;
        _missing = missing;
    }

    /// <summary>Atlas texture. Draw glyph quads with <c>SpriteDrawMode.SignedDistanceField</c>.</summary>
    public TextureHandle Texture { get; }

    /// <summary>Reference size the atlas was baked at, in pixels; <c>scale = 1</c> renders at this size.</summary>
    public int PixelHeight { get; }

    /// <summary>Atlas width, in pixels.</summary>
    public int AtlasWidth { get; }

    /// <summary>Atlas height, in pixels.</summary>
    public int AtlasHeight { get; }

    /// <summary>Distance from the baseline to the top of the line, in pixels at the reference size.</summary>
    public float Ascent { get; }

    /// <summary>Distance below the baseline, in pixels at the reference size; negative.</summary>
    public float Descent { get; }

    /// <summary>Baseline-to-baseline distance, in pixels at the reference size.</summary>
    public float LineHeight { get; }

    /// <summary>
    /// Measures a text block: X is the widest line including kerning, Y is
    /// <see cref="LineHeight" /> × line count — both scaled by <paramref name="scale" />.
    /// </summary>
    public Vector2 Measure(ReadOnlySpan<char> text, float scale)
    {
        var lines = 1;
        var width = 0f;
        var pen = 0f;
        var previous = default(Glyph?);
        foreach (var character in text)
        {
            if (character == '\n')
            {
                lines++;
                width = MathF.Max(width, pen);
                pen = 0f;
                previous = null;
                continue;
            }

            var glyph = GlyphFor(character);
            pen += (glyph.Advance + Kerning(previous, glyph)) * scale;
            previous = glyph;
        }

        width = MathF.Max(width, pen);
        return new Vector2(width, lines * LineHeight * scale);
    }

    /// <summary>
    /// Shapes text and writes one quad per visible glyph into <paramref name="destination" />.
    /// </summary>
    /// <param name="text">Text to shape; <c>'\n'</c> starts a new line at the same X.</param>
    /// <param name="position">Top-left of the text block, in the same space the sprites render in.</param>
    /// <param name="scale">1 renders at the reference <see cref="PixelHeight" />.</param>
    /// <param name="color">Text color; alpha multiplies the anti-aliased edge.</param>
    /// <param name="depth">Sprite depth — larger draws in front.</param>
    /// <param name="destination">Preallocated quad buffer.</param>
    /// <returns>The number of quads written.</returns>
    /// <exception cref="InvalidOperationException">The buffer cannot hold all quads.</exception>
    public int Write(ReadOnlySpan<char> text, Vector2 position, float scale, Vector4 color, float depth, Span<SpriteInstance> destination)
    {
        var uScale = 1f / AtlasWidth;
        var vScale = 1f / AtlasHeight;
        var penX = position.X;
        var baseline = position.Y + (Ascent * scale);
        var count = 0;
        var previous = default(Glyph?);
        foreach (var character in text)
        {
            if (character == '\n')
            {
                baseline += LineHeight * scale;
                penX = position.X;
                previous = null;
                continue;
            }

            var glyph = GlyphFor(character);
            penX += Kerning(previous, glyph) * scale;
            previous = glyph;

            if (glyph.Width == 0)
            {
                penX += glyph.Advance * scale;
                continue;
            }

            if (count >= destination.Length)
            {
                throw new InvalidOperationException($"The destination holds {destination.Length} quads, the text needs more.");
            }

            var size = new Vector2(glyph.Width * scale, glyph.Height * scale);
            var uv = new Vector4(
                glyph.AtlasX * uScale,
                glyph.AtlasY * vScale,
                (glyph.AtlasX + glyph.Width) * uScale,
                (glyph.AtlasY + glyph.Height) * vScale);
            destination[count++] = new SpriteInstance(
                new Vector2(penX + (glyph.BearingX * scale), baseline - (glyph.BearingY * scale)),
                size,
                uv,
                Texture,
                depth,
                color: color);
            penX += glyph.Advance * scale;
        }

        return count;
    }

    /// <summary>Rasterizes a font into an SDF atlas and uploads it to the device.</summary>
    /// <param name="device">Device that receives the atlas texture.</param>
    /// <param name="fontData">TTF/OTF stream; the whole stream is consumed.</param>
    /// <param name="pixelHeight">Reference size in pixels (ascent+descent of one line).</param>
    /// <param name="options">Optional tunables; defaults bake Latin, Cyrillic and punctuation.</param>
    public static unsafe FontAtlas Bake(IGraphicsDevice device, Stream fontData, int pixelHeight, FontAtlasOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(fontData);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelHeight);
        options ??= new FontAtlasOptions();
        if (options.Range <= 0 || options.Supersample <= 0)
        {
            throw new ArgumentException("Range and Supersample must be positive.", nameof(options));
        }

        using var memory = new MemoryStream();
        fontData.CopyTo(memory);
        // stb keeps a raw pointer into this buffer, so it must not move: allocate pinned.
        var fontBytes = GC.AllocateArray<byte>((int)memory.Length, pinned: true);
        memory.Position = 0;
        _ = memory.Read(fontBytes);

        var font = new StbTrueType.stbtt_fontinfo();
        fixed (byte* data = fontBytes)
        {
            if (StbTrueType.stbtt_InitFont(font, data, 0) == 0)
            {
                throw new ArgumentException("The stream is not a TrueType font.", nameof(fontData));
            }
        }

        var scale = StbTrueType.stbtt_ScaleForPixelHeight(font, pixelHeight);
        int ascentUnits, descentUnits, lineGapUnits;
        StbTrueType.stbtt_GetFontVMetrics(font, &ascentUnits, &descentUnits, &lineGapUnits);

        var packer = new GlyphPacker(options.AtlasSize, options.AtlasSize);
        var glyphs = new Dictionary<char, Glyph>();
        var missing = new List<char>();
        Glyph? tofu = null;

        foreach (var (first, last) in EnumerateCodepoints(options))
        {
            for (var codepoint = first; codepoint <= last; codepoint++)
            {
                var character = (char)codepoint;
                if (glyphs.ContainsKey(character))
                {
                    continue;
                }

                var glyphIndex = StbTrueType.stbtt_FindGlyphIndex(font, codepoint);
                if (glyphIndex == 0)
                {
                    missing.Add(character);
                    continue;
                }

                var advance = BakeGlyph(font, glyphIndex, scale, options, packer, out var glyph);
                if (glyph is null && advance == 0)
                {
                    // No outline and no advance: nothing to render or space out.
                    missing.Add(character);
                    continue;
                }

                glyphs[character] = glyph ?? new Glyph(codepoint, glyphIndex, 0, 0, 0, 0, 0, 0, advance);
            }
        }

        // The tofu box is always baked: it covers codepoints the font lacks inside the ranges
        // and everything outside the ranges, which never enters the dictionary.
        tofu = BakeTofu(pixelHeight, options, packer, out var tofuAdvance);
        foreach (var character in missing)
        {
            glyphs[character] = tofu!;
        }

        if (glyphs.Count == 0)
        {
            throw new ArgumentException("The font has no glyphs for the requested codepoints.", nameof(fontData));
        }

        var atlas = new byte[options.AtlasSize * options.AtlasSize * 4];
        foreach (var glyph in glyphs.Values)
        {
            if (glyph.Sdf is not null)
            {
                Blit(glyph.Sdf, glyph.Width, glyph.Height, glyph.AtlasX, glyph.AtlasY, options.AtlasSize, atlas);
                glyph.Release();
            }
        }

        var kerning = new Dictionary<long, float>();
        var tableLength = StbTrueType.stbtt_GetKerningTableLength(font);
        if (tableLength > 0)
        {
            var table = new StbTrueType.stbtt_kerningentry[tableLength];
            fixed (StbTrueType.stbtt_kerningentry* tablePointer = table)
            {
                _ = StbTrueType.stbtt_GetKerningTable(font, tablePointer, tableLength);
            }

            foreach (var entry in table)
            {
                // Font units to reference-size pixels; Write scales further by the render scale.
                kerning[Key(entry.glyph1, entry.glyph2)] = entry.advance * scale;
            }
        }

        var missingGlyph = tofu!;
        return new FontAtlas(
            device.CreateTexture(options.AtlasSize, options.AtlasSize, atlas),
            pixelHeight,
            options.AtlasSize,
            options.AtlasSize,
            ascentUnits * scale,
            descentUnits * scale,
            lineGapUnits * scale,
            glyphs,
            kerning,
            missingGlyph);
    }

    private static IEnumerable<(int First, int Last)> EnumerateCodepoints(FontAtlasOptions options)
    {
        foreach (var range in FontAtlasOptions.DefaultRanges)
        {
            yield return range;
        }

        foreach (var range in options.ExtraRanges)
        {
            yield return range;
        }

        foreach (var character in options.ExtraCharacters)
        {
            yield return (character, character);
        }
    }

    /// <summary>
    /// Rasterizes one glyph at supersampled resolution, turns its coverage mask into a signed
    /// distance field, downsamples to one texel per font pixel and packs it.
    /// </summary>
    /// <returns>The advance in font pixels, or 0 when the glyph has no bitmap.</returns>
    private static unsafe float BakeGlyph(
        StbTrueType.stbtt_fontinfo font,
        int glyphIndex,
        float scale,
        FontAtlasOptions options,
        GlyphPacker packer,
        out Glyph? glyph)
    {
        glyph = null;
        var supersample = options.Supersample;
        var hiScale = scale * supersample;
        int ix0, iy0, ix1, iy1, advanceUnits;
        StbTrueType.stbtt_GetGlyphBitmapBox(font, glyphIndex, hiScale, hiScale, &ix0, &iy0, &ix1, &iy1);
        var hiWidth = ix1 - ix0;
        var hiHeight = iy1 - iy0;
        int lsb;
        StbTrueType.stbtt_GetGlyphHMetrics(font, glyphIndex, &advanceUnits, &lsb);
        var advance = advanceUnits * scale;

        if (hiWidth <= 0 || hiHeight <= 0)
        {
            return advance;
        }

        var coverage = new byte[hiWidth * hiHeight];
        fixed (byte* coveragePointer = coverage)
        {
            StbTrueType.stbtt_MakeGlyphBitmap(font, coveragePointer, hiWidth, hiHeight, hiWidth, hiScale, hiScale, glyphIndex);
        }

        var pad = options.Range + 1;
        var gridWidth = Align(hiWidth + (2 * pad * supersample), supersample);
        var gridHeight = Align(hiHeight + (2 * pad * supersample), supersample);
        var grid = new byte[gridWidth * gridHeight];
        for (var row = 0; row < hiHeight; row++)
        {
            Array.Copy(
                coverage,
                row * hiWidth,
                grid,
                ((row + (pad * supersample)) * gridWidth) + (pad * supersample),
                hiWidth);
        }

        var signed = new float[grid.Length];
        SignedDistanceField.Compute(grid, gridWidth, gridHeight, threshold: 128, signed);

        var texelWidth = gridWidth / supersample;
        var texelHeight = gridHeight / supersample;
        var sdf = new byte[texelWidth * texelHeight];
        var block = supersample * supersample;
        for (var ty = 0; ty < texelHeight; ty++)
        {
            for (var tx = 0; tx < texelWidth; tx++)
            {
                var sum = 0f;
                for (var sy = 0; sy < supersample; sy++)
                {
                    var row = (ty * supersample) + sy;
                    for (var sx = 0; sx < supersample; sx++)
                    {
                        sum += signed[(row * gridWidth) + (tx * supersample) + sx];
                    }
                }

                // Hi-res pixels to texels, then to [0, 1] with 0.5 on the edge.
                var distance = (sum / block) / supersample;
                var normalized = System.Math.Clamp(distance / options.Range, -1f, 1f);
                sdf[(ty * texelWidth) + tx] = (byte)((((normalized * 0.5f) + 0.5f) * 255f) + 0.5f);
            }
        }

        if (!packer.TryAdd(texelWidth, texelHeight, out var atlasX, out var atlasY))
        {
            throw new InvalidOperationException(
                $"The atlas of {options.AtlasSize}×{options.AtlasSize} ran out of space; enlarge FontAtlasOptions.AtlasSize or drop codepoints.");
        }

        glyph = new Glyph(
            0,
            glyphIndex,
            atlasX,
            atlasY,
            texelWidth,
            texelHeight,
            (ix0 / (float)supersample) - pad,
            (-iy0 / (float)supersample) + pad,
            advance)
        {
            Sdf = sdf,
        };
        return advance;
    }

    /// <summary>Bakes the replacement box shown for codepoints the font does not cover.</summary>
    private static Glyph BakeTofu(int pixelHeight, FontAtlasOptions options, GlyphPacker packer, out float advance)
    {
        var pad = options.Range + 1;
        var boxWidth = pixelHeight * 0.55f;
        var boxHeight = pixelHeight * 0.55f;
        var texelWidth = (int)MathF.Ceiling(boxWidth) + (2 * pad);
        var texelHeight = (int)MathF.Ceiling(boxHeight) + (2 * pad);
        var sdf = new byte[texelWidth * texelHeight];
        var halfWidth = boxWidth / 2f;
        var halfHeight = boxHeight / 2f;

        for (var y = 0; y < texelHeight; y++)
        {
            for (var x = 0; x < texelWidth; x++)
            {
                // Signed distance to the box, in texel units: texel centers offset by half a texel.
                var px = x + 0.5f - (texelWidth / 2f);
                var py = y + 0.5f - (texelHeight / 2f);
                var qx = MathF.Abs(px) - halfWidth;
                var qy = MathF.Abs(py) - halfHeight;
                var outsideX = MathF.Max(qx, 0f);
                var outsideY = MathF.Max(qy, 0f);
                var distance = MathF.Sqrt((outsideX * outsideX) + (outsideY * outsideY)) + MathF.Min(MathF.Max(qx, qy), 0f);
                var normalized = System.Math.Clamp(distance / options.Range, -1f, 1f);
                sdf[(y * texelWidth) + x] = (byte)(((normalized * 0.5f) + 0.5f) * 255f + 0.5f);
            }
        }

        if (!packer.TryAdd(texelWidth, texelHeight, out var atlasX, out var atlasY))
        {
            throw new InvalidOperationException(
                $"The atlas of {options.AtlasSize}×{options.AtlasSize} ran out of space; enlarge FontAtlasOptions.AtlasSize or drop codepoints.");
        }

        advance = pixelHeight * 0.7f;
        return new Glyph(
            0,
            0,
            atlasX,
            atlasY,
            texelWidth,
            texelHeight,
            (texelWidth / 2f) - halfWidth,
            (texelHeight / 2f) - halfHeight,
            advance)
        {
            Sdf = sdf,
        };
    }

    private static void Blit(byte[] sdf, int width, int height, int atlasX, int atlasY, int atlasSize, byte[] atlas)
    {
        for (var row = 0; row < height; row++)
        {
            var source = row * width;
            var target = ((atlasY + row) * atlasSize) + atlasX;
            for (var column = 0; column < width; column++)
            {
                var index = (target + column) * 4;
                atlas[index] = sdf[source + column];
                atlas[index + 1] = 0;
                atlas[index + 2] = 0;
                atlas[index + 3] = 0;
            }
        }
    }

    private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;

    private static long Key(int first, int second) => ((long)first << 32) | (uint)second;

    private float Kerning(Glyph? previous, Glyph current)
        => previous is { } left && _kerning.TryGetValue(Key(left.GlyphIndex, current.GlyphIndex), out var units) ? units : 0f;

    private Glyph GlyphFor(char character)
        => _glyphs.TryGetValue(character, out var glyph) ? glyph : _missing;

    /// <summary>Placement and metrics of one baked glyph; placement fields are atlas texels.</summary>
    private sealed class Glyph
    {
        public Glyph(int codepoint, int glyphIndex, int atlasX, int atlasY, int width, int height, float bearingX, float bearingY, float advance)
        {
            Codepoint = codepoint;
            GlyphIndex = glyphIndex;
            AtlasX = atlasX;
            AtlasY = atlasY;
            Width = width;
            Height = height;
            BearingX = bearingX;
            BearingY = bearingY;
            Advance = advance;
        }

        public int Codepoint { get; }
        public int GlyphIndex { get; }
        public int AtlasX { get; }
        public int AtlasY { get; }
        public int Width { get; }
        public int Height { get; }
        public float BearingX { get; }
        public float BearingY { get; }
        public float Advance { get; }

        /// <summary>Encoded SDF texels; null for whitespace glyphs. Freed after the atlas blit.</summary>
        public byte[]? Sdf { get; set; }

        public void Release() => Sdf = null;
    }
}
