using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Input;
using OpenEngine.Core.Systems;

namespace Isometry;

/// <summary>The player avatar: a feet position on the board, everything else is derived.</summary>
internal struct IsoAvatar
{
    public Vector2 Feet;
}

/// <summary>
/// An isometric board: the diamond projection, the depth values the batcher sorts by, and the
/// cell math the systems share. Depth is the place along the board's south axis — the batcher
/// sorts by (texture, depth), so one number per sprite is the whole Y-sorting story: a floor
/// tile uses its cell sum, a cube sits half a step above its floor, an avatar standing on a
/// cell is a full step above it, and a walking avatar's depth moves continuously between.
/// </summary>
internal sealed class IsoBoard
{
    public const int TileWidth = 64;
    public const int TileHeight = 32;

    private readonly bool[,] _blocks;

    public IsoBoard(int columns, int rows, IEnumerable<(int C, int R)> blocks)
    {
        Columns = columns;
        Rows = rows;
        _blocks = new bool[columns, rows];
        foreach (var (c, r) in blocks)
        {
            _blocks[c, r] = true;
            BlockCount++;
        }
    }

    public int Columns { get; }

    public int Rows { get; }

    public int BlockCount { get; }

    /// <summary>Center of a cell's floor diamond; cell (0,0) starts at the origin.</summary>
    public static Vector2 CellCenter(float c, float r) =>
        new((c - r) * (TileWidth / 2f), (c + r) * (TileHeight / 2f) + (TileHeight / 2f));

    /// <summary>Continuous cell coordinates of a feet position (the inverse projection).</summary>
    public static (float C, float R) CellOf(Vector2 feet)
    {
        var sum = (feet.Y * 2f / TileHeight) - 1f;
        var diff = feet.X * 2f / TileWidth;
        return ((sum + diff) / 2f, (sum - diff) / 2f);
    }

    /// <summary>The depth an avatar at this feet position sorts into; cell centers land on cell sum + 1.</summary>
    public static float DepthOf(Vector2 feet) => (feet.Y * 2f / TileHeight) - 1f;

    public bool HasBlock(int c, int r) => _blocks[c, r];

    /// <summary>The camera bounds: cell centers plus one tile of padding on every side.</summary>
    public (Vector2 Min, Vector2 Max) Bounds() =>
        (new Vector2(-((Rows - 1) * (TileWidth / 2f)) - TileWidth, 0f),
         new Vector2((Columns - 1) * (TileWidth / 2f) + TileWidth, ((Columns + Rows - 2) * (TileHeight / 2f)) + TileHeight + TileHeight));
}

/// <summary>Walks the avatar: real input in play, a fixed eastward path in the smoke.</summary>
internal sealed class IsoPlayerSystem(IsoBoard board, InputActions actions, Entity player, bool smoke) : ISystem
{
    private const float Speed = 110f;
    private static readonly Vector2 East = Vector2.Normalize(new Vector2(IsoBoard.TileWidth / 2f, IsoBoard.TileHeight / 2f));
    private static readonly Vector2 South = new(0f, 1f);

    private long _tick;

    public string Name => "player.move";

    public void Update(in FrameContext context)
    {
        _tick++;
        ref var avatar = ref context.World.Get<IsoAvatar>(player);

        float c;
        float r;
        if (smoke)
        {
            // Autopilot: straight east along row 9, straight through the block's shadow line.
            c = 1f + (_tick * 0.03f);
            r = 9f;
        }
        else
        {
            var (cc, rr) = IsoBoard.CellOf(avatar.Feet);
            var velocity = (East * actions.Value("Move")) + (South * actions.Value("Vertical"));
            var next = avatar.Feet + (velocity * (Speed * context.Delta));
            (c, r) = IsoBoard.CellOf(next);
        }

        c = System.Math.Clamp(c, 0.15f, board.Columns - 1.15f);
        r = System.Math.Clamp(r, 0.15f, board.Rows - 1.15f);
        avatar.Feet = IsoBoard.CellCenter(c, r);
    }
}

/// <summary>Emits the board and the avatars: floors, then cubes, then avatars — all depth-sorted.</summary>
internal sealed class IsoRenderSystem(IsoBoard board, SpriteInstance[] sprites) : ISystem
{
    // Atlas 256x128: floor A (0,0,64,32), floor B (64,0,64,32), cube (0,32,64,64), avatar (128,0,32,48).
    private static readonly Vector4 FloorA = Uv(0, 0, 64, 32);
    private static readonly Vector4 FloorB = Uv(64, 0, 64, 32);
    private static readonly Vector4 Cube = Uv(0, 32, 64, 64);
    private static readonly Vector4 Avatar = Uv(128, 0, 32, 48);

    private static Vector4 Uv(int x, int y, int w, int h) => new(x / 256f, y / 128f, (x + w) / 256f, (y + h) / 128f);

    /// <summary>Sprites written by the last run.</summary>
    public int Count { get; private set; }

    public string Name => "iso.render";

    public void Update(in FrameContext context)
    {
        var written = 0;

        for (var r = 0; r < board.Rows; r++)
        {
            for (var c = 0; c < board.Columns; c++)
            {
                if (written >= sprites.Length)
                {
                    Count = written;
                    return;
                }

                sprites[written++] = new SpriteInstance(
                    IsoBoard.CellCenter(c, r) - new Vector2(IsoBoard.TileWidth / 2f, IsoBoard.TileHeight / 2f),
                    new Vector2(IsoBoard.TileWidth, IsoBoard.TileHeight),
                    (c + r) % 2 == 0 ? FloorA : FloorB,
                    default,
                    depth: c + r);
            }
        }

        for (var r = 0; r < board.Rows; r++)
        {
            for (var c = 0; c < board.Columns; c++)
            {
                if (!board.HasBlock(c, r) || written >= sprites.Length)
                {
                    continue;
                }

                // The cube quad's origin sits at its base diamond, so position = cell center.
                sprites[written++] = new SpriteInstance(
                    IsoBoard.CellCenter(c, r),
                    new Vector2(64f, 64f),
                    Cube,
                    default,
                    depth: c + r + 0.5f,
                    origin: new Vector2(32f, 48f));
            }
        }

        foreach (var chunk in context.World.Query<IsoAvatar>().Chunks())
        {
            var avatars = chunk.Get<IsoAvatar>();
            for (var i = 0; i < chunk.Count && written < sprites.Length; i++)
            {
                sprites[written++] = new SpriteInstance(
                    avatars[i].Feet,
                    new Vector2(32f, 48f),
                    Avatar,
                    default,
                    depth: IsoBoard.DepthOf(avatars[i].Feet),
                    origin: new Vector2(16f, 48f));
            }
        }

        Count = written;
    }
}
