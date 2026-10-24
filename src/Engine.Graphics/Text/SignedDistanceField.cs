using System.Runtime.CompilerServices;

namespace OpenEngine.Graphics.Text;

/// <summary>
/// Signed distance field generation from an anti-aliased coverage mask.
/// </summary>
/// <remarks>
/// Uses the 8-points signed sequential Euclidean distance (8SSEDT) transform: two sweeps
/// over the grid propagate the offset to the nearest seed pixel, which yields an exact
/// Euclidean distance for the shapes text produces. The signed distance is
/// <c>distance to the nearest background pixel minus distance to the nearest glyph pixel</c>,
/// so it is positive inside the glyph, negative outside, and zero on the edge.
/// </remarks>
internal static class SignedDistanceField
{
    private const int Infinite = short.MaxValue / 4;

    /// <summary>
    /// Computes the signed distance in pixels for every cell of a coverage mask.
    /// </summary>
    /// <param name="coverage">Per-pixel coverage, 0..255.</param>
    /// <param name="width">Mask width.</param>
    /// <param name="height">Mask height.</param>
    /// <param name="threshold">Coverage at or above which a pixel counts as inside the glyph.</param>
    /// <param name="signed">Receives <paramref name="width" /> × <paramref name="height" /> signed distances in pixels.</param>
    public static void Compute(ReadOnlySpan<byte> coverage, int width, int height, byte threshold, Span<float> signed)
    {
        var inside = new int[coverage.Length];
        var outside = new int[coverage.Length];
        DistanceField(coverage, width, height, seedInsideMask: false, threshold, inside);
        DistanceField(coverage, width, height, seedInsideMask: true, threshold, outside);

        for (var i = 0; i < signed.Length; i++)
        {
            signed[i] = MathF.Sqrt(inside[i]) - MathF.Sqrt(outside[i]);
        }
    }

    /// <summary>
    /// Fills <paramref name="squared" /> with the squared distance, in pixels, to the nearest
    /// pixel whose inside/outside classification differs from the seed side.
    /// </summary>
    private static void DistanceField(ReadOnlySpan<byte> coverage, int width, int height, bool seedInsideMask, byte threshold, Span<int> squared)
    {
        var count = width * height;
        var offsetX = new int[count];
        var offsetY = new int[count];

        for (var i = 0; i < count; i++)
        {
            var inside = coverage[i] >= threshold;
            if (inside == seedInsideMask)
            {
                offsetX[i] = 0;
                offsetY[i] = 0;
            }
            else
            {
                offsetX[i] = Infinite;
                offsetY[i] = Infinite;
            }
        }

        var changed = true;
        while (changed)
        {
            changed = false;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    changed |= Relax(offsetX, offsetY, width, height, x, y, -1, -1);
                    changed |= Relax(offsetX, offsetY, width, height, x, y, 0, -1);
                    changed |= Relax(offsetX, offsetY, width, height, x, y, 1, -1);
                    changed |= Relax(offsetX, offsetY, width, height, x, y, -1, 0);
                }
            }

            for (var y = height - 1; y >= 0; y--)
            {
                for (var x = width - 1; x >= 0; x--)
                {
                    changed |= Relax(offsetX, offsetY, width, height, x, y, 1, 0);
                    changed |= Relax(offsetX, offsetY, width, height, x, y, -1, 1);
                    changed |= Relax(offsetX, offsetY, width, height, x, y, 0, 1);
                    changed |= Relax(offsetX, offsetY, width, height, x, y, 1, 1);
                }
            }
        }

        for (var i = 0; i < count; i++)
        {
            squared[i] = (offsetX[i] * offsetX[i]) + (offsetY[i] * offsetY[i]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Relax(int[] offsetX, int[] offsetY, int width, int height, int x, int y, int dx, int dy)
    {
        var nx = x + dx;
        var ny = y + dy;
        if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
        {
            return false;
        }

        var self = (y * width) + x;
        var neighbour = (ny * width) + nx;
        var candidateX = offsetX[neighbour] + dx;
        var candidateY = offsetY[neighbour] + dy;
        var current = (offsetX[self] * offsetX[self]) + (offsetY[self] * offsetY[self]);
        var candidate = (candidateX * candidateX) + (candidateY * candidateY);
        if (candidate >= current)
        {
            return false;
        }

        offsetX[self] = candidateX;
        offsetY[self] = candidateY;
        return true;
    }
}
