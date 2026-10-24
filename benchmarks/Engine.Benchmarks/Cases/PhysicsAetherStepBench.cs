using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Physics;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// The Aether adapter under the same load as <see cref="PhysicsStepBench"/>: <c>N</c> dynamic
/// bodies on a tiled floor. The bodies stand in short stacks with a gap between columns: solid
/// packing and tall towers make the solver jitter, and the budget should price a settled scene,
/// not the noise. The budget is a measured ceiling for the full solver, not a manifest number —
/// the manifest budget of 2 ms belongs to the minimal world.
/// </summary>
internal sealed class PhysicsAetherStepBench : BenchCase
{
    private const float TileSize = 16f;
    private const float ColumnSpacing = TileSize * 1.5f;
    private const int StackHeight = 10;

    private readonly int _bodyCount;
    private AetherPhysicsWorld _world = null!;

    /// <summary>Creates the scenario.</summary>
    /// <param name="bodyCount">Dynamic bodies in the world.</param>
    public PhysicsAetherStepBench(int bodyCount) => _bodyCount = bodyCount;

    /// <inheritdoc />
    public override string Name => $"physics.aether.step.{_bodyCount / 1000}k";

    /// <inheritdoc />
    public override void Setup()
    {
        _world = new AetherPhysicsWorld(new Vector2(0f, 980f));

        var columns = (_bodyCount + StackHeight - 1) / StackHeight;
        var rows = (_bodyCount + columns - 1) / columns;
        var half = new Vector2(TileSize * 0.5f, TileSize * 0.5f);

        for (var column = 0; column < columns; column++)
        {
            _world.CreateBody(new BodyDesc
            {
                Type = BodyType.Static,
                Shape = ShapeDesc.Box(half),
                Position = new Vector2(column * ColumnSpacing, rows * TileSize + TileSize),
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
                    Position = new Vector2(column * ColumnSpacing, (rows - row) * TileSize),
                });
                index++;
            }
        }
    }

    /// <inheritdoc />
    public override void Iterate() => _world.Step(1f / 60f);
}
