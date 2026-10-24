namespace OpenEngine.Graphics.Text;

/// <summary>
/// Shelf packer for glyph rectangles: fills rows left to right, opens a new shelf when
/// the current one overflows. Not space-optimal, but glyphs of one font have similar
/// heights, so the waste is a few percent — and the placement is stable and trivial.
/// </summary>
internal sealed class GlyphPacker
{
    private readonly int _width;
    private readonly int _height;
    private int _shelfTop;
    private int _shelfHeight;
    private int _cursor;

    public GlyphPacker(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _width = width;
        _height = height;
    }

    public bool TryAdd(int width, int height, out int x, out int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        if (width > _width || height > _height)
        {
            x = 0;
            y = 0;
            return false;
        }

        if (_cursor + width > _width)
        {
            _shelfTop += _shelfHeight;
            _shelfHeight = 0;
            _cursor = 0;
        }

        if (_shelfTop + height > _height)
        {
            x = 0;
            y = 0;
            return false;
        }

        x = _cursor;
        y = _shelfTop;
        _cursor += width;
        _shelfHeight = System.Math.Max(_shelfHeight, height);
        return true;
    }
}
