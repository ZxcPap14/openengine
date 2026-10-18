using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Physics.Minimal;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures one fixed step of the minimal physics world with <c>N</c> dynamic boxes resting on a
/// tiled floor: the budget is 2 ms for 2 000 bodies at 60 Hz.
/// </summary>
internal sealed class PhysicsStepBench : BenchCase
{
    private const float TileSize = 16f;

    private readonly int _bodyCount;
    private PhysicsWorld _world = null!;

    /// <summary>Creates the scenario.</summary>
    /// <param name="bodyCount">Dynamic bodies in the world.</param>
    public PhysicsStepBench(int bodyCount) => _bodyCount = bodyCount;

    /// <inheritdoc />
    public override string Name => $"physics.step.{_bodyCount / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        _world = new PhysicsWorld(new Vector2(0f, 980f));

        var columns = (int)System.Math.Sqrt(_bodyCount);
        var rows = (_bodyCount + columns - 1) / columns;
        var half = new Vector2(TileSize * 0.5f, TileSize * 0.5f);

        for (var column = 0; column < columns; column++)
        {
            _world.CreateBody(new BodyDesc
            {
                Type = BodyType.Static,
                Shape = ShapeDesc.Box(half),
                Position = new Vector2(column * TileSize, rows * TileSize + TileSize),
            });
        }

        var index = 0;
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns && index < _bodyCount; column++)
            {
                _world.CreateBody(new BodyDesc
                {
                    Type = BodyType.Dynamic,
                    Shape = ShapeDesc.Box(half),
                    Position = new Vector2(column * TileSize, (rows - row) * TileSize),
                });
                index++;
            }
        }
    }

    /// <inheritdoc />
    public override void Iterate() => _world.Step(1f / 60f);
}
