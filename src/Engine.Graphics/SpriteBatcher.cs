using System.Numerics;
using System.Runtime.InteropServices;
using OpenEngine.Contracts.Graphics;

namespace OpenEngine.Graphics;

/// <summary>Vertex layout consumed by the sprite pipeline.</summary>
/// <param name="Position">World position.</param>
/// <param name="Uv">Texture coordinate.</param>
/// <param name="Color">Tint.</param>
public readonly record struct SpriteVertex(Vector2 Position, Vector2 Uv, Vector4 Color);

/// <summary>One draw call: a texture and a slice of the shared index buffer.</summary>
/// <param name="Texture">Texture to bind.</param>
/// <param name="FirstIndex">Offset into the index buffer.</param>
/// <param name="IndexCount">Number of indices to draw (six per sprite).</param>
/// <param name="FirstVertex">Offset into the vertex buffer.</param>
public readonly record struct SpriteBatchRange(TextureHandle Texture, int FirstIndex, int IndexCount, int FirstVertex);

/// <summary>
/// Turns sprite instances into indexed quads, sorted by texture and depth and split into
/// draw calls. Pure CPU code: the device only uploads the result.
/// </summary>
public sealed class SpriteBatcher
{
    /// <summary>Largest number of vertices a single batch may reference (16-bit indices).</summary>
    public const int MaxVerticesPerBatch = ushort.MaxValue;

    private readonly List<SpriteBatchRange> _batches = [];

    private SpriteInstance[] _sprites = [];
    private int[] _order = [];
    private ulong[] _keys = [];

    /// <summary>
    /// Builds vertices and indices for as many sprites as fit into the provided buffers.
    /// </summary>
    /// <returns>Draw ranges in submission order; the span is valid until the next call.</returns>
    public ReadOnlySpan<SpriteBatchRange> Build(
        ReadOnlySpan<SpriteInstance> sprites,
        Span<SpriteVertex> vertices,
        Span<ushort> indices)
    {
        _batches.Clear();

        var count = System.Math.Min(sprites.Length, System.Math.Min(vertices.Length / 4, indices.Length / 6));
        if (count == 0)
        {
            return [];
        }

        EnsureCapacity(count);
        sprites[..count].CopyTo(_sprites);

        for (var i = 0; i < count; i++)
        {
            _order[i] = i;
            _keys[i] = MakeKey(_sprites[i]);
        }

        // Sorting parallel key and index arrays avoids delegate and interface dispatch per
        // comparison; the key packs the texture first and the depth bits second.
        Array.Sort(_keys, _order, 0, count);

        var vertexOffset = 0;
        var indexOffset = 0;
        var batchStartIndex = 0;
        var batchStartVertex = 0;
        var batchTexture = _sprites[_order[0]].Texture;

        for (var i = 0; i < count; i++)
        {
            var sprite = _sprites[_order[i]];

            var localVertex = vertexOffset - batchStartVertex;
            var batchFull = localVertex + 4 > MaxVerticesPerBatch;
            var textureChanged = sprite.Texture != batchTexture;

            if (i > 0 && (batchFull || textureChanged))
            {
                _batches.Add(new SpriteBatchRange(batchTexture, batchStartIndex, indexOffset - batchStartIndex, batchStartVertex));
                batchStartIndex = indexOffset;
                batchStartVertex = vertexOffset;
                batchTexture = sprite.Texture;
                localVertex = 0;
            }

            WriteQuad(sprite, vertices.Slice(vertexOffset, 4), indices.Slice(indexOffset, 6), (ushort)localVertex);

            vertexOffset += 4;
            indexOffset += 6;
        }

        _batches.Add(new SpriteBatchRange(batchTexture, batchStartIndex, indexOffset - batchStartIndex, batchStartVertex));
        return CollectionsMarshal.AsSpan(_batches);
    }

    private static ulong MakeKey(in SpriteInstance sprite)
    {
        var texture = unchecked((uint)(sprite.Texture.Id + 1));
        return ((ulong)texture << 32) | FloatToOrderedBits(sprite.Depth);
    }

    /// <summary>Maps a float to an unsigned integer that preserves the total order.</summary>
    private static uint FloatToOrderedBits(float value)
    {
        var bits = BitConverter.SingleToUInt32Bits(value);
        return (bits & 0x8000_0000u) != 0 ? ~bits : bits | 0x8000_0000u;
    }

    private static void WriteQuad(
        in SpriteInstance sprite,
        Span<SpriteVertex> quad,
        Span<ushort> indexQuad,
        ushort baseVertex)
    {
        var cos = 1f;
        var sin = 0f;

        if (sprite.Rotation != 0f)
        {
            cos = System.MathF.Cos(sprite.Rotation);
            sin = System.MathF.Sin(sprite.Rotation);
        }

        var left = -sprite.Origin.X;
        var top = -sprite.Origin.Y;
        var right = sprite.Size.X - sprite.Origin.X;
        var bottom = sprite.Size.Y - sprite.Origin.Y;

        quad[0] = new SpriteVertex(Rotate(left, top, cos, sin, sprite.Position), new Vector2(sprite.Uv.X, sprite.Uv.Y), sprite.Color);
        quad[1] = new SpriteVertex(Rotate(right, top, cos, sin, sprite.Position), new Vector2(sprite.Uv.Z, sprite.Uv.Y), sprite.Color);
        quad[2] = new SpriteVertex(Rotate(right, bottom, cos, sin, sprite.Position), new Vector2(sprite.Uv.Z, sprite.Uv.W), sprite.Color);
        quad[3] = new SpriteVertex(Rotate(left, bottom, cos, sin, sprite.Position), new Vector2(sprite.Uv.X, sprite.Uv.W), sprite.Color);

        indexQuad[0] = baseVertex;
        indexQuad[1] = (ushort)(baseVertex + 1);
        indexQuad[2] = (ushort)(baseVertex + 2);
        indexQuad[3] = baseVertex;
        indexQuad[4] = (ushort)(baseVertex + 2);
        indexQuad[5] = (ushort)(baseVertex + 3);
    }

    private static Vector2 Rotate(float x, float y, float cos, float sin, Vector2 position) =>
        new(position.X + (x * cos) - (y * sin), position.Y + (x * sin) + (y * cos));

    private void EnsureCapacity(int count)
    {
        if (_sprites.Length < count)
        {
            _sprites = new SpriteInstance[count];
        }

        if (_order.Length < count)
        {
            _order = new int[count];
        }

        if (_keys.Length < count)
        {
            _keys = new ulong[count];
        }
    }
}
