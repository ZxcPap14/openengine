using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics.Null;
using OpenEngine.Graphics.Text;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures shaping plus quad emission for a HUD-sized text block — 256 glyphs across
/// several lines of mixed Latin and Cyrillic — into a preallocated sprite buffer: the CPU
/// part of a text-heavy frame before the sprite pipeline takes over.
/// </summary>
internal sealed class TextBuildBench : BenchCase
{
    private const int Glyphs = 256;

    private FontAtlas _atlas = null!;
    private SpriteInstance[] _sprites = null!;
    private string[] _lines = null!;

    /// <inheritdoc />
    public override string Name => $"text.build.{Glyphs}";

    /// <inheritdoc />
    public override void Setup()
    {
        var fontPath = FindFont();
        using var stream = File.OpenRead(fontPath);
        _atlas = FontAtlas.Bake(new NullGraphicsDevice(), stream, 32);
        _sprites = new SpriteInstance[Glyphs + 16];

        // Lines are built once: real games draw constant or cached strings, so the bench
        // measures shaping and quad emission, not string allocation.
        _lines = new string[4];
        var words = new[] { "Привет", "мир", "SDF", "текст", "жёсткий", "atlas", "кадр", "Ёё" };
        for (var line = 0; line < 4; line++)
        {
            _lines[line] = string.Join(' ', words.Select((word, i) => words[(i + line) % words.Length]));
        }
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        var written = 0;
        for (var line = 0; line < _lines.Length; line++)
        {
            written += _atlas.Write(
                _lines[line],
                new Vector2(8, 8 + (line * 40)),
                1f,
                Vector4.One,
                0.5f,
                _sprites.AsSpan(written));
        }
    }

    private static string FindFont()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "assets", "fonts", "DejaVuSans.ttf");
            if (File.Exists(path))
            {
                return path;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("DejaVuSans.ttf was not found above the benchmark output.");
    }
}
